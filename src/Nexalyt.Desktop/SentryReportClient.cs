using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nexalyt.Desktop;

internal sealed record SentryDestination(Uri Dsn, Uri Endpoint)
{
    internal static SentryDestination? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 500 || !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != "https" || !uri.IsDefaultPort || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            !Regex.IsMatch(uri.Host, @"^o[0-9]+\.ingest(?:\.[a-z]{2})?\.sentry\.io$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(30)) ||
            !Regex.IsMatch(uri.UserInfo, @"^[a-fA-F0-9]{32}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(30)) ||
            !Regex.IsMatch(uri.AbsolutePath, @"^/[0-9]{1,20}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(30))) { return null; }
        return new(uri, new Uri("https://" + uri.Host + "/api" + uri.AbsolutePath + "/envelope/"));
    }
}
internal sealed record SupportSendResult(string State, string? Receipt = null);
internal sealed record SentryPrepared(string Id, string Key, byte[] Bytes);

// One explicitly consented request. No SDK Init, auto telemetry, background retry,
// tracing, profiling, session replay, cookies, account token or default credentials.
internal static class SentryReportClient
{
    private static readonly SemaphoreSlim Sending = new(1, 1);
    internal static SentryDestination? Destination => SentryDestination.Parse(ReleaseDistribution.Contact.SentryDsn);
    internal static SentryPrepared Prepare(SupportPackage package, SentryDestination target)
    {
        if (SentryDestination.Parse(target.Dsn.AbsoluteUri) != target || package.Manifest.Length is < 2 or > 65536 ||
            package.Attachments.Count > SupportReport.MaximumAttachments || package.Attachments.Sum(a => (long)a.Bytes.Length) > SupportReport.MaximumTotalBytes)
        { throw new InvalidDataException("SupportEnvelopeRejected"); }
        using var json = JsonDocument.Parse(package.Manifest);
        var root = json.RootElement;
        var id = root.GetProperty("ReportId").GetString()!;
        var kind = root.GetProperty("Kind").GetString();
        var description = root.GetProperty("Description").GetString()!;
        var version = root.GetProperty("Version").GetString()!;
        if (root.GetProperty("Schema").GetInt32() != 1 || !Guid.TryParseExact(id, "N", out var guid) || guid == Guid.Empty || kind is not ("problem" or "feedback") ||
            string.IsNullOrWhiteSpace(description) || description.Length > 4000 || Encoding.UTF8.GetByteCount(description) > 7000 ||
            version.Length > 60 || !version.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+'))
        { throw new InvalidDataException("SupportEnvelopeRejected"); }
        var listed = root.GetProperty("Attachments").EnumerateArray().ToArray();
        if (listed.Length != package.Attachments.Count) { throw new InvalidDataException("SupportAttachmentMismatch"); }
        var hashes = new List<string>(5);
        for (var index = 0; index < listed.Length; index++)
        {
            var file = package.Attachments[index];
            if (file.Bytes.Length is < 1 or > SupportReport.MaximumFileBytes ||
                !Regex.IsMatch(file.Alias, @"^attachment-[0-9]{2}\.(png|jpe?g|txt|log)$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(30)))
            { throw new InvalidDataException("SupportAttachmentMismatch"); }
            var hash = Convert.ToHexString(SHA256.HashData(file.Bytes)); hashes.Add(hash);
            if (listed[index].GetProperty("File").GetString() != file.Alias || listed[index].GetProperty("Bytes").GetInt32() != file.Bytes.Length ||
                listed[index].GetProperty("SHA256").GetString() != hash) { throw new InvalidDataException("SupportAttachmentMismatch"); }
        }
        var incident = root.TryGetProperty("Incident", out var incidentJson) && incidentJson.ValueKind == JsonValueKind.Object
            ? JsonSerializer.Deserialize<SupportIncident>(incidentJson) : null;
        if (incident is not null && !incident.Valid) { throw new InvalidDataException("SupportIncidentRejected"); }
        var key = SupportReport.ContentKey(kind!, description, version, incident is null ? null : incident.Id + ":" + incident.Fingerprint, hashes);
        var payload = new Dictionary<string, object?>
        {
            ["event_id"] = id, ["timestamp"] = root.GetProperty("CreatedUtc").GetDateTimeOffset().ToUnixTimeMilliseconds() / 1000d,
            ["platform"] = "csharp", ["release"] = "Nexalyt@" + (incident?.Version ?? version), ["environment"] = "production",
            ["level"] = kind == "feedback" ? "info" : "error",
            ["tags"] = new Dictionary<string, string> { ["nexalyt.report_kind"] = kind!, ["nexalyt.origin"] = incident?.Category ?? "manual" },
            ["extra"] = new { reviewed_report = root.Clone() },
        };
        if (kind == "feedback")
        { payload["contexts"] = new { feedback = new { message = description } }; }
        else
        {
            payload["message"] = incident?.SourcesAtFailure?.ResourceGuard is { Valid: true } guard
                ? incident.Category + ": " + guard.Code : incident?.Category ?? "Nexalyt user-reported problem";
            payload["fingerprint"] = new[] { incident?.Fingerprint ?? key };
            // A controlled stop has no thrown exception. Do not invent a NotRecorded
            // exception/empty stack trace on the developer dashboard.
            if (incident is not null && incident.ExceptionType != "NotRecorded")
            {
                payload["exception"] = new { values = new[] { new { type = incident.ExceptionType, value = "Details redacted; see reviewed report",
                    stacktrace = new { frames = incident.Frames.Reverse().Select(frame => new { function = frame, in_app = true }).ToArray() } } } };
            }
        }
        using var output = new MemoryStream();
        WriteJsonLine(output, new { event_id = id, dsn = target.Dsn.AbsoluteUri, sent_at = DateTimeOffset.UtcNow });
        WriteItem(output, kind == "feedback" ? "feedback" : "event", JsonSerializer.SerializeToUtf8Bytes(payload), null, "application/json");
        foreach (var file in package.Attachments)
        {
            var mime = Path.GetExtension(file.Alias) switch { ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", _ => "text/plain" };
            WriteItem(output, "attachment", file.Bytes, file.Alias, mime);
        }
        if (output.Length > 16 * 1024 * 1024) { throw new InvalidDataException("SupportEnvelopeLimit"); }
        return new(id, key, output.ToArray());
    }
    private static void WriteJsonLine(Stream stream, object value)
    { stream.Write(JsonSerializer.SerializeToUtf8Bytes(value)); stream.WriteByte(10); }
    private static void WriteItem(Stream stream, string type, byte[] bytes, string? file, string contentType)
    {
        var header = new Dictionary<string, object?> { ["type"] = type, ["length"] = bytes.Length, ["content_type"] = contentType };
        if (file is not null) { header["filename"] = file; header["attachment_type"] = "event.attachment"; }
        WriteJsonLine(stream, header); stream.Write(bytes); stream.WriteByte(10);
    }
    internal static async Task<SupportSendResult> SendAsync(SupportPackage package, bool consent, SupportSession? session, CancellationToken token,
        HttpMessageHandler? fixtureHandler = null, SentryDestination? fixtureDestination = null, TimeSpan? fixtureTimeout = null)
    {
        if (!consent) { return new("ConsentRequired"); }
        var target = fixtureDestination ?? Destination;
        if (target is null) { return new("NotConfigured"); }
        if (session?.Available != true) { return new("StorageUnavailable"); }
        if (!await Sending.WaitAsync(0).ConfigureAwait(false)) { return new("Busy"); }
        SentryPrepared? prepared = null; var reserved = false;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(fixtureTimeout ?? TimeSpan.FromSeconds(20));
            prepared = await Task.Run(() => Prepare(package, target), deadline.Token).ConfigureAwait(false);
            var existing = session.Delivery(prepared.Key);
            if (existing?.State == "accepted") { return new("AlreadyAccepted", existing.ReportId); }
            if (existing is { State: "sending" or "unknown" } && existing.ReportId != prepared.Id) { return new("Unverified", existing.ReportId); }
            var reservation = session.Reserve(prepared.Key, prepared.Id, DateTimeOffset.UtcNow);
            if (reservation != "Reserved") { return new(reservation); }
            reserved = true;
            using var handler = fixtureHandler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false,
                UseDefaultCredentials = false, MaxResponseHeadersLength = 16 };
            using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 4096 };
            using var request = new HttpRequestMessage(HttpMethod.Post, target.Endpoint);
            request.Headers.UserAgent.ParseAdd("Nexalyt/" + ReleaseDistribution.CurrentVersion);
            request.Content = new ByteArrayContent(prepared.Bytes);
            request.Content.Headers.ContentType = new("application/x-sentry-envelope");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            var retry = Backoff(response);
            if (response.StatusCode == HttpStatusCode.TooManyRequests || retry is not null)
            { session.Complete(prepared.Key, prepared.Id, "unknown", DateTimeOffset.UtcNow, retry ?? TimeSpan.FromMinutes(1)); return new("RateLimited"); }
            if (!response.IsSuccessStatusCode)
            {
                var unknown = (int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.RequestTimeout;
                session.Complete(prepared.Key, prepared.Id, unknown ? "unknown" : "rejected", DateTimeOffset.UtcNow);
                return new(unknown ? "Unverified" : "Rejected");
            }
            if (response.Content.Headers.ContentLength is > 4096) { throw new InvalidDataException("SupportReceiptLimit"); }
            using var input = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var output = new MemoryStream(); var buffer = new byte[1024];
            while (true)
            {
                var count = await input.ReadAsync(buffer, deadline.Token).ConfigureAwait(false); if (count == 0) { break; }
                if (output.Length + count > 4096) { throw new InvalidDataException("SupportReceiptLimit"); }
                output.Write(buffer, 0, count);
            }
            using var receipt = JsonDocument.Parse(output.ToArray());
            if (receipt.RootElement.ValueKind != JsonValueKind.Object || !receipt.RootElement.TryGetProperty("id", out var received) ||
                received.ValueKind != JsonValueKind.String || !Guid.TryParseExact(received.GetString(), "N", out var receivedId) ||
                receivedId == Guid.Empty || receivedId.ToString("N") != prepared.Id)
            { session.Complete(prepared.Key, prepared.Id, "unknown", DateTimeOffset.UtcNow); return new("Unverified"); }
            var saved = session.Complete(prepared.Key, prepared.Id, "accepted", DateTimeOffset.UtcNow);
            return new(saved ? "Accepted" : "AcceptedNotSaved", receivedId.ToString("N"));
        }
        catch (OperationCanceledException)
        { if (reserved) { session.Complete(prepared!.Key, prepared.Id, "unknown", DateTimeOffset.UtcNow); } return new(token.IsCancellationRequested ? "Cancelled" : "Timeout"); }
        catch (Exception error) when (error is IOException or InvalidDataException or HttpRequestException or JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException)
        { if (reserved) { session.Complete(prepared!.Key, prepared.Id, "unknown", DateTimeOffset.UtcNow); } return new(error is HttpRequestException ? "Offline" : "Unverified"); }
        finally { Sending.Release(); }
    }
    private static TimeSpan? Backoff(HttpResponseMessage response)
    {
        if (response.Headers.TryGetValues("X-Sentry-Rate-Limits", out var values))
        {
            var text = string.Join(',', values); if (text.Length > 2048) { return TimeSpan.FromDays(1); }
            var delays = text.Split(',').Take(16).Select(value => value.Trim().Split(':')).Where(parts => parts.Length >= 2 &&
                (parts[1].Length == 0 || parts[1].Split(';').Any(category => category is "error" or "feedback" or "attachment" or "user_report")))
                .Select(parts => double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && double.IsFinite(seconds)
                    ? Math.Clamp(seconds, 60, 86400) : 60).ToArray();
            if (delays.Length != 0) { return TimeSpan.FromSeconds(delays.Max()); }
        }
        return response.StatusCode == HttpStatusCode.TooManyRequests
            ? response.Headers.RetryAfter?.Delta ?? (response.Headers.RetryAfter?.Date is { } at ? at - DateTimeOffset.UtcNow : TimeSpan.FromMinutes(1)) : null;
    }
}

using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
namespace Nexalyt.Desktop;
internal sealed record SupportAttachment(string DisplayName, string Alias, byte[] Bytes)
{
    public string Summary => DisplayName + " · " + (Bytes.Length / 1024d).ToString("0.#", System.Globalization.CultureInfo.CurrentCulture) + " KiB";
}
internal sealed record SupportPackage(byte[] Manifest, IReadOnlyList<SupportAttachment> Attachments)
{
    public string Preview => Encoding.UTF8.GetString(Manifest);
}
internal static class SupportReport
{
    internal const int MaximumAttachments = 5, MaximumFileBytes = 5 * 1024 * 1024, MaximumTotalBytes = 15 * 1024 * 1024;
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal static string Redact(string text)
    {
        if (text.Length > 16000) { throw new ArgumentException("SupportTextLimit", nameof(text)); }
        var value = Regex.Replace(text, @"AIza[A-Za-z0-9_\-]{20,}", "[redacted-key]", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        value = Regex.Replace(value, @"(?i)(?:api[_ -]?key|key|authorization|token|secret|password)[""']?\s*[:=]\s*[""']?(?:Bearer\s+)?[^""'\s,;}]+|\bBearer\s+[A-Za-z0-9._~+/=\-]+",
            "[redacted-credential]", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        value = Regex.Replace(value, @"(?i)[A-Z]:\\[^\r\n\t""<>|]+|\\\\[^\r\n\t""<>|]+", "[redacted-path]",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        return value;
    }
    internal static SupportAttachment Attach(string path, int number)
    {
        if (number is < 1 or > MaximumAttachments) { throw new ArgumentOutOfRangeException(nameof(number)); }
        LiveChartPreferences.RejectRedirectedPath(path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".txt" or ".log")) { throw new ArgumentException("AttachmentTypeUnsupported", nameof(path)); }
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 or > MaximumFileBytes) { throw new InvalidDataException("AttachmentSizeLimit"); }
        var bytes = new byte[(int)stream.Length]; stream.ReadExactly(bytes);
        if (ext is ".txt" or ".log")
        {
            var original = Utf8.GetString(bytes);
            if (original.Length > 16000) { throw new InvalidDataException("AttachmentTextLimit"); }
            bytes = Utf8.GetBytes(Redact(original));
        }
        else if (ext == ".png" ? bytes.Length < 8 || !bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            : bytes.Length < 3 || bytes[0] != 255 || bytes[1] != 216 || bytes[2] != 255)
        { throw new InvalidDataException("AttachmentHeaderInvalid"); }
        return new(Path.GetFileName(path), "attachment-" + number.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + ext, bytes);
    }
    internal static SupportPackage Preview(string kind, string description, bool diagnostics, IReadOnlyList<SupportAttachment> attachments, SupportIncident? incident = null)
    {
        if (kind is not ("problem" or "feedback") || string.IsNullOrWhiteSpace(description) || description.Length > 4000 ||
            attachments.Count > MaximumAttachments || attachments.Sum(a => (long)a.Bytes.Length) > MaximumTotalBytes ||
            attachments.Any(a => a.Bytes.Length is < 1 or > MaximumFileBytes || !Regex.IsMatch(a.Alias, @"^attachment-\d{2}\.(png|jpe?g|txt|log)$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(30))) ||
            attachments.Select(a => a.Alias).Distinct(StringComparer.Ordinal).Count() != attachments.Count)
        { throw new ArgumentException("SupportReportInvalid"); }
        var filtered = Redact(description);
        if (Encoding.UTF8.GetByteCount(filtered) > 7000) { throw new ArgumentException("SupportDescriptionByteLimit", nameof(description)); }
        var includedIncident = diagnostics && incident is { Valid: true } ? incident : null;
        var key = ContentKey(kind, filtered, ReleaseDistribution.CurrentVersion, includedIncident is null ? null : includedIncident.Id + ":" + includedIncident.Fingerprint, attachments.Select(a => Convert.ToHexString(SHA256.HashData(a.Bytes))));
        var reportId = SupportSession.Current?.Delivery(key)?.ReportId ?? Guid.NewGuid().ToString("N");
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Schema = 1, ReportId = reportId, Kind = kind, Description = filtered, CreatedUtc = DateTimeOffset.UtcNow,
            Version = ReleaseDistribution.CurrentVersion,
            Language = AppPreferences.Current.Language,
            PerformanceProfile = AppPreferences.Current.Performance,
            Environment = diagnostics ? new { OS = System.Environment.OSVersion.VersionString, Runtime = RuntimeInformation.FrameworkDescription, Architecture = RuntimeInformation.ProcessArchitecture.ToString(), Sources = SupportSourceState.Current } : null,
            Events = diagnostics ? SupportSession.Current?.Events : null,
            Incident = includedIncident,
            Attachments = attachments.Select(a => new { File = a.Alias, Bytes = a.Bytes.Length, SHA256 = Convert.ToHexString(SHA256.HashData(a.Bytes)), ImageRequiresVisualReview = Path.GetExtension(a.Alias) is ".png" or ".jpg" or ".jpeg" }),
            Privacy = "Local preview/export. Online sending requires explicit consent and a configured Sentry destination. Metadata excludes API keys, exception messages, process list, account name and source paths. Selected original images require visual review. The receiving service can observe network connection information including IP; receipt does not prove developer review or persistence of every attachment.",
        }, Format);
        return new(manifest, attachments.Select(a => a with { Bytes = (byte[])a.Bytes.Clone() }).ToArray());
    }
    internal static string ContentKey(string kind, string description, string version, string? incident, IEnumerable<string> attachmentHashes) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { kind, description, version, incident, files = attachmentHashes.ToArray() })));
    internal static void ExportNew(string path, SupportPackage package)
    {
        if (!Path.IsPathFullyQualified(path) || !Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        { throw new ArgumentException("SupportExportPathInvalid", nameof(path)); }
        LiveChartPreferences.RejectRedirectedPath(path);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
        {
            using (var entry = zip.CreateEntry("report.json").Open()) { entry.Write(package.Manifest); }
            foreach (var item in package.Attachments)
            {
                if (!Regex.IsMatch(item.Alias, @"^attachment-\d{2}\.(png|jpe?g|txt|log)$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(30)))
                { throw new InvalidDataException("AttachmentAliasInvalid"); }
                using var entry = zip.CreateEntry(item.Alias).Open(); entry.Write(item.Bytes);
            }
        }
        file.Flush(true); file.Position = 0;
        using var check = new ZipArchive(file, ZipArchiveMode.Read, true);
        if (check.Entries.Count != package.Attachments.Count + 1) { throw new InvalidDataException("SupportExportVerificationFailed"); }
        foreach (var (name, bytes) in package.Attachments.Select(a => (a.Alias, a.Bytes)).Prepend(("report.json", package.Manifest)))
        {
            var entry = check.GetEntry(name) ?? throw new InvalidDataException("SupportExportVerificationFailed");
            if (entry.Length != bytes.Length) { throw new InvalidDataException("SupportExportVerificationFailed"); }
            using var stream = entry.Open();
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(stream), SHA256.HashData(bytes))) { throw new InvalidDataException("SupportExportVerificationFailed"); }
        }
    }
}

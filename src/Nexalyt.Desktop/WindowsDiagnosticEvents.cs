using System.Diagnostics.Eventing.Reader;

namespace Nexalyt.Desktop;

internal sealed record WindowsDiagnosticEvent(DateTimeOffset At, string Channel, string Provider, int Id)
{
    public string? Application { get; init; }
    public string? Module { get; init; }
    public string? ErrorCode { get; init; }
    public string Details => string.Join(" · ", new[] { Application, Module is { } m ? "Module: " + m : null, ErrorCode is { } c ? "Mã: " + c : null }.OfType<string>());
}
internal sealed record DiagnosticEventBatch(IReadOnlyList<WindowsDiagnosticEvent> Events, string Coverage)
{
    public bool Truncated { get; init; }
    public bool MissingChannel { get; init; }
    public DateTimeOffset? WindowStartUtc { get; init; }
    public DateTimeOffset? WindowEndUtc { get; init; }
}

// Fixed selected fields only; never Security, complete payloads, rendered messages, paths, dumps or remote machines.
internal static class WindowsDiagnosticEvents
{
    // One fixed ordinary-user startup marker; no Security log or rendered payload.
    internal static async Task<DateTimeOffset?> ReadBootAsync(CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(2));
        return await Task.Run(() =>
        {
            try
            {
                using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName,
                    "*[System[Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12]]") { ReverseDirection = true });
                using var cancel = deadline.Token.Register(() => { try { reader.CancelReading(); } catch (EventLogException) { } });
                deadline.Token.ThrowIfCancellationRequested();
                using var entry = reader.ReadEvent(TimeSpan.FromMilliseconds(250));
                if (entry?.TimeCreated is not { } at || entry.ProviderName != "Microsoft-Windows-Kernel-General" || entry.Id != 12) { return (DateTimeOffset?)null; }
                var stamp = new DateTimeOffset(at).ToUniversalTime();
                return stamp <= DateTimeOffset.UtcNow ? stamp : (DateTimeOffset?)null;
            }
            catch (Exception error) when (error is EventLogException or UnauthorizedAccessException or System.Security.SecurityException or OperationCanceledException)
            { return null; }
        }, token).ConfigureAwait(false);
    }
    private static readonly string[] ApplicationFieldNames = ["AppName", "ModuleName", "ExceptionCode"];
    internal static async Task<DiagnosticEventBatch> ReadAsync(CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        return await Task.Run(() => Read(deadline.Token), token).ConfigureAwait(false);
    }

    private static DiagnosticEventBatch Read(CancellationToken token)
    {
        var events = new List<WindowsDiagnosticEvent>(200);
        var coverage = new List<string>(2);
        var readAt = DateTimeOffset.UtcNow;
        using var appFields = new EventLogPropertySelector(ApplicationFieldNames.Select(n => "Event/EventData/Data[@Name='" + n + "']"));
        using var bugcheck = new EventLogPropertySelector(["Event/EventData/Data[@Name='BugcheckCode']"]);
        var truncated = false; var missing = false;
        foreach (var channel in new[] { "System", "Application" })
        {
            if (token.IsCancellationRequested) { missing = true; coverage.Add(channel + ": chưa đọc vì hết thời gian/hủy"); break; }
            var count = 0;
            try
            {
                using var reader = new EventLogReader(new EventLogQuery(channel, PathType.LogName, BuildQuery(channel)) { ReverseDirection = true });
                using var cancellation = token.Register(() =>
                { try { reader.CancelReading(); } catch (EventLogException) { } });
                while (count < 100)
                {
                    token.ThrowIfCancellationRequested();
                    using var entry = reader.ReadEvent(TimeSpan.FromMilliseconds(250));
                    if (entry is null) { break; }
                    count++;
                    if (entry.TimeCreated is not { } at || entry.ProviderName is not { Length: > 0 and <= 256 } provider) { continue; }
                    var item = new WindowsDiagnosticEvent(new DateTimeOffset(at).ToUniversalTime(), channel, provider, entry.Id);
                    if (Category(item) is not null)
                    {
                        try
                        {
                            if (entry is EventLogRecord record && Category(item) == "application")
                            {
                                var fields = record.GetPropertyValues(appFields);
                                item = item with { Application = SafeName(fields.ElementAtOrDefault(0)), Module = SafeName(fields.ElementAtOrDefault(1)), ErrorCode = HexCode(fields.ElementAtOrDefault(2)) };
                            }
                            else if (entry is EventLogRecord power && item.Provider == "Microsoft-Windows-Kernel-Power")
                            {
                                var value = power.GetPropertyValues(bugcheck).FirstOrDefault();
                                if (uint.TryParse(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture), out var code) && code != 0)
                                { item = item with { ErrorCode = "0x" + code.ToString("X8", System.Globalization.CultureInfo.InvariantCulture) }; }
                            }
                        }
                        catch (EventLogException) { /* Metadata survives missing or unavailable selected fields. */ }
                        events.Add(item);
                    }
                }
                truncated |= count == 100;
                coverage.Add($"{channel}: {count} sự kiện theo bộ lọc" + (count == 100 ? " (đạt giới hạn, còn dữ liệu chưa đọc)" : ""));
            }
            catch (OperationCanceledException) { missing = true; coverage.Add(channel + ": dừng vì hết thời gian/hủy; phần khác đã đọc vẫn được giữ"); break; }
            catch (Exception error) when (error is EventLogException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                missing = true;
                coverage.Add(token.IsCancellationRequested ? channel + ": dừng vì hết thời gian/hủy" : channel + ": không đọc được hoặc thiếu quyền; chưa đánh giá kênh này");
                if (token.IsCancellationRequested) { break; }
            }
        }
        return new(events.AsReadOnly(), "7 ngày gần nhất · " + string.Join(" · ", coverage) + ". Đọc ID, nguồn, thời gian và trường lỗi chọn lọc; không đọc đường dẫn/dump, không phải kiểm tra toàn bộ Windows.")
        { Truncated = truncated, MissingChannel = missing, WindowStartUtc = readAt.AddDays(-7), WindowEndUtc = readAt };
    }

    internal static string? SafeName(object? value)
    {
        if (value is not string text || text.Length is 0 or > 1024) { return null; }
        var name = text.Replace('\\', '/').Split('/')[^1];
        return name.Length is > 0 and <= 128 && !name.Any(char.IsControl) && !name.Contains(':') ? name : null;
    }

    internal static string? HexCode(object? value)
    {
        if (value is not string text || text.Length > 10) { return null; }
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) { text = text[2..]; }
        return text.Length > 0 && uint.TryParse(text, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var code)
            ? "0x" + code.ToString("X8", System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    // Each Select stays below Windows Event Log's XPath complexity limit; all paths are fixed local channels.
    internal static string BuildQuery(string channel)
    {
        string[] filters = channel switch
        {
            "System" => [
                "Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41",
                "Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and EventID=1001",
                "Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (EventID=17 or EventID=18 or EventID=19)",
                "Provider[@Name='Display'] and EventID=4101",
                "Provider[@Name='disk'] and (EventID=7 or EventID=51 or EventID=153 or EventID=157)",
                "(Provider[@Name='storahci'] or Provider[@Name='stornvme'] or Provider[@Name='iaStorAC']) and EventID=129",
                "(Provider[@Name='Ntfs'] or Provider[@Name='Microsoft-Windows-Ntfs']) and EventID=55"],
            "Application" => ["Provider[@Name='Application Error'] and EventID=1000", "Provider[@Name='Application Hang'] and EventID=1002"],
            _ => throw new ArgumentException("Only the two reviewed local channels are allowed.", nameof(channel))
        };
        return "<QueryList><Query Id='0' Path='" + channel + "'>" + string.Join("", filters.Select(filter =>
            "<Select Path='" + channel + "'>*[System[TimeCreated[timediff(@SystemTime) &lt;= 604800000] and (" + filter + ")]]</Select>")) + "</Query></QueryList>";
    }

    internal static string? Category(WindowsDiagnosticEvent item)
    {
        var p = item.Provider;
        if (item.Channel == "System")
        {
            if (p == "Microsoft-Windows-Kernel-Power" && item.Id == 41) { return "restart"; }
            if (p == "Microsoft-Windows-WER-SystemErrorReporting" && item.Id == 1001) { return "crash"; }
            if (p == "Microsoft-Windows-WHEA-Logger" && item.Id is 17 or 18 or 19) { return "hardware"; }
            if (p == "Display" && item.Id == 4101) { return "display"; }
            if ((p.Equals("disk", StringComparison.OrdinalIgnoreCase) && item.Id is 7 or 51 or 153 or 157) ||
                (p is "storahci" or "stornvme" or "iaStorAC" && item.Id == 129) ||
                (p is "Ntfs" or "Microsoft-Windows-Ntfs" && item.Id == 55)) { return "storage"; }
        }
        if (item.Channel == "Application" && (p == "Application Error" && item.Id == 1000 || p == "Application Hang" && item.Id == 1002)) { return "application"; }
        return null;
    }
}

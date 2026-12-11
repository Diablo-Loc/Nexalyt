using System.Diagnostics.Eventing.Reader;

namespace Nexalyt.Desktop;

internal sealed record WindowsDiagnosticEvent(DateTimeOffset At, string Channel, string Provider, int Id)
{
    public byte? Level { get; init; }
    public string? Application { get; init; }
    public string? Module { get; init; }
    public string? SubjectKey { get; init; }
    public string? Subject { get; init; }
    public string? ErrorCode { get; init; }
    public string Details => string.Join(" · ", new[] { Application, Subject is { } subject ? "Mục: " + subject : null, Module is { } m ? "Module: " + m : null, ErrorCode is { } c ? "Mã: " + c : null }.OfType<string>());
}
internal sealed record DiagnosticChannelCoverage(string Channel, bool Complete);
internal sealed record DiagnosticEventBatch(IReadOnlyList<WindowsDiagnosticEvent> Events, string Coverage)
{
    public IReadOnlyList<DiagnosticChannelCoverage> Channels { get; init; } = [];
    public bool PrimaryComplete => Channels.Count == 0 ? !MissingChannel && !Truncated :
        Channels.Count(c => c.Channel == "System") == 1 && Channels.Any(c => c.Channel == "System" && c.Complete) &&
        Channels.Count(c => c.Channel == "Application") == 1 && Channels.Any(c => c.Channel == "Application" && c.Complete);
    public bool Truncated { get; init; }
    public bool MissingChannel { get; init; }
    public DateTimeOffset? WindowStartUtc { get; init; }
    public DateTimeOffset? WindowEndUtc { get; init; }
}

// Fixed selected fields only; never Security, complete payloads, rendered messages, paths, dumps or remote machines.
internal sealed record DiagnosticLogScope(int Days = 7, int MaximumPerChannel = 500, bool Extended = false)
{
    internal void Validate() { if (Days is not (1 or 7 or 30) || MaximumPerChannel is < 1 or > 500) { throw new ArgumentOutOfRangeException(nameof(Days)); } }
}
internal static class WindowsDiagnosticEvents
{
    internal static readonly string[] Channels = ["System", "Application", "Microsoft-Windows-TaskScheduler/Operational", "Microsoft-Windows-WindowsUpdateClient/Operational"];
    internal static readonly string[] AllChannels = [.. Channels, "Microsoft-Windows-Diagnostics-Performance/Operational", "Microsoft-Windows-Kernel-PnP/Configuration", "Microsoft-Windows-DriverFrameworks-UserMode/Operational", "Microsoft-Windows-Storage-Storport/Operational"];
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
    internal static Task<DiagnosticEventBatch> ReadAsync(CancellationToken token) => ReadAsync(new(), token);
    internal static async Task<DiagnosticEventBatch> ReadAsync(DiagnosticLogScope scope, CancellationToken token)
    {
        scope.Validate();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        return await Task.Run(() => Read(scope, deadline.Token), token).ConfigureAwait(false);
    }

    private static DiagnosticEventBatch Read(DiagnosticLogScope scope, CancellationToken token)
    {
        var events = new List<WindowsDiagnosticEvent>(scope.MaximumPerChannel * (scope.Extended ? AllChannels.Length : Channels.Length));
        var coverage = new List<string>(Channels.Length);
        var channelCoverage = new List<DiagnosticChannelCoverage>(Channels.Length);
        var readAt = DateTimeOffset.UtcNow;
        using var appFields = new EventLogPropertySelector(ApplicationFieldNames.Select(n => "Event/EventData/Data[@Name='" + n + "']"));
        using var subjectField = new EventLogPropertySelector(["Event/EventData/Data[@Name='param1']", "Event/EventData/Data[@Name='TaskName']"]);
        using var bugcheck = new EventLogPropertySelector(["Event/EventData/Data[@Name='BugcheckCode']"]);
        var truncated = false; var missing = false;
        foreach (var channel in scope.Extended ? AllChannels : Channels)
        {
            if (token.IsCancellationRequested) { missing = true; coverage.Add(channel + ": chưa đọc vì hết thời gian/hủy"); break; }
            var count = 0; var clipped = false; var metadataIncomplete = false;
            try
            {
                using var reader = new EventLogReader(new EventLogQuery(channel, PathType.LogName, BuildQuery(channel, scope.Days)) { ReverseDirection = true });
                using var cancellation = token.Register(() =>
                { try { reader.CancelReading(); } catch (EventLogException) { } });
                while (count <= scope.MaximumPerChannel)
                {
                    token.ThrowIfCancellationRequested();
                    using var entry = reader.ReadEvent(TimeSpan.FromMilliseconds(250));
                    if (entry is null) { break; }
                    if (count == scope.MaximumPerChannel) { truncated = true; clipped = true; break; }
                    count++;
                    if (entry.TimeCreated is not { } at || entry.ProviderName is not { Length: > 0 and <= 256 } provider) { missing = true; metadataIncomplete = true; continue; }
                    if (new DateTimeOffset(at).ToUniversalTime() > readAt) { missing = true; metadataIncomplete = true; continue; }
                    var item = new WindowsDiagnosticEvent(new DateTimeOffset(at).ToUniversalTime(), channel, provider, entry.Id) { Level = entry.Level };
                    if (Category(item) is not null)
                    {
                        try
                        {
                            if (entry is EventLogRecord record && Category(item) == "application")
                            {
                                var fields = record.GetPropertyValues(appFields);
                                item = item with { Application = SafeName(fields.ElementAtOrDefault(0)), Module = SafeName(fields.ElementAtOrDefault(1)), ErrorCode = HexCode(fields.ElementAtOrDefault(2)) };
                            }
                            else if (entry is EventLogRecord component && Category(item) is "service" or "task")
                            {
                                var fields = component.GetPropertyValues(subjectField);
                                item = WithSubject(item, fields.ElementAtOrDefault(item.Provider == "Service Control Manager" ? 0 : 1));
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
                channelCoverage.Add(new(channel, !clipped && !metadataIncomplete));
                coverage.Add($"{channel}: {count} sự kiện theo bộ lọc" + (clipped ? " (đạt giới hạn, còn dữ liệu chưa đọc)" : ""));
            }
            catch (OperationCanceledException) { channelCoverage.Add(new(channel, false)); missing = true; coverage.Add(channel + ": dừng vì hết thời gian/hủy; phần khác đã đọc vẫn được giữ"); break; }
            catch (Exception error) when (error is EventLogException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                channelCoverage.Add(new(channel, false)); missing = true;
                coverage.Add(token.IsCancellationRequested ? channel + ": dừng vì hết thời gian/hủy" : channel + ": không đọc được hoặc thiếu quyền; chưa đánh giá kênh này");
                if (token.IsCancellationRequested) { break; }
            }
        }
        foreach (var channel in (scope.Extended ? AllChannels : Channels).Where(channel => !channelCoverage.Any(c => c.Channel == channel)))
        { channelCoverage.Add(new(channel, false)); }
        return new(events.AsReadOnly(), scope.Days + " ngày gần nhất · " + string.Join(" · ", coverage) + ". Đọc ID, nguồn, thời gian và trường lỗi chọn lọc; không đọc đường dẫn/dump, không phải kiểm tra toàn bộ Windows.")
        { Channels = channelCoverage.AsReadOnly(), Truncated = truncated, MissingChannel = missing, WindowStartUtc = readAt.AddDays(-scope.Days), WindowEndUtc = readAt };
    }

    internal static WindowsDiagnosticEvent WithSubject(WindowsDiagnosticEvent item, object? value)
    {
        if (value is not string text || text.Length is 0 or > 1024 || text.Any(char.IsControl) || SafeName(text) is not { } name) { return item; }
        // Keep a display leaf and an opaque grouping key, never the raw task path.
        var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToUpperInvariant())));
        return item with { Subject = name, SubjectKey = key };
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
    internal static string BuildQuery(string channel, int days = 7)
    {
        new DiagnosticLogScope(days).Validate();
        string[] filters = channel switch
        {
            "System" => [
                "Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41",
                "Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and EventID=1001",
                "Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (EventID=17 or EventID=18 or EventID=19)",
                "Provider[@Name='Display'] and EventID=4101",
                "Provider[@Name='disk'] and (EventID=7 or EventID=51 or EventID=153 or EventID=157)",
                "(Provider[@Name='storahci'] or Provider[@Name='stornvme'] or Provider[@Name='iaStorAC']) and EventID=129",
                "(Provider[@Name='Ntfs'] or Provider[@Name='Microsoft-Windows-Ntfs']) and EventID=55",
                "Provider[@Name='Service Control Manager'] and (EventID=7000 or EventID=7001 or EventID=7009 or EventID=7011 or EventID=7023 or EventID=7024 or EventID=7031 or EventID=7034)",
                "Provider[@Name='Microsoft-Windows-DNS-Client'] and EventID=1014",
                "Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and EventID=20",
                "Provider[@Name='Microsoft-Windows-Kernel-Processor-Power'] and EventID=37",
                "Provider[@Name='Microsoft-Windows-Kernel-PnP'] and EventID=219",
                "Provider[@Name='Microsoft-Windows-Resource-Exhaustion-Detector'] and EventID=2004",
                "Provider[@Name='Microsoft-Windows-MemoryDiagnostics-Results'] and (EventID=1201 or EventID=1202)",
                "Provider[@Name='Microsoft-Windows-Servicing'] and Level=2"],
            "Application" => ["Provider[@Name='Application Error'] and EventID=1000", "Provider[@Name='Application Hang'] and EventID=1002", "Provider[@Name='Windows Error Reporting'] and EventID=1001"],
            "Microsoft-Windows-TaskScheduler/Operational" => ["Provider[@Name='Microsoft-Windows-TaskScheduler'] and (EventID=101 or EventID=103)"],
            "Microsoft-Windows-WindowsUpdateClient/Operational" => ["Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and Level=2"],
            "Microsoft-Windows-Diagnostics-Performance/Operational" => ["Provider[@Name='Microsoft-Windows-Diagnostics-Performance'] and (EventID=100 or EventID=101 or EventID=102 or EventID=103 or EventID=200 or EventID=201 or EventID=202 or EventID=203)"],
            "Microsoft-Windows-Kernel-PnP/Configuration" => ["Provider[@Name='Microsoft-Windows-Kernel-PnP'] and (Level=2 or Level=3)"],
            "Microsoft-Windows-DriverFrameworks-UserMode/Operational" => ["Provider[@Name='Microsoft-Windows-DriverFrameworks-UserMode'] and (Level=2 or Level=3)"],
            "Microsoft-Windows-Storage-Storport/Operational" => ["Provider[@Name='Microsoft-Windows-Storage-Storport'] and (Level=2 or Level=3)"],
            _ => throw new ArgumentException("Only reviewed local channels are allowed.", nameof(channel))
        };
        return "<QueryList><Query Id='0' Path='" + channel + "'>" + string.Join("", filters.Select(filter =>
            "<Select Path='" + channel + "'>*[System[TimeCreated[timediff(@SystemTime) &lt;= " + (days * 86400000L).ToString(System.Globalization.CultureInfo.InvariantCulture) + "] and (" + filter + ")]]</Select>")) + "</Query></QueryList>";
    }

    internal static string? Category(WindowsDiagnosticEvent item)
    {
        var p = item.Provider;
        if (item.Channel == "System")
        {
            if (p == "Microsoft-Windows-Kernel-Processor-Power" && item.Id == 37) { return "powerlimit"; }
            if (p == "Microsoft-Windows-Kernel-PnP" && item.Id == 219) { return "device"; }
            if (p == "Microsoft-Windows-Resource-Exhaustion-Detector" && item.Id == 2004) { return "memory"; }
            if (p == "Microsoft-Windows-MemoryDiagnostics-Results" && item.Id is 1201 or 1202) { return "memorytest"; }
            if (p == "Microsoft-Windows-Servicing" && item.Level == 2) { return "integrity"; }
            if (p == "Microsoft-Windows-Kernel-Power" && item.Id == 41) { return "restart"; }
            if (p == "Microsoft-Windows-WER-SystemErrorReporting" && item.Id == 1001) { return "crash"; }
            if (p == "Microsoft-Windows-WHEA-Logger" && item.Id is 17 or 18 or 19) { return "hardware"; }
            if (p == "Service Control Manager" && item.Id is 7000 or 7001 or 7009 or 7011 or 7023 or 7024 or 7031 or 7034) { return "service"; }
            if (p == "Microsoft-Windows-DNS-Client" && item.Id == 1014) { return "network"; }
            if (p == "Microsoft-Windows-WindowsUpdateClient" && item.Id == 20) { return "update"; }
            if (p == "Display" && item.Id == 4101) { return "display"; }
            if ((p.Equals("disk", StringComparison.OrdinalIgnoreCase) && item.Id is 7 or 51 or 153 or 157) ||
                (p is "storahci" or "stornvme" or "iaStorAC" && item.Id == 129) ||
                (p is "Ntfs" or "Microsoft-Windows-Ntfs" && item.Id == 55)) { return "storage"; }
        }
        if (item.Channel == "Microsoft-Windows-TaskScheduler/Operational" && p == "Microsoft-Windows-TaskScheduler" && item.Id is 101 or 103) { return "task"; }
        if (item.Channel == "Microsoft-Windows-WindowsUpdateClient/Operational" && p == "Microsoft-Windows-WindowsUpdateClient" && item.Level == 2) { return "update"; }
        if (item.Channel == "Microsoft-Windows-Diagnostics-Performance/Operational" && p == "Microsoft-Windows-Diagnostics-Performance" && item.Id is 100 or 101 or 102 or 103 or 200 or 201 or 202 or 203) { return "startup"; }
        if ((item.Channel == "Microsoft-Windows-Kernel-PnP/Configuration" && p == "Microsoft-Windows-Kernel-PnP" || item.Channel == "Microsoft-Windows-DriverFrameworks-UserMode/Operational" && p == "Microsoft-Windows-DriverFrameworks-UserMode") && item.Level is 2 or 3) { return "device"; }
        if (item.Channel == "Microsoft-Windows-Storage-Storport/Operational" && p == "Microsoft-Windows-Storage-Storport" && item.Level is 2 or 3) { return "storage"; }
        if (item.Channel == "Application" && p == "Windows Error Reporting" && item.Id == 1001) { return "wer"; }
        if (item.Channel == "Application" && (p == "Application Error" && item.Id == 1000 || p == "Application Hang" && item.Id == 1002)) { return "application"; }
        return null;
    }
}

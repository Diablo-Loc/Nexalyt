using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nexalyt.Contracts;
namespace Nexalyt.Desktop;

internal sealed record DiagnosticCheck(string Group, string Title, string State, string Evidence, string Confidence, string NextStep, string Verify, DateTimeOffset At, string Source)
{
    public string StateLabel => State switch { "Attention" => "Cần xem", "Observed" => "Đã ghi nhận", "Completed" => "Đạt phạm vi thử", "Cancelled" => "Đã dừng", "Partial" => "Một phần", _ => "Chưa có nguồn" };
    public string Accent => State switch { "Attention" => "#F0B66D", "Completed" => "#76CFB5", "Observed" => "#85C4DF", "Cancelled" => "#C2A5E8", _ => "#A9B5C5" };
}
internal sealed record DiagnosticMetric(string Name, string Unit, double Value, DateTimeOffset At, string Source);
internal sealed record DiagnosticsReport(int Schema, DateTimeOffset CreatedUtc, DiagnosticEventBatch? Logs, LatencyReport? Latency,
    DiagnosticCheck[] Checks, DiagnosticMetric[] Metrics, string Scope)
{
    public string Origin { get; init; } = "Nexalyt";
    public HardwareTestResult[] Hardware { get; init; } = [];
}
internal sealed record DiagnosticsReportEnvelope(int Schema, string Payload, string Sha256);
internal static class DiagnosticsReports
{
    internal const int MaximumBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 16 };
    internal static bool Text(string? text, int maximum) => text is not null && text.Length <= maximum && !text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'));
    internal static void Validate(DiagnosticsReport report)
    {
        if (report is null || report.Schema != 1 || report.CreatedUtc.Offset != TimeSpan.Zero || report.CreatedUtc > DateTimeOffset.UtcNow.AddMinutes(1) ||
            !Text(report.Scope, 2048) || !Text(report.Origin, 64) || report.Checks is null || report.Metrics is null || report.Checks.Length > 256 || report.Metrics.Length > 512 ||
            report.Checks.Any(c => c is null || !Text(c.Group, 64) || !Text(c.Title, 256) || c.State is not ("Observed" or "Attention" or "Unavailable" or "Partial" or "Completed" or "Cancelled") ||
                !Text(c.Evidence, 4096) || !Text(c.Confidence, 256) || !Text(c.NextStep, 2048) || !Text(c.Verify, 2048) || !Text(c.Source, 256) || c.At.Offset != TimeSpan.Zero || c.At > report.CreatedUtc.AddMinutes(1)) ||
            report.Metrics.Any(m => m is null || !Text(m.Name, 128) || !Text(m.Unit, 24) || !Text(m.Source, 128) || !double.IsFinite(m.Value) || m.At.Offset != TimeSpan.Zero || m.At > report.CreatedUtc.AddMinutes(1)))
        { throw new InvalidDataException("Báo cáo chẩn đoán không hợp lệ hoặc vượt giới hạn."); }
        if (report.Hardware is null || report.Hardware.Length > 8) { throw new InvalidDataException("HardwareReportLimit"); }
        foreach (var result in report.Hardware)
        {
            if (result is null || result.Plan is null) { throw new InvalidDataException("HardwareReportMissing"); } result.Plan.Validate(); result.Storage?.Validate();
            if (result.EngineVersion is < 1 or > 3 || result.WorkerPeakPrivateBytes < 0 || result.UiPrivateBefore < 0 || result.UiPrivateAfter < 0 || !double.IsFinite(result.WorkerMeanCpuPercent) || result.WorkerMeanCpuPercent is < 0 or > 100 || result.MemoryCoveredBytes < 0 || result.MemoryCoveredBytes > result.Plan.MemoryMiB * 1048576L || result.Storage is not null && !result.Plan.StorageBenchmark || result.State == "Completed" && result.EngineVersion >= 2 &&
                (result.Plan.Component == HardwareComponent.Ram && result.MemoryCoveredBytes != result.Plan.MemoryMiB * 1048576L || result.Plan.VramMiB > 0 && result.VerifiedUnits < result.Plan.VramMiB * 1048576L ||
                 result.Plan.StorageBenchmark && (result.Storage is not { RandomReads: 1024 } storage || storage.WrittenBytes != result.Plan.DiskMiB * 1048576L || storage.ReadBytes != storage.WrittenBytes || storage.WriteSeconds <= 0 || storage.ReadSeconds <= 0 || storage.RandomSeconds <= 0))) { throw new InvalidDataException("HardwareResourcesInvalid"); }
            if (result.StartedUtc.Offset != TimeSpan.Zero || result.StartedUtc > report.CreatedUtc.AddMinutes(1) || result.State is not ("Completed" or "Partial" or "Cancelled" or "Attention") || result.State == "Completed" && (!result.CleanupConfirmed || result.ForcedWorkerStop || result.Errors != 0 || result.VerifiedUnits == 0) || !Text(result.Reason, 2048) || !Text(result.Unit, 32) || !double.IsFinite(result.WorkloadSeconds) || result.WorkloadSeconds is < 0 or > 1810 || !double.IsFinite(result.ElapsedSeconds) || result.ElapsedSeconds is < 0 or > 1900 || result.VerifiedUnits < 0 || result.Errors < 0 ||
                result.Points is null || result.Points.Length > 256 || result.Points.Zip(result.Points.Skip(1)).Any(pair => pair.First is not null && pair.Second is not null && pair.First.Seconds > pair.Second.Seconds) || result.Points.Any(p => p is null || !double.IsFinite(p.Seconds) || p.Seconds is < 0 or > 1900 || p.Stage is not ("Before" or "Load" or "After") ||
                    !Text(p.TemperatureSource, 64) || p.VerifiedUnits < 0 || p.Errors < 0 || p.WorkerPrivateBytes < 0 || p.UtilizationPercent is { } load && (!double.IsFinite(load) || load is < 0 or > 100) || new[] { p.TemperatureC, p.MemoryTemperatureC, p.PowerW, p.ClockMhz }.Any(v => v is { } d && (!double.IsFinite(d) || d < 0 || d > 100000))))
            { throw new InvalidDataException("HardwareReportRejected"); }
        }
        if (report.Latency is { } latency) { LatencyProtocol.Validate(latency, latency.Nonce); }
        if (report.Logs is { } logs)
        {
            if (logs.Events is null || logs.Channels is null || logs.Events.Count > 4000 || logs.Channels.Count > 16 || !Text(logs.Coverage, 4096) ||
                logs.WindowStartUtc is not { } start || logs.WindowEndUtc is not { } end || start >= end || (end - start).TotalDays > 31 || end > report.CreatedUtc.AddMinutes(1) ||
                logs.Channels.Any(c => c is null || !WindowsDiagnosticEvents.AllChannels.Contains(c.Channel)) || logs.Channels.Select(c => c.Channel).Distinct().Count() != logs.Channels.Count ||
                logs.Events.Any(e => e is null || !WindowsDiagnosticEvents.AllChannels.Contains(e.Channel) || !Text(e.Provider, 256) || e.Id is < 0 or > 65535 ||
                    e.At < start || e.At > end || e.At.Offset != TimeSpan.Zero || e.Application is not null && WindowsDiagnosticEvents.SafeName(e.Application) != e.Application ||
                    e.Module is not null && WindowsDiagnosticEvents.SafeName(e.Module) != e.Module || e.Subject is not null && WindowsDiagnosticEvents.SafeName(e.Subject) != e.Subject ||
                    e.SubjectKey is not null && (e.SubjectKey.Length != 64 || !e.SubjectKey.All(char.IsAsciiHexDigit)) || e.ErrorCode is not null && WindowsDiagnosticEvents.HexCode(e.ErrorCode) != e.ErrorCode))
            { throw new InvalidDataException("Phạm vi nhật ký trong báo cáo không hợp lệ."); }
        }
    }
    internal static byte[] Encode(DiagnosticsReport report)
    {
        Validate(report);
        var payload = JsonSerializer.Serialize(report, Options);
        var digest = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(payload)));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new DiagnosticsReportEnvelope(1, payload, digest), Options);
        if (bytes.Length > MaximumBytes) { throw new InvalidDataException("Báo cáo vượt 4 MiB; giảm phạm vi trước khi lưu."); }
        return bytes;
    }
    internal static DiagnosticsReport Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 2 or > MaximumBytes) { throw new InvalidDataException("Kích thước báo cáo không hợp lệ."); }
        RejectDuplicateProperties(bytes);
        var envelope = JsonSerializer.Deserialize<DiagnosticsReportEnvelope>(bytes, Options) ?? throw new InvalidDataException("Thiếu báo cáo.");
        if (envelope.Schema != 1 || envelope.Payload is null || envelope.Sha256 is null || envelope.Sha256.Length != 64 ||
            Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(envelope.Payload))) != envelope.Sha256)
        { throw new InvalidDataException("Báo cáo đã đổi hoặc bị hỏng. Checksum không phải chữ ký xác thực tác giả."); }
        RejectDuplicateProperties(System.Text.Encoding.UTF8.GetBytes(envelope.Payload));
        var report = JsonSerializer.Deserialize<DiagnosticsReport>(envelope.Payload, Options) ?? throw new InvalidDataException("Thiếu nội dung."); Validate(report); return report;
    }
    private static void RejectDuplicateProperties(ReadOnlySpan<byte> data)
    {
        var reader = new Utf8JsonReader(data, new JsonReaderOptions { MaxDepth = 16 });
        var scopes = new Stack<HashSet<string>>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.StartObject) { scopes.Push(new(StringComparer.Ordinal)); }
            else if (reader.TokenType == JsonTokenType.EndObject) { scopes.Pop(); }
            else if (reader.TokenType == JsonTokenType.PropertyName && !scopes.Peek().Add(reader.GetString()!)) { throw new InvalidDataException("Báo cáo có trường trùng."); }
        }
    }
    internal static async Task SaveNewAsync(string path, DiagnosticsReport report, CancellationToken token)
    {
        if (!path.EndsWith(".nxdiag", StringComparison.OrdinalIgnoreCase)) { throw new IOException("Chọn tệp .nxdiag mới."); }
        var bytes = Encode(report);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
        await stream.WriteAsync(bytes, token); await stream.FlushAsync(token);
    }
    internal static async Task<DiagnosticsReport> OpenAsync(string path, CancellationToken token)
    {
        if (!path.EndsWith(".nxdiag", StringComparison.OrdinalIgnoreCase) || (File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) { throw new IOException("Chỉ mở báo cáo .nxdiag thường."); }
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        if (stream.Length is < 2 or > MaximumBytes) { throw new InvalidDataException("Báo cáo vượt giới hạn."); }
        var bytes = new byte[(int)stream.Length]; await stream.ReadExactlyAsync(bytes, token); return Decode(bytes);
    }
    internal static string Compare(DiagnosticsReport before, DiagnosticsReport after)
    {
        Validate(before); Validate(after);
        var lines = new List<string> { $"Trước {before.CreatedUtc.ToLocalTime():dd/MM HH:mm} → Sau {after.CreatedUtc.ToLocalTime():dd/MM HH:mm}",
            "Thay đổi số đo không tự chứng minh tối ưu có hiệu quả; cần cùng máy, tác vụ và điều kiện. Tệp nhập không phải bằng chứng có chữ ký." };
        if (before.Latency is { } a && after.Latency is { } b)
        {
            var compatible = a.Complete && b.Complete && a.RequestedDurationSeconds == b.RequestedDurationSeconds && a.Schema == b.Schema &&
                a.IsrClassesComplete == b.IsrClassesComplete && a.IsrClasses.Select(c => c.Opcode).Distinct().Order().SequenceEqual(b.IsrClasses.Select(c => c.Opcode).Distinct().Order());
            lines.Add(compatible ? "Hai lượt ETW tương đương về thời lượng và phạm vi phân loại; điều kiện tải chưa được xác nhận." : "Phạm vi/thời lượng/chất lượng ETW khác nhau: không xếp hạng trước–sau.");
            lines.Add($"DPC cực đại {a.HighestDpcUs:N2} → {b.HighestDpcUs:N2} µs; ISR {a.HighestIsrUs:N2} → {b.HighestIsrUs:N2} µs; hard fault {a.HardFaults:N0} → {b.HardFaults:N0}.");
        }
        if (before.Logs is { } x && after.Logs is { } y)
        {
            var comparable = x.WindowStartUtc is { } xs && x.WindowEndUtc is { } xe && y.WindowStartUtc is { } ys && y.WindowEndUtc is { } ye &&
                Math.Abs(((xe - xs) - (ye - ys)).TotalSeconds) < 1 && x.Channels.SequenceEqual(y.Channels) && !x.Truncated && !y.Truncated && !x.MissingChannel && !y.MissingChannel;
            lines.Add($"Nhật ký {x.Events.Count} → {y.Events.Count} bản ghi" + (comparable ? "; cùng độ dài cửa sổ/kênh, vẫn có thể chồng sự kiện lịch sử." : "; phạm vi/coverage khác nhau, không suy số lỗi tăng/giảm."));
            var known = x.Events.Select(e => (e.At, e.Channel, e.Provider, e.Id, e.Application, e.Module, e.ErrorCode, e.SubjectKey)).ToHashSet();
            lines.Add($"{y.Events.Count(e => !known.Contains((e.At, e.Channel, e.Provider, e.Id, e.Application, e.Module, e.ErrorCode, e.SubjectKey)))} bản ghi chưa có trong báo cáo trước; có thể do cửa sổ/nguồn đọc khác.");
        }
        foreach (var component in Enum.GetValues<HardwareComponent>())
        {
            var previous = before.Hardware.LastOrDefault(h => h.Plan.Component == component); var current = after.Hardware.LastOrDefault(h => h.Plan.Component == component);
            if (previous is null || current is null) { continue; }
            var comparable = previous.EngineVersion == current.EngineVersion && previous.Plan == current.Plan && previous.State == "Completed" && current.State == "Completed" && previous.CleanupConfirmed && current.CleanupConfirmed && !previous.ForcedWorkerStop && !current.ForcedWorkerStop;
            lines.Add($"{component}: {previous.VerifiedUnits:N0} → {current.VerifiedUnits:N0} {current.Unit} đã kiểm; sai khác {previous.Errors:N0} → {current.Errors:N0}. " +
                (comparable ? "Cùng kế hoạch bài thử; vẫn phải đối chiếu điều kiện/nhiệt đầu vào và phiên bản." : "Kế hoạch/chất lượng khác nhau, không xếp hạng hiệu năng trước–sau."));
        }
        foreach (var group in after.Checks.GroupBy(c => c.Group)) { lines.Add($"{group.Key}: {group.Count(c => c.State == "Attention")} mục cần xem; đối chiếu bằng chứng từng mục, không phải điểm sức khỏe."); }
        return string.Join("\n\n", lines);
    }
}

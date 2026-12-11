using Nexalyt.Contracts;
using Nexalyt.Domain;
namespace Nexalyt.Desktop;

internal sealed record DiagnosticConclusion(string Title, string Meaning, string Evidence, string NextStep, string Verify, string Limits, int Priority, int Tool);
internal sealed record DiagnosticTimeContext(DateTimeOffset FromUtc, DateTimeOffset ToUtc, long Dpc, long Isr, double PeakUs, string? Driver,
    long HardFaults, string? FaultProcess, string? CpuProcess, double? CpuPercent, double? SystemCpuPercent, double? RamPercent,
    IReadOnlyList<WindowsDiagnosticEvent> Events, int MatchedEvents, string Relationship, string Coverage)
{
    public string TimeLabel => $"{FromUtc.ToLocalTime():HH:mm:ss} · {PeakUs:N1} µs · {MatchedEvents} sự kiện gần mốc";
    public DateTimeOffset? CpuFromUtc { get; init; }
    public DateTimeOffset? CpuToUtc { get; init; }
}

// Local deterministic interpretation only. No data acquisition, API, AI, repair,
// universal DPC thresholds, FPS promises or inference of cause from coincidence.
internal static class DiagnosticInsights
{
    internal static DiagnosticConclusion Windows(IReadOnlyList<DiagnosticFinding> findings, DiagnosticEventBatch? logs)
    {
        var issue = findings.Where(f => f.IsSystemIssue).OrderByDescending(f => f.Priority).FirstOrDefault();
        var limits = logs is null ? "Nhật ký chưa đọc." : logs.Truncated || logs.MissingChannel ? "Nhật ký chỉ bao phủ một phần." : "Chỉ bao phủ nguồn và khoảng thời gian đã đọc.";
        limits += " Nhiều kênh có thể ghi cùng một sự cố; số nhóm không phải số sự cố độc lập.";
        return issue is null
            ? new("Chưa có bằng chứng đủ để khoanh vùng", "Chưa thấy dấu hiệu theo các nguồn đã có; không phải xác nhận máy không lỗi.", limits,
                "Chạy kiểm tra đúng lúc xuất hiện triệu chứng; nếu game giật, dùng Gaming Lab.", "Lặp lại cùng thao tác và ghi thời điểm để đối chiếu.", "Chưa đo độ trễ phản hồi đầu vào hoặc mọi thiết bị.", 0, -1)
            : new(issue.Title, issue.Summary, issue.Evidence, issue.FirstStep, issue.Verify, limits + " " + issue.Missing, issue.Priority, DiagnosticsViewModel.ToolFor(issue.Rule));
    }
    internal static DiagnosticConclusion Latency(LatencyReport report, DiagnosticEventBatch? logs, IReadOnlyList<MetricObservation>? resources = null)
    {
        LatencyProtocol.Validate(report, report.Nonce);
        var rows = Timeline(report, logs, resources);
        var peak = report.Modules.OrderByDescending(row => row.MaximumUs).FirstOrDefault();
        var highest = Math.Max(report.HighestDpcUs, report.HighestIsrUs);
        var cpu = report.CpuActivity.OrderByDescending(row => row.CpuPercent).FirstOrDefault();
        var fault = report.Processes.OrderByDescending(row => row.HardFaults).FirstOrDefault();
        var limits = (report.Complete ? "Nguồn ETW đã kết thúc đủ thời gian trong giới hạn đã kiểm tra." : "Phiên đo chỉ có kết quả một phần; không suy rộng toàn máy.") +
            (report.CpuCoveragePartial ? " CPU tiến trình chỉ xếp hạng phần đã đọc, không phải toàn máy." : "") +
            (report.ClockDiscontinuous ? " Đồng hồ thay đổi trong phiên; không ghép thời gian Windows." : " Thời gian ETW/Windows là đối chiếu gần mốc, chưa hiệu chuẩn độ lệch.") +
            " DPC/ISR không phải độ trễ chuột; hard page fault không chứng minh RAM hỏng. Không tự tắt driver hoặc ứng dụng.";
        var title = highest > 0 ? peak is null ? "Có hoạt động driver chưa xác định được tên" : peak.Module + " có lượt DPC/ISR dài nhất trong phần đã ánh xạ"
            : report.HardFaults > 0 ? "Có đọc trang nhớ từ lưu trữ trong phiên" : "Chưa có dấu hiệu đủ để chỉ ra tác nhân gây chậm";
        var evidence = $"DPC cao nhất {report.HighestDpcUs:N2} µs; ISR cao nhất {report.HighestIsrUs:N2} µs; hard page fault {report.HardFaults:N0}.";
        if (peak is not null && peak.MaximumUs < highest) { evidence += " Lượt dài nhất toàn phiên chưa ánh xạ được driver; không gán cho driver đứng đầu bảng."; }
        if (cpu is not null) { evidence += $" Trong mẫu CPU đã đọc: {cpu.Process} (PID {cpu.ProcessId}) đạt trung bình {cpu.CpuPercent:N1}% toàn năng lực CPU ở giây {cpu.FromSeconds:N1}–{cpu.ToSeconds:N1}."; }
        if (fault is not null) { evidence += $" {fault.Process} có {fault.HardFaults:N0} hard page fault trong phần đã gắn định danh."; }
        var nearby = rows.Sum(row => row.MatchedEvents);
        var meaning = nearby > 0 ? "Có nhật ký xuất hiện gần mốc hoạt động trong phiên; xem từng khoảng trước khi quy nguyên nhân. Một sự kiện có thể gần nhiều khoảng."
            : logs is null ? "Chưa có nhật ký để đối chiếu. Các bảng hiện là bằng chứng đo, chưa xác nhận tác nhân gây giật."
            : "Chưa ghép được sự kiện lỗi trong phần nhật ký và thời gian đang có; không loại trừ lỗi ngoài phạm vi.";
        return new(title, meaning, evidence,
            "Chọn khoảng trùng lúc bạn thấy chậm, xem driver/CPU tiến trình và lỗi gần đó. Chỉ thay một yếu tố sau khi có thêm bằng chứng.",
            "Đo lại cùng thao tác, cùng thời lượng; so mức tái diễn và nguồn dữ liệu. Không kết luận từ một lần cực đại.", limits, report.Complete ? 1 : 0, 2);
    }
    internal static IReadOnlyList<DiagnosticTimeContext> Timeline(LatencyReport report, DiagnosticEventBatch? logs, IReadOnlyList<MetricObservation>? resources = null)
    {
        LatencyProtocol.Validate(report, report.Nonce);
        var result = new List<DiagnosticTimeContext>(report.Timeline.Length);
        foreach (var row in report.Timeline)
        {
            var from = report.StartedUtc.AddSeconds(row.Second); var endSeconds = Math.Min(report.DurationSeconds, row.Second + (double)report.TimelineBucketSeconds); var to = report.StartedUtc.AddSeconds(endSeconds);
            var matches = report.ClockDiscontinuous || logs is null ? [] : logs.Events.Where(e => WindowsDiagnosticEvents.Category(e) is not null &&
                e.At >= from.AddSeconds(-2) && e.At <= to.AddSeconds(2) && e.At <= DateTimeOffset.UtcNow &&
                logs.WindowStartUtc is { } start && logs.WindowEndUtc is { } end && e.At >= start && e.At <= end)
                .DistinctBy(e => (e.At, e.Channel, e.Provider, e.Id, e.Application, e.Module, e.ErrorCode, e.SubjectKey ?? e.Subject)).OrderBy(e => e.At).ToArray();
            var covered = !report.ClockDiscontinuous && logs is { MissingChannel: false, Truncated: false, WindowStartUtc: { } ws, WindowEndUtc: { } we } && ws <= from.AddSeconds(-2) && we >= to.AddSeconds(2);
            var cpu = report.CpuActivity.Where(p => p.FromSeconds < endSeconds && p.ToSeconds > row.Second).OrderByDescending(p => Math.Min(p.ToSeconds, endSeconds) - Math.Max(p.FromSeconds, row.Second)).ThenByDescending(p => p.CpuPercent).FirstOrDefault();
            double? Reading(string id)
            {
                if (report.ClockDiscontinuous) { return null; }
                var samples = (resources ?? []).Where(o => o.Capability.MetricId == id && o.Measurement.Quality == MeasurementQuality.Measured && o.Measurement.Unit == "%" &&
                    o.Measurement.Value is { } number && double.IsFinite(number) && number is >= 0 and <= 100 && o.Measurement.TimestampUtc >= from && o.Measurement.TimestampUtc <= to).Select(o => o.Measurement.Value!.Value).ToArray();
                return samples.Length > 0 ? samples.Max() : null;
            }
            var relationship = matches.Length > 0 ? "Cùng khoảng thời gian gần đó; chưa chứng minh quan hệ nhân quả."
                : "Chưa có sự kiện phù hợp trong phần nguồn đã đọc; không loại trừ lỗi.";
            var coverage = covered ? "Nhật ký bao phủ khoảng đối chiếu ±2 giây." : "Nhật ký thiếu hoặc không bao phủ trọn khoảng ±2 giây; cần đọc lại theo yêu cầu.";
            if (report.ClockDiscontinuous) { coverage = "Đồng hồ không liên tục; đã ngừng ghép sự kiện và số đo UTC."; }
            if (report.TimelineTruncated) { coverage += " Dòng thời gian có phần chưa giữ lại."; }
            result.Add(new(from, to, row.DpcCount, row.IsrCount, Math.Max(row.HighestDpcUs, row.HighestIsrUs), row.PeakDriver, row.HardFaults,
                row.Process is null ? null : $"{row.Process} · PID {row.ProcessId} · phiên {row.ProcessInstance}",
                cpu is null ? null : $"{cpu.Process} · PID {cpu.ProcessId}", cpu?.CpuPercent,
                Reading("cpu.utilization"), Reading("memory.physical.used.percent"), matches.Take(8).ToArray(), matches.Length, relationship, coverage + (cpu is null ? "" : $" CPU là trung bình mẫu {cpu.FromSeconds:N2}–{cpu.ToSeconds:N2}s, không phải CPU tức thời của khoảng đang xem."))
                { CpuFromUtc = cpu is null ? null : report.StartedUtc.AddSeconds(cpu.FromSeconds), CpuToUtc = cpu is null ? null : report.StartedUtc.AddSeconds(cpu.ToSeconds) });
        }
        return result;
    }
}

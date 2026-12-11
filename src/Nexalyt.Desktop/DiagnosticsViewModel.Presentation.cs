using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;
namespace Nexalyt.Desktop;

// Presentation reads only data already admitted by diagnostics. It never acquires data.
internal sealed partial class DiagnosticsViewModel
{
    private CancellationTokenSource? _reading;
    private bool _readFailed, _latencyBusy, _checkAgain;
    private DateTimeOffset _presentationAt;
    private double? _snapshotCpu, _snapshotRam;
    private DiagnosticTimeContext? _selectedInterval;
    internal const int WindowsRefreshSection = 0; // Maintenance.ShowSection(0) opens the actual RefreshHost.
    public bool IsReading => _busy;
    public bool HasResults => _analysisAt != default;
    public bool CanMeasure => CanRead;
    public IReadOnlyList<int> LogDays { get; } = [1, 7, 30];
    public int SelectedLogDays
    {
        get => LogScope.Days;
        set { if (!CanRead || !LogDays.Contains(value) || value == LogScope.Days) { return; } LogScope = new(value); Changed(); }
    }
    public IReadOnlyList<DiagnosticFinding> DisplayIssues => VisibleSystemFindings.Where(f => f.IsSystemIssue).ToArray();
    public IReadOnlyList<DiagnosticFinding> DisplayNotes => VisibleSystemFindings.Where(f => !f.IsSystemIssue).ToArray();
    public string IssueHeading => $"Vấn đề cần chú ý ({DisplayIssues.Count})";
    public bool HasDisplayIssues => DisplayIssues.Count > 0;
    public bool HasNotes => SystemFindings.Any(f => !f.IsSystemIssue);
    public bool HasFilteredOutIssues => HasResults && !HasNoIssues && DisplayIssues.Count == 0;
    public bool HasNoIssues => HasResults && !SystemFindings.Any(f => f.IsSystemIssue);
    public bool HasReadNotice => _readFailed;
    public string ReadNotice => _readFailed ? EventStatus : "";
    private bool Expired => HasResults && (_presentationAt < _analysisAt || _presentationAt - _analysisAt > TimeSpan.FromMinutes(5));
    private bool LogWindowValid => _events is { WindowStartUtc: { } start, WindowEndUtc: { } end } &&
        start < end && end <= _analysisAt && _analysisAt - end <= TimeSpan.FromMinutes(5);
    internal int DisplayLevel => !HasResults ? -1 : _assessmentLevel > 0 ? _assessmentLevel :
        _readFailed || Expired || !LogWindowValid || _events?.PrimaryComplete != true ? -1 : 0;
    public bool HasResourceSnapshot => _snapshotCpu is not null || _snapshotRam is not null;
    public string GaugeTitle => IsReading ? "Đang kiểm tra" : DisplayLevel switch { >= 2 => "Ưu tiên", 1 => "Cần xem", 0 => "Chưa thấy lỗi", _ => "Chưa đủ dữ liệu" };
    public string GaugeCaption => IsReading ? "Đang đọc bằng chứng…" : !HasResults ? "Chờ kiểm tra" :
        SystemFindings.Count(f => f.IsSystemIssue) is > 0 and var count ? $"{count} dấu hiệu" : DisplayLevel == 0 ? "Nhật ký Windows đã kiểm tra" : _readFailed ? "Thử kiểm tra lại" : "Cần hoàn tất kiểm tra Windows";
    public string GaugeAccent => IsReading ? "#76D8E5" : DisplayLevel switch { >= 2 => "#EF98A3", 1 => "#F1C17D", 0 => "#78CDB2", _ => "#A7BBCF" };
    public double IndicatorAngle => DisplayLevel switch { >= 2 => 58, 1 => 0, 0 => -58, _ => -80 };
    public double IndicatorOpacity => DisplayLevel < 0 || IsReading ? 0 : 1;
    public double ArcOpacity => HasResults && !IsReading && DisplayLevel >= 0 ? 1 : .24;
    public string SnapshotLabel => !HasResults ? "Chỉ chạy khi bạn bấm kiểm tra" :
        (_readFailed || Expired ? "Kết quả trước · " : "Nhật ký Windows · ") + _analysisAt.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.CurrentCulture);
    public bool ShowRepairAction => !_importedReport && !_checkAgain && !_readFailed && !Expired && LogWindowValid && DisplayLevel > 0 &&
        SystemFindings.Any(f => f.IsSystemIssue && ToolFor(f.Rule) == 3 && f.LastObservedUtc is { } at && at <= _analysisAt && _analysisAt - at <= TimeSpan.FromHours(24));
    public string PrimaryActionText => ShowRepairAction ? "Kiểm tra & sửa lỗi" : "Kiểm tra Windows";
    public string PrimaryActionHint => ShowRepairAction ? "Mở Bảo trì hệ thống → Làm mới Windows. Chưa chạy sửa." : "Đọc lại 4 kênh nhật ký trong khoảng ngày đã chọn; không sửa Windows.";
    public string WindowsSummary => IsReading ? "Đang đọc…" : _readFailed ? "Chưa đọc được kết quả mới" : !HasResults ? "Chưa kiểm tra" : Expired ? "Kết quả lần kiểm tra trước" :
        SystemFindings.Count(f => f.Rule.StartsWith("WIN-", StringComparison.Ordinal)) is > 0 and var count ? $"{count} nhóm sự kiện cần xem" :
        !LogWindowValid || _events?.PrimaryComplete != true ? "Đã kiểm tra phần truy cập được" : "Chưa ghi nhận lỗi theo bộ lọc";
    private string ReadWindowLabel => _events is { WindowStartUtc: { } from, WindowEndUtc: { } to } && to > from ? $"{(to - from).TotalDays:0} ngày" : "Phạm vi đã đọc";
    public string LogSummary => _events is null ? "Nhật ký chưa đọc" : _readFailed ? "Giữ kết quả lần đọc trước" :
        !LogWindowValid ? "Lần đọc cũ hoặc thiếu mốc xác nhận" :
        _events.PrimaryComplete ? $"{ReadWindowLabel} · System / Application" : "Xem chi tiết từng kênh trong tùy chọn";
    public double WindowsCoveragePercent => _events is null ? 0 : _events.Channels.Count == 0 ?
        _events.MissingChannel || _events.Truncated ? 0 : 100 :
        _events.Channels.Where(c => c.Complete && WindowsDiagnosticEvents.AllChannels.Contains(c.Channel, StringComparer.Ordinal)).Select(c => c.Channel).Distinct(StringComparer.Ordinal).Count() * 100d / Math.Max(1, _events.Channels.Count);
    public string WindowsCoverageHint => _events?.Coverage ?? "Chưa đọc nhật ký Windows.";
    public string CpuLabel => _snapshotCpu is { } cpu ? $"CPU {cpu:N0}%" : "CPU —";
    public string RamLabel => _snapshotRam is { } ram ? $"RAM {ram:N0}%" : "RAM —";
    public double CpuBar => _snapshotCpu ?? 0;
    public double RamBar => _snapshotRam ?? 0;
    public string ResourceSummary => HasResults ? "Số đo tại lần kiểm tra" : "Chưa có số đo";
    public bool HasLatencyResult => _latency is not null && !_latencyBusy;
    public bool HasLatencyTimeline => HasLatencyResult && Timeline.Count > 0;
    public string LatencyStateTitle => _latencyBusy ? "Đang ghi nhận hoạt động driver" : "Sẵn sàng đo";
    public string LatencyStateHint => _latencyBusy ? "Tiếp tục tác vụ thường gây giật hoặc ngắt âm thanh. Có thể dừng bất cứ lúc nào." : "Chọn thời lượng rồi bấm Đo khi máy xuất hiện giật, rè âm thanh hoặc phản hồi chậm.";
    public string LatencyQualityLabel => _latency is null ? "" : _latency.Complete ? "Đủ thời gian" : "Một phần";
    public string LatencyQualityColor => _latency?.Complete == true ? "#77CADD" : "#F0C36A";
    public string LatencyToolLabel => LatencyConclusion?.Tool == 0 ? "Xem phần cứng" : "Xem Tổng quan";
    public string LatencyResultCaption => _latency is null ? "Chưa có lần đo" : (_latencyBusy ? "Kết quả lần trước · " : "Kết quả · ") + _latency.StartedUtc.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.CurrentCulture);
    public string LatencySummary => _latencyBusy ? "Đang đo…" : _latency is null ? "Sẵn sàng đo" : !_latency.Complete ? "Kết quả một phần" : "Đã đo · chưa kết luận nguyên nhân";
    public string LatencyBrief => _latencyBusy ? "Chờ kết quả lần đo mới" : _latency is null ? "Đo khi có giật, rè âm thanh hoặc phản hồi chậm" :
        $"DPC {_latency.HighestDpcUs:N1} µs · ISR {_latency.HighestIsrUs:N1} µs";
    public string LatencyCoverage => _latency is null ? "Chưa có lần đo" : $"Lần đo {_latency.StartedUtc.ToLocalTime():dd/MM HH:mm} · {_latency.DurationSeconds:N1}s";
    public DiagnosticTimeContext? SelectedInterval
    {
        get => _selectedInterval;
        set { _selectedInterval = value; Changed(); Changed(nameof(IntervalEvidence)); }
    }
    public string IntervalEvidence => SelectedInterval is not { } row ? "Chọn một khoảng để đối chiếu." :
        $"{row.FromUtc.ToLocalTime():HH:mm:ss}–{row.ToUtc.ToLocalTime():HH:mm:ss} · DPC {row.Dpc:N0} · ISR {row.Isr:N0} · cao nhất {row.PeakUs:N2} µs\n" +
        $"Driver: {row.Driver ?? "chưa ánh xạ"} · hard page fault {row.HardFaults:N0}\n" +
        (row.CpuProcess is null ? "Chưa có mẫu CPU tiến trình trong khoảng.\n" : $"{row.CpuProcess} · {row.CpuPercent:N1}% · cửa sổ trung bình {row.CpuFromUtc?.ToLocalTime():HH:mm:ss.fff}–{row.CpuToUtc?.ToLocalTime():HH:mm:ss.fff}\n") +
        (row.Events.Count == 0 ? "Chưa có sự kiện phù hợp trong phần đã đọc.\n" : string.Join("\n", row.Events.Select(e => $"{e.At.ToLocalTime():HH:mm:ss} · {e.Provider}/{e.Id} · {e.Details}")) + "\n") +
        row.Relationship + " " + row.Coverage;
    internal bool OpenWindowsRefresh(Action<int> navigate)
    {
        if (!CanRead || !ShowRepairAction) { return false; }
        navigate(WindowsRefreshSection); return true;
    }
    internal void ClearFilters() { SystemFilter = "Tất cả"; SystemSearch = ""; }
    internal void PrepareRecheck() { if (!CanRead) { return; } _checkAgain = true; NotifyPresentation(); }
    internal void CancelRead() => _reading?.Cancel();
    internal void BeginLatencyAttempt()
    {
        // A new attempt owns one coherent result: never mix a prior conclusion,
        // timeline or AI context with cleared metrics after cancellation/failure.
        FreshAdmission(); _latency = null; LatencyConclusion = null; Timeline = []; SelectedInterval = null;
        Changed(nameof(LatencyConclusion)); Changed(nameof(Timeline)); NotifyPresentation();
    }
    internal void SetLatencyBusy(bool busy) { _latencyBusy = busy; Changed(nameof(CanRead)); Changed(nameof(CanOpenTool)); NotifyPresentation(); }
    internal void RefreshPresentation(DateTimeOffset now) { _presentationAt = now; NotifyPresentation(); }
    private bool HasFreshVolumePair()
    {
        if (!HasFreshMetric("storage.volume.capacity") || !HasFreshMetric("storage.volume.available")) { return false; }
        var capacity = sources.Cards.First(c => c.Capability.MetricId == "storage.volume.capacity").NumericValue;
        var available = sources.Cards.First(c => c.Capability.MetricId == "storage.volume.available").NumericValue;
        return capacity > 0 && available >= 0 && available <= capacity;
    }
    private void CapturePresentation()
    {
        _presentationAt = _analysisAt; _checkAgain = false;
        double? Value(string id) => HasFreshMetric(id) ? sources.Cards.First(c => c.Capability.MetricId == id &&
            c.Quality == MeasurementQuality.Measured && c.Capability.Unit == "%" && c.NumericValue is >= 0 and <= 100 &&
            c.Observation is { } o && _analysisAt - o.Measurement.TimestampUtc is var age && age >= TimeSpan.Zero && age <= TimeSpan.FromSeconds(15)).NumericValue : null;
        _snapshotCpu = Value("cpu.utilization"); _snapshotRam = Value("memory.physical.used.percent");
    }
    private void NotifyPresentation()
    {
        foreach (var property in new[] { nameof(IsReading), nameof(CanMeasure), nameof(HasResults),
            nameof(IssueHeading), nameof(HasFilteredOutIssues), nameof(HasDisplayIssues), nameof(HasNotes), nameof(HasNoIssues), nameof(HasReadNotice), nameof(ReadNotice), nameof(GaugeTitle), nameof(GaugeCaption),
            nameof(GaugeAccent), nameof(IndicatorAngle), nameof(IndicatorOpacity), nameof(ArcOpacity), nameof(SnapshotLabel), nameof(ShowRepairAction),
            nameof(PrimaryActionText), nameof(PrimaryActionHint), nameof(WindowsCoveragePercent), nameof(WindowsCoverageHint), nameof(WindowsSummary), nameof(LogSummary), nameof(CpuLabel), nameof(RamLabel),
            nameof(CpuBar), nameof(RamBar), nameof(HasResourceSnapshot), nameof(ResourceSummary), nameof(LatencyResultCaption), nameof(LatencySummary), nameof(LatencyBrief), nameof(LatencyCoverage), nameof(HasLatencyResult), nameof(HasLatencyTimeline), nameof(LatencyStateTitle), nameof(LatencyStateHint), nameof(LatencyQualityLabel), nameof(LatencyQualityColor), nameof(LatencyToolLabel) }) { Changed(property); }
    }
}

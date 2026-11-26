using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Desktop;

internal sealed record GamingHardwareSummary(int Count, double? CpuMean, double? RamMean, double? GpuMean)
{
    public IReadOnlyList<GamingHardwarePoint> Timeline { get; init; } = [];
    public string CpuLoad => Percent(CpuMean);
    public string GpuLoad => Percent(GpuMean);
    public string RamLoad => Percent(RamMean);
    public string CpuThermal => Mean(point => point.CpuTemperature, "°C");
    public string GpuThermal => Mean(point => point.GpuTemperature, "°C");
    public string CpuClock => Clock();
    public string GpuSource => Timeline.FirstOrDefault(point => point.GpuSource is not null)?.GpuSource ?? "Chưa có nguồn";
    public string GpuClock => Mean(point => point.GpuClockMhz, "MHz");
    private string Clock() => Timeline.Any(point => point.CpuEffectiveMhz.HasValue)
        ? $"{Mean(point => point.CpuEffectiveMhz,"MHz")} hiệu dụng"
        : $"{Mean(point => point.CpuReportedMhz,"MHz")} Windows";
    public string CpuPower => Mean(point => point.CpuPower, "W");
    public string GpuPower => Mean(point => point.GpuPower, "W");
    public string RamCapacity => Capacity(point => point.RamUsed, point => point.RamTotal);
    public string VramCapacity => Capacity(point => point.VramUsed, point => point.VramTotal);
    private string Capacity(Func<GamingHardwarePoint, double?> used, Func<GamingHardwarePoint, double?> total)
    {
        var pairs = Timeline.Where(point => used(point).HasValue && total(point) is > 0).ToArray();
        return pairs.Length == 0 ? "N/A" : $"{pairs.Select(used).Average():0.#} / {pairs.Select(total).Average():0.#} GiB";
    }
    public string CpuDetails => Statistics("CPU toàn hệ thống", point => point.Cpu, "%") + "\n" +
        Statistics("Nhiệt CPU", point => point.CpuTemperature, "°C") + "\n" + Statistics("Công suất CPU", point => point.CpuPower, "W");
    public string GpuDetails => GpuSource + "\n" + Statistics("GPU toàn hệ thống", point => point.Gpu, "%") + "\n" +
        Statistics("Nhiệt GPU", point => point.GpuTemperature, "°C") + "\n" + Statistics("Công suất GPU", point => point.GpuPower, "W") +
        "\nChưa ánh xạ adapter với tiến trình game.";
    public string RamDetails => Statistics("RAM đã dùng", point => point.RamUsed, "GiB") + "\n" +
        Statistics("VRAM đã dùng của GPU được chọn", point => point.VramUsed, "GiB");
    private string Statistics(string label, Func<GamingHardwarePoint, double?> select, string unit)
    {
        var values = Timeline.Select(select).OfType<double>().ToArray();
        return values.Length == 0 ? $"{label} · N/A — phiên không có mẫu hợp lệ." :
            $"{label} · {values.Length}/{Count} mẫu · Min {values.Min():0.#} / TB {values.Average():0.#} / Max {values.Max():0.#} {unit}";
    }
    private string Mean(Func<GamingHardwarePoint, double?> select, string unit) =>
        Timeline.Select(select).Average() is { } mean ? $"{mean:0.#} {unit}".TrimEnd() : "N/A";
    private static string Percent(double? value) => value is { } percent ? $"{percent:0.#}%" : "N/A";
    public string Text => Count == 0 ? "Không có mẫu phần cứng đồng thời."
        : $"{Count} mẫu hệ thống · CPU {Percent(CpuMean)} · RAM {Percent(RamMean)} · GPU hệ thống {Percent(GpuMean)}";
}

internal sealed record GamingStreamView(GameFrameSeries Stream, GameFrameMetrics? Metrics, bool UnlocatedLoss)
{
    public string Label => Stream.Label;
    public string Fps => Metrics is { } m ? $"{m.AverageFps:0.##}" : "N/A";
    public string OnePercentLow => Metrics?.OnePercentLow is { } value ? $"{(Metrics.PercentilesAreApproximate ? "≈ " : "")}{value:0.##}" : "N/A";
    public string Percentiles => Metrics is { HasPercentiles: true } m ? $"{(m.PercentilesAreApproximate ? "≈ " : "")}p50 {m.MedianMilliseconds:0.##} ms · p95 {m.P95Milliseconds:0.##} ms · p99 {m.P99Milliseconds:0.##} ms" : "";
    public string P99 => Metrics is { HasPercentiles: true } m ? $"{(m.PercentilesAreApproximate ? "≈ " : "")}{m.P99Milliseconds:0.##}" : "N/A";
    public string Stutters => !UnlocatedLoss && Metrics is { Intervals: >= 31 } m ? $"{m.StutterCandidates}" : "N/A";
    public string Details => Metrics is { } m
        ? $"{m.Intervals:N0} khoảng ứng dụng · {m.DurationSeconds:0.0} s hợp lệ · {Stream.NotDisplayed:N0} không hiển thị · {Stream.Generated:N0} tạo thêm · {Stream.FrameTypeUnknown + Stream.Excluded:N0} loại khỏi phép tính"
        : "Luồng chưa có đủ khoảng khung hình hợp lệ.";
}

internal sealed record GamingSessionView(string Name, string Source, GamingTrace Trace, GamingStreamView[] Streams,
    GamingHardwareSummary Hardware, DateTimeOffset At)
{
    public IReadOnlyList<GamingProcessPoint> Processes { get; init; } = [];
    public long? CaptureStart { get; init; }
    public string? EndEvent { get; init; }
    public string? ImportName { get; init; }
    public string? AnalysisRange { get; init; }
    public string DisplayName => ImportName ?? Name;
    public string Label => $"{At:HH:mm:ss} · {DisplayName} · {Source}";
    public string LossLabel => Trace.HasKnownLoss ? "Có mất dữ liệu"
        : Trace.HasPreStopEtwSnapshot ? "ETW 0 trước Stop"
        : Trace.EventsLost is not null && Trace.BuffersLost is not null && Trace.OverflowedPresents is not null ? "Không báo mất" : "Thiếu bộ đếm";
    public string Quality => Trace.LimitReached ? "Một phần dữ liệu: chạm giới hạn dòng."
        : Trace.HasKnownLoss || Trace.HasPreStopEtwSnapshot
            ? $"ETW {(Trace.HasPreStopEtwSnapshot ? "kiểm tra trước Stop: " : "")}{LossCount(Trace.EventsLost)} sự kiện mất, {LossCount(Trace.BuffersLost)} buffer mất, {LossCount(Trace.OverflowedPresents)} present tràn."
        : Trace.EventsLost is not null && Trace.BuffersLost is not null && Trace.OverflowedPresents is not null
            ? "Các mẫu không báo mất sự kiện ETW."
            : "Nguồn này không cung cấp đủ bộ đếm mất sự kiện ETW.";

    private static string LossCount(uint? count) => count?.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) ?? "N/A";
}

internal sealed record GamingComparisonRow(string Label, string Current, string Previous, string Delta, int Direction);

internal sealed record GamingTraceFile(string Name, string Path);

internal sealed class GamingLabViewModel : INotifyPropertyChanged
{
    private const int RetainedSessions = 4;
    private const int MaximumProcessSamples = GamingCapture.MaximumCaptureSeconds / 2 + 2;
    private readonly List<(long Timestamp, ProcessResourceRow[] Rows)> _processSamples = [];
    private readonly List<(long Timestamp, double? Temperature, double? Power, double? Clock)> _intelSamples = [];
    private readonly List<(long Started, long Completed, GamingHardwarePoint Point, string? Alias, bool Ambiguous)> _hardwareSamples = [];
    private long _lastHardwareSample, _lastIntelSample;
    private string? _stopEvent;
    private GamingTraceFile? _selectedTrace;
    public IReadOnlyList<GamingTraceFile> FolderTraces { get; private set; } = [];
    public string? TraceFolderName { get; private set; }
    public bool HasFolderTraces => FolderTraces.Count > 0;
    public GamingTraceFile? SelectedTrace
    {
        get => _selectedTrace;
        set { _selectedTrace = value; Notify(); Notify(nameof(CanOpenSelectedTrace)); }
    }
    public bool CanOpenSelectedTrace => CanOperate && SelectedTrace is not null;
    private int _captureDuration = 60;
    public int CaptureDuration
    {
        get => _captureDuration;
        set
        {
            if (!GamingCapture.IsValidDuration(value) || value == _captureDuration) { return; }
            _captureDuration = value;
            Notify();
            Notify(nameof(DurationLabel));
        }
    }

    public string DurationLabel => CaptureDuration % 60 == 0 ? $"{CaptureDuration / 60} phút"
        : CaptureDuration < 60 ? $"{CaptureDuration} giây" : $"{CaptureDuration / 60} phút {CaptureDuration % 60} giây";

    private GamingStreamView? _selectedRange;
    private GamingSessionView? _rangeSession;
    public GamingStreamView? AnalysisStream => _selectedRange ?? Stream;
    public GamingSessionView? AnalysisSession => _rangeSession ?? Session;
    public bool CanChooseAnalysisRange => CanOperate && AnalysisDuration > 0;
    public double AnalysisDuration => Stream?.Stream.Timeline.LastOrDefault().EndSeconds ?? 0;
    public string AnalysisLabel => _rangeSession?.AnalysisRange ?? "Toàn phiên";

    internal string? SetAnalysisRange(double start, double end)
    {
        if (!CanChooseAnalysisRange || Session is not { } session || Stream is not { } stream ||
            !double.IsFinite(start) || !double.IsFinite(end) || start < 0 || end <= start || end > Math.Ceiling(AnalysisDuration * 100) / 100)
        { return $"Nhập khoảng từ 0 đến {AnalysisDuration:0.##} giây, với mốc cuối lớn hơn mốc đầu."; }
        if (stream.Stream.SelectRange(start, end, session.CaptureStart) is not { } selected)
        { return "Khoảng này không có khung hợp lệ."; }

        var metrics = selected.Calculate();
        if (metrics is { HasPercentiles: false })
        {
            start = selected.Timeline[0].StartSeconds;
            end = selected.Timeline[^1].EndSeconds;
        }
        var points = session.Hardware.Timeline.Where(point => point.Seconds >= start && point.Seconds <= end).ToArray();
        _selectedRange = new(selected, metrics, stream.UnlocatedLoss);
        _rangeSession = session with
        {
            AnalysisRange = $"{start:0.##}–{end:0.##} giây" +
                (metrics is { HasPercentiles: false } ? " · Theo cụm thời gian" : ""),
            Hardware = new(points.Length, points.Average(point => point.Cpu), points.Average(point => point.Ram),
                points.Average(point => point.Gpu)) { Timeline = points },
            Processes = session.Processes.Where(sample => sample.Seconds >= start && sample.Seconds <= end).ToArray(),
        };
        NotifyAnalysis();
        return null;
    }

    internal void ClearAnalysisRange()
    {
        _selectedRange = null;
        _rangeSession = null;
        NotifyAnalysis();
    }

    private void NotifyAnalysis()
    {
        foreach (var property in new[] { nameof(AnalysisSession), nameof(AnalysisStream), nameof(AnalysisLabel), nameof(CanChooseAnalysisRange),
            nameof(Diagnosis), nameof(ResourceScope), nameof(HasEvidence), nameof(Spikes), nameof(FeaturedSpikes), nameof(ChartSpikes), nameof(SpikeStatus),
            nameof(FrameCoverage), nameof(QualityLevel), nameof(FeaturedProcesses), nameof(ProcessSampleLabel), nameof(ComparisonSummary),
            nameof(ComparisonRows), nameof(ChartReference) })
        { Notify(property); }
    }

    public bool HasOtherSessions => Sessions.Count > 1;
    public GamingSessionView[] OtherSessions => Sessions.Where(session => !ReferenceEquals(session, Session)).ToArray();
    public bool HasFrameChoices => (Session?.Streams.Length ?? 0) > 1 || (Comparison?.Streams.Length ?? 0) > 1;
    public bool HasCurrentFrameChoices => (Session?.Streams.Length ?? 0) > 1;
    public bool HasComparisonFrameChoices => (Comparison?.Streams.Length ?? 0) > 1;
    public bool HasComparison => Comparison is not null;
    public string ComparisonButtonLabel => Comparison is { } comparison ? $"So với {comparison.DisplayName} · {comparison.At:HH:mm:ss}" : "";
    public string SessionButtonLabel => Session is { } session ? $"{session.DisplayName} · {session.At:HH:mm:ss}" : "Chọn, so sánh hoặc nhập trace";
    public bool HasSession => Session is not null;
    internal bool IsCapturing => _captureStop is not null;
    public string ResourceScope => AnalysisSession is { } session ? $"{AnalysisLabel} · {session.Hardware.Count} mẫu · trung bình" : "Chưa có phiên";
    public string Diagnosis => GamingDiagnosis.Describe(AnalysisSession, AnalysisStream);
    public bool HasEvidence => AnalysisSession is not null && AnalysisStream?.Metrics is not null;
    public IReadOnlyList<GamingSpike> Spikes => GamingDiagnosis.Spikes(AnalysisSession, AnalysisStream);
    public IReadOnlyList<GameFrame>? ChartSpikes => Session?.Trace is { HasKnownLoss: false, LimitReached: false }
        ? AnalysisStream?.Metrics?.FirstSpikes : null;
    public string SpikeStatus => ChartSpikes is not { } spikes ? "Chưa đủ dữ liệu để đánh giá"
        : AnalysisStream?.Metrics is not { Intervals: >= 31 } ? "Cần ít nhất 31 khoảng hợp lệ"
        : spikes.Count == 0 ? (AnalysisStream?.Metrics?.StutterCandidates > 0 ? "Có đột biến · thiếu mốc chi tiết" : "Không có đột biến vượt ngưỡng") : $"Hiện {Math.Min(4, spikes.Count)} mốc lớn nhất · so với nhịp gần đó";
    public IReadOnlyList<GamingSpike> FeaturedSpikes => Spikes.Take(4).ToArray();
    private GamingProcessPoint? LatestProcessSample => AnalysisSession?.Processes is { Count: > 0 } samples ? samples[^1] : null;
    public IReadOnlyList<ProcessResourceRow> FeaturedProcesses => LatestProcessSample?.Rows.Take(5).ToArray() ?? [];
    public string ProcessSampleLabel => LatestProcessSample is { } sample
        ? $"Mẫu cuối · {sample.Seconds:0.0} s · RAM cư trú" : "Chưa có mẫu tiến trình cùng phiên";
    public string FrameCoverage => AnalysisStream?.Metrics is { } metrics
        ? $"{metrics.Intervals:N0} khoảng khung hợp lệ" : "Chưa có dữ liệu";
    public string QualityLevel => Session is not { } session || AnalysisStream?.Metrics is not { } metrics ? "Chưa có dữ liệu"
        : session.Trace.HasKnownLoss || session.Trace.LimitReached || metrics.Intervals < 31 ? "Hạn chế"
        : session.Trace.EventsLost is null || session.Trace.BuffersLost is null || session.Trace.OverflowedPresents is null
            ? "Chưa đủ dữ liệu về mất sự kiện" : "Đủ dữ liệu để đối chiếu";
    private bool ComparableStreams => _selectedRange is null && !ReferenceEquals(Session, Comparison) && Stream is { Metrics: not null } current &&
        OtherStream is { Metrics: not null } previous &&
        string.Equals(current.Stream.Application, previous.Stream.Application, StringComparison.OrdinalIgnoreCase) &&
        Session?.Trace is { HasKnownLoss: false, LimitReached: false } &&
        Comparison?.Trace is { HasKnownLoss: false, LimitReached: false };

    public GameFrameSeries? ChartReference => ComparableStreams && Session?.CaptureStart.HasValue == Comparison?.CaptureStart.HasValue
        ? OtherStream?.Stream : null;

    public GamingComparisonRow[] ComparisonRows
    {
        get
        {
            var current = AnalysisStream;
            var previous = OtherStream;
            var comparable = ComparableStreams;
            var approximate = current?.Metrics?.PercentilesAreApproximate == true || previous?.Metrics?.PercentilesAreApproximate == true;
            return
            [
                Compare("FPS trung bình", current?.Metrics?.AverageFps, previous?.Metrics?.AverageFps, "FPS", true, comparable),
                Compare("1% Low", current?.Metrics?.OnePercentLow, previous?.Metrics?.OnePercentLow, "FPS", true, comparable, approximate),
                Compare("P99 Frametime", current?.Metrics is { HasPercentiles: true } stats ? stats.P99Milliseconds : null, previous?.Metrics?.P99Milliseconds, "ms", false, comparable, approximate),
                Compare("Stutter", StutterCount(current), StutterCount(previous), "lần", false, comparable),
            ];
        }
    }

    private static double? StutterCount(GamingStreamView? stream) =>
        stream is { UnlocatedLoss: false, Metrics: { Intervals: >= 31 } metrics } ? metrics.StutterCandidates : null;

    private static GamingComparisonRow Compare(string label, double? current, double? previous, string unit, bool higherIsBetter, bool comparable, bool approximate = false)
    {
        var change = comparable ? current - previous : null;
        var percent = previous is > 0 && change is { } value ? $" ({value / previous.Value:+0.0%;-0.0%;0%})" : "";
        var prefix = approximate ? "≈ " : "";
        return new(label, current is { } left ? $"{prefix}{left:0.##} {unit}" : "N/A",
            previous is { } right ? $"{prefix}{right:0.##} {unit}" : "N/A",
            change is { } delta ? $"{prefix}{delta:+0.##;-0.##;0} {unit}{percent}" : "—",
            change switch { null or 0 => 0, > 0 => higherIsBetter ? 1 : -1, _ => higherIsBetter ? -1 : 1 });
    }

    public string SystemEvents => Session?.EndEvent ?? "Phiên này không có sự kiện vòng đời. Nhật ký Windows chưa được thu.";
    private readonly bool _captureInstalled = GamingCapture.Installed;
    private GamingTarget[] _targets = [];
    private GamingTarget? _target;
    private GamingSessionView? _session, _comparison;
    private GamingStreamView? _stream, _otherStream;
    private Task? _work;
    private TaskCompletionSource? _captureStop;
    private CancellationTokenSource? _import;
    private bool _pending, _closing, _captureBlocked, _captureReady, _permissionMissing;
    private string _status = "Chọn game hoặc mở một phiên.";

    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<GamingTarget> Targets => _targets;
    public ObservableCollection<GamingSessionView> Sessions { get; } = [];
    public bool CanOperate => !_pending && !_closing;
    public bool CanStart => CanOperate && _target is not null && _captureInstalled && _captureReady && !_captureBlocked;
    public bool PermissionMissing => _permissionMissing;
    public bool CanTryWithPermission => CanStart && _permissionMissing && GamingCapture.ElevatedRelayInstalled;
    public bool CanStop => _captureStop is { Task.IsCompleted: false };
    public string Status => _status;
    public string CaptureAvailability => _captureInstalled
        ? "Thu tối đa 60 phút. Kết quả phiên được giữ trong RAM."
        : "Bản EXE này chưa kèm bộ thu. Vẫn có thể nhập trace.";

    public GamingTarget? Target
    {
        get => _target;
        set { if (_target == value) { return; } _target = value; Notify(); Notify(nameof(CanStart)); Notify(nameof(CanTryWithPermission)); }
    }

    public GamingSessionView? Session
    {
        get => _session;
        set
        {
            if (ReferenceEquals(_session, value)) { return; }
            _session = value;
            if (ReferenceEquals(_comparison, value)) { Comparison = null; }
            Notify();
            Stream = ChooseStream(value);
            Notify(nameof(HasSession));
            Notify(nameof(SessionButtonLabel));
            NotifySessionChoices();
            Notify(nameof(Diagnosis)); Notify(nameof(ResourceScope));
            Notify(nameof(HasEvidence));
            Notify(nameof(Spikes)); Notify(nameof(FeaturedSpikes)); Notify(nameof(ChartSpikes)); Notify(nameof(SpikeStatus)); Notify(nameof(FrameCoverage)); Notify(nameof(QualityLevel));
            Notify(nameof(SystemEvents));
            Notify(nameof(FeaturedProcesses)); Notify(nameof(ProcessSampleLabel)); Notify(nameof(QualityLevel));
            Notify(nameof(ComparisonSummary)); Notify(nameof(ComparisonRows)); Notify(nameof(ChartReference));
        }
    }

    public GamingStreamView? Stream
    {
        get => _stream;
        set
        {
            if (ReferenceEquals(_stream, value)) { return; }
            _stream = value;
            ClearAnalysisRange();
            Notify();
            if (Comparison is not null) { OtherStream = ChooseStream(Comparison, value?.Stream.Application); }
            Notify(nameof(Diagnosis)); Notify(nameof(ResourceScope));
            Notify(nameof(HasEvidence));
            Notify(nameof(Spikes)); Notify(nameof(FeaturedSpikes)); Notify(nameof(ChartSpikes)); Notify(nameof(SpikeStatus)); Notify(nameof(FrameCoverage)); Notify(nameof(QualityLevel));
            Notify(nameof(ComparisonSummary)); Notify(nameof(ComparisonRows)); Notify(nameof(ChartReference));
        }
    }

    public GamingSessionView? Comparison
    {
        get => _comparison;
        set
        {
            if (ReferenceEquals(_comparison, value) || value is not null && ReferenceEquals(Session, value)) { return; }
            _comparison = value;
            Notify();
            OtherStream = ChooseStream(value, Stream?.Stream.Application);
            Notify(nameof(HasComparison));
            Notify(nameof(ComparisonButtonLabel));
            NotifyFrameChoices();
            Notify(nameof(ComparisonSummary)); Notify(nameof(ComparisonRows)); Notify(nameof(ChartReference));
        }
    }

    public GamingStreamView? OtherStream
    {
        get => _otherStream;
        set
        {
            if (ReferenceEquals(_otherStream, value)) { return; }
            _otherStream = value;
            Notify();
            Notify(nameof(ComparisonSummary)); Notify(nameof(ComparisonRows)); Notify(nameof(ChartReference));
        }
    }

    public string ComparisonSummary
    {
        get
        {
            if (_selectedRange is not null) { return "Đang phân tích một đoạn. Chọn Toàn phiên để so sánh hai lượt."; }
            if (Stream?.Metrics is not { } left || OtherStream?.Metrics is not { } right ||
                ReferenceEquals(Session, Comparison))
            { return "Chọn hai phiên khác nhau để đối chiếu."; }

            if (!string.Equals(Stream.Stream.Application, OtherStream.Stream.Application, StringComparison.OrdinalIgnoreCase))
            { return "Hai luồng thuộc ứng dụng khác nhau. Chọn cùng game để đối chiếu."; }
            if (left.PercentilesAreApproximate || right.PercentilesAreApproximate) { return "≈ Biểu thị phân vị và 1% Low xấp xỉ. Giữ cùng cảnh và cấu hình khi so sánh."; }
            var warning = Session?.Trace.HasKnownLoss == true || Comparison?.Trace.HasKnownLoss == true ||
                Session?.Trace.LimitReached == true || Comparison?.Trace.LimitReached == true
                ? " · Có phiên thiếu dữ liệu." : string.Empty;
            var low = left.OnePercentLow is { } a && right.OnePercentLow is { } b
                ? $" · 1% Low {a - b:+0.##;-0.##;0} FPS" : " · 1% Low chưa đủ mẫu";
            return $"Phiên đang xem − phiên đối chiếu: {left.AverageFps - right.AverageFps:+0.##;-0.##;0} FPS" + low + " · " +
                $"{left.P99Milliseconds - right.P99Milliseconds:+0.##;-0.##;0} ms p99{warning}. " +
                "Giữ cùng cảnh, cấu hình và thời lượng để đánh giá.";
        }
    }

    internal void EnableCapture() { _captureReady = true; Notify(nameof(CanStart)); Notify(nameof(CanTryWithPermission)); }

    internal Task RefreshTargetsAsync()
    {
        if (!CanOperate) { return Task.CompletedTask; }
        return BeginAsync(async () =>
        {
            var previous = Target;
            _targets = await Task.Run(GamingCapture.FindTargets);
            Notify(nameof(Targets));
            Target = _targets.FirstOrDefault(item => item == previous);
            SetStatus(_targets.Length == 0 ? "Chưa thấy tiến trình có cửa sổ. Mở game rồi làm mới." : "Chọn game đang chạy.");
        });
    }

    internal string BenchmarkFolder()
    {
        var documents = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
        if (!documents.StartsWith(@"C:\", StringComparison.OrdinalIgnoreCase)) { return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); }
        try
        {
            RequireLocalDirectory(documents);
            var app = Path.Combine(documents, "Nexalyt");
            var folder = Path.Combine(app, "Benchmarks");
            foreach (var entry in new[] { app, folder })
            {
                Directory.CreateDirectory(entry);
                RequireLocalDirectory(entry);
            }
            return folder;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            SetStatus("Không mở được thư mục Nexalyt mặc định. Bạn có thể chọn thư mục cục bộ khác.");
            return documents;
        }
    }

    internal Task LoadTraceFolderAsync(string path)
    {
        if (!CanOperate) { return Task.CompletedTask; }
        return BeginAsync(async () =>
        {
            var traces = await Task.Run(() =>
            {
                var folder = Path.GetFullPath(path);
                RequireLocalDirectory(folder);
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = false,
                    AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
                    IgnoreInaccessible = false
                };
                return Directory.EnumerateFiles(folder, "*.csv", options).Take(501)
                    .OrderBy(file => Path.GetFileName(file), StringComparer.CurrentCultureIgnoreCase)
                    .Select(file => new GamingTraceFile(Path.GetFileName(file), file)).ToArray();
            });
            if (_closing) { return; }
            TraceFolderName = new DirectoryInfo(path).Name;
            FolderTraces = traces.Take(500).ToArray();
            Notify(nameof(TraceFolderName));
            Notify(nameof(FolderTraces));
            Notify(nameof(HasFolderTraces));
            SelectedTrace = FolderTraces.Count == 1 ? FolderTraces[0] : null;
            SetStatus(traces.Length == 0 ? "Thư mục này không có tệp CSV."
                : traces.Length > 500 ? "Hiện tối đa 500 tệp. Với tệp khác, dùng Nhập từng tệp."
                : $"{traces.Length:N0} tệp CSV · chọn tệp để mở.");
        });
    }

    private static void RequireLocalDirectory(string path)
    {
        var root = Path.GetPathRoot(path);
        if (root is not { Length: 3 } || new DriveInfo(root).DriveType != DriveType.Fixed)
        { throw new InvalidDataException("Chọn thư mục cục bộ trên ổ cố định."); }
        for (var directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
        {
            if (File.GetAttributes(directory.FullName).HasFlag(FileAttributes.ReparsePoint))
            { throw new InvalidDataException("Không thể mở thư mục qua liên kết hoặc điểm chuyển hướng."); }
        }
    }

    internal Task ImportAsync(string path)
    {
        if (!CanOperate) { return Task.CompletedTask; }
        return BeginAsync(async () =>
        {
            using var cancellation = new CancellationTokenSource();
            _import = cancellation;
            SetStatus("Đang đọc trace…");
            var session = await Task.Run(async () =>
            {
                var fullPath = Path.GetFullPath(path);
                var root = Path.GetPathRoot(fullPath);
                if (root is not { Length: 3 } || new DriveInfo(root).DriveType != DriveType.Fixed ||
                    (File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
                { throw new InvalidDataException("Chỉ nhập tệp CSV trên ổ cố định cục bộ."); }
                RequireLocalDirectory(Path.GetDirectoryName(fullPath)!);
                using var file = File.Open(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (File.GetAttributes(file.SafeFileHandle).HasFlag(FileAttributes.ReparsePoint)) { throw new InvalidDataException("Trace phải là tệp cục bộ."); }
                if (file.Length > GamingTraceReader.MaximumImportBytes)
                { throw new InvalidDataException("Tệp trace lớn hơn giới hạn nhập 8 GiB."); }
                using var reader = new StreamReader(file);
                var trace = await GamingTraceReader.ReadAsync(reader, null, null, cancellation.Token).ConfigureAwait(false);
                return BuildSession(trace, "Trace nhập", new(0, null, null, null)) with { ImportName = Path.GetFileName(fullPath) };
            }, cancellation.Token);
            Publish(session);
        });
    }

    internal Task StartAsync(bool elevated = false)
    {
        if (!CanStart || elevated && !CanTryWithPermission || Target is not { } target) { return Task.CompletedTask; }
        _processSamples.Clear();
        _intelSamples.Clear();
        _hardwareSamples.Clear();
        _lastIntelSample = _lastHardwareSample = 0;
        _stopEvent = null;
        var duration = CaptureDuration;
        _captureStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var signal = _captureStop.Task;
        Notify(nameof(CanStop));
        return BeginAsync(async () =>
        {
            SetStatus("Đang bắt đầu thu khung hình cho " + target.Name + "…");
            var captured = await Task.Run(() => GamingCapture.RunAsync(target, duration, signal, elevated));
            SetPermissionMissing(false);
            var hardware = ReadHardware(captured.StartedAt, captured.EndedAt);
            if (_intelSamples.Count > 0 && hardware.Timeline.Count > 0)
            {
                var intel = _intelSamples.Where(sample => sample.Timestamp >= captured.StartedAt && sample.Timestamp <= captured.EndedAt)
                    .Select(sample => (Seconds: Stopwatch.GetElapsedTime(captured.StartedAt, sample.Timestamp).TotalSeconds, sample.Temperature, sample.Power, sample.Clock))
                    .ToArray();
                var next = 0;
                var merged = hardware.Timeline.Select(point =>
                {
                    while (next < intel.Length && intel[next].Seconds <= point.Seconds) { next++; }
                    if (next == 0 || point.Seconds - intel[next - 1].Seconds > 1.5) { return point; }
                    var sample = intel[next - 1];
                    return point with
                    {
                        CpuTemperature = sample.Temperature ?? point.CpuTemperature,
                        CpuPower = sample.Power ?? point.CpuPower,
                        CpuEffectiveMhz = sample.Clock,
                        IntelOffset = sample.Temperature.HasValue || sample.Power.HasValue || sample.Clock.HasValue ? point.Seconds - sample.Seconds : null,
                    };
                }).ToArray();
                hardware = hardware with { Timeline = Array.AsReadOnly(merged) };
            }
            if (captured.Trace.Streams.Any(stream => stream.IntervalCount > 0))
            {
                var session = await Task.Run(() => BuildSession(captured.Trace, "Live ETW", hardware));
                var processPoints = _processSamples.Where(sample => sample.Timestamp >= captured.StartedAt && sample.Timestamp <= captured.EndedAt)
                    .Select(sample => new GamingProcessPoint(Stopwatch.GetElapsedTime(captured.StartedAt, sample.Timestamp).TotalSeconds, sample.Rows))
                    .ToArray();
                Publish(session with
                {
                    CaptureStart = captured.StartedAt,
                    Processes = Array.AsReadOnly(processPoints),
                    EndEvent = $"{Stopwatch.GetElapsedTime(captured.StartedAt, captured.EndedAt).TotalSeconds:0.0} s · " + (_stopEvent ?? captured.Status),
                });
            }
            SetStatus(captured.Status);
        });
    }

    internal void ObserveIntelCpu(long timestamp, double? temperature, double? power, double? clock)
    {
        // Retain at most one measurement per second for the bounded 60-minute window.
        if (!IsCapturing || _intelSamples.Count >= GamingCapture.MaximumCaptureSeconds + 2 ||
            timestamp - _lastIntelSample < Stopwatch.Frequency) { return; }
        _lastIntelSample = timestamp;
        _intelSamples.Add((timestamp, temperature, power, clock));
    }

    internal void ObserveHardware(Nexalyt.Modules.Telemetry.HistoryFrame frame,
        IReadOnlyList<Nexalyt.Contracts.MetricObservation> intelUhd)
    {
        if (!IsCapturing || _hardwareSamples.Count >= GamingCapture.MaximumCaptureSeconds + 2 ||
            frame.CaptureCompleted - _lastHardwareSample < Stopwatch.Frequency) { return; }
        var (point, alias, ambiguous) = MainViewModel.ProjectGamingHardware(frame, intelUhd);
        _lastHardwareSample = frame.CaptureCompleted;
        _hardwareSamples.Add((frame.CaptureStarted, frame.CaptureCompleted, point, alias, ambiguous));
    }

    private GamingHardwareSummary ReadHardware(long startedAt, long endedAt)
    {
        var samples = _hardwareSamples.Where(sample => sample.Started >= startedAt && sample.Completed <= endedAt).ToArray();
        var ambiguous = samples.Any(sample => sample.Ambiguous) ||
            samples.Select(sample => sample.Alias).OfType<string>().Distinct(StringComparer.Ordinal).Skip(1).Any();
        var points = samples.Select(sample =>
        {
            var point = sample.Point with { Seconds = Stopwatch.GetElapsedTime(startedAt, sample.Completed).TotalSeconds };
            return ambiguous ? point with { Gpu = null, GpuTemperature = null, GpuPower = null, GpuClockMhz = null, GpuSource = null, VramUsed = null, VramTotal = null } : point;
        }).ToArray();
        return new(points.Length, points.Average(point => point.Cpu), points.Average(point => point.Ram),
            points.Average(point => point.Gpu))
        { Timeline = points };
    }

    internal void ObserveProcesses(long timestamp, ProcessResourceRow[] rows)
    {
        if (IsCapturing && _processSamples.Count < MaximumProcessSamples && rows.Length > 0)
        { _processSamples.Add((timestamp, rows)); }
    }

    internal void Stop(string reason = "Đã yêu cầu dừng.")
    {
        if (_captureStop?.TrySetResult() == true)
        {
            _stopEvent = reason;
            SetStatus("Đang đóng phiên thu…");
            Notify(nameof(CanStop));
        }
    }

    internal Task CloseAsync()
    {
        _closing = true;
        Stop();
        _import?.Cancel();
        return _work ?? Task.CompletedTask;
    }

    private Task BeginAsync(Func<Task> run)
    {
        _pending = true;
        Notify(nameof(CanOperate)); Notify(nameof(CanOpenSelectedTrace)); Notify(nameof(CanChooseAnalysisRange));
        Notify(nameof(CanStart)); Notify(nameof(CanTryWithPermission));
        return _work = RunAsync(run);
    }

    private async Task RunAsync(Func<Task> run)
    {
        await Task.Yield();
        try { if (!_closing) { await run(); } }
        catch (GamingCapturePermissionException)
        {
            SetPermissionMissing(true);
            SetStatus(GamingCapture.ElevatedRelayInstalled
                ? "Windows cần quyền thu. Bấm Bắt đầu benchmark để yêu cầu quyền cho phiên này."
                : "Windows chưa cấp quyền thu. Cần bản cài có trợ giúp cấp quyền hoặc tài khoản đã được cấp quyền thu.");
        }
        catch (UnauthorizedAccessException error)
        {
            SetStatus(error.Message.StartsWith("Windows chưa cấp quyền", StringComparison.Ordinal)
                ? error.Message : "Windows từ chối quyền đọc. Kiểm tra tệp hoặc quyền phiên hiệu năng.");
        }
        catch (InvalidDataException error)
        {
            SetStatus(error.Message);
        }
        catch (OperationCanceledException) { SetStatus("Đã hủy."); }
        catch (IOException error)
        {
            if (error.Message.StartsWith("Chưa xác nhận", StringComparison.Ordinal) ||
                error.Message.StartsWith("Phiên thu quá thời hạn", StringComparison.Ordinal))
            {
                _captureBlocked = true;
                SetStatus(error.Message);
            }
            else if (error.Message.StartsWith("Trình thu", StringComparison.Ordinal)) { SetStatus(error.Message); }
            else { SetStatus("Không đọc được tệp hoặc bộ thu. Kiểm tra bản cài và đường dẫn."); }
        }
        catch (InvalidOperationException) { SetStatus("Tiến trình đã thay đổi hoặc đã đóng. Hãy chọn lại."); }
        catch (ArgumentException) { SetStatus("Nguồn đã chọn không còn khả dụng."); }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223)
        { SetStatus("Bạn đã hủy cấp quyền. Chưa bắt đầu thu khung hình."); }
        catch (Win32Exception) { SetStatus("Windows không mở được tiến trình hoặc bộ thu."); }
        finally
        {
            _import = null;
            _captureStop = null;
            _processSamples.Clear();
            _intelSamples.Clear();
            _hardwareSamples.Clear();
            _pending = false;
            Notify(nameof(CanOperate)); Notify(nameof(CanOpenSelectedTrace)); Notify(nameof(CanChooseAnalysisRange));
            Notify(nameof(CanStart)); Notify(nameof(CanTryWithPermission));
            Notify(nameof(CanStop));
        }
    }

    private static GamingSessionView BuildSession(GamingTrace trace, string source, GamingHardwareSummary hardware)
    {
        var streams = trace.Streams.Where(stream => stream.IntervalCount > 0)
            .Select(stream => new GamingStreamView(stream, stream.Calculate(), trace.UnlocatedLoss)).ToArray();
        if (streams.Length == 0) { throw new InvalidDataException("Trace không có đủ hai khung hình ứng dụng cùng một luồng."); }
        return new(streams[0].Stream.Application, source, trace, streams, hardware, DateTimeOffset.Now);
    }

    private void Publish(GamingSessionView session)
    {
        if (_closing) { return; }
        var previous = Session;
        Sessions.Insert(0, session);
        Session = session;
        if (Comparison is null && previous is not null && ChooseStream(previous, Stream?.Stream.Application, matchingOnly: true) is not null) { Comparison = previous; }
        if (Sessions.Count > RetainedSessions)
        {
            if (ReferenceEquals(Comparison, Sessions[^1])) { Comparison = null; }
            Sessions.RemoveAt(Sessions.Count - 1);
        }
        NotifySessionChoices();
        SetStatus("Đã mở phiên · lưu tạm trong RAM.");
    }

    private static GamingStreamView? ChooseStream(GamingSessionView? session, string? application = null, bool matchingOnly = false)
    {
        if (session is null) { return null; }
        var matching = application is null ? null : session.Streams.FirstOrDefault(stream =>
            string.Equals(stream.Stream.Application, application, StringComparison.OrdinalIgnoreCase));
        // The trace reader orders streams by valid frame count. Prefer the same application for comparison.
        return matching ?? (matchingOnly ? null : session.Streams.FirstOrDefault());
    }

    private void NotifySessionChoices()
    {
        Notify(nameof(OtherSessions));
        Notify(nameof(HasOtherSessions));
        NotifyFrameChoices();
    }

    private void NotifyFrameChoices()
    {
        Notify(nameof(HasFrameChoices));
        Notify(nameof(HasCurrentFrameChoices));
        Notify(nameof(HasComparisonFrameChoices));
    }

    private void SetPermissionMissing(bool value)
    {
        _permissionMissing = value;
        Notify(nameof(PermissionMissing));
        Notify(nameof(CanTryWithPermission));
    }

    private void SetStatus(string status) { _status = status; Notify(nameof(Status)); }
    private void Notify([CallerMemberName] string? property = null) => PropertyChanged?.Invoke(this, new(property));
}

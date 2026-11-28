using System.ComponentModel;
using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

internal enum TrendSeries { Cpu, Ram, Gpu, Read, Write }

internal readonly record struct TrendPoint(double Value, long Ticks, DateTimeOffset Utc,
    long Sequence, long Discarded, MeasurementQuality Quality)
{
    public bool ConnectsTo(TrendPoint previous, long frequency) =>
        Sequence - previous.Sequence == 1 && Discarded == previous.Discarded && Quality == previous.Quality &&
        Ticks > previous.Ticks && (Ticks - previous.Ticks) / (double)frequency <= 5;
}

internal readonly record struct TrendFrame(TrendPoint? Cpu, TrendPoint? Ram, TrendPoint? Gpu, TrendPoint? Read, TrendPoint? Write)
{
    public TrendPoint? this[TrendSeries series] => series switch
    {
        TrendSeries.Cpu => Cpu,
        TrendSeries.Ram => Ram,
        TrendSeries.Gpu => Gpu,
        TrendSeries.Read => Read,
        _ => Write,
    };
}

// References only the existing immutable ring snapshot. All per-series state is fixed-size.
public sealed class LivePerformanceTrend : INotifyPropertyChanged
{
    internal const int SeriesCount = 5;
    private const double BytesPerMegabyte = 1_000_000;
    private static readonly PropertyChangedEventArgs PlotChanged = new(nameof(PlotRevision));
    private static readonly PropertyChangedEventArgs[] SummaryChanges =
    [
        new(nameof(CpuSummary)), new(nameof(RamSummary)), new(nameof(GpuSummary)), new(nameof(ReadSummary)), new(nameof(WriteSummary)),
    ];

    internal TimeSpan PresentationInterval { get; set; }
    private long _lastPresentation;
    private HistorySnapshot? _snapshot;
    private string? _gpuAlias;
    private string? _diskAlias;
    private int _minutes = 1;
    private int _startIndex;
    private bool _presentationActive = true;
    private int _cpuIndex = -1, _ramIndex = -1;
    private bool _cpu = true, _ram = true, _gpu = true, _disk = true;
    private readonly TrendStatistics[] _stats = new TrendStatistics[SeriesCount];
    private readonly string[] _summaries = new string[SeriesCount];
    private const string EmptySummary = "N/A / N/A / N/A";

    public event PropertyChangedEventHandler? PropertyChanged;

    public LivePerformanceTrend() => Array.Fill(_summaries, EmptySummary);

    public bool ShowCpu { get => _cpu; set => SetVisible(ref _cpu, value, nameof(ShowCpu)); }
    public bool ShowRam { get => _ram; set => SetVisible(ref _ram, value, nameof(ShowRam)); }
    public bool ShowGpu { get => _gpu; set => SetVisible(ref _gpu, value, nameof(ShowGpu)); }
    public bool ShowDisk { get => _disk; set => SetVisible(ref _disk, value, nameof(ShowDisk)); }

    public bool OneMinute { get => _minutes == 1; set { if (value) { SetMinutes(1); } } }
    public bool ThreeMinutes { get => _minutes == 3; set { if (value) { SetMinutes(3); } } }
    public bool FiveMinutes { get => _minutes == 5; set { if (value) { SetMinutes(5); } } }

    public string CpuSummary => _summaries[(int)TrendSeries.Cpu];
    public string RamSummary => _summaries[(int)TrendSeries.Ram];
    public string GpuSummary => _summaries[(int)TrendSeries.Gpu];
    public string ReadSummary => _summaries[(int)TrendSeries.Read];
    public string WriteSummary => _summaries[(int)TrendSeries.Write];
    public string GpuLabel { get; private set; } = "N/A · Chưa có mức tải của GPU rời.";
    public string DiskLabel => _diskAlias is null ? "Chưa có bộ đếm đọc/ghi" :
        _diskAlias == "disk-total" ? "Tổng tốc độ đọc/ghi các ổ vật lý Windows đo được" : "Ổ PDH " + (int.Parse(_diskAlias.AsSpan(^2), CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture) + " · MB/s";
    public int PlotRevision { get; private set; }

    internal int Count => (_snapshot?.Frames.Count ?? 0) - _startIndex;
    internal int Seconds => _minutes * 60;
    internal long Frequency { get; private set; } = 1;
    internal long EndTicks { get; private set; }
    internal DateTimeOffset? EndUtc { get; private set; }
    internal int RetainedFrameCount => _snapshot?.Frames.Count ?? 0;
    internal long FrameTicks(int index) => _snapshot!.Frames[_startIndex + index].CaptureCompleted;
    internal DateTimeOffset FrameUtc(int index) =>
        _snapshot!.Frames[_startIndex + index].Observations[0].Measurement.TimestampUtc;
    internal static string FormatDiskRate(double value) => value is > 0 and < 0.001
        ? "<0.001" : value.ToString("0.###", CultureInfo.InvariantCulture);
    internal TrendStatistics Stats(TrendSeries series) => _stats[(int)series];
    internal bool IsVisible(TrendSeries series) => series switch
    {
        TrendSeries.Cpu => _cpu,
        TrendSeries.Ram => _ram,
        TrendSeries.Gpu => _gpu,
        _ => _disk,
    };
    internal bool HasNumeric => _cpu && Stats(TrendSeries.Cpu).Count > 0 || _ram && Stats(TrendSeries.Ram).Count > 0 ||
        _gpu && Stats(TrendSeries.Gpu).Count > 0 ||
        _disk && (Stats(TrendSeries.Read).Count > 0 || Stats(TrendSeries.Write).Count > 0);

    internal void SetSnapshot(HistorySnapshot? snapshot)
    {
        if (ReferenceEquals(snapshot, _snapshot)) { return; }
        var previous = _snapshot?.Frames;
        var current = snapshot?.Frames;
        var sameSession = previous is { Count: > 0 } && current is { Count: > 0 } &&
            previous[^1].Observations[0].SessionId == current[^1].Observations[0].SessionId;
        _snapshot = snapshot;
        if (!sameSession) { _cpuIndex = _ramIndex = -1; SetDiskAlias(null); }
        if (current is { Count: > 0 })
        {
            var last = current[^1];
            var anchor = last.Observations[0];
            Frequency = anchor.TimestampFrequency;
            EndTicks = last.CaptureCompleted;
            var delta = Math.Min((decimal)DateTimeOffset.MaxValue.UtcTicks - anchor.Measurement.TimestampUtc.UtcTicks,
                (decimal)(EndTicks - anchor.CaptureCompleted) * TimeSpan.TicksPerSecond / Frequency);
            EndUtc = anchor.Measurement.TimestampUtc.AddTicks((long)delta);
            if (!sameSession)
            {
                for (var index = 0; index < last.Observations.Count; index++)
                {
                    var metric = last.Observations[index].Capability.MetricId;
                    if (metric == "cpu.utilization") { _cpuIndex = index; }
                    if (metric == "memory.physical.used.percent") { _ramIndex = index; }
                }
            }

            if (last.Sources?.Counters is { } counters && _diskAlias != "disk-total")
            {
                var diskAlias = _diskAlias;
                foreach (var item in counters.Readings)
                {
                    if (item.Kind is PerformanceCounterKind.DiskReadBytesPerSecond or PerformanceCounterKind.DiskWriteBytesPerSecond or PerformanceCounterKind.OverviewDiskRead or PerformanceCounterKind.OverviewDiskWrite)
                    {
                        if (item.Alias == "disk-total")
                        {
                            diskAlias = item.Alias;
                            break;
                        }
                        diskAlias ??= item.Alias;
                    }
                }
                SetDiskAlias(diskAlias);
            }
        }
        else
        {
            EndUtc = null;
            EndTicks = 0;
        }

        UpdateWindow(throttle: true);
    }

    internal void SelectGpu(string alias, string label)
    {

        var key = alias.StartsWith("nvml-gpu-", StringComparison.Ordinal) ||
            alias.StartsWith("dxcore-gpu-", StringComparison.Ordinal) ? alias : null;
        if (_gpuAlias == key && GpuLabel == label) { return; }
        _gpuAlias = key;
        GpuLabel = label;
        PropertyChanged?.Invoke(this, new(nameof(GpuLabel)));
        UpdateWindow();
    }

    internal TrendFrame Read(int index)
    {
        var frame = _snapshot!.Frames[_startIndex + index];
        var anchor = frame.Observations[0];
        var cpu = CorePoint(frame, _cpuIndex);
        var ram = CorePoint(frame, _ramIndex);
        TrendPoint? gpu = null, pdhGpu = null, read = null, write = null;
        var windowsGpu = _gpuAlias?.StartsWith("dxcore-gpu-", StringComparison.Ordinal) == true;
        var discrete = false;
        if ((_gpuAlias is not null || _diskAlias is not null) && frame.Sources?.Counters is { } counters)
        {
            var readings = counters.Readings;
            for (var readingIndex = 0; readingIndex < readings.Count; readingIndex++)
            {
                var item = readings[readingIndex];
                switch (item.Kind)
                {
                    case PerformanceCounterKind.NvidiaUtilization when item.Alias == _gpuAlias:
                    case PerformanceCounterKind.WindowsGpuEngineLoad when item.Alias == _gpuAlias:
                        gpu = MakePoint(item.Measurement, counters.CaptureCompleted, anchor, "%");
                        break;
                    case PerformanceCounterKind.OverviewAdapterGpuLoad when item.Alias == _gpuAlias:
                        pdhGpu = MakePoint(item.Measurement, counters.CaptureCompleted, anchor, "%");
                        break;
                    case PerformanceCounterKind.WindowsGpuIntegratedRole when item.Alias == _gpuAlias:
                        discrete = item.Measurement.Quality == MeasurementQuality.Measured && item.Measurement.Value == 0;
                        break;
                    case PerformanceCounterKind.OverviewDiskRead when item.Alias == _diskAlias:
                    case PerformanceCounterKind.DiskReadBytesPerSecond when item.Alias == _diskAlias:
                        read = MakePoint(item.Measurement, counters.CaptureCompleted, anchor, "B/s");
                        break;
                    case PerformanceCounterKind.OverviewDiskWrite when item.Alias == _diskAlias:
                    case PerformanceCounterKind.DiskWriteBytesPerSecond when item.Alias == _diskAlias:
                        write = MakePoint(item.Measurement, counters.CaptureCompleted, anchor, "B/s");
                        break;
                }
            }
        }

        return new(cpu, ram, windowsGpu && !discrete ? null : gpu ?? pdhGpu, read, write);
    }

    private TrendPoint? CorePoint(HistoryFrame frame, int index)
    {
        if (index < 0) { return null; }
        var reading = frame.Observations[index];
        return MakePoint(reading.Measurement, reading.CaptureCompleted, reading, "%");
    }

    private TrendPoint? MakePoint(Measurement measurement, long ticks, MetricObservation anchor, string unit)
    {
        if (measurement.Unit != unit || measurement.Value is not { } value || !double.IsFinite(value) ||
            value < 0 || unit == "%" && value > 100 ||
            measurement.Quality is not (MeasurementQuality.Measured or MeasurementQuality.Synthetic) ||
            ticks > EndTicks || (EndTicks - ticks) / (double)Frequency > Seconds)
        {
            return null;
        }

        return new(unit == "B/s" ? value / BytesPerMegabyte : value, ticks, measurement.TimestampUtc,
            anchor.Sequence, anchor.DiscardedReadCount, measurement.Quality);
    }

    internal int NearestFrame(long ticks)
    {
        if (Count == 0 || ticks < FrameTicks(0) || ticks > EndTicks) { return -1; }
        var low = 0;
        var high = Count - 1;
        while (low < high)
        {
            var center = (low + high) / 2;
            if (FrameTicks(center) < ticks) { low = center + 1; }
            else { high = center; }
        }

        var nearest = low > 0 && ticks - FrameTicks(low - 1) < FrameTicks(low) - ticks ? low - 1 : low;
        return Math.Abs(FrameTicks(nearest) - ticks) / (double)Frequency <= 5 ? nearest : -1;
    }

    private void SetDiskAlias(string? alias)
    {
        if (_diskAlias == alias) { return; }
        _diskAlias = alias;
        PropertyChanged?.Invoke(this, new(nameof(DiskLabel)));
    }

    private void SetMinutes(int minutes)
    {
        if (_minutes == minutes) { return; }
        _minutes = minutes;
        PropertyChanged?.Invoke(this, new(nameof(OneMinute)));
        PropertyChanged?.Invoke(this, new(nameof(ThreeMinutes)));
        PropertyChanged?.Invoke(this, new(nameof(FiveMinutes)));
        UpdateWindow();
    }

    private void SetVisible(ref bool field, bool visible, string property)
    {
        if (field == visible) { return; }
        field = visible;
        PropertyChanged?.Invoke(this, new(property));
        InvalidatePlot();
    }

    internal void SetPresentationActive(bool active)
    {
        if (_presentationActive == active) { return; }
        _presentationActive = active;
        if (active) { UpdateWindow(); }
    }

    private void UpdateWindow(bool throttle = false)
    {
        _startIndex = 0;
        if (_snapshot is { } snapshot)
        {
            while (_startIndex < snapshot.Frames.Count &&
                   (EndTicks - snapshot.Frames[_startIndex].CaptureCompleted) / (double)Frequency > Seconds)
            {
                _startIndex++;
            }
        }

        if (!_presentationActive) { return; }
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (throttle && _lastPresentation > 0 && System.Diagnostics.Stopwatch.GetElapsedTime(_lastPresentation, now) < PresentationInterval) { return; }
        _lastPresentation = now;

        Array.Clear(_stats);
        for (var i = 0; i < Count; i++)
        {
            var frame = Read(i);
            for (var s = 0; s < SeriesCount; s++)
            {
                if (frame[(TrendSeries)s] is { } point) { _stats[s].Include(point); }
            }
        }
        for (var s = 0; s < SeriesCount; s++)
        {
            var summary = _stats[s].Summary(s >= (int)TrendSeries.Read);
            if (_summaries[s] == summary) { continue; }
            _summaries[s] = summary;
            PropertyChanged?.Invoke(this, SummaryChanges[s]);
        }
        InvalidatePlot();
    }

    private void InvalidatePlot()
    {
        unchecked { PlotRevision++; }
        PropertyChanged?.Invoke(this, PlotChanged);
    }
}

internal struct TrendStatistics
{
    public int Count { get; private set; }
    public double Min { get; private set; }
    public double Mean { get; private set; }
    public double Max { get; private set; }
    public TrendPoint Peak { get; private set; }
    private bool _measured, _synthetic;

    public void Include(TrendPoint point)
    {
        if (Count == 0 || point.Value < Min) { Min = point.Value; }
        if (Count == 0 || point.Value > Max) { Max = point.Value; Peak = point; }
        Mean += point.Value / ++Count - Mean / Count;
        _measured |= point.Quality == MeasurementQuality.Measured;
        _synthetic |= point.Quality == MeasurementQuality.Synthetic;
    }

    public readonly string Summary(bool isDisk)
    {
        if (Count == 0 || _measured && _synthetic) { return "N/A / N/A / N/A"; }
        var suffix = _synthetic ? " · thử" : string.Empty;
        return isDisk
            ? $"{LivePerformanceTrend.FormatDiskRate(Min)} / {LivePerformanceTrend.FormatDiskRate(Mean)} / {LivePerformanceTrend.FormatDiskRate(Max)}{suffix}"
            : string.Create(CultureInfo.InvariantCulture, $"{Min:0.##} / {Mean:0.##} / {Max:0.##}{suffix}");
    }
}

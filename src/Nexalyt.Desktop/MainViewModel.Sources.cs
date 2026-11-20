using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

public sealed partial class MainViewModel
{
    private bool _preferTopNavigation;
    public bool PreferTopNavigation
    {
        get => _preferTopNavigation;
        set
        {
            if (_preferTopNavigation == value) { return; }
            _preferTopNavigation = value;
            PropertyChanged?.Invoke(this, new(nameof(PreferTopNavigation)));
        }
    }

    private string _overviewMetric = "cpu.utilization";
    private long? _overviewLiveStartedAt;

    public IReadOnlyList<KeyValuePair<string, string>> OverviewMetrics { get; } = Array.AsReadOnly(
        new KeyValuePair<string, string>[]
        {
            new("cpu.utilization", "CPU"),
            new("memory.physical.used.percent", "RAM"),
            new("battery.remaining", "Battery"),
            new("storage.volume.available", "Drive space available"),
        });

    public string OverviewMetric
    {
        get => _overviewMetric;
        set
        {
            if (value == _overviewMetric || !OverviewMetrics.Any(metric => metric.Key == value)) { return; }
            _overviewMetric = value;
            PropertyChanged?.Invoke(this, new(nameof(OverviewMetric)));
            NotifyOverviewSeries();
        }
    }

    public IReadOnlyList<MetricObservation> OverviewReadings
    {
        get
        {
            if (_historySnapshot?.Frames is not { Count: > 0 } frames) { return Array.Empty<MetricObservation>(); }
            var observations = frames[0].Observations;
            for (var index = 0; index < observations.Count; index++)
            {
                if (observations[index].Capability.MetricId == _overviewMetric) { return new RollingMetricView(frames, index); }
            }

            return Array.Empty<MetricObservation>();
        }
    }

    public bool HasOverviewReadings => _historySnapshot?.Frames.Count > 0 && FindOverviewCard(_overviewMetric) is not null;
    public string OverviewUnit => _overviewMetric == "storage.volume.available" ? "GiB" : "%";
    public string OverviewStatistics => DescribeStatistics(OverviewReadings, overview: true);

    public string LiveIndicator => !_monitoringEnabled ? "Live unavailable"
        : _monitoringCancellation is not null && MonitoringSamples > 0 && State == DashboardState.Ready ? "Live"
        : State is DashboardState.Stopped or DashboardState.Cancelled ? "Live paused"
        : State == DashboardState.Faulted ? "Live interrupted"
        : _monitoringCancellation is not null ? "Starting Live" : "Live inactive";
    public string LiveElapsed => _monitoringCancellation is not null && MonitoringSamples > 0 &&
        State == DashboardState.Ready && _overviewLiveStartedAt is { } start
        ? _time.GetElapsedTime(start).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)
        : "—";

    public MetricCard? OverviewCpu => FindOverviewCard("cpu.utilization");
    public MetricCard? OverviewRam => FindOverviewCard("memory.physical.used.percent");
    public MetricCard? OverviewDisk => FindOverviewCard("storage.volume.available");
    public PerformanceCounterRow? OverviewGpu
    {
        get
        {
            PerformanceCounterRow? reading = null;
            foreach (var row in CounterRows)
            {
                if (row.Observation.Kind != PerformanceCounterKind.NvidiaUtilization) { continue; }
                if (reading is not null) { return null; } // Requires an unambiguous source-local device.
                reading = row;
            }
            return reading;
        }
    }
    public string OverviewGpuStatus => OverviewGpu is { } row
        ? row.Quality switch
        {
            MeasurementQuality.Measured => row.Name,
            MeasurementQuality.Synthetic => "Supplied test sample",
            _ => "The device source could not report utilization. See Hardware Monitor.",
        }
        : _counterSnapshot?.Readings.Count(reading => reading.Kind == PerformanceCounterKind.NvidiaUtilization) > 1
            ? "Multiple NVIDIA devices reported. See Hardware Monitor for individual readings."
            : "No device-wide GPU utilization is available. See Hardware Monitor.";

    private MetricCard? FindOverviewCard(string id)
    {
        foreach (var card in _cards)
        {
            if (card.Capability.MetricId == id) { return card; }
        }
        return null;
    }

    private void NotifyOverviewSeries()
    {
        PropertyChanged?.Invoke(this, new(nameof(HasOverviewReadings)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewReadings)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewUnit)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewStatistics)));
    }

    // A view of the existing bounded frames, independent of the selected replay session.
    private sealed class RollingMetricView(IReadOnlyList<HistoryFrame> frames, int index) : IReadOnlyList<MetricObservation>
    {
        public int Count => frames.Count;
        public MetricObservation this[int position] => frames[position].Observations[index];

        public IEnumerator<MetricObservation> GetEnumerator()
        {
            foreach (var frame in frames) { yield return frame.Observations[index]; }
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed record CounterChoice(PerformanceCounterKind Kind, string Alias, string Metric, string Unit, string Source, string Label);
    private readonly Dictionary<string, CounterChoice> _historyCounterChoices = new(StringComparer.Ordinal);
    private readonly Dictionary<HistoryFrame, MetricObservation> _historyCounterValues = [];
    private object? _historySourceView;
    private HistoryFrame? _historySourceLatest, _selectedSourceFrame;
    private string? _projectedHistoryMetric;
    public IReadOnlyList<PerformanceCounterRow> HistoryCounterRows { get; private set; } = Array.Empty<PerformanceCounterRow>();
    public IReadOnlyList<MetricCard> HistoryStorageCards { get; private set; } = Array.Empty<MetricCard>();
    public string HistorySourceSummary { get; private set; } = "No supplementary source context selected.";
    public string HistorySourceDetails { get; private set; } = "No current hardware is read during historical review.";

    private void SynchronizeHistorySourceCatalog(IReadOnlyList<HistoryFrame>? frames)
    {
        object view = ShowRecordedSession ? (object?)_filePlayback ?? (object?)_selectedRecordedSession ?? _recordedFrames : _history;
        var reset = !ReferenceEquals(view, _historySourceView);
        var changed = reset;
        if (reset) { _historyCounterChoices.Clear(); _historyCounterValues.Clear(); _historySourceView = view; _historySourceLatest = null; }
        if (frames is not { Count: > 0 } && (_historySourceLatest is not null || _historyCounterChoices.Count > 0 || _historyCounterValues.Count > 0))
        {
            _historySourceLatest = null; _historyCounterChoices.Clear(); _historyCounterValues.Clear(); changed = true;
        }
        if (frames is { Count: > 0 } && (reset || !ReferenceEquals(_historySourceLatest, frames[^1])))
        {
            var start = reset ? 0 : frames.Count - 1;
            for (var i = start; i < frames.Count; i++)
            {
                if (frames[i].Sources?.Counters is not { } counters) { continue; }
                foreach (var r in counters.Readings)
                {
                    var key = string.Create(CultureInfo.InvariantCulture, $"counter/{(int)r.Kind}/{r.Alias}");
                    if (_historyCounterChoices.ContainsKey(key)) { continue; }
                    if (_historyCounterChoices.Count >= 416) { throw new InvalidOperationException("HistoryCounterChoiceLimit"); }
                    _historyCounterChoices.Add(key, new(r.Kind, r.Alias, r.Measurement.MetricId, r.Measurement.Unit, r.Measurement.Source, new PerformanceCounterRow(r).Name));
                    changed = true;
                }
            }
            _historySourceLatest = frames[^1];
        }
        if (changed)
        {
            var choices = ReviewCapabilities.Select(cap => new KeyValuePair<string, string>(cap.MetricId, MetricCard.Missing(cap, _providerId, "Historical").Title))
                .Concat(_historyCounterChoices.Select(pair => new KeyValuePair<string, string>(pair.Key, pair.Value.Label))).ToArray();
            HistoryMetricChoices = Array.AsReadOnly(choices); HistoryMetrics = Array.AsReadOnly(choices.Select(pair => pair.Key).ToArray());
            if (_selectedHistoryMetric is null || !HistoryMetrics.Contains(_selectedHistoryMetric)) { _selectedHistoryMetric = HistoryMetrics.Count > 0 ? HistoryMetrics[0] : null; }
            foreach (var property in new[] { nameof(HistoryMetricChoices), nameof(HistoryMetrics), nameof(SelectedHistoryMetric), nameof(HistoryMetricLabel), nameof(HistoryMetricUnit) })
            { PropertyChanged?.Invoke(this, new(property)); }
        }
        if (_projectedHistoryMetric != _selectedHistoryMetric) { _historyCounterValues.Clear(); _projectedHistoryMetric = _selectedHistoryMetric; }
        if (frames is not null && _historyCounterValues.Count > 0)
        {
            var retained = new HashSet<HistoryFrame>(frames);
            foreach (var stale in _historyCounterValues.Keys.Where(frame => !retained.Contains(frame)).ToArray()) { _historyCounterValues.Remove(stale); }
        }
    }
    private MetricObservation HistoricalValue(HistoryFrame frame, string metric)
    {
        if (!_historyCounterChoices.TryGetValue(metric, out var choice)) { return frame.Observations.Single(o => o.Capability.MetricId == metric); }
        if (_historyCounterValues.TryGetValue(frame, out var cached)) { return cached; }
        var owner = frame.Observations[0]; var counters = frame.Sources?.Counters;
        var measured = counters?.Readings.FirstOrDefault(r => r.Kind == choice.Kind && r.Alias == choice.Alias)?.Measurement;
        var measurement = measured ?? new(choice.Metric, null, choice.Unit, owner.Measurement.TimestampUtc, choice.Source, MeasurementQuality.Unavailable, "CounterNotRecorded");
        var value = new MetricObservation(owner.SessionId, choice.Alias, PerformanceCounterReading.IsNativeGpu(choice.Kind) ? "gpu-v1" : "pdh-v1", new(choice.Metric, choice.Unit, choice.Source, "reported-instance-not-physical-device"),
            frame.Sequence, counters?.CaptureStarted ?? frame.CaptureStarted, counters?.CaptureCompleted ?? frame.CaptureCompleted,
            owner.TimestampFrequency, null, owner.DiscardedReadCount, measurement);
        _historyCounterValues.Add(frame, value); return value;
    }
    private void SelectHistorySources(HistoryFrame? frame)
    {
        if (ReferenceEquals(frame, _selectedSourceFrame)) { return; }
        _selectedSourceFrame = frame;
        var sources = frame?.Sources;
        HistoryCounterRows = sources?.Counters is { } counters ? Array.AsReadOnly(counters.Readings.Select(r => new PerformanceCounterRow(r)).ToArray()) : Array.Empty<PerformanceCounterRow>();
        HistoryStorageCards = sources?.Storage is { } health ? Array.AsReadOnly(health.Observations.Select(MetricCard.FromObservation).ToArray()) : Array.Empty<MetricCard>();
        HistorySourceSummary = sources is null ? "No supplementary sources were recorded for this sample; hardware support is not inferred."
            : string.Create(CultureInfo.InvariantCulture, $"Historical context: {HistoryCounterRows.Count} counter readings, {sources.Inventory?.Adapters.Count ?? 0} display reports, {HistoryStorageCards.Count} storage-health values. Startup snapshots keep their original time; these values are not Live.");
        HistorySourceDetails = sources is null ? "Older files may contain numeric observations only. Reviewing a file never starts a collector."
            : string.Create(CultureInfo.InvariantCulture, $"Counter status: {sources.CounterState ?? sources.Counters?.Reason ?? "NotProvided"}. Counter capture UTC: {sources.Counters?.TimestampUtc:O}; display capture UTC: {sources.Inventory?.TimestampUtc:O}; storage capture UTC: {sources.Storage?.Observations[0].Measurement.TimestampUtc:O}. ") +
                "Display descriptions are omitted from recordings. Counter aliases are session-local; cross-source GPU/disk mapping and active/sleep state cannot be inferred. Capacity readings retain their source-specific meaning.";
    }
}

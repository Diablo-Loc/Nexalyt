using System.ComponentModel;
using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

public sealed record SensorDisplayRow(string Name, string Current, string Unit, string Minimum, string Maximum,
    string Average, string Source, string Status, DateTimeOffset? Timestamp);

public sealed class SensorDisplayGroup(string name) : INotifyPropertyChanged
{
    public string Name { get; } = name;
    public IReadOnlyList<SensorDisplayRow> Rows { get; private set; } = [];
    public bool Expanded { get; set; }

    internal void ReplaceRows(List<SensorDisplayRow> rows)
    {
        Rows = rows.AsReadOnly();
        PropertyChanged?.Invoke(this, new(nameof(Rows)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed partial class MainViewModel
{
    private HistorySnapshot? _presentedSensorHistory;
    private DashboardState? _presentedSensorState;
    private PerformanceCounterSnapshot? _presentedSensorCounters;
    private MetricCard? _presentedSensorCpu;
    private StorageHealthSnapshot? _presentedSensorStorage;
    private bool _sensorPageVisible;

    public IReadOnlyList<SensorDisplayGroup> SensorGroups { get; private set; } = [];

    internal void SetSensorPageVisible(bool visible)
    {
        if (_sensorPageVisible == visible) { return; }
        _sensorPageVisible = visible;
        _presentedSensorHistory = null;
        _presentedSensorState = null;
        _presentedSensorCounters = null;
        _presentedSensorCpu = null;
        _presentedSensorStorage = null;
        if (visible) { RefreshSensorPage(); }
        else
        {
            SensorGroups = [];
            PropertyChanged?.Invoke(this, new(nameof(SensorGroups)));
        }
    }

    internal void RefreshSensorPage()
    {
        if (!_sensorPageVisible || (ReferenceEquals(_presentedSensorHistory, _historySnapshot) && _presentedSensorState == State &&
            ReferenceEquals(_presentedSensorCounters, _counterSnapshot) && ReferenceEquals(_presentedSensorCpu, OverviewCpu) &&
            ReferenceEquals(_presentedSensorStorage, _storageHealth)))
        { return; }

        // Only visible sensor rows are projected. The same rolling frames feed Chart and Recording.
        _presentedSensorHistory = _historySnapshot;
        _presentedSensorState = State;
        _presentedSensorCounters = _counterSnapshot;
        _presentedSensorCpu = OverviewCpu;
        _presentedSensorStorage = _storageHealth;
        var stats = new Dictionary<(string Metric, string Device), SensorStatistics>();
        foreach (var frame in _historySnapshot?.Frames ?? Array.Empty<HistoryFrame>())
        {
            foreach (var observation in frame.Observations) { AddStatistics(stats, observation.Measurement, observation.DeviceAlias); }
            if (frame.Sources?.Counters is not { } counters) { continue; }
            foreach (var reading in counters.Readings) { AddStatistics(stats, reading.Measurement, reading.Alias); }
        }

        var groups = new Dictionary<string, List<SensorDisplayRow>>(StringComparer.Ordinal);
        foreach (var card in Cards)
        {
            var metric = card.Capability.MetricId;
            var group = metric.StartsWith("cpu.", StringComparison.Ordinal) ? "CPU"
                : metric.StartsWith("memory.", StringComparison.Ordinal) ? "RAM"
                : metric.StartsWith("storage.", StringComparison.Ordinal) ? "Ổ logic Windows"
                : "Pin và nguồn";
            var observation = card.Observation;
            AddRow(groups, group, ProjectSensor(card.Title, card.ValueText, card.Unit, card.StatusText,
                observation?.Measurement, observation?.DeviceAlias, stats, card.Capability.Api));
        }

        var gpuNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in CounterRows)
        {
            var sample = row.Observation;
            if (sample.AdapterName is { } name) { gpuNames[sample.Alias] = name; }
        }
        foreach (var row in CounterRows)
        {
            var counter = row.Observation;
            if (counter.Measurement.Quality == MeasurementQuality.Synthetic && IsPrivatePreview) { continue; }
            var group = counter.Alias.StartsWith("dxcore-gpu-", StringComparison.Ordinal) || counter.Alias.StartsWith("nvml-gpu-", StringComparison.Ordinal)
                ? gpuNames.GetValueOrDefault(counter.Alias, "GPU") + " · " + counter.Alias
                : counter.Alias.StartsWith("cpu-", StringComparison.Ordinal) ? "CPU"
                : counter.Alias.StartsWith("dimm-", StringComparison.Ordinal) ? "RAM"
                : counter.Alias.StartsWith("disk-", StringComparison.Ordinal) ? "I/O ổ vật lý"
                : "Bộ đếm thiết bị khác";
            AddRow(groups, group, ProjectSensor(row.Name, row.ValueText, row.Unit, row.StatusText,
                counter.Measurement, counter.Alias, stats, counter.Measurement.Source));
        }

        foreach (var card in StorageHealthCards)
        {
            AddRow(groups, _storageHealth?.IsWindowsVolume == true ? "Ổ vật lý chứa Windows · khi mở phiên" : "NVMe · khi mở phiên",
                ProjectSensor(card.Title, card.ValueText, card.Unit, card.StatusText, card.Observation?.Measurement,
                    card.Observation?.DeviceAlias, stats, card.Capability.Api));
        }

        if (PreviewProfile?.IncludesWindowsVolumeHealth == true)
        {
            if (!CounterRows.Any(row => row.Observation.Kind == PerformanceCounterKind.LogicalProcessorUtilization))
            {
                var reason = _counterSnapshot?.Reason == "PdhLogicalCpuLimit"
                    ? "Nguồn vượt giới hạn 64 CPU logic hoặc trùng định danh."
                    : _counterSnapshot?.Reason == "PdhWarmup" ? "Đang chờ mẫu kế tiếp."
                    : State != DashboardState.Ready ? "Chưa có mẫu Live."
                    : "Bộ đếm Windows chưa trả được mẫu phù hợp.";
                AddRow(groups, "CPU", new("Tải từng CPU logic", "N/A", "%", "—", "—", "—", "Windows PDH", reason, null));
            }

            if (!PreviewProfile.IncludesEnvironmentSensors)
            {
                AddRow(groups, "CPU", new("Nhiệt CPU package", "N/A", "°C", "—", "—", "—", "Chưa có nguồn", OverviewCpuThermalHint, null));
                AddRow(groups, "CPU", new("Công suất CPU package", "N/A", "W", "—", "—", "—", "Chưa có nguồn", OverviewCpuThermalHint, null));
                AddRow(groups, "RAM", new("Nhiệt theo DIMM", "N/A", "°C", "—", "—", "—", "Chưa có nguồn", OverviewDimmTemperatureHint, null));
            }
        }

        var next = new List<SensorDisplayGroup>(groups.Count);
        foreach (var (name, rows) in groups)
        {
            var group = SensorGroups.FirstOrDefault(candidate => candidate.Name == name) ??
                new SensorDisplayGroup(name) { Expanded = name == "CPU" };
            group.ReplaceRows(rows);
            next.Add(group);
        }
        if (!SensorGroups.SequenceEqual(next))
        {
            SensorGroups = next.AsReadOnly();
            PropertyChanged?.Invoke(this, new(nameof(SensorGroups)));
        }
    }

    private static void AddRow(Dictionary<string, List<SensorDisplayRow>> groups, string group, SensorDisplayRow row)
    {
        if (!groups.TryGetValue(group, out var rows)) { groups.Add(group, rows = []); }
        rows.Add(row);
    }

    private static SensorDisplayRow ProjectSensor(string name, string current, string unit, string status,
        Measurement? measurement, string? device, Dictionary<(string Metric, string Device), SensorStatistics> stats, string source)
    {
        if (measurement is null || device is null || !stats.TryGetValue((measurement.MetricId, device), out var values) || values.IsMixed)
        { return new(name, current, unit, "—", "—", "—", measurement?.Source ?? source, status, measurement?.TimestampUtc); }
        var scale = unit is "MiB" or "MiB/s" && measurement.Unit is "B" or "B/s" ? 1048576d : 1d;
        return new(name, current, unit, Format(values.Minimum / scale), Format(values.Maximum / scale),
            Format(values.Average / scale), measurement.Source, status, measurement.TimestampUtc);
    }

    private static string Format(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);

    private static void AddStatistics(Dictionary<(string Metric, string Device), SensorStatistics> stats, Measurement measurement, string device)
    {
        if (measurement.Value is not { } value || measurement.Unit is "bool" or "bitmask" or "state" or "D" ||
            measurement.Quality is not (MeasurementQuality.Measured or MeasurementQuality.Synthetic))
        { return; }
        var key = (measurement.MetricId, device);
        stats.TryGetValue(key, out var row);
        row.Add(value, measurement.Quality);
        stats[key] = row;
    }

    private struct SensorStatistics
    {
        private int _count;
        private MeasurementQuality _quality;
        public bool IsMixed { get; private set; }
        public double Minimum { get; private set; }
        public double Maximum { get; private set; }
        public double Average { get; private set; }

        public void Add(double value, MeasurementQuality quality)
        {
            if (++_count == 1)
            {
                _quality = quality;
                Minimum = Maximum = Average = value;
                return;
            }
            IsMixed |= quality != _quality;
            Minimum = Math.Min(Minimum, value);
            Maximum = Math.Max(Maximum, value);
            Average += value / _count - Average / _count;
        }
    }
}

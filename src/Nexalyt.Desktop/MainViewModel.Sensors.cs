using System.ComponentModel;
using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

public sealed record SensorDisplayRow(string Name, string Current, string Unit, string Minimum, string Maximum,
    string Average, string Source, string Status, DateTimeOffset? Timestamp)
{
    public string Details => Timestamp is { } utc
        ? $"{Status} · {Source} · {utc.UtcDateTime:HH:mm:ss.fff} UTC"
        : $"{Status} · {Source}";
}

public sealed class SensorDisplayGroup(string name) : INotifyPropertyChanged
{
    public string Name { get; } = name;
    public IReadOnlyList<SensorDisplayRow> Rows { get; private set; } = [];
    public bool Expanded { get; set; }

    internal void ReplaceRows(List<SensorDisplayRow> rows)
    {
        if (Rows.SequenceEqual(rows)) { return; }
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
    private IntelCpuLiveSession.Frame? _presentedAdvancedCpu;
    private IReadOnlyList<OverviewDimmReading>? _presentedSpd;
    private IReadOnlyList<MetricObservation>? _presentedIntelGpu;
    private readonly Dictionary<(string Metric, string Device, string Source), SensorStatistics> _sensorStatistics = [];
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
        _presentedAdvancedCpu = null;
        _presentedSpd = null;
        _presentedIntelGpu = null;
        _sensorStatistics.Clear();
        if (visible) { RefreshSensorPage(); }
        else
        {
            SensorGroups = [];
            PropertyChanged?.Invoke(this, new(nameof(SensorGroups)));
        }
    }

    internal void RefreshSensorPage()
    {
        if (!_sensorPageVisible) { return; }
        var advancedCpu = IntelCpu;
        var historyChanged = !ReferenceEquals(_presentedSensorHistory, _historySnapshot);
        if (!historyChanged && _presentedSensorState == State && ReferenceEquals(_presentedSensorCounters, _counterSnapshot) &&
            ReferenceEquals(_presentedSensorCpu, OverviewCpu) && ReferenceEquals(_presentedSensorStorage, _storageHealth) &&
            ReferenceEquals(_presentedAdvancedCpu, advancedCpu) && ReferenceEquals(_presentedSpd, _spdTemperatures) &&
            ReferenceEquals(_presentedIntelGpu, _intelUhdReadings))
        { return; }

        // Reuse the existing rolling frames. Optional helper refreshes do not rescan unchanged history.
        _presentedSensorHistory = _historySnapshot;
        _presentedSensorState = State;
        _presentedSensorCounters = _counterSnapshot;
        _presentedSensorCpu = OverviewCpu;
        _presentedSensorStorage = _storageHealth;
        _presentedAdvancedCpu = advancedCpu;
        _presentedSpd = _spdTemperatures;
        _presentedIntelGpu = _intelUhdReadings;
        var stats = _sensorStatistics;
        if (historyChanged)
        {
            stats.Clear();
            foreach (var frame in _historySnapshot?.Frames ?? Array.Empty<HistoryFrame>())
            {
                foreach (var observation in frame.Observations) { AddStatistics(stats, observation.Measurement, observation.DeviceAlias); }
                if (frame.Sources?.Counters is not { } counters) { continue; }
                foreach (var reading in counters.Readings) { AddStatistics(stats, reading.Measurement, reading.Alias); }
            }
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
        string GpuGroup(string alias) => gpuNames.GetValueOrDefault(alias, "GPU") +
            (alias.StartsWith("nvml-", StringComparison.Ordinal) ? " · NVIDIA" : " · Windows") +
            " " + alias[^2..];

        foreach (var row in CounterRows)
        {
            var counter = row.Observation;
            if (counter.Measurement.Quality == MeasurementQuality.Synthetic && IsPrivatePreview) { continue; }
            var group = counter.Alias.StartsWith("dxcore-gpu-", StringComparison.Ordinal) || counter.Alias.StartsWith("nvml-gpu-", StringComparison.Ordinal)
                ? GpuGroup(counter.Alias)
                : counter.Kind == PerformanceCounterKind.LogicalProcessorUtilization ? "CPU · Từng luồng"
                : counter.Alias.StartsWith("cpu-", StringComparison.Ordinal) ? "CPU"
                : counter.Alias.StartsWith("dimm-", StringComparison.Ordinal) ? "RAM"
                : counter.Alias.StartsWith("disk-", StringComparison.Ordinal) ? "I/O ổ vật lý"
                : "Bộ đếm thiết bị khác";
            AddRow(groups, group, ProjectSensor(row.Name, row.ValueText, row.Unit, row.StatusText,
                counter.Measurement, counter.Alias, stats, counter.Measurement.Source));
        }

        if (advancedCpu is { } cpu)
        {
            AddRow(groups, "CPU", CurrentSensor("Nhiệt CPU package", cpu.PackageC, "°C", "Intel DTS"));
            AddRow(groups, "CPU", CurrentSensor("Công suất CPU package", cpu.PackageW, "W", "Intel RAPL"));
            AddRow(groups, "CPU", CurrentSensor("Xung hiệu dụng trung bình", CpuEffectiveMhz, "MHz", "Intel APERF/MPERF"));
            for (var i = 0; i < cpu.Cores.Length; i++)
            {
                var core = cpu.Cores[i];
                AddRow(groups, "CPU · Từng nhân", CurrentSensor($"Nhiệt nhân {i + 1} ({core.Group}:{core.FirstLogical})", core.C, "°C", "Intel DTS"));
            }
            foreach (var logical in cpu.Logical)
            {
                AddRow(groups, "CPU · Từng luồng", CurrentSensor($"Xung hiệu dụng {logical.Group}:{logical.Index}", logical.EffectiveMHz, "MHz", "Intel APERF/MPERF"));
            }
        }

        foreach (var dimm in _spdTemperatures)
        {
            AddRow(groups, "RAM", new($"Nhiệt module {dimm.Alias}", dimm.ValueText, "°C", "—", "—", "—",
                "DDR5 SPD", "Đo trực tiếp · chưa xác minh khe vật lý", null));
        }

        // Match the IGCL device to exactly one Windows adapter before displaying any values.
        var mappedIntel = CounterRows.Where(row => row.Observation.AdapterLuid is not null).Take(2).ToArray();
        if (_intelUhdReadings.Count != 0 && mappedIntel is [var adapter] && adapter.Observation.AdapterLuid is { } luid)
        {
            var alias = FormattableString.Invariant($"intel-igpu-{luid:X16}");
            var utcNow = _time.GetUtcNow();
            foreach (var observation in _intelUhdReadings)
            {
                if (observation.ProviderId != CollectorProfile.IntelUhdProviderId || observation.DeviceAlias != alias ||
                    observation.Measurement.TimestampUtc > utcNow || utcNow - observation.Measurement.TimestampUtc > TimeSpan.FromSeconds(5)) { continue; }
                var name = observation.Capability.MetricId switch
                {
                    "gpu.intel.clock" => "Xung nhân GPU",
                    "gpu.intel.power" => "Công suất miền GPU",
                    "gpu.intel.temperature" => "Nhiệt GPU",
                    _ => null,
                };
                if (name is null) { continue; }
                var measurement = observation.Measurement;
                var row = CurrentSensor(name, measurement.Quality == MeasurementQuality.Measured ? measurement.Value : null,
                    measurement.Unit, measurement.Source);
                if (measurement.Reason == "IntelTelemetryUnsupported") { row = row with { Status = "Driver không hỗ trợ" }; }
                AddRow(groups, GpuGroup(adapter.Observation.Alias), row with { Timestamp = measurement.TimestampUtc });
            }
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

            if (!PreviewProfile.IncludesEnvironmentSensors && advancedCpu is null)
            {
                AddRow(groups, "CPU", new("Nhiệt CPU package", "N/A", "°C", "—", "—", "—", "Chưa có nguồn", OverviewCpuThermalHint, null));
                AddRow(groups, "CPU", new("Công suất CPU package", "N/A", "W", "—", "—", "—", "Chưa có nguồn", OverviewCpuThermalHint, null));
            }
            if (!PreviewProfile.IncludesEnvironmentSensors && _spdTemperatures.Count == 0)
            {
                AddRow(groups, "RAM", new("Nhiệt theo DIMM", "N/A", "°C", "—", "—", "—", "Chưa có nguồn", OverviewDimmTemperatureHint, null));
            }
        }

        var next = new List<SensorDisplayGroup>(groups.Count);
        foreach (var (name, rows) in groups.OrderBy(group => group.Key switch
        {
            "CPU" => 0,
            "CPU · Từng nhân" or "CPU · Từng luồng" => 1,
            "RAM" => 2,
            "Pin và nguồn" => 5,
            _ when group.Key.StartsWith("Ổ ", StringComparison.Ordinal) ||
                group.Key.StartsWith("I/O ", StringComparison.Ordinal) ||
                group.Key.StartsWith("NVMe ", StringComparison.Ordinal) => 4,
            "Bộ đếm thiết bị khác" => 6,
            _ => 3,
        }))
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

    private static SensorDisplayRow CurrentSensor(string name, double? value, string unit, string source) =>
        new(name, value is { } number ? Format(number) : "N/A", unit, "—", "—", "—", source,
            value.HasValue ? "Đo trực tiếp" : "Chưa có mẫu hợp lệ", null);

    private static void AddRow(Dictionary<string, List<SensorDisplayRow>> groups, string group, SensorDisplayRow row)
    {
        if (!groups.TryGetValue(group, out var rows)) { groups.Add(group, rows = []); }
        rows.Add(row);
    }

    private static SensorDisplayRow ProjectSensor(string name, string current, string unit, string status,
        Measurement? measurement, string? device, Dictionary<(string Metric, string Device, string Source), SensorStatistics> stats, string source)
    {
        if (measurement is null || device is null || !stats.TryGetValue((measurement.MetricId, device, measurement.Source), out var values) || values.IsMixed)
        { return new(name, current, unit, "—", "—", "—", measurement?.Source ?? source, status, measurement?.TimestampUtc); }
        var scale = unit is "MiB" or "MiB/s" && measurement.Unit is "B" or "B/s" ? 1048576d : 1d;
        return new(name, current, unit, Format(values.Minimum / scale), Format(values.Maximum / scale),
            Format(values.Average / scale), measurement.Source, status, measurement.TimestampUtc);
    }

    private static string Format(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);

    private static void AddStatistics(Dictionary<(string Metric, string Device, string Source), SensorStatistics> stats, Measurement measurement, string device)
    {
        if (measurement.Value is not { } value || measurement.Unit is "bool" or "bitmask" or "state" or "D" ||
            measurement.Quality is not (MeasurementQuality.Measured or MeasurementQuality.Synthetic))
        { return; }
        var key = (measurement.MetricId, device, measurement.Source);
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

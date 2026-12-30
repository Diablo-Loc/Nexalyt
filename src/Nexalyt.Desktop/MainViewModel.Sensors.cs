using System.ComponentModel;
using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

public sealed record SensorDisplayRow(string Name, string Current, string Unit, string Minimum, string Maximum,
    string Average, string Source, string Status, DateTimeOffset? Timestamp)
{
    // The plot consumes measured values in display units, never rounded/localized text.
    internal double? PlotValue { get; init; }
    internal string? MetricId { get; init; }
    public string Category => Name.StartsWith("PCH · ", StringComparison.Ordinal) ? "Chipset · PCH"
        : Name.StartsWith("ACPI · ", StringComparison.Ordinal) ? "Vùng nhiệt · ACPI"
        : Unit switch
        {
            "°C" => "Nhiệt độ",
            "V" => "Điện áp",
            "RPM" => "Quạt",
            "W" => "Công suất",
            "MHz" or "GHz" or "MT/s" => "Xung và tốc độ",
            "%" when Name.Contains("hao mòn", StringComparison.Ordinal) => "Tình trạng pin",
            "%" => "Mức sử dụng và dung lượng",
            "B/s" or "MiB/s" or "MB/s" or "Mb/s" => "Tốc độ truyền",
            "B" or "MiB" or "GiB" or "mWh" => "Bộ nhớ và dung lượng",
            _ => "Thông tin",
        };
    public string CurrentWithUnit => Current == "N/A" || Unit.Length == 0 ? Current : $"{Current} {Unit}";
    public string Details => Timestamp is { } utc
        ? $"{Status} · {Source} · {utc.UtcDateTime:HH:mm:ss.fff} UTC"
        : $"{Status} · {Source}";
}

public sealed class SensorRowDisplay(SensorDisplayRow reading) : INotifyPropertyChanged
{
    public SensorDisplayRow Reading { get; private set; } = reading;
    internal void Update(SensorDisplayRow reading)
    {
        if (Reading == reading) { return; }
        Reading = reading;
        PropertyChanged?.Invoke(this, new(nameof(Reading)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed record SensorCategoryDisplay(string Name, IReadOnlyList<SensorRowDisplay> Readings);

public sealed class SensorDisplayGroup(string name) : INotifyPropertyChanged
{
    public string Name { get; } = name;
    public IReadOnlyList<SensorDisplayRow> Rows { get; private set; } = [];
    public IReadOnlyList<SensorCategoryDisplay> Categories { get; private set; } = [];
    public bool Expanded { get; set; }

    private SensorRowDisplay[] _rowDisplays = [];

    internal void ReplaceRows(List<SensorDisplayRow> rows)
    {
        if (Rows.SequenceEqual(rows)) { return; }
        var sameLayout = Rows.Count == rows.Count;
        for (var i = 0; sameLayout && i < rows.Count; i++)
        {
            sameLayout = Rows[i].Name == rows[i].Name && Rows[i].Unit == rows[i].Unit && Rows[i].Category == rows[i].Category;
        }
        Rows = rows.AsReadOnly();
        if (sameLayout)
        {
            for (var i = 0; i < rows.Count; i++) { _rowDisplays[i].Update(rows[i]); }
            return;
        }

        _rowDisplays = rows.Select(row => new SensorRowDisplay(row)).ToArray();
        Categories = _rowDisplays.GroupBy(display => display.Reading.Category)
            .Select(group => new SensorCategoryDisplay(group.Key, Array.AsReadOnly(group.ToArray()))).ToArray();
        PropertyChanged?.Invoke(this, new(nameof(Categories)));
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
    private DateTimeOffset? _oldestDisplayedIntelGpuUtc;
    private SensorHistoryStatistics? _sensorStatistics;
    private const int MaximumAdvancedStatistics = 320;
    private readonly Dictionary<(string Source, string Device, string Name), (SensorStatistics Values, DateTimeOffset? Timestamp)> _advancedStatistics = [];
    private bool _sensorPageVisible;

    private AcerSensorSnapshot.Snapshot? _acerSensors;

    private string? _acerSnapshotStatus;

    internal void SetAcerSnapshot(AcerSensorSnapshot.Snapshot? snapshot, string? status = null)
    {
        _gamingAcerReceived = _time.GetTimestamp();
        _acerSensors = snapshot;
        _acerSnapshotStatus = status;
        _presentedSensorState = null;
        RefreshSensorPage();
    }

    internal event Action? SensorRowsUpdated;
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
        _oldestDisplayedIntelGpuUtc = null;
        _presentedPortableSensors = null;
        _portableSampleQpc = null;
        _sensorStatistics = null;
        _advancedStatistics.Clear();
        _advancedStatistics.TrimExcess();
        if (visible) { RefreshSensorPage(); }
        else
        {
            SensorGroups = [];
            PropertyChanged?.Invoke(this, new(nameof(SensorGroups)));
            SensorRowsUpdated?.Invoke();
        }
    }

    internal void RefreshSensorPage()
    {
        if (!_sensorPageVisible) { return; }
        var advancedCpu = IntelCpu;
        var portable = PortableSensors;
        var now = _time.GetUtcNow();
        var intelExpired = _oldestDisplayedIntelGpuUtc is { } oldest && (now < oldest || now - oldest > TimeSpan.FromSeconds(5));
        var historyChanged = !ReferenceEquals(_presentedSensorHistory, _historySnapshot);
        if (!historyChanged && !intelExpired && _presentedSensorState == State && ReferenceEquals(_presentedSensorCounters, _counterSnapshot) &&
            ReferenceEquals(_presentedSensorCpu, OverviewCpu) && ReferenceEquals(_presentedSensorStorage, _storageHealth) &&
            ReferenceEquals(_presentedAdvancedCpu, advancedCpu) && ReferenceEquals(_presentedSpd, _spdTemperatures) &&
            ReferenceEquals(_presentedIntelGpu, _intelUhdReadings) && ReferenceEquals(_presentedPortableSensors, portable))
        { return; }

        // Reuse the existing rolling frames. Optional helper refreshes do not rescan unchanged history.
        _presentedSensorHistory = _historySnapshot;
        _presentedSensorState = State;
        _presentedSensorCounters = _counterSnapshot;
        _presentedSensorCpu = OverviewCpu;
        _presentedSensorStorage = _storageHealth;
        var newAdvancedCpu = !ReferenceEquals(_presentedAdvancedCpu, advancedCpu);
        var newSpd = !ReferenceEquals(_presentedSpd, _spdTemperatures);
        _presentedAdvancedCpu = advancedCpu;
        _presentedSpd = _spdTemperatures;
        _presentedIntelGpu = _intelUhdReadings;
        _oldestDisplayedIntelGpuUtc = null;
        var history = _sensorStatistics ??= new SensorHistoryStatistics();
        if (historyChanged) { history.Update(_historySnapshot?.Frames ?? Array.Empty<HistoryFrame>()); }
        var stats = history.Values;

        var groups = new Dictionary<string, List<SensorDisplayRow>>(StringComparer.Ordinal);
        var board = Overview.Baseboard is { } boardName ? $"Bo mạch chủ · {boardName}" : "Bo mạch chủ";
        AddRow(groups, board, UnsupportedSensor("Nhiệt độ bo mạch", "°C"));
        AddRow(groups, board, UnsupportedSensor("Điện áp bo mạch", "V"));
        if (_acerSensors is { } acer)
        {
            AddRow(groups, board, AcerRow("Nhiệt ngoài Acer · Kênh 2", "°C", acer.ExternalTemperature));
            AddRow(groups, board, AcerRow("Quạt CPU · Acer", "RPM", acer.CpuFan));
            AddRow(groups, board, AcerRow("Quạt GPU · Acer", "RPM", acer.GpuFan));

            SensorDisplayRow AcerRow(string name, string unit, int? value) =>
                new(name, value is { } number ? Format(number) : "N/A", unit, "—", "—", "—", "Acer WMI",
                    value.HasValue ? $"Đo tại {acer.Captured.ToLocalTime():HH:mm:ss}" : "Firmware không công bố kênh", acer.Captured);
        }
        else if (_acerSnapshotStatus is not null)
        {
            AddRow(groups, board, new("Tốc độ quạt", "N/A", "RPM", "—", "—", "—",
                "Acer WMI", _acerSnapshotStatus ?? "Chưa có số đo quạt Acer.", null));
        }
        var pchStatus = _acerSensors?.PchStatus switch
        {
            "Measured" => $"Đo tại {_acerSensors.Captured.ToLocalTime():HH:mm:ss}",
            "Missing" => "Chưa có bộ đọc PCH đã xác minh trong gói.",
            "Unverified" => "Chưa xác minh được phần cứng hoặc các tệp đọc PCH.",
            "Unavailable" => "PawnIO hoặc cảm biến PCH chưa trả được dữ liệu.",
            "Invalid" => "PCH không trả đủ mẫu hợp lệ.",
            _ => _acerSnapshotStatus ?? "Nguồn HM770 tự đọc khi Advanced Live khởi động trên máy hỗ trợ.",
        };
        // These channels belong only to an explicitly enabled, qualified legacy
        // source. Do not advertise Acer/HM770 placeholders on arbitrary hardware.
        if (_acerSensors is not null || _acerSnapshotStatus is not null)
        {
            AddRow(groups, board, new("PCH · Nhiệt độ chipset", _acerSensors?.PchTemperature is { } pch ? Format(pch) : "N/A",
                "°C", "—", "—", "—", "Intel HM770 DTS · PawnIO", pchStatus, _acerSensors?.Captured));
        }
        if (!CounterRows.Any(row => row.Observation.Kind == PerformanceCounterKind.AcpiThermalZoneTemperature))
        {
            AddRow(groups, board, new("ACPI · Nhiệt độ vùng do firmware báo", "N/A", "°C", "—", "—", "—",
                "Windows PDH", LiveIndicator == "Live" ? "Windows chưa trả vùng nhiệt hợp lệ." : "Chưa có mẫu Live.", null));
        }
        if (Overview.MemorySpeedMtPerSecond is { } memorySpeed)
        {
            AddRow(groups, "RAM", new("Tốc độ cấu hình", Format(memorySpeed), "MT/s", "—", "—", "—",
                "Windows SMBIOS", "Thông tin cấu hình khi mở ứng dụng", Overview.CapturedAtUtc));
        }
        AddRow(groups, "CPU", UnsupportedSensor("Điện áp CPU", "V"));

        var disks = _storageHealth?.WindowsDisks;
        var windowsDisk = _storageHealth?.WindowsVolumeDiskNumber;
        string DiskGroup(uint number)
        {
            var disk = disks?.FirstOrDefault(item => item.Number == number);
            var model = disk?.Model;
            if (model is null && number == windowsDisk) { model = _storageHealth?.WindowsPhysicalDisk?.Model; }
            var type = disk?.BusType switch
            {
                12 => "Thẻ SD",
                13 => "Thẻ MMC",
                _ when model?.Contains("Card Reader", StringComparison.OrdinalIgnoreCase) == true => "Đầu đọc thẻ",
                _ => "Ổ vật lý",
            };
            var title = $"{type} · Đĩa {number}";
            return model is null ? title : $"{title} · {model}";
        }

        foreach (var card in Cards)
        {
            var metric = card.Capability.MetricId;
            var group = metric.StartsWith("cpu.", StringComparison.Ordinal) ? "CPU"
                : metric.StartsWith("memory.", StringComparison.Ordinal) ? "RAM"
                : metric.StartsWith("storage.", StringComparison.Ordinal) ? windowsDisk is { } diskNumber ? DiskGroup(diskNumber) : "Ổ logic Windows"
                : "Pin và nguồn";
            var observation = card.Observation;
            var label = metric switch
            {
                "cpu.utilization" => "Tải toàn CPU",
                "memory.physical.used.percent" => "Tải RAM vật lý",
                "memory.physical.total" => "Tổng RAM vật lý",
                "memory.physical.used" => "RAM vật lý đã dùng",
                "memory.physical.available" => "RAM vật lý còn khả dụng",
                "storage.volume.capacity" => "Dung lượng ổ Windows",
                "storage.volume.available" => "Dung lượng còn trống",
                "battery.remaining" => "Mức pin còn lại",
                "battery.charging" => "Trạng thái sạc",
                "power.ac" => "Nguồn AC",
                _ => card.Title,
            };
            AddRow(groups, group, ProjectSensor(label, card.ValueText, card.Unit == "bool" ? "" : card.Unit, card.StatusText,
                observation?.Measurement, observation?.DeviceAlias, stats, card.Capability.Api));
        }

        // Display names are not identities. Pair only one discrete Windows adapter with one
        // NVML device carrying the same validated LUID, even when two boards have the same name.
        var identities = CounterRows.Select(r => r.Observation).Where(r =>
            r.Kind is PerformanceCounterKind.WindowsGpuIntegratedRole or PerformanceCounterKind.NvidiaUtilization).ToArray();
        var gpuGroups = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var matches in identities.Where(r => r.AdapterLuid.HasValue).GroupBy(r => r.AdapterLuid))
        {
            var pair = matches.ToArray();
            if (pair.Length != 2) { continue; }
            var windows = pair.FirstOrDefault(r => r.Kind == PerformanceCounterKind.WindowsGpuIntegratedRole && r.Measurement.Value == 0);
            var nvml = pair.FirstOrDefault(r => r.Kind == PerformanceCounterKind.NvidiaUtilization);
            if (windows is null || nvml is null) { continue; }
            var name = nvml.AdapterName ?? windows.AdapterName ?? "GPU";
            if (identities.Any(r => r.AdapterLuid != matches.Key && string.Equals(r.AdapterName, name, StringComparison.OrdinalIgnoreCase)) ||
                name == "GPU") { name += " · Windows " + windows.Alias[^2..]; }
            gpuGroups.Add(windows.Alias, name);
            gpuGroups.Add(nvml.Alias, name);
        }
        foreach (var identity in identities)
        {
            if (gpuGroups.ContainsKey(identity.Alias)) { continue; }
            var name = identity.AdapterName;
            gpuGroups.Add(identity.Alias, name is not null &&
                identities.Count(r => string.Equals(r.AdapterName, name, StringComparison.OrdinalIgnoreCase)) == 1
                ? name : SeparateGpu(identity.Alias, name));
        }
        static string SeparateGpu(string alias, string? name = null) =>
            (name ?? "GPU") + (alias.StartsWith("nvml-", StringComparison.Ordinal) ? " · NVIDIA " : " · Windows ") + alias[^2..];
        string GpuGroup(string alias) => gpuGroups.TryGetValue(alias, out var group) ? group : SeparateGpu(alias);
        var multipleBatteries = CounterRows.Count(row => row.Observation.Kind == PerformanceCounterKind.BatteryVoltage) > 1;

        foreach (var row in CounterRows)
        {
            var counter = row.Observation;
            if (counter.Measurement.Quality == MeasurementQuality.Synthetic && IsPrivatePreview ||
                counter.Kind is PerformanceCounterKind.OverviewDiskRead or PerformanceCounterKind.OverviewDiskWrite) { continue; }
            var group = counter.Alias.StartsWith("dxcore-gpu-", StringComparison.Ordinal) || counter.Alias.StartsWith("nvml-gpu-", StringComparison.Ordinal)
                ? GpuGroup(counter.Alias)
                : PerformanceCounterReading.IsBatterySensor(counter.Kind) ? "Pin và nguồn"
                : counter.Kind == PerformanceCounterKind.AcpiThermalZoneTemperature ? board
                : counter.Kind == PerformanceCounterKind.LogicalProcessorUtilization ? "CPU · Từng luồng"
                : counter.Alias.StartsWith("cpu-", StringComparison.Ordinal) ? "CPU"
                : counter.Alias.StartsWith("dimm-", StringComparison.Ordinal) ? "RAM"
                : PerformanceCounterReading.IsPhysicalDiskRate(counter.Kind) ? DiskGroup(uint.Parse(counter.Alias.AsSpan(10), CultureInfo.InvariantCulture))
                : counter.Alias.StartsWith("disk-", StringComparison.Ordinal) ? "I/O ổ vật lý"
                : "Bộ đếm thiết bị khác";
            var label = counter.Kind switch
            {
                PerformanceCounterKind.AcpiThermalZoneTemperature => $"ACPI · {counter.Alias[5..]}",
                PerformanceCounterKind.NvidiaUtilization => "Tải nhân GPU",
                PerformanceCounterKind.NvidiaMemoryActivity => "Hoạt động đọc/ghi bộ nhớ GPU",
                PerformanceCounterKind.NvidiaMemoryTemperature => "Nhiệt bộ nhớ GPU",
                PerformanceCounterKind.NvidiaMemoryJunctionTemperature => "Nhiệt VRAM · Junction",
                PerformanceCounterKind.NvidiaHotspotTemperature => "Nhiệt điểm nóng GPU",
                PerformanceCounterKind.NvidiaCoreVoltage => "Điện áp nhân GPU",
                PerformanceCounterKind.NvidiaFanRpm => "Quạt GPU · RPM cao nhất do driver báo",
                PerformanceCounterKind.NvidiaTemperature or PerformanceCounterKind.NvidiaNvapiCoreTemperature => "Nhiệt nhân GPU",
                PerformanceCounterKind.NvidiaPower => "Công suất GPU",
                PerformanceCounterKind.NvidiaCoreClock => "Xung nhân GPU",
                PerformanceCounterKind.NvidiaMemoryClock => "Xung bộ nhớ GPU",
                PerformanceCounterKind.NvidiaMemoryUsed => "VRAM đã dùng",
                PerformanceCounterKind.NvidiaMemoryTotal => "Tổng VRAM",
                _ => row.Name,
            };
            AddRow(groups, group, PerformanceCounterReading.IsBatterySensor(counter.Kind)
                ? new(multipleBatteries ? $"Pin {int.Parse(counter.Alias.AsSpan(^2), CultureInfo.InvariantCulture) + 1} · {label}" : label,
                    row.ValueText, row.Unit, "—", "—", "—", counter.Measurement.Source, row.StatusText, counter.Measurement.TimestampUtc)
                    { PlotValue = counter.Measurement.Quality == MeasurementQuality.Measured ? counter.Measurement.Value : null }
                : ProjectSensor(label, row.ValueText, row.Unit, row.StatusText,
                    counter.Measurement, counter.Alias, stats, counter.Measurement.Source));
        }

        if (identities.Length == 0)
        {
            foreach (var gpuName in Overview.DisplayAdapterNames)
            {
                AddRow(groups, $"GPU · {gpuName}", UnsupportedSensor("Tải GPU", "%"));
                AddRow(groups, $"GPU · {gpuName}", UnsupportedSensor("Nhiệt nhân GPU", "°C"));
            }
        }

        foreach (var nvidia in CounterRows.Where(row => row.Observation.Kind == PerformanceCounterKind.NvidiaUtilization))
        {
            var group = GpuGroup(nvidia.Observation.Alias);
            if (!CounterRows.Any(row => row.Observation.Alias == nvidia.Observation.Alias &&
                row.Observation.Kind == PerformanceCounterKind.NvidiaHotspotTemperature))
            {
                AddRow(groups, group, UnsupportedSensor("Nhiệt điểm nóng GPU", "°C"));
            }
            if (!CounterRows.Any(row => row.Observation.Alias == nvidia.Observation.Alias &&
                row.Observation.Kind is PerformanceCounterKind.NvidiaMemoryTemperature or PerformanceCounterKind.NvidiaMemoryJunctionTemperature))
            {
                AddRow(groups, group, UnsupportedSensor("Nhiệt bộ nhớ GPU", "°C"));
            }
            if (!CounterRows.Any(row => row.Observation.Alias == nvidia.Observation.Alias &&
                row.Observation.Kind == PerformanceCounterKind.NvidiaCoreVoltage))
            {
                AddRow(groups, group, UnsupportedSensor("Điện áp nhân GPU", "V"));
            }
            if (!CounterRows.Any(row => row.Observation.Alias == nvidia.Observation.Alias &&
                row.Observation.Kind == PerformanceCounterKind.NvidiaFanRpm))
            {
                AddRow(groups, group, UnsupportedSensor("Tốc độ quạt GPU", "RPM"));
            }
        }

        if (Cards.Any(card => card.Capability.MetricId.StartsWith("battery.", StringComparison.Ordinal)) &&
            !CounterRows.Any(row => PerformanceCounterReading.IsBatterySensor(row.Observation.Kind)))
        {
            AddRow(groups, "Pin và nguồn", UnsupportedSensor("Điện áp pin", "V"));
            AddRow(groups, "Pin và nguồn", UnsupportedSensor("Dung lượng sạc đầy", "mWh"));
            AddRow(groups, "Pin và nguồn", UnsupportedSensor("Mức hao mòn pin", "%"));
        }

        if (advancedCpu is { } cpu)
        {
            AddRow(groups, "CPU", AdvancedSensor("Nhiệt CPU package", cpu.PackageC, "°C", "Intel DTS", newAdvancedCpu, receivedAt: _intelCpuReceived));
            AddRow(groups, "CPU", AdvancedSensor("Công suất CPU package", cpu.PackageW, "W", "Intel RAPL", newAdvancedCpu, receivedAt: _intelCpuReceived));
            AddRow(groups, "CPU", AdvancedSensor("Xung hiệu dụng trung bình", CpuEffectiveMhz, "MHz", "Intel APERF/MPERF", newAdvancedCpu, receivedAt: _intelCpuReceived));
            for (var i = 0; i < cpu.Cores.Length; i++)
            {
                var core = cpu.Cores[i];
                AddRow(groups, "CPU · Từng nhân", AdvancedSensor($"Nhiệt nhân {i + 1} ({core.Group}:{core.FirstLogical})", core.C, "°C", "Intel DTS", newAdvancedCpu, receivedAt: _intelCpuReceived));
            }
            foreach (var logical in cpu.Logical)
            {
                AddRow(groups, "CPU · Từng luồng", AdvancedSensor($"Xung hiệu dụng {logical.Group}:{logical.Index}", logical.EffectiveMHz, "MHz", "Intel APERF/MPERF", newAdvancedCpu, receivedAt: _intelCpuReceived));
            }
        }

        foreach (var dimm in _spdTemperatures)
        {
            var row = AdvancedSensor($"Nhiệt module {dimm.Alias}", dimm.Celsius, "°C", "DDR5 SPD", newSpd, receivedAt: _gamingSpdReceived);
            AddRow(groups, "RAM", row with { Status = "Đo trực tiếp · chưa xác minh khe vật lý" });
        }

        // Match the IGCL device to exactly one Windows adapter before displaying any values.
        var mappedIntel = CounterRows.Where(row => row.Observation.Kind == PerformanceCounterKind.WindowsGpuIntegratedRole &&
            row.Observation.Measurement.Value == 1 && row.Observation.AdapterLuid is not null).Take(2).ToArray();
        if (_intelUhdReadings.Count != 0 && mappedIntel is [var adapter] && adapter.Observation.AdapterLuid is { } luid)
        {
            var alias = FormattableString.Invariant($"intel-igpu-{luid:X16}");
            foreach (var observation in _intelUhdReadings)
            {
                if (observation.ProviderId != CollectorProfile.IntelUhdProviderId || observation.DeviceAlias != alias ||
                    observation.Measurement.TimestampUtc > now || now - observation.Measurement.TimestampUtc > TimeSpan.FromSeconds(5)) { continue; }
                var name = observation.Capability.MetricId switch
                {
                    "gpu.intel.clock" => "Xung nhân GPU",
                    "gpu.intel.power" => "Công suất miền GPU",
                    "gpu.intel.temperature" => "Nhiệt GPU",
                    _ => null,
                };
                if (name is null) { continue; }
                var measurement = observation.Measurement;
                var row = AdvancedSensor(name, measurement.Quality == MeasurementQuality.Measured ? measurement.Value : null,
                    measurement.Unit, measurement.Source, true, alias, measurement.TimestampUtc);
                if (measurement.Reason == "IntelTelemetryUnsupported") { row = row with { Status = "Driver không hỗ trợ" }; }
                if (_oldestDisplayedIntelGpuUtc is null || measurement.TimestampUtc < _oldestDisplayedIntelGpuUtc)
                { _oldestDisplayedIntelGpuUtc = measurement.TimestampUtc; }
                AddRow(groups, GpuGroup(adapter.Observation.Alias), row with { MetricId = measurement.MetricId });
            }
        }

        if (_storageHealth is { WindowsDisks: { } currentDisks } healthSnapshot)
        {
            var measuredAt = healthSnapshot.Observations[0].Measurement.TimestampUtc;
            foreach (var disk in currentDisks.OrderBy(item => item.Number))
            {
                var group = DiskGroup(disk.Number);
                var health = disk.HealthStatus switch { 0 => "Tốt", 1 => "Cảnh báo", 2 => "Không tốt", _ => "N/A" };
                var bus = disk.BusType switch
                {
                    1 => "SCSI",
                    3 => "ATA",
                    7 => "USB",
                    8 => "RAID",
                    10 => "SAS",
                    11 => "SATA",
                    12 => "SD",
                    13 => "MMC",
                    17 => "NVMe",
                    _ => "N/A",
                };
                var source = "Windows MSFT_Disk";
                AddRow(groups, group, new("Trạng thái ổ theo Windows", health, "", "—", "—", "—", source,
                    disk.HealthStatus.HasValue ? "Trạng thái Windows lúc mở phiên" : "Windows chưa báo trạng thái", measuredAt) { MetricId = "storage.windows.disk.health" });
                AddRow(groups, group, new("Dung lượng", Format(disk.CapacityBytes / 1073741824d), "GiB", "—", "—", "—", source, bus, measuredAt));
                if (disk.Smart is { } smart)
                {
                    string[] labels = ["Nhiệt độ NVMe", "Dung lượng dự phòng", "Ngưỡng dự phòng", "Độ bền đã dùng",
                        "Cảnh báo NVMe", "Giờ hoạt động", "Lần tắt không an toàn", "Lỗi dữ liệu"];
                    for (var index = 0; index < smart.Count; index++)
                    {
                        var capability = StorageHealthSnapshot.Capabilities[index];
                        var value = smart[index];
                        AddRow(groups, group, new(labels[index], value is { } measured ? Format(measured) : "N/A", capability.Unit,
                            "—", "—", "—", capability.Api, value.HasValue ? "Ảnh chụp lúc mở phiên" : "Ổ không trả giá trị hợp lệ", measuredAt) { MetricId = capability.MetricId });
                    }
                }
            }
        }

        foreach (var card in StorageHealthCards)
        {
            var group = windowsDisk is { } number ? DiskGroup(number)
                : _storageHealth?.IsWindowsVolume == true ? "Ổ vật lý chứa Windows" : "NVMe";
            AddRow(groups, group,
                ProjectSensor(card.Title, card.ValueText, card.Unit, card.StatusText, card.Observation?.Measurement,
                    card.Observation?.DeviceAlias, stats, card.Capability.Api));
        }

        if (_spdTemperatures.Count == 0 && !CounterRows.Any(row => row.Observation.Kind == PerformanceCounterKind.ExternalDimmTemperature) &&
            (portable is null || !DimmReadings(portable.Sensors).Any()))
        {
            AddRow(groups, "RAM", UnsupportedSensor("Nhiệt độ từng module", "°C"));
        }

        if (PreviewProfile?.IncludesWindowsVolumeHealth == true || PreviewProfile?.IsIntegratedOverview == true)
        {
            if (!CounterRows.Any(row => row.Observation.Kind == PerformanceCounterKind.LogicalProcessorUtilization))
            {
                var reason = _counterSnapshot?.Reason == "PdhLogicalCpuLimit"
                    ? "Vượt giới hạn 128 CPU logic hoặc ngân sách bộ đếm của lượt đo."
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

        }

        AddPortableSensorRows(groups, portable);
        var next = new List<SensorDisplayGroup>(groups.Count);
        foreach (var (name, rows) in groups.OrderBy(group => group.Key switch
        {
            _ when group.Key.StartsWith("Bo mạch chủ", StringComparison.Ordinal) => 0,
            "CPU" => 1,
            "CPU · Từng nhân" or "CPU · Từng luồng" => 2,
            "RAM" => 3,
            "Pin và nguồn" => 6,
            _ when group.Key.StartsWith("Ổ ", StringComparison.Ordinal) ||
                group.Key.StartsWith("I/O ", StringComparison.Ordinal) ||
                group.Key.StartsWith("NVMe", StringComparison.Ordinal) ||
                group.Key.StartsWith("Thẻ ", StringComparison.Ordinal) ||
                group.Key.StartsWith("Đầu đọc thẻ", StringComparison.Ordinal) => 5,
            "Bộ đếm thiết bị khác" => 8,
            _ => 4,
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
        SensorRowsUpdated?.Invoke();
    }


    private static SensorDisplayRow UnsupportedSensor(string name, string unit) =>
        new(name, "N/A", unit, "—", "—", "—", "Chưa có nguồn được xác minh",
            "Chỉ số chưa khả dụng qua nguồn hiện tại", null);

    private SensorDisplayRow AdvancedSensor(string name, double? value, string unit, string source,
        bool newSample, string device = "", DateTimeOffset? timestamp = null, long? receivedAt = null)
    {
        var key = (source, device, name);
        var hasStats = _advancedStatistics.TryGetValue(key, out var entry);
        var valid = value is { } number && double.IsFinite(number);
        if (newSample && valid && (hasStats || _advancedStatistics.Count < MaximumAdvancedStatistics) &&
            (timestamp is null || entry.Timestamp is null || timestamp > entry.Timestamp))
        {
            entry.Values.Add(value!.Value, MeasurementQuality.Measured);
            entry.Timestamp = timestamp ?? (receivedAt is { } ticks ? _time.GetUtcNow() - _time.GetElapsedTime(ticks) : null);
            _advancedStatistics[key] = entry;
            hasStats = true;
        }
        return new(name, valid ? Format(value!.Value) : "N/A", unit, hasStats ? Format(entry.Values.Minimum) : "—",
            hasStats ? Format(entry.Values.Maximum) : "—", hasStats ? Format(entry.Values.Average) : "—",
            source, valid ? "Đo trực tiếp" : "Chưa có mẫu hợp lệ", timestamp ?? (valid ? entry.Timestamp : null))
            { PlotValue = valid ? value : null };
    }

    private static void AddRow(Dictionary<string, List<SensorDisplayRow>> groups, string group, SensorDisplayRow row)
    {
        if (!groups.TryGetValue(group, out var rows)) { groups.Add(group, rows = []); }
        rows.Add(row);
    }

    private static SensorDisplayRow ProjectSensor(string name, string current, string unit, string status,
        Measurement? measurement, string? device, Dictionary<(string Metric, string Device, string Source), SensorStatistics> stats, string source)
    {
        var scale = unit is "MiB" or "MiB/s" && measurement?.Unit is "B" or "B/s" ? 1048576d : 1d;
        var plot = unit.Length != 0 && measurement?.Quality is MeasurementQuality.Measured or MeasurementQuality.Synthetic
            ? measurement.Value / scale : null;
        if (measurement is null || device is null || !stats.TryGetValue((measurement.MetricId, device, measurement.Source), out var values) || values.IsMixed)
        { return new(name, current, unit, "—", "—", "—", measurement?.Source ?? source, status, measurement?.TimestampUtc) { PlotValue = plot, MetricId = measurement?.MetricId }; }
        var digits = measurement.MetricId == "gpu.nvidia.voltage.core" ? "0.000" : "0.##";
        return new(name, current, unit, Format(values.Minimum / scale, digits), Format(values.Maximum / scale, digits),
            Format(values.Average / scale, digits), measurement.Source, status, measurement.TimestampUtc) { PlotValue = plot, MetricId = measurement?.MetricId };
    }

    private static string Format(double value, string digits = "0.##") => value.ToString(digits, CultureInfo.CurrentCulture);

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

    // Retain summaries only for complete blocks of immutable frames in the current
    // window. Never match by sequence alone: a new session can reuse those numbers.
    internal sealed class SensorHistoryStatistics
    {
        private const int BlockSize = 20;
        private sealed class Block
        {
            internal readonly HistoryFrame[] Frames = new HistoryFrame[BlockSize];
            internal readonly Dictionary<(string Metric, string Device, string Source), SensorStatistics> Values = [];

            internal bool Matches(IReadOnlyList<HistoryFrame> frames, int start)
            {
                for (var i = 0; i < BlockSize; i++)
                {
                    if (!ReferenceEquals(Frames[i], frames[start + i])) { return false; }
                }
                return true;
            }
        }

        private Dictionary<HistoryFrame, Block> _blocks = new(ReferenceEqualityComparer.Instance);
        private Dictionary<HistoryFrame, Block> _next = new(ReferenceEqualityComparer.Instance);
        internal Dictionary<(string Metric, string Device, string Source), SensorStatistics> Values { get; } = [];

        internal void Update(IReadOnlyList<HistoryFrame> frames)
        {
            Values.Clear();
            var start = 0;
            // Leave a partial prefix when the rolling buffer evicts the oldest samples.
            while (start < frames.Count && start < BlockSize && _blocks.Count > 0 && !_blocks.ContainsKey(frames[start]))
            {
                AddFrame(Values, frames[start++]);
            }
            for (; start <= frames.Count - BlockSize; start += BlockSize)
            {
                var first = frames[start];
                if (!_blocks.TryGetValue(first, out var block) || !block.Matches(frames, start))
                {
                    block = new Block();
                    for (var i = 0; i < BlockSize; i++)
                    {
                        block.Frames[i] = frames[start + i];
                        AddFrame(block.Values, frames[start + i]);
                    }
                }
                _next[first] = block;
                foreach (var (key, partial) in block.Values)
                {
                    Values.TryGetValue(key, out var aggregate);
                    aggregate.Merge(partial);
                    Values[key] = aggregate;
                }
            }
            _blocks.Clear();
            (_blocks, _next) = (_next, _blocks);
            for (; start < frames.Count; start++) { AddFrame(Values, frames[start]); }
        }

        private static void AddFrame(Dictionary<(string Metric, string Device, string Source), SensorStatistics> stats, HistoryFrame frame)
        {
            foreach (var observation in frame.Observations) { AddStatistics(stats, observation.Measurement, observation.DeviceAlias); }
            if (frame.Sources?.Counters is not { } counters) { return; }
            foreach (var reading in counters.Readings)
            {
                if (!PerformanceCounterReading.IsBatterySensor(reading.Kind)) { AddStatistics(stats, reading.Measurement, reading.Alias); }
            }
        }
    }

    internal struct SensorStatistics
    {
        private int _count;
        private MeasurementQuality _quality;
        public bool IsMixed { get; private set; }
        public double Minimum { get; private set; }
        public double Maximum { get; private set; }
        public double Average { get; private set; }

        public void Merge(SensorStatistics other)
        {
            if (other._count == 0) { return; }
            if (_count == 0) { this = other; return; }
            IsMixed |= other.IsMixed || _quality != other._quality;
            Minimum = Math.Min(Minimum, other.Minimum);
            Maximum = Math.Max(Maximum, other.Maximum);
            var total = _count + other._count;
            Average = Average * ((double)_count / total) + other.Average * ((double)other._count / total);
            _count = total;
        }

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

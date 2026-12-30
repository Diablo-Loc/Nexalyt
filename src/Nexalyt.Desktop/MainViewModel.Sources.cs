using System.Collections.ObjectModel;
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

    private long? _overviewLiveStartedAt;
    public LivePerformanceTrend LiveTrend { get; } = new();

    public string LiveIndicator => !_monitoringEnabled ? "Chưa giám sát"
        : State is DashboardState.Stopping or DashboardState.Cancelling ? "Đang dừng"
        : _monitoringCancellation is not null && MonitoringSamples > 0 && State == DashboardState.Ready ? "Live"
        : State is DashboardState.Stopped or DashboardState.Cancelled ? "Đã tạm dừng"
        : State == DashboardState.Faulted ? "Giám sát bị gián đoạn"
        : _monitoringCancellation is not null ? "Đang khởi động" : "Chưa giám sát";
    public string LiveElapsed => _monitoringCancellation is not null && MonitoringSamples > 0 &&
        State == DashboardState.Ready && _overviewLiveStartedAt is { } start
        ? _time.GetElapsedTime(start).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)
        : "—";

    public string? OverviewCpuModel => Overview.ProcessorModel;
    private double? CpuReportedMhz => CounterRows.FirstOrDefault(row => row.Observation.Kind == PerformanceCounterKind.WindowsCpuReportedClock)?.Observation.Measurement.Value;
    private double? CpuPdhMhz => FindCardSensor(PerformanceCounterKind.WindowsPdhReportedFrequency)?.Observation.Measurement.Value;
    private double? CpuEffectiveMhz => IntelCpu?.Logical is { Length: > 0 } threads &&
        threads.All(thread => thread.EffectiveMHz.HasValue)
        ? threads.Average(thread => thread.EffectiveMHz!.Value)
        : null;
    public string OverviewCpuClock => (CpuEffectiveMhz ?? PortableCpuClock ?? CpuPdhMhz ?? CpuReportedMhz) is { } mhz
        ? FormattableString.Invariant($"{mhz / 1000d:0.###} GHz") : "N/A";
    public string OverviewCpuClockKind => CpuEffectiveMhz is not null ? "Hiệu dụng TB"
        : PortableCpuClock is not null ? "Xung nhân cao nhất"
        : CpuPdhMhz is not null ? "Xung báo qua PDH"
        : CpuReportedMhz is not null ? "Xung Windows báo" : "Chưa có nguồn";
    public string OverviewCpuClockHint => CpuEffectiveMhz is not null
        ? "Xung hiệu dụng trung bình của toàn CPU theo thời gian trôi qua, tính cả lúc nghỉ."
        : PortableCpuClock is not null ? "Xung nhân cao nhất do nguồn cảm biến báo. Không phải xung hiệu dụng hay mức tăng hiệu năng."
        : CpuPdhMhz is not null || CpuReportedMhz is not null
            ? "Xung cao nhất Windows báo trong mẫu hiện tại. Đây không phải xung hiệu dụng."
            : "Chưa có nguồn xung CPU trong mẫu hiện tại.";
    public string? OverviewCpuRelativePerformance => FindCardSensor(PerformanceCounterKind.WindowsPdhProcessorPerformance)?.Observation.Measurement.Value is { } value
        ? $"Hiệu năng tương đối · {FormatMetricNumber(value)}% danh định"
        : PreviewProfile.IncludesCpuClockProbe ? "Hiệu năng tương đối · N/A" : null;
    internal event Action<long, double?, double?, double?>? IntelCpuSampled;
    private IntelCpuLiveSession.Frame? _intelCpu;
    private long _intelCpuReceived;
    private IntelCpuLiveSession.Frame? IntelCpu => _intelCpu is not null &&
        _time.GetElapsedTime(_intelCpuReceived) <= TimeSpan.FromSeconds(3) ? _intelCpu : null;
    // Reuse the already validated, freshness-gated sample; this getter never starts a helper.
    internal double? DiagnosticCpuTemperature => PortableCpuTemperature ?? IntelCpu?.PackageC;
    internal string DiagnosticCpuTemperatureSource => PortableCpuTemperature is not null ? "LibreHardwareMonitor 0.9.6" : IntelCpu?.PackageC is not null ? "Intel DTS" : "Chưa có nguồn";

    internal void PresentIntelCpu(IntelCpuLiveSession.Frame? frame)
    {
        if (frame is null && _intelCpu is null) { return; }
        var now = _time.GetTimestamp();
        var received = frame?.ReceivedAtQpc;
        if (received.HasValue && (_time.TimestampFrequency != System.Diagnostics.Stopwatch.Frequency || received > now ||
            _time.GetElapsedTime(received.Value, now) > TimeSpan.FromSeconds(3))) { frame = null; }
        _intelCpu = frame;
        _intelCpuReceived = received ?? now;
        if (frame?.ReceivedAtQpc is not null && _time.TimestampFrequency == System.Diagnostics.Stopwatch.Frequency)
        { IntelCpuSampled?.Invoke(_intelCpuReceived, frame.PackageC, frame.PackageW, CpuEffectiveMhz); }
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpuTemperature)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpuPower)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpuThermalHint)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpuEffectiveClock)));
        NotifyOverviewCpuClock();
    }

    internal void ExpireIntelCpu()
    {
        if (_intelCpu is not null && IntelCpu is null) { PresentIntelCpu(null); }
    }

    public string? OverviewCpuEffectiveClock => CpuEffectiveMhz is { } mhz
        ? $"Xung hiệu dụng TB · {FormatMetricNumber(mhz)} MHz"
        : null;

    private void NotifyOverviewCpuClock()
    {
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpuClock)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpuClockKind)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpuClockHint)));
    }

    public string OverviewCpuTemperature => (PortableCpuTemperature ?? IntelCpu?.PackageC) is { } degrees
        ? $"{FormatMetricNumber(degrees)} °C"
        : FormatCardSensor(FindCardSensor(PerformanceCounterKind.ExternalCpuPackageTemperature));
    public string OverviewCpuPower => (PortableCpuPower ?? IntelCpu?.PackageW) is { } watts
        ? $"{FormatMetricNumber(watts)} W"
        : FormatCardSensor(FindCardSensor(PerformanceCounterKind.ExternalCpuPackagePower));
    public sealed record OverviewDimmReading(string Alias, string ValueText, string SourceHint)
    {
        internal double Celsius { get; init; }
    }
    private ReadOnlyCollection<OverviewDimmReading> _spdTemperatures = ReadOnlyCollection<OverviewDimmReading>.Empty;
    public IReadOnlyList<OverviewDimmReading> OverviewDimmTemperatures => PortableDimmTemperatures is { Length: > 0 } portable ? Array.AsReadOnly(portable)
        : _spdTemperatures.Count != 0 ? _spdTemperatures :
        Array.AsReadOnly(CounterRows
            .Where(row => row.Observation.Kind == PerformanceCounterKind.ExternalDimmTemperature &&
                row.Observation.Measurement is { Quality: MeasurementQuality.Measured, Value: not null })
            .OrderBy(row => row.Observation.Alias, StringComparer.Ordinal)
            .Select(row => new OverviewDimmReading(row.Observation.Alias, row.ValueText, "Nguồn cảm biến cục bộ · Chưa xác minh khe vật lý."))
            .ToArray());

    internal void PresentSpdTemperatures(IntelCpuLiveSession.DimmSensor[]? sensors)
    {
        if (sensors is null && _spdTemperatures.Count == 0) { return; }
        _gamingSpdReceived = _time.GetTimestamp();
        _spdTemperatures = sensors is null ? ReadOnlyCollection<OverviewDimmReading>.Empty : Array.AsReadOnly(sensors.OrderBy(sensor => sensor.Address)
            .Select(sensor => new OverviewDimmReading(
                FormattableString.Invariant($"SPD 0x{sensor.Address:X2}"),
                FormattableString.Invariant($"{sensor.Celsius:0.##}"),
                "PawnIO · Cảm biến DDR5 SPD · Chưa xác minh khe vật lý.")
            {
                Celsius = sensor.Celsius,
            }).ToArray());
        PropertyChanged?.Invoke(this, new(nameof(OverviewDimmTemperatures)));
    }

    public string OverviewDimmTemperatureHint => PortableSensors?.MemoryStatus switch
    {
        "Starting" => "Đang nhận diện cảm biến nhiệt theo module RAM.",
        "BusUnavailable" => "Nguồn hiện tại chưa truy cập được bus RAM; chưa xác định có cảm biến nhiệt hay không.",
        "NoModulesDetected" => "Đã nhận diện bus, nhưng nguồn hiện tại chưa đọc được module RAM.",
        "ModulesWithoutTemperature" => "Đã nhận diện module RAM nhưng chưa có số đo nhiệt hợp lệ.",
        "PermissionRequired" => "Cảm biến nhiệt RAM cần quyền đọc phần cứng nâng cao.",
        _ => "Chưa có số đo nhiệt độ theo module RAM từ nguồn hiện tại.",
    };

    public string OverviewCpuThermalHint => PortableSensors is not null ? PortableSensorStatus : IntelCpu is { } frame
        ? "Nhiệt CPU Package và từng nhân · Intel DTS" + Environment.NewLine +
            string.Join(Environment.NewLine, frame.Cores.Select((core, index) =>
                $"Nhân {index + 1} (luồng {core.Group}:{core.FirstLogical}) · " +
                (core.C is { } degrees ? $"{FormatMetricNumber(degrees)} °C" : "N/A"))) +
            Environment.NewLine + "Công suất Package trung bình theo mẫu · Intel RAPL"
        : PreviewProfile?.IncludesEnvironmentSensors != true
        ? "Windows không cung cấp nhiệt độ và công suất CPU package qua nguồn đang dùng."
        : FindCardSensor(PerformanceCounterKind.ExternalCpuPackageTemperature)?.Observation.Measurement.Reason switch
        {
            "ExternalSensorSourceUnavailable" => "Nguồn cảm biến WMI cục bộ không khả dụng. Chỉ nguồn tương thích có xuất WMI mới cung cấp số này.",
            "ExternalSensorDataInvalid" => "Nguồn cảm biến CPU trả dữ liệu thiếu, trùng hoặc ngoài giới hạn.",
            _ => "Nhiệt độ và công suất do nguồn cảm biến CPU package cục bộ báo khi có giá trị.",
        };
    private PerformanceCounterRow? FindCardSensor(PerformanceCounterKind kind) => CounterRows.FirstOrDefault(row => row.Observation.Kind == kind);
    private static string FormatCardSensor(PerformanceCounterRow? sensor) => sensor?.Observation.Measurement.Value is { } number
        ? $"{FormatMetricNumber(number)} {sensor.Unit}" : "N/A";
    public string OverviewRamSpeed => Overview.MemorySpeedMtPerSecond is { } speed
        ? FormattableString.Invariant($"{speed} MT/s") : "N/A";

    public string OverviewRamInstalled => Overview.InstalledMemory is { } installed
        ? Overview.MemoryDeviceCount is > 0 ? $"{installed} · {Overview.MemoryDeviceCount} thanh" : installed : "N/A";
    public string OverviewRamAvailable => FindOverviewCard("memory.physical.available") is { NumericValue: not null } available
        ? $"Khả dụng · {available.ValueText} {available.Unit}" : "Khả dụng · N/A";
    public string OverviewCpuSummary => Overview.CpuInventory ?? (Overview.Entries[^1].Value is { } count && count != "N/A"
        ? count + " luồng khả dụng" : "N/A");

    public string OverviewGpuLabel => Overview.GpuInventory ?? (GpuDescriptionGroups.Count switch
    {
        1 => GpuDescriptionGroups[0].Name,
        > 1 => $"{GpuDescriptionGroups[0].Name} · +{GpuDescriptionGroups.Count - 1}",
        _ => "N/A",
    });

    public string OverviewMemoryLabel => Overview.RamInventory ?? (FindOverviewCard("memory.physical.total") is { NumericValue: not null } ram
        ? $"{ram.ValueText} {ram.Unit} khả dụng cho Windows" : "N/A");
    public string OverviewStorageLabel => _storageHealth?.WindowsPhysicalDisk is { } disk
        ? FormattableString.Invariant($"{disk.Model} · {disk.CapacityBytes / 1073741824d:0.##} GiB")
        : Overview.VolumeInventory ?? (FindOverviewCard("storage.volume.capacity") is { NumericValue: not null } storage
        ? $"{storage.ValueText} {storage.Unit}" : "N/A");

    public MetricCard? OverviewCpu => FindOverviewCard("cpu.utilization");
    public MetricCard? OverviewRam => FindOverviewCard("memory.physical.used.percent");
    public MetricCard? OverviewDisk => FindOverviewCard("storage.volume.available");
    public string OverviewPowerStatus
    {
        get
        {
            var battery = FindOverviewCard("battery.remaining");
            var ac = FindOverviewCard("power.ac")?.NumericValue;
            if (battery?.Reason == "BatteryAbsent") { return ac == 1 ? "Cắm điện · Không có pin" : "Không có pin"; }
            if (battery?.NumericValue is { } percentage)
            {
                var status = FindOverviewCard("battery.charging")?.NumericValue == 1 ? " · Đang sạc"
                    : ac == 1 ? " · Cắm điện" : string.Empty;
                return FormattableString.Invariant($"Pin · {percentage:0}%{status}");
            }
            return ac == 1 ? "Cắm điện · Chưa đọc được pin"
                : ac == 0 ? "Không cắm điện · Chưa đọc được pin" : "Nguồn · Chưa có số đo";
        }
    }
    public sealed record OverviewGpuChoice(string Key, string Number, string Label, bool UsesNvml, bool? Integrated = null)
    {
        public string? PortableDevice { get; init; }
        public ulong? AdapterLuid { get; init; }
    }

    private readonly ReadOnlyCollection<OverviewGpuChoice> _startupGpuChoices;
    public IReadOnlyList<OverviewGpuChoice> OverviewGpuChoices { get; private set; }
    public IReadOnlyList<OverviewGpuChoice> HomeGpuChoices { get; private set; } = [];
    private string _selectedOverviewGpuKey;
    private bool _overviewGpuSelectedManually;

    private static ReadOnlyCollection<OverviewGpuChoice> CreateStartupGpuChoices(IReadOnlyList<string> names)
    {
        if (names.Count == 0) { return Array.AsReadOnly<OverviewGpuChoice>([new("pending-inventory", "1", "Chưa xác định được GPU", false)]); }
        return Array.AsReadOnly(names.Take(8).Select((name, index) =>
            new OverviewGpuChoice($"pending-inventory-{index}", (index + 1).ToString(CultureInfo.InvariantCulture), name, false)).ToArray());
    }

    public string SelectedOverviewGpuKey
    {
        get => _selectedOverviewGpuKey;
        set
        {
            if (_selectedOverviewGpuKey == value || !OverviewGpuChoices.Concat(HomeGpuChoices).Any(choice => choice.Key == value)) { return; }
            _selectedOverviewGpuKey = value;
            _overviewGpuSelectedManually = true;
            PropertyChanged?.Invoke(this, new(nameof(SelectedOverviewGpuKey)));
            NotifyOverviewGpuReadout();
        }
    }

    private OverviewGpuChoice SelectedOverviewGpu => OverviewGpuChoices.Concat(HomeGpuChoices).First(choice => choice.Key == _selectedOverviewGpuKey);

    public PerformanceCounterRow? OverviewGpu
    {
        get
        {
            if (SelectedOverviewGpu.UsesNvml) { return FindOverviewGpuCounter(PerformanceCounterKind.NvidiaUtilization); }
            var dxCore = FindOverviewGpuCounter(PerformanceCounterKind.WindowsGpuEngineLoad);
            return dxCore?.Observation.Measurement.Value is not null ? dxCore
                : FindOverviewGpuCounter(PerformanceCounterKind.OverviewAdapterGpuLoad) ?? dxCore;
        }
    }
    public double? OverviewGpuLoadValue => SelectedOverviewGpu.PortableDevice is not null
        ? PortableGpuLoad(SelectedPortableGpuSensors) : OverviewGpu?.Observation.Measurement.Value;
    public string OverviewGpuLoadText => OverviewGpuLoadValue is { } value ? FormatMetricNumber(value) : "N/A";
    public string OverviewGpuStatus => SelectedOverviewGpu.Label;
    private IReadOnlyList<MetricObservation> _intelUhdReadings = [];
    internal bool HasMappedIntelUhd => CounterRows.Count(row => row.Observation.Kind == PerformanceCounterKind.WindowsGpuIntegratedRole &&
        row.Observation.Measurement.Value == 1 && row.Observation.AdapterLuid is not null) == 1;

    internal void PresentIntelUhd(IReadOnlyList<MetricObservation>? readings)
    {
        if (_intelUhdReadings.Count == 0 && readings is null) { return; }
        _intelUhdReadings = readings ?? [];
        if (FindOverviewGpuCounter(PerformanceCounterKind.WindowsGpuIntegratedRole)?.Observation.AdapterLuid is null) { return; }
        NotifyOverviewGpuSensorReadout();
    }

    internal void SelectIntelUhdForEvidence()
    {
        var role = CounterRows.FirstOrDefault(row => row.Observation.AdapterLuid.HasValue);
        if (role is not null) { SelectedOverviewGpuKey = role.Observation.Alias; }
    }

    private Measurement? IntelUhdValue(string metric)
    {
        var selected = FindOverviewGpuCounter(PerformanceCounterKind.WindowsGpuIntegratedRole);
        if (SelectedOverviewGpu.UsesNvml || selected?.Observation.AdapterLuid is not { } luid) { return null; }
        foreach (var reading in _intelUhdReadings)
        {
            if (reading.ProviderId == CollectorProfile.IntelUhdProviderId && reading.DeviceAlias ==
                "intel-igpu-" + luid.ToString("X16", CultureInfo.InvariantCulture) &&
                reading.Capability.MetricId == "gpu.intel." + metric &&
                reading.Measurement.Quality is MeasurementQuality.Measured or MeasurementQuality.Unavailable &&
                reading.Measurement.TimestampUtc <= _time.GetUtcNow() &&
                _time.GetUtcNow() - reading.Measurement.TimestampUtc <= TimeSpan.FromSeconds(5))
            { return reading.Measurement; }
        }
        return null;
    }

    private string? IntelUhdText(string metric) => IntelUhdValue(metric) is { Value: { } value } reading
        ? $"{FormatMetricNumber(value)} {reading.Unit}" : null;
    private string? IntelUhdHint(string metric) => IntelUhdValue(metric) switch
    {
        { Quality: MeasurementQuality.Measured } => "Intel IGCL · số đo của Intel UHD đang chọn.",
        { Reason: "IntelTelemetryUnsupported" } => "Driver Intel không hỗ trợ chỉ số này qua IGCL.",
        { Reason: "IntelTelemetryWarmup" } => "Đang chờ mẫu thứ hai để tính công suất trung bình.",
        { } => "Intel IGCL chưa trả số đo hợp lệ cho chỉ số này.",
        _ => null,
    };
    public string OverviewGpuSourceStatus => SelectedOverviewGpu.PortableDevice is not null ? "Cảm biến GPU · LibreHardwareMonitor"
        : PreviewProfile?.IncludesNativeGpu != true
        ? "Cảm biến GPU · Chưa có nguồn phù hợp với driver"
        : OverviewGpu?.Observation.Measurement.Value is null ? "Tải GPU · Chưa có số đo" : "Tải GPU · Có số đo";
    public string OverviewGpuDataHint => SelectedOverviewGpu.PortableDevice is not null ? PortableGpuHint
        : SelectedOverviewGpu.Key.StartsWith("pending-", StringComparison.Ordinal)
        ? "Tên do Windows báo. Chưa có số đo gắn với tên này."
        : "Mỗi số đo thuộc adapter do nguồn này báo. Tải Windows là tải engine cao nhất. Trạng thái ngủ chưa xác định.";
    public string OverviewGpuMemoryLabel => SelectedOverviewGpu.PortableDevice is not null ? PortableGpuMemory.Label
        : SelectedOverviewGpu.UsesNvml ? "VRAM dùng / tổng"
        : UseDxCoreDedicatedCapacity ? (PdhDedicatedUsed is null ? "Bộ nhớ riêng · Tổng" : "VRAM dùng / tổng")
        : DxCoreSharedUsed is not null ? (DxCoreSharedCapacity is null ? "RAM chung đang dùng" : "RAM chung dùng / tối đa")
        : DxCoreSharedCapacity is not null ? "RAM chung tối đa" : "Bộ nhớ GPU";
    public string OverviewGpuMemory => SelectedOverviewGpu.PortableDevice is not null
        ? FormatPair(PortableGpuMemory.Used, PortableGpuMemory.Total, "GiB", 1024)
        : SelectedOverviewGpu.UsesNvml
        ? FormatPair(GpuValue(PerformanceCounterKind.NvidiaMemoryUsed), GpuValue(PerformanceCounterKind.NvidiaMemoryTotal), "GiB", 1073741824d)
        : UseDxCoreDedicatedCapacity ? PdhDedicatedUsed is { } dedicated
            ? FormatPair(dedicated, DxCoreDedicatedCapacity, "GiB", 1073741824d)
            : FormatGpuValue(PerformanceCounterKind.WindowsGpuDedicatedCapacity, "GiB", 1073741824d)
        : DxCoreSharedUsed is { } shared ? DxCoreSharedCapacity is { } sharedLimit
            ? FormatPair(shared, sharedLimit, "GiB", 1073741824d)
            : $"{FormatMetricNumber(shared / 1073741824d)} GiB"
        : FormatGpuValue(PerformanceCounterKind.WindowsGpuSharedMaximum, "GiB", 1073741824d);
    private double? DxCoreDedicatedCapacity => GpuValue(PerformanceCounterKind.WindowsGpuDedicatedCapacity);
    private double? DxCoreSharedUsed => GpuValue(PerformanceCounterKind.WindowsGpuSharedResident) ??
        GpuValue(PerformanceCounterKind.OverviewAdapterSharedBytes);
    private double? PdhDedicatedUsed => GpuValue(PerformanceCounterKind.OverviewAdapterDedicatedBytes);
    private double? DxCoreSharedCapacity => GpuValue(PerformanceCounterKind.WindowsGpuSharedMaximum);
    private bool UseDxCoreDedicatedCapacity => SelectedOverviewGpu.Integrated != true && DxCoreDedicatedCapacity is > 0;
    private string GpuSensorHint(PerformanceCounterKind kind) => FindOverviewGpuCounter(kind)?.Observation.Measurement.Reason switch
    {
        "GpuSensorAccessDenied" => "Driver từ chối đọc cảm biến.",
        "GpuDeviceRemoved" => "Adapter không còn khả dụng trong phiên này.",
        "GpuValueInvalid" => "Giá trị nguồn trả về không hợp lệ.",
        "GpuPowerReferenceUnavailable" => "Không đọc được giới hạn của nguồn để kiểm tra số đo công suất.",
        "GpuSensorUnsupported" => "Driver không cung cấp chỉ số này qua nguồn đang dùng.",
        "GpuNvapiIntegrityRejected" => "Thư viện cảm biến NVIDIA chưa vượt qua kiểm tra toàn vẹn.",
        "GpuPciIdentityUnavailable" or "GpuPciIdentityMismatch" => "Chưa xác minh được cảm biến với đúng GPU vật lý; không ghép theo tên hoặc thứ tự.",
        "GpuNvapiInitializationFailed" => "Nguồn cảm biến NVIDIA chưa khởi tạo được trong ngữ cảnh hiện tại.",
        "GpuNvapiReadFailed" => "Nguồn NVIDIA chưa trả số đo nhiệt hợp lệ cho GPU đã đối chiếu.",
        null when FindOverviewGpuCounter(kind) is { Observation.Measurement.Value: not null } row => $"Nguồn {row.Observation.Measurement.Source} · số đo của GPU đang chọn.",
        _ when _counterError == "CounterSourceExpired" => "Số đo trước đã hết hạn.",
        _ when LiveIndicator != "Live" => "Chưa có mẫu Live.",
        _ when !SelectedOverviewGpu.UsesNvml => "Nguồn Windows của adapter này chưa cung cấp cảm biến. NVML chỉ đọc adapter NVIDIA đã xác minh khi được bật.",
        _ => "Nguồn NVIDIA chưa trả mẫu hợp lệ.",
    };
    private PerformanceCounterKind OverviewNvidiaTemperatureKind =>
        GpuValue(PerformanceCounterKind.NvidiaNvapiCoreTemperature).HasValue ||
        FindOverviewGpuCounter(PerformanceCounterKind.NvidiaTemperature) is null && FindOverviewGpuCounter(PerformanceCounterKind.NvidiaNvapiCoreTemperature) is not null
            ? PerformanceCounterKind.NvidiaNvapiCoreTemperature : PerformanceCounterKind.NvidiaTemperature;
    public string OverviewGpuThermalHint => SelectedOverviewGpu.PortableDevice is not null ? PortableGpuHint : IntelUhdHint("temperature") ?? GpuSensorHint(OverviewNvidiaTemperatureKind);
    internal string OverviewGpuTemperatureState => SelectedOverviewGpu.PortableDevice is not null
        ? PortableGpuValue(SelectedPortableGpuSensors, "Temperature", "GPU Core") is not null ? "Measured" : "Unavailable"
        : FindOverviewGpuCounter(OverviewNvidiaTemperatureKind)?.Observation.Measurement is { } reading
        ? reading.Value is not null ? "Measured" : reading.Reason ?? "Unavailable" : "Unavailable";
    public string OverviewGpuPowerHint => SelectedOverviewGpu.PortableDevice is not null ? PortableGpuHint : IntelUhdHint("power") ?? GpuSensorHint(PerformanceCounterKind.NvidiaPower);
    public string OverviewGpuTemperature => SelectedOverviewGpu.PortableDevice is not null ? PortableGpuText("Temperature", "GPU Core", "°C") : IntelUhdText("temperature") ?? FormatGpuValue(OverviewNvidiaTemperatureKind, "°C");
    public string OverviewGpuPower => SelectedOverviewGpu.PortableDevice is not null ? "N/A" : IntelUhdText("power") ?? FormatGpuValue(PerformanceCounterKind.NvidiaPower, "W");
    public string OverviewGpuClock => SelectedOverviewGpu.PortableDevice is not null ? PortableGpuText("Clock", "GPU Core", "MHz") : IntelUhdText("clock") ?? FormatGpuValue(PerformanceCounterKind.NvidiaCoreClock, "MHz");
    public string OverviewGpuClockHint => SelectedOverviewGpu.PortableDevice is not null ? PortableGpuHint : IntelUhdHint("clock") ?? $"Xung nhân · {OverviewGpuClock}\nXung bộ nhớ · {FormatGpuValue(PerformanceCounterKind.NvidiaMemoryClock, "MHz")}\n{GpuSensorHint(PerformanceCounterKind.NvidiaCoreClock)}";

    public string OverviewRamCapacity => FormatPair(FindOverviewCard("memory.physical.used")?.NumericValue,
        FindOverviewCard("memory.physical.total")?.NumericValue, "GiB");

    private static string FormatPair(double? used, double? total, string unit, double divisor = 1)
    {
        if (used is null && total is null) { return "N/A"; }
        return $"{FormatMetricNumber(used / divisor)} / {FormatMetricNumber(total / divisor)} {unit}";
    }

    private static string FormatMetricNumber(double? value) => value is { } number
        ? number.ToString("0.#", CultureInfo.InvariantCulture) : "N/A";

    private PerformanceCounterRow? FindOverviewGpuCounter(PerformanceCounterKind kind)
    {
        foreach (var row in CounterRows)
        {
            if (row.Observation.Kind == kind && row.Observation.Alias == _selectedOverviewGpuKey) { return row; }
        }

        return null;
    }

    private double? GpuValue(PerformanceCounterKind kind) => FindOverviewGpuCounter(kind)?.Observation.Measurement.Value;

    private string FormatGpuValue(PerformanceCounterKind kind, string unit, double divisor = 1) =>
        GpuValue(kind) is { } value ? $"{FormatMetricNumber(value / divisor)} {unit}" : "N/A";

    private void RefreshOverviewGpuChoices()
    {
        // Aliases belong to their respective APIs. A matching ordinal does not identify the same device.
        var choices = new List<OverviewGpuChoice>(16);
        var currentNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in CounterRows)
        {
            var reading = row.Observation;
            if (reading.Kind != PerformanceCounterKind.NvidiaUtilization) { continue; }
            var slot = int.Parse(reading.Alias.AsSpan(^2), CultureInfo.InvariantCulture) + 1;

            var label = reading.AdapterName is { } name ? $"{name} · NVIDIA" : $"NVIDIA {slot} · NVML";
            var choice = new OverviewGpuChoice(reading.Alias, (choices.Count + 1).ToString(CultureInfo.InvariantCulture), label, true) { AdapterLuid = reading.AdapterLuid };
            if (reading.AdapterName is { } nvidiaName)
            {
                currentNames.Add(nvidiaName);
            }
            choices.Add(choice);
        }

        foreach (var row in CounterRows)
        {
            var reading = row.Observation;
            if (reading.Kind != PerformanceCounterKind.WindowsGpuIntegratedRole) { continue; }
            var slot = int.Parse(reading.Alias.AsSpan(^2), CultureInfo.InvariantCulture) + 1;
            var type = reading.Measurement.Value switch { 1 => "iGPU", 0 => "GPU rời", _ => "GPU" };
            var label = reading.AdapterName is { } name ? $"{type} · {name}" : $"{type} {slot} · Windows";
            if (reading.AdapterName is { } windowsName)
            {
                currentNames.Add(windowsName);
            }
            var choice = new OverviewGpuChoice(reading.Alias, (choices.Count + 1).ToString(CultureInfo.InvariantCulture), label, false,
                reading.Measurement.Value is { } role ? role == 1 : null) { AdapterLuid = reading.AdapterLuid };
            choices.Add(choice);
        }

        if (choices.Count > 0 && Overview.DisplayAdapterNames.Count > 0)
        {
            // Keep startup-only names visible with no readings. A name match only avoids repeated labels.
            foreach (var device in _startupGpuChoices)
            {
                if (currentNames.Contains(device.Label)) { continue; }
                choices.Add(device with { Number = (choices.Count + 1).ToString(CultureInfo.InvariantCulture) });
            }
        }
        AddPortableGpuChoices(choices);
        ApplyOverviewGpuChoices(choices.Count == 0 ? _startupGpuChoices :
            OverviewGpuChoices.SequenceEqual(choices) ? OverviewGpuChoices : choices.AsReadOnly());
        var discrete = HomeGpuChoices.FirstOrDefault(choice => choice.Integrated == false);
        LiveTrend.SelectGpu(discrete?.Key ?? "pending-discrete", discrete?.Label ?? "N/A · Chưa có mức tải của GPU rời.");
        NotifyOverviewCpuClock();
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpuRelativePerformance)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpuTemperature)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpuPower)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpuThermalHint)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewDimmTemperatures)));
        NotifyOverviewGpuReadout();
    }

    private void ApplyOverviewGpuChoices(IReadOnlyList<OverviewGpuChoice> choices)
    {
        var previousDevice = OverviewGpuChoices.FirstOrDefault(choice => choice.Key == _selectedOverviewGpuKey);
        var listChanged = !ReferenceEquals(OverviewGpuChoices, choices);
        OverviewGpuChoices = choices;
        // Home lists Windows adapters, not sensor providers. A source may replace
        // a Windows readout only after an unambiguous OS LUID match. Never match names/ordinals.
        var windows = choices.Where(choice => choice.Key.StartsWith("dxcore-gpu-", StringComparison.Ordinal)).ToArray();
        var devices = new List<OverviewGpuChoice>(8);
        foreach (var device in windows.OrderBy(choice => choice.Integrated == false ? 0 : 1))
        {
            if (device.AdapterLuid is { } luid && windows.Count(item => item.AdapterLuid == luid) != 1) { continue; }
            var mapped = device.AdapterLuid is { } identity
                ? choices.Where(choice => choice.UsesNvml && choice.AdapterLuid == identity).ToArray() : [];
            devices.Add((mapped.Length == 1 ? mapped[0] with { Integrated = device.Integrated } : device)
                with { Number = (devices.Count + 1).ToString(CultureInfo.InvariantCulture) });
        }
        // Without a Windows adapter inventory, a single API's devices are kept
        // separate. Unmapped portable readings remain in Hardware Monitor, never numbered as extra GPUs.
        if (windows.Length == 0)
        {
            foreach (var device in choices.Where(choice => choice.UsesNvml))
            { devices.Add(device with { Number = (devices.Count + 1).ToString(CultureInfo.InvariantCulture) }); }
        }
        var home = devices.Count > 0 ? devices.AsReadOnly() : _startupGpuChoices;
        var homeChanged = !HomeGpuChoices.SequenceEqual(home);
        if (homeChanged) { HomeGpuChoices = home; PropertyChanged?.Invoke(this, new(nameof(HomeGpuChoices))); }
        var previous = _selectedOverviewGpuKey;
        if (!_overviewGpuSelectedManually || !HomeGpuChoices.Any(choice => choice.Key == _selectedOverviewGpuKey))
        {
            var matched = previousDevice?.AdapterLuid is { } prior && _overviewGpuSelectedManually
                ? HomeGpuChoices.SingleOrDefault(choice => choice.AdapterLuid == prior) : null;
            _selectedOverviewGpuKey = (matched ?? HomeGpuChoices[0]).Key;
            _overviewGpuSelectedManually = matched is not null;
        }
        if (listChanged) { PropertyChanged?.Invoke(this, new(nameof(OverviewGpuChoices))); }
        if (listChanged || previous != _selectedOverviewGpuKey) { PropertyChanged?.Invoke(this, new(nameof(SelectedOverviewGpuKey))); }
    }


    private void NotifyOverviewGpuReadout()
    {
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpu)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuLoadValue)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuLoadText)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuStatus)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuSourceStatus)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuDataHint)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuMemory)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuMemoryLabel)));
        NotifyOverviewGpuSensorReadout();
    }

    private void NotifyOverviewGpuSensorReadout()
    {
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuTemperature)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuPower)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuClock)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuClockHint)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuThermalHint)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewGpuPowerHint)));
    }

    internal PerformanceCounterSnapshot? GamingCounters => _counterSnapshot;

    internal event Action<HistoryFrame, IReadOnlyList<MetricObservation>>? GamingHardwareSampled;

    internal static (GamingHardwarePoint Point, string? Alias, bool Ambiguous) ProjectGamingHardware(HistoryFrame frame,
        IReadOnlyList<MetricObservation>? intelUhd = null)
    {
        double? cpu = null, ram = null, ramUsed = null, ramTotal = null;
        double? gpu = null, cpuTemperature = null, cpuPower = null, gpuTemperature = null, gpuPower = null;
        double? vramUsed = null, vramTotal = null, gpuClock = null, cpuReportedClock = null, cpuPdhClock = null, pdhGpu = null;
        double? diskRead = null, diskWrite = null;
        string? alias = null, gpuSource = null;
        var ambiguous = false;
        foreach (var observation in frame.Observations)
        {
            if (observation.Measurement is not { Quality: MeasurementQuality.Measured, Value: { } value } measured) { continue; }
            switch (observation.Capability.MetricId, measured.Unit)
            {
                case ("cpu.utilization", "%"): cpu = value; break;
                case ("memory.physical.used.percent", "%"): ram = value; break;
                case ("memory.physical.used", "GiB"): ramUsed = value; break;
                case ("memory.physical.total", "GiB"): ramTotal = value; break;
            }
        }
        if (frame.Sources?.Counters is { } counters)
        {
            var nvidia = counters.Readings.Where(row => PerformanceCounterReading.IsNvidia(row.Kind))
                .Select(row => row.Alias).Distinct(StringComparer.Ordinal).Take(2).ToArray();
            var windows = counters.Readings.Where(row => row.Kind == PerformanceCounterKind.WindowsGpuIntegratedRole).ToArray();
            var discrete = windows.Where(row => row.Measurement.Value == 0).ToArray();
            var windowsAdapter = discrete.Length == 1 ? discrete[0] : windows.Length == 1 ? windows[0] : null;
            alias = nvidia.Length == 1 ? nvidia[0] : nvidia.Length == 0 ? windowsAdapter?.Alias : null;
            gpuSource = alias is null ? null : nvidia.Length == 1 ? "NVIDIA · NVML" : "Windows · DXCore";
            ambiguous = nvidia.Length > 1 || nvidia.Length == 0 && windows.Length > 1 && windowsAdapter is null;
            foreach (var reading in counters.Readings)
            {
                if ((PerformanceCounterReading.IsNativeGpu(reading.Kind) ||
                    reading.Kind is PerformanceCounterKind.OverviewAdapterGpuLoad or PerformanceCounterKind.OverviewAdapterDedicatedBytes) &&
                    reading.Alias != alias) { continue; }
                if (reading.Measurement is not { Quality: MeasurementQuality.Measured, Value: { } value }) { continue; }
                switch (reading.Kind)
                {
                    case PerformanceCounterKind.NvidiaUtilization:
                    case PerformanceCounterKind.WindowsGpuEngineLoad: gpu = value; break;
                    case PerformanceCounterKind.NvidiaCoreClock: gpuClock = value; break;
                    case PerformanceCounterKind.WindowsCpuReportedClock: cpuReportedClock = value; break;
                    case PerformanceCounterKind.WindowsPdhReportedFrequency when value > 0: cpuPdhClock = value; break;
                    case PerformanceCounterKind.NvidiaTemperature:
                    case PerformanceCounterKind.NvidiaNvapiCoreTemperature: gpuTemperature = value; break;
                    case PerformanceCounterKind.NvidiaPower: gpuPower = value; break;
                    case PerformanceCounterKind.OverviewAdapterGpuLoad: pdhGpu = value; break;
                    case PerformanceCounterKind.OverviewAdapterDedicatedBytes:
                    case PerformanceCounterKind.NvidiaMemoryUsed: vramUsed = value / 1073741824d; break;
                    case PerformanceCounterKind.WindowsGpuDedicatedCapacity when windowsAdapter?.Measurement.Value == 0:
                        vramTotal = value / 1073741824d; break;
                    case PerformanceCounterKind.NvidiaMemoryTotal: vramTotal = value / 1073741824d; break;
                    case PerformanceCounterKind.OverviewDiskRead: diskRead = value; break;
                    case PerformanceCounterKind.OverviewDiskWrite: diskWrite = value; break;
                    case PerformanceCounterKind.ExternalCpuPackageTemperature: cpuTemperature = value; break;
                    case PerformanceCounterKind.ExternalCpuPackagePower: cpuPower = value; break;
                }
            }
            if (gpu is null && pdhGpu is not null)
            {
                gpu = pdhGpu;
                gpuSource = "Windows · PDH";
            }
            if (intelUhd is not null && alias == windowsAdapter?.Alias && windowsAdapter?.AdapterLuid is { } luid)
            {
                var device = "intel-igpu-" + luid.ToString("X16", CultureInfo.InvariantCulture);
                foreach (var sample in intelUhd)
                {
                    var age = frame.CaptureCompleted - sample.CaptureCompleted;
                    if (sample.ProviderId != CollectorProfile.IntelUhdProviderId || sample.DeviceAlias != device ||
                        sample.TimestampFrequency != System.Diagnostics.Stopwatch.Frequency || age < 0 ||
                        age > System.Diagnostics.Stopwatch.Frequency * 1.5 ||
                        sample.Measurement is not { Quality: MeasurementQuality.Measured, Value: { } value }) { continue; }
                    switch (sample.Capability.MetricId)
                    {
                        case "gpu.intel.clock": gpuClock = value; break;
                        case "gpu.intel.power": gpuPower = value; break;
                        case "gpu.intel.temperature": gpuTemperature = value; break;
                    }
                }
            }
        }
        return (new(0, cpu, ram, gpu, cpuTemperature, cpuPower, gpuTemperature, gpuPower)
        { RamUsed = ramUsed, RamTotal = ramTotal, VramUsed = vramUsed, VramTotal = vramTotal,
            CpuReportedMhz = cpuPdhClock ?? cpuReportedClock, GpuClockMhz = gpuClock, GpuSource = gpuSource,
            DiskReadBytesPerSecond = diskRead, DiskWriteBytesPerSecond = diskWrite }, alias, ambiguous);
    }

    private MetricCard? FindOverviewCard(string id)
    {
        foreach (var card in _cards)
        {
            if (card.Capability.MetricId == id) { return card; }
        }
        return null;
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
        var value = new MetricObservation(owner.SessionId, choice.Alias, PerformanceCounterReading.IsEnvironmentSensor(choice.Kind) ? "card-source-v1" : choice.Kind == PerformanceCounterKind.WindowsCpuReportedClock ? "powerinfo-v1" : PerformanceCounterReading.IsNativeGpu(choice.Kind) ? "gpu-v1" : "pdh-v1", new(choice.Metric, choice.Unit, choice.Source, "reported-instance-not-physical-device"),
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

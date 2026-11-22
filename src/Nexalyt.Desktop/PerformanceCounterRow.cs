using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Desktop;

// Immutable display projection;never modifies raw values or invents a physical-device/activity association.
public sealed class PerformanceCounterRow
{
    public PerformanceCounterRow(PerformanceCounterReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        Observation = reading;
        if (PerformanceCounterReading.IsCpuClockProbe(reading.Kind))
        {
            var frequency = reading.Kind == PerformanceCounterKind.WindowsPdhReportedFrequency;
            Name = frequency ? "Xung cao nhất Windows PDH báo" : "Hiệu năng CPU cao nhất so với danh định";
            Unit = reading.Measurement.Unit;
            ValueText = reading.Measurement.Value?.ToString("0.##", CultureInfo.InvariantCulture) ?? "N/A";
            Quality = reading.Measurement.Quality;
            Reason = reading.Measurement.Reason ?? string.Empty;
            Scope = "Windows Processor Information · lấy giá trị cao nhất trong các CPU logic báo mẫu.";
            return;
        }
        if (PerformanceCounterReading.IsBatterySensor(reading.Kind))
        {
            Name = reading.Kind switch
            {
                PerformanceCounterKind.BatteryVoltage => "Điện áp pin",
                PerformanceCounterKind.BatteryDesignCapacity => "Dung lượng thiết kế",
                PerformanceCounterKind.BatteryFullCapacity => "Dung lượng sạc đầy",
                _ => "Hao mòn ước tính",
            };
            Unit = reading.Measurement.Unit;
            ValueText = reading.Measurement.Value?.ToString("0.##", CultureInfo.InvariantCulture) ?? "N/A";
            Quality = reading.Measurement.Quality;
            Reason = reading.Measurement.Reason ?? string.Empty;
            Scope = "Windows Battery Class · dung lượng và điện áp do bộ điều khiển pin báo. Hao mòn dựa trên tỷ lệ dung lượng.";
            return;
        }
        if (reading.Kind == PerformanceCounterKind.AcpiThermalZoneTemperature)
        {
            Name = $"Vùng {reading.Alias[5..]}";
            Unit = "°C";
            ValueText = reading.Measurement.Value?.ToString("0.0", CultureInfo.InvariantCulture) ?? "N/A";
            Quality = reading.Measurement.Quality;
            Reason = reading.Measurement.Reason ?? string.Empty;
            Scope = "Windows PDH · vùng nhiệt do firmware báo. Vị trí cảm biến vật lý chưa xác định.";
            return;
        }
        if (reading.Kind == PerformanceCounterKind.LogicalProcessorUtilization)
        {
            PerformanceCounterReading.TryLogicalProcessorAlias(reading.Alias, out var group, out var processor);
            Name = $"Tải CPU logic {group}:{processor}";
            Unit = "%";
            ValueText = reading.Measurement.Value?.ToString("0.##", CultureInfo.InvariantCulture) ?? "N/A";
            Quality = reading.Measurement.Quality;
            Reason = reading.Measurement.Reason ?? string.Empty;
            Scope = "Windows Processor Information. Nhóm và số CPU logic do Windows cấp, không phải số nhân vật lý.";
            return;
        }
        if (reading.Kind == PerformanceCounterKind.WindowsCpuReportedClock)
        {
            Name = "Highest processor clock reported by Windows";
            Unit = "MHz";
            ValueText = reading.Measurement.Value?.ToString("0", CultureInfo.InvariantCulture) ?? "N/A";
            Quality = reading.Measurement.Quality;
            Reason = reading.Measurement.Reason ?? string.Empty;
            Scope = "Highest Windows-reported speed across logical processors. This is not a hardware effective-clock reading.";
            return;
        }
        if (PerformanceCounterReading.IsEnvironmentSensor(reading.Kind))
        {
            Name = reading.Kind switch
            {
                PerformanceCounterKind.WindowsGpuPowerState => $"Windows GPU {reading.Alias[^2..]} power state",
                PerformanceCounterKind.ExternalCpuPackageTemperature => "CPU package temperature",
                PerformanceCounterKind.ExternalCpuPackagePower => "CPU package power",
                _ => $"DIMM #{int.Parse(reading.Alias.AsSpan(^2), CultureInfo.InvariantCulture)} temperature",
            };
            Unit = reading.Measurement.Unit;
            ValueText = reading.Measurement.Value?.ToString("0.#", CultureInfo.InvariantCulture) ?? "N/A";
            Quality = reading.Measurement.Quality;
            Reason = reading.Measurement.Reason ?? string.Empty;
            Scope = reading.Kind == PerformanceCounterKind.WindowsGpuPowerState
                ? "Most recent D-state reported by Windows for this adapter. D3 does not distinguish D3hot from D3cold."
                : "Reading from an external local sensor provider. Acquisition time is the WMI query time.";
            return;
        }
        if (PerformanceCounterReading.IsOverviewGpuPdh(reading.Kind))
        {
            Name = reading.Kind switch
            {
                PerformanceCounterKind.OverviewAdapterGpuLoad => "GPU · Tải engine cao nhất (Windows PDH)",
                PerformanceCounterKind.OverviewAdapterDedicatedBytes => "GPU · Bộ nhớ riêng đã dùng (Windows PDH)",
                _ => "GPU · Bộ nhớ chung đã dùng (Windows PDH)",
            };
            Unit = reading.Measurement.Unit == "B" ? "MiB" : reading.Measurement.Unit;
            var number = reading.Measurement.Value / (Unit == "MiB" ? 1048576d : 1);
            ValueText = number?.ToString("0.##", CultureInfo.InvariantCulture) ?? "N/A";
            Quality = reading.Measurement.Quality;
            Reason = reading.Measurement.Reason ?? string.Empty;
            Scope = "Windows PDH · Chỉ thiết bị vật lý index 0 thuộc adapter có LUID khớp.";
            return;
        }
        if (PerformanceCounterReading.IsNativeGpu(reading.Kind)) { ProjectGpu(reading); return; }
        if (PerformanceCounterReading.IsPhysicalDiskRate(reading.Kind) ||
            reading.Kind is PerformanceCounterKind.OverviewDiskRead or PerformanceCounterKind.OverviewDiskWrite)
        {
            Name = reading.Kind switch
            {
                PerformanceCounterKind.PhysicalDiskRead => "Tốc độ đọc",
                PerformanceCounterKind.PhysicalDiskWrite => "Tốc độ ghi",
                PerformanceCounterKind.OverviewDiskRead => "Tổng đọc các ổ vật lý",
                _ => "Tổng ghi các ổ vật lý",
            };
            Unit = "MiB/s";
            var rate = reading.Measurement.Value / 1048576d;
            ValueText = rate is null ? "N/A" : rate is > 0 and < .01 ? "< 0.01" : rate.Value.ToString("0.##", CultureInfo.InvariantCulture);
            Quality = reading.Measurement.Quality;
            Reason = reading.Measurement.Reason ?? string.Empty;
            Scope = PerformanceCounterReading.IsPhysicalDiskRate(reading.Kind)
                ? "Windows PDH PhysicalDisk · số ổ do Windows báo trong phiên. Chưa ghép với SMART."
                : "Tổng tốc độ qua bộ đếm Windows PhysicalDisk. Không ánh xạ vào một phân vùng.";
            return;
        }
        var gpu = reading.Kind == PerformanceCounterKind.GpuEngineInstance;
        var memory = reading.Kind is PerformanceCounterKind.GpuDedicatedBytes or PerformanceCounterKind.GpuSharedBytes;
        var index = int.Parse(reading.Alias.AsSpan(gpu ? 16 : memory ? 11 : 5), NumberStyles.None, CultureInfo.InvariantCulture) + 1;
        Name = gpu ? $"GPU engine counter {index}" : memory
            ? $"Reported GPU memory {index} — {(reading.Kind == PerformanceCounterKind.GpuDedicatedBytes ? "dedicated" : "shared")} usage"
            : $"Reported disk counter {index} — {(reading.Kind == PerformanceCounterKind.DiskReadBytesPerSecond ? "read" : "write")}";
        Unit = gpu ? "%" : memory ? "MiB" : "MiB/s";
        var value = reading.Measurement.Value / (gpu ? 1 : 1024d * 1024);
        ValueText = value is null ? "N/A" : value is > 0 and < .01 ? "< 0.01" : value.Value.ToString("0.##", CultureInfo.InvariantCulture);
        Quality = reading.Measurement.Quality;
        Reason = reading.Measurement.Reason ?? string.Empty;
        Scope = gpu ? "Unassigned engine instance; not total GPU usage or proof of Active/Idle."
            : memory ? "Reported adapter memory usage, not installed VRAM capacity or a per-process budget. Shared usage is system RAM. No display-inventory mapping, physical GPU identity or Active/Idle proof."
            : "Reported disk instance; not mapped to a drive letter or proven to be an SSD.";
    }
    private void ProjectGpu(PerformanceCounterReading reading)
    {
        var kind = reading.Kind; var windows = !PerformanceCounterReading.IsNvidia(kind);
        var index = int.Parse(reading.Alias.AsSpan(windows ? 11 : 9), NumberStyles.None, CultureInfo.InvariantCulture) + 1;
        var label = kind switch
        {
            PerformanceCounterKind.WindowsGpuDedicatedCapacity => "reported dedicated capacity",
            PerformanceCounterKind.WindowsGpuSharedMaximum => "maximum shared memory",
            PerformanceCounterKind.WindowsGpuIntegratedRole => "reported type",
            PerformanceCounterKind.WindowsGpuSharedResident => "resident shared memory",
            PerformanceCounterKind.WindowsGpuEngineLoad => "busiest engine utilization",
            PerformanceCounterKind.NvidiaMemoryTotal => "reported framebuffer total",
            PerformanceCounterKind.NvidiaMemoryUsed => "framebuffer used",
            PerformanceCounterKind.NvidiaTemperature or PerformanceCounterKind.NvidiaNvapiCoreTemperature => "temperature",
            PerformanceCounterKind.NvidiaCoreClock => "core clock",
            PerformanceCounterKind.NvidiaMemoryClock => "memory clock",
            PerformanceCounterKind.NvidiaPower => "power",
            PerformanceCounterKind.NvidiaUtilization => "utilization",
            PerformanceCounterKind.NvidiaMemoryActivity => "memory read/write activity",
            PerformanceCounterKind.NvidiaMemoryTemperature => "memory temperature",
            PerformanceCounterKind.NvidiaCoreVoltage => "core voltage",
            PerformanceCounterKind.NvidiaMemoryJunctionTemperature => "memory junction temperature",
            PerformanceCounterKind.NvidiaHotspotTemperature => "hotspot temperature",
            PerformanceCounterKind.NvidiaFanRpm => "highest reported fan RPM",
            _ => throw new ArgumentOutOfRangeException(nameof(reading)),
        };
        Name = (reading.AdapterName ?? (windows ? "Windows GPU " : "NVIDIA device ") + index.ToString(CultureInfo.InvariantCulture)) + " — " + label;
        Unit = reading.Measurement.Unit == "B" ? "MiB" : reading.Measurement.Unit == "bool" ? string.Empty : reading.Measurement.Unit;
        var value = reading.Measurement.Value / (reading.Measurement.Unit == "B" ? 1048576d : 1);
        ValueText = value is null ? "N/A" : kind == PerformanceCounterKind.WindowsGpuIntegratedRole ? value == 1 ? "Integrated" : "Discrete"
            : value.Value.ToString(kind == PerformanceCounterKind.NvidiaCoreVoltage ? "0.000" : "0.##", CultureInfo.InvariantCulture);
        Quality = reading.Measurement.Quality; Reason = reading.Measurement.Reason ?? string.Empty;
        Scope = windows ? "DXCore source-local adapter. Shared memory is a maximum, not current usage. No cross-source identity or active/sleep inference."
            : reading.Measurement.Source == "NVIDIA.NVAPI/v1" ? "NVAPI reading matched to this NVIDIA device by PCI identity."
            : "NVML source-local device; polling may wake or keep NVIDIA graphics awake. Power averaging depends on hardware/API; 0% utilization does not mean sleeping.";
    }
    public PerformanceCounterReading Observation { get; }
    public string Name { get; private set; } = string.Empty;
    public string ValueText { get; private set; } = string.Empty;
    public string Unit { get; private set; } = string.Empty;
    public MeasurementQuality Quality { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string Scope { get; private set; } = string.Empty;
    public string StatusText => Observation.Measurement.Reason switch
    {
        "GpuSensorUnsupported" => "Nguồn không hỗ trợ",
        "BatteryNotReported" => "Bộ điều khiển pin không trả số đo.",
        "BatteryReadFailed" => "Không đọc được bộ điều khiển pin.",
        "BatteryCapacityAboveDesign" => "Dung lượng sạc đầy vượt thiết kế. Không tính hao mòn.",
        "GpuSensorAccessDenied" or "AccessDenied" => "Bị từ chối quyền đọc",
        "GpuDeviceRemoved" => "Thiết bị đã ngắt",
        "GpuValueInvalid" or "PdhCounterValueInvalid" => "Mẫu không hợp lệ",
        "PdhWarmup" => "Đang chờ mẫu kế tiếp",
        "GpuPowerReferenceUnavailable" => "Thiếu giới hạn để đối chiếu",
        null when Quality == MeasurementQuality.Measured => "Đã đo",
        null when Quality == MeasurementQuality.Synthetic => "Dữ liệu kiểm thử",
        _ => "Chưa đọc được",
    };
    public string AccessibleName => $"{Name}; {ValueText} {Unit}; {StatusText}; {Observation.Measurement.Source}";
}

using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Nexalyt.Domain;

namespace Nexalyt.Contracts;

// Source-local readings. Old PDH kinds retain their numeric values and validation.
public interface IPerformanceCounterSnapshotProvider
{
    PerformanceCounterSnapshot? PerformanceCounters { get; }
}

public enum PerformanceCounterKind
{
    GpuEngineInstance, DiskReadBytesPerSecond, DiskWriteBytesPerSecond, GpuDedicatedBytes, GpuSharedBytes,
    WindowsGpuDedicatedCapacity, WindowsGpuSharedMaximum, WindowsGpuIntegratedRole,
    NvidiaMemoryTotal, NvidiaMemoryUsed, NvidiaTemperature, NvidiaCoreClock, NvidiaMemoryClock, NvidiaPower, NvidiaUtilization, WindowsGpuSharedResident, WindowsGpuEngineLoad, WindowsCpuReportedClock,
    WindowsGpuPowerState, ExternalCpuPackageTemperature, ExternalCpuPackagePower, ExternalDimmTemperature,
    OverviewProcessGpu, OverviewDiskRead, OverviewDiskWrite, OverviewAdapterGpuLoad, OverviewAdapterSharedBytes, OverviewAdapterDedicatedBytes, LogicalProcessorUtilization, WindowsPdhReportedFrequency, WindowsPdhProcessorPerformance,
    NvidiaMemoryActivity, AcpiThermalZoneTemperature, NvidiaMemoryTemperature, NvidiaFanRpm,
    BatteryVoltage, BatteryDesignCapacity, BatteryFullCapacity, BatteryWear,
    PhysicalDiskRead, PhysicalDiskWrite, NvidiaHotspotTemperature, NvidiaMemoryJunctionTemperature, NvidiaNvapiCoreTemperature, NvidiaCoreVoltage
}

public sealed class PerformanceCounterReading
{
    private static readonly SearchValues<char> HexChars = SearchValues.Create("0123456789ABCDEF");

    public static (string Metric, string Unit, string Source) Specification(PerformanceCounterKind kind) => kind switch
    {
        PerformanceCounterKind.GpuEngineInstance => ("gpu.engine.instance.utilization", "%", "Windows.PDH/v1"),
        PerformanceCounterKind.DiskReadBytesPerSecond => ("storage.physical.read.rate", "B/s", "Windows.PDH/v1"),
        PerformanceCounterKind.DiskWriteBytesPerSecond => ("storage.physical.write.rate", "B/s", "Windows.PDH/v1"),
        PerformanceCounterKind.GpuDedicatedBytes => ("gpu.adapter.memory.dedicated.usage", "B", "Windows.PDH/v1"),
        PerformanceCounterKind.GpuSharedBytes => ("gpu.adapter.memory.shared.usage", "B", "Windows.PDH/v1"),
        PerformanceCounterKind.WindowsGpuDedicatedCapacity => ("gpu.windows.memory.dedicated.capacity", "B", "Windows.DXCore/v1"),
        PerformanceCounterKind.WindowsGpuSharedMaximum => ("gpu.windows.memory.shared.maximum", "B", "Windows.DXCore/v1"),
        PerformanceCounterKind.WindowsGpuIntegratedRole => ("gpu.windows.integrated", "bool", "Windows.DXCore/v1"),
        PerformanceCounterKind.NvidiaMemoryTotal => ("gpu.nvidia.memory.total", "B", "NVIDIA.NVML/v1"),
        PerformanceCounterKind.NvidiaMemoryUsed => ("gpu.nvidia.memory.used", "B", "NVIDIA.NVML/v1"),
        PerformanceCounterKind.NvidiaTemperature => ("gpu.nvidia.temperature", "°C", "NVIDIA.NVML/v1"),
        PerformanceCounterKind.NvidiaCoreClock => ("gpu.nvidia.clock.core", "MHz", "NVIDIA.NVML/v1"),
        PerformanceCounterKind.NvidiaMemoryClock => ("gpu.nvidia.clock.memory", "MHz", "NVIDIA.NVML/v1"),
        PerformanceCounterKind.NvidiaPower => ("gpu.nvidia.power", "W", "NVIDIA.NVML/v1"),
        PerformanceCounterKind.NvidiaUtilization => ("gpu.nvidia.utilization", "%", "NVIDIA.NVML/v1"),
        PerformanceCounterKind.NvidiaMemoryActivity => ("gpu.nvidia.memory.activity", "%", "NVIDIA.NVML/v1"),
        PerformanceCounterKind.AcpiThermalZoneTemperature => ("thermal.acpi.zone.temperature", "°C", "Windows.PDH/v1"),
        PerformanceCounterKind.NvidiaMemoryTemperature => ("gpu.nvidia.memory.temperature", "°C", "NVIDIA.NVML/v1"),
        PerformanceCounterKind.NvidiaCoreVoltage => ("gpu.nvidia.voltage.core", "V", "NVIDIA.NVAPI/v1"),
        PerformanceCounterKind.NvidiaNvapiCoreTemperature => ("gpu.nvidia.nvapi.core.temperature", "°C", "NVIDIA.NVAPI/v1"),
        PerformanceCounterKind.NvidiaHotspotTemperature => ("gpu.nvidia.hotspot.temperature", "°C", "NVIDIA.NVAPI/v1"),
        PerformanceCounterKind.NvidiaMemoryJunctionTemperature => ("gpu.nvidia.memory.junction.temperature", "°C", "NVIDIA.NVAPI/v1"),
        PerformanceCounterKind.NvidiaFanRpm => ("gpu.nvidia.fan.rpm.maximum", "RPM", "NVIDIA.NVML/v1"),
        PerformanceCounterKind.BatteryVoltage => ("battery.voltage", "V", "Windows.BatteryClass/v1"),
        PerformanceCounterKind.BatteryDesignCapacity => ("battery.capacity.design", "mWh", "Windows.BatteryClass/v1"),
        PerformanceCounterKind.BatteryFullCapacity => ("battery.capacity.full", "mWh", "Windows.BatteryClass/v1"),
        PerformanceCounterKind.BatteryWear => ("battery.wear", "%", "Windows.BatteryClass/v1"),
        PerformanceCounterKind.WindowsGpuSharedResident => ("gpu.windows.memory.shared.resident", "B", "Windows.DXCore/v1"),
        PerformanceCounterKind.WindowsGpuEngineLoad => ("gpu.windows.engine.peak", "%", "Windows.DXCore/v1"),
        PerformanceCounterKind.WindowsCpuReportedClock => ("cpu.windows.reported.clock", "MHz", "Windows.PowerInfo/v1"),
        PerformanceCounterKind.WindowsGpuPowerState => ("gpu.windows.power.state", "D", "Windows.PnP/v1"),
        PerformanceCounterKind.ExternalCpuPackageTemperature => ("cpu.external.package.temperature", "°C", "LHM.WMI/v1"),
        PerformanceCounterKind.ExternalCpuPackagePower => ("cpu.external.package.power", "W", "LHM.WMI/v1"),
        PerformanceCounterKind.ExternalDimmTemperature => ("memory.external.dimm.temperature", "°C", "LHM.WMI/v1"),
        PerformanceCounterKind.OverviewProcessGpu => ("gpu.process.peak", "%", "Windows.PDH/v1"),
        PerformanceCounterKind.OverviewDiskRead => ("storage.total.read.rate", "B/s", "Windows.PDH/v1"),
        PerformanceCounterKind.OverviewDiskWrite => ("storage.total.write.rate", "B/s", "Windows.PDH/v1"),
        PerformanceCounterKind.PhysicalDiskRead => ("storage.device.read.rate", "B/s", "Windows.PDH/v1"),
        PerformanceCounterKind.PhysicalDiskWrite => ("storage.device.write.rate", "B/s", "Windows.PDH/v1"),
        PerformanceCounterKind.OverviewAdapterGpuLoad => ("gpu.pdh.engine.peak", "%", "Windows.PDH/v1"),
        PerformanceCounterKind.OverviewAdapterSharedBytes => ("gpu.pdh.memory.shared.usage", "B", "Windows.PDH/v1"),
        PerformanceCounterKind.OverviewAdapterDedicatedBytes => ("gpu.pdh.memory.dedicated.usage", "B", "Windows.PDH/v1"),
        PerformanceCounterKind.LogicalProcessorUtilization => ("cpu.logical.utilization", "%", "Windows.PDH/v1"),
        PerformanceCounterKind.WindowsPdhReportedFrequency => ("cpu.windows.pdh.frequency.maximum", "MHz", "Windows.PDH/v1"),
        PerformanceCounterKind.WindowsPdhProcessorPerformance => ("cpu.windows.pdh.performance.maximum", "% nominal", "Windows.PDH/v1"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
    public static bool IsNvidia(PerformanceCounterKind kind) => kind is
        >= PerformanceCounterKind.NvidiaMemoryTotal and <= PerformanceCounterKind.NvidiaUtilization or
        PerformanceCounterKind.NvidiaMemoryActivity or PerformanceCounterKind.NvidiaMemoryTemperature or PerformanceCounterKind.NvidiaFanRpm or
        PerformanceCounterKind.NvidiaHotspotTemperature or PerformanceCounterKind.NvidiaMemoryJunctionTemperature or PerformanceCounterKind.NvidiaNvapiCoreTemperature or PerformanceCounterKind.NvidiaCoreVoltage;
    public static bool IsBatterySensor(PerformanceCounterKind kind) =>
        kind is >= PerformanceCounterKind.BatteryVoltage and <= PerformanceCounterKind.BatteryWear;
    public static bool IsNativeGpu(PerformanceCounterKind kind) => IsNvidia(kind) ||
        kind is PerformanceCounterKind.WindowsGpuDedicatedCapacity or PerformanceCounterKind.WindowsGpuSharedMaximum or
            PerformanceCounterKind.WindowsGpuIntegratedRole or PerformanceCounterKind.WindowsGpuSharedResident or PerformanceCounterKind.WindowsGpuEngineLoad or PerformanceCounterKind.WindowsGpuPowerState;
    public static bool IsCardSensor(PerformanceCounterKind kind) => kind is PerformanceCounterKind.WindowsGpuSharedResident or
        PerformanceCounterKind.WindowsGpuEngineLoad or PerformanceCounterKind.WindowsCpuReportedClock;
    public static bool IsEnvironmentSensor(PerformanceCounterKind kind) => kind is >= PerformanceCounterKind.WindowsGpuPowerState and <= PerformanceCounterKind.ExternalDimmTemperature;
    public static bool IsOverviewPdh(PerformanceCounterKind kind) =>
        IsCpuClockProbe(kind) || kind == PerformanceCounterKind.LogicalProcessorUtilization || IsOverviewGpuPdh(kind) ||
        kind is PerformanceCounterKind.OverviewProcessGpu or PerformanceCounterKind.OverviewDiskRead or PerformanceCounterKind.OverviewDiskWrite or
            PerformanceCounterKind.AcpiThermalZoneTemperature || IsPhysicalDiskRate(kind);
    public static bool IsPhysicalDiskRate(PerformanceCounterKind kind) =>
        kind is PerformanceCounterKind.PhysicalDiskRead or PerformanceCounterKind.PhysicalDiskWrite;
    public static bool IsCpuClockProbe(PerformanceCounterKind kind) =>
        kind is PerformanceCounterKind.WindowsPdhReportedFrequency or PerformanceCounterKind.WindowsPdhProcessorPerformance;

    public static bool IsOverviewGpuPdh(PerformanceCounterKind kind) => kind is PerformanceCounterKind.OverviewAdapterGpuLoad
        or PerformanceCounterKind.OverviewAdapterSharedBytes or PerformanceCounterKind.OverviewAdapterDedicatedBytes;

    public static bool TryLogicalProcessorAlias(ReadOnlySpan<char> alias, out int group, out int processor)
    {
        group = processor = 0;
        return alias.Length == 10 && alias.StartsWith("cpu-", StringComparison.Ordinal) && alias[7] == '-' &&
            int.TryParse(alias.Slice(4, 3), NumberStyles.None, CultureInfo.InvariantCulture, out group) && group < 256 &&
            int.TryParse(alias[8..], NumberStyles.None, CultureInfo.InvariantCulture, out processor) && processor < 64;
    }

    public static bool IsAcpiZonePath(ReadOnlySpan<char> path)
    {
        if (path.Length is < 1 or > 29) { return false; }
        foreach (var segment in path.Split('.'))
        {
            var name = path[segment];
            if (name.Length is < 1 or > 4 || !(char.IsAsciiLetterUpper(name[0]) || name[0] == '_')) { return false; }
            foreach (var character in name)
            {
                if (!(char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character) || character == '_')) { return false; }
            }
        }
        return true;
    }

    public static string ProcessGpuAlias(Guid session, int processId, long startUtcTicks)
    {
        Span<byte> identity = stackalloc byte[28];
        session.TryWriteBytes(identity);
        BinaryPrimitives.WriteInt32LittleEndian(identity[16..], processId);
        BinaryPrimitives.WriteInt64LittleEndian(identity[20..], startUtcTicks);
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(identity, digest);
        return "proc-" + Convert.ToHexString(digest[..12]);
    }

    public PerformanceCounterReading(PerformanceCounterKind kind, string alias, Measurement measurement, string? adapterName = null, ulong? adapterLuid = null, IReadOnlyList<string>? processAdapterAliases = null)
    {
        ArgumentNullException.ThrowIfNull(measurement); ArgumentNullException.ThrowIfNull(alias);
        var (metric, unit, source) = Specification(kind);
        var memory = kind is PerformanceCounterKind.GpuDedicatedBytes or PerformanceCounterKind.GpuSharedBytes;
        var native = IsNativeGpu(kind) || IsOverviewGpuPdh(kind);
        var battery = IsBatterySensor(kind);
        var cpuClock = kind == PerformanceCounterKind.WindowsCpuReportedClock;
        var cpuThermal = kind is PerformanceCounterKind.ExternalCpuPackageTemperature or PerformanceCounterKind.ExternalCpuPackagePower;
        var dimm = kind == PerformanceCounterKind.ExternalDimmTemperature;
        var prefix = cpuClock ? "cpu-clock-" : cpuThermal ? "cpu-sensor-" : dimm ? "dimm-" : battery ? "battery-" : native ? IsNvidia(kind) ? "nvml-gpu-" : "dxcore-gpu-" :
            kind == PerformanceCounterKind.GpuEngineInstance ? "engine-instance-" : memory ? "gpu-memory-" : "disk-";
        var digits = kind == PerformanceCounterKind.GpuEngineInstance ? 3 : 2;
        var aliasValid = kind switch
        {
            PerformanceCounterKind.OverviewProcessGpu => alias.Length == 29 && alias.StartsWith("proc-", StringComparison.Ordinal) &&
                alias.AsSpan(5).IndexOfAnyExcept(HexChars) < 0,
            PerformanceCounterKind.AcpiThermalZoneTemperature => alias.StartsWith("acpi-", StringComparison.Ordinal) && IsAcpiZonePath(alias.AsSpan(5)),
            PerformanceCounterKind.OverviewDiskRead or PerformanceCounterKind.OverviewDiskWrite => alias == "disk-total",
            PerformanceCounterKind.PhysicalDiskRead or PerformanceCounterKind.PhysicalDiskWrite => alias.Length == 13 &&
                alias.StartsWith("disk-rate-", StringComparison.Ordinal) &&
                int.TryParse(alias.AsSpan(10), NumberStyles.None, CultureInfo.InvariantCulture, out _),
            PerformanceCounterKind.LogicalProcessorUtilization => TryLogicalProcessorAlias(alias, out _, out _),
            PerformanceCounterKind.WindowsPdhReportedFrequency or PerformanceCounterKind.WindowsPdhProcessorPerformance => alias == "cpu-pdh-maximum",
            _ => alias.Length == prefix.Length + digits && alias.StartsWith(prefix, StringComparison.Ordinal) &&
                int.TryParse(alias.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var index) &&
                index >= 0 && index < (cpuClock || cpuThermal ? 1 : dimm ? 16 : battery ? 4 : kind == PerformanceCounterKind.GpuEngineInstance ? 256 : memory || native ? 8 : 32),
        };
        if (!aliasValid ||
            measurement.MetricId != metric || measurement.Unit != unit || measurement.Source != source ||
            !PerformanceCounterSnapshot.IsSafeReason(measurement.Reason) ||
            (measurement.Value is not null && measurement.Reason is not null) || measurement.Value is < 0 ||
            (unit == "%" && measurement.Value is > 100) ||
            (unit == "% nominal" && measurement.Value is > 1000) ||
            (kind == PerformanceCounterKind.WindowsPdhReportedFrequency && measurement.Value is <= 0) ||
            (unit == "B" && measurement.Value is { } bytes && (bytes > 9_007_199_254_740_991d || bytes != Math.Truncate(bytes))) ||
            (unit == "bool" && measurement.Value is { } flag && flag is not (0 or 1)) ||
            (unit == "D" && measurement.Value is { } state && state is not (0 or 1 or 2 or 3)) ||
            (unit == "°C" && measurement.Value is > 150) ||
            (dimm && measurement.Value is > 125) ||
            (unit == "MHz" && measurement.Value is > 20000) ||
            (unit == "W" && measurement.Value is > 1500) ||
            (unit == "RPM" && measurement.Value is > 50_000) ||
            (kind == PerformanceCounterKind.NvidiaCoreVoltage && measurement.Value is <= 0 or > 2) ||
            (kind == PerformanceCounterKind.BatteryVoltage && measurement.Value is <= 0 or > 100) ||
            (unit == "mWh" && measurement.Value is <= 0 or > 1_000_000))
        { throw new ArgumentException("InvalidPerformanceCounterReading"); }
        if (adapterName is not null && (kind is not (PerformanceCounterKind.WindowsGpuIntegratedRole or PerformanceCounterKind.NvidiaUtilization) ||
            !IsAdapterNameSafe(adapterName)))
        { throw new ArgumentException("InvalidCounterAdapterName", nameof(adapterName)); }
        if (adapterLuid is not null && (adapterLuid == 0 || !(kind == PerformanceCounterKind.WindowsGpuIntegratedRole && measurement.Value is 0 or 1 ||
                kind is PerformanceCounterKind.NvidiaUtilization or PerformanceCounterKind.NvidiaMemoryTotal or PerformanceCounterKind.NvidiaMemoryUsed or
                    PerformanceCounterKind.NvidiaTemperature or PerformanceCounterKind.NvidiaNvapiCoreTemperature or PerformanceCounterKind.NvidiaCoreClock or PerformanceCounterKind.NvidiaMemoryClock or
                    PerformanceCounterKind.NvidiaPower or PerformanceCounterKind.NvidiaMemoryActivity or PerformanceCounterKind.NvidiaHotspotTemperature or
                    PerformanceCounterKind.NvidiaMemoryJunctionTemperature or PerformanceCounterKind.NvidiaMemoryTemperature or PerformanceCounterKind.NvidiaFanRpm or PerformanceCounterKind.NvidiaCoreVoltage)))
        { throw new ArgumentException("InvalidIntegratedAdapterLuid", nameof(adapterLuid)); }
        if (processAdapterAliases is not null && (kind != PerformanceCounterKind.OverviewProcessGpu || measurement.Value is not > 0 ||
            processAdapterAliases.Count is < 1 or > 8 || processAdapterAliases.Distinct(StringComparer.Ordinal).Count() != processAdapterAliases.Count ||
            processAdapterAliases.Any(a => a is null || a.Length != 13 || !a.StartsWith("dxcore-gpu-", StringComparison.Ordinal) ||
                !int.TryParse(a.AsSpan(11), NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index is < 0 or > 7)))
        { throw new ArgumentException("InvalidProcessGpuAdapter", nameof(processAdapterAliases)); }
        Kind = kind; Alias = alias; Measurement = measurement; AdapterName = adapterName; AdapterLuid = adapterLuid;
        ProcessAdapterAliases = processAdapterAliases is null ? null : Array.AsReadOnly(processAdapterAliases.ToArray());
    }
    public PerformanceCounterKind Kind { get; }
    public string Alias { get; }
    public Measurement Measurement { get; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AdapterName { get; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ulong? AdapterLuid { get; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? ProcessAdapterAliases { get; }

    public static bool IsAdapterNameSafe(string name) => name.Length is > 0 and <= 96 &&
        !string.IsNullOrWhiteSpace(name) && !name.Any(c => char.IsControl(c) || char.IsSurrogate(c) ||
            char.GetUnicodeCategory(c) == UnicodeCategory.Format || c is '\\' or '/' or ':');
}

public sealed class PerformanceCounterSnapshot
{
    public const int MaximumReadings = 256;
    private static readonly HashSet<string> SafeReasons = new(StringComparer.Ordinal) {
        "PdhWarmup", "PdhIntervalTooShort", "PdhCounterUnavailable", "PdhCounterHandleUnavailable", "PdhCounterTypeUnsupported", "PdhCounterValueInvalid",
        "PdhSessionRetired", "PdhClockChanged", "PdhCollectionFailed", "PdhApiUnavailable", "PdhReadFailed", "AccessDenied",
        "PdhQueryOpenFailed", "PdhCounterAddFailed", "PdhInvalidCounterHandle", "PdhCounterPathInvalid", "PdhDuplicateInstance",
        "PdhTemplateWildcardInvalid", "PdhExpandedPathMismatch", "PdhInstanceNameInvalid",
        "PdhMachineMetadataInvalid", "PdhMachinePathMismatch", "PdhMachineNameEmpty", "PdhMachineNameInvalid", "PdhMachinePathUnqualified",
        "PdhCounterLimit", "PdhGpuEngineLimit", "PdhDiskLimit", "PdhCounterRemoveFailed", "PdhInfoSizeInvalid", "PdhCounterInfoFailed",
        "PdhBufferChanged", "PdhInfoInvalid", "PdhInfoPointerInvalid", "PdhExpansionSizeInvalid", "PdhExpansionFailed",
        "PdhMultiStringInvalid", "PdhStringInvalid", "PdhStringUnterminated", "PdhPartialUnavailable", "PdhGpuMemoryLimit", "PdhLogicalCpuUnavailable", "PdhLogicalCpuLimit",
        "BatteryNotReported", "BatteryReadFailed", "BatteryCapacityAboveDesign",
        "ExternalSensorSourceUnavailable", "ExternalSensorNotReported", "ExternalSensorDataInvalid", "GpuSourceUnavailable", "GpuSourcePartialUnavailable", "GpuSensorUnsupported", "GpuSensorAccessDenied", "GpuSensorUnavailable", "GpuValueInvalid", "GpuDeviceRemoved", "GpuPowerReferenceUnavailable",
        "GpuNvapiIntegrityRejected", "GpuPciIdentityUnavailable", "GpuNvapiInitializationFailed", "GpuPciIdentityMismatch", "GpuNvapiReadFailed"
    };

    public PerformanceCounterSnapshot(Guid sessionId, string providerId, long sequence, long captureStarted, long captureCompleted,
        long timestampFrequency, DateTimeOffset timestampUtc, MeasurementQuality sourceQuality,
        IReadOnlyList<PerformanceCounterReading> readings, string? reason = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId); ArgumentNullException.ThrowIfNull(readings);
        var count = readings.Count;
        if (sessionId == Guid.Empty || providerId.Length > 128 || providerId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or '/')) ||
            sequence < 0 || captureStarted < 0 || captureCompleted < captureStarted || timestampFrequency <= 0 ||
            sourceQuality is not (MeasurementQuality.Measured or MeasurementQuality.Synthetic or MeasurementQuality.Unavailable) ||
            count < 0 || count > MaximumReadings || !IsSafeReason(reason))
        { throw new ArgumentException("InvalidPerformanceCounterSnapshot"); }
        var owned = new PerformanceCounterReading[count];
        var keys = new HashSet<(PerformanceCounterKind, string)>();
        for (var i = 0; i < owned.Length; i++)
        {
            var reading = readings[i] ?? throw new ArgumentException("InvalidPerformanceCounterReading", nameof(readings));
            var quality = reading.Measurement.Quality;
            if (!keys.Add((reading.Kind, reading.Alias)) || reading.Measurement.TimestampUtc > timestampUtc ||
                (quality == MeasurementQuality.Synthetic && sourceQuality != MeasurementQuality.Synthetic) ||
                (quality == MeasurementQuality.Measured && sourceQuality != MeasurementQuality.Measured))
            { throw new ArgumentException("InvalidPerformanceCounterProvenance", nameof(readings)); }
            owned[i] = reading;
        }
        SessionId = sessionId; ProviderId = providerId; Sequence = sequence;
        CaptureStarted = captureStarted; CaptureCompleted = captureCompleted; TimestampFrequency = timestampFrequency;
        TimestampUtc = timestampUtc.ToUniversalTime(); SourceQuality = sourceQuality; Readings = Array.AsReadOnly(owned); Reason = reason;
    }
    public string? Reason { get; }
    public int SchemaVersion { get; } = 1;
    public Guid SessionId { get; }
    public string ProviderId { get; }
    public long Sequence { get; }
    public long CaptureStarted { get; }
    public long CaptureCompleted { get; }
    public long TimestampFrequency { get; }
    public DateTimeOffset TimestampUtc { get; }
    public MeasurementQuality SourceQuality { get; }
    public IReadOnlyList<PerformanceCounterReading> Readings { get; }
    // A fixed-width native status contains no source paths, instance names or exception text.
    public static bool IsSafeReason(string? reason) => reason is null || SafeReasons.Contains(reason) ||
        reason is { Length: 17 } && reason.StartsWith("PdhStatus", StringComparison.Ordinal) && reason.Skip(9).All(char.IsAsciiHexDigitUpper);
}

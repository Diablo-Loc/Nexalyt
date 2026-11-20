using System.Globalization;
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
    NvidiaMemoryTotal, NvidiaMemoryUsed, NvidiaTemperature, NvidiaCoreClock, NvidiaMemoryClock, NvidiaPower, NvidiaUtilization
}

public sealed class PerformanceCounterReading
{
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
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
    public static bool IsNativeGpu(PerformanceCounterKind kind) => kind is >= PerformanceCounterKind.WindowsGpuDedicatedCapacity and <= PerformanceCounterKind.NvidiaUtilization;
    public PerformanceCounterReading(PerformanceCounterKind kind, string alias, Measurement measurement)
    {
        ArgumentNullException.ThrowIfNull(measurement); ArgumentNullException.ThrowIfNull(alias);
        var (metric, unit, source) = Specification(kind);
        var memory = kind is PerformanceCounterKind.GpuDedicatedBytes or PerformanceCounterKind.GpuSharedBytes;
        var native = IsNativeGpu(kind);
        var windowsGpu = kind is >= PerformanceCounterKind.WindowsGpuDedicatedCapacity and <= PerformanceCounterKind.WindowsGpuIntegratedRole;
        var prefix = native ? windowsGpu ? "dxcore-gpu-" : "nvml-gpu-" :
            kind == PerformanceCounterKind.GpuEngineInstance ? "engine-instance-" : memory ? "gpu-memory-" : "disk-";
        var digits = kind == PerformanceCounterKind.GpuEngineInstance ? 3 : 2;
        if (alias.Length != prefix.Length + digits || !alias.StartsWith(prefix, StringComparison.Ordinal) ||
            !int.TryParse(alias.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var index) ||
            index < 0 || index >= (kind == PerformanceCounterKind.GpuEngineInstance ? 256 : memory || native ? 8 : 32) ||
            measurement.MetricId != metric || measurement.Unit != unit || measurement.Source != source ||
            !PerformanceCounterSnapshot.IsSafeReason(measurement.Reason) ||
            (measurement.Value is not null && measurement.Reason is not null) || measurement.Value is < 0 ||
            (unit == "%" && measurement.Value is > 100) ||
            (unit == "B" && measurement.Value is { } bytes && (bytes > 9_007_199_254_740_991d || bytes != Math.Truncate(bytes))) ||
            (unit == "bool" && measurement.Value is { } flag && flag is not (0 or 1)) ||
            (kind == PerformanceCounterKind.NvidiaTemperature && measurement.Value is > 150) ||
            (unit == "MHz" && measurement.Value is > 20000) ||
            (unit == "W" && measurement.Value is > 1500))
        { throw new ArgumentException("InvalidPerformanceCounterReading"); }
        Kind = kind; Alias = alias; Measurement = measurement;
    }
    public PerformanceCounterKind Kind { get; }
    public string Alias { get; }
    public Measurement Measurement { get; }
}

public sealed class PerformanceCounterSnapshot
{
    public const int MaximumReadings = 256;
    private static readonly HashSet<string> SafeReasons = new(StringComparer.Ordinal) {
        "PdhWarmup", "PdhIntervalTooShort", "PdhCounterUnavailable", "PdhCounterTypeUnsupported", "PdhCounterValueInvalid",
        "PdhSessionRetired", "PdhClockChanged", "PdhCollectionFailed", "PdhApiUnavailable", "PdhReadFailed", "AccessDenied",
        "PdhQueryOpenFailed", "PdhCounterAddFailed", "PdhInvalidCounterHandle", "PdhCounterPathInvalid", "PdhDuplicateInstance",
        "PdhTemplateWildcardInvalid", "PdhExpandedPathMismatch", "PdhInstanceNameInvalid",
        "PdhMachineMetadataInvalid", "PdhMachinePathMismatch", "PdhMachineNameEmpty", "PdhMachineNameInvalid", "PdhMachinePathUnqualified",
        "PdhCounterLimit", "PdhGpuEngineLimit", "PdhDiskLimit", "PdhCounterRemoveFailed", "PdhInfoSizeInvalid", "PdhCounterInfoFailed",
        "PdhBufferChanged", "PdhInfoInvalid", "PdhInfoPointerInvalid", "PdhExpansionSizeInvalid", "PdhExpansionFailed",
        "PdhMultiStringInvalid", "PdhStringInvalid", "PdhStringUnterminated", "PdhPartialUnavailable", "PdhGpuMemoryLimit",
        "GpuSourceUnavailable", "GpuSourcePartialUnavailable", "GpuSensorUnsupported", "GpuSensorAccessDenied", "GpuSensorUnavailable", "GpuValueInvalid", "GpuDeviceRemoved", "GpuPowerReferenceUnavailable"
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
    public static bool IsSafeReason(string? reason) => reason is null || SafeReasons.Contains(reason);
}

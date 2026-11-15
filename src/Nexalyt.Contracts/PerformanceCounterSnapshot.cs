using System.Globalization;
using Nexalyt.Domain;

namespace Nexalyt.Contracts;

// Snapshot getter only: no I/O/polling in the property. Numeric frame admission owns correlation/publication.
public interface IPerformanceCounterSnapshotProvider
{
    PerformanceCounterSnapshot? PerformanceCounters { get; }
}

public enum PerformanceCounterKind { GpuEngineInstance, DiskReadBytesPerSecond, DiskWriteBytesPerSecond, GpuDedicatedBytes, GpuSharedBytes }

public sealed class PerformanceCounterReading
{
    public PerformanceCounterReading(PerformanceCounterKind kind, string alias, Measurement measurement)
    {
        ArgumentNullException.ThrowIfNull(measurement); ArgumentNullException.ThrowIfNull(alias);
        var (metric, unit) = kind switch
        {
            PerformanceCounterKind.GpuEngineInstance => ("gpu.engine.instance.utilization", "%"),
            PerformanceCounterKind.DiskReadBytesPerSecond => ("storage.physical.read.rate", "B/s"),
            PerformanceCounterKind.DiskWriteBytesPerSecond => ("storage.physical.write.rate", "B/s"),
            PerformanceCounterKind.GpuDedicatedBytes => ("gpu.adapter.memory.dedicated.usage", "B"),
            PerformanceCounterKind.GpuSharedBytes => ("gpu.adapter.memory.shared.usage", "B"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var memory = kind is PerformanceCounterKind.GpuDedicatedBytes or PerformanceCounterKind.GpuSharedBytes;
        var prefix = kind == PerformanceCounterKind.GpuEngineInstance ? "engine-instance-" : memory ? "gpu-memory-" : "disk-";
        var digits = kind == PerformanceCounterKind.GpuEngineInstance ? 3 : 2;
        if (alias.Length != prefix.Length + digits || !alias.StartsWith(prefix, StringComparison.Ordinal) ||
            !int.TryParse(alias.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var index) ||
            index < 0 || index >= (kind == PerformanceCounterKind.GpuEngineInstance ? 256 : memory ? 8 : 32) ||
            measurement.MetricId != metric || measurement.Unit != unit || measurement.Source != "Windows.PDH/v1" ||
            !PerformanceCounterSnapshot.IsSafeReason(measurement.Reason) ||
            (measurement.Value is not null && measurement.Reason is not null) || measurement.Value is < 0 ||
            (kind == PerformanceCounterKind.GpuEngineInstance && measurement.Value is > 100) ||
            (memory && measurement.Value is { } bytes && (bytes > 9_007_199_254_740_991d || bytes != Math.Truncate(bytes))))
        { throw new ArgumentException("InvalidPerformanceCounterReading"); }
        Kind = kind; Alias = alias; Measurement = measurement;
    }
    public PerformanceCounterKind Kind { get; }
    public string Alias { get; }
    public Measurement Measurement { get; }
}

// Redacted counter-instance identity ONLY. No physical GPU mapping,PID/path,SSD identity,activity or total-GPU claim.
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
        "PdhMultiStringInvalid", "PdhStringInvalid", "PdhStringUnterminated", "PdhPartialUnavailable", "PdhGpuMemoryLimit"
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

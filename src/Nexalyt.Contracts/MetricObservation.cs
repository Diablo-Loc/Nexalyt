using Nexalyt.Domain;

namespace Nexalyt.Contracts;

// Describes implemented semantics, not a claim of hardware/lab qualification.
public sealed record MetricCapability
{
    public MetricCapability(string metricId, string unit, string api, string scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(metricId);
        ArgumentException.ThrowIfNullOrWhiteSpace(unit);
        ArgumentException.ThrowIfNullOrWhiteSpace(api);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        MetricId = metricId;
        Unit = unit;
        Api = api;
        Scope = scope;
    }

    public string MetricId { get; }
    public string Unit { get; }
    public string Api { get; }
    public string Scope { get; }
}

// Versioned in-memory envelope; persistence/import format is not yet approved.
public sealed record MetricObservation
{
    public const int CurrentSchemaVersion = 1;

    public MetricObservation(
        Guid sessionId,
        string deviceAlias,
        string providerVersion,
        MetricCapability capability,
        long sequence,
        long captureStarted,
        long captureCompleted,
        long timestampFrequency,
        long? intervalTicks,
        long discardedReadCount,
        Measurement measurement)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(measurement);
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceAlias);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerVersion);
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("A session identifier is required.", nameof(sessionId));
        }

        // Alias is opaque and session-local; never put a hostname, path or serial here.
        if (deviceAlias.Length > 64 || deviceAlias.Any(character =>
            !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            throw new ArgumentException("Use a short opaque device alias.", nameof(deviceAlias));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(sequence);
        ArgumentOutOfRangeException.ThrowIfNegative(captureStarted);
        ArgumentOutOfRangeException.ThrowIfLessThan(captureCompleted, captureStarted);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timestampFrequency);
        ArgumentOutOfRangeException.ThrowIfNegative(discardedReadCount);
        if (intervalTicks is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(intervalTicks));
        }

        if (measurement.MetricId != capability.MetricId || measurement.Unit != capability.Unit)
        {
            throw new ArgumentException("Measurement must match its capability.", nameof(measurement));
        }

        SessionId = sessionId;
        DeviceAlias = deviceAlias;
        ProviderVersion = providerVersion;
        Capability = capability;
        Sequence = sequence;
        CaptureStarted = captureStarted;
        CaptureCompleted = captureCompleted;
        TimestampFrequency = timestampFrequency;
        IntervalTicks = intervalTicks;
        DiscardedReadCount = discardedReadCount;
        Measurement = measurement;
    }

    public int SchemaVersion { get; } = CurrentSchemaVersion;
    public Guid SessionId { get; }
    public string DeviceAlias { get; }
    public string ProviderId => Measurement.Source;
    public string ProviderVersion { get; }
    public MetricCapability Capability { get; }
    public long Sequence { get; }
    public long CaptureStarted { get; }
    public long CaptureCompleted { get; }
    public long TimestampFrequency { get; }
    public long? IntervalTicks { get; }
    public long DiscardedReadCount { get; }
    public Measurement Measurement { get; }
}

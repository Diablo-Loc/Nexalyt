using System.Collections.ObjectModel;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

// Application default until a reviewed real adapter is explicitly activated.
public sealed class InactiveMeasurementProvider : IMeasurementProvider, IObservationProvider
{
    private static readonly ReadOnlyCollection<MetricCapability> InactiveCapabilities = Array.AsReadOnly<MetricCapability>(
    [
        new("cpu.utilization", "%", "NotActivated", "not-sampled"),
        new("memory.physical.used.percent", "%", "NotActivated", "not-sampled"),
        new("battery.remaining", "%", "NotActivated", "not-sampled"),
    ]);
    private readonly TimeProvider _timeProvider;
    private readonly Guid _sessionId = Guid.NewGuid();
    private long _sequence;

    public InactiveMeasurementProvider(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    public string Id => "inactive/v1";
    public IReadOnlyList<MetricCapability> Capabilities => InactiveCapabilities;

    async ValueTask<IReadOnlyList<MetricObservation>> IObservationProvider.ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var started = _timeProvider.GetTimestamp();
        var readings = await ReadAsync(cancellationToken).ConfigureAwait(false);
        var completed = _timeProvider.GetTimestamp();
        var sequence = Interlocked.Increment(ref _sequence) - 1;
        return Array.AsReadOnly(readings.Select((measurement, index) => new MetricObservation(
            _sessionId, "local-system", "0.1.0-dev", InactiveCapabilities[index], sequence,
            started, completed, _timeProvider.TimestampFrequency, null, 0, measurement)).ToArray());
    }

    public ValueTask<IReadOnlyList<Measurement>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var timestamp = _timeProvider.GetUtcNow();
        const string reason = "LiveAdapterNotActivated";
        IReadOnlyList<Measurement> readings = Array.AsReadOnly<Measurement>(
        [
            new("cpu.utilization", null, "%", timestamp, Id, MeasurementQuality.Unavailable, reason),
            new("memory.physical.used.percent", null, "%", timestamp, Id, MeasurementQuality.Unavailable, reason),
            new("battery.remaining", null, "%", timestamp, Id, MeasurementQuality.Unavailable, reason),
        ]);
        return ValueTask.FromResult(readings);
    }
}

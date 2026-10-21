using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Tests.Fixtures;

public sealed class SyntheticMeasurementProvider : IMeasurementProvider, IObservationProvider
{
    private readonly TimeProvider _timeProvider;
    private readonly Guid _sessionId = Guid.NewGuid();
    private long _sequence;

    public SyntheticMeasurementProvider(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    public string Id => "synthetic/v1";
    public IReadOnlyList<MetricCapability> Capabilities { get; } = Array.AsReadOnly<MetricCapability>(
        [new("demo.cpu.utilization", "%", "SuppliedFixture", "fixture-only")]);

    async ValueTask<IReadOnlyList<MetricObservation>> IObservationProvider.ReadAsync(CancellationToken cancellationToken)
    {
        var started = _timeProvider.GetTimestamp();
        var readings = await ReadAsync(cancellationToken);
        var completed = _timeProvider.GetTimestamp();
        var sequence = Interlocked.Increment(ref _sequence) - 1;
        return Array.AsReadOnly(readings.Select(measurement => new MetricObservation(
            _sessionId, "fixture-device", "fixture/v1", Capabilities[0], sequence, started, completed,
            _timeProvider.TimestampFrequency, null, 0, measurement)).ToArray());
    }

    public ValueTask<IReadOnlyList<Measurement>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<Measurement> observations = Array.AsReadOnly<Measurement>(
        [
            new("demo.cpu.utilization", 12.5, "%", _timeProvider.GetUtcNow(), Id,
                MeasurementQuality.Synthetic, "Demo fixture; not a reading from this PC."),
        ]);
        return ValueTask.FromResult(observations);
    }
}

using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

public sealed class SyntheticMeasurementProvider : IMeasurementProvider
{
    private readonly TimeProvider _timeProvider;

    public SyntheticMeasurementProvider(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    public string Id => "synthetic/v1";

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

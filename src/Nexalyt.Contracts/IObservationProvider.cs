namespace Nexalyt.Contracts;

public interface IObservationProvider
{
    string Id { get; }

    IReadOnlyList<MetricCapability> Capabilities { get; }

    ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken);
}

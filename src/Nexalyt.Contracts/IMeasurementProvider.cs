using Nexalyt.Domain;

namespace Nexalyt.Contracts;

public interface IMeasurementProvider
{
    string Id { get; }

    ValueTask<IReadOnlyList<Measurement>> ReadAsync(CancellationToken cancellationToken);
}

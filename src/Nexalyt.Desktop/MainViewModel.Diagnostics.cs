using Nexalyt.Contracts;
using Nexalyt.Domain;
namespace Nexalyt.Desktop;
public sealed partial class MainViewModel
{
    // Projection of already retained Live history only: no collector or poll.
    internal IReadOnlyList<MetricObservation> DiagnosticResourceReadings => (_historySnapshot?.Frames.SelectMany(frame => frame.Observations) ?? [])
        .Where(item => item.Capability.MetricId is "cpu.utilization" or "memory.physical.used.percent" && item.Measurement.Quality == MeasurementQuality.Measured).Take(600).ToArray();
}

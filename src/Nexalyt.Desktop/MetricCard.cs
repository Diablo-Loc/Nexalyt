using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Desktop;

// Display state is separate from the immutable source observation (not a rewritten measurement).
public sealed class MetricCard
{
    private MetricCard(MetricCapability capability, MetricObservation? observation,
        MeasurementQuality quality, string? reason, string providerId)
    {
        Capability = capability;
        Observation = observation;
        Quality = quality;
        Reason = reason ?? string.Empty;
        ProviderId = providerId;
    }

    public MetricCapability Capability { get; }
    public MetricObservation? Observation { get; }
    public MeasurementQuality Quality { get; }
    public string Reason { get; }
    public string ProviderId { get; }
    public string Title => Capability.MetricId switch
    {
        "cpu.utilization" => "CPU utilization",
        "memory.physical.used.percent" => "Physical memory used",
        "battery.remaining" => "Battery remaining",
        _ => Capability.MetricId,
    };

    public string ValueText => Quality is MeasurementQuality.Measured or MeasurementQuality.Synthetic
        ? Observation!.Measurement.Value!.Value.ToString("0.##", CultureInfo.InvariantCulture) : "N/A";

    public string Unit => Capability.Unit;
    public string Summary => $"{Capability.MetricId}: {ValueText} {Unit} [{Quality}] {Reason}";
    public string SourceDetails => Observation is not { } observation
        ? $"Provider {ProviderId}; no accepted observation."
        : string.Create(CultureInfo.InvariantCulture,
            $"Provider {observation.ProviderId} @ {observation.ProviderVersion} | API {Capability.Api} | scope {Capability.Scope} | source quality {observation.Measurement.Quality} | device {observation.DeviceAlias} | session {observation.SessionId:D} | sequence {observation.Sequence} | discarded reads {observation.DiscardedReadCount}");

    public string TimingDetails => Observation is not { } observation
        ? "No source timestamp."
        : string.Create(CultureInfo.InvariantCulture,
            $"UTC {observation.Measurement.TimestampUtc:O} | monotonic {observation.CaptureStarted}..{observation.CaptureCompleted} @ {observation.TimestampFrequency} Hz | interval ticks {observation.IntervalTicks?.ToString(CultureInfo.InvariantCulture) ?? "snapshot / unavailable"}");

    public static MetricCard FromObservation(MetricObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return new(observation.Capability, observation, observation.Measurement.Quality,
            observation.Measurement.Reason, observation.ProviderId);
    }

    public static MetricCard Missing(MetricCapability capability, string providerId, string reason)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new(capability, null, MeasurementQuality.Unavailable, reason, providerId);
    }

    public MetricCard AsStale() => Quality is MeasurementQuality.Measured or MeasurementQuality.Synthetic
        ? new(Capability, Observation, MeasurementQuality.Stale, "DisplayFreshnessExpired", ProviderId) : this;
}

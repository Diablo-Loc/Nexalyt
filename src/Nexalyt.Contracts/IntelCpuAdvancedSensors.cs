using Nexalyt.Domain;

namespace Nexalyt.Contracts;

public static class IntelCpuAdvancedSensors
{
    public const string FixtureSource = "fixture/intel-cpu-advanced";
    public const string FixtureMarker = "IntelCpuAdvancedFixtureOnly";

    // Catalog v1 uses session-local indices from the validated CPU topology, never marketing names.
    // Package readings describe the whole package, core temperatures describe physical cores,
    // and effective clock is averaged over elapsed time for each logical processor.
    public static IReadOnlyList<MetricCapability> CreateCatalog(int physicalCores, int logicalProcessors)
    {
        if (physicalCores is < 1 or > 62 || logicalProcessors < physicalCores ||
            logicalProcessors > 62 - physicalCores)
        {
            throw new ArgumentOutOfRangeException(nameof(logicalProcessors), "Advanced CPU catalog must fit one bounded frame.");
        }

        var metrics = new List<MetricCapability>(2 + physicalCores + logicalProcessors)
        {
            new("cpu.intel.package.temperature", "°C", "Intel DTS", "CPU package"),
            new("cpu.intel.package.power", "W", "Intel RAPL", "CPU package interval"),
        };
        for (var index = 0; index < physicalCores; index++)
        {
            metrics.Add(new(FormattableString.Invariant($"cpu.intel.core.{index:D2}.temperature"),
                "°C", "Intel DTS", "Physical core"));
        }
        for (var index = 0; index < logicalProcessors; index++)
        {
            metrics.Add(new(FormattableString.Invariant($"cpu.intel.logical.{index:D2}.effective-clock"),
                "MHz", "Intel APERF elapsed interval", "Logical processor"));
        }
        return metrics.AsReadOnly();
    }

    public static bool IsFixtureSource(string id) => id == FixtureSource ||
        id.StartsWith(FixtureSource + "/", StringComparison.Ordinal);

    public static bool IsValidFixtureObservation(MetricObservation item) =>
        IsFixtureSource(item.ProviderId) && item.DeviceAlias == "cpu-package-00" &&
        item.Measurement.Reason == FixtureMarker &&
        (item.Measurement is { Quality: MeasurementQuality.Unavailable, Value: null } ||
         item.Measurement.Quality == MeasurementQuality.Synthetic && (item.Measurement.Unit switch
         {
             "°C" => item.Measurement.Value is >= -100 and <= 150,
             "W" => item.Measurement.Value is >= 0 and <= 1_000,
             "MHz" => item.Measurement.Value is >= 0 and <= 10_000 && item.IntervalTicks > 0,
             _ => false,
         }));
}

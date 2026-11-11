using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Desktop;

// Immutable display projection;never modifies raw values or invents a physical-device/activity association.
public sealed class PerformanceCounterRow
{
    public PerformanceCounterRow(PerformanceCounterReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        Observation = reading;
        var gpu = reading.Kind == PerformanceCounterKind.GpuEngineInstance;
        var index = int.Parse(reading.Alias.AsSpan(gpu ? 16 : 5), NumberStyles.None, CultureInfo.InvariantCulture) + 1;
        Name = gpu ? $"GPU engine counter {index}" : $"Reported disk counter {index} — {(reading.Kind == PerformanceCounterKind.DiskReadBytesPerSecond ? "read" : "write")}";
        Unit = gpu ? "%" : "MiB/s";
        var value = reading.Measurement.Value / (gpu ? 1 : 1024d * 1024);
        ValueText = value is null ? "N/A" : value is > 0 and < .01 ? "< 0.01" : value.Value.ToString("0.##", CultureInfo.InvariantCulture);
        Quality = reading.Measurement.Quality;
        Reason = reading.Measurement.Reason ?? string.Empty;
        Scope = gpu ? "Unassigned engine instance; not total GPU usage or proof of Active/Idle."
            : "Reported disk instance; not mapped to a drive letter or proven to be an SSD.";
    }
    public PerformanceCounterReading Observation { get; }
    public string Name { get; }
    public string ValueText { get; }
    public string Unit { get; }
    public MeasurementQuality Quality { get; }
    public string Reason { get; }
    public string Scope { get; }
    public string AccessibleName => $"{Name}; {ValueText} {Unit}; {Quality}; unmapped device";
}

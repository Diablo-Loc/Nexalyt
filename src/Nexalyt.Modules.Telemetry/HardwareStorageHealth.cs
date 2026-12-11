using Nexalyt.Contracts;
using Nexalyt.Domain;
namespace Nexalyt.Modules.Telemetry;

// Called only by the explicitly started hardware workload child. Reuses the
// existing zero-access, mapped-volume NVMe reader; never discovers slots or polls
// during ordinary Live. Each call owns and closes its query handles.
public static class HardwareStorageHealth
{
    public readonly record struct Sample(DateTimeOffset At, double? Celsius, byte CriticalWarning, UInt128 MediaErrors, string? Failure);
    public static Sample Read(string volume, WindowsDiskStatus expected, CancellationToken token)
    {
        if (expected is not { BusType: 17, Model.Length: > 0 and <= 160 } || expected.Number > 255)
        { return new(DateTimeOffset.UtcNow, null, 0, 0, "StorageIdentityRequired"); }
        var value = new WindowsNvmeHealthReader(volume, new WindowsNvmeApi(), MeasurementQuality.Measured)
            .ReadOnce(token, expected.Number, new(expected.Model, expected.CapacityBytes, expected.BusType));
        var at = DateTimeOffset.UtcNow;
        return value.Value is { } read
            ? new(at, read.TemperatureKelvin == 0 ? null : read.TemperatureKelvin - 273.15, read.CriticalWarning, read.MediaErrors, null)
            : new(at, null, 0, 0, value.Reason ?? "StorageThermalUnavailable");
    }
}

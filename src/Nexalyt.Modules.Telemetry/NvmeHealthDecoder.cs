using System.Buffers.Binary;
using System.Collections.ObjectModel;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

// Decoded scalars only: never retains a transport buffer, device path, serial or reserved bytes.
internal readonly record struct NvmeHealthSnapshot(byte CriticalWarning, ushort TemperatureKelvin,
    byte AvailableSpare, byte AvailableSpareThreshold, byte PercentageUsed,
    UInt128 PowerOnHours, UInt128 UnsafeShutdowns, UInt128 MediaErrors);

// Pure log-page decoder/projection. No device access, discovery, registration, clocks, queues or I/O.
internal static class NvmeHealthDecoder
{
    internal const int PayloadBytes = 512;
    internal const string ProviderId = "nvme-health/v1";
    private static readonly ReadOnlyCollection<MetricCapability> Catalog = Array.AsReadOnly<MetricCapability>([
        new("storage.nvme.temperature", "°C", "NVMe SMART/Health log 0x02", "reported-controller-composite"),
        new("storage.nvme.spare.available", "%", "NVMe SMART/Health log 0x02", "controller-spare-capacity"),
        new("storage.nvme.spare.threshold", "%", "NVMe SMART/Health log 0x02", "controller-spare-threshold"),
        new("storage.nvme.endurance.used", "% rated", "NVMe SMART/Health log 0x02", "vendor-endurance-estimate"),
        new("storage.nvme.critical.warning", "bitmask", "NVMe SMART/Health log 0x02", "reported-controller-warning-bits"),
        new("storage.nvme.power.on.hours", "h", "NVMe SMART/Health log 0x02", "reported-lifetime-counter"),
        new("storage.nvme.unclean.shutdowns", "count", "NVMe SMART/Health log 0x02", "reported-lifetime-counter"),
        new("storage.nvme.media.errors", "count", "NVMe SMART/Health log 0x02", "reported-lifetime-counter"),
    ]);
    internal static IReadOnlyList<MetricCapability> Capabilities => Catalog;

    // Caller owns a stable complete 512-byte log page, not a marshalled SDK struct or IOCTL envelope.
    internal static NvmeHealthSnapshot Decode(ReadOnlySpan<byte> payload)
    {
        if (payload.Length != PayloadBytes) { throw new ArgumentException("NvmeHealthLogLengthInvalid", nameof(payload)); }
        return new(payload[0], BinaryPrimitives.ReadUInt16LittleEndian(payload[1..3]), payload[3], payload[4], payload[5],
            BinaryPrimitives.ReadUInt128LittleEndian(payload[128..144]),
            BinaryPrimitives.ReadUInt128LittleEndian(payload[144..160]),
            BinaryPrimitives.ReadUInt128LittleEndian(payload[160..176]));
    }

    // Acquisition identity/times/quality must come from the reviewed reader, never inferred by this decoder.
    internal static IReadOnlyList<MetricObservation> Project(NvmeHealthSnapshot snapshot, Guid sessionId, string deviceAlias,
        long sequence, long captureStarted, long captureCompleted, long timestampFrequency, DateTimeOffset timestampUtc,
        MeasurementQuality sourceQuality)
    {
        if (sourceQuality is not (MeasurementQuality.Measured or MeasurementQuality.Synthetic))
        { throw new ArgumentOutOfRangeException(nameof(sourceQuality)); }
        var temperature = snapshot.TemperatureKelvin - 273.15;
        // Nexalyt plausibility policy, not a hardware operating/overheat limit. No clamping.
        var measurements = new[] {
            snapshot.TemperatureKelvin == 0 ? Reading(0, null, MeasurementQuality.Unavailable, "NvmeTemperatureUnavailable", timestampUtc)
                : temperature is < -100 or > 300 ? Reading(0, null, MeasurementQuality.Invalid, "NvmeTemperatureOutsidePlausibleRange", timestampUtc)
                : Reading(0, temperature, sourceQuality, null, timestampUtc),
            Percentage(1, snapshot.AvailableSpare, sourceQuality, timestampUtc),
            Percentage(2, snapshot.AvailableSpareThreshold, sourceQuality, timestampUtc),
            snapshot.PercentageUsed == 255 ? Reading(3, null, MeasurementQuality.Unavailable, "NvmeEnduranceEstimateSaturated", timestampUtc)
                : Reading(3, snapshot.PercentageUsed, sourceQuality, null, timestampUtc),
            Reading(4, snapshot.CriticalWarning, sourceQuality, null, timestampUtc),
            Count(5, snapshot.PowerOnHours, sourceQuality, timestampUtc),
            Count(6, snapshot.UnsafeShutdowns, sourceQuality, timestampUtc),
            Count(7, snapshot.MediaErrors, sourceQuality, timestampUtc),
        };
        var observations = new MetricObservation[measurements.Length];
        for (var i = 0; i < observations.Length; i++)
        {
            observations[i] = new(sessionId, deviceAlias, "decoder-v1", Catalog[i], sequence, captureStarted, captureCompleted,
                timestampFrequency, null, 0, measurements[i]);
        }
        return Array.AsReadOnly(observations);
    }

    private static Measurement Percentage(int index, byte value, MeasurementQuality quality, DateTimeOffset utc) => value <= 100
        ? Reading(index, value, quality, null, utc)
        : Reading(index, null, MeasurementQuality.Invalid, "NvmeSparePercentageInvalid", utc);
    private static Measurement Count(int index, UInt128 value, MeasurementQuality quality, DateTimeOffset utc) => value <= (UInt128)9_007_199_254_740_991UL
        ? Reading(index, (double)value, quality, null, utc)
        : Reading(index, null, MeasurementQuality.Unavailable, "NvmeCounterOutsideExactRange", utc);
    private static Measurement Reading(int index, double? value, MeasurementQuality quality, string? reason, DateTimeOffset utc) =>
        new(Catalog[index].MetricId, value, Catalog[index].Unit, utc, ProviderId, quality, reason);
}

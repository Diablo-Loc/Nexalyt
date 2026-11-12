using Nexalyt.Domain;

namespace Nexalyt.Contracts;

public interface IStorageHealthSnapshotProvider
{
    StorageHealthSnapshot? StorageHealth { get; }
}

// One startup capture, not Live/history samples or stable physical-device identity.
public sealed class StorageHealthSnapshot
{
    public const int MaximumSerializedBytes = 8192;
    private static readonly System.Collections.ObjectModel.ReadOnlyCollection<MetricCapability> Catalog = Array.AsReadOnly<MetricCapability>([
        new("storage.nvme.temperature", "°C", "NVMe SMART/Health log 0x02", "reported-controller-composite"),
        new("storage.nvme.spare.available", "%", "NVMe SMART/Health log 0x02", "controller-spare-capacity"),
        new("storage.nvme.spare.threshold", "%", "NVMe SMART/Health log 0x02", "controller-spare-threshold"),
        new("storage.nvme.endurance.used", "% rated", "NVMe SMART/Health log 0x02", "vendor-endurance-estimate"),
        new("storage.nvme.critical.warning", "bitmask", "NVMe SMART/Health log 0x02", "reported-controller-warning-bits"),
        new("storage.nvme.power.on.hours", "h", "NVMe SMART/Health log 0x02", "reported-lifetime-counter"),
        new("storage.nvme.unclean.shutdowns", "count", "NVMe SMART/Health log 0x02", "reported-lifetime-counter"),
        new("storage.nvme.media.errors", "count", "NVMe SMART/Health log 0x02", "reported-lifetime-counter"),
    ]);
    public static IReadOnlyList<MetricCapability> Capabilities => Catalog;
    public StorageHealthSnapshot(Guid sessionId, string providerId, long sequence, MeasurementQuality sourceQuality,
        IReadOnlyList<MetricObservation> observations)
    {
        ArgumentNullException.ThrowIfNull(observations);
        if (sessionId == Guid.Empty || string.IsNullOrWhiteSpace(providerId) || providerId.Length > 128 || sequence < 0 ||
            sourceQuality is not (MeasurementQuality.Measured or MeasurementQuality.Synthetic) || observations.Count != Catalog.Count)
        { throw new ArgumentException("StorageHealthSnapshotInvalid"); }
        var owned = new MetricObservation[Catalog.Count];
        for (var i = 0; i < owned.Length; i++)
        {
            var item = observations[i];
            if (item is null || item.SessionId != sessionId || item.Sequence != sequence || item.Capability != Catalog[i] ||
                item.ProviderId != "nvme-health/v1" || item.ProviderVersion != "decoder-v1" || item.IntervalTicks is not null ||
                item.DiscardedReadCount != 0 || item.DeviceAlias.Length != 11 ||
                !item.DeviceAlias.StartsWith("nvme-slot-", StringComparison.Ordinal) || item.DeviceAlias[10] is < '0' or > '7' ||
                item.Measurement.Quality != sourceQuality && item.Measurement.Quality is not (MeasurementQuality.Invalid or MeasurementQuality.Unavailable))
            { throw new ArgumentException("StorageHealthObservationInvalid"); }
            if (i > 0 && (item.DeviceAlias != owned[0].DeviceAlias || item.CaptureStarted != owned[0].CaptureStarted ||
                item.CaptureCompleted != owned[0].CaptureCompleted || item.TimestampFrequency != owned[0].TimestampFrequency ||
                item.Measurement.TimestampUtc != owned[0].Measurement.TimestampUtc))
            { throw new ArgumentException("StorageHealthCaptureMismatch"); }
            owned[i] = item;
        }
        SessionId = sessionId; ProviderId = providerId; Sequence = sequence; SourceQuality = sourceQuality;
        Observations = Array.AsReadOnly(owned);
    }
    public int SchemaVersion { get; } = 1;
    public Guid SessionId { get; }
    public string ProviderId { get; }
    public long Sequence { get; }
    public MeasurementQuality SourceQuality { get; }
    public IReadOnlyList<MetricObservation> Observations { get; }
}

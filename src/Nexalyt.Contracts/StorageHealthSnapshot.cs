using Nexalyt.Domain;

namespace Nexalyt.Contracts;

public interface IStorageHealthSnapshotProvider
{
    StorageHealthSnapshot? StorageHealth { get; }
}

public sealed record WindowsPhysicalDiskDetails(string Model, ulong CapacityBytes, uint BusType);
public sealed record WindowsDiskStatus(uint Number, uint BusType, uint? HealthStatus, ulong CapacityBytes, string? Model = null, IReadOnlyList<double?>? Smart = null);

// One startup capture, not Live/history samples or stable physical-device identity.
public sealed class StorageHealthSnapshot
{
    public const int MaximumSerializedBytes = 8192;
    public const int MaximumWindowsDisks = 8;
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
    public const string WindowsProviderId = "windows-volume-disk/v1";
    public const string WindowsProviderVersion = "msft-disk-v1";
    public const string WindowsAlias = "windows-disk";
    private static readonly System.Collections.ObjectModel.ReadOnlyCollection<MetricCapability> WindowsCatalog = Array.AsReadOnly<MetricCapability>(
        [new("storage.windows.nvme.health", "state", "MSFT_Partition.DiskNumber / MSFT_Disk.HealthStatus", "selected-volume-single-nvme-disk")]);
    public const string WindowsDirectDiskAlias = "windows-direct-disk";
    public const string MappedNvmeAlias = "nvme-windows-disk";
    private static readonly System.Collections.ObjectModel.ReadOnlyCollection<MetricCapability> WindowsDirectDiskCatalog = Array.AsReadOnly<MetricCapability>(
        [new("storage.windows.disk.health", "state", "MSFT_Partition.DiskNumber / MSFT_Disk.HealthStatus", "selected-volume-single-direct-disk")]);
    public static IReadOnlyList<MetricCapability> Capabilities => Catalog;
    public static IReadOnlyList<MetricCapability> WindowsDirectDiskCapabilities => WindowsDirectDiskCatalog;
    public static IReadOnlyList<MetricCapability> WindowsCapabilities => WindowsCatalog;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsWindowsVolume => Observations[0].ProviderId == WindowsProviderId;
    public StorageHealthSnapshot(Guid sessionId, string providerId, long sequence, MeasurementQuality sourceQuality,
        IReadOnlyList<MetricObservation> observations, WindowsPhysicalDiskDetails? windowsPhysicalDisk = null,
        IReadOnlyList<WindowsDiskStatus>? windowsDisks = null, uint? windowsVolumeDiskNumber = null)
    {
        ArgumentNullException.ThrowIfNull(observations);
        var windows = observations.Count == WindowsCatalog.Count && observations[0]?.ProviderId == WindowsProviderId;
        var alias = observations.Count != 0 ? observations[0]?.DeviceAlias : null;
        var catalog = !windows ? Catalog : alias == WindowsDirectDiskAlias ? WindowsDirectDiskCatalog : WindowsCatalog;
        if (sessionId == Guid.Empty || string.IsNullOrWhiteSpace(providerId) || providerId.Length > 128 || sequence < 0 ||
            sourceQuality is not (MeasurementQuality.Measured or MeasurementQuality.Synthetic) || observations.Count != catalog.Count)
        { throw new ArgumentException("StorageHealthSnapshotInvalid"); }
        var owned = new MetricObservation[catalog.Count];
        for (var i = 0; i < owned.Length; i++)
        {
            var item = observations[i];
            if (item is null || item.SessionId != sessionId || item.Sequence != sequence || item.Capability != catalog[i] ||
                item.IntervalTicks is not null || item.DiscardedReadCount != 0 ||
                (windows ? item.ProviderId != WindowsProviderId || item.ProviderVersion != WindowsProviderVersion ||
                    item.DeviceAlias is not (WindowsAlias or WindowsDirectDiskAlias) || item.Measurement.Value is { } state && state is not (0 or 1 or 2)
                    : item.ProviderId != "nvme-health/v1" || item.ProviderVersion != "decoder-v1" ||
                    item.DeviceAlias != MappedNvmeAlias && (item.DeviceAlias.Length != 11 ||
                    !item.DeviceAlias.StartsWith("nvme-slot-", StringComparison.Ordinal) || item.DeviceAlias[10] is < '0' or > '7')) ||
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
        if (windowsPhysicalDisk is { } disk && (alias is not (WindowsDirectDiskAlias or MappedNvmeAlias) ||
            (windows ? disk.BusType is not (3 or 10 or 11 or 17) : disk.BusType != 17 || owned.All(item => item.Measurement.Value is null)) ||
            disk.CapacityBytes == 0 || disk.Model is not { Length: > 0 and <= 128 } || string.IsNullOrWhiteSpace(disk.Model) ||
            !disk.Model.All(character => char.IsAsciiLetterOrDigit(character) || character is ' ' or '-' or '_' or '.' or '(' or ')')))
        { throw new ArgumentException("WindowsPhysicalDiskDetailsInvalid", nameof(windowsPhysicalDisk)); }
        WindowsPhysicalDisk = windowsPhysicalDisk;
        if (windowsVolumeDiskNumber is { } number && (number > 999 || alias != MappedNvmeAlias))
        { throw new ArgumentException("WindowsVolumeDiskNumberInvalid", nameof(windowsVolumeDiskNumber)); }
        WindowsVolumeDiskNumber = windowsVolumeDiskNumber;
        if (windowsDisks is not null)
        {
            if (alias != MappedNvmeAlias || sourceQuality != MeasurementQuality.Measured ||
                windowsDisks.Count is < 1 or > MaximumWindowsDisks ||
                windowsDisks.Any(item => item is null || item.Number > 999 || item.BusType > 255 ||
                    item.HealthStatus is > 2 || item.CapacityBytes == 0 ||
                    (item.Model is { } model && !IsSafeDiskModel(model)) ||
                    (item.Smart is { } smart && (item.BusType != 17 || smart.Count != Catalog.Count ||
                        smart.Where((value, index) => value is { } number && !IsSmartValue(number, index)).Any()))) ||
                windowsDisks.Select(item => item.Number).Distinct().Count() != windowsDisks.Count)
            { throw new ArgumentException("WindowsDiskListInvalid", nameof(windowsDisks)); }
            WindowsDisks = Array.AsReadOnly(windowsDisks.Select(item => item.Smart is { } smart
                ? item with { Smart = Array.AsReadOnly(smart.ToArray()) } : item).ToArray());
        }
    }

    private static bool IsSmartValue(double value, int index) => double.IsFinite(value) && (index switch
    {
        0 => value is >= -100 and <= 300,
        1 or 2 => value is >= 0 and <= 100 && value == Math.Truncate(value),
        3 => value is >= 0 and <= 254 && value == Math.Truncate(value),
        4 => value is >= 0 and <= 255 && value == Math.Truncate(value),
        _ => value is >= 0 and <= 9_007_199_254_740_991d && value == Math.Truncate(value),
    });

    public static bool IsSafeDiskModel(string model) => model is { Length: > 0 and <= 128 } && !string.IsNullOrWhiteSpace(model) &&
        model.All(character => char.IsAsciiLetterOrDigit(character) || character is ' ' or '-' or '_' or '.' or '(' or ')');

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public uint? WindowsVolumeDiskNumber { get; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<WindowsDiskStatus>? WindowsDisks { get; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WindowsPhysicalDiskDetails? WindowsPhysicalDisk { get; }
    public int SchemaVersion { get; } = 1;
    public Guid SessionId { get; }
    public string ProviderId { get; }
    public long Sequence { get; }
    public MeasurementQuality SourceQuality { get; }
    public IReadOnlyList<MetricObservation> Observations { get; }
}

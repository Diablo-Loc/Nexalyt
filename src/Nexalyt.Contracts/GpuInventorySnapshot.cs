using System.Globalization;
using Nexalyt.Domain;

namespace Nexalyt.Contracts;

public interface IGpuInventoryProvider
{
    GpuInventorySnapshot? GpuInventory { get; }
}

// Session-local display inventory. Neither aliases nor desktop flags establish physical identity or activity.
public sealed record GpuAdapterInfo
{
    public GpuAdapterInfo(string alias, string name, bool attachedToDesktop, bool primaryDesktop, bool mirroring)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (alias.Length != 9 || !alias.StartsWith("adapter-", StringComparison.Ordinal) || alias[8] is < '0' or > '7' ||
            name.Length > 128 || name.Any(character => char.IsControl(character) || char.IsSurrogate(character) || char.GetUnicodeCategory(character) == UnicodeCategory.Format))
        { throw new ArgumentException("InvalidAdapterDescription"); }
        Alias = alias; Name = name; AttachedToDesktop = attachedToDesktop; PrimaryDesktop = primaryDesktop; Mirroring = mirroring;
    }
    public string Alias { get; }
    public string Name { get; }
    public bool AttachedToDesktop { get; }
    public bool PrimaryDesktop { get; }
    public bool Mirroring { get; }
}

public sealed class GpuInventorySnapshot
{
    public const int MaximumAdapters = 8;
    public GpuInventorySnapshot(Guid sessionId, string providerId, long captureStarted, long captureCompleted,
        long timestampFrequency, DateTimeOffset timestampUtc, MeasurementQuality quality, bool isTruncated, IReadOnlyList<GpuAdapterInfo> adapters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId); ArgumentNullException.ThrowIfNull(adapters);
        var count = adapters.Count;
        if (sessionId == Guid.Empty || providerId.Length > 128 || captureStarted < 0 || captureCompleted < captureStarted || timestampFrequency <= 0 ||
            count < 0 || count > MaximumAdapters || quality is not (MeasurementQuality.Measured or MeasurementQuality.Synthetic or MeasurementQuality.Unavailable) ||
            ((quality == MeasurementQuality.Unavailable) != (count == 0)) || (isTruncated && count != MaximumAdapters))
        { throw new ArgumentException("InvalidGpuInventory"); }
        var owned = new GpuAdapterInfo[count];
        for (var index = 0; index < owned.Length; index++) { owned[index] = adapters[index] ?? throw new ArgumentException("InvalidGpuAdapter"); }
        if (owned.Select(item => item.Alias).Distinct(StringComparer.Ordinal).Count() != owned.Length) { throw new ArgumentException("DuplicateGpuAlias"); }
        SessionId = sessionId; ProviderId = providerId; CaptureStarted = captureStarted; CaptureCompleted = captureCompleted;
        TimestampFrequency = timestampFrequency; TimestampUtc = timestampUtc.ToUniversalTime(); Quality = quality;
        IsTruncated = isTruncated; Adapters = Array.AsReadOnly(owned);
    }
    public int SchemaVersion { get; } = 1;
    public string SourceApi { get; } = "EnumDisplayDevicesW";
    public Guid SessionId { get; }
    public string ProviderId { get; }
    public long CaptureStarted { get; }
    public long CaptureCompleted { get; }
    public long TimestampFrequency { get; }
    public DateTimeOffset TimestampUtc { get; }
    public MeasurementQuality Quality { get; }
    public bool IsTruncated { get; }
    public IReadOnlyList<GpuAdapterInfo> Adapters { get; }
}

using Nexalyt.Contracts;

namespace Nexalyt.Desktop;

public sealed class GpuAdapterCard(GpuAdapterInfo adapter, bool synthetic)
{
    public string Name => adapter.Name;
    public string Alias => adapter.Alias;
    public string Activity { get; } = "Unknown - not measured";
    public string Role => adapter.Mirroring ? "Reported mirroring display device" : "Unknown - integrated/discrete role not established";
    public string DesktopAssociation => adapter.AttachedToDesktop ? "Attached to desktop" : "Not attached to desktop";
    public string PrimaryDesktop => adapter.PrimaryDesktop ? "Hosts the primary desktop" : "Not reported as primary desktop";
    public string SensorStatus => synthetic ? "Supplied test inventory, not your hardware. Utilization / VRAM / temperature: N/A."
        : "Startup display inventory only. Utilization / VRAM / temperature: N/A.";
}

// Presentation group only. Equal reported names never establish a physical-device identity.
public sealed class GpuDescriptionGroup
{
    internal GpuDescriptionGroup(GpuAdapterCard[] records)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (records.Length is < 1 or > GpuInventorySnapshot.MaximumAdapters || records[0] is null)
        { throw new ArgumentException("InvalidDisplayDescriptionGroup", nameof(records)); }
        Name = records[0].Name;
        if (records.Any(record => record is null || !string.Equals(record.Name, Name, StringComparison.Ordinal) ||
            record.SensorStatus != records[0].SensorStatus))
        { throw new ArgumentException("DisplayDescriptionGroupMismatch", nameof(records)); }
        Records = Array.AsReadOnly((GpuAdapterCard[])records.Clone());
    }
    public string Name { get; }
    public IReadOnlyList<GpuAdapterCard> Records { get; }
    public int RecordCount => Records.Count;
    public string Activity { get; } = "Unknown - not measured";
    public string SensorStatus => Records[0].SensorStatus;
}

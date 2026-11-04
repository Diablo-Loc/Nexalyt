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

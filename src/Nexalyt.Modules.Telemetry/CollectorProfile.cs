using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

// Finite reviewed source selection, not execution consent. Construction/parsing/composition perform no I/O.
public sealed class CollectorProfile
{
    public const string CpuRamName = "cpu-ram-v1";
    public const string IntelUhdName = "intel-uhd-telemetry-v1";
    public const string IntelUhdProviderId = "Intel.IGCL/v1";
    public static CollectorProfile IntelUhd { get; } = new(IntelUhdName, null);
    private static readonly IReadOnlyList<MetricCapability> IntelUhdCatalog = Array.AsReadOnly<MetricCapability>(
    [
        new("gpu.intel.clock", "MHz", "Intel IGCL", "Intel iGPU"),
        new("gpu.intel.power", "W", "Intel IGCL", "Intel iGPU interval"),
        new("gpu.intel.temperature", "°C", "Intel IGCL", "Intel iGPU"),
    ]);
    public const string CombinedName = "combined-preview-v1";
    public const string PdhDiskName = "combined-pdh-disk-preview-v1";
    public const string PdhGpuDiskName = "combined-pdh-preview-v1";
    public const string PdhMemoryName = "combined-pdh-memory-preview-v1";
    public const string HealthName = "combined-health-preview-v1";
    public const string HardwareName = "combined-hardware-preview-v1";
    public const string SensorsName = "combined-sensors-preview-v1";
    public const string CardsName = "hardware-cards-preview-v1";
    public const string OverviewName = "overview-windows-v1";
    public const string OverviewCpuClockProbeName = "overview-cpu-clock-probe-v1";
    public const string OverviewMappedNvmeProbeName = "overview-mapped-nvme-probe-v1";
    public const string IntegratedOverviewName = "overview-integrated-v1";
    public const string IntegratedOverviewClockName = "overview-integrated-clock-v1";
    public bool IsIntegratedOverview => Name is IntegratedOverviewName or IntegratedOverviewClockName;
    public bool IncludesMappedNvme => Name == OverviewMappedNvmeProbeName || IsIntegratedOverview;
    internal bool IncludesOverviewCounters => IncludesWindowsVolumeHealth || IsIntegratedOverview;
    public bool IncludesDisplayInventory => IsCombined && Name != OverviewMappedNvmeProbeName;
    public bool IncludesCpuClockProbe => Name is OverviewCpuClockProbeName or IntegratedOverviewClockName;
    public const string CardsStorageName = "hardware-cards-storage-v1";
    public const string FullCardsName = "hardware-cards-full-preview-v1";
    internal const string NvidiaEnvironmentVariable = "NEXALYT_COLLECTOR_NVIDIA";
    internal const string NvapiHashEnvironmentVariable = "NEXALYT_COLLECTOR_NVAPI_SHA256";
    public const string NvmeSlotEnvironmentVariable = "NEXALYT_COLLECTOR_NVME_SLOT";
    public const string ProfileEnvironmentVariable = "NEXALYT_COLLECTOR_PROFILE";
    public const string VolumeEnvironmentVariable = "NEXALYT_COLLECTOR_VOLUME";
    private static readonly IReadOnlyList<MetricCapability> CombinedCatalog = Array.AsReadOnly<MetricCapability>(
        [.. WindowsObservationProvider.CpuMemoryPowerCapabilities, .. WindowsObservationProvider.VolumeSpaceCapabilities,
            .. WindowsObservationProvider.PhysicalMemoryDetailsCapabilities]);
    private CollectorProfile(string name, string? volumeRoot, int? nvmeSlot = null) { Name = name; VolumeRoot = volumeRoot; NvmeSlot = nvmeSlot; }
    public static CollectorProfile CpuRam { get; } = new(CpuRamName, null);
    public string Name { get; }
    public string? VolumeRoot { get; }
    public int? NvmeSlot { get; }
    public bool IncludesStorageHealth => IncludesNvmeHealth || IncludesMappedNvme || IncludesWindowsVolumeHealth;
    internal bool IncludesNvmeHealth => Name is HealthName or HardwareName or SensorsName;
    public bool IncludesWindowsVolumeHealth => Name is OverviewName or CardsStorageName or OverviewCpuClockProbeName;
    public bool IncludesNativeGpu => IsIntegratedOverview || Name is SensorsName or CardsName or CardsStorageName or FullCardsName;
    public bool IncludesCardSensors => IsIntegratedOverview || Name is CardsName or CardsStorageName or FullCardsName;
    public bool IncludesEnvironmentSensors => Name == FullCardsName;
    public bool IncludesGpuMemory => Name is HardwareName or PdhMemoryName;
    public bool IsCombined => IncludesMappedNvme || Name is CombinedName or OverviewName or OverviewCpuClockProbeName or PdhDiskName or PdhGpuDiskName or HealthName or HardwareName or PdhMemoryName or SensorsName or CardsName or CardsStorageName or FullCardsName;
    public bool IncludesPerformanceCounters => IsIntegratedOverview || Name is OverviewName or OverviewCpuClockProbeName or PdhDiskName or PdhGpuDiskName or HardwareName or PdhMemoryName or SensorsName or CardsName or CardsStorageName or FullCardsName;
    public bool IncludesGpuPerformanceCounters => Name is PdhGpuDiskName or HardwareName or PdhMemoryName;
    public IReadOnlyList<MetricCapability> Capabilities => Name == IntelUhdName ? IntelUhdCatalog : IsCombined ? CombinedCatalog : WindowsObservationProvider.CpuMemoryCapabilities;

    public static CollectorProfile Parse(string? name, string? volumeRoot, int? nvmeSlot = null)
    {
        var health = name is HealthName or HardwareName or SensorsName;
        if (health ? nvmeSlot is null or < 0 or > 7 : nvmeSlot is not null)
        { throw new ArgumentException("CollectorStorageSelectionInvalid", nameof(nvmeSlot)); }
        if (name == IntelUhdName)
        {
            if (volumeRoot is not null) { throw new ArgumentException("IntelUhdCannotSelectVolume", nameof(volumeRoot)); }
            return IntelUhd;
        }
        if (name is null or CpuRamName)
        {
            if (volumeRoot is not null) { throw new ArgumentException("CpuRamProfileCannotSelectVolume", nameof(volumeRoot)); }
            return CpuRam;
        }
        if (name is not (CombinedName or OverviewName or OverviewCpuClockProbeName or OverviewMappedNvmeProbeName or IntegratedOverviewName or IntegratedOverviewClockName or PdhDiskName or PdhGpuDiskName or HealthName or HardwareName or PdhMemoryName or SensorsName or CardsName or CardsStorageName or FullCardsName) || volumeRoot is null || volumeRoot.Length != 3 || !char.IsAsciiLetter(volumeRoot[0]) ||
            volumeRoot[1] != ':' || volumeRoot[2] != '\\') { throw new ArgumentException("CollectorProfileInvalid"); }
        return new(name, char.ToUpperInvariant(volumeRoot[0]) + volumeRoot[1..], nvmeSlot);
    }

    // Numeric/inventory composition only;reviewed host adds the optional owned PDH reader.
    public WindowsObservationProvider Compose(IWindowsSystemReader system, TimeProvider time, Guid session,
        IVolumeSpaceReader? volume = null, IDisplayAdapterReader? display = null)
        => Compose(system, time, session, volume, display, null);

    internal WindowsObservationProvider Compose(IWindowsSystemReader system, TimeProvider time, Guid session,
        IVolumeSpaceReader? volume, IDisplayAdapterReader? display, WindowsNvmeHealthReader? health)
    {
        if ((IncludesNvmeHealth || IncludesMappedNvme) != (health is not null) ||
            health is not null && (IncludesMappedNvme ? !health.MapsWindowsVolume : health.Alias != "nvme-slot-" + NvmeSlot))
        { throw new ArgumentException("CollectorStorageReaderMismatch"); }
        if (IsCombined != (volume is not null) || IncludesDisplayInventory != (display is not null))
        { throw new ArgumentException("CollectorProfileReaderMismatch"); }
        return new(system, time, session, TimeSpan.FromSeconds(5), includeBattery: IsCombined, includePower: IsCombined,
            volumeReader: volume, gpuReader: display, includeMemoryDetails: IsCombined)
        { NvmeReader = health };
    }
}

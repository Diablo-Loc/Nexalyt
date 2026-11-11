using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

// Finite reviewed source selection, not execution consent. Construction/parsing/composition perform no I/O.
public sealed class CollectorProfile
{
    public const string CpuRamName = "cpu-ram-v1";
    public const string CombinedName = "combined-preview-v1";
    public const string PdhDiskName = "combined-pdh-disk-preview-v1";
    public const string PdhGpuDiskName = "combined-pdh-preview-v1";
    public const string ProfileEnvironmentVariable = "NEXALYT_COLLECTOR_PROFILE";
    public const string VolumeEnvironmentVariable = "NEXALYT_COLLECTOR_VOLUME";
    private static readonly IReadOnlyList<MetricCapability> CombinedCatalog = Array.AsReadOnly<MetricCapability>(
        [.. WindowsObservationProvider.CpuMemoryPowerCapabilities, .. WindowsObservationProvider.VolumeSpaceCapabilities,
            .. WindowsObservationProvider.PhysicalMemoryDetailsCapabilities]);
    private CollectorProfile(string name, string? volumeRoot) { Name = name; VolumeRoot = volumeRoot; }
    public static CollectorProfile CpuRam { get; } = new(CpuRamName, null);
    public string Name { get; }
    public string? VolumeRoot { get; }
    public bool IsCombined => Name is CombinedName or PdhDiskName or PdhGpuDiskName;
    public bool IncludesPerformanceCounters => Name is PdhDiskName or PdhGpuDiskName;
    public bool IncludesGpuPerformanceCounters => Name == PdhGpuDiskName;
    public IReadOnlyList<MetricCapability> Capabilities => IsCombined ? CombinedCatalog : WindowsObservationProvider.CpuMemoryCapabilities;

    public static CollectorProfile Parse(string? name, string? volumeRoot)
    {
        if (name is null or CpuRamName)
        {
            if (volumeRoot is not null) { throw new ArgumentException("CpuRamProfileCannotSelectVolume", nameof(volumeRoot)); }
            return CpuRam;
        }
        if (name is not (CombinedName or PdhDiskName or PdhGpuDiskName) || volumeRoot is null || volumeRoot.Length != 3 || !char.IsAsciiLetter(volumeRoot[0]) ||
            volumeRoot[1] != ':' || volumeRoot[2] != '\\') { throw new ArgumentException("CollectorProfileInvalid"); }
        return new(name, char.ToUpperInvariant(volumeRoot[0]) + volumeRoot[1..]);
    }

    // Numeric/inventory composition only;reviewed host adds the optional owned PDH reader.
    public WindowsObservationProvider Compose(IWindowsSystemReader system, TimeProvider time, Guid session,
        IVolumeSpaceReader? volume = null, IDisplayAdapterReader? display = null)
    {
        if (IsCombined ? volume is null || display is null : volume is not null || display is not null)
        { throw new ArgumentException("CollectorProfileReaderMismatch"); }
        return new(system, time, session, TimeSpan.FromSeconds(5), includeBattery: IsCombined, includePower: IsCombined,
            volumeReader: volume, gpuReader: display, includeMemoryDetails: IsCombined);
    }
}

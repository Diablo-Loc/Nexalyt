using System.Globalization;
using System.Runtime.InteropServices;

namespace Nexalyt.Desktop;

// Startup metadata and local inventory, captured off the UI thread. Sensor state remains separate.
public sealed class SystemOverview
{
    private SystemOverview(DateTimeOffset? capturedAtUtc, WindowsOverviewInventory? inventory, params SystemOverviewEntry[] entries)
    {
        CapturedAtUtc = capturedAtUtc?.ToUniversalTime();
        Entries = Array.AsReadOnly(entries);
        PlatformEntries = Array.AsReadOnly(entries[..2]);
        WindowsSummary = inventory?.Windows is { } windows && entries[1].Value != "N/A"
            ? $"{windows} · {entries[1].Value.ToLowerInvariant()}" : inventory?.Windows ?? FormatWindows(entries[0].Value, entries[1].Value);
        Baseboard = inventory?.Firmware.Baseboard;
        CpuInventory = inventory?.Cpu;
        GpuInventory = inventory?.Gpu;
        GpuInventoryDetails = inventory?.GpuDetails;
        RamInventory = inventory?.Ram;
        VolumeInventory = inventory?.Volume;
        ProcessorModel = inventory?.CpuModel;
        PhysicalCores = inventory?.Firmware.Cores;
        LogicalThreads = inventory?.Firmware.Threads;
        MemoryBytes = inventory?.Firmware.Bytes;
        MemoryType = inventory?.Firmware.MemoryType;
        ProcessorTopology = inventory?.CpuTopology;
        ProcessorBootClockMHz = inventory?.Firmware.BootClockMHz;
        MemorySpeedMtPerSecond = inventory?.Firmware.Speed;
        MemoryDeviceCount = inventory?.Firmware.MemoryDeviceCount ?? 0;
        DisplayAdapterNames = inventory?.Adapters ?? Array.Empty<string>();
        InstalledMemory = inventory?.InstalledMemory is { } installed ? $"{installed} lắp đặt" : null;
        MemoryConfiguration = inventory?.MemoryConfiguration;
        VolumeFileSystem = inventory?.SystemVolume?.FileSystem;
        VolumeFreeCapacity = inventory?.SystemVolume?.FreeCapacity;
    }

    public DateTimeOffset? CapturedAtUtc { get; }
    public IReadOnlyList<SystemOverviewEntry> Entries { get; }
    public IReadOnlyList<SystemOverviewEntry> PlatformEntries { get; }
    public string WindowsSummary { get; }
    internal string? Baseboard { get; }
    public string? CpuInventory { get; }
    public string? GpuInventory { get; }
    public string? GpuInventoryDetails { get; }
    public string? RamInventory { get; }
    public string? VolumeInventory { get; }
    public string? ProcessorModel { get; }
    internal int? PhysicalCores { get; }
    internal int? LogicalThreads { get; }
    internal long? MemoryBytes { get; }
    internal string? MemoryType { get; }
    public string? ProcessorTopology { get; }
    internal ushort? ProcessorBootClockMHz { get; }
    internal uint? MemorySpeedMtPerSecond { get; }
    internal int MemoryDeviceCount { get; }
    internal IReadOnlyList<string> DisplayAdapterNames { get; }
    public string? InstalledMemory { get; }
    public string? MemoryConfiguration { get; }
    public string? VolumeFileSystem { get; }
    public string? VolumeFreeCapacity { get; }
    public string Notice { get; } = "Startup metadata only; not a compatibility or Windows support verdict. CPU availability is the runtime's process budget, not physical cores or total machine CPU count. Startup inventory is a snapshot. Adapter names do not imply activity or VRAM. System volume capacity is logical; physical model, type and health require a verified device mapping.";
    internal static SystemOverview Unavailable { get; } = Read(() => null, () => null, () => null, () => null, () => 0, null);

    internal static SystemOverview Capture() => CaptureRuntime(WindowsOverviewInventory.Capture());

    internal static SystemOverview CaptureRuntime(WindowsOverviewInventory? inventory = null) => Read(
        () => RuntimeInformation.OSDescription,
        () => RuntimeInformation.OSArchitecture.ToString(),
        () => RuntimeInformation.ProcessArchitecture.ToString(),
        () => RuntimeInformation.FrameworkDescription,
        () => Environment.ProcessorCount,
        DateTimeOffset.UtcNow, inventory);

    private static string FormatWindows(string description, string architecture)
    {
        const string prefix = "Microsoft Windows ";
        if (description.StartsWith(prefix, StringComparison.Ordinal) &&
            Version.TryParse(description.AsSpan(prefix.Length), out var version) && version.Build >= 0)
        {
            description = "Build " + version.Build.ToString(CultureInfo.InvariantCulture);
        }

        if (architecture == "N/A") { return description; }
        var platform = architecture.ToLowerInvariant();
        return description == "N/A" ? platform : $"{description} · {platform}";
    }

    // Supplied getters exercise partial failure without querying a test machine or adding a provider framework.
    internal static SystemOverview Read(Func<string?> operatingSystem, Func<string?> osArchitecture,
        Func<string?> processArchitecture, Func<string?> runtime, Func<int> processors, DateTimeOffset? capturedAtUtc, WindowsOverviewInventory? inventory = null)
    {
        return new(capturedAtUtc, inventory,
            Text("Operating system", operatingSystem, "RuntimeInformation.OSDescription", "Opaque display text; do not parse for feature or support decisions."),
            Text("OS architecture", osArchitecture, "RuntimeInformation.OSArchitecture", "Runtime-reported underlying OS architecture; not device enumeration."),
            Text("App architecture", processArchitecture, "RuntimeInformation.ProcessArchitecture", "Architecture of this Nexalyt process."),
            Text(".NET runtime", runtime, "RuntimeInformation.FrameworkDescription", "Runtime hosting this Nexalyt process."),
            Text("CPU availability to Nexalyt", () => { var count = processors(); return count > 0 ? count.ToString(CultureInfo.InvariantCulture) : null; },
                "Environment.ProcessorCount", "Logical processor budget fixed at runtime startup; affinity and CPU quotas can reduce it. Not a live topology sensor."));
    }

    private static SystemOverviewEntry Text(string label, Func<string?> read, string source, string scope)
    {
        string? value;
        try { value = read(); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return new(label, "N/A", "Unavailable", source, scope); // No raw exceptions or identifiers in fallback.
        }
        if (string.IsNullOrWhiteSpace(value) || value.Length > 256 ||
            value.Any(character => char.IsControl(character) || char.IsSurrogate(character) || char.GetUnicodeCategory(character) == UnicodeCategory.Format))
        {
            return new(label, "N/A", "Unavailable", source, scope);
        }
        return new(label, value.Trim(), "Reported", source, scope);
    }
}

public sealed record SystemOverviewEntry(string Label, string Value, string Status, string Source, string Scope);

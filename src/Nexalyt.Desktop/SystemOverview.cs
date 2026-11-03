using System.Globalization;
using System.Runtime.InteropServices;

namespace Nexalyt.Desktop;

// Runtime metadata, not a sensor provider or a hardware inventory. Captured once by App off the UI thread.
public sealed class SystemOverview
{
    private SystemOverview(DateTimeOffset? capturedAtUtc, params SystemOverviewEntry[] entries)
    {
        CapturedAtUtc = capturedAtUtc?.ToUniversalTime();
        Entries = Array.AsReadOnly(entries);
        PlatformEntries = Array.AsReadOnly(entries[..2]);
    }

    public DateTimeOffset? CapturedAtUtc { get; }
    public IReadOnlyList<SystemOverviewEntry> Entries { get; }
    public IReadOnlyList<SystemOverviewEntry> PlatformEntries { get; }
    public string Notice { get; } = "Startup metadata only; not a compatibility or Windows support verdict. CPU availability is the runtime's process budget, not physical cores or total machine CPU count. Hardware model, GPU/VRAM, SSD and additional sensors are not yet queried.";
    internal static SystemOverview Unavailable { get; } = Read(() => null, () => null, () => null, () => null, () => 0, null);

    internal static SystemOverview Capture() => Read(
        () => RuntimeInformation.OSDescription,
        () => RuntimeInformation.OSArchitecture.ToString(),
        () => RuntimeInformation.ProcessArchitecture.ToString(),
        () => RuntimeInformation.FrameworkDescription,
        () => Environment.ProcessorCount,
        DateTimeOffset.UtcNow);

    // Supplied getters exercise partial failure without querying a test machine or adding a provider framework.
    internal static SystemOverview Read(Func<string?> operatingSystem, Func<string?> osArchitecture,
        Func<string?> processArchitecture, Func<string?> runtime, Func<int> processors, DateTimeOffset? capturedAtUtc)
    {
        return new(capturedAtUtc,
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

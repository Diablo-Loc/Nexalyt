using System.IO;
using System.Text.Json;
namespace Nexalyt.Desktop;

internal sealed record ProductPreferences
{
    // A rollback may open settings written by a newer build of the same schema.
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalSettings { get; init; }
    public int Version { get; init; } = 1;
    public string Language { get; init; } = "vi";
    public string Performance { get; init; } = "standard";
    public int CustomUiSeconds { get; init; } = 2;
    public bool CompactNavigation { get; init; }
    public bool MinimizeOnClose { get; init; }
    public bool ConfirmUnsaved { get; init; } = true;
    public bool RememberWindow { get; init; } = true;
    public bool StartLiveAutomatically { get; init; } = true;
    public bool CheckUpdatesAutomatically { get; init; } = true;
    public DateTimeOffset? LastUpdateAttemptUtc { get; init; }
    public double Width { get; init; } = 1400;
    public double Height { get; init; } = 900;
    public int RecordingMinutes { get; init; } = 5;
    public int RecordingSeconds { get; init; }
    public bool SessionDiagnostics { get; init; }
    public bool BenchmarkGpuTiming { get; init; } = true;
    public string? BenchmarkDirectory { get; init; }
    public int UiSeconds => Performance == "economy" ? 3 : Performance == "custom" ? CustomUiSeconds : 1;
    internal bool Valid => Version == 1 && Language is "vi" or "en" && Performance is "standard" or "economy" or "custom" &&
        CustomUiSeconds is >= 1 and <= 5 && double.IsFinite(Width) && Width is >= 640 and <= 10000 &&
        double.IsFinite(Height) && Height is >= 480 and <= 10000 && RecordingMinutes is 1 or 3 or 5 &&
        RecordingSeconds is 0 or 2 or 5 && (BenchmarkDirectory is null || BenchmarkDirectory.Length <= 1024 &&
        Path.IsPathFullyQualified(BenchmarkDirectory) && !BenchmarkDirectory.Any(char.IsControl));
}
internal static class AppPreferences
{
    internal static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexalyt.Preferences");
    internal static ProductPreferences Current { get; private set; } = new();
    internal static event Action? Changed;
    internal static void Load() { Current = Read(DirectoryPath); }
    internal static ProductPreferences Read(string directory)
    {
        try
        {
            var path = Path.Combine(directory, "product-v1.json"); LiveChartPreferences.RejectRedirectedPath(path);
            using var file = File.OpenRead(path);
            if (file.Length is < 2 or > 8192) { return new(); }
            return JsonSerializer.Deserialize<ProductPreferences>(file) is { Valid: true } value ? value : new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { return new(); }
    }
    internal static void Save(ProductPreferences value, bool notify = true)
    {
        Write(DirectoryPath, value); Current = value; if (notify) { Changed?.Invoke(); }
    }
    internal static void Write(string directory, ProductPreferences value)
    {
        if (!value.Valid) { throw new ArgumentException("PreferencesInvalid", nameof(value)); }
        LiveChartPreferences.RejectRedirectedPath(directory); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "product-v1.json"); LiveChartPreferences.RejectRedirectedPath(path);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value);
        if (bytes.Length > 8192) { throw new IOException("PreferencesTooLarge"); }
        var pending = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        { file.Write(bytes); file.Flush(true); }
        // Same-directory replace, no modification of benchmarks, recovery journals or Gemini secrets.
        LiveChartPreferences.RejectRedirectedPath(path); File.Move(pending, path, true);
    }
}

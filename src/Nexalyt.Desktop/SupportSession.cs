using System.IO;
using System.Text.Json;
namespace Nexalyt.Desktop;
internal sealed record SupportEvent(DateTimeOffset Utc, string Code);
internal sealed record SupportState(int Schema, string State, SupportEvent[] Events);

// One small account-local session marker. Existing maintenance history remains the sole action/recovery journal.
internal sealed class SupportSession : IDisposable
{
    internal static SupportSession? Current { get; private set; }
    private FileStream? _marker;
    private string? _statePath;
    private readonly List<SupportEvent> _events = [];
    private readonly object _gate = new();
    private bool _faulted;
    internal bool PreviousInterrupted { get; private set; }
    internal bool Available => _marker is not null;
    internal IReadOnlyList<SupportEvent> Events { get { lock (_gate) { return _events.ToArray(); } } }
    internal static void StartProduct() => Current = Start(AppPreferences.DirectoryPath);
    internal static SupportSession Start(string directory)
    {
        var result = new SupportSession();
        try
        {
            LiveChartPreferences.RejectRedirectedPath(directory); Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "support-session-v1.json"); LiveChartPreferences.RejectRedirectedPath(path);
            // The held writer lease prevents a parallel live instance from being called a previous crash.
            result._statePath = path;
            var leasePath = Path.Combine(directory, "support-session-v1.lock"); LiveChartPreferences.RejectRedirectedPath(leasePath);
            result._marker = new FileStream(leasePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            using var previousFile = File.Exists(path) ? File.OpenRead(path) : null;
            if (previousFile?.Length is > 0 and <= 16384)
            {
                try
                {
                    var old = JsonSerializer.Deserialize<SupportState>(previousFile);
                    result.PreviousInterrupted = old is { Schema: 1, State: "running" or "fault" };
                    if (old?.Events is { Length: <= 32 } previous)
                    { result._events.AddRange(previous.Where(e => e is not null && Allowed(e.Code)).TakeLast(16)); }
                }
                catch (JsonException) { /* Invalid marker is unknown, not proof of a crash. */ }
            }
            previousFile?.Dispose();
            result.Record("opened");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        { result._marker?.Dispose(); result._marker = null; }
        return result;
    }
    internal void Record(string code)
    {
        if (!Allowed(code)) { return; }
        lock (_gate)
        {
            if (_marker is null) { return; }
            _faulted |= code == "unhandled";
            _events.Add(new(DateTimeOffset.UtcNow, code)); while (_events.Count > 32) { _events.RemoveAt(0); }
            try
            {
                var pending = Path.Combine(Path.GetDirectoryName(_statePath!)!, Guid.NewGuid().ToString("N") + ".tmp");
                using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { JsonSerializer.Serialize(stream, new SupportState(1, _faulted ? "fault" : code == "closed" ? "closed" : "running", _events.ToArray())); stream.Flush(true); }
                LiveChartPreferences.RejectRedirectedPath(_statePath!); File.Move(pending, _statePath!, true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { _marker.Dispose(); _marker = null; }
        }
    }
    private static bool Allowed(string? code) => code is "opened" or "closed" or "unhandled" or "background-error" or "live-interrupted" or "close-pending";
    public void Dispose() { lock (_gate) { _marker?.Dispose(); _marker = null; } }
}

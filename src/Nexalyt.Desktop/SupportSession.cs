using System.IO;
using System.Text.Json;
namespace Nexalyt.Desktop;
internal sealed record SupportEvent(DateTimeOffset Utc, string Code);
internal sealed record SupportState(int Schema, string State, SupportEvent[] Events)
{
    public SupportIncident[]? Incidents { get; init; }
    public SupportDelivery[]? Deliveries { get; init; }
    public DateTimeOffset[]? Attempts { get; init; }
    public DateTimeOffset? RetryAfterUtc { get; init; }
}

// Same account-local marker; maintenance history remains the sole task/recovery journal.
internal sealed class SupportSession : IDisposable
{
    internal static SupportSession? Current { get; private set; }
    internal event Action? IncidentCaptured;
    private FileStream? _marker;
    private string? _statePath;
    private readonly List<SupportEvent> _events = [];
    private readonly List<SupportIncident> _incidents = [];
    private readonly List<SupportDelivery> _deliveries = [];
    private readonly List<DateTimeOffset> _attempts = [];
    private DateTimeOffset? _retryAfter;
    private readonly object _gate = new();
    private bool _faulted;
    internal bool PreviousInterrupted { get; private set; }
    internal bool Available => _marker is not null;
    internal IReadOnlyList<SupportEvent> Events { get { lock (_gate) { return _events.ToArray(); } } }
    internal IReadOnlyList<SupportIncident> Incidents { get { lock (_gate) { return _incidents.ToArray(); } } }
    internal static void StartProduct() => Current = Start(AppPreferences.DirectoryPath);
    internal static SupportSession Start(string directory)
    {
        var result = new SupportSession();
        try
        {
            LiveChartPreferences.RejectRedirectedPath(directory); Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "support-session-v1.json"); LiveChartPreferences.RejectRedirectedPath(path);
            result._statePath = path;
            var leasePath = Path.Combine(directory, "support-session-v1.lock"); LiveChartPreferences.RejectRedirectedPath(leasePath);
            result._marker = new FileStream(leasePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            using var previousFile = File.Exists(path) ? File.OpenRead(path) : null;
            if (previousFile?.Length is > 0 and <= 65536)
            {
                try
                {
                    var old = JsonSerializer.Deserialize<SupportState>(previousFile);
                    result.PreviousInterrupted = old is { Schema: 1 or 2, State: "running" or "fault" };
                    if (old is { Schema: 1 or 2 })
                    {
                        if (old.Events is { Length: <= 32 } previous)
                        { result._events.AddRange(previous.Where(e => e is not null && Allowed(e.Code)).TakeLast(16)); }
                        if (old.Incidents is { Length: <= 8 } incidents)
                        { result._incidents.AddRange(incidents.Where(i => i is not null && i.Valid).DistinctBy(i => i.Id)); }
                        if (old.Deliveries is { Length: <= 32 } deliveries)
                        { result._deliveries.AddRange(deliveries.Where(d => d is not null && d.Valid).DistinctBy(d => d.Key)); }
                        if (old.Attempts is { Length: <= 5 }) { result._attempts.AddRange(old.Attempts); }
                        result._retryAfter = old.RetryAfterUtc;
                    }
                }
                catch (JsonException) { /* Invalid marker is unknown, not proof of a crash. */ }
            }
            previousFile?.Dispose();
            if (result.PreviousInterrupted && !result._incidents.Any(i => i.Category == "app-crash" && i.Disposition != "sent"))
            { result.AddIncident(SupportIncident.Create("previous-interrupted", null, DateTimeOffset.UtcNow)); }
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
            Persist(code == "closed" ? "closed" : "running");
        }
    }
    internal void Capture(string category, Exception? error = null)
    {
        if (error is OperationCanceledException || error is AggregateException aggregate && aggregate.InnerExceptions.All(e => e is OperationCanceledException)) { return; }
        try
        {
            lock (_gate)
            {
                if (_marker is null) { return; }
                _faulted |= category == "app-crash";
                AddIncident(SupportIncident.Create(category, error, DateTimeOffset.UtcNow));
                Persist("running");
            }
            IncidentCaptured?.Invoke();
        }
        catch (Exception failure) when (failure is not OutOfMemoryException and not StackOverflowException)
        { /* Reporting never throws into the product's failure path. */ }
    }
    private void AddIncident(SupportIncident value)
    {
        var index = _incidents.FindIndex(i => i.Fingerprint == value.Fingerprint);
        if (index >= 0)
        {
            var old = _incidents[index];
            _incidents[index] = old.Disposition == "sent" ? value : old with { Count = Math.Min(65535, old.Count + 1), LastUtc = value.LastUtc };
        }
        else { if (_incidents.Count == 8) { _incidents.RemoveAt(0); } _incidents.Add(value); }
    }
    internal SupportIncident? PendingIncident(DateTimeOffset now)
    {
        lock (_gate) { return _incidents.LastOrDefault(i => i.Disposition is "pending" or "deferred" && (i.RemindUtc is null || i.RemindUtc <= now)); }
    }
    internal void SetDisposition(string id, string disposition)
    {
        if (disposition is not ("review" or "declined" or "deferred" or "sent")) { return; }
        lock (_gate)
        {
            var index = _incidents.FindIndex(i => i.Id == id); if (index < 0) { return; }
            _incidents[index] = _incidents[index] with { Disposition = disposition,
                RemindUtc = disposition == "deferred" ? DateTimeOffset.UtcNow.AddDays(1) : null };
            Persist("running");
        }
    }
    internal SupportDelivery? Delivery(string key)
    { lock (_gate) { return _deliveries.FirstOrDefault(d => d.Key == key); } }
    internal string Reserve(string key, string reportId, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (_marker is null) { return "StorageUnavailable"; }
            if (_deliveries.Any(d => d.Key == key && d.State == "accepted")) { return "AlreadyAccepted"; }
            _attempts.RemoveAll(at => now - at >= TimeSpan.FromDays(1));
            if (_attempts.Count >= 5 || _retryAfter > now || _attempts.Any(at => now - at < TimeSpan.FromSeconds(60))) { return "RateLimited"; }
            var delivery = new SupportDelivery(key, reportId, "sending", now);
            if (!delivery.Valid) { return "Invalid"; }
            _attempts.Add(now); _deliveries.RemoveAll(d => d.Key == key);
            if (_deliveries.Count == 32) { _deliveries.RemoveAt(0); }
            _deliveries.Add(delivery);
            return Persist("running") ? "Reserved" : "StorageUnavailable";
        }
    }
    internal bool Complete(string key, string reportId, string state, DateTimeOffset now, TimeSpan? retry = null)
    {
        lock (_gate)
        {
            var index = _deliveries.FindIndex(d => d.Key == key && d.ReportId == reportId);
            var value = new SupportDelivery(key, reportId, state, now);
            if (index < 0 || !value.Valid) { return false; }
            _deliveries[index] = value;
            if (retry is { } delay) { _retryAfter = now + TimeSpan.FromSeconds(Math.Clamp(delay.TotalSeconds, 60, 86400)); }
            return Persist("running");
        }
    }
    private bool Persist(string state)
    {
        if (_marker is null) { return false; }
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new SupportState(2, _faulted ? "fault" : state, _events.ToArray())
            { Incidents = _incidents.ToArray(), Deliveries = _deliveries.ToArray(), Attempts = _attempts.ToArray(), RetryAfterUtc = _retryAfter });
            if (bytes.Length > 65536) { return false; }
            var pending = Path.Combine(Path.GetDirectoryName(_statePath!)!, Guid.NewGuid().ToString("N") + ".tmp");
            using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(true); }
            LiveChartPreferences.RejectRedirectedPath(_statePath!); File.Move(pending, _statePath!, true); return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { _marker.Dispose(); _marker = null; return false; }
    }
    private static bool Allowed(string? code) => code is "opened" or "closed" or "unhandled" or "background-error" or "live-interrupted" or "close-pending";
    public void Dispose() { lock (_gate) { _marker?.Dispose(); _marker = null; } }
}

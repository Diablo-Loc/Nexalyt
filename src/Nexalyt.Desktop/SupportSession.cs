using System.IO;
using System.Text.Json;
namespace Nexalyt.Desktop;
internal sealed record SupportEvent(DateTimeOffset Utc, string Code);
internal sealed record SupportState(int Schema, string State, SupportEvent[] Events)
{
    public string? SessionVersion { get; init; }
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
    private bool _faulted, _closed;
    internal bool PreviousInterrupted { get; private set; }
    internal bool Available => _marker is not null;
    internal IReadOnlyList<SupportEvent> Events { get { lock (_gate) { return _events.ToArray(); } } }
    internal IReadOnlyList<SupportDelivery> Deliveries { get { lock (_gate) { return _deliveries.ToArray(); } } }
    internal IReadOnlyList<SupportIncident> Incidents { get { lock (_gate) { return _incidents.ToArray(); } } }
    internal string? StorageStatus { get; private set; }
    internal static async Task StartProductAsync() => Current = await OpenWithRetryAsync(AppPreferences.DirectoryPath);

    internal static async Task<SupportSession> OpenWithRetryAsync(string directory)
    {
        // A previous process or scanner can still hold the lease during a quick relaunch.
        // Never retry a malformed journal, a denied path or a write with uncertain outcome.
        for (var attempt = 0; ; attempt++)
        {
            var session = await Task.Run(() => Start(directory)).ConfigureAwait(false);
            if (session.StorageStatus != "Busy" || attempt >= 3) { return session; }
            session.Dispose();
            await Task.Delay(80 << attempt).ConfigureAwait(false);
        }
    }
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
            SupportState? old = null;
            if (previousFile is not null)
            {
                if (previousFile.Length is < 2 or > 65536) { throw new InvalidDataException("SupportJournalInvalid"); }
                old = JsonSerializer.Deserialize<SupportState>(previousFile);
                // Never erase receipts, quotas or crash evidence by resetting an
                // unreadable/newer/conflicting journal to an empty session.
                if (!Valid(old)) { throw new InvalidDataException("SupportJournalInvalid"); }
                result.PreviousInterrupted = old is { State: "running" or "fault" };
                if (old is not null)
                {
                    result._events.AddRange(old.Events.TakeLast(16));
                    if (old.Incidents is { } incidents) { result._incidents.AddRange(incidents); }
                    if (old.Deliveries is { } deliveries) { result._deliveries.AddRange(deliveries); }
                    if (old.Attempts is { } attempts) { result._attempts.AddRange(attempts); }
                    result._retryAfter = old.RetryAfterUtc;
                }
            }
            previousFile?.Dispose();
            if (result.PreviousInterrupted && !result._incidents.Any(i => i.Category == "app-crash" && i.Disposition != "sent" && i.CanPrompt(SupportSourceState.Current)))
            {
                // The new process can detect an absent close, not observe the previous process's sensors.
                result.AddIncident(SupportIncident.Create("previous-interrupted", null, DateTimeOffset.UtcNow, old));
            }
            result.Record("opened");
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or JsonException or System.Security.SecurityException)
        {
            result.StorageStatus = error switch
            {
                IOException io when (io.HResult & 65535) is 32 or 33 => "Busy",
                InvalidDataException or JsonException => "InvalidData",
                UnauthorizedAccessException => "AccessDenied",
                _ => "OpenFailed",
            };
            result._marker?.Dispose(); result._marker = null;
        }
        return result;
    }
    internal void Record(string code)
    {
        if (!Allowed(code)) { return; }
        lock (_gate)
        {
            if (_marker is null) { return; }
            if (code == "closed" && _closed) { return; }
            _closed |= code == "closed";
            _faulted |= code == "unhandled";
            _events.Add(new(DateTimeOffset.UtcNow, code)); while (_events.Count > 32) { _events.RemoveAt(0); }
            Persist();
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
                Persist();
            }
            IncidentCaptured?.Invoke();
        }
        catch (Exception failure) when (failure is not OutOfMemoryException and not StackOverflowException)
        { /* Reporting never throws into the product's failure path. */ }
    }
    private void AddIncident(SupportIncident value)
    {
        // A persisted fingerprint must never cause a current failure to inherit a legacy
        // version or its reminder policy, even if the old record is inconsistent.
        var index = _incidents.FindIndex(i => i.Fingerprint == value.Fingerprint &&
            i.Version == value.Version && i.Category == value.Category);
        if (index >= 0)
        {
            var old = _incidents[index];
            _incidents[index] = old.Disposition == "sent" ? value : old with
            {
                Count = Math.Min(65535, old.Count + 1), LastUtc = value.LastUtc,
                // This snapshot is from this same classified failure at LastUtc, never a later healthy session.
                SourcesAtFailure = value.Category == "startup-error" ? value.SourcesAtFailure : old.SourcesAtFailure,
            };
        }
        else
        {
            if (_incidents.Count == 8)
            {
                var marker = _incidents.FindIndex(i => i.Category == "previous-interrupted" && !i.PreviousFault);
                if (marker < 0 && value.Category == "previous-interrupted" && !value.PreviousFault) { return; }
                _incidents.RemoveAt(Math.Max(0, marker));
            }
            _incidents.Add(value);
        }
    }
    // Recoverable interruptions stay in Support, even when newer than a real crash.
    internal SupportIncident? FatalPrompt(DateTimeOffset now)
    {
        lock (_gate)
        {
            return _incidents.LastOrDefault(i => i.Version == ReleaseDistribution.CurrentVersion &&
                (i.Category == "app-crash" || i.Category == "previous-interrupted" && i.PreviousFault &&
                    i.PreviousVersion == ReleaseDistribution.CurrentVersion) &&
                i.Disposition is "pending" or "deferred" && (i.RemindUtc is null || i.RemindUtc <= now) &&
                i.CanPrompt(SupportSourceState.Current));
        }
    }

    internal SupportIncident? PendingIncident(DateTimeOffset now, IReadOnlySet<string>? shown = null, bool automatic = false)
    {
        lock (_gate) { return _incidents.LastOrDefault(i => i.Disposition is "pending" or "deferred" &&
            (!automatic || i.Category != "previous-interrupted" || i.PreviousFault) &&
            (i.RemindUtc is null || i.RemindUtc <= now) && shown?.Contains(i.Id) != true && i.CanPrompt(SupportSourceState.Current)); }
    }
    internal void SetDisposition(string id, string disposition)
    {
        if (disposition is not ("review" or "declined" or "deferred" or "sent")) { return; }
        lock (_gate)
        {
            var index = _incidents.FindIndex(i => i.Id == id); if (index < 0) { return; }
            _incidents[index] = _incidents[index] with { Disposition = disposition,
                RemindUtc = disposition == "deferred" ? DateTimeOffset.UtcNow.AddDays(1) : null };
            Persist();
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
            return Persist() ? "Reserved" : "StorageUnavailable";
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
            return Persist();
        }
    }
    private bool Persist()
    {
        if (_marker is null) { return false; }
        try
        {
            // Late delivery receipts and reminder changes must not reopen a closed session.
            var state = _faulted ? "fault" : _closed ? "closed" : "running";
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new SupportState(2, state, _events.ToArray())
            { SessionVersion = ReleaseDistribution.CurrentVersion, Incidents = _incidents.ToArray(), Deliveries = _deliveries.ToArray(), Attempts = _attempts.ToArray(), RetryAfterUtc = _retryAfter });
            if (bytes.Length > 65536) { StorageStatus = "SizeLimit"; return false; }
            var pending = Path.Combine(Path.GetDirectoryName(_statePath!)!, Guid.NewGuid().ToString("N") + ".tmp");
            using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(true); }
            LiveChartPreferences.RejectRedirectedPath(_statePath!); File.Move(pending, _statePath!, true);
            using var check = new FileStream(_statePath!, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (check.Length != bytes.Length) { throw new InvalidDataException("SupportJournalVerificationFailed"); }
            var verified = new byte[bytes.Length]; check.ReadExactly(verified);
            if (!verified.AsSpan().SequenceEqual(bytes)) { throw new InvalidDataException("SupportJournalVerificationFailed"); }
            StorageStatus = null;
            return true;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            StorageStatus = error is UnauthorizedAccessException ? "AccessDenied" : "WriteFailed";
            _marker.Dispose(); _marker = null; return false;
        }
    }
    private static bool Valid(SupportState? state) => state is { Schema: 1 or 2, State: "running" or "closed" or "fault", Events.Length: <= 32 } &&
        state.Events.All(e => e is not null && Allowed(e.Code)) &&
        (state.Incidents is null || state.Incidents.Length <= 8 && state.Incidents.All(i => i is not null && i.Valid) && state.Incidents.Select(i => i.Id).Distinct().Count() == state.Incidents.Length) &&
        (state.Deliveries is null || state.Deliveries.Length <= 32 && state.Deliveries.All(d => d is not null && d.Valid) && state.Deliveries.Select(d => d.Key).Distinct().Count() == state.Deliveries.Length) &&
        (state.Attempts is null || state.Attempts.Length <= 5);
    private static bool Allowed(string? code) => code is "opened" or "closed" or "unhandled" or "background-error" or "live-interrupted" or "close-pending";
    public void Dispose() { lock (_gate) { _marker?.Dispose(); _marker = null; } }
}

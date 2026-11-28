using System.Globalization;
using System.Reflection;
using System.Text;

namespace Nexalyt.Desktop;

internal enum DiagnosticEvent { Enabled, Context, WindowLoaded, LiveStarting, WorkerObserved, Fault, SafetyStop, Stopping, Stopped, ShutdownRequested, WindowClosed }

// UI-affine, opt-in RAM diagnostics. No I/O, sampling task or arbitrary exception strings.
internal sealed class DiagnosticBuffer(TimeProvider time)
{
    internal const int MaximumEntries = 32;
    internal const int MaximumReportBytes = 16 * 1024;
    private readonly Queue<(long At, string Text)> _entries = new(MaximumEntries);
    private long _origin, _last, _frequency;
    private long? _lastResource;
    private bool _workerObserved;
    private int _evicted;
    internal bool Enabled { get; private set; }
    internal int Count => _entries.Count;
    internal string Report { get; private set; } = "Diagnostics off. No events collected. No file or network output.";

    internal void SetEnabled(bool enabled, DashboardState state = DashboardState.Idle)
    {
        _entries.Clear(); _lastResource = null; _workerObserved = false; _evicted = 0; Enabled = enabled;
        if (!enabled) { Report = "Diagnostics off. Collected RAM diagnostics cleared; copied text is outside app ownership."; return; }
        _origin = _last = time.GetTimestamp(); _frequency = time.TimestampFrequency;
        Add(DiagnosticEvent.Enabled, state);
    }
    internal bool Add(DiagnosticEvent kind, DashboardState state, string? reason = null, bool? cleanupPending = null, int? exitCode = null,
        (string Stage, string Cause, double ElapsedMilliseconds, int? NativeErrorCode)? failure = null)
    {
        if (!Enabled) { return false; }
        var now = Clock();
        var text = $"{kind}; state={state}; reason={Reason(reason)}; cleanupPending={Optional(cleanupPending)}; workerExit={Optional(exitCode)}";
        var detail = DescribeReadFailure(failure);
        if (detail.Length != 0) { text += "; " + detail; }
        Append(now, text); return true;
    }
    // Shared bounded formatting for the existing retained failure;does not enable/log/sample anything.
    internal static string DescribeReadFailure((string Stage, string Cause, double ElapsedMilliseconds, int? NativeErrorCode)? failure)
    {
        if (failure is not { } item) { return string.Empty; }
        var stage = item.Stage is "ArtifactVerification" or "ProcessStart" or "StartupHandshake" or "RequestExchange" or "ReplyValidation" ? item.Stage : "Unknown";
        var cause = item.Cause is "Cancelled" or "DeadlineExceeded" or "ProtocolOrArtifactRejected" or "ProcessStartFailed" or "IoFailure" or "ReadFailed" ? item.Cause : "Unknown";
        return $"readStage={stage}; cause={cause}; readMs={Number(item.ElapsedMilliseconds)}; nativeError={Optional(item.NativeErrorCode)}";
    }
    internal bool Resources(DevelopmentLab.ResourcePoint point)
    {
        if (!Enabled) { return false; }
        var now = Clock();
        if (_lastResource is { } last && (now - (double)last) / _frequency < 30) { return false; }
        _lastResource = now;
        if (!_workerObserved && point.Worker is not null) { _workerObserved = true; Append(now, "WorkerObserved; one owned process snapshot available"); }
        var ui = point.Ui;
        Append(now, $"Resources; elapsedSec={Number(point.ElapsedMs / 1000)}; intervalCpuPct={Number(point.EffectiveCapacityCpuPercent)}; observedCpuLowerBoundPct={Number(point.ObservedCapacityCpuPercent)}; cpuPartial={point.CpuCoveragePartial}; uiCpuMs={Number(ui.CpuMs)}; workerCpuMs={Number(point.Worker?.CpuMs)}" +
            $"; uiPrivateMiB={Number(ui.PrivateBytes / 1048576d)}; uiResidentMiB={Number(ui.WorkingSet / 1048576d)}; workerPrivateMiB={Number(point.Worker?.PrivateBytes / 1048576d)}; workerResidentMiB={Number(point.Worker?.WorkingSet / 1048576d)}" +
            $"; heapBytes={Optional(ui.ManagedHeapBytes)}; allocatedBytes={Optional(ui.AllocatedBytes)}; gc0={Optional(ui.Gen0)}; gc1={Optional(ui.Gen1)}; gc2={Optional(ui.Gen2)}; handles={ui.Handles}; workerHandles={Optional(point.Worker?.Handles)}; dispatchMs={Number(point.UiDispatchDelayMs)}");
        return true;
    }
    internal bool Expire()
    {
        if (!Enabled) { return false; }
        var before = Report; var now = Clock(); var count = _entries.Count; Trim(now);
        if (_entries.Count != count) { Rebuild(); }
        return !ReferenceEquals(before, Report);
    }
    private long Clock()
    {
        var now = time.GetTimestamp(); var frequency = time.TimestampFrequency;
        if (frequency <= 0 || now < _last || frequency != _frequency)
        {
            _entries.Clear(); _lastResource = null; _workerObserved = false; _origin = now; _frequency = frequency > 0 ? frequency : 1;
            _entries.Enqueue((now, "0s ClockChanged; earlier diagnostic timing discarded")); Rebuild();
        }
        _last = now; return now;
    }
    private void Append(long now, string text)
    {
        Trim(now);
        if (_entries.Count == MaximumEntries) { _entries.Dequeue(); Evicted(); }
        if (text.Length > 384 || text.Any(c => c > 127)) { text = "EntryOmitted; diagnostic bounds exceeded"; }
        _entries.Enqueue((now, Number((now - (double)_origin) / _frequency) + "s " + text)); Rebuild();
    }
    private void Trim(long now)
    {
        while (_entries.TryPeek(out var first) && (now - (double)first.At) / _frequency >= 300) { _entries.Dequeue(); Evicted(); }
    }
    private void Evicted() { if (_evicted != int.MaxValue) { _evicted++; } }
    private void Rebuild()
    {
        var build = typeof(DiagnosticBuffer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (build is null || build.Length > 96 || build.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '-'))) { build = "Unavailable"; }
        var report = new StringBuilder(1024);
        report.AppendLine("Nexalyt diagnostics schema1; build=" + build);
        report.AppendLine("RAM only; lost on close/crash. Starts at opt-in; earlier startup may be missing. No sensor values, paths, names, process IDs, session IDs, exception text or network output.");
        report.AppendLine("Limits:32 events,5min age,16KiB report; resources at most once/30s from existing guard. Allocated bytes are cumulative,not retained RAM; CPU excludes unobserved worker tail. No performance/endurance PASS inferred.");
        report.AppendLine("Evicted events=" + _evicted.ToString(CultureInfo.InvariantCulture));
        foreach (var entry in _entries) { report.AppendLine(entry.Text); }
        var text = report.ToString();
        Report = Encoding.UTF8.GetByteCount(text) <= MaximumReportBytes ? text : "Diagnostic report unavailable: bounded output exceeded. No data saved.";
    }
    private static string Number(double? value) => value is { } number && double.IsFinite(number) && number >= 0 ? number.ToString("G6", CultureInfo.InvariantCulture) : "N/A";
    private static string Optional<T>(T? value) where T : struct => value is { } item ? Convert.ToString(item, CultureInfo.InvariantCulture) ?? "N/A" : "N/A";
    private static string Reason(string? value) => value switch
    {
        null or "" => "None",
        "CollectorReadTimedOut" or "CollectorCleanupUnconfirmed" or "CollectorSessionRetired" or "ObservationContractViolation" or
        "ObservationReadFailed" or "CancellationCallbackFailed" or "RefreshCancelled" or "PowerLifecycleRequiresNewSession" or
        "MonitorStopped" or "CpuBudgetExceeded" or "PrivateMemoryBudgetExceeded" or "InvalidResourceSample" or "ResourceReadFailed" or
        "ResourcePointBoundExceeded" or "TrialDeadlineExceeded" or "WindowClosed" or "OperatorStop" or "PreviewDeploymentUnavailable" or
        "LivePreparing" or "MonitoringNotStarted" or "WindowNotVisible" or "StartUnavailable" or "ReadinessFailed" or
        "TrialOperationFailed" or "ReportWriteFailed" or "MonitoringFaulted" => value,
        _ => "Unknown"
    };
}

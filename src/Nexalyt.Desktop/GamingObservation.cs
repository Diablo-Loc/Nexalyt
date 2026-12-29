using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Runtime.InteropServices;
using Nexalyt.Contracts;

namespace Nexalyt.Desktop;

// Opt-in, scoped to one benchmark. Never read titles, command lines or file paths.
internal sealed class GamingObservation
{
    private readonly record struct Host(long Created, string Names, bool Shared);
    private sealed record Snapshot(long Qpc, Dictionary<int, Host> Hosts);
    private readonly List<Snapshot> _services = [];
    private readonly List<(long At, bool? Game)> _focus = [];
    private readonly TaskCompletionSource<bool> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _limited;

    internal static async Task<(GamingCaptureResult Frames, GamingEvidence? Evidence)> MeasureAsync(
        bool enabled, GamingTarget target, Task stop, Func<Task<GamingCaptureResult>> capture)
    {
        if (!enabled) { return (await capture(), null); }
        if (stop.IsCompleted) { throw new OperationCanceledException(); }
        var observation = new GamingObservation();
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var trace = observation.RunKernelAsync(cancel.Token);
        Task polling = Task.CompletedTask;
        GamingCaptureResult frames;
        try
        {
            await Task.WhenAny(observation._ready.Task, trace, stop);
            if (stop.IsCompleted) { throw new OperationCanceledException(); }
            if (observation._ready.Task.IsCompletedSuccessfully && observation._ready.Task.Result)
            { polling = Task.Run(() => observation.PollAsync(target.ProcessId, trace, cancel.Token)); }
            frames = await capture();
        }
        finally
        {
            cancel.Cancel();
            await Task.WhenAll(trace, polling);
        }
        var report = await trace;
        var evidence = observation.Build(frames.StartedAt, frames.EndedAt, target.ProcessId, report);
        return (frames, evidence);
    }

    private async Task<LatencyReport?> RunKernelAsync(CancellationToken token)
    {
        try
        {
            return await LatencyCapture.RunAsync(_ => { }, token, LatencyProtocol.MaximumDurationSeconds, true,
                success => _ready.TrySetResult(success));
        }
        catch (Exception e) when (Recoverable(e)) { return null; }
    }

    private static bool Recoverable(Exception e) => e is IOException or InvalidDataException or InvalidOperationException
        or OperationCanceledException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
        or ArgumentException or NotSupportedException or System.Security.SecurityException or System.Text.Json.JsonException
        or System.Security.Cryptography.CryptographicException or TimeoutException or EventLogException or DllNotFoundException or EntryPointNotFoundException;

    private async Task PollAsync(int target, Task trace, CancellationToken token)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(125));
            long last = 0;
            do
            {
                if (trace.IsCompleted || token.IsCancellationRequested) { break; }
                var now = Stopwatch.GetTimestamp();
                var hwnd = GetForegroundWindow();
                _focus.Add((now, hwnd != 0 && GetWindowThreadProcessId(hwnd, out var pid) != 0 ? pid == target : null));
                if (last == 0 || Stopwatch.GetElapsedTime(last, now).TotalSeconds >= 3)
                {
                    last = now;
                    try { _services.Add(new(now, ReadHosts())); }
                    catch (Exception e) when (Recoverable(e)) { _limited = true; }
                }
            } while (_focus.Count < 2401 && await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) when (Recoverable(e)) { _limited = true; }
    }

    private GamingEvidence Build(long origin, long end, int target, LatencyReport? report)
    {
        if (report?.Gaming is not { } trace || !report.SessionStopped || report.ClockDiscontinuous ||
            report.EventsLost != 0 || report.BuffersLost != 0 || report.StopReason is not ("Cancelled" or "DurationElapsed" or "ResourceLimit" or "EventLimit"))
        { return GamingEvidence.Unavailable; }
        double Seconds(long qpc) => Stopwatch.GetElapsedTime(origin, qpc).TotalSeconds;
        var until = Math.Min(Seconds(end), Seconds(trace.StartQpc) + report.DurationSeconds);
        if (until <= 0) { return GamingEvidence.Unavailable; }
        var records = new List<GameActivity>();
        foreach (var p in trace.Peaks)
        {
            var to = Seconds(p.EndQpc);
            var from = to - p.Milliseconds / 1000;
            if (from < 0 || to > until || to <= from) { continue; }
            var before = _services.LastOrDefault(s => Seconds(s.Qpc) <= from);
            var after = _services.FirstOrDefault(s => Seconds(s.Qpc) >= to);
            Host? host = null;
            if (p.Pid > 0 && before is not null && after is not null &&
                Stopwatch.GetElapsedTime(before.Qpc, after.Qpc).TotalSeconds <= 6.5 &&
                before.Hosts.TryGetValue(p.Pid, out var a) && after.Hosts.TryGetValue(p.Pid, out var b) && a == b)
            { host = a; }
            records.Add(new(p.Kind, from, to, p.Name, p.Bytes, p.Pid == target, host?.Names, host?.Shared ?? false));
        }
        var focus = _focus.Where(f => f.At >= origin && Seconds(f.At) <= until && f.Game.HasValue)
            .Select(f => new GameFocus(Seconds(f.At), f.Game!.Value)).ToArray();
        return new(until, records.ToArray(), focus, [], false, _limited || trace.Partial || report.Limited || report.InvalidEvents != 0, report.StopReason);
    }

    // Read the local SCM only. Require the same service membership and process
    // creation time on both sides of the operation. Never split a shared host.
    private static Dictionary<int, Host> ReadHosts()
    {
        var manager = OpenSCManagerW(null, null, 4);
        if (manager == 0) { throw new UnauthorizedAccessException(); }
        const int length = 256 * 1024;
        try
        {
            var buffer = Marshal.AllocHGlobal(length);
            try
            {
                if (!EnumServicesStatusExW(manager, 0, 0x30, 1, buffer, length, out _, out var count, 0, 0) ||
                    count is < 0 or > 1024) { throw new IOException("SCM coverage"); }
                var names = new Dictionary<int, List<string>>();
                // ENUM_SERVICE_STATUS_PROCESSW, x64. Two pointers, nine DWORDs and padding.
                if (IntPtr.Size != 8) { throw new NotSupportedException(); }
                for (var i = 0; i < count; i++)
                {
                    var row = buffer + i * 56;
                    var pid = Marshal.ReadInt32(row, 44);
                    var ptr = Marshal.ReadIntPtr(row);
                    if (pid <= 0 || ptr < buffer || ptr >= buffer + length) { continue; }
                    var chars = 0;
                    while (chars < 129 && ptr + chars * 2 <= buffer + length - 2 && Marshal.ReadInt16(ptr, chars * 2) != 0) { chars++; }
                    var name = Marshal.PtrToStringUni(ptr, chars);
                    if (name is null || !LatencyProtocol.SafeName(name)) { name = "?"; }
                    if (!names.TryGetValue(pid, out var list)) { names[pid] = list = []; }
                    list.Add(name);
                }
                var hosts = new Dictionary<int, Host>();
                foreach (var (pid, group) in names)
                {
                    try
                    {
                        using var process = Process.GetProcessById(pid);
                        hosts[pid] = new(process.StartTime.ToUniversalTime().Ticks,
                            string.Join(", ", group.Order(StringComparer.Ordinal).Take(3)) + (group.Count > 3 ? " …" : ""), group.Count > 1);
                    }
                    catch (Exception e) when (Recoverable(e)) { }
                }
                return hosts;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        finally { CloseServiceHandle(manager); }
    }

    internal static GamingEvidence ReadTasks(GamingEvidence evidence, DateTimeOffset origin, double error)
    {
        if (error > 2 || evidence.Until <= 0) { return evidence; }
        try
        {
            const string channel = "Microsoft-Windows-TaskScheduler/Operational";
            var query = FormattableString.Invariant($"*[System[(EventID=100 or EventID=102) and TimeCreated[@SystemTime >= '{origin.UtcDateTime:O}' and @SystemTime <= '{origin.AddSeconds(evidence.Until).UtcDateTime:O}']]]");
            using var reader = new EventLogReader(new EventLogQuery(channel, PathType.LogName, query)) { BatchSize = 16 };
            var list = new List<GameTask>();
            var started = Stopwatch.GetTimestamp();
            while (list.Count < 96 && Stopwatch.GetElapsedTime(started).TotalSeconds < 1)
            {
                using var item = reader.ReadEvent(TimeSpan.FromMilliseconds(150));
                if (item is null) { return evidence with { Tasks = list.ToArray(), TaskRead = list.Count > 0 }; }
                if (item.TimeCreated is not { } when || item.Properties.FirstOrDefault()?.Value is not string path) { continue; }
                var seconds = (when.ToUniversalTime() - origin.UtcDateTime).TotalSeconds;
                var name = Path.GetFileName(path);
                if (seconds >= 0 && seconds <= evidence.Until && LatencyProtocol.SafeName(name))
                { list.Add(new(seconds, item.Id == 100, name)); }
            }
            return evidence with { Tasks = list.ToArray(), TaskRead = list.Count > 0, Partial = true };
        }
        catch (Exception e) when (Recoverable(e)) { return evidence; }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetForegroundWindow();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint OpenSCManagerW(string? machine, string? database, uint access);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern bool EnumServicesStatusExW(nint manager, int level, int type, int state, nint buffer, int length,
        out int needed, out int count, nint resume, nint group);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern bool CloseServiceHandle(nint manager);
}

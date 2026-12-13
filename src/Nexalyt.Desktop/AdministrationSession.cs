using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace Nexalyt.Desktop;

// A same-account elevated launcher, not a command executor. The ordinary UI keeps
// data/measurement authority. Every child retains its own authenticated consent
// protocol; opening this session performs no repair or Windows setting change.
internal static class AdministrationSession
{
    internal sealed record Launch(string Mode, Guid Nonce);
    private sealed record Hello(string User, int Version);
    private sealed record Started(int Pid, long Ticks);
    private sealed record Exited(int Pid, long Ticks, int ExitCode);
    private sealed class ChildResult(Guid nonce, long ticks)
    {
        internal Guid Nonce { get; } = nonce;
        internal long Ticks { get; } = ticks;
        internal int? ExitCode;
        internal bool ConnectionLost;
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Process, ChildResult> Results = new();
    private static readonly SemaphoreSlim Gate = new(1);
    private static NamedPipeServerStream? _pipe;
    private static Process? _broker;
    internal static event Action? Changed;
    internal static bool Ready => ConnectionReady(_pipe, _broker);
    internal static bool ConnectionReady(PipeStream? pipe, Process? broker)
    {
        try { return pipe is { IsConnected: true } && broker is { HasExited: false }; }
        catch (Exception error) when (error is ObjectDisposedException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }
    internal static string? LastFailure { get; private set; }
    internal static string Status { get; private set; } = "Chưa kết nối quản trị";
    private static void State(string status) { Status = status; Changed?.Invoke(); }
    internal static bool Allowed(Launch launch) => launch.Nonce != Guid.Empty && launch.Mode is
        "--uninstall-file-helper" or "--windows-repair-helper" or "--service-maintenance-helper" or "--registry-maintenance-helper" or "--machine-tweak-helper" or "--startup-machine-helper";
    internal sealed class Admission
    {
        private readonly HashSet<Guid> _seen = [];
        internal bool Accept(Launch request, int activeChildren, TimeSpan age) => Allowed(request) && activeChildren is >= 0 and < 4 &&
            age >= TimeSpan.Zero && age < TimeSpan.FromHours(8) && _seen.Count < 128 && _seen.Add(request.Nonce);
    }
    internal static ProcessStartInfo ChildStart(string exe, Launch launch, int parent, long ticks)
    {
        if (!Allowed(launch) || parent <= 0 || ticks <= 0) { throw new IOException("AdminLaunchRejected"); }
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        foreach (var arg in new[] { launch.Mode, launch.Nonce.ToString("N"), parent.ToString(CultureInfo.InvariantCulture), ticks.ToString(CultureInfo.InvariantCulture) }) { start.ArgumentList.Add(arg); }
        return start;
    }
    internal static async Task ConnectAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (Ready) { return; }
            LastFailure = null;
            if (!DevelopmentLab.IsProductBuild) { State("Bản xem UI · quản trị cần bản cài đã xác minh"); return; }
            var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(exe);
            using var identity = WindowsIdentity.GetCurrent();
            if (identity.User is null || identity.IsSystem || new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("NormalUiRequired"); }
            using var parent = Process.GetCurrentProcess(); var nonce = Guid.NewGuid();
            var pipe = new NamedPipeServerStream("Nexalyt-Admin-" + nonce.ToString("N"), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            Process? broker = null;
            try
            {
                State("Đang chờ UAC cho bộ quản trị");
                var start = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
                foreach (var arg in new[] { "--administration-session", nonce.ToString("N"), parent.Id.ToString(CultureInfo.InvariantCulture), parent.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture) }) { start.ArgumentList.Add(arg); }
                broker = Process.Start(start) ?? throw new IOException("AdminSessionStartFailed");
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await pipe.WaitForConnectionAsync(stop.Token);
                if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, broker.Id)) { throw new IOException("AdminSessionPeerMismatch"); }
                await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Hello(identity.User.Value, 1)), stop.Token);
                if (await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token) != "READY/1") { throw new IOException("AdminSessionAccountMismatch"); }
                _pipe?.Dispose(); _broker?.Dispose(); _pipe = pipe; _broker = broker;
                State("Quản trị sẵn sàng · dữ liệu ở quyền người dùng");
                _ = ObserveAsync(broker, pipe);
            }
            catch { pipe.Dispose(); broker?.Dispose(); throw; }
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223) { State("Đã hủy UAC · chưa kết nối quản trị"); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException or System.ComponentModel.Win32Exception)
        { LastFailure = error.ToString(); State("Chưa kết nối quản trị · không tự chạy lại"); }
        finally { Gate.Release(); }
    }
    private static async Task ObserveAsync(Process broker, NamedPipeServerStream pipe)
    {
        try
        {
            await broker.WaitForExitAsync();
            if (ReferenceEquals(_pipe, pipe)) { _pipe = null; _broker = null; pipe.Dispose(); broker.Dispose(); State("Phiên quản trị đã kết thúc · kết nối lại khi cần"); }
        }
        catch (Exception error) when (error is ObjectDisposedException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
    // Only callers already admitted by their normal consent/journal workflow reach
    // this adapter. An uncertain broker launch NEVER falls back to a second launch.
    internal static async Task<Process> StartHelperAsync(ProcessStartInfo approved, bool requireSession = false)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(exe);
        using var parent = Process.GetCurrentProcess();
        if (!string.Equals(approved.FileName, exe, StringComparison.OrdinalIgnoreCase) || approved.ArgumentList.Count != 4 ||
            !Guid.TryParseExact(approved.ArgumentList[1], "N", out var nonce) ||
            approved.ArgumentList[2] != parent.Id.ToString(CultureInfo.InvariantCulture) ||
            approved.ArgumentList[3] != parent.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture)) { throw new IOException("AdminLaunchRejected"); }
        var launch = new Launch(approved.ArgumentList[0], nonce); if (!Allowed(launch)) { throw new IOException("AdminLaunchRejected"); }
        await Gate.WaitAsync();
        try
        {
            if (!Ready)
            {
                if (requireSession) { throw new IOException("AdminSessionClosed"); }
                return Process.Start(approved) ?? throw new IOException("AdminHelperStartFailed");
            }
            try
            {
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await RegistryMaintenanceHelper.WriteAsync(_pipe!, JsonSerializer.Serialize(launch), stop.Token);
                var reply = JsonSerializer.Deserialize<Started>(await RegistryMaintenanceHelper.ReadAsync(_pipe!, stop.Token)) ?? throw new IOException("AdminLaunchUnverified");
                var child = Process.GetProcessById(reply.Pid);
                try
                {
                    if (child.StartTime.ToUniversalTime().Ticks != reply.Ticks || child.SessionId != parent.SessionId) { throw new IOException("AdminChildIdentityMismatch"); }
                    Results.Add(child, new(nonce, reply.Ticks));
                    return child; // Operation-specific pipe still checks this exact PID and its own preview/COMMIT.
                }
                catch { child.Dispose(); throw; }
            }
            catch (Exception error) when (error is IOException or OperationCanceledException or JsonException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { _pipe?.Dispose(); _pipe = null; State("Phiên quản trị mất kết nối · chưa xác minh tác vụ"); throw new IOException("AdminLaunchUnverified", error); }
        }
        finally { Gate.Release(); }
    }
    // The broker retains the original process handle it created. It confirms
    // kernel exit and returns the exit code over the authenticated existing pipe.
    // The ordinary UI never requests full access to an elevated process.
    internal static int HelperExitCode(Process child) => Results.TryGetValue(child, out var result)
        ? result.ExitCode ?? throw new IOException("AdminChildExitNotVerified") : child.ExitCode;
    internal static async Task WaitForHelperExitAsync(Process child, CancellationToken token = default)
    {
        if (!Results.TryGetValue(child, out var result))
        {
            await child.WaitForExitAsync(token);
            return;
        }
        if (result.ExitCode is not null) { return; }
        await Gate.WaitAsync(token);
        try
        {
            if (result.ExitCode is not null) { return; }
            if (!result.ConnectionLost && Ready)
            {
                try
                {
                    await RegistryMaintenanceHelper.WriteAsync(_pipe!, JsonSerializer.Serialize(new Launch("--wait-for-child", result.Nonce)), token);
                    var exited = JsonSerializer.Deserialize<Exited>(await RegistryMaintenanceHelper.ReadAsync(_pipe!, token)) ?? throw new IOException("AdminChildExitMissing");
                    if (exited.Pid != child.Id || exited.Ticks != result.Ticks) { throw new IOException("AdminChildExitIdentityMismatch"); }
                    result.ExitCode = exited.ExitCode;
                    return;
                }
                catch (Exception error) when (error is IOException or OperationCanceledException or JsonException)
                {
                    result.ConnectionLost = true;
                    _pipe?.Dispose(); _pipe = null;
                    State("Phiên quản trị mất kết nối · cần kiểm tra kết quả");
                    throw new IOException("AdminChildExitUnverified", error);
                }
            }
            // On connection loss, retain the close guard until the exact child
            // signals exit. Its exit code remains unverified; never invent success.
            result.ConnectionLost = true;
            while (!child.WaitForExit(0)) { await Task.Delay(50, token); }
        }
        finally { Gate.Release(); }
    }
    internal static async Task<int> HelperAsync(string[] args)
    {
        if (args is not ["--administration-session", var nonce, var pidText, var ticksText] || !Guid.TryParseExact(nonce, "N", out var id) ||
            !int.TryParse(pidText, CultureInfo.InvariantCulture, out var pid) || !long.TryParse(ticksText, CultureInfo.InvariantCulture, out var ticks)) { return 2; }
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User is null || identity.IsSystem || !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { return 3; }
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(exe);
        using var parent = Process.GetProcessById(pid); using var self = Process.GetCurrentProcess();
        if (parent.StartTime.ToUniversalTime().Ticks != ticks || parent.SessionId != self.SessionId || !string.Equals(parent.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) { return 4; }
        using var pipe = new NamedPipeClientStream(".", "Nexalyt-Admin-" + id.ToString("N"), PipeDirection.InOut, PipeOptions.Asynchronous);
        var children = new Dictionary<Guid, Process>(); var admission = new Admission();
        try
        {
            using var handshake = new CancellationTokenSource(TimeSpan.FromSeconds(30)); await pipe.ConnectAsync(10000, handshake.Token);
            if (!RegistryMaintenanceHelper.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || server != (uint)pid) { return 5; }
            var hello = JsonSerializer.Deserialize<Hello>(await RegistryMaintenanceHelper.ReadAsync(pipe, handshake.Token));
            if (hello is not { Version: 1 } || hello.User != identity.User.Value) { return 6; }
            await RegistryMaintenanceHelper.WriteAsync(pipe, "READY/1", handshake.Token);
            var started = Stopwatch.StartNew();
            while (started.Elapsed < TimeSpan.FromHours(8))
            {
                var remaining = TimeSpan.FromHours(8) - started.Elapsed; if (remaining <= TimeSpan.Zero) { break; }
                using var idle = new CancellationTokenSource(remaining < TimeSpan.FromMinutes(30) ? remaining : TimeSpan.FromMinutes(30));
                var request = JsonSerializer.Deserialize<Launch>(await RegistryMaintenanceHelper.ReadAsync(pipe, idle.Token)) ?? throw new IOException("AdminLaunchRejected");
                parent.Refresh(); if (parent.HasExited) { return 7; }
                if (request.Mode == "--wait-for-child")
                {
                    if (!children.TryGetValue(request.Nonce, out var owned)) { return 8; }
                    var childId = owned.Id; var childTicks = owned.StartTime.ToUniversalTime().Ticks;
                    await owned.WaitForExitAsync();
                    await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Exited(childId, childTicks, owned.ExitCode)), idle.Token);
                    children.Remove(request.Nonce); owned.Dispose();
                    continue;
                }
                if (!admission.Accept(request, children.Values.Count(child => !child.HasExited), started.Elapsed)) { return 8; }
                WindowsRepair.AssertInstalled(exe);
                var child = Process.Start(ChildStart(exe, request, pid, ticks)) ?? throw new IOException("AdminChildStartFailed"); children.Add(request.Nonce, child);
                await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Started(child.Id, child.StartTime.ToUniversalTime().Ticks)), idle.Token);
            }
            return 0;
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or JsonException) { return 9; }
        finally
        {
            pipe.Dispose(); // No new work after parent EOF. Already-consented servicing must finish naturally.
            foreach (var child in children.Values) { try { await child.WaitForExitAsync(); } finally { child.Dispose(); } }
        }
    }
    internal static void Close() { _pipe?.Dispose(); _pipe = null; }
}

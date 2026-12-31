using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Desktop;

internal sealed record GamingTarget(string Name, int ProcessId, long StartTicks)
{
    public string Label => $"{Name} · PID {ProcessId}";
}

internal sealed record GamingCaptureResult(GamingTrace Trace, long StartedAt, long EndedAt, string Status);

internal sealed class GamingCapturePermissionException() : UnauthorizedAccessException("Windows chưa cấp quyền thu khung hình.");

internal static class GamingCapture
{
    internal const string FileName = "PresentMon-2.6.0-x64.exe";
    internal const string Sha256 = "B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF";
    private const string Version = "2.6.0";
    internal const int MinimumCaptureSeconds = 10;
    internal const int MaximumCaptureSeconds = 3600;

    internal static bool IsValidDuration(int seconds) => seconds == 0 || seconds is >= MinimumCaptureSeconds and <= MaximumCaptureSeconds;
    private const int ErrorTextLimit = 4096;
    private const string RelayFile = "Nexalyt.GamingEtwRelay.exe";
    private const string RelayHash = "06BDFD363CB924A3206DD2CE21B00CD20201DB9EEAFE168BCA0CD5AAD46C9863";
    private static readonly string ProtectedRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nexalyt");
    private static readonly string InstalledUi = Path.Combine(ProtectedRoot, "ui");

    internal static bool ElevatedRelayInstalled =>
        string.Equals(Environment.ProcessPath, Path.Combine(InstalledUi, "Nexalyt.exe"), StringComparison.OrdinalIgnoreCase) &&
        File.Exists(Path.Combine(InstalledUi, "gaming", RelayFile));

    internal static bool Installed => File.Exists(Path.Combine(AppContext.BaseDirectory, "gaming", FileName));

    internal static GamingTarget[] FindTargets()
    {
        using var current = Process.GetCurrentProcess();
        var session = current.SessionId;
        var processes = Process.GetProcesses();
        try
        {
            var result = new List<GamingTarget>();
            foreach (var process in processes)
            {
                try
                {
                    if (process.Id == current.Id || process.SessionId != session || process.MainWindowHandle == IntPtr.Zero) { continue; }
                    result.Add(new(process.ProcessName, process.Id, process.StartTime.ToUniversalTime().Ticks));
                    if (result.Count >= 128) { break; }
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
            return result.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.ProcessId).ToArray();
        }
        finally { foreach (var process in processes) { process.Dispose(); } }
    }

    internal static async Task<GamingCaptureResult> RunAsync(GamingTarget target, int captureSeconds, Task stop, bool elevated = false, IProgress<long>? started = null, bool gpuTiming = false)
    {
        if (captureSeconds != 0) { ArgumentOutOfRangeException.ThrowIfLessThan(captureSeconds, MinimumCaptureSeconds); }
        ArgumentOutOfRangeException.ThrowIfGreaterThan(captureSeconds, MaximumCaptureSeconds);
        using var targetProcess = Process.GetProcessById(target.ProcessId);
        using var current = Process.GetCurrentProcess();
        // SafeHandle requests broad access. A game can expose its identity while denying that access.
        // The elevated relay independently validates and holds a query-only handle.
        if (targetProcess.HasExited || targetProcess.SessionId != current.SessionId ||
            targetProcess.StartTime.ToUniversalTime().Ticks != target.StartTicks)
        { throw new InvalidOperationException("Tiến trình đã thay đổi. Làm mới danh sách và chọn lại."); }
        if (stop.IsCompleted) { throw new OperationCanceledException(); }

        if (elevated) { return await RunElevatedAsync(target, captureSeconds, stop, current, started, gpuTiming).ConfigureAwait(false); }

        var ui = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        var binary = Path.Combine(ui, "gaming", FileName);
        using var lease = DevelopmentLab.OpenGamingCaptureBinary(ui, binary, Sha256, 980320);
        var session = "Nexalyt-Gaming-" + Guid.NewGuid().ToString("N");
        var start = CaptureStartInfo(binary, target.ProcessId, session, gpuTiming);
        if (captureSeconds > 0) { start.ArgumentList.Add("--timed"); start.ArgumentList.Add(captureSeconds.ToString(CultureInfo.InvariantCulture)); start.ArgumentList.Add("--terminate_after_timed"); }
        if (stop.IsCompleted) { throw new OperationCanceledException(); }
        using var process = Process.Start(start) ?? throw new IOException("Không thể mở trình thu khung hình.");
        _ = process.SafeHandle;
        var startedAt = Stopwatch.GetTimestamp();
        started?.Report(startedAt);
        using var deadline = new CancellationTokenSource(captureSeconds == 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(captureSeconds + 8));
        var header = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var read = GamingTraceReader.ReadAsync(process.StandardOutput, target.ProcessId, () => header.TrySetResult(),
            deadline.Token, startedAt);
        var stderr = ReadErrorAsync(process.StandardError, deadline.Token);
        var exit = process.WaitForExitAsync(deadline.Token);
        var stopped = false;
        var cleanupConfirmed = true;
        var stopAttempted = false;
        try
        {
            var first = await WaitForCaptureSignalAsync(exit, read, stderr, stop, deadline.Token).ConfigureAwait(false);
            if (!process.HasExited && first != exit)
            {
                stopped = first == stop;
                stopAttempted = true;
                cleanupConfirmed = await StopAsync(binary, session, process, header.Task).ConfigureAwait(false);
            }
            if (!cleanupConfirmed) { throw new IOException("Chưa xác nhận phiên thu đã đóng. Hãy kiểm tra trước khi thu lại."); }
            await exit.ConfigureAwait(false);
            await ConfirmCaptureEndAsync(Task.WhenAll(read, stderr), TimeSpan.FromSeconds(2), deadline.Token).ConfigureAwait(false);
            var trace = await read.ConfigureAwait(false);
            var error = await stderr.ConfigureAwait(false);
            if (PermissionDenied(error)) { throw new GamingCapturePermissionException(); }
            if (process.ExitCode != 0)
            { throw new IOException($"Trình thu khung hình kết thúc với mã {process.ExitCode}."); }
            var state =
                trace.Rows == 0 ? "Chưa nhận khung hình. Kiểm tra game đang chạy và được Windows theo dõi." :
                stopped ? "Đã dừng thu." : "Đã kết thúc thu.";
            return new(ApplyFinalLoss(trace, error), startedAt, Stopwatch.GetTimestamp(), $"{state} Intel PresentMon {Version}.");
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            if (!stopAttempted && !process.HasExited) { await StopAsync(binary, session, process, header.Task).ConfigureAwait(false); }
            throw new IOException("Phiên thu quá thời hạn. Việc dọn phiên ETW cần được xác nhận.");
        }
        finally
        {
            await deadline.CancelAsync().ConfigureAwait(false);
            await DrainAsync(read, stderr, exit).ConfigureAwait(false);
        }
    }

    private static bool PermissionDenied(string error) =>
        error.Contains("failed to start trace session: access denied.", StringComparison.OrdinalIgnoreCase) ||
        error.Contains("requires either administrative privileges", StringComparison.OrdinalIgnoreCase);

    private static async Task<GamingCaptureResult> RunElevatedAsync(GamingTarget target, int seconds, Task stop, Process parent, IProgress<long>? captureStarted, bool gpuTiming)
    {
        if (!ElevatedRelayInstalled) { throw new IOException("Trình thu có quyền cao chưa được cài ở thư mục bảo vệ."); }
        var directory = Path.Combine(InstalledUi, "gaming");
        var relayPath = Path.Combine(directory, RelayFile);
        var binaryPath = Path.Combine(directory, FileName);
        using var relayFile = OpenProtectedBinary(relayPath, RelayHash, null);
        using var binaryFile = OpenProtectedBinary(binaryPath, Sha256, 980320);
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator) || identity.User is not { } owner)
        { throw new IOException("Mở Nexalyt bằng quyền thường để dùng trợ giúp thu khung hình."); }

        var nonce = Guid.NewGuid().ToString("N");
        var channel = "Nexalyt-Gaming-" + nonce;
        using var frames = OpenChannel(channel + "-frames", PipeDirection.In, owner);
        using var status = OpenChannel(channel + "-status", PipeDirection.In, owner);
        using var control = OpenChannel(channel + "-control", PipeDirection.Out, owner);
        var launch = new ProcessStartInfo(relayPath)
        {
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = directory,
            WindowStyle = ProcessWindowStyle.Hidden,
            Arguments = FormattableString.Invariant($"{nonce} {parent.Id} {parent.StartTime.ToFileTimeUtc()} {target.ProcessId} {new DateTime(target.StartTicks, DateTimeKind.Utc).ToFileTimeUtc()} {seconds}") + (gpuTiming ? " gpu" : ""),
        };
        if (stop.IsCompleted) { throw new OperationCanceledException(); }
        using var helper = Process.Start(launch) ?? throw new IOException("Không mở được trợ giúp thu khung hình.");
        var exit = helper.WaitForExitAsync();
        GamingCaptureResult? result = null;
        Exception? failure = null;
        var captureRequested = false;
        try
        {
            // Cold relay startup precedes the capture clock. A Stop here must never
            // send the start byte, even when the last handshake completes concurrently.
            using var setup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var connect = Task.WhenAll(frames.WaitForConnectionAsync(setup.Token), status.WaitForConnectionAsync(setup.Token),
                control.WaitForConnectionAsync(setup.Token));
            await WaitForRelayAsync(exit, connect, stop, setup).ConfigureAwait(false);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(frames, helper.Id) || !IntelCpuLiveSession.IsOwnedPipePeer(status, helper.Id) ||
                !IntelCpuLiveSession.IsOwnedPipePeer(control, helper.Id))
            { throw new IOException("Không xác minh được kết nối của trợ giúp thu khung hình."); }
            if (stop.IsCompleted) { throw new OperationCanceledException(); }

            var started = Stopwatch.GetTimestamp();
            captureStarted?.Report(started);
            using var deadline = new CancellationTokenSource(seconds == 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(seconds + 18));
            captureRequested = true;
            await control.WriteAsync(new byte[] { (byte)'G' }, deadline.Token).ConfigureAwait(false);
            using var frameReader = new StreamReader(frames, leaveOpen: true);
            using var statusReader = new StreamReader(status, leaveOpen: true);
            var read = GamingTraceReader.ReadAsync(frameReader, target.ProcessId, null, deadline.Token, started);
            var stderr = ReadErrorAsync(statusReader, deadline.Token);
            try
            {
                var first = await WaitForCaptureSignalAsync(exit, read, stderr, stop, deadline.Token).ConfigureAwait(false);
                if (first != exit && !helper.HasExited) { control.Dispose(); }
                await ConfirmCaptureEndAsync(exit, TimeSpan.FromSeconds(12), deadline.Token).ConfigureAwait(false);
                await ConfirmCaptureEndAsync(Task.WhenAll(read, stderr), TimeSpan.FromSeconds(2), deadline.Token).ConfigureAwait(false);
                var trace = await read.ConfigureAwait(false);
                var error = await stderr.ConfigureAwait(false);
                if (helper.ExitCode == 21) { throw new IOException("Chưa xác nhận phiên thu đã đóng. Hãy kiểm tra trước khi thu lại."); }
                if (PermissionDenied(error)) { throw new GamingCapturePermissionException(); }
                if (helper.ExitCode != 0) { throw new IOException($"Trình thu khung hình kết thúc với mã {helper.ExitCode}."); }
                result = new(ApplyFinalLoss(trace, error, fromRelay: true), started, Stopwatch.GetTimestamp(),
                    trace.Rows == 0 ? "Chưa nhận được khung hình từ game."
                    : first == stop ? "Đã dừng thu khung hình." : "Đã kết thúc thu khung hình.");
            }
            finally
            {
                control.Dispose();
                await deadline.CancelAsync().ConfigureAwait(false);
                await DrainAsync(read, stderr).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (captureRequested || !stop.IsCompleted)
        { failure = new IOException("Phiên thu quá thời hạn. Việc dọn phiên thu cần được xác nhận."); }
        catch (Exception error)
        {
            failure = error;
        }
        finally { control.Dispose(); }
        if (!helper.HasExited)
        {
            await ConfirmCaptureEndAsync(exit, TimeSpan.FromSeconds(12), CancellationToken.None).ConfigureAwait(false);
        }
        if (helper.ExitCode == 21) { throw new IOException("Chưa xác nhận phiên thu đã đóng. Hãy kiểm tra trước khi thu lại."); }
        if (failure is not null) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure); }
        return result!;
    }

    private static NamedPipeServerStream OpenChannel(string name, PipeDirection direction, SecurityIdentifier owner)
    {
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new PipeAccessRule(owner, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(name, direction, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 65536, 65536, security);
    }

    private static FileStream OpenProtectedBinary(string path, string hash, int? expectedLength)
    {
        for (var current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            var directory = Directory.Exists(current);
            if (File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
            { throw new IOException("Đường dẫn trợ giúp thu không hợp lệ."); }
            var security = directory ? (FileSystemSecurity)new DirectoryInfo(current).GetAccessControl() : new FileInfo(current).GetAccessControl();
            var isPackage = string.Equals(current, ProtectedRoot, StringComparison.OrdinalIgnoreCase) ||
                current.StartsWith(ProtectedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            var changes = FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles |
                FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
            if (isPackage) { changes |= FileSystemRights.Write; }
            if (security.GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner || !InstallationAuthority(owner) ||
                security.GetAccessRules(true, true, typeof(SecurityIdentifier)).OfType<FileSystemAccessRule>().Any(rule =>
                    rule.AccessControlType == AccessControlType.Allow && !rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly) &&
                    (rule.FileSystemRights & changes) != 0 && !InstallationAuthority((SecurityIdentifier)rule.IdentityReference)))
            { throw new IOException("Thư mục cài đặt cho phép tài khoản thường thay đổi bộ thu."); }
        }

        var handle = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (handle.Length is < 1 or > 4 * 1024 * 1024 || expectedLength.HasValue && handle.Length != expectedLength ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(handle), Convert.FromHexString(hash)))
            { throw new IOException("Trợ giúp hoặc bộ thu khung hình không khớp bản đã kiểm tra."); }
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }

    private static bool InstallationAuthority(SecurityIdentifier sid) =>
        sid.IsWellKnown(WellKnownSidType.LocalSystemSid) || sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
        sid.Value == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"; // TrustedInstaller

    private static async Task<bool> StopAsync(string binary, string session, Process owner, Task header)
    {
        if (owner.HasExited) { return true; }
        // A validated stdout header proves this process opened its capture. Only its random session can be stopped.
        await Task.WhenAny(header, owner.WaitForExitAsync(), Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(false);
        if (!owner.HasExited && header.IsCompletedSuccessfully)
        {
            try
            {
                using var stopper = Process.Start(StartInfo(binary, output: false, "--session_name", session, "--terminate_existing_session"));
                if (stopper is not null)
                {
                    _ = stopper.SafeHandle;
                    try { await stopper.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
                    catch (TimeoutException)
                    {
                        if (!stopper.HasExited) { stopper.Kill(); }
                        await stopper.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException or TimeoutException)
            {
                // The capture's own duration limit remains active. Confirm the owned process below.
            }
        }
        try
        {
            await owner.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4)).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            try { if (!owner.HasExited) { owner.Kill(); } }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException) { return false; }
            try { await owner.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
            catch (TimeoutException) { }
            return false;
        }
    }

    internal static ProcessStartInfo CaptureStartInfo(string binary, int pid, string session, bool gpuTiming)
    {
        var info = StartInfo(binary, output: true, "--process_id", pid.ToString(CultureInfo.InvariantCulture),
            "--session_name", session, "--output_stdout", "--no_console_stats", "--no_track_input",
            "--set_circular_buffer_size", "4096", "--track_frame_type", "--track_etw_status", "--qpc_time", "--v2_metrics", "--terminate_on_proc_exit");
        // PresentMon 2.6 enables GPU timings by default. Never collect input.
        if (!gpuTiming) { info.ArgumentList.Add("--no_track_gpu"); }
        return info;
    }

    private static ProcessStartInfo StartInfo(string file, bool output, params string[] arguments)
    {
        var info = new ProcessStartInfo(file)
        {
            WorkingDirectory = Path.GetDirectoryName(file)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = output,
            RedirectStandardError = output,
        };
        info.Environment.Clear();
        foreach (var name in new[] { "SystemRoot", "WINDIR" })
        {
            if (Environment.GetEnvironmentVariable(name) is { } value) { info.Environment[name] = value; }
        }
        foreach (var argument in arguments) { info.ArgumentList.Add(argument); }
        return info;
    }

    internal static GamingTrace ApplyFinalLoss(GamingTrace trace, string diagnostic, bool fromRelay = false)
    {
        uint? preStopEvents = null, preStopBuffers = null;
        if (fromRelay)
        {
            const string marker = "NEXALYT_ETW_PRESTOP ";
            foreach (var line in diagnostic.Split('\n'))
            {
                if (!line.StartsWith(marker, StringComparison.Ordinal)) { continue; }
                var counts = line.AsSpan(marker.Length).TrimEnd('\r');
                var separator = counts.IndexOf(' ');
                if (separator > 0 &&
                    uint.TryParse(counts[..separator], NumberStyles.None, CultureInfo.InvariantCulture, out var eventsLost) &&
                    uint.TryParse(counts[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var buffersLost))
                {
                    preStopEvents = eventsLost;
                    preStopBuffers = buffersLost;
                }
            }
        }
        static uint? Merge(uint? a, uint? b) => a is { } first && b is { } second ? Math.Max(first, second) : a ?? b;
        var events = Merge(Merge(trace.EventsLost, preStopEvents), FinalCount(diagnostic, " ETW events were lost."));
        var buffers = Merge(Merge(trace.BuffersLost, preStopBuffers), FinalCount(diagnostic, " ETW buffers were lost."));
        var overflow = Merge(trace.OverflowedPresents, FinalCount(diagnostic, " overflowed present events detected."));
        var unlocated = events > (trace.EventsLost ?? 0) || buffers > (trace.BuffersLost ?? 0) || overflow > (trace.OverflowedPresents ?? 0);
        if (unlocated)
        {
            // No timestamp identifies the missing intervals. Show points without joining them or counting stutter across them.
            for (var stream = 0; stream < trace.Streams.Length; stream++)
            {
                var series = trace.Streams[stream];
                trace.Streams[stream] = series with { TimelineContinuityUnknown = true };
                for (var i = 0; i < series.Frames.Length; i++) { series.Frames[i] = series.Frames[i] with { GapBefore = true }; }
            }
        }
        return trace with
        {
            EventsLost = events,
            BuffersLost = buffers,
            OverflowedPresents = overflow,
            HasPreStopEtwSnapshot = preStopEvents.HasValue,
            UnlocatedLoss = trace.UnlocatedLoss || unlocated,
        };
    }

    private static uint? FinalCount(string diagnostic, string suffix)
    {
        foreach (var line in diagnostic.Split('\n'))
        {
            const string prefix = "warning: ";
            if (!line.StartsWith(prefix, StringComparison.Ordinal)) { continue; }
            var at = line.IndexOf(suffix, StringComparison.Ordinal);
            if (at >= prefix.Length && uint.TryParse(line.AsSpan(prefix.Length, at - prefix.Length),
                NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            { return value; }
        }
        return null;
    }

    private static async Task<string> ReadErrorAsync(StreamReader reader, CancellationToken token)
    {
        var scratch = new char[512];
        var message = new System.Text.StringBuilder(ErrorTextLimit);
        while (await reader.ReadAsync(scratch.AsMemory(), token).ConfigureAwait(false) is var length && length > 0)
        {
            message.Append(scratch, 0, Math.Min(length, ErrorTextLimit - message.Length));
        }
        return message.ToString();
    }

    // A faulted diagnostics pipe must also request shutdown. A clean diagnostics
    // EOF alone is not evidence that the frame writer or the process has exited.
    internal static async Task WaitForRelayAsync(Task exit, Task connect, Task stop, CancellationTokenSource setup)
    {
        await Task.WhenAny(exit, connect, stop).ConfigureAwait(false);
        if (exit.IsCompleted || stop.IsCompleted)
        {
            await setup.CancelAsync().ConfigureAwait(false);
            try { await connect.ConfigureAwait(false); }
            catch (Exception error) when (error is IOException or OperationCanceledException) { }
            if (stop.IsCompleted) { throw new OperationCanceledException(); }
            throw new IOException("Trợ giúp thu khung hình đã thoát trước khi kết nối.");
        }
        await connect.ConfigureAwait(false);
        setup.Token.ThrowIfCancellationRequested();
    }

    internal static async Task<Task> WaitForCaptureSignalAsync(Task exit, Task read, Task stderr, Task stop, CancellationToken token)
    {
        var first = await Task.WhenAny(exit, read, stderr, stop).WaitAsync(token).ConfigureAwait(false);
        return first == stderr && stderr.IsCompletedSuccessfully
            ? await Task.WhenAny(exit, read, stop).WaitAsync(token).ConfigureAwait(false)
            : first;
    }

    // The view model blocks another capture after an unconfirmed shutdown.
    // This applies even if the relay exits during the subsequent cleanup wait.
    internal static async Task ConfirmCaptureEndAsync(Task completion, TimeSpan timeout, CancellationToken token)
    {
        try { await completion.WaitAsync(timeout, token).ConfigureAwait(false); }
        catch (TimeoutException error)
        { throw new IOException("Chưa xác nhận phiên thu đã đóng. Hãy kiểm tra trước khi thu lại.", error); }
    }

    private static async Task DrainAsync(params Task[] pending)
    {
        try { await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
        catch (Exception error) when (error is IOException or InvalidDataException or OperationCanceledException or TimeoutException or InvalidOperationException) { }
    }
}

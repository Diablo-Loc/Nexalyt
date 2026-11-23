using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Desktop;

internal sealed record GamingTarget(string Name, int ProcessId, long StartTicks)
{
    public string Label => $"{Name} · PID {ProcessId}";
}

internal sealed record GamingCaptureResult(GamingTrace Trace, long StartedAt, long EndedAt, string Status);

internal static class GamingCapture
{
    internal const string FileName = "PresentMon-2.6.0-x64.exe";
    internal const string Sha256 = "B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF";
    private const string Version = "2.6.0";
    internal const int MaximumCaptureSeconds = 120;
    private const int ErrorTextLimit = 4096;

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

    internal static async Task<GamingCaptureResult> RunAsync(GamingTarget target, int captureSeconds, Task stop)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(captureSeconds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(captureSeconds, MaximumCaptureSeconds);
        using var targetProcess = Process.GetProcessById(target.ProcessId);
        using var current = Process.GetCurrentProcess();
        _ = targetProcess.SafeHandle;
        if (targetProcess.HasExited || targetProcess.SessionId != current.SessionId ||
            targetProcess.StartTime.ToUniversalTime().Ticks != target.StartTicks)
        { throw new InvalidOperationException("Tiến trình đã thay đổi. Làm mới danh sách và chọn lại."); }
        if (stop.IsCompleted) { throw new OperationCanceledException(); }

        var ui = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        var binary = Path.Combine(ui, "gaming", FileName);
        using var lease = DevelopmentLab.OpenGamingCaptureBinary(ui, binary, Sha256, 980320);
        var session = "Nexalyt-Gaming-" + Guid.NewGuid().ToString("N");
        var start = StartInfo(binary, output: true, "--process_id", target.ProcessId.ToString(CultureInfo.InvariantCulture),
            "--session_name", session, "--output_stdout", "--no_console_stats", "--no_track_input", "--no_track_gpu",
            "--track_frame_type", "--qpc_time", "--track_etw_status", "--v2_metrics", "--terminate_on_proc_exit",
            "--timed", captureSeconds.ToString(CultureInfo.InvariantCulture), "--terminate_after_timed");
        if (stop.IsCompleted) { throw new OperationCanceledException(); }
        using var process = Process.Start(start) ?? throw new IOException("Không thể mở trình thu khung hình.");
        _ = process.SafeHandle;
        var startedAt = Stopwatch.GetTimestamp();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(captureSeconds + 8));
        var header = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var read = GamingTraceReader.ReadAsync(process.StandardOutput, target.ProcessId, () => header.TrySetResult(), deadline.Token);
        var stderr = ReadErrorAsync(process.StandardError, deadline.Token);
        var exit = process.WaitForExitAsync(deadline.Token);
        var stopped = false;
        var cleanupConfirmed = true;
        try
        {
            var first = await Task.WhenAny(exit, read, stop).ConfigureAwait(false);
            if (!process.HasExited && first != exit)
            {
                stopped = first == stop;
                cleanupConfirmed = await StopAsync(binary, session, process, header.Task).ConfigureAwait(false);
            }
            await exit.ConfigureAwait(false);
            var trace = await read.ConfigureAwait(false);
            var error = await stderr.ConfigureAwait(false);
            if (!cleanupConfirmed) { throw new IOException("Chưa xác nhận phiên ETW đã đóng. Hãy kiểm tra trước khi thu lại."); }
            if (error.Contains("failed to start trace session: access denied.", StringComparison.OrdinalIgnoreCase))
            { throw new UnauthorizedAccessException("Windows từ chối phiên ETW. Cần quyền ghi phiên hiệu năng do quản trị viên cấp."); }
            if (process.ExitCode != 0)
            { throw new IOException($"Trình thu khung hình kết thúc với mã {process.ExitCode}."); }
            var state = trace.LimitReached ? "Đã chạm giới hạn 120.000 dòng." :
                trace.Rows == 0 ? "Chưa nhận khung hình. Kiểm tra game đang chạy và được Windows theo dõi." :
                stopped ? "Đã dừng thu." : "Đã kết thúc thu.";
            return new(ApplyFinalLoss(trace, error), startedAt, Stopwatch.GetTimestamp(), $"{state} Intel PresentMon {Version}.");
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            if (!process.HasExited) { await StopAsync(binary, session, process, header.Task).ConfigureAwait(false); }
            throw new IOException("Phiên thu quá thời hạn. Việc dọn phiên ETW cần được xác nhận.");
        }
        finally
        {
            await deadline.CancelAsync().ConfigureAwait(false);
            await DrainAsync(read, stderr, exit).ConfigureAwait(false);
        }
    }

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
            if (!owner.HasExited) { owner.Kill(); }
            try { await owner.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
            catch (TimeoutException) { }
            return false;
        }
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

    internal static GamingTrace ApplyFinalLoss(GamingTrace trace, string diagnostic)
    {
        var events = FinalCount(diagnostic, " ETW events were lost.") ?? trace.EventsLost;
        var buffers = FinalCount(diagnostic, " ETW buffers were lost.") ?? trace.BuffersLost;
        var overflow = FinalCount(diagnostic, " overflowed present events detected.") ?? trace.OverflowedPresents;
        var unlocated = events > (trace.EventsLost ?? 0) || buffers > (trace.BuffersLost ?? 0) || overflow > (trace.OverflowedPresents ?? 0);
        if (unlocated)
        {
            // No timestamp identifies the missing intervals. Show points without joining them or counting stutter across them.
            foreach (var series in trace.Streams)
            {
                for (var i = 0; i < series.Frames.Length; i++) { series.Frames[i] = series.Frames[i] with { GapBefore = true }; }
            }
        }
        return trace with { EventsLost = events, BuffersLost = buffers, OverflowedPresents = overflow, UnlocatedLoss = unlocated };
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

    private static async Task DrainAsync(params Task[] pending)
    {
        try { await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
        catch (Exception error) when (error is IOException or InvalidDataException or OperationCanceledException or TimeoutException or InvalidOperationException) { }
    }
}

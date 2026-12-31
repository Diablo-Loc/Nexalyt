using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nexalyt.Contracts;
using Nexalyt.Latency;
namespace Nexalyt.Desktop;

// Owns only the exact catalogued helper it starts. Cancellation closes its pipe;
// the helper retires its own trace. Never kill, attach or take over another session.
internal static class LatencyCapture
{
    private static readonly JsonSerializerOptions JsonOptions = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 8 };
    internal static async Task<LatencyReport> RunAsync(Action<string> status, CancellationToken cancel, int durationSeconds = LatencyProtocol.DurationSeconds, bool gaming = false, Action<bool>? readySignal = null)
    {
        if (!LatencyProtocol.IsDuration(durationSeconds)) { throw new ArgumentOutOfRangeException(nameof(durationSeconds)); }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        using var trusted = LatencyTrust.Verify();
        using var parent = Process.GetCurrentProcess();
        var nonce = Guid.NewGuid();
        using var pipe = new NamedPipeServerStream(LatencyProtocol.SessionName(nonce), PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 4096, 4096);
        var start = new ProcessStartInfo(LatencyTrust.Helper) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(LatencyTrust.Helper)! };
        start.ArgumentList.Add(nonce.ToString("N")); start.ArgumentList.Add(parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        cancel.ThrowIfCancellationRequested(); status("Đang chờ xác nhận UAC…");
        using var child = await Task.Run(() => Process.Start(start) ?? throw new IOException("LatencyHelperMissing"));
        try
        {
            // Leave cold launch headroom outside the helper's ten-second handshake.
            // The actual trace duration and its stop receipt deadline do not change.
            using var bootstrap = CancellationTokenSource.CreateLinkedTokenSource(cancel); bootstrap.CancelAfter(TimeSpan.FromSeconds(15));
            await pipe.WaitForConnectionAsync(bootstrap.Token);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("LatencyPeerRejected"); }
            var command = gaming ? LatencyProtocol.GamingCommand() : LatencyProtocol.StartCommand(durationSeconds);
            await pipe.WriteAsync(command, bootstrap.Token); await pipe.FlushAsync(bootstrap.Token);
            var ready = new byte[1]; await pipe.ReadExactlyAsync(ready, bootstrap.Token);
            bootstrap.CancelAfter(Timeout.InfiniteTimeSpan);
            if (ready[0] is not (0x52 or 0x45)) { throw new InvalidDataException("LatencyHandshakeRejected"); }
            readySignal?.Invoke(ready[0] == 0x52);
            status(ready[0] == 0x52 ? "Đang đo DPC / ISR và hard page fault · tối đa " + durationSeconds + " giây…" : "Không khởi tạo được nguồn đo · đang chờ bộ thu đóng…");
            var result = await ReadWithStopAsync(pipe, nonce, cancel, durationSeconds);
            if (result.RequestedDurationSeconds != durationSeconds || (result.Gaming is not null) != gaming) { throw new InvalidDataException("LatencyDurationMismatch"); }
            status("Đang xác nhận bộ thu đã thoát…");
            await child.WaitForExitAsync(CancellationToken.None);
            if (child.ExitCode != 0 || !result.SessionStopped) { throw new IOException("LatencyCleanupUnconfirmed"); }
            return result;
        }
        finally
        {
            // EOF cancels only this authenticated helper. Keep held child/deployment
            // ownership through normal exit, including timeout or a malformed frame.
            pipe.Dispose();
            if (!child.HasExited) { status("Đang dừng bộ thu · chờ xác nhận đóng phiên đo…"); await child.WaitForExitAsync(CancellationToken.None); }
        }
    }
    private static async Task SendCancelAsync(Stream pipe)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await pipe.WriteAsync(new byte[] { 0x43 }, timeout.Token); await pipe.FlushAsync(timeout.Token); }
        catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException) { }
    }
    internal static async Task<LatencyReport> ReadWithStopAsync(Stream stream, Guid nonce, CancellationToken cancel, int durationSeconds = LatencyProtocol.DurationSeconds)
    {
        if (!LatencyProtocol.IsDuration(durationSeconds)) { throw new ArgumentOutOfRangeException(nameof(durationSeconds)); }
        // Operator cancellation requests retirement but retains the partial result
        // and cleanup receipt. The read deadline remains independent of that request.
        var stopRequest = Task.CompletedTask;
        using var requested = cancel.Register(() => stopRequest = SendCancelAsync(stream));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(durationSeconds + 15));
        try { return await ReadResultAsync(stream, nonce, deadline.Token); }
        finally { requested.Dispose(); await stopRequest; }
    }
    internal static async Task<LatencyReport> ReadResultAsync(Stream stream, Guid nonce, CancellationToken token)
    {
        var header = new byte[4]; await stream.ReadExactlyAsync(header, token);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is < 2 or > LatencyProtocol.MaximumWireBytes) { throw new InvalidDataException("LatencyFrameRejected"); }
        var payload = new byte[length]; await stream.ReadExactlyAsync(payload, token);
        var report = JsonSerializer.Deserialize<LatencyReport>(payload, JsonOptions) ?? throw new InvalidDataException("LatencyFrameEmpty");
        LatencyProtocol.Validate(report, nonce); return report;
    }
}

using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using Nexalyt.Contracts;
using Nexalyt.Latency;
namespace Nexalyt.LatencyHost;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Length != 3 || !Guid.TryParseExact(args[0], "N", out var nonce) || nonce == Guid.Empty ||
                !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parentId) || parentId <= 0 ||
                !long.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) || ticks <= 0 ||
                !string.Equals(Environment.ProcessPath, LatencyTrust.Helper, StringComparison.OrdinalIgnoreCase)) { return 2; }
            using var identity = WindowsIdentity.GetCurrent();
            if (identity.IsSystem || !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { return 3; }
            using var deployment = LatencyTrust.Verify();
            using var parent = Process.GetProcessById(parentId);
            if (parent.HasExited || parent.StartTime.ToUniversalTime().Ticks != ticks ||
                !string.Equals(parent.MainModule?.FileName, LatencyTrust.Ui, StringComparison.OrdinalIgnoreCase)) { return 4; }
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var pipe = new NamedPipeClientStream(".", LatencyProtocol.SessionName(nonce), PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(deadline.Token).ConfigureAwait(false);
            if (!LatencySessionLease.IsParent(pipe.SafePipeHandle, parentId)) { return 5; }
            var command = new byte[5]; await pipe.ReadExactlyAsync(command, deadline.Token).ConfigureAwait(false);
            var gaming = command.AsSpan().SequenceEqual(LatencyProtocol.GamingCommand());
            var durationSeconds = gaming ? LatencyProtocol.MaximumDurationSeconds : LatencyProtocol.ReadStartCommand(command);
            using var stop = new CancellationTokenSource();
            using var control = new CancellationTokenSource();
            var cancellation = ReadCancelAsync(pipe, stop, control.Token);
            try
            {
                var acknowledged = false;
                var report = await KernelLatencyCollector.RunAsync(nonce, parent, () => { pipe.WriteByte(0x52); acknowledged = true; }, stop.Token, durationSeconds, gaming).ConfigureAwait(false);
                if (!acknowledged) { pipe.WriteByte(0x45); }
                LatencyProtocol.Validate(report, nonce);
                var payload = LatencyProtocol.Encode(report);
                if (payload.Length is < 2 or > LatencyProtocol.MaximumWireBytes) { return 7; }
                var length = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(length, payload.Length);
                using var output = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await pipe.WriteAsync(length, output.Token).ConfigureAwait(false); await pipe.WriteAsync(payload, output.Token).ConfigureAwait(false); await pipe.FlushAsync(output.Token).ConfigureAwait(false);
                return report.SessionStopped ? 0 : 8;
            }
            finally { control.Cancel(); await cancellation.ConfigureAwait(false); }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or OperationCanceledException or System.Security.SecurityException or JsonException)
        { return 9; }
    }
    private static async Task ReadCancelAsync(PipeStream pipe, CancellationTokenSource stop, CancellationToken token)
    {
        var input = new byte[1];
        try
        {
            _ = await pipe.ReadAsync(input, token).ConfigureAwait(false);
            stop.Cancel(); // EOF, cancellation or invalid control ends only this measurement.
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (IOException) { stop.Cancel(); }
    }
}

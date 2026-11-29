using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;

namespace Nexalyt.Desktop;

internal static class PortableSensorSession
{
    internal static bool Available => typeof(PortableSensorSession).Assembly.GetManifestResourceInfo("Nexalyt.ProductSensors.sha256") is not null;
    internal static async Task RunAsync(bool elevated, Func<PortableSensorFrame, Task> publish, CancellationToken token)
    {
        var directory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "sensors"));
        var root = Path.GetDirectoryName(directory)!;
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new IOException("SensorIdentityUnavailable");
        using var resource = typeof(PortableSensorSession).Assembly.GetManifestResourceStream("Nexalyt.ProductSensors.sha256")
            ?? throw new IOException("SensorDeploymentMissing");
        using var reader = new StreamReader(resource);
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is { } line)
        {
            var pair = line.Split('|');
            if (hashes.Count >= 32 || pair.Length != 2 || Path.GetFileName(pair[0]) != pair[0] || pair[0].Contains(':', StringComparison.Ordinal) ||
                pair[1].Length != 64 || !hashes.TryAdd(pair[0], pair[1])) { throw new IOException("SensorCatalogInvalid"); }
        }
        if (!hashes.ContainsKey("Nexalyt.SensorHost.exe") || !hashes.ContainsKey("LibreHardwareMonitorLib.dll")) { throw new IOException("SensorCatalogIncomplete"); }
        DevelopmentLab.CheckPath(directory, root, user);
        var leases = new List<FileStream>();
        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            { if (Directory.Exists(entry) || !hashes.ContainsKey(Path.GetFileName(entry))) { throw new IOException("SensorDeploymentUnexpectedEntry"); } }
            foreach (var (name, digest) in hashes)
            {
                var path = Path.Combine(directory, name);
                DevelopmentLab.CheckPath(path, root, user);
                var lease = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                leases.Add(lease);
                if (lease.Length is < 1 or > 16 * 1024 * 1024 || !CryptographicOperations.FixedTimeEquals(
                    await SHA256.HashDataAsync(lease, token).ConfigureAwait(false), Convert.FromHexString(digest)))
                { throw new IOException("SensorArtifactMismatch"); }
            }
            var pipeName = "Nexalyt-Sensors-" + Guid.NewGuid().ToString("N");
            using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var cancellation = token.Register(static state => ((NamedPipeServerStream)state!).Dispose(), pipe);
            var start = new ProcessStartInfo(Path.Combine(directory, "Nexalyt.SensorHost.exe"))
            {
                Arguments = pipeName + " " + Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
                WorkingDirectory = directory, UseShellExecute = elevated, CreateNoWindow = !elevated,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            if (elevated) { start.Verb = "runas"; }
            token.ThrowIfCancellationRequested();
            using var helper = Process.Start(start) ?? throw new IOException("SensorHelperLaunchFailed");
            Exception? failure = null;
            try
            {
                using var connect = CancellationTokenSource.CreateLinkedTokenSource(token);
                connect.CancelAfter(TimeSpan.FromSeconds(8));
                await pipe.WaitForConnectionAsync(connect.Token).ConfigureAwait(false);
                if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, helper.Id)) { throw new IOException("SensorPeerRejected"); }
                var input = new FrameReader(pipe);
                long sequence = 0, qpc = 0, cpu = 0;
                while (!token.IsCancellationRequested)
                {
                    using var read = CancellationTokenSource.CreateLinkedTokenSource(token);
                    read.CancelAfter(TimeSpan.FromSeconds(8));
                    var bytes = await input.ReadAsync(read.Token).ConfigureAwait(false);
                    using var envelope = JsonDocument.Parse(bytes);
                    if (envelope.RootElement.TryGetProperty("Error", out var sourceError))
                    {
                        var code = sourceError.GetString();
                        if (code is not { Length: > 0 and <= 80 } || !code.All(char.IsAsciiLetter)) { throw new IOException("SensorSourceFailure"); }
                        throw new IOException("SensorSource" + code);
                    }
                    var frame = JsonSerializer.Deserialize<PortableSensorFrame>(bytes.Span, PortableSensorProtocol.Json)
                        ?? throw new IOException("SensorFrameMissing");
                    var now = Stopwatch.GetTimestamp();
                    if (!PortableSensorProtocol.IsValid(frame, sequence, qpc, cpu, now))
                    { throw new IOException("SensorFrameRejected" + PortableSensorProtocol.Failure(frame, sequence, qpc, cpu, now)); }
                    if (frame.Elevated != elevated) { throw new IOException("SensorFrameRejectedElevation"); }
                    if (Stopwatch.GetElapsedTime(frame.SourceQpc, now) > TimeSpan.FromSeconds(8)) { throw new IOException("SensorFrameRejectedStale"); }
                    sequence++;
                    qpc = frame.SourceQpc; cpu = frame.CpuMs;
                    await publish(frame).ConfigureAwait(false);
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException) { failure = error; }
            finally
            {
                pipe.Dispose();
                var retirement = await RetireAsync(helper).ConfigureAwait(false);
                if (retirement is { Message: "SensorHelperExitUnconfirmed" or "SensorHelperForcedExit" } || failure is null) { failure = retirement; }
            }
            if (failure is not null) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure); }
        }
        finally { foreach (var lease in leases) { await lease.DisposeAsync().ConfigureAwait(false); } }
    }

    // The caller owns the stream and the unchanged eight-second whole-frame deadline.
    // Preserve coalesced following frames and exact UTF-8 bytes; never decimate samples.
    // Returned memory is valid until the next read (the caller parses/disposes it first).
    internal sealed class FrameReader(Stream stream)
    {
        private readonly byte[] _input = new byte[16 * 1024];
        private readonly byte[] _frame = new byte[PortableSensorProtocol.MaximumBytes];
        private int _position, _available;
        internal async ValueTask<ReadOnlyMemory<byte>> ReadAsync(CancellationToken token)
        {
            var length = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (_position == _available)
                {
                    _available = await stream.ReadAsync(_input, token).ConfigureAwait(false);
                    _position = 0;
                    if (_available == 0) { throw new IOException(length == 0 ? "SensorHelperStopped" : "SensorFrameTruncated"); }
                }
                var newline = _input.AsSpan(_position, _available - _position).IndexOf((byte)'\n');
                var count = newline < 0 ? _available - _position : newline;
                if (count > _frame.Length - length) { throw new IOException("SensorFrameLimit"); }
                _input.AsSpan(_position, count).CopyTo(_frame.AsSpan(length));
                length += count;
                _position += count + (newline < 0 ? 0 : 1);
                if (newline >= 0) { return _frame.AsMemory(0, length); }
            }
        }
    }

    private static async Task<IOException?> RetireAsync(Process helper)
    {
        try
        {
            // Only this held read-only helper can be retired; no process-name/tree termination.
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await helper.WaitForExitAsync(shutdown.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                if (!helper.HasExited) { helper.Kill(); }
                using var killed = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await helper.WaitForExitAsync(killed.Token).ConfigureAwait(false);
                return new IOException("SensorHelperForcedExit");
            }
            return helper.ExitCode == 0 ? null : new IOException("SensorHelperExit" + helper.ExitCode.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
        { return new IOException("SensorHelperExitUnconfirmed", error); }
    }
}

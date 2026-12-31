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
    private static string DirectoryPath => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "sensors"));

    // Broker resolves and verifies its own fixed installation. No path or command line crosses the pipe.
    internal static async Task<Process> StartVerifiedAsync(AdministrationSession.Launch launch, int parent, CancellationToken token)
    {
        if (parent <= 0 || !AdministrationSession.Allowed(launch) || !AdministrationSession.IsMonitor(launch.Mode) ||
            launch.Mode == AdministrationSession.Acer && ReleaseDistribution.ParseVersion(ReleaseDistribution.CurrentVersion) is not { Rc: not null })
        { throw new IOException("SensorLaunchRejected"); }
        var directory = DirectoryPath;
        if (!string.Equals(directory, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nexalyt", "sensors"),
            StringComparison.OrdinalIgnoreCase)) { throw new IOException("SensorDeploymentRejected"); }
        var leases = new List<FileStream>();
        try
        {
            await VerifyAsync(directory, leases, token).ConfigureAwait(false);
            var start = new ProcessStartInfo(Path.Combine(directory, "Nexalyt.SensorHost.exe"))
            {
                WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            };
            start.ArgumentList.Add("Nexalyt-Sensors-" + launch.Nonce.ToString("N"));
            start.ArgumentList.Add(parent.ToString(CultureInfo.InvariantCulture));
            if (launch.Mode == AdministrationSession.Acer) { start.ArgumentList.Add("--acer-board"); }
            token.ThrowIfCancellationRequested();
            return Process.Start(start) ?? throw new IOException("SensorHelperLaunchFailed");
        }
        finally { foreach (var lease in leases) { await lease.DisposeAsync().ConfigureAwait(false); } }
    }

    private static async Task VerifyAsync(string directory, List<FileStream> leases, CancellationToken token)
    {
        var root = Path.GetDirectoryName(directory)!;
        // No trust in user-writable binaries across an elevation boundary.
        var user = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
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
    }

    internal static Task RunAsync(Func<PortableSensorFrame, Task> publish, CancellationToken token) =>
        RunCoreAsync(publish, null, token);

    internal static Task RunBoardAsync(Func<AcerSensorSnapshot.Packet, Task> publish, CancellationToken token) =>
        RunCoreAsync(null, publish, token);

    private static async Task RunCoreAsync(Func<PortableSensorFrame, Task>? publish,
        Func<AcerSensorSnapshot.Packet, Task>? board, CancellationToken token)
    {
        var leases = new List<FileStream>();
        try
        {
            await VerifyAsync(DirectoryPath, leases, token).ConfigureAwait(false);
            var nonce = Guid.NewGuid();
            var pipeName = "Nexalyt-Sensors-" + nonce.ToString("N");
            using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var cancellation = token.Register(static state => ((NamedPipeServerStream)state!).Dispose(), pipe);
            using var helper = await AdministrationSession.StartMonitorAsync(board is not null, nonce, token).ConfigureAwait(false);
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
                    if (board is not null)
                    {
                        if (bytes.Length > 1536) { throw new IOException("AcerFrameTooLarge"); }
                        var packet = JsonSerializer.Deserialize<AcerSensorSnapshot.Packet>(bytes.Span, PortableSensorProtocol.Json);
                        var received = Stopwatch.GetTimestamp();
                        if (packet is null || !AcerSensorSnapshot.ValidPacket(packet, sequence, qpc, cpu, received) ||
                            Stopwatch.GetElapsedTime(packet.SourceQpc, received) > TimeSpan.FromSeconds(4))
                        { throw new IOException("AcerFrameInvalid"); }
                        sequence++; qpc = packet.SourceQpc; cpu = packet.CpuMs;
                        await board(packet).ConfigureAwait(false);
                        continue;
                    }
                    var frame = JsonSerializer.Deserialize<PortableSensorFrame>(bytes.Span, PortableSensorProtocol.Json)
                        ?? throw new IOException("SensorFrameMissing");
                    var now = Stopwatch.GetTimestamp();
                    if (!PortableSensorProtocol.IsValid(frame, sequence, qpc, cpu, now))
                    { throw new IOException("SensorFrameRejected" + PortableSensorProtocol.Failure(frame, sequence, qpc, cpu, now)); }
                    if (!frame.Elevated) { throw new IOException("SensorFrameRejectedElevation"); }
                    if (Stopwatch.GetElapsedTime(frame.SourceQpc, now) > TimeSpan.FromSeconds(8)) { throw new IOException("SensorFrameRejectedStale"); }
                    sequence++;
                    qpc = frame.SourceQpc; cpu = frame.CpuMs;
                    await publish!(frame).ConfigureAwait(false);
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
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await AdministrationSession.WaitForHelperExitAsync(helper, shutdown.Token).ConfigureAwait(false);
            var exit = AdministrationSession.HelperExitCode(helper);
            return exit == 0 ? null : new IOException("SensorHelperExit" + exit.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            // Broker idle expiry can lose the exit code even when the verified child
            // has already stopped. Distinguish that from an outstanding process.
            try
            {
                for (var attempt = 0; attempt < 40; attempt++)
                {
                    if (helper.WaitForExit(0)) { return new IOException("SensorHelperExitCodeUnavailable", error); }
                    await Task.Delay(100).ConfigureAwait(false);
                }
            }
            catch (Exception waitError) when (waitError is InvalidOperationException or System.ComponentModel.Win32Exception)
            { return new IOException("SensorHelperExitUnconfirmed", waitError); }
            return new IOException("SensorHelperExitUnconfirmed", error);
        }
    }
}

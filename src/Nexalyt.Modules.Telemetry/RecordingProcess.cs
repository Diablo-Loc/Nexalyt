using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace Nexalyt.Modules.Telemetry;

// Exactly one held child. No PID/name/tree discovery,automatic replacement or shell command.
[SupportedOSPlatform("windows")]
internal sealed class RecordingProcess
{
    private readonly CollectorDeployment? _deployment;
    private readonly string _executable, _hash, _root;
    private readonly string? _fixture;
    private FileStream[] _leases = [];
    private Process? _process;
    private Task? _pendingIo, _stderr, _stdout;
    private Task? _lateCleanup;
    private int _exchangeBusy;
    private bool _killAttempted, _cleanupPending, _unexpectedOutput;
    private readonly object _resourceGate = new();
    private (TimeSpan CpuTime, long WorkingSetBytes, long PrivateBytes, int Handles)? _resources;
    internal (TimeSpan CpuTime, long WorkingSetBytes, long PrivateBytes, int Handles)? Resources { get { lock (_resourceGate) { return _resources; } } }
    private readonly object _stopGate = new();
    private Task<bool>? _stopTask;
    internal RecordingProcess(CollectorDeployment deployment, string root)
    { _deployment = deployment; _executable = deployment.Executable; _hash = deployment.ExecutableHash; _root = root; _ = RecordingFileBoundary.ParseRoot(root); }
    // Internal harmless fixture path only. Production always requires all7reviewed artifacts.
    internal RecordingProcess(string executable, string hash, string root, string fixture)
    { _executable = CollectorDeployment.ValidateExecutablePath(executable); _hash = hash; _root = root; _fixture = fixture; }
    internal bool CleanupPending => _cleanupPending;
    internal bool NormalExit => !_killAttempted && !_unexpectedOutput && !_cleanupPending && ExitCode == 0;
    internal int? ExitCode { get; private set; }

    internal async Task StartAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_pendingIo is not null || _process is not null) { throw new InvalidOperationException("StorageAlreadyStarted"); }
        _cleanupPending = true;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(10));
        _pendingIo = Task.Run(() => StartCoreAsync(timeout.Token), CancellationToken.None);
        try { await _pendingIo.WaitAsync(timeout.Token).ConfigureAwait(false); }
        catch
        {
            // If OS process creation itself is delayed,retain ownership and clean that exact eventual child.
            _lateCleanup = CleanupAfterStartAsync(_pendingIo);
            throw;
        }
    }
    private async Task CleanupAfterStartAsync(Task startup)
    {
        try { await startup.ConfigureAwait(false); } catch (Exception error) when (error is not OutOfMemoryException) { }
        await StopAsync(abort: true).ConfigureAwait(false);
    }
    private async Task StartCoreAsync(CancellationToken token)
    {
        if (_deployment is not null) { _leases = await _deployment.OpenVerifiedAsync(token).ConfigureAwait(false); }
        else
        {
            CollectorDeployment.RejectReparsePath(_executable);
            var held = new FileStream(_executable, FileMode.Open, FileAccess.Read, FileShare.Read); _leases = [held];
            if (!Convert.ToHexString(await SHA256.HashDataAsync(held, token).ConfigureAwait(false)).Equals(_hash, StringComparison.Ordinal))
            { throw new InvalidDataException("StorageArtifactMismatch"); }
        }
        token.ThrowIfCancellationRequested();
        var nonce = Guid.NewGuid(); var start = new ProcessStartInfo(_executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(_executable)!
        };
        start.ArgumentList.Add("--recording-worker"); start.Environment.Clear();
        foreach (var key in new[] { "SystemRoot", "WINDIR", "SystemDrive", "USERPROFILE", "ProgramFiles", "ProgramW6432", "ProgramFiles(x86)", "TEMP", "TMP" })
        { if (Environment.GetEnvironmentVariable(key) is { } value) { start.Environment[key] = value; } }
        start.Environment["PATH"] = Path.Combine(Environment.GetEnvironmentVariable("SystemRoot")!, "System32");
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment[CollectorWorker.StartupEnvironmentVariable] = nonce.ToString("N");
        start.Environment[RecordingProtocol.RootEnvironment] = _root;
        if (_fixture is not null) { start.Environment["NEXALYT_RECORDING_FIXTURE"] = _fixture; }
        _process = Process.Start(start) ?? throw new IOException("StorageStartFailed"); _ = _process.SafeHandle;
        _stderr = DrainEmptyAsync(_process.StandardError.BaseStream);
        token.ThrowIfCancellationRequested();
        var hello = new CollectorProtocol.Startup(1, nonce, RecordingProtocol.Provider);
        await CollectorProtocol.WriteStartupAsync(_process.StandardInput.BaseStream, hello, token).ConfigureAwait(false);
        var reply = await CollectorProtocol.ReadStartupAsync(_process.StandardOutput.BaseStream, token).ConfigureAwait(false);
        if (reply != hello) { throw new InvalidDataException("StorageHandshakeInvalid"); }
        token.ThrowIfCancellationRequested(); CaptureResources(ended: false);
    }
    internal async Task<RecordingProtocol.Reply> ExchangeAsync(RecordingProtocol.Command command, CancellationToken token)
    {
        RecordingProtocol.Validate(command);
        if (Interlocked.CompareExchange(ref _exchangeBusy, 1, 0) != 0) { throw new InvalidOperationException("StorageExchangeBusy"); }
        try
        {
            if (_process is null || _process.HasExited || _pendingIo is { IsCompleted: false }) { throw new IOException("StorageUnavailable"); }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(RecordingProtocol.Budget(command.Op));
            var work = ExchangeCoreAsync(command, timeout.Token); _pendingIo = work;
            var reply = await work.WaitAsync(timeout.Token).ConfigureAwait(false);
            if (reply.Version != 1 || reply.RequestId != command.RequestId || !Enum.IsDefined(reply.Error) || !Enum.IsDefined(reply.ReadState) ||
                !Enum.IsDefined(reply.WriterState) || !Enum.IsDefined(reply.DeleteState) ||
                reply.BoundaryCode is { } code && !Enum.IsDefined(code) || reply.BoundaryStage is { } stage && !Enum.IsDefined(stage) || reply.Items is { Length: > RecordingProtocol.PageSize } ||
                reply.Items?.Any(item => item is null || !item.Valid) == true || reply.Frame is { Length: 0 or > RecordingCodec.MaximumPayload } ||
                reply.Committed is < 0 or > InMemoryHistoryBuffer.MaximumFrames || reply.FrameCount is < 0 or > InMemoryHistoryBuffer.MaximumFrames)
            { throw new InvalidDataException("StorageReplyInvalid"); }
            CaptureResources(ended: false); return reply;
        }
        finally { Volatile.Write(ref _exchangeBusy, 0); }
    }
    private async Task<RecordingProtocol.Reply> ExchangeCoreAsync(RecordingProtocol.Command command, CancellationToken token)
    {
        await RecordingProtocol.WriteCommandAsync(_process!.StandardInput.BaseStream, command, token).ConfigureAwait(false);
        return await RecordingProtocol.ReadReplyAsync(_process.StandardOutput.BaseStream, token).ConfigureAwait(false);
    }
    internal Task<bool> StopAsync(bool abort)
    {
        lock (_stopGate)
        {
            if (_stopTask is { IsCompleted: false }) { return _stopTask; }
            _stopTask = StopCoreAsync(abort); return _stopTask;
        }
    }
    private async Task<bool> StopCoreAsync(bool abort)
    {
        if (_pendingIo is { IsCompleted: false })
        {
            if (_process is null) { return false; } // Delayed startup remains owned by the tracked late-cleanup task.
            abort = true;
        }
        if (_process is { } process)
        {
            if (!abort && !process.HasExited)
            {
                try
                {
                    var reply = await ExchangeAsync(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Close), default).ConfigureAwait(false);
                    if (reply.Error != RecordingStoreError.None) { abort = true; }
                }
                catch (Exception error) when (error is not OutOfMemoryException) { abort = true; }
            }
            if (abort && !process.HasExited && !_killAttempted)
            {
                _killAttempted = true;
                try { process.Kill(entireProcessTree: false); }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
            }
            try
            {
                process.StandardInput.Close();
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                ExitCode = process.ExitCode; CaptureResources(ended: true);
                if (_pendingIo is { } pending)
                { try { await pending.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); } catch (Exception error) when (pending.IsCompleted && error is not OutOfMemoryException) { } }
                _stdout ??= DrainEmptyAsync(process.StandardOutput.BaseStream);
                await Task.WhenAll(_stdout, _stderr ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (Exception error) when (error is not OutOfMemoryException) { return false; }
            process.Dispose(); _process = null;
        }
        foreach (var lease in _leases) { lease.Dispose(); }
        _leases = [];
        _cleanupPending = false;
        return true;
    }
    private void CaptureResources(bool ended)
    {
        if (_process is not { } process) { return; }
        try
        {
            process.Refresh(); var cpu = process.TotalProcessorTime;
            lock (_resourceGate) { _resources = (cpu, ended ? 0 : process.WorkingSet64, ended ? 0 : process.PrivateMemorySize64, ended ? 0 : process.HandleCount); }
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            if (ended) { lock (_resourceGate) { _resources = (_resources?.CpuTime ?? TimeSpan.Zero, 0, 0, 0); } }
        }
    }
    private async Task DrainEmptyAsync(Stream source)
    {
        var buffer = new byte[4096]; var total = 0;
        while (true)
        {
            var count = await source.ReadAsync(buffer).ConfigureAwait(false); if (count == 0) { return; }
            Volatile.Write(ref _unexpectedOutput, true); total += count;
            if (total > CollectorProtocol.MaximumMessageBytes) { throw new InvalidDataException("StorageUnexpectedOutputLimit"); }
        }
    }
}

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Security.Cryptography;
using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

// ADR0015: dormant, statically composed owned-child transport. Desktop stays inactive.
// This is fault containment, NOT an OS security sandbox or a guarantee that Windows can terminate a kernel hang.
public sealed class IsolatedObservationProvider : IObservationProvider, IAsyncDisposable, IGpuInventoryProvider, IPerformanceCounterSnapshotProvider, IStorageHealthSnapshotProvider
{
    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(5);
    private readonly object _gate = new();
    private readonly string _executable;
    private readonly byte[] _expectedHash;
    private readonly CollectorDeployment? _deployment;
    private FileStream[]? _artifacts;
    private Task? _startup;
    private readonly TimeSpan _readTimeout;
    private readonly TimeSpan? _startupTimeout;
    private readonly bool _enableStorageHealth;
    private StorageHealthSnapshot? _storageHealth;
    private readonly bool _enableGpuInventory;
    private readonly bool _enablePerformanceCounters;
    private PerformanceCounterSnapshot? _performanceCounters;
    private (long Sequence, long CaptureCompleted)? _previousCounters;
    private readonly CollectorProfile? _profile;
    private GpuInventorySnapshot? _gpuInventory;
    private readonly CancellationTokenSource _stop = new();
    private readonly ReadOnlyCollection<MetricCapability> _catalog;
    private Process? _process;
    private Task? _stderr;
    private Guid _workerReadRequest;
    private WorkerReadStage? _workerReadStage;
    public string? WorkerReadStage { get { lock (_gate) { return _workerReadStage?.ToString(); } } }
    private Task<CollectorProtocol.Reply>? _exchange;
    private TaskCompletionSource? _drained;
    private Task? _stopTask;
    private HistoryFrame? _previous;
    private bool _retired;
    private bool _cleanupPending;
    private int? _lastExitCode;
    private (string Stage, string Cause, double ElapsedMilliseconds, int? NativeErrorCode)? _lastReadFailure;
    private (TimeSpan CpuTime, long WorkingSetBytes, long PrivateBytes, int Handles)? _resources;

    public IsolatedObservationProvider(string executable, string sha256, string providerId,
        IReadOnlyList<MetricCapability> capabilities, TimeSpan readTimeout, bool enableGpuInventory = false, CollectorProfile? profile = null, bool enablePerformanceCounters = false, bool enableStorageHealth = false, TimeSpan? startupTimeout = null)
        : this(executable, sha256, providerId, capabilities, readTimeout, null, enableGpuInventory, profile, enablePerformanceCounters, enableStorageHealth, startupTimeout) { }

    public IsolatedObservationProvider(CollectorDeployment deployment, string providerId,
        IReadOnlyList<MetricCapability> capabilities, TimeSpan readTimeout, bool enableGpuInventory = false, CollectorProfile? profile = null, bool enablePerformanceCounters = false, bool enableStorageHealth = false, TimeSpan? startupTimeout = null)
        : this((deployment ?? throw new ArgumentNullException(nameof(deployment))).Executable,
            deployment.ExecutableHash, providerId, capabilities, readTimeout, deployment, enableGpuInventory, profile, enablePerformanceCounters, enableStorageHealth, startupTimeout)
    { }

    private IsolatedObservationProvider(string executable, string sha256, string providerId,
        IReadOnlyList<MetricCapability> capabilities, TimeSpan readTimeout, CollectorDeployment? deployment, bool enableGpuInventory, CollectorProfile? profile, bool enablePerformanceCounters, bool enableStorageHealth, TimeSpan? startupTimeout)
    {
        _executable = CollectorDeployment.ValidateExecutablePath(executable);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentNullException.ThrowIfNull(capabilities);
        if (deployment is null && Path.GetFileName(executable).Equals("Nexalyt.CollectorHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("CompleteDeploymentRequired", nameof(executable));
        }

        var capabilityCount = capabilities.Count;
        if (providerId.Length > 128 || readTimeout <= TimeSpan.Zero || readTimeout > TimeSpan.FromSeconds(30) ||
            capabilityCount is < 1 or > HistoryFrame.MaximumObservations)
        {
            throw new ArgumentException("Invalid collector bounds.");
        }

        if (sha256 is null || sha256.Length != SHA256.HashSizeInBytes * 2) { throw new ArgumentException("SHA256 required.", nameof(sha256)); }
        _expectedHash = Convert.FromHexString(sha256);
        // Use bounded indexed input, not a caller-defined enumerator that could yield indefinitely.
        var catalog = new MetricCapability[capabilityCount];
        for (var index = 0; index < catalog.Length; index++) { catalog[index] = capabilities[index]; }
        if (catalog.Any(item => item is null || item.MetricId.Length > 128 || item.Unit.Length > 32 ||
            item.Api.Length > 128 || item.Scope.Length > 128) ||
            catalog.Select(item => item.MetricId).Distinct(StringComparer.Ordinal).Count() != catalog.Length)
        {
            throw new ArgumentException("Invalid collector catalog.", nameof(capabilities));
        }

        _deployment = deployment;
        _catalog = Array.AsReadOnly(catalog);
        Id = providerId;
        _readTimeout = readTimeout;
        if (startupTimeout is { } budget && (budget <= TimeSpan.Zero || budget > TimeSpan.FromSeconds(10)))
        { throw new ArgumentOutOfRangeException(nameof(startupTimeout)); }
        _startupTimeout = startupTimeout;
        if (profile is not null && (deployment is null || providerId != (profile == CollectorProfile.IntelUhd ? CollectorProfile.IntelUhdProviderId : WindowsObservationProvider.ProviderId) ||
            enableGpuInventory != profile.IncludesDisplayInventory || !catalog.SequenceEqual(profile.Capabilities)))
        { throw new ArgumentException("CollectorProfileCatalogMismatch", nameof(profile)); }
        if ((deployment is not null && enablePerformanceCounters != (profile?.IncludesPerformanceCounters == true)) ||
            (profile is not null && enablePerformanceCounters != profile.IncludesPerformanceCounters))
        { throw new ArgumentException("CounterProfileOptInMismatch", nameof(enablePerformanceCounters)); }
        if ((deployment is not null && enableStorageHealth != (profile?.IncludesStorageHealth == true)) ||
            (profile is not null && enableStorageHealth != profile.IncludesStorageHealth))
        { throw new ArgumentException("StorageProfileOptInMismatch", nameof(enableStorageHealth)); }
        if ((profile?.IncludesNativeGpu == true) != (deployment?.HasGpuLibraries == true) ||
            (profile?.IncludesCardSensors == true) != (deployment?.HasCardSensorLibraries == true) ||
            (profile?.IncludesEnvironmentSensors == true) != (deployment?.HasEnvironmentSensorLibraries == true))
        { throw new ArgumentException("GpuLibraryOptInMismatch", nameof(profile)); }
        _enableStorageHealth = enableStorageHealth;
        _enablePerformanceCounters = enablePerformanceCounters;
        _enableGpuInventory = enableGpuInventory;
        _profile = profile;
    }

    public StorageHealthSnapshot? StorageHealth { get { lock (_gate) { return _retired ? null : _storageHealth; } } }
    public GpuInventorySnapshot? GpuInventory { get { lock (_gate) { return _retired ? null : _gpuInventory; } } }
    public PerformanceCounterSnapshot? PerformanceCounters { get { lock (_gate) { return _retired ? null : _performanceCounters; } } }
    public string Id { get; }
    public IReadOnlyList<MetricCapability> Capabilities => _catalog;
    public bool IsRetired { get { lock (_gate) { return _retired; } } }
    public bool CleanupPending { get { lock (_gate) { return _cleanupPending; } } }
    public int? LastExitCode { get { lock (_gate) { return _lastExitCode; } } }
    // Report a terminal outcome only. This owner never restarts or retries a read.
    public bool RetiredAfterTimeout
    {
        get
        {
            lock (_gate)
            {
                return _retired && !_cleanupPending && _resources is null && _stopTask?.IsCompletedSuccessfully == true &&
                    (_lastReadFailure?.Cause, _lastExitCode) is
                        ("DeadlineExceeded", 0 or -1 or 1 or CollectorWorker.DeadlineExitCode) or
                        ("IoFailure", CollectorWorker.DeadlineExitCode or CollectorWorker.IdleExitCode);
            }
        }
    }
    // One immutable diagnostic, fixed codes only; no exception text, paths, stderr or growing log.
    public (string Stage, string Cause, double ElapsedMilliseconds, int? NativeErrorCode)? LastReadFailure
    { get { lock (_gate) { return _lastReadFailure; } } }
    public (TimeSpan CpuTime, long WorkingSetBytes, long PrivateBytes, int Handles)? Resources { get { lock (_gate) { return _resources; } } }

    public ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (_retired) { throw new InvalidOperationException("CollectorSessionRetired"); }
            if (_drained is not null) { throw new InvalidOperationException("ObservationReadAlreadyInProgress"); }
            var drained = _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
            // Includes artifact checking and Process.Start: no synchronous startup/file I/O on the UI thread.
            return new(Task.Run(() => ReadCoreAsync(drained, cancellationToken)));
        }
    }

    private async Task<IReadOnlyList<MetricObservation>> ReadCoreAsync(TaskCompletionSource drained, CancellationToken caller)
    {
        var startupBudget = _process is null ? _startupTimeout : null;
        var timeout = new CancellationTokenSource(startupBudget ?? _readTimeout);
        var attempt = CancellationTokenSource.CreateLinkedTokenSource(caller, _stop.Token, timeout.Token);
        var token = attempt.Token;
        var started = Stopwatch.GetTimestamp();
        var stage = _process is null ? "ArtifactVerification" : "RequestExchange";
        Task<CollectorProtocol.Reply>? admittedExchange = null;
        try
        {
            if (_process is null)
            {
                CollectorProtocol.PrepareContracts(); token.ThrowIfCancellationRequested();
                if (_deployment is not null)
                {
                    _artifacts = await _deployment.OpenVerifiedAsync(token).ConfigureAwait(false);
                }
                else
                {
                    CollectorDeployment.RejectReparsePath(_executable);
                    var file = new FileStream(_executable, FileMode.Open, FileAccess.Read, FileShare.Read,
                        4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    _artifacts = [file];
                    var hash = await SHA256.HashDataAsync(file, token).ConfigureAwait(false);
                    if (!CryptographicOperations.FixedTimeEquals(hash, _expectedHash))
                    {
                        throw new InvalidDataException("CollectorArtifactMismatch");
                    }
                }

                token.ThrowIfCancellationRequested();
                var start = new ProcessStartInfo(_executable)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(_executable)!,
                };
                // No caller-supplied arguments, shell, elevation verb, or inherited credentials/configuration.
                start.Environment.Clear();
                foreach (var name in new[] { "SystemRoot", "WINDIR", "TEMP", "TMP" })
                {
                    if (Environment.GetEnvironmentVariable(name) is { } value) { start.Environment[name] = value; }
                }

                start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
                start.Environment["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = "false";
                if (_profile is { } profile)
                {
                    start.Environment[CollectorProfile.ProfileEnvironmentVariable] = profile.Name;
                    if (profile.IncludesNativeGpu)
                    {
                        start.Environment[CollectorProfile.NvidiaEnvironmentVariable] = _deployment!.EnablesNvidia ? "1" : "0";
                        if (_deployment.EnablesNvidia && _deployment.NvapiHash is { } nvapiHash)
                        { start.Environment[CollectorProfile.NvapiHashEnvironmentVariable] = nvapiHash; }
                    }
                    if (profile.NvmeSlot is { } slot) { start.Environment[CollectorProfile.NvmeSlotEnvironmentVariable] = slot.ToString(System.Globalization.CultureInfo.InvariantCulture); }
                    if (profile.VolumeRoot is { } root) { start.Environment[CollectorProfile.VolumeEnvironmentVariable] = root; }
                }
                var nonce = Guid.NewGuid();
                if (_deployment is not null) { start.Environment[CollectorWorker.StartupEnvironmentVariable] = nonce.ToString("N"); }
                stage = "ProcessStart";
                _process = Process.Start(start) ?? throw new IOException("CollectorStartFailed");
                lock (_gate) { _cleanupPending = true; }
                // Force and retain the process handle, never rediscover/kill by process name or reused PID.
                _ = _process.SafeHandle;
                _stderr = DrainWorkerStagesAsync(_process.StandardError.BaseStream, (request, phase) =>
                {
                    lock (_gate) { if (request == _workerReadRequest) { _workerReadStage = phase; } }
                }, _stop.Token);
                if (_deployment is not null)
                {
                    stage = "StartupHandshake";
                    _startup = StartSessionAsync(_process, new(CollectorProtocol.Version, nonce, Id), token);
                    await _startup.WaitAsync(token).ConfigureAwait(false);
                }
            }

            token.ThrowIfCancellationRequested();
            if (startupBudget is { } budget)
            {
                await BeginMeasurementDeadlineAsync(timeout, started, budget, _readTimeout, token).ConfigureAwait(false);
            }
            stage = "RequestExchange";
            var request = new CollectorProtocol.Request(CollectorProtocol.Version, Guid.NewGuid(), Id);
            lock (_gate) { _workerReadRequest = request.RequestId; _workerReadStage = null; }
            _exchange = admittedExchange = ExchangeAsync(_process, request, () => stage = "ReplyValidation", token, timeout.Token);
            var reply = await _exchange.WaitAsync(token).ConfigureAwait(false);
            stage = "ReplyValidation";
            if (reply.RequestId != request.RequestId ||
                HistoryFrame.TryCreate(reply.Observations, _catalog, out var frame) != HistoryResult.Accepted ||
                frame!.Observations[0].ProviderId != Id)
            {
                throw new InvalidDataException("CollectorProtocolViolation");
            }

            if (_previous is { } previous)
            {
                var first = frame.Observations[0];
                var old = previous.Observations[0];
                if (first.SessionId != old.SessionId || first.DeviceAlias != old.DeviceAlias || first.ProviderVersion != old.ProviderVersion ||
                    first.TimestampFrequency != old.TimestampFrequency || first.Sequence <= old.Sequence ||
                    first.DiscardedReadCount < old.DiscardedReadCount || frame.Observations.Where((item, index) =>
                        item.CaptureStarted < previous.Observations[index].CaptureCompleted).Any())
                {
                    throw new InvalidDataException("CollectorProtocolViolation");
                }
            }

            if (reply.GpuInventory is { } inventory && (!_enableGpuInventory || _gpuInventory is not null ||
                inventory.SessionId != frame.Observations[0].SessionId || inventory.ProviderId != Id ||
                inventory.TimestampFrequency != frame.Observations[0].TimestampFrequency || inventory.CaptureCompleted > frame.CaptureCompleted))
            { throw new InvalidDataException("CollectorProtocolViolation"); }

            if (reply.StorageHealth is { } health)
            {
                if (!_enableStorageHealth || _storageHealth is not null ||
                    _profile is not null && (health.IsWindowsVolume != _profile.IncludesWindowsVolumeHealth ||
                    (health.Observations[0].DeviceAlias == StorageHealthSnapshot.MappedNvmeAlias) != _profile.IncludesMappedNvme))
                { throw new InvalidDataException("CollectorStorageNotEnabledOrRepeated"); }
                CollectorProtocol.ValidateStorageHealthOwner(health, frame.Observations);
                var capture = health.Observations[0]; var now = DateTimeOffset.UtcNow;
                if (capture.TimestampFrequency != Stopwatch.Frequency || capture.CaptureCompleted > Stopwatch.GetTimestamp() ||
                    capture.Measurement.TimestampUtc > now || now - capture.Measurement.TimestampUtc > TimeSpan.FromSeconds(5) ||
                    (_profile?.NvmeSlot is { } slot && capture.DeviceAlias != "nvme-slot-" + slot))
                { throw new InvalidDataException("CollectorStorageTimelineRejected"); }
            }

            if (reply.PerformanceCounters is { } counters)
            {
                if (!_enablePerformanceCounters) { throw new InvalidDataException("CollectorCounterNotEnabled"); }
                if (counters.Readings.Any(item =>
                    PerformanceCounterReading.IsNativeGpu(item.Kind) && _profile?.IncludesNativeGpu != true ||
                    PerformanceCounterReading.IsNvidia(item.Kind) && _deployment?.EnablesNvidia != true ||
                    (item.AdapterName is not null || PerformanceCounterReading.IsCardSensor(item.Kind)) && _profile?.IncludesCardSensors != true ||
                    PerformanceCounterReading.IsEnvironmentSensor(item.Kind) && _profile?.IncludesEnvironmentSensors != true ||
                    PerformanceCounterReading.IsBatterySensor(item.Kind) && _profile?.IsIntegratedOverview != true ||
                    PerformanceCounterReading.IsCpuClockProbe(item.Kind) && _profile?.IncludesCpuClockProbe != true ||
                    PerformanceCounterReading.IsOverviewPdh(item.Kind) && _profile?.IncludesOverviewCounters != true))
                { throw new InvalidDataException("CollectorGpuSourceNotEnabled"); }
                CollectorProtocol.ValidateCounterOwner(counters, frame.Observations);
                var now = DateTimeOffset.UtcNow;
                if (counters.TimestampFrequency != Stopwatch.Frequency || counters.CaptureCompleted > Stopwatch.GetTimestamp() ||
                    counters.TimestampUtc > now || now - counters.TimestampUtc > TimeSpan.FromSeconds(5) ||
                    counters.Readings.Any(item => now - item.Measurement.TimestampUtc > TimeSpan.FromSeconds(5)) ||
                    (_previousCounters is { } previousCounters && (counters.Sequence <= previousCounters.Sequence || counters.CaptureStarted < previousCounters.CaptureCompleted)))
                { throw new InvalidDataException("CollectorCounterTimelineRejected"); }
            }

            (TimeSpan CpuTime, long WorkingSetBytes, long PrivateBytes, int Handles)? resources;
            try
            {
                _process.Refresh();
                resources = (_process.TotalProcessorTime, _process.WorkingSet64, _process.PrivateMemorySize64, _process.HandleCount);
            }
            catch (Exception diagnosticError) when (diagnosticError is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
            {
                resources = null;
            }
            lock (_gate)
            {
                token.ThrowIfCancellationRequested();
                caller.ThrowIfCancellationRequested();
                if (_retired) { throw new OperationCanceledException(_stop.Token); }
                _previous = frame;
                _gpuInventory ??= reply.GpuInventory;
                _storageHealth ??= reply.StorageHealth;
                _performanceCounters = reply.PerformanceCounters;
                if (reply.PerformanceCounters is not null) { _previousCounters = (reply.PerformanceCounters.Sequence, reply.PerformanceCounters.CaptureCompleted); }
                _resources = resources; // Diagnostics unavailable stays null, not a fabricated zero.
                return frame.Observations;
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            var cause = caller.IsCancellationRequested || _stop.IsCancellationRequested ? "Cancelled"
                : timeout.IsCancellationRequested ? "DeadlineExceeded"
                : error is InvalidDataException ? "ProtocolOrArtifactRejected"
                : error is System.ComponentModel.Win32Exception ? "ProcessStartFailed"
                : error is IOException ? "IoFailure" : "ReadFailed";
            lock (_gate)
            {
                _retired = true;
                _gpuInventory = null;
                _storageHealth = null;
                _performanceCounters = null; _previousCounters = null;
                _lastReadFailure = (stage, cause, Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    error is System.ComponentModel.Win32Exception nativeError ? nativeError.NativeErrorCode : null);
            }
            // Capture BEFORE cleanup; termination/drain time must not be mistaken for read time.
            // Never publish a partial/late response or restart after any admitted failure/cancel.
            await CleanupAsync(cancelledExchange: (caller.IsCancellationRequested || _stop.IsCancellationRequested) &&
                !timeout.IsCancellationRequested ? admittedExchange : null).ConfigureAwait(false);
            if (caller.IsCancellationRequested || _stop.IsCancellationRequested)
            {
                throw new OperationCanceledException("CollectorReadCancelled", caller.IsCancellationRequested ? caller : _stop.Token);
            }

            if (timeout.IsCancellationRequested) { throw new TimeoutException("CollectorReadTimedOut"); }
            throw new IOException(error is InvalidDataException ? "CollectorProtocolOrArtifactRejected" : "CollectorReadFailed");
        }
        finally
        {
            attempt.Dispose();
            timeout.Dispose();
            lock (_gate) { _drained = null; }
            drained.TrySetResult();
        }
    }

    // One explicit bootstrap-to-read transition;no additional timer,clock source or background work.
    internal static async Task BeginMeasurementDeadlineAsync(CancellationTokenSource timeout,
        long started, TimeSpan startupBudget, TimeSpan readBudget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // A delayed timer callback must not let late startup revive the measurement deadline.
        if (Stopwatch.GetElapsedTime(started) >= startupBudget)
        {
            await timeout.CancelAsync().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }
        timeout.CancelAfter(readBudget);
    }

    private static async Task StartSessionAsync(Process process, CollectorProtocol.Startup startup, CancellationToken token)
    {
        await CollectorProtocol.WriteStartupAsync(process.StandardInput.BaseStream, startup, token).ConfigureAwait(false);
        var ready = await CollectorProtocol.ReadStartupAsync(process.StandardOutput.BaseStream, token).ConfigureAwait(false);
        if (ready != startup) { throw new InvalidDataException("CollectorStartupRejected"); }
    }

    internal static async Task DrainWorkerStagesAsync(Stream input, Action<Guid, WorkerReadStage> report, CancellationToken token)
    {
        var buffer = new byte[256]; var line = new byte[39]; var length = 0; var overflow = false;
        int read;
        while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            for (var index = 0; index < read; index++)
            {
                var value = buffer[index];
                if (value == '\n')
                {
                    if (!overflow && length is 38 or 39 && line.AsSpan(0, 4).SequenceEqual("NXR:"u8) && line[36] == ':' &&
                        Guid.TryParseExact(System.Text.Encoding.ASCII.GetString(line, 4, 32), "N", out var request) && request != Guid.Empty)
                    {
                        var phase = length == 38 && line[37] is >= (byte)'1' and <= (byte)'9' ? line[37] - '0'
                            : length == 39 && line[37] == '1' && line[38] is >= (byte)'0' and <= (byte)'2' ? 10 + line[38] - '0' : 0;
                        if (phase != 0) { report(request, (WorkerReadStage)phase); }
                    }
                    length = 0; overflow = false;
                }
                else if (value != '\r')
                {
                    if (length == line.Length) { overflow = true; }
                    else { line[length++] = value; }
                }
            }
        }
    }

    private static async Task<CollectorProtocol.Reply> ExchangeAsync(Process process, CollectorProtocol.Request request, Action wireRead, CancellationToken admission, CancellationToken deadline)
    {
        await CollectorProtocol.WriteRequestAsync(process.StandardInput.BaseStream, request, admission).ConfigureAwait(false);
        return await CollectorProtocol.ReadReplyCoreAsync(process.StandardOutput.BaseStream, deadline, wireRead).ConfigureAwait(false);
    }

    public Task StopAsync()
    {
        lock (_gate)
        {
            _retired = true;
            _gpuInventory = null;
            _storageHealth = null;
            _performanceCounters = null; _previousCounters = null;
            // Own tokens register only framework I/O callbacks, never arbitrary provider callbacks in this process.
            return _stopTask ??= Task.Run(StopCoreAsync);
        }
    }

    private async Task StopCoreAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        Task? drain;
        lock (_gate) { drain = _drained?.Task; }
        if (drain is not null)
        {
            try { await drain.WaitAsync(_readTimeout + CleanupTimeout + TimeSpan.FromSeconds(1)).ConfigureAwait(false); }
            catch (TimeoutException)
            {
                lock (_gate) { _cleanupPending = true; }
                throw new IOException("CollectorCleanupUnconfirmed");
            }
        }
        await CleanupAsync(graceful: true).ConfigureAwait(false);
        _previous = null;
        _stop.Dispose();
        // Process exit/drain is not proof of successful provider/query close.
        if (_profile?.IncludesPerformanceCounters == true && LastReadFailure is null && LastExitCode is not (null or 0))
        { throw new IOException("CollectorCleanupUnconfirmed"); }
    }

    private async Task CleanupAsync(bool graceful = false, Task<CollectorProtocol.Reply>? cancelledExchange = null)
    {
        if (_process is not { } process) { ReleaseArtifacts(); return; }
        var cleanupStarted = Stopwatch.GetTimestamp();
        using var deadline = new CancellationTokenSource(CleanupTimeout);
        try
        {
            if (cancelledExchange is not null)
            {
                // Discard the already admitted reply. A brief drain permits normal EOF without starting another read.
                try
                {
                    await cancelledExchange.WaitAsync(TimeSpan.FromMilliseconds(500)).ConfigureAwait(false);
                    graceful = true;
                }
                catch (Exception error) when (error is TimeoutException or OperationCanceledException or IOException or InvalidDataException or ArgumentException or System.Text.Json.JsonException)
                { /* The existing owned-process fallback applies. */ }
            }

            // .NET10 HasExited/WaitForExitAsync may accept an early exit CODE before kernel termination.
            // The bounded synchronous wait checks the held process's actual signal, on our non-UI worker.
            if (graceful && !process.WaitForExit(0))
            {
                process.StandardInput.Close();
                // Provider disposal has the worker's read deadline; do not kill a healthy
                // shutdown at 500 ms while that existing deadline is still in force.
                // This grace is part of, never additional to, the same five-second cleanup budget.
                var available = CleanupTimeout - Stopwatch.GetElapsedTime(cleanupStarted) - TimeSpan.FromSeconds(1);
                var disposalGrace = _readTimeout + TimeSpan.FromMilliseconds(250);
                if (disposalGrace > TimeSpan.FromMilliseconds(2500)) { disposalGrace = TimeSpan.FromMilliseconds(2500); }
                var grace = available < disposalGrace ? available : disposalGrace;
                if (grace > TimeSpan.Zero) { _ = process.WaitForExit(grace); }
            }

            if (!process.WaitForExit(0))
            {
                try { process.Kill(entireProcessTree: false); }
                catch (InvalidOperationException) when (process.WaitForExit(0)) { /* Signaled between check and kill. */ }
            }
            var remaining = CleanupTimeout - Stopwatch.GetElapsedTime(cleanupStarted);
            if (remaining <= TimeSpan.Zero || !process.WaitForExit(remaining))
            {
                throw new IOException("CollectorCleanupUnconfirmed");
            }
            // Kill acknowledgement alone is not cleanup. Observe all owned pipe tasks before releasing handles.
            if (_exchange is { } exchange) { await ObserveAsync(exchange, deadline.Token).ConfigureAwait(false); }
            if (_startup is { } startup) { await ObserveAsync(startup, deadline.Token).ConfigureAwait(false); }
            if (_stderr is { } stderr) { await ObserveAsync(stderr, deadline.Token).ConfigureAwait(false); }
            var exitCode = process.ExitCode;
            // Process.Dispose deliberately leaves accessed standard streams open (including BaseStream I/O).
            // Close EVERY owned pipe after exit/drain, even if a preceding Dispose reports an error.
            try { process.StandardInput.Dispose(); }
            finally
            {
                try { process.StandardOutput.Dispose(); }
                finally { process.StandardError.Dispose(); }
            }
            process.Dispose();
            _process = null;
            _exchange = null;
            _stderr = null;
            _startup = null;
            ReleaseArtifacts();
            lock (_gate) { _lastExitCode = exitCode; _cleanupPending = false; _resources = null; }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Keep the Process/task references; no replacement worker, false success, or premature disposal.
            throw new IOException("CollectorCleanupUnconfirmed");
        }
    }

    private static async Task ObserveAsync(Task task, CancellationToken deadline)
    {
        try { await task.WaitAsync(deadline).ConfigureAwait(false); }
        catch (Exception error) when (task.IsCompleted && error is not OutOfMemoryException) { /* Observed read/pipe failure. */ }
    }

    private void ReleaseArtifacts()
    {
        if (_artifacts is null) { return; }
        foreach (var file in _artifacts) { file.Dispose(); }
        _artifacts = null;
    }

    public ValueTask DisposeAsync() => new(StopAsync());
}

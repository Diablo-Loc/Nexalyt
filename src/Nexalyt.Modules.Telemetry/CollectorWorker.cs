using System.Diagnostics;
using System.Threading.Channels;
using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

internal enum WorkerReadStage { Provider = 1, DisplayInventory, SystemMetrics, StorageMapping, StorageSmart, PerformanceCounters, GpuSensors, Publish, GpuAdapters, NvidiaSensors, EnvironmentThermals, Battery }

// Dedicated OWNED CHILD executable only. Never invoke in Desktop/testhost: terminal faults exit THIS process.
public static class CollectorWorker
{
    public const int ParentLostExitCode = 21;
    public const int DeadlineExitCode = 22;
    public const int ProtocolExitCode = 23;
    public const int IdleExitCode = 24;
    public const string StartupEnvironmentVariable = "NEXALYT_COLLECTOR_SESSION";
    private static int _running;
    private static Guid _readRequest;
    internal static void ReportReadStage(WorkerReadStage stage)
    {
        if (_readRequest == Guid.Empty) { return; }
        // Fixed codes only, no paths/errors/raw native output. Existing parent stderr drain stays bounded.
        try { Console.Error.WriteLine($"NXR:{_readRequest:N}:{(int)stage}"); }
        catch (IOException) { /* Diagnostic failure cannot grant another read or change its deadline. */ }
    }

    // Supplied provider remains caller-owned. Only RunHostAsync owns its factory result.
    public static Task<int> RunAsync(IObservationProvider provider, Stream input, Stream output,
        CollectorProtocol.Request firstRequest, TimeSpan readTimeout)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(firstRequest);
        return RunCoreAsync(() => provider, provider.Id, input, output, firstRequest, null,
            readTimeout, TimeSpan.FromSeconds(10), ownsProvider: false);
    }

    // Factory is invoked ONLY after startup validation, with EOF handling/watchdog already active.
    // Child-only. The nonce correlates a launch; it is NOT human authorization or an OS sandbox.
    public static Task<int> RunHostAsync(Func<IObservationProvider> factory, string providerId,
        Stream input, Stream output, Guid nonce, TimeSpan timeout, TimeSpan idleTimeout)
    {
        if (nonce == Guid.Empty) { throw new ArgumentException("ExplicitParentSessionRequired", nameof(nonce)); }
        return RunCoreAsync(factory, providerId, input, output, null, nonce, timeout, idleTimeout, ownsProvider: true);
    }

    private static async Task<int> RunCoreAsync(Func<IObservationProvider> factory, string providerId,
        Stream input, Stream output, CollectorProtocol.Request? firstRequest, Guid? nonce,
        TimeSpan readTimeout, TimeSpan idleTimeout, bool ownsProvider)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (providerId.Length > 128 || readTimeout <= TimeSpan.Zero || readTimeout > TimeSpan.FromSeconds(30) ||
            idleTimeout <= TimeSpan.Zero || idleTimeout > TimeSpan.FromSeconds(30))
        {
            throw new ArgumentOutOfRangeException(nameof(readTimeout));
        }

        if (Interlocked.Exchange(ref _running, 1) != 0) { throw new InvalidOperationException("OneWorkerPerProcess"); }
        var inbox = Channel.CreateBounded<CollectorProtocol.Request>(new BoundedChannelOptions(1)
        {
            SingleWriter = true,
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false,
        });
        using var stopped = new ManualResetEventSlim();
        var gate = new object();
        var parentLost = false;
        var active = true; // Covers stdin startup AND provider initialization, not only sampling.
        var publishing = false; // Provider work is finished; EOF may drain output under the SAME active deadline.
        long deadline = ExpiresAfter(readTimeout);
        var startup = new TaskCompletionSource<CollectorProtocol.Startup?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var watchdog = new Thread(() =>
        {
            while (!stopped.Wait(25))
            {
                lock (gate)
                {
                    if (Stopwatch.GetTimestamp() >= deadline)
                    {
                        Environment.Exit(active ? DeadlineExitCode : IdleExitCode);
                    }
                }
            }
        })
        { IsBackground = true, Name = "Nexalyt.CollectorWatchdog" };
        watchdog.Start(); // Dedicated thread: a blocked provider cannot starve a ThreadPool timer callback.

        // Always read the next header/EOF independently of provider work. No read pumps per request.
        // Console stdin uses blocking I/O under Stream.ReadAsync on Windows. Keep that wait
        // off the pool used by startup/factory/provider continuations, including under saturation.
        var receive = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inputThread = new Thread(() =>
        {
            try
            {
                CollectorProtocol.Request request;
                if (nonce is { } expected)
                {
                    var hello = CollectorProtocol.ReadStartup(input);
                    if (hello.Nonce != expected || hello.ProviderId != providerId) { Environment.Exit(ProtocolExitCode); }
                    startup.TrySetResult(hello);
                    request = CollectorProtocol.ReadRequest(input);
                }
                else
                {
                    startup.TrySetResult(null);
                    request = firstRequest!;
                }
                while (true)
                {
                    if (request.Version != CollectorProtocol.Version || request.RequestId == Guid.Empty ||
                        request.ProviderId != providerId || !inbox.Writer.TryWrite(request))
                    {
                        Environment.Exit(ProtocolExitCode);
                    }

                    request = CollectorProtocol.ReadRequest(input);
                }
            }
            catch (EndOfStreamException)
            {
                lock (gate)
                {
                    parentLost = true;
                    // Also fence a queued request: no provider work may start after EOF won admission.
                    if (active && !publishing) { Environment.Exit(ParentLostExitCode); }
                }
                inbox.Writer.TryComplete();
            }
            catch (Exception error) when (error is not OutOfMemoryException) { Environment.Exit(ProtocolExitCode); }
            finally { receive.TrySetResult(); }
        })
        { IsBackground = true, Name = "Nexalyt.CollectorInput" };
        inputThread.Start();

        try
        {
            var hello = await startup.Task.ConfigureAwait(false);
            var provider = await Task.Run(() => { CollectorProtocol.PrepareContracts(); return factory(); }).ConfigureAwait(false);
            if (provider is null || provider.Id != providerId) { Environment.Exit(ProtocolExitCode); }
            lock (gate)
            {
                if (Stopwatch.GetTimestamp() >= deadline) { Environment.Exit(DeadlineExitCode); }
            }
            if (hello is not null)
            {
                // Publish only after committing the completed-provider phase; parent can close as soon as it sees bytes.
                lock (gate) { publishing = true; }
                await CollectorProtocol.WriteStartupAsync(output, hello, CancellationToken.None).ConfigureAwait(false);
            }
            lock (gate)
            {
                if (Stopwatch.GetTimestamp() >= deadline) { Environment.Exit(DeadlineExitCode); }
                active = false;
                publishing = false;
                deadline = ExpiresAfter(idleTimeout);
            }
            var inventorySent = false;
            var healthSent = false;
            await foreach (var request in inbox.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                lock (gate)
                {
                    if (parentLost) { break; }
                    active = true;
                    deadline = ExpiresAfter(readTimeout);
                }
                // Native/synchronous reads may block this thread, but not stdin EOF handling or the watchdog.
                _readRequest = request.RequestId;
                ReportReadStage(WorkerReadStage.Provider);
                var observations = await Task.Run(async () => await provider.ReadAsync(CancellationToken.None).ConfigureAwait(false)).ConfigureAwait(false);
                lock (gate)
                {
                    if (Stopwatch.GetTimestamp() >= deadline) { Environment.Exit(DeadlineExitCode); }
                }
                var count = observations.Count;
                if (count is < 1 or > HistoryFrame.MaximumObservations) { Environment.Exit(ProtocolExitCode); }
                var snapshot = new MetricObservation[count];
                for (var index = 0; index < snapshot.Length; index++) { snapshot[index] = observations[index]; }
                var inventory = inventorySent ? null : (provider as IGpuInventoryProvider)?.GpuInventory;
                var counters = (provider as IPerformanceCounterSnapshotProvider)?.PerformanceCounters;
                var health = healthSent ? null : (provider as IStorageHealthSnapshotProvider)?.StorageHealth;
                var reply = new CollectorProtocol.Reply(CollectorProtocol.Version, request.RequestId, snapshot, inventory, counters, health);
                lock (gate) { publishing = true; }
                ReportReadStage(WorkerReadStage.Publish);
                await CollectorProtocol.WriteReplyAsync(output, reply, CancellationToken.None).ConfigureAwait(false);
                _readRequest = Guid.Empty;
                inventorySent |= inventory is not null;
                healthSent |= health is not null;
                lock (gate)
                {
                    if (Stopwatch.GetTimestamp() >= deadline) { Environment.Exit(DeadlineExitCode); }
                    active = false;
                    publishing = false;
                    deadline = ExpiresAfter(idleTimeout);
                }
            }

            await receive.Task.ConfigureAwait(false);
            if (ownsProvider && provider is IDisposable disposable)
            {
                // EOF input thread has finished;no read/close race. Watchdog remains armed until disposal completes.
                lock (gate) { active = true; deadline = ExpiresAfter(readTimeout); }
                disposable.Dispose();
                lock (gate) { if (Stopwatch.GetTimestamp() >= deadline) { Environment.Exit(DeadlineExitCode); } }
            }
            return 0;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Environment.Exit(ProtocolExitCode);
            return ProtocolExitCode;
        }
        finally
        {
            stopped.Set();
            watchdog.Join(); // The normal path only; fatal Exit deliberately bypasses finally in an owned child.
            inputThread.Join();
        }
    }

    private static long ExpiresAfter(TimeSpan duration) =>
        checked(Stopwatch.GetTimestamp() + (long)(duration.TotalSeconds * Stopwatch.Frequency));
}

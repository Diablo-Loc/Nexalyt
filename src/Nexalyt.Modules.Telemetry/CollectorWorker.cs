using System.Diagnostics;
using System.Threading.Channels;
using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

// Dedicated OWNED CHILD executable only. Never invoke in Desktop/testhost: terminal faults exit THIS process.
public static class CollectorWorker
{
    public const int ParentLostExitCode = 21;
    public const int DeadlineExitCode = 22;
    public const int ProtocolExitCode = 23;
    private static int _running;

    public static async Task<int> RunAsync(IObservationProvider provider, Stream input, Stream output,
        CollectorProtocol.Request firstRequest, TimeSpan readTimeout)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(firstRequest);
        if (readTimeout <= TimeSpan.Zero || readTimeout > TimeSpan.FromSeconds(30))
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
        var active = false;
        long deadline = 0;
        var watchdog = new Thread(() =>
        {
            while (!stopped.Wait(25))
            {
                var expires = Volatile.Read(ref deadline);
                if (expires != 0 && Stopwatch.GetTimestamp() >= expires) { Environment.Exit(DeadlineExitCode); }
            }
        })
        { IsBackground = true, Name = "Nexalyt.CollectorWatchdog" };
        watchdog.Start(); // Dedicated thread: a blocked provider cannot starve a ThreadPool timer callback.

        // Always read the next header/EOF independently of provider work. No read pumps per request.
        var receive = Task.Run(async () =>
        {
            try
            {
                var request = firstRequest;
                while (true)
                {
                    if (request.Version != CollectorProtocol.Version || request.RequestId == Guid.Empty ||
                        request.ProviderId != provider.Id || !inbox.Writer.TryWrite(request))
                    {
                        Environment.Exit(ProtocolExitCode);
                    }

                    request = await CollectorProtocol.ReadRequestAsync(input, CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch (EndOfStreamException)
            {
                lock (gate)
                {
                    parentLost = true;
                    // Also fence a queued request: no provider work may start after EOF won admission.
                    if (active) { Environment.Exit(ParentLostExitCode); }
                }
                inbox.Writer.TryComplete();
            }
            catch (Exception error) when (error is not OutOfMemoryException) { Environment.Exit(ProtocolExitCode); }
        });

        try
        {
            await foreach (var request in inbox.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                lock (gate)
                {
                    if (parentLost) { return 0; }
                    active = true;
                    Volatile.Write(ref deadline, checked(Stopwatch.GetTimestamp() + (long)(readTimeout.TotalSeconds * Stopwatch.Frequency)));
                }
                // Native/synchronous reads may block this thread, but not stdin EOF handling or the watchdog.
                var observations = await Task.Run(async () => await provider.ReadAsync(CancellationToken.None).ConfigureAwait(false)).ConfigureAwait(false);
                if (Stopwatch.GetTimestamp() >= Volatile.Read(ref deadline)) { Environment.Exit(DeadlineExitCode); }
                var count = observations.Count;
                if (count is < 1 or > HistoryFrame.MaximumObservations) { Environment.Exit(ProtocolExitCode); }
                var snapshot = new MetricObservation[count];
                for (var index = 0; index < snapshot.Length; index++) { snapshot[index] = observations[index]; }
                var reply = new CollectorProtocol.Reply(CollectorProtocol.Version, request.RequestId, snapshot);
                await CollectorProtocol.WriteReplyAsync(output, reply, CancellationToken.None).ConfigureAwait(false);
                lock (gate) { active = false; Volatile.Write(ref deadline, 0); }
            }

            await receive.ConfigureAwait(false);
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
        }
    }
}

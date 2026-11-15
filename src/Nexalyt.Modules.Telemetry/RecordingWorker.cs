using System.Collections.Concurrent;
using System.Diagnostics;

namespace Nexalyt.Modules.Telemetry;

// Dedicated storage role,not the read-only CollectorWorker. Fatal exit may leave an incomplete new file.
// Only this exact child can self-exit;parent retains the kernel handle and confirms exit/drain.
internal static class RecordingWorker
{
    internal const int ProtocolExit = 71, DeadlineExit = 72, ParentLossExit = 73, IdleExit = 74;
    internal static int RunHost(Func<(Func<RecordingProtocol.Command, RecordingProtocol.Reply> Execute, IDisposable Owner)> factory,
        Stream input, Stream output, Guid nonce)
    {
        if (nonce == Guid.Empty) { return ProtocolExit; }
        using var inbox = new BlockingCollection<RecordingProtocol.Command>(1);
        using var done = new ManualResetEventSlim();
        var gate = new object(); var ended = false; var active = true; var normalClosing = false;
        var deadline = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * 10d);
        var idleDeadline = deadline;
        void Fatal(int code) { Environment.Exit(code); }
        void Arm(TimeSpan budget) { lock (gate) { active = true; deadline = Stopwatch.GetTimestamp() + (long)(budget.TotalSeconds * Stopwatch.Frequency); } }
        void Idle() { lock (gate) { active = false; idleDeadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 10L; } }
        var watchdog = new Thread(() =>
        {
            while (!done.Wait(25))
            {
                lock (gate)
                {
                    var now = Stopwatch.GetTimestamp();
                    if (active && now >= deadline) { Fatal(DeadlineExit); }
                    if (!active && now >= idleDeadline) { Fatal(IdleExit); }
                }
            }
        })
        { IsBackground = true, Name = "Nexalyt recording deadline" };
        watchdog.Start();
        IDisposable? owner = null;
        Thread? reader = null;
        var result = 0;
        try
        {
            var hello = CollectorProtocol.ReadStartup(input);
            if (hello.Nonce != nonce || hello.ProviderId != RecordingProtocol.Provider) { return ProtocolExit; }
            var backend = factory(); owner = backend.Owner;
            CollectorProtocol.WriteStartupAsync(output, hello, default).GetAwaiter().GetResult(); Idle();
            reader = new Thread(() =>
            {
                try
                {
                    while (true)
                    {
                        var command = RecordingProtocol.ReadCommand(input); RecordingProtocol.Validate(command);
                        lock (gate)
                        {
                            if (ended || !inbox.TryAdd(command)) { Fatal(ProtocolExit); return; }
                        }
                    }
                }
                catch (EndOfStreamException)
                {
                    lock (gate)
                    {
                        ended = true;
                        if (active && !normalClosing) { Fatal(ParentLossExit); }
                        inbox.CompleteAdding();
                    }
                }
                catch (Exception error) when (error is not OutOfMemoryException) { Fatal(ProtocolExit); }
            })
            { IsBackground = true, Name = "Nexalyt recording input" };
            reader.Start();
            var requests = new HashSet<Guid>();
            foreach (var command in inbox.GetConsumingEnumerable())
            {
                lock (gate)
                {
                    if (ended) { break; }
                    if (requests.Count == RecordingProtocol.MaximumCommands || !requests.Add(command.RequestId)) { Fatal(ProtocolExit); }
                    Arm(RecordingProtocol.Budget(command.Op));
                }
                if (command.Op == RecordingProtocol.Operation.Close)
                {
                    owner?.Dispose(); owner = null;
                    lock (gate) { normalClosing = true; active = false; ended = true; idleDeadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 5L; }
                    RecordingProtocol.WriteReplyAsync(output, new(1, command.RequestId), default).GetAwaiter().GetResult();
                    break;
                }
                var reply = backend.Execute(command);
                RecordingProtocol.WriteReplyAsync(output, reply, default).GetAwaiter().GetResult();
                lock (gate)
                {
                    if (Stopwatch.GetTimestamp() >= deadline) { Fatal(DeadlineExit); }
                    Idle();
                }
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException) { result = ProtocolExit; }
        finally
        {
            // Disposal may block in storage I/O;deadline remains armed until it really returns.
            Arm(TimeSpan.FromSeconds(5));
            try { owner?.Dispose(); }
            finally { done.Set(); watchdog.Join(TimeSpan.FromSeconds(1)); }
            if (reader is { IsAlive: true } && !reader.Join(TimeSpan.FromSeconds(1))) { result = ProtocolExit; }
        }
        return result;
    }
}

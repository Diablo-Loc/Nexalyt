using System.Diagnostics;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Nexalyt.Contracts;
namespace Nexalyt.LatencyHost;

internal static class KernelLatencyCollector
{
    internal static async Task<LatencyReport> RunAsync(Guid nonce, Process parent, Action ready, CancellationToken cancel)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) || Environment.ProcessorCount > 256) { throw new IOException("LatencyPlatformUnsupported"); }
        var name = LatencyProtocol.SessionName(nonce);
        var accumulator = new LatencyAccumulator();
        var session = new LatencySessionLease(nonce, new LatencySessionLease.WindowsApi());
        var startedUtc = DateTimeOffset.UtcNow; var started = Stopwatch.GetTimestamp();
        string? reason = null; long lost = 0, buffers = 0;
        using var ending = new CancellationTokenSource();
        void End(string value) { Interlocked.CompareExchange(ref reason, value, null); ending.Cancel(); }
        using var requested = cancel.Register(() => End("Cancelled"));
        Task? processing = null; ETWTraceEventSource? source = null;
        var stopped = false; var captureSeconds = 0d; var readFailed = false;
        try
        {
            cancel.ThrowIfCancellationRequested();
            session.Start();
            source = new ETWTraceEventSource(name, TraceEventSourceType.Session);
            var kernel = new KernelTraceEventParser(source);
            void Observe(Action action)
            {
                if (!accumulator.AcceptEvent()) { End("EventLimit"); return; }
                action(); if (accumulator.Limited) { End("EventLimit"); }
            }
            kernel.PerfInfoDPC += value => Observe(() => accumulator.Interrupt(true, value.ProcessorNumber, value.Routine, value.ElapsedTimeMSec));
            kernel.PerfInfoTimerDPC += value => Observe(() => accumulator.Interrupt(true, value.ProcessorNumber, value.Routine, value.ElapsedTimeMSec));
            kernel.PerfInfoThreadedDPC += value => Observe(() => accumulator.Interrupt(true, value.ProcessorNumber, value.Routine, value.ElapsedTimeMSec));
            kernel.PerfInfoISR += value => Observe(() => accumulator.Interrupt(false, value.ProcessorNumber, value.Routine, value.ElapsedTimeMSec));
            kernel.ImageLoad += value => Observe(() => accumulator.ImageLoad(value.ProcessID, value.ImageBase, (ulong)value.ImageSize, value.FileName));
            kernel.ImageDCStart += value => Observe(() => accumulator.ImageLoad(value.ProcessID, value.ImageBase, (ulong)value.ImageSize, value.FileName));
            kernel.ImageUnload += value => Observe(() => accumulator.ImageUnload(value.ImageBase));
            kernel.ProcessStart += value => Observe(() => accumulator.ProcessStart(value.ProcessID, value.ImageFileName));
            kernel.ProcessDCStart += value => Observe(() => accumulator.ProcessStart(value.ProcessID, value.ImageFileName));
            kernel.ProcessStop += value => Observe(() => accumulator.ProcessStop(value.ProcessID));
            kernel.ThreadStart += value => Observe(() => accumulator.ThreadStart(value.ThreadID, value.ProcessID));
            kernel.ThreadDCStart += value => Observe(() => accumulator.ThreadStart(value.ThreadID, value.ProcessID));
            kernel.ThreadStop += value => Observe(() => accumulator.ThreadStop(value.ThreadID));
            kernel.MemoryHardFault += value => Observe(() => accumulator.HardFault(value.ThreadID));
            startedUtc = DateTimeOffset.UtcNow; started = Stopwatch.GetTimestamp();
            processing = Task.Run(() => source.Process());
            ready();
            using var self = Process.GetCurrentProcess();
            var cpuAt = self.TotalProcessorTime + parent.TotalProcessorTime; var observedAt = Stopwatch.GetTimestamp(); var high = 0;
            while (!ending.IsCancellationRequested && !processing.IsCompleted)
            {
                await Task.Delay(500, CancellationToken.None).ConfigureAwait(false);
                if (parent.HasExited) { End("ParentExited"); break; }
                self.Refresh(); parent.Refresh();
                var now = Stopwatch.GetTimestamp(); var cpuNow = self.TotalProcessorTime + parent.TotalProcessorTime;
                var percent = (cpuNow - cpuAt).TotalMilliseconds / Stopwatch.GetElapsedTime(observedAt, now).TotalMilliseconds / Environment.ProcessorCount * 100;
                high = percent > 2 ? high + 1 : 0; cpuAt = cpuNow; observedAt = now;
                if (self.PrivateMemorySize64 > 96L * 1024 * 1024 || self.PrivateMemorySize64 + parent.PrivateMemorySize64 > 350L * 1024 * 1024 || high >= 3) { End("ResourceLimit"); }
                var loss = session.Loss(); lost = Math.Max(lost, loss.Events); buffers = Math.Max(buffers, loss.Buffers);
                if (lost > 0 || buffers > 0) { End("LostEvents"); }
                if (Stopwatch.GetElapsedTime(started).TotalSeconds >= LatencyProtocol.DurationSeconds) { End("DurationElapsed"); }
            }
            if (processing.IsCompleted && reason is null) { readFailed = true; End("ReadFailed"); }
        }
        catch (OperationCanceledException) { End("Cancelled"); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or ArgumentException)
        { readFailed = true; End("ReadFailed"); }
        finally
        {
            captureSeconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
            // Stop only the held native handle/name. Retain ownership on a failed
            // cleanup; no foreign session stop, profile reset, child kill or success claim.
            while (!session.Stop()) { await Task.Delay(1000, CancellationToken.None).ConfigureAwait(false); }
            lost = Math.Max(lost, session.EventsLost); buffers = Math.Max(buffers, session.BuffersLost);
            stopped = true;
            if (processing is not null)
            {
                if (await Task.WhenAny(processing, Task.Delay(5000, CancellationToken.None)).ConfigureAwait(false) != processing) { readFailed = true; End("ReadFailed"); source?.StopProcessing(); }
                try { await processing.ConfigureAwait(false); }
                catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or ArgumentException) { readFailed = true; End("ReadFailed"); }
            }
            if (source is not null) { lost = Math.Max(lost, source.EventsLost); source.Dispose(); }
        }
        return accumulator.Build(nonce, startedUtc, captureSeconds, readFailed ? "ReadFailed" : lost > 0 || buffers > 0 ? "LostEvents" : reason ?? "ReadFailed", lost, stopped, buffers);
    }
}

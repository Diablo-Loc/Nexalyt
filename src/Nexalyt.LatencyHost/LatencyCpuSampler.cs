using System.Diagnostics;
using Nexalyt.Contracts;
namespace Nexalyt.LatencyHost;

internal sealed record LatencyCpuObservation(int Pid, long CreatedUtcTicks, string Name, long CpuTicks, double Seconds);
// Separate from ETW process instances: PID + creation time prevents PID reuse
// from inheriting CPU history. Windows reads are confined to ReadWindows.
internal sealed class LatencyCpuSampler(int logicalProcessors, int durationSeconds = LatencyProtocol.DurationSeconds)
{
    private readonly Dictionary<int, LatencyCpuObservation> _previous = [];
    private readonly List<LatencyCpuActivity> _samples = [];
    internal bool Partial { get; private set; }
    internal void Observe(IReadOnlyList<LatencyCpuObservation> observations, bool partial)
    {
        if (!LatencyProtocol.IsDuration(durationSeconds) || logicalProcessors is < 1 or > 256 || observations.Count > 512) { Partial = true; return; }
        Partial |= partial;
        var current = new Dictionary<int, LatencyCpuObservation>(); var interval = new List<LatencyCpuActivity>();
        foreach (var sample in observations)
        {
            if (sample.Pid <= 0 || sample.CreatedUtcTicks <= 0 || !LatencyProtocol.SafeName(sample.Name) || sample.CpuTicks < 0 || !double.IsFinite(sample.Seconds) || sample.Seconds < 0 || sample.Seconds > durationSeconds + 10 || !current.TryAdd(sample.Pid, sample))
            { Partial = true; continue; }
            if (!_previous.TryGetValue(sample.Pid, out var old) || old.CreatedUtcTicks != sample.CreatedUtcTicks || old.Name != sample.Name) { continue; }
            var seconds = sample.Seconds - old.Seconds; var cpu = sample.CpuTicks - old.CpuTicks;
            if (seconds is <= 0 or > 5 || cpu < 0) { Partial = true; continue; }
            var percent = cpu / (double)TimeSpan.TicksPerSecond / seconds / logicalProcessors * 100;
            if (!double.IsFinite(percent) || percent is < 0 or > 100) { Partial = true; continue; }
            if (percent > 0) { interval.Add(new(old.Seconds, sample.Seconds, sample.Pid, sample.CreatedUtcTicks, sample.Name, percent)); }
        }
        _previous.Clear(); foreach (var entry in current) { _previous.Add(entry.Key, entry.Value); }
        // Rank only measured rows, never a global 'app causing lag' verdict.
        if (interval.Count > 8) { Partial = true; }
        foreach (var row in interval.OrderByDescending(row => row.CpuPercent).ThenBy(row => row.ProcessId).Take(8))
        {
            if (durationSeconds == LatencyProtocol.DurationSeconds)
            { if (_samples.Count < 128) { _samples.Add(row); } else { Partial = true; } continue; }
            // Keep four representative measured CPU windows per displayed bucket.
            // Preserve the actual averaging interval; never turn peaks into a bucket average.
            var bucket = (int)row.FromSeconds / LatencyProtocol.BucketSeconds(durationSeconds);
            var same = _samples.Where(value => (int)value.FromSeconds / LatencyProtocol.BucketSeconds(durationSeconds) == bucket).ToArray();
            var previous = same.FirstOrDefault(value => value.ProcessId == row.ProcessId && value.CreatedUtcTicks == row.CreatedUtcTicks);
            if (previous is not null)
            { Partial = true; if (row.CpuPercent <= previous.CpuPercent) { continue; } _samples.Remove(previous); }
            else if (same.Length >= 4)
            {
                Partial = true; var least = same.MinBy(value => value.CpuPercent)!;
                if (row.CpuPercent <= least.CpuPercent) { continue; } _samples.Remove(least);
            }
            if (_samples.Count < 128) { _samples.Add(row); } else { Partial = true; }
        }
    }
    internal LatencyCpuActivity[] Snapshot() => _samples.ToArray();
    internal static (LatencyCpuObservation[] Values, bool Partial) ReadWindows(long started)
    {
        var values = new List<LatencyCpuObservation>(512); var partial = false;
        var readStarted = Stopwatch.GetTimestamp();
        var processes = Process.GetProcesses();
        try
        {
            foreach (var process in processes.OrderByDescending(process => process.Id))
            {
                if (values.Count >= 512 || Stopwatch.GetElapsedTime(readStarted).TotalMilliseconds >= 200) { partial = true; break; }
                try
                {
                    var created = process.StartTime.ToUniversalTime().Ticks; var name = process.ProcessName;
                    var cpu = process.TotalProcessorTime.Ticks;
                    using var verify = Process.GetProcessById(process.Id);
                    if (verify.StartTime.ToUniversalTime().Ticks != created) { partial = true; continue; }
                    var seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
                    if (!LatencyProtocol.SafeName(name) || seconds > LatencyProtocol.MaximumElapsedSeconds) { partial = true; continue; }
                    values.Add(new(process.Id, created, name, cpu, seconds));
                }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or UnauthorizedAccessException)
                { partial = true; }
            }
        }
        finally { foreach (var process in processes) { process.Dispose(); } }
        return (values.ToArray(), partial);
    }
}

// At most one owned read. Admission/take never wait on a slow Windows query;
// the session owner can stop ETW first, then retain/drain this task before exit.
internal sealed class LatencyCpuRead(Func<Task<(LatencyCpuObservation[] Values, bool Partial)>> read)
{
    private Task<(LatencyCpuObservation[] Values, bool Partial)>? _pending;
    internal bool Pending => _pending is not null;
    internal bool Start()
    { if (_pending is not null) { return false; } _pending = read(); return true; }
    internal bool TryTake(out (LatencyCpuObservation[] Values, bool Partial) result)
    {
        if (_pending is { IsCompleted: true } work)
        { _pending = null; result = work.GetAwaiter().GetResult(); return true; }
        result = ([], true); return false;
    }
    internal async Task DrainAsync()
    {
        if (_pending is not { } work) { return; }
        try { await work.ConfigureAwait(false); }
        finally { _pending = null; }
    }
}

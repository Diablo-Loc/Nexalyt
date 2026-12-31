using Nexalyt.Contracts;
namespace Nexalyt.LatencyHost;

// Managed supplied-event aggregation, with no trace/session, file or process access.
internal sealed class LatencyAccumulator
{
    private sealed class GamePeaks(long origin)
    {
        internal readonly Dictionary<ulong, (long At, int Pid, int Instance, bool Read)> Pending = [];
        // Bounded peaks per 100 ms bucket. Preserve exact completion QPC, never use bucket start for attribution.
        private readonly Dictionary<(StallSource Kind, int Bucket), StallPeak> _best = [];
        internal bool Partial;
        internal long Now;
        internal void Record(StallSource kind, double ms, string? name, int pid = 0, int bytes = 0)
        {
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(origin, Now);
            if (Now < origin || !double.IsFinite(ms) || ms is <= 0 or > 35000 || bytes < 0 || elapsed.TotalMilliseconds + .01 < ms)
            { Partial = true; return; }
            if (ms < (kind is StallSource.Dpc or StallSource.Isr ? .1 : 1)) { return; }
            var key = (kind, (int)(elapsed.TotalSeconds * 10));
            if (_best.TryGetValue(key, out var previous))
            {
                Partial = true;
                if (previous.Milliseconds >= ms) { return; }
            }
            else if (_best.Count >= LatencyProtocol.MaximumAggregates) { Partial = true; return; }
            _best[key] = new(kind, Now, ms, name, pid, bytes);
        }
        internal StallTrace Finish(double seconds)
        {
            var peaks = _best.Values.Where(p => System.Diagnostics.Stopwatch.GetElapsedTime(origin, p.EndQpc).TotalSeconds <= seconds)
                .GroupBy(p => p.Kind).SelectMany(g => g.OrderByDescending(p => p.Milliseconds)
                    .Select((item, position) => (item, position))).OrderBy(p => p.position)
                .Take(StallTrace.Capacity).Select(p => p.item).ToArray();
            return new(origin, System.Diagnostics.Stopwatch.Frequency, peaks, Partial || _best.Count != peaks.Length || Pending.Count > 0);
        }
    }
    private GamePeaks? _game;
    internal void EnableGaming(long origin) => _game = new(origin);
    // TraceEvent exposes session-relative time. Anchor it to the interrupt's initial
    // QPC using the same elapsed interval as TraceEvent. Never use wall time.
    private long? _zero;
    private double _relativeMs;
    internal void RelativeTime(double milliseconds)
    {
        _relativeMs = milliseconds;
        if (_game is { } game)
        { game.Now = _zero is { } origin && double.IsFinite(milliseconds) ? origin + Ticks(milliseconds) : 0; }
    }
    private static long Ticks(double ms) => (long)Math.Round(ms * System.Diagnostics.Stopwatch.Frequency / 1000d);
    private long _interruptStart;
    private void AlignInterrupt(double ms)
    {
        if (_game is not { } game || _interruptStart <= 0 || !double.IsFinite(_relativeMs) || _relativeMs < ms) { return; }
        var zero = _interruptStart - Ticks(_relativeMs - ms);
        _interruptStart = 0;
        if (_zero is { } previous && Math.Abs(previous - (double)zero) > 2)
        { game.Partial = true; game.Now = 0; return; }
        _zero ??= zero;
        game.Now = _zero.Value + Ticks(_relativeMs);
    }
    internal void DiskStart(ulong irp, int thread, bool read)
    {
        if (_game is not { } game) { return; }
        if (game.Now <= 0 || irp == 0 || game.Pending.Count >= LatencyProtocol.MaximumAggregates || game.Pending.ContainsKey(irp))
        { game.Pending.Remove(irp); game.Partial = true; return; }
        _threads.TryGetValue(thread, out var pid);
        _names.TryGetValue(pid, out var instance);
        game.Pending.Add(irp, (game.Now, pid, instance.Instance, read));
    }
    internal void DiskEnd(ulong irp, int bytes, bool read)
    {
        if (_game is not { } game) { return; }
        if (!game.Pending.Remove(irp, out var request) || request.Read != read || request.At >= game.Now)
        { game.Partial = true; return; }
        var mapped = _names.TryGetValue(request.Pid, out var current) && request.Instance == current.Instance;
        game.Record(read ? StallSource.Read : StallSource.Write,
            System.Diagnostics.Stopwatch.GetElapsedTime(request.At, game.Now).TotalMilliseconds,
            mapped ? current.Name : null, mapped ? request.Pid : 0, bytes);
    }
    private readonly int _duration;
    private readonly int _bucket;
    internal LatencyAccumulator(int durationSeconds = LatencyProtocol.DurationSeconds)
    { _bucket = LatencyProtocol.BucketSeconds(durationSeconds); _duration = durationSeconds; }
    private sealed record Image(ulong Base, ulong Size, string Name);
    private sealed class Totals { internal long Dpc, Isr; internal double Total, Maximum, DpcMaximum, IsrMaximum; }
    private readonly SortedList<ulong, Image> _images = [];
    private readonly Dictionary<int, (string Name, int Instance)> _names = [];
    private readonly Dictionary<int, int> _threads = [];
    private readonly Dictionary<string, Totals> _modules = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, Totals> _cpus = [];
    private readonly Dictionary<(int Opcode, int Version, int ReturnValue), Totals> _isrClasses = [];
    private readonly Dictionary<(int Pid, int Instance), (string Name, long Count)> _faults = [];
    private int _nextInstance;
    private sealed class Interval
    {
        internal long Dpc, Isr, Faults;
        internal double DpcMaximum, IsrMaximum, Peak;
        internal string? Driver;
        internal bool ProcessIncomplete;
        internal Dictionary<(int Pid, int Instance), (string Name, long Count)> Processes { get; } = [];
    }
    private readonly SortedDictionary<int, Interval> _intervals = [];
    private int? _eventSecond;
    private bool _timelineTruncated;
    internal void EventTime(double seconds)
    {
        _eventSecond = double.IsFinite(seconds) && seconds >= 0 && seconds < _duration + 10 ? (int)seconds / _bucket * _bucket : null;
        if (_eventSecond is null) { _timelineTruncated = true; }
    }
    private Interval? CurrentInterval()
    {
        if (_eventSecond is not { } second) { return null; }
        if (!_intervals.TryGetValue(second, out var interval)) { interval = new(); _intervals.Add(second, interval); }
        return interval;
    }
    private long _events, _invalid, _unmapped, _unknownFaults, _dpc, _isr, _hard;
    private double _maxDpc, _maxIsr;
    internal bool Limited { get; private set; }
    internal bool AcceptEvent() { if (_events >= LatencyProtocol.MaximumEvents) { Limited = true; return false; } _events++; return true; }
    internal static string? Basename(string? path)
    {
        var name = path?.Replace('\\', '/').Split('/')[^1];
        return LatencyProtocol.SafeName(name) ? name : null;
    }
    private bool Space(int count) { if (count < LatencyProtocol.MaximumAggregates) { return true; } Limited = true; return false; }
    internal void ImageLoad(int process, ulong address, ulong bytes, string? file)
    {
        if (process is not (0 or 4)) { return; }
        if (bytes == 0 || address > ulong.MaxValue - bytes || Basename(file) is not { } name) { _invalid++; return; }
        // Never attribute overlapping or reused ranges using a previous image.
        foreach (var overlap in _images.Values.Where(image => address < image.Base + image.Size && image.Base < address + bytes).ToArray()) { _images.Remove(overlap.Base); }
        if (Space(_images.Count)) { _images[address] = new(address, bytes, name); }
    }
    internal void ImageUnload(ulong address) => _images.Remove(address);
    internal void ProcessStart(int pid, string? name)
    {
        ProcessStop(pid);
        if (pid > 0 && Basename(name) is { } safe && Space(_names.Count)) { _names[pid] = (safe, ++_nextInstance); }
    }
    internal void ProcessStop(int pid)
    {
        _names.Remove(pid);
        foreach (var thread in _threads.Where(pair => pair.Value == pid).Select(pair => pair.Key).ToArray()) { _threads.Remove(thread); }
        // Completed instances retain their totals; reused PIDs get a new instance.
    }
    internal void ThreadStart(int thread, int pid) { if (thread > 0 && pid > 0 && (_threads.ContainsKey(thread) || Space(_threads.Count))) { _threads[thread] = pid; } }
    internal void ThreadStop(int thread) => _threads.Remove(thread);
    // ETW completion records can have an absent initial QPC (zero). TraceEvent
    // converts it to relative zero, creating a false duration since trace start.
    // Keep the event/invalid count, but never use that fabricated interval in peaks.
    internal bool InterruptStart(ReadOnlySpan<byte> payload)
    {
        _interruptStart = payload.Length >= sizeof(long) ? System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(payload) : 0;
        if (_interruptStart > 0) { return true; }
        _invalid++; return false;
    }
    internal void IsrEvent(int opcode, int version, int returned, int cpu, ulong routine, double milliseconds)
    {
        if (opcode is not (50 or 67) || version is < 0 or > 255 || returned is < 0 or > 255 || cpu is < 0 or >= 4096 || !double.IsFinite(milliseconds) || milliseconds is < 0 or > 35000)
        { _invalid++; return; }
        var key = (opcode, version, returned);
        if (!_isrClasses.TryGetValue(key, out var totals))
        {
            if (_isrClasses.Count >= 16) { Limited = true; Interrupt(false, cpu, routine, milliseconds); return; }
            totals = new(); _isrClasses.Add(key, totals);
        }
        Add(totals, false, milliseconds * 1000);
        // Classification never excludes unclaimed handlers or changes QPC elapsed time.
        Interrupt(false, cpu, routine, milliseconds);
    }
    internal void Interrupt(bool dpc, int cpu, ulong routine, double milliseconds)
    {
        if (cpu is < 0 or >= 4096 || !double.IsFinite(milliseconds) || milliseconds is < 0 or > 35000) { _invalid++; return; }
        if (_game is not null) { AlignInterrupt(milliseconds); }
        var us = milliseconds * 1000;
        var interval = CurrentInterval();
        if (interval is not null)
        {
            if (dpc) { interval.Dpc++; interval.DpcMaximum = Math.Max(interval.DpcMaximum, us); }
            else { interval.Isr++; interval.IsrMaximum = Math.Max(interval.IsrMaximum, us); }
            if (us > interval.Peak) { interval.Peak = us; interval.Driver = null; }
        }
        if (dpc) { _dpc++; _maxDpc = Math.Max(_maxDpc, us); } else { _isr++; _maxIsr = Math.Max(_maxIsr, us); }
        if (!_cpus.TryGetValue(cpu, out var core) && Space(_cpus.Count)) { core = new(); _cpus.Add(cpu, core); }
        if (core is not null) { Add(core, dpc, us); }
        var low = 0; var high = _images.Count - 1; var found = -1;
        while (low <= high) { var middle = low + (high - low) / 2; if (_images.Keys[middle] <= routine) { found = middle; low = middle + 1; } else { high = middle - 1; } }
        if (found < 0 || routine - _images.Values[found].Base >= _images.Values[found].Size) { _unmapped++; _game?.Record(dpc ? StallSource.Dpc : StallSource.Isr, milliseconds, null); return; }
        var name = _images.Values[found].Name;
        _game?.Record(dpc ? StallSource.Dpc : StallSource.Isr, milliseconds, name);
        if (interval is not null && us >= interval.Peak) { interval.Driver = name; }
        if (!_modules.TryGetValue(name, out var module) && Space(_modules.Count)) { module = new(); _modules.Add(name, module); }
        if (module is not null) { Add(module, dpc, us); }
    }
    private static void Add(Totals totals, bool dpc, double us) { if (dpc) { totals.Dpc++; totals.DpcMaximum = Math.Max(totals.DpcMaximum, us); } else { totals.Isr++; totals.IsrMaximum = Math.Max(totals.IsrMaximum, us); } totals.Total += us; totals.Maximum = Math.Max(totals.Maximum, us); }
    internal void HardFault(int thread, double milliseconds = 0)
    {
        _hard++; var interval = CurrentInterval(); if (interval is not null) { interval.Faults++; }
        if (!_threads.TryGetValue(thread, out var pid) || !_names.TryGetValue(pid, out var name)) { _unknownFaults++; _game?.Record(StallSource.HardFault, milliseconds, null); return; }
        _game?.Record(StallSource.HardFault, milliseconds, name.Name, pid);
        var key = (pid, name.Instance);
        if (interval is not null)
        {
            if (interval.Processes.TryGetValue(key, out var entry)) { interval.Processes[key] = (name.Name, entry.Count + 1); }
            else if (interval.Processes.Count < 64) { interval.Processes.Add(key, (name.Name, 1)); }
            else { interval.ProcessIncomplete = true; _timelineTruncated = true; }
        }
        if (_faults.TryGetValue(key, out var previous)) { _faults[key] = (name.Name, previous.Count + 1); }
        else if (Space(_faults.Count)) { _faults.Add(key, (name.Name, 1)); }
    }
    internal LatencyReport Build(Guid nonce, DateTimeOffset started, double seconds, string reason, long lost, bool stopped, long buffersLost = 0)
    {
        var modules = _modules.OrderByDescending(pair => pair.Value.Maximum).Take(128).Select(pair => new LatencyModuleRow(pair.Key, pair.Value.Dpc, pair.Value.Isr, pair.Value.Total, pair.Value.Maximum) { HighestDpcUs = pair.Value.DpcMaximum, HighestIsrUs = pair.Value.IsrMaximum }).ToArray();
        var processes = _faults.OrderByDescending(pair => pair.Value.Count).Take(128).Select(pair => new LatencyProcessRow(pair.Key.Pid, pair.Key.Instance, pair.Value.Name, pair.Value.Count)).ToArray();
        var cpus = _cpus.OrderBy(pair => pair.Key).Take(256).Select(pair => new LatencyCpuRow(pair.Key, pair.Value.Dpc, pair.Value.Isr, pair.Value.Total, pair.Value.Maximum) { HighestDpcUs = pair.Value.DpcMaximum, HighestIsrUs = pair.Value.IsrMaximum }).ToArray();
        var timeline = _intervals.Where(pair => pair.Key <= seconds).Select(pair =>
        {
            var interval = pair.Value;
            var process = interval.Processes.OrderByDescending(p => p.Value.Count).ThenBy(p => p.Key.Pid).FirstOrDefault();
            var identified = !interval.ProcessIncomplete && process.Value.Count > 0;
            return new LatencyInterval(pair.Key, interval.Dpc, interval.Isr, interval.DpcMaximum, interval.IsrMaximum, interval.Driver, interval.Faults,
                identified ? process.Key.Pid : null, identified ? process.Key.Instance : null, identified ? process.Value.Name : null, identified ? process.Value.Count : 0);
        }).ToArray();
        return new(3, nonce, started, seconds, reason, _events, lost, buffersLost, stopped,
            Limited || _modules.Count > 128 || _faults.Count > 128 || _cpus.Count > 256, _invalid, _unmapped, _unknownFaults, _dpc, _isr, _hard, _maxDpc, _maxIsr, modules, processes, cpus) { Gaming = _game?.Finish(seconds), IsrClasses = _isrClasses.OrderBy(pair => pair.Key.Opcode).ThenBy(pair => pair.Key.Version).ThenBy(pair => pair.Key.ReturnValue)
                .Select(pair => new LatencyIsrClass(pair.Key.Opcode, pair.Key.Version, pair.Key.ReturnValue, pair.Value.Isr, pair.Value.Total, pair.Value.Maximum)).ToArray(),
            IsrClassesComplete = _isrClasses.Values.Sum(row => row.Isr) == _isr,
            RequestedDurationSeconds = _duration, TimelineBucketSeconds = _bucket, Timeline = timeline, TimelineTruncated = _timelineTruncated || _intervals.Keys.Any(second => second > seconds) };
    }
}

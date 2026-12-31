using System.Globalization;

namespace Nexalyt.Modules.Telemetry.Gaming;

public readonly record struct GameFrame(long Qpc, double Milliseconds, bool GapBefore);

public sealed record GameFrameMetrics(double AverageFps, double P99Milliseconds, double? OnePercentLow,
    int StutterCandidates, int Intervals, double DurationSeconds)
{
    // Derived from complete retained intervals only. Never trust an imported tail value.
    [System.Text.Json.Serialization.JsonIgnore]
    public double? PointOnePercentLow { get; init; }
    public double MedianMilliseconds { get; init; }
    public double P95Milliseconds { get; init; }
    public bool PercentilesAreApproximate { get; init; }
    public bool HasPercentiles { get; init; } = true;
    public IReadOnlyList<GamingTimedSpike> TimedSpikes { get; init; } = [];
    public IReadOnlyList<GameFrame> FirstSpikes { get; init; } = [];
}

public readonly record struct GamingFrameTiming(double? CpuBusy, double? CpuWait, double? GpuBusy, double? GpuWait);
public readonly record struct GamingTimedSpike(GameFrame Frame, double Seconds)
{
    public GamingFrameTiming Timing { get; init; }
}
public readonly record struct GamingTimelinePoint(double StartSeconds, double EndSeconds, int Intervals, double MeanMilliseconds,
    double MinimumMilliseconds, double MaximumMilliseconds, bool GapBefore)
{
    public int Stutters { get; init; }
    public int PacingPairs { get; init; }
    public int UnevenPairs { get; init; }
    // Null for older archives. Two means alone do not prove they cover the same frames.
    public int? GpuPairs { get; init; }
    public GamingFrameTiming Timing { get; init; }
}

public readonly record struct GamingTimedFrame(double Seconds, GameFrame Frame, bool WasStutter);

public sealed record GameFrameSeries(string Application, int ProcessId, ulong SwapChain,
    GameFrame[] Frames, int Generated, int FrameTypeUnknown, int NotDisplayed, int Excluded)
{
    public GameFrameMetrics? Summary { get; init; }
    public GamingTimelinePoint[] Timeline { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<GamingTimelinePoint>? TimingTimeline { get; init; }
    public int[] Histogram { get; init; } = [];
    public IReadOnlyList<GamingTimedFrame> RangeFrames { get; init; } = [];
    public double? AnalysisStartSeconds { get; init; }
    public double? AnalysisEndSeconds { get; init; }
    public bool RangeFramesComplete => RangeFrames.Count == IntervalCount;

    // Pre-existing live archives end the last bucket at the last frame start.
    [System.Text.Json.Serialization.JsonIgnore]
    public double TimelineEnd
    {
        get
        {
            var end = Timeline.LastOrDefault().EndSeconds;
            if (RangeFramesComplete && RangeFrames.Count > 0)
            { return Math.Max(end, FrameEnd(RangeFrames[^1].Seconds, RangeFrames[^1].Frame)); }
            // A long run can retain the final spike even after the raw prefix runs out.
            if (Timeline.Length > 0 && Summary is { } summary)
            {
                var last = Timeline[^1];
                foreach (var spike in summary.TimedSpikes)
                {
                    if (spike.Seconds >= last.StartSeconds && spike.Seconds <= last.EndSeconds)
                    { end = Math.Max(end, FrameEnd(spike.Seconds, spike.Frame)); }
                }
            }
            return end;
        }
    }

    private static double FrameEnd(double start, GameFrame frame) =>
        Math.Round(start + frame.Milliseconds / 1000, 7);

    public GameFrameSeries? SelectRange(double start, double end, long? captureStart)
    {
        if (!(start >= 0 && end > start && double.IsFinite(end))) { return null; }
        // A selection wholly inside a stall has no frame starts. Include the
        // complete measured interval and expose the effective bounds to the UI.
        var requestedStart = start;
        var requestedEnd = end;
        void IncludeStall(double at, GameFrame frame)
        {
            if (frame.Milliseconds < 1000 || at >= requestedEnd) { return; }
            var until = FrameEnd(at, frame);
            if (until <= requestedStart) { return; }
            start = Math.Min(start, at);
            end = Math.Max(end, until);
        }
        foreach (var spike in Summary?.TimedSpikes ?? []) { IncludeStall(spike.Seconds, spike.Frame); }
        foreach (var sample in RangeFrames)
        {
            if (sample.Seconds >= requestedEnd) { break; }
            // A first frame or a frame after a gap lacks the 30-frame baseline.
            // Keep the duration even when this is not a classified stutter.
            IncludeStall(sample.Seconds, sample.Frame);
        }
        if (RangeFramesComplete || RangeFrames.Count > 0 && end <= RangeFrames[^1].Seconds)
        {
            var range = new GamingStreamAccumulator(captureStart ?? 0);
            foreach (var sample in RangeFrames)
            {
                if (sample.Seconds < start) { continue; }
                if (sample.Seconds >= end) { break; }
                var frame = captureStart.HasValue ? sample.Frame : sample.Frame with
                {
                    Qpc = (long)Math.Round(sample.Seconds * System.Diagnostics.Stopwatch.Frequency),
                };
                var timing = sample.WasStutter
                    ? Summary?.TimedSpikes.FirstOrDefault(spike => spike.Frame == sample.Frame).Timing ?? default
                    : default;
                range.Add(frame, sample.WasStutter, timing);
            }
            var selected = range.Build(Application, ProcessId, SwapChain, 0, 0, 0, 0);
            return selected.IntervalCount == 0 ? null : selected with
            {
                Frames = [],
                Summary = Refine(selected.Summary!, RangeFrames.Where(p => p.Seconds >= start && p.Seconds < end)),
                TimelineContinuityUnknown = TimelineContinuityUnknown,
                AnalysisStartSeconds = start,
                AnalysisEndSeconds = end,
                TimingTimeline = Timeline.Where(point => point.StartSeconds >= start && point.StartSeconds < end && point.EndSeconds <= end).ToArray(),
            };
        }

        // A long capture still has complete per-time-bucket totals. Avoid inventing a tail
        // distribution or allocating unbounded raw frames just for range review.
        var timelineEnd = TimelineEnd;
        var buckets = Timeline.Where(point => point.StartSeconds < end &&
            (point.EndSeconds > start || point.StartSeconds >= start || point == Timeline[^1] && timelineEnd > start)).ToArray();
        if (buckets.Length == 0) { return null; }
        var count = buckets.Sum(point => point.Intervals);
        var sum = buckets.Sum(point => point.MeanMilliseconds * point.Intervals);
        var spikes = Summary?.TimedSpikes.Where(spike =>
            spike.Seconds >= buckets[0].StartSeconds &&
            (spike.Seconds < buckets[^1].EndSeconds || buckets[^1] == Timeline[^1] && spike.Seconds == buckets[^1].EndSeconds)).ToArray() ?? [];
        return new(Application, ProcessId, SwapChain, [], 0, 0, 0, 0)
        {
            Timeline = buckets,
            TimelineContinuityUnknown = TimelineContinuityUnknown,
            AnalysisStartSeconds = buckets[0].StartSeconds,
            AnalysisEndSeconds = buckets[^1] == Timeline[^1] ? timelineEnd :
                end > requestedEnd ? Math.Max(buckets[^1].EndSeconds, end) : buckets[^1].EndSeconds,
            Summary = new(count * 1000d / sum, 0, null, buckets.Sum(point => point.Stutters), count, sum / 1000)
            {
                HasPercentiles = false,
                TimedSpikes = spikes,
                FirstSpikes = spikes.Select(spike => spike.Frame).ToArray(),
            },
        };
    }
    public bool TimelineContinuityUnknown { get; init; }
    public int IntervalCount => Summary?.Intervals ?? Frames.Length;
    public string Label => $"{Application} · PID {ProcessId} · 0x{SwapChain:X} · {IntervalCount:N0} khoảng khung hình";

    // Bounded by the existing 131,072 retained intervals across all streams.
    // Sort once when building an analysis view, never in the capture loop.
    private static GameFrameMetrics Refine(GameFrameMetrics m, IEnumerable<GamingTimedFrame> samples)
    {
        if (!m.HasPercentiles || m.Intervals <= 4096) { return m; }
        var sorted = samples.Select(p => p.Frame.Milliseconds).ToArray();
        if (sorted.Length != m.Intervals) { return m; }
        Array.Sort(sorted);
        var n = sorted.Length;
        double Slowest(int divisor)
        {
            var count = (n + divisor - 1) / divisor;
            var sum = 0d;
            for (var i = n - count; i < n; i++) { sum += sorted[i]; }
            return 1000d * count / sum;
        }
        return m with
        {
            MedianMilliseconds = (sorted[(n - 1) / 2] + sorted[n / 2]) / 2,
            P95Milliseconds = sorted[(int)Math.Ceiling(n * .95) - 1],
            P99Milliseconds = sorted[(int)Math.Ceiling(n * .99) - 1],
            OnePercentLow = Slowest(100),
            PointOnePercentLow = n >= 10_000 ? Slowest(1000) : null,
            PercentilesAreApproximate = false,
        };
    }

    public GameFrameMetrics? Calculate()
    {
        if (Summary is not null) { return RangeFramesComplete ? Refine(Summary, RangeFrames) : Summary; }
        if (Frames.Length == 0) { return null; }
        var sorted = new double[Frames.Length];
        Span<double> window = stackalloc double[30];
        Span<double> scratch = stackalloc double[30];
        var count = 0;
        var position = 0;
        var stutters = 0;
        var firstSpikes = new List<GameFrame>();
        var sum = 0d;
        for (var index = 0; index < Frames.Length; index++)
        {
            var frame = Frames[index];
            if (frame.GapBefore) { count = 0; position = 0; }
            var ms = frame.Milliseconds;
            sorted[index] = ms;
            sum += ms;
            if (count == window.Length && ms >= 12 && GamingStreamAccumulator.CouldBeSpike(ms, window))
            {
                window.CopyTo(scratch);
                scratch.Sort();
                if (GamingStreamAccumulator.IsSpike(ms, (scratch[14] + scratch[15]) / 2))
                {
                    stutters++;
                    if (firstSpikes.Count < 20) { firstSpikes.Add(frame); }
                }
            }
            window[position] = ms;
            position = (position + 1) % window.Length;
            count = Math.Min(count + 1, window.Length);
        }

        Array.Sort(sorted);
        var slow = (sorted.Length + 99) / 100;
        var tail = 0d;
        for (var i = sorted.Length - slow; i < sorted.Length; i++) { tail += sorted[i]; }
        return new(1000d * sorted.Length / sum, sorted[(int)Math.Ceiling(sorted.Length * .99) - 1],
            sorted.Length >= 1000 ? 1000d * slow / tail : null, stutters, sorted.Length, sum / 1000)
        {
            MedianMilliseconds = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2,
            P95Milliseconds = sorted[(int)Math.Ceiling(sorted.Length * .95) - 1],
            FirstSpikes = firstSpikes.AsReadOnly(),
        };
    }
}

public sealed record GamingTrace(GameFrameSeries[] Streams, int Rows, uint? EventsLost, uint? BuffersLost,
    uint? OverflowedPresents, bool LimitReached, bool UnlocatedLoss = false)
{
    public bool GpuTrackingRequested { get; init; }
    public bool HasPreStopEtwSnapshot { get; init; }
    public bool HasKnownLoss => EventsLost is > 0 || BuffersLost is > 0 || OverflowedPresents is > 0;
}

public static class GamingTraceReader
{
    public const int MaximumStreams = 32;
    public const long MaximumImportBytes = 8L * 1024 * 1024 * 1024;
    private const int MaximumLine = 4096;
    private const int RangeFrameBudget = 131_072;
    private const int MaximumColumns = 64;

    public static async Task<GamingTrace> ReadAsync(TextReader source, int? selectedPid, Action? onHeader, CancellationToken token, long? captureStart = null)
    {
        var rowsReader = new BoundedLines(source);
        var streams = new Dictionary<(int Pid, ulong Swap), StreamBuilder>();
        uint? eventsLost = null, buffersLost = null, overflow = null;
        // The status timer and CSV writer share stdout. A status print can precede the header
        // or split a CSV line between CRT writes. Remove only the exact supported status format,
        // and preserve/rejoin every CSV character rather than silently dropping a frame.
        async ValueTask<ReadOnlyMemory<char>?> NextCsvLine()
        {
            string? prefix = null;
            while (await rowsReader.ReadAsync(token).ConfigureAwait(false) is { } physical)
            {
                if (physical.Span.Trim().SequenceEqual("Started recording.") || physical.Span.Trim().SequenceEqual("Stopped recording.")) { continue; }
                var at = physical.Span.IndexOf("[ETW Status] ", StringComparison.Ordinal);
                if (at >= 0)
                {
                    var status = ReadEtwStatus(physical.Span[at..]);
                    if (Increased(eventsLost, status.Events) || Increased(buffersLost, status.Buffers) || Increased(overflow, status.Overflow))
                    { foreach (var builder in streams.Values) { builder.MarkGap(); } }
                    eventsLost = Maximum(eventsLost, status.Events);
                    buffersLost = Maximum(buffersLost, status.Buffers);
                    overflow = Maximum(overflow, status.Overflow);
                    if (at > 0) { prefix = (prefix ?? "") + physical[..at].ToString(); }
                    if (prefix?.Length > MaximumLine) { throw new InvalidDataException("CSV row exceeds 4 KiB."); }
                    continue;
                }
                if (prefix is null) { return physical; }
                if (prefix.Length + physical.Length > MaximumLine) { throw new InvalidDataException("CSV row exceeds 4 KiB."); }
                return (prefix + physical.ToString()).AsMemory();
            }
            if (!string.IsNullOrWhiteSpace(prefix)) { throw new InvalidDataException("Incomplete CSV row at capture end."); }
            return null;
        }
        var header = await NextCsvLine().ConfigureAwait(false);
        if (header is null) { return new([], 0, eventsLost, buffersLost, overflow, false); }
        var schema = Schema.Parse(header.Value.Span.TrimStart('\uFEFF'));
        onHeader?.Invoke();
        int rows = 0, rangeFramesRemaining = RangeFrameBudget;
        while (await NextCsvLine().ConfigureAwait(false) is { } line)
        {
            if (line.Span.IsWhiteSpace()) { continue; }
            ParseRow(line.Span, schema, selectedPid, streams, captureStart, ref rangeFramesRemaining, ref eventsLost, ref buffersLost, ref overflow);
            rows++;
        }

        return new(streams.Values.Select(s => s.Build()).OrderByDescending(s => s.IntervalCount)
            .ThenBy(s => s.ProcessId).ThenBy(s => s.SwapChain).ToArray(), rows,
            eventsLost, buffersLost, overflow, false) { GpuTrackingRequested = schema.GpuBusy >= 0 || schema.GpuWait >= 0 };
    }

    private static void ParseRow(ReadOnlySpan<char> line, Schema schema, int? selectedPid,
        Dictionary<(int Pid, ulong Swap), StreamBuilder> streams, long? captureStart,
        ref int rangeFramesRemaining, ref uint? eventsLost, ref uint? buffersLost, ref uint? overflow)
    {
        Span<Range> fields = stackalloc Range[MaximumColumns];
        var actualColumns = Split(line, fields);
        if (actualColumns != schema.Fields ||
            !int.TryParse(Cell(line, fields, schema.Pid), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) ||
            pid <= 0 || selectedPid is { } selected && pid != selected)
        {
            throw new InvalidDataException($"Unexpected benchmark process or CSV row ({actualColumns}/{schema.Fields} columns; status={line.StartsWith("[", StringComparison.Ordinal)}).");
        }
        var swap = Cell(line, fields, schema.Swap);
        if (!swap.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
            !ulong.TryParse(swap[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var address) ||
            !long.TryParse(Cell(line, fields, schema.Qpc), NumberStyles.None, CultureInfo.InvariantCulture, out var ticks))
        {
            throw new InvalidDataException("Expected a PresentMon v2 swap chain and CPUStartQPC.");
        }

        var name = Cell(line, fields, schema.Name);
        if (name.Length is < 1 or > 260) { throw new InvalidDataException("Invalid application name."); }
        if (!streams.TryGetValue((pid, address), out var stream))
        {
            if (streams.Count >= MaximumStreams) { throw new InvalidDataException("Trace has too many streams."); }
            var app = name.ToString();
            if (app.Any(char.IsControl)) { throw new InvalidDataException("Invalid application name."); }
            streams.Add((pid, address), stream = new(app, pid, address, captureStart));
        }
        else if (!name.Equals(stream.Name, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Multiple application names share a process and swap chain.");
        }

        var lost = Count(line, fields, schema.EventsLost);
        var buffers = Count(line, fields, schema.BuffersLost);
        var overflowed = Count(line, fields, schema.Overflow);
        var discontinuity = Increased(eventsLost, lost) || Increased(buffersLost, buffers) || Increased(overflow, overflowed);
        eventsLost = Maximum(eventsLost, lost);
        buffersLost = Maximum(buffersLost, buffers);
        overflow = Maximum(overflow, overflowed);

        if (discontinuity) { foreach (var builder in streams.Values) { builder.MarkGap(); } }
        var frameType = Cell(line, fields, schema.FrameType);
        var display = Cell(line, fields, schema.Displayed);
        var interval = Cell(line, fields, schema.Interval);
        var timing = new GamingFrameTiming(ReadTiming(line, fields, schema.CpuBusy), ReadTiming(line, fields, schema.CpuWait),
            ReadTiming(line, fields, schema.GpuBusy), ReadTiming(line, fields, schema.GpuWait));
        stream.Add(frameType, display, interval, ticks, discontinuity, timing, ref rangeFramesRemaining);
    }

    private static (uint Events, uint Buffers, uint Overflow) ReadEtwStatus(ReadOnlySpan<char> line)
    {
        static uint Counter(ReadOnlySpan<char> text, string key)
        {
            var start = text.IndexOf(key, StringComparison.Ordinal);
            if (start < 0) { throw new InvalidDataException("Invalid ETW status line."); }
            start += key.Length;
            var end = start;
            while (end < text.Length && char.IsAsciiDigit(text[end])) { end++; }
            if (!uint.TryParse(text[start..end], NumberStyles.None, CultureInfo.InvariantCulture, out var count))
            { throw new InvalidDataException("Invalid ETW status counter."); }
            return count;
        }
        return (Counter(line, "EventsLost="), Counter(line, "BuffersLost="), Counter(line, "OverflowedPresents="));
    }

    private static double? ReadTiming(ReadOnlySpan<char> line, Span<Range> fields, int index) =>
        index >= 0 && double.TryParse(Cell(line, fields, index), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
        value is >= 0 and <= 60_000 ? value : null;

    private static bool Increased(uint? previous, uint? current) => current > (previous ?? 0);
    private static uint? Maximum(uint? previous, uint? current) =>
        current is { } value ? Math.Max(previous ?? 0, value) : previous;
    private static uint? Count(ReadOnlySpan<char> line, Span<Range> fields, int index) =>
        index >= 0 && uint.TryParse(Cell(line, fields, index), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static ReadOnlySpan<char> Cell(ReadOnlySpan<char> line, Span<Range> fields, int index) => line[fields[index]];

    private static int Split(ReadOnlySpan<char> line, Span<Range> fields)
    {
        if (line.Length > MaximumLine) { throw new InvalidDataException("CSV row exceeds 4 KiB."); }
        var count = 0;
        var pos = 0;
        while (true)
        {
            if (count == fields.Length) { throw new InvalidDataException("Too many CSV columns."); }
            if (pos < line.Length && line[pos] == '"')
            {
                var start = ++pos;
                while (pos < line.Length && line[pos] != '"') { pos++; }
                if (pos == line.Length) { throw new InvalidDataException("Unterminated CSV field."); }
                fields[count++] = start..pos;
                pos++;
                if (pos < line.Length && line[pos] != ',') { throw new InvalidDataException("Invalid quoted CSV field."); }
            }
            else
            {
                var start = pos;
                while (pos < line.Length && line[pos] != ',') { pos++; }
                fields[count++] = start..pos;
            }
            if (pos == line.Length) { return count; }
            pos++;
        }
    }

    private sealed class BoundedLines(TextReader source)
    {
        private readonly char[] _input = new char[4096];
        private readonly char[] _line = new char[MaximumLine];
        private int _position, _available;

        private ReadOnlyMemory<char> Line(int length) =>
            _line.AsMemory(0, length > 0 && _line[length - 1] == '\r' ? length - 1 : length);

        internal async ValueTask<ReadOnlyMemory<char>?> ReadAsync(CancellationToken token)
        {
            var length = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (_position == _available)
                {
                    _available = await source.ReadAsync(_input.AsMemory(), token).ConfigureAwait(false);
                    _position = 0;
                    if (_available == 0) { return length == 0 ? default(ReadOnlyMemory<char>?) : Line(length); }
                }
                var newline = Array.IndexOf(_input, '\n', _position, _available - _position);
                var end = newline < 0 ? _available : newline;
                var count = end - _position;
                if (count > MaximumLine - length) { throw new InvalidDataException("CSV row exceeds 4 KiB."); }
                Array.Copy(_input, _position, _line, length, count);
                length += count;
                _position = end + (newline < 0 ? 0 : 1);
                if (newline >= 0) { return Line(length); }
            }
        }
    }

    private sealed record Schema(int Fields, int Name, int Pid, int Swap, int Qpc, int Interval, int Displayed,
        int FrameType, int EventsLost, int BuffersLost, int Overflow, int CpuBusy, int CpuWait, int GpuBusy, int GpuWait)
    {
        public static Schema Parse(ReadOnlySpan<char> header)
        {
            Span<Range> fields = stackalloc Range[MaximumColumns];
            var length = Split(header, fields);
            var names = new Dictionary<string, int>(length, StringComparer.Ordinal);
            for (var i = 0; i < length; i++)
            {
                if (!names.TryAdd(Cell(header, fields, i).ToString(), i)) { throw new InvalidDataException("Duplicate CSV column."); }
            }
            int Required(string name) => names.TryGetValue(name, out var index)
                ? index : throw new InvalidDataException("Cần CSV PresentMon v2 với CPUStartQPC và FrameType.");
            return new(length, Required("Application"), Required("ProcessID"), Required("SwapChainAddress"),
                Required("CPUStartQPC"), Required("FrameTime"), Required("DisplayedTime"), Required("FrameType"),
                names.GetValueOrDefault("EtwEventsLost", -1), names.GetValueOrDefault("EtwBuffersLost", -1),
                names.GetValueOrDefault("OverflowedPresents", -1), names.GetValueOrDefault("CPUBusy", -1),
                names.GetValueOrDefault("CPUWait", -1), names.GetValueOrDefault("GPUBusy", -1), names.GetValueOrDefault("GPUWait", -1));
        }
    }

    private sealed class StreamBuilder(string name, int pid, ulong swap, long? captureStart)
    {
        private readonly GamingStreamAccumulator _measurements = new(captureStart);
        private readonly List<GamingTimedFrame> _rangeFrames = [];
        private long _lastQpc = -1;
        private bool _gap = true;
        private int _generated, _unknown, _notDisplayed, _excluded;
        public string Name { get; } = name;
        public void MarkGap() { _gap = true; _lastQpc = -1; }

        public void Add(ReadOnlySpan<char> kind, ReadOnlySpan<char> display, ReadOnlySpan<char> interval, long ticks, bool discontinuity, GamingFrameTiming timing, ref int rangeFramesRemaining)
        {
            if (display.SequenceEqual("NA")) { _notDisplayed++; }
            if (kind.SequenceEqual("Intel XeSS-FG") || kind.SequenceEqual("AMD AFMF"))
            { _generated++; return; }
            if (!kind.SequenceEqual("Application"))
            { _unknown++; _gap = true; _lastQpc = -1; return; }
            if (ticks <= _lastQpc || _lastQpc < 0 || discontinuity ||
                !double.TryParse(interval, NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) ||
                !double.IsFinite(ms) || ms is < 0.000001 or > 60_000)
            {
                _excluded++;
                _lastQpc = Math.Max(_lastQpc, ticks);
                _gap = true;
                return;
            }
            var frame = new GameFrame(ticks, ms, _gap);
            var stutter = _measurements.Add(frame, timing: timing);
            if (rangeFramesRemaining > 0)
            {
                _rangeFrames.Add(new(_measurements.ElapsedSeconds, frame, stutter));
                rangeFramesRemaining--;
            }
            _lastQpc = ticks;
            _gap = false;
        }

        public GameFrameSeries Build() => _measurements.Build(Name, pid, swap, _generated, _unknown, _notDisplayed, _excluded) with
        { RangeFrames = _rangeFrames };
    }
}

internal sealed class GamingStreamAccumulator(long? captureStart)
{
    private const int ExactWindow = 4096;
    private const int TimelineCapacity = 512;
    private const int Subdivisions = 64;
    private const int BucketBaseExponent = -20;
    private const double MinimumBucketTime = 1d / (1 << -BucketBaseExponent);
    private const int HistogramCapacity = (16 - BucketBaseExponent) * Subdivisions + 1;
    private readonly List<GameFrame> _exact = [];
    private readonly double[] _recent = new double[30];
    private readonly int[] _displayHistogram = new int[17];
    private readonly Bucket[] _timeline = new Bucket[TimelineCapacity];
    private readonly List<GamingTimedSpike> _spikes = [];
    private int[]? _counts;
    private double[]? _sums;
    private int _count, _recentCount, _recentNext, _stutters;
    private double _sum, _correction, _seconds, _period = 1, _previous;
    private bool _previousWasSpike;

    internal double ElapsedSeconds => _seconds;

    // Floor prevents timer noise at very high FPS. The relative criterion tracks scene cadence.
    internal static bool IsSpike(double duration, double median) =>
        duration >= 12 && duration - median >= 6 && duration >= 2.5 * median;

    internal static bool CouldBeSpike(double duration, ReadOnlySpan<double> window)
    {
        foreach (var candidate in window)
        {
            if (IsSpike(duration, candidate)) { return true; }
        }
        return false;
    }

    internal bool Add(GameFrame frame, bool? knownStutter = null, GamingFrameTiming timing = default)
    {
        var ms = frame.Milliseconds;
        var relativeStart = _sum / 1000;
        var adjusted = ms - _correction;
        var updated = _sum + adjusted;
        _correction = (updated - _sum) - adjusted;
        _sum = updated;
        _count++;
        _seconds = captureStart is { } start
            ? Math.Max(_seconds, System.Diagnostics.Stopwatch.GetElapsedTime(start, frame.Qpc).TotalSeconds)
            : relativeStart;

        if (_counts is null && _exact.Count < ExactWindow)
        { _exact.Add(frame); }
        else
        {
            if (_counts is null)
            {
                _counts = new int[HistogramCapacity];
                _sums = new double[HistogramCapacity];
                foreach (var prior in _exact) { AddQuantile(prior.Milliseconds); }
                _exact.Clear();
            }
            AddQuantile(ms);
        }
        _displayHistogram[(int)Math.Min(16, ms / 4)]++;
        var stutter = false;
        if (frame.GapBefore) { _recentCount = _recentNext = 0; }
        if (knownStutter == true) { AddSpike(frame, timing); stutter = true; }
        else if (knownStutter is null && _recentCount == _recent.Length && ms >= 12 && CouldBeSpike(ms, _recent))
        {
            Span<double> ordered = stackalloc double[30];
            _recent.CopyTo(ordered);
            ordered.Sort();
            if (IsSpike(ms, (ordered[14] + ordered[15]) / 2)) { AddSpike(frame, timing); stutter = true; }
        }
        _recent[_recentNext] = ms;
        _recentNext = (_recentNext + 1) % _recent.Length;
        _recentCount = Math.Min(_recentCount + 1, _recent.Length);

        while (_seconds / _period >= TimelineCapacity)
        {
            for (var i = 0; i < TimelineCapacity / 2; i++)
            {
                var combined = _timeline[2 * i];
                combined.Merge(_timeline[2 * i + 1]);
                _timeline[i] = combined;
            }
            Array.Clear(_timeline, TimelineCapacity / 2, TimelineCapacity / 2);
            _period *= 2;
        }
        var paired = !frame.GapBefore && _previous > 0 && !_previousWasSpike && !stutter;
        var uneven = paired && Math.Abs(ms - _previous) >= Math.Max(3, .35 * Math.Min(ms, _previous));
        _timeline[(int)(_seconds / _period)].Add(ms, frame.GapBefore, stutter, paired, uneven, timing);
        _previous = ms;
        _previousWasSpike = stutter;
        return stutter;
    }

    private void AddQuantile(double ms)
    {
        var bits = BitConverter.DoubleToInt64Bits(Math.Max(ms, MinimumBucketTime));
        var exponent = (int)(bits >> 52) - 1023 - BucketBaseExponent;
        var mantissa = (int)((bits >> 46) & (Subdivisions - 1));
        var index = 1 + exponent * Subdivisions + mantissa;
        if (ms < MinimumBucketTime) { index = 0; }
        _counts![index]++;
        _sums![index] += ms;
    }

    private void AddSpike(GameFrame frame, GamingFrameTiming timing)
    {
        _stutters++;
        if (_spikes.Count < 20) { _spikes.Add(new(frame, _seconds) { Timing = timing }); return; }
        var weakest = 0;
        for (var i = 1; i < _spikes.Count; i++)
        {
            if (_spikes[i].Frame.Milliseconds < _spikes[weakest].Frame.Milliseconds) { weakest = i; }
        }
        if (frame.Milliseconds > _spikes[weakest].Frame.Milliseconds) { _spikes[weakest] = new(frame, _seconds) { Timing = timing }; }
    }

    internal GameFrameSeries Build(string name, int pid, ulong swap, int generated, int unknown, int notDisplayed, int excluded)
    {
        if (_count == 0) { return new(name, pid, swap, [], generated, unknown, notDisplayed, excluded); }
        var exactFrames = _exact.ToArray();
        var exact = _counts is null ? exactFrames.Select(frame => frame.Milliseconds).Order().ToArray() : null;
        var slow = (_count + 99) / 100;
        double At(int rank)
        {
            if (exact is not null) { return exact[rank - 1]; }
            for (var i = 0; i < _counts!.Length; i++)
            {
                if (rank <= _counts[i]) { return _sums![i] / _counts[i]; }
                rank -= _counts[i];
            }
            throw new InvalidOperationException("Frame histogram count does not match the sample count.");
        }

        var tail = 0d;
        if (exact is not null)
        {
            for (var i = exact.Length - slow; i < exact.Length; i++) { tail += exact[i]; }
        }
        else
        {
            var remaining = slow;
            for (var i = _counts!.Length - 1; i >= 0 && remaining > 0; i--)
            {
                var take = Math.Min(remaining, _counts[i]);
                if (take == 0) { continue; }
                tail += _sums![i] * take / _counts[i];
                remaining -= take;
            }
        }

        var points = new List<GamingTimelinePoint>();
        var empty = true;
        for (var i = 0; i < _timeline.Length; i++)
        {
            var bucket = _timeline[i];
            if (bucket.Count == 0) { empty = true; continue; }
            points.Add(new(i * _period, Math.Min((i + 1) * _period, _seconds + _previous / 1000), bucket.Count,
                Math.Clamp(bucket.Sum / bucket.Count, bucket.Min, bucket.Max), bucket.Min, bucket.Max, empty || bucket.Gap)
            {
                Stutters = bucket.Stutters,
                PacingPairs = bucket.Pairs,
                UnevenPairs = bucket.Uneven,
                GpuPairs = bucket.GpuPairs,
                Timing = new(bucket.CpuBusy.Mean, bucket.CpuWait.Mean, bucket.GpuBusy.Mean, bucket.GpuWait.Mean),
            });
            empty = false;
        }
        var spikes = _spikes.OrderByDescending(spike => spike.Frame.Milliseconds).ThenBy(spike => spike.Seconds).ToArray();
        return new(name, pid, swap, exactFrames, generated, unknown, notDisplayed, excluded)
        {
            Timeline = points.ToArray(),
            Histogram = _displayHistogram,
            Summary = new(1000d * _count / _sum, At((int)Math.Ceiling(_count * .99)), _count >= 1000 ? 1000d * slow / tail : null,
                _stutters, _count, _sum / 1000)
            {
                MedianMilliseconds = (At((_count + 1) / 2) + At(_count / 2 + 1)) / 2,
                P95Milliseconds = At((int)Math.Ceiling(_count * .95)),
                PercentilesAreApproximate = exact is null,
                FirstSpikes = spikes.Select(spike => spike.Frame).ToArray(),
                TimedSpikes = spikes,
            },
        };
    }

    private struct TimingMean
    {
        private double _sum;
        private int _count;
        internal readonly double? Mean => _count == 0 ? null : _sum / _count;
        internal void Add(double? value)
        {
            if (value is not { } number) { return; }
            _sum += number;
            _count++;
        }
        internal void Merge(TimingMean following)
        {
            _sum += following._sum;
            _count += following._count;
        }
    }

    private struct Bucket
    {
        internal int Count, Stutters, Pairs, Uneven, GpuPairs;
        internal TimingMean CpuBusy, CpuWait, GpuBusy, GpuWait;
        internal double Sum, Min, Max;
        internal bool Gap;

        internal void Add(double ms, bool gap, bool stutter, bool paired, bool uneven, GamingFrameTiming timing)
        {
            Min = Count == 0 ? ms : Math.Min(Min, ms);
            Max = Math.Max(Max, ms);
            Count++;
            Sum += ms;
            Gap |= gap;
            if (stutter) { Stutters++; }
            if (paired) { Pairs++; }
            if (uneven) { Uneven++; }
            CpuBusy.Add(timing.CpuBusy); CpuWait.Add(timing.CpuWait);
            GpuBusy.Add(timing.GpuBusy); GpuWait.Add(timing.GpuWait);
            if (timing.GpuBusy.HasValue && timing.GpuWait.HasValue) { GpuPairs++; }
        }

        internal void Merge(Bucket following)
        {
            if (following.Count == 0) { return; }
            if (Count == 0) { this = following; return; }
            Min = Math.Min(Min, following.Min);
            Max = Math.Max(Max, following.Max);
            Count += following.Count;
            Stutters += following.Stutters;
            Pairs += following.Pairs; Uneven += following.Uneven;
            GpuPairs += following.GpuPairs;
            CpuBusy.Merge(following.CpuBusy); CpuWait.Merge(following.CpuWait);
            GpuBusy.Merge(following.GpuBusy); GpuWait.Merge(following.GpuWait);
            Sum += following.Sum;
            Gap |= following.Gap;
        }
    }
}

using System.Globalization;

namespace Nexalyt.Modules.Telemetry.Gaming;

public readonly record struct GameFrame(long Qpc, double Milliseconds, bool GapBefore);

public sealed record GameFrameMetrics(double AverageFps, double P99Milliseconds, double? OnePercentLow,
    int StutterCandidates, int Intervals, double DurationSeconds)
{
    public double MedianMilliseconds { get; init; }
    public double P95Milliseconds { get; init; }
    public IReadOnlyList<GameFrame> FirstSpikes { get; init; } = [];
}

public sealed record GameFrameSeries(string Application, int ProcessId, ulong SwapChain,
    GameFrame[] Frames, int Generated, int FrameTypeUnknown, int NotDisplayed, int Excluded)
{
    public string Label => $"{Application} · PID {ProcessId} · 0x{SwapChain:X} · {Frames.Length:N0} khoảng khung hình";

    public GameFrameMetrics? Calculate()
    {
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
            if (count == window.Length && ms > 50)
            {
                window.CopyTo(scratch);
                scratch.Sort();
                if (ms > 3 * (scratch[14] + scratch[15]) / 2)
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
    public bool HasKnownLoss => EventsLost is > 0 || BuffersLost is > 0 || OverflowedPresents is > 0;
}

public static class GamingTraceReader
{
    public const int MaximumRows = 120_000;
    public const int MaximumStreams = 32;
    public const long MaximumImportBytes = 32L * 1024 * 1024;
    private const int MaximumLine = 4096;
    private const int MaximumColumns = 64;

    public static async Task<GamingTrace> ReadAsync(TextReader source, int? selectedPid, Action? onHeader, CancellationToken token)
    {
        var rowsReader = new BoundedLines(source);
        var header = await rowsReader.ReadAsync(token).ConfigureAwait(false);
        if (header is null) { return new([], 0, null, null, null, false); }
        var schema = Schema.Parse(header.TrimStart('\uFEFF'));
        onHeader?.Invoke();
        var streams = new Dictionary<(int Pid, ulong Swap), StreamBuilder>();
        int rows = 0;
        uint? eventsLost = null, buffersLost = null, overflow = null;
        var limited = false;
        while (await rowsReader.ReadAsync(token).ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) { continue; }
            if (rows == MaximumRows) { limited = true; break; }
            ParseRow(line, schema, selectedPid, streams, ref eventsLost, ref buffersLost, ref overflow);
            rows++;
        }

        return new(streams.Values.Select(s => s.Build()).OrderByDescending(s => s.Frames.Length)
            .ThenBy(s => s.ProcessId).ThenBy(s => s.SwapChain).ToArray(), rows,
            eventsLost, buffersLost, overflow, limited);
    }

    private static void ParseRow(string line, Schema schema, int? selectedPid,
        Dictionary<(int Pid, ulong Swap), StreamBuilder> streams,
        ref uint? eventsLost, ref uint? buffersLost, ref uint? overflow)
    {
        Span<Range> fields = stackalloc Range[MaximumColumns];
        if (Split(line, fields) != schema.Fields ||
            !int.TryParse(Cell(line, fields, schema.Pid), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) ||
            pid <= 0 || selectedPid is { } selected && pid != selected)
        {
            throw new InvalidDataException("Unexpected benchmark process or CSV row.");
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
            streams.Add((pid, address), stream = new(app, pid, address));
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
        stream.Add(frameType, display, interval, ticks, discontinuity);
    }

    private static bool Increased(uint? previous, uint? current) => current > (previous ?? 0);
    private static uint? Maximum(uint? previous, uint? current) =>
        current is { } value ? Math.Max(previous ?? 0, value) : previous;
    private static uint? Count(string line, Span<Range> fields, int index) =>
        index >= 0 && uint.TryParse(Cell(line, fields, index), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static ReadOnlySpan<char> Cell(string line, Span<Range> fields, int index) => line.AsSpan()[fields[index]];

    private static int Split(string line, Span<Range> fields)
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

        internal async ValueTask<string?> ReadAsync(CancellationToken token)
        {
            var length = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (_position == _available)
                {
                    _available = await source.ReadAsync(_input.AsMemory(), token).ConfigureAwait(false);
                    _position = 0;
                    if (_available == 0) { return length == 0 ? null : new string(_line, 0, length).TrimEnd('\r'); }
                }
                var newline = Array.IndexOf(_input, '\n', _position, _available - _position);
                var end = newline < 0 ? _available : newline;
                var count = end - _position;
                if (count > MaximumLine - length) { throw new InvalidDataException("CSV row exceeds 4 KiB."); }
                Array.Copy(_input, _position, _line, length, count);
                length += count;
                _position = end + (newline < 0 ? 0 : 1);
                if (newline >= 0) { return new string(_line, 0, length).TrimEnd('\r'); }
            }
        }
    }

    private sealed record Schema(int Fields, int Name, int Pid, int Swap, int Qpc, int Interval, int Displayed,
        int FrameType, int EventsLost, int BuffersLost, int Overflow)
    {
        public static Schema Parse(string header)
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
                names.GetValueOrDefault("OverflowedPresents", -1));
        }
    }

    private sealed class StreamBuilder(string name, int pid, ulong swap)
    {
        private readonly List<GameFrame> _frames = [];
        private long _lastQpc = -1;
        private bool _gap = true;
        private int _generated, _unknown, _notDisplayed, _excluded;
        public string Name { get; } = name;
        public void MarkGap() { _gap = true; _lastQpc = -1; }

        public void Add(ReadOnlySpan<char> kind, ReadOnlySpan<char> display, ReadOnlySpan<char> interval, long ticks, bool discontinuity)
        {
            if (display.SequenceEqual("NA")) { _notDisplayed++; }
            if (kind.SequenceEqual("Intel XeSS-FG") || kind.SequenceEqual("AMD AFMF"))
            { _generated++; return; }
            if (!kind.SequenceEqual("Application"))
            { _unknown++; _gap = true; _lastQpc = -1; return; }
            if (ticks <= _lastQpc || _lastQpc < 0 || discontinuity ||
                !double.TryParse(interval, NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) ||
                !double.IsFinite(ms) || ms is <= 0 or > 60_000)
            {
                _excluded++;
                _lastQpc = Math.Max(_lastQpc, ticks);
                _gap = true;
                return;
            }
            _frames.Add(new(ticks, ms, _gap));
            _lastQpc = ticks;
            _gap = false;
        }

        public GameFrameSeries Build() => new(Name, pid, swap, _frames.ToArray(), _generated, _unknown, _notDisplayed, _excluded);
    }
}

using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Desktop;

internal sealed record GamingDriver(string Model, string? Version);

// Inventory at capture, distinct from identity-bound live readings. No machine IDs or paths.
internal sealed record GamingMachine(string? Cpu, int? Cores, int? Threads, long? RamBytes, string? MemoryType,
    uint? Speed, int WindowsBuild, GamingDriver[] Graphics)
{
    internal static bool SafeModel(string name) =>
        Nexalyt.Contracts.PerformanceCounterReading.IsAdapterNameSafe(name) &&
        name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '(' or ')' or '-' or '.' or '+' or '®' or '™' or ',');
    private static bool MemoryKind(string? type) => type is null or "DDR" or "DDR2" or "DDR3" or "DDR4" or "DDR5"
        or "LPDDR" or "LPDDR2" or "LPDDR3" or "LPDDR4" or "LPDDR5";

    internal bool Valid => (Cpu is null || SafeModel(Cpu)) && Cores is null or > 0 and <= 65536 &&
        Threads is null or > 0 and <= 65536 && RamBytes is null or > 0 && MemoryKind(MemoryType) &&
        Speed is null or > 0 and <= 100000 && WindowsBuild is > 0 and <= 999999 &&
        Graphics is { Length: <= 8 } && Graphics.All(g => g?.Model is { } name && SafeModel(name) &&
            GamingSessionView.ValidVersion(g.Version)) &&
        Graphics.DistinctBy(g => g.Model, StringComparer.OrdinalIgnoreCase).Count() == Graphics.Length;

    internal static GamingMachine Snapshot(SystemOverview info, int build, IEnumerable<GamingDriver> drivers)
    {
        // Windows has one VideoN entry per output. Conflicting driver values cannot be resolved by name.
        var graphics = drivers.Where(d => SafeModel(d.Model))
            .GroupBy(d => d.Model, StringComparer.OrdinalIgnoreCase).Take(8)
            .Select(group => new GamingDriver(group.Key, group.Select(g => g.Version).Distinct().ToArray() is [var v] &&
                GamingSessionView.ValidVersion(v) ? v : null)).ToArray();
        return new(info.ProcessorModel is { } name && SafeModel(name) ? name : null,
            info.PhysicalCores is > 0 and <= 65536 ? info.PhysicalCores : null,
            info.LogicalThreads is > 0 and <= 65536 ? info.LogicalThreads : null, info.MemoryBytes is > 0 ? info.MemoryBytes : null,
            MemoryKind(info.MemoryType) ? info.MemoryType : null, info.MemorySpeedMtPerSecond is > 0 and <= 100000 ? info.MemorySpeedMtPerSecond : null,
            build, graphics);
    }

    internal string Description
    {
        get
        {
            var items = new List<string> { $"Windows build {WindowsBuild}" };
            if (Cpu is not null) { items.Add(Cpu); }
            if (Cores is not null && Threads is not null) { items.Add($"{Cores} nhân / {Threads} luồng"); }
            if (RamBytes is { } bytes) { items.Add($"{bytes / 1073741824d:0.##} GiB RAM"); }
            if (MemoryType is not null) { items.Add(MemoryType); }
            if (Speed is not null) { items.Add($"{Speed} MT/s"); }
            return string.Join(" · ", items) + string.Concat(Graphics.Select(g =>
                $"\n{g.Model} · " + (g.Version is null ? "Windows không trả về một phiên bản duy nhất" : "Driver " + g.Version)));
        }
    }

    internal bool DiffersFrom(GamingMachine other)
    {
        static bool Different<T>(T a, T b) => a is not null && b is not null && !Equals(a, b);
        return WindowsBuild != other.WindowsBuild || Different(Cpu, other.Cpu) || Different(Cores, other.Cores) ||
            Different(Threads, other.Threads) || Different(RamBytes, other.RamBytes) || Different(MemoryType, other.MemoryType) ||
            Different(Speed, other.Speed) || Graphics.Length > 0 && other.Graphics.Length > 0 &&
            !Graphics.Select(g => g.Model).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(other.Graphics.Select(g => g.Model));
    }

    internal (GamingDriver A, GamingDriver B)[] Changes(GamingMachine other) =>
        Graphics.Join(other.Graphics, g => g.Model, g => g.Model, (a, b) => (A: a, B: b), StringComparer.OrdinalIgnoreCase)
            .Where(p => p.A.Version is not null && p.B.Version is not null && p.A.Version != p.B.Version).ToArray();
}

// User-selected, immutable benchmark export; not the continuous recording writer.
internal sealed record GamingBenchmarkFile(int Schema, long QpcFrequency, string Name, string Source,
    DateTimeOffset At, long? CaptureStart, double DurationSeconds, string? EndEvent,
    GamingTrace Trace, GamingHardwarePoint[] Hardware, GamingProcessPoint[] Processes)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public GamingEvidence? Investigation { get; init; }
    public GamingMachine? Machine { get; init; }
    public string? DriverVersion { get; init; }
    public DateTimeOffset? CaptureStartUtc { get; init; }
    public double? ClockUncertaintySeconds { get; init; }
    internal static GamingBenchmarkFile From(GamingSessionView session) => new(2, Stopwatch.Frequency,
        session.Name, session.Source, session.At, session.CaptureStart, session.DurationSeconds,
        session.EndEvent, session.Trace, (session.RecordedHardware ?? session.Hardware.Timeline).ToArray(), session.Processes.ToArray())
    { Investigation = session.Investigation, Machine = session.Machine, DriverVersion = session.DriverVersion, CaptureStartUtc = session.CaptureStartUtc, ClockUncertaintySeconds = session.ClockUncertaintySeconds };

    internal GamingSessionView ToSession(string filename)
    {
        Validate();
        var points = Hardware.Select(p => GamingDiagnosis.QualifiedGpu(p)!).ToArray();
        var hardware = new GamingHardwareSummary(points.Length, points.Average(p => p.Cpu),
            points.Average(p => p.Ram), points.Average(p => p.Gpu))
        { Timeline = points };
        var streams = Trace.Streams.Where(s => s.IntervalCount > 0)
            .Select(s => new GamingStreamView(s, s.Calculate(), Trace.UnlocatedLoss)).ToArray();
        return new(Name, Source, Trace, streams, hardware, At)
        {
            CaptureStart = CaptureStart,
            CaptureStartUtc = Schema >= 2 ? CaptureStartUtc : null,
            ClockUncertaintySeconds = Schema >= 2 ? ClockUncertaintySeconds : null,
            DurationSeconds = DurationSeconds,
            EndEvent = EndEvent,
            Investigation = Investigation,
            Processes = Processes,
            RecordedHardware = Hardware,
            Machine = Machine,
            DriverVersion = DriverVersion,
            ImportName = filename
        };
    }

    internal void Validate()
    {
        if (Investigation is not null && (CaptureStart is null || Schema < 2)) { throw new InvalidDataException("Thiếu gốc thời gian truy vết."); }
        Investigation?.Validate(DurationSeconds);
        static bool Positive(double n) => double.IsFinite(n) && n > 0;
        static bool Time(double n) => double.IsFinite(n) && n >= 0;
        static bool Optional(double? n, double maximum = double.MaxValue) => n is null || Time(n.Value) && n <= maximum;
        static bool Ordered(IEnumerable<double> times) => times.Zip(times.Skip(1)).All(pair => pair.Second > pair.First);
        if (CaptureStartUtc.HasValue != ClockUncertaintySeconds.HasValue ||
            ClockUncertaintySeconds is { } uncertainty && (!double.IsFinite(uncertainty) || uncertainty < 0 || uncertainty > 2) ||
            CaptureStartUtc.HasValue && (Schema < 2 || CaptureStart is null || DurationSeconds > (DateTimeOffset.MaxValue - CaptureStartUtc.Value).TotalSeconds))
        { throw new InvalidDataException("Mốc UTC của phiên chưa hợp lệ; không đối chiếu sự kiện Windows."); }
        if (Machine is { Valid: false } || !GamingSessionView.ValidVersion(DriverVersion) || Schema is not (1 or 2) || QpcFrequency != Stopwatch.Frequency || string.IsNullOrWhiteSpace(Name) || Name.Length > 512 ||
            Source is null || Source.Length > 256 || EndEvent?.Length > 4096 || !Time(DurationSeconds) || DurationSeconds >= TimeSpan.MaxValue.TotalSeconds || CaptureStart is < 0 ||
            Trace?.Streams is not { Length: > 0 and <= 32 } || Hardware is null || Hardware.Length > 3602 ||
            Processes is null || Processes.Length > 1802)
        { throw new InvalidDataException("Phiên benchmark không hợp lệ hoặc dùng phiên bản/đồng hồ chưa hỗ trợ."); }
        static bool InvalidAdapters(GamingHardwarePoint p) => p.SeparateAdapters is { } rows &&
            (p.GpuIdentityVerified || p.GpuHeat is not null || p.GpuAdapterKey is not null || p.Gpu is not null || p.GpuTemperature is not null ||
             p.GpuPower is not null || p.GpuClockMhz is not null || p.VramUsed is not null || p.VramTotal is not null ||
             rows.Length is < 1 or > 8 || rows.Any(r => r is null || string.IsNullOrWhiteSpace(r.Key) || r.Key.Length > 128 ||
                r.Name is null || !Nexalyt.Contracts.PerformanceCounterReading.IsAdapterNameSafe(r.Name) ||
                r.Heat is { Valid: false } || !Optional(r.Load, 100) || !Optional(r.Temperature, 150) || !Optional(r.Power) || !Optional(r.ClockMhz) ||
                !Optional(r.UsedGiB) || !Optional(r.CapacityGiB)) || rows.Select(r => r.Key).Distinct(StringComparer.Ordinal).Count() != rows.Length);
        long ranges = 0;
        foreach (var stream in Trace.Streams)
        {
            if (stream is null || stream.Application is null || stream.Application.Length > 512 ||
                stream.Frames is null || stream.Frames.Length > 4096 || stream.Timeline is null || stream.Timeline.Length > 512 ||
                stream.RangeFrames is null || (ranges += stream.RangeFrames.Count) > 131072 ||
                stream.Histogram is null || stream.Histogram.Length > 4096 || stream.Histogram.Any(n => n < 0) ||
                stream.IntervalCount < 0 || stream.Frames.Any(f => !Positive(f.Milliseconds) || f.Milliseconds > 60_000 || f.Qpc < 0) ||
                stream.RangeFrames.Any(f => !Time(f.Seconds) || !Positive(f.Frame.Milliseconds) || f.Frame.Milliseconds > 60_000 || f.Frame.Qpc < 0) ||
                stream.Timeline.Any(p => !Time(p.StartSeconds) || !Time(p.EndSeconds) || p.EndSeconds < p.StartSeconds ||
                    p.Intervals <= 0 || !Positive(p.MeanMilliseconds) || !Positive(p.MinimumMilliseconds) ||
                    !Positive(p.MaximumMilliseconds) || p.MinimumMilliseconds > p.MeanMilliseconds && !Close(p.MinimumMilliseconds, p.MeanMilliseconds) || p.MeanMilliseconds > p.MaximumMilliseconds && !Close(p.MeanMilliseconds, p.MaximumMilliseconds)) ||
                stream.Summary is { } m && (!Positive(m.AverageFps) || !Time(m.DurationSeconds) || m.Intervals < 1 ||
                    m.HasPercentiles && (!Positive(m.P99Milliseconds) || !Time(m.P95Milliseconds) || !Time(m.MedianMilliseconds)) ||
                    m.OnePercentLow is { } low && !Positive(low) || m.TimedSpikes is null || m.TimedSpikes.Count > 20 ||
                    m.FirstSpikes is null || m.FirstSpikes.Count > 20))
            { throw new InvalidDataException("Dữ liệu khung hình trong phiên không hợp lệ."); }
            ValidateFrameConsistency(stream);
        }
        if (!Trace.Streams.Any(s => s.IntervalCount > 0) || !Ordered(Hardware.Select(p => p?.Seconds ?? double.NaN)) || !Ordered(Processes.Select(p => p?.Seconds ?? double.NaN)) ||
            Hardware.Any(p => p is null || InvalidAdapters(p) || p.SystemHeat is { Valid: false } ||
                p.GpuHeat is not null && (!p.GpuHeat.Valid || !p.GpuIdentityVerified || string.IsNullOrWhiteSpace(p.GpuAdapterKey)) || !Time(p.Seconds) || p.GpuIdentityNote is null || p.GpuIdentityNote.Length > 512 || p.GpuAdapterKey?.Length > 128 ||
                !Optional(p.Cpu, 100) || !Optional(p.Ram, 100) || !Optional(p.Gpu, 100) || !Optional(p.CpuTemperature, 150) || !Optional(p.GpuTemperature, 150) ||
                !Optional(p.IntelOffset, 1.5) || !Optional(p.CpuPower) || !Optional(p.GpuPower) || !Optional(p.RamUsed) || !Optional(p.RamTotal) ||
                !Optional(p.VramUsed) || !Optional(p.VramTotal) || !Optional(p.CpuEffectiveMhz) || !Optional(p.CpuReportedMhz) ||
                !Optional(p.GpuClockMhz) || !Optional(p.DiskReadBytesPerSecond) || !Optional(p.DiskWriteBytesPerSecond) ||
                p.GameGpuName is not null && (p.GameGpuName.Length > 789 || p.GameGpuName.Split(" + ", StringSplitOptions.None) is not { Length: >= 1 and <= 8 } names || names.Any(name => !Nexalyt.Contracts.PerformanceCounterReading.IsAdapterNameSafe(name)))) ||
            Processes.Any(p => p is null || !Time(p.Seconds) || p.Rows is null || p.Rows.Count > 256 || p.CoverageNote is null || p.CoverageNote.Length > 512 ||
                p.ReadStartSeconds is { } readStart && (!Time(readStart) || readStart > p.Seconds) ||
                p.Rows.Any(r => r is null || r.Name is null || r.Name.Length > 512 || r.WorkingSetBytes < 0 ||
                    r.EvidenceNote is null || r.EvidenceNote.Length > 512 ||
                    r.CpuWindowStartQpc.HasValue != r.CpuWindowEndQpc.HasValue || r.CpuWindowStartQpc is < 0 || r.CpuWindowEndQpc < r.CpuWindowStartQpc || r.GpuSampleQpc is < 0 ||
                    r.ProcessCount < 1 || r.CpuSampleCount < 0 || r.CpuSampleCount > r.ProcessCount || !Optional(r.CpuPercent, 100) || !Optional(r.GpuPercent, 100))))
        { throw new InvalidDataException("Dữ liệu cảm biến/tiến trình trong phiên không hợp lệ."); }
    }
    private static bool Close(double a, double b) => double.IsFinite(a) && double.IsFinite(b) &&
        Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
    private static void ValidateFrameConsistency(GameFrameSeries stream)
    {
        static bool FiniteTime(double value) => double.IsFinite(value) && value >= 0;
        static bool Timing(GamingFrameTiming value) => new[] { value.CpuBusy, value.CpuWait, value.GpuBusy, value.GpuWait }
            .All(v => v is null || double.IsFinite(v.Value) && v is >= 0 and <= 60_000);
        var bad = stream.Generated < 0 || stream.FrameTypeUnknown < 0 || stream.NotDisplayed < 0 || stream.Excluded < 0 ||
            stream.Frames.Zip(stream.Frames.Skip(1)).Any(pair => pair.Second.Qpc <= pair.First.Qpc) ||
            stream.RangeFrames.Zip(stream.RangeFrames.Skip(1)).Any(pair => pair.Second.Seconds < pair.First.Seconds || pair.Second.Frame.Qpc <= pair.First.Frame.Qpc) ||
            stream.Timeline.Zip(stream.Timeline.Skip(1)).Any(pair => pair.Second.StartSeconds <= pair.First.StartSeconds || pair.Second.StartSeconds < pair.First.EndSeconds) ||
            stream.Timeline.Any(p => p.Stutters < 0 || p.Stutters > p.Intervals || p.PacingPairs < 0 || p.PacingPairs > p.Intervals || p.UnevenPairs < 0 || p.UnevenPairs > p.PacingPairs ||
                p.GpuPairs is { } pairs && (pairs < 0 || pairs > p.Intervals || pairs > 0 && (p.Timing.GpuBusy is null || p.Timing.GpuWait is null)) ||
                !Timing(p.Timing)) ||
            stream.AnalysisStartSeconds is { } from && !FiniteTime(from) || stream.AnalysisEndSeconds is { } to && !FiniteTime(to) ||
            stream.AnalysisStartSeconds is { } begin && stream.AnalysisEndSeconds is { } end && end <= begin;
        if (stream.Histogram.Length > 0 && stream.Histogram.Sum(n => (long)n) != stream.IntervalCount) { bad = true; }
        if (stream.RangeFrames.Count > stream.IntervalCount || stream.Frames.Length > stream.IntervalCount) { bad = true; }
        if (stream.Summary is { } m)
        {
            bad |= m.DurationSeconds <= 0 || !Close(m.AverageFps, m.Intervals / m.DurationSeconds) ||
                m.StutterCandidates < 0 || m.StutterCandidates > m.Intervals || !FiniteTime(m.MedianMilliseconds) || !FiniteTime(m.P95Milliseconds) || !FiniteTime(m.P99Milliseconds) ||
                m.HasPercentiles && (m.MedianMilliseconds > m.P95Milliseconds || m.P95Milliseconds > m.P99Milliseconds) ||
                m.TimedSpikes.Any(p => !FiniteTime(p.Seconds) || !double.IsFinite(p.Frame.Milliseconds) || p.Frame.Milliseconds <= 0 || p.Frame.Milliseconds > 60_000 || p.Frame.Qpc < 0 || !Timing(p.Timing)) ||
                m.FirstSpikes.Any(p => !double.IsFinite(p.Milliseconds) || p.Milliseconds <= 0 || p.Milliseconds > 60_000 || p.Qpc < 0);
            if (stream.Timeline.Length > 0)
            {
                bad |= stream.Timeline.Sum(p => (long)p.Intervals) != m.Intervals ||
                    !Close(stream.Timeline.Sum(p => p.MeanMilliseconds * p.Intervals) / 1000, m.DurationSeconds) ||
                    stream.Timeline.Sum(p => (long)p.Stutters) != m.StutterCandidates;
            }
            var complete = stream.Frames.Length == m.Intervals ? stream.Frames :
                stream.RangeFrames.Count == m.Intervals ? stream.RangeFrames.Select(p => p.Frame).ToArray() : null;
            if (complete is not null)
            {
                var calculated = (stream with { Summary = null, Frames = complete }).Calculate()!;
                bad |= !Close(calculated.AverageFps, m.AverageFps) || !Close(calculated.DurationSeconds, m.DurationSeconds);
                if (m.HasPercentiles && !m.PercentilesAreApproximate)
                {
                    bad |= !Close(calculated.P99Milliseconds, m.P99Milliseconds) ||
                        m.OnePercentLow.HasValue != calculated.OnePercentLow.HasValue ||
                        m.OnePercentLow is { } low && !Close(low, calculated.OnePercentLow!.Value);
                }
            }
        }
        if (bad) { throw new InvalidDataException("Thống kê, thứ tự hoặc phạm vi khung hình trong phiên không nhất quán."); }
    }
}

internal static class GamingBenchmarkArchive
{
    internal const long MaximumBytes = 64L * 1024 * 1024;
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("NEXALYT-BENCH/1\n");
    private static readonly JsonSerializerOptions Options = CreateOptions();
    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            for (var i = info.Properties.Count - 1; i >= 0; i--)
            { if (info.Properties[i].Set is null) { info.Properties.RemoveAt(i); } }
        });
        return new() { TypeInfoResolver = resolver, MaxDepth = 24 };
    }

    internal static async Task WriteAsync(Stream destination, GamingBenchmarkFile snapshot, CancellationToken token = default)
    {
        snapshot.Validate();
        if (!destination.CanSeek) { throw new InvalidDataException("Tệp đích không hỗ trợ xác minh."); }
        await destination.WriteAsync(Magic, token);
        await destination.WriteAsync(new byte[32], token);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using (var payload = new PayloadWriter(destination, hash))
        { await JsonSerializer.SerializeAsync(payload, snapshot, Options, token); }
        var end = destination.Position;
        destination.Position = Magic.Length;
        await destination.WriteAsync(hash.GetHashAndReset(), token);
        destination.Position = end;
        await destination.FlushAsync(token);
    }

    internal static async Task<GamingBenchmarkFile> ReadAsync(Stream source, CancellationToken token = default)
    {
        if (!source.CanSeek || source.Length > MaximumBytes || source.Length <= Magic.Length + 32)
        { throw new InvalidDataException("Tệp phiên rỗng, chưa hoàn tất hoặc vượt 64 MiB."); }
        source.Position = 0;
        var header = new byte[Magic.Length];
        await source.ReadExactlyAsync(header, token);
        if (!header.AsSpan().SequenceEqual(Magic)) { throw new InvalidDataException("Định dạng phiên không được hỗ trợ."); }
        var expected = new byte[32];
        await source.ReadExactlyAsync(expected, token);
        var actual = await SHA256.HashDataAsync(source, token);
        if (!CryptographicOperations.FixedTimeEquals(expected, actual))
        { throw new InvalidDataException("Tệp phiên bị thiếu hoặc đã thay đổi. Bản gốc không bị sửa."); }
        source.Position = Magic.Length + 32;
        try
        {
            var result = await JsonSerializer.DeserializeAsync<GamingBenchmarkFile>(source, Options, token)
                ?? throw new InvalidDataException("Phiên không có dữ liệu.");
            result.Validate();
            return result;
        }
        catch (JsonException) { throw new InvalidDataException("Không đọc được nội dung phiên benchmark."); }
    }

    private sealed class PayloadWriter(Stream target, IncrementalHash hash) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => target.Length;
        public override long Position { get => target.Position; set => throw new NotSupportedException(); }
        public override void Flush() => target.Flush();
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (target.Position + buffer.Length > MaximumBytes) { throw new InvalidDataException("Phiên vượt giới hạn tệp 64 MiB; kết quả vẫn giữ trong RAM."); }
            target.Write(buffer); hash.AppendData(buffer);
        }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (target.Position + buffer.Length > MaximumBytes) { throw new InvalidDataException("Phiên vượt giới hạn tệp 64 MiB; kết quả vẫn giữ trong RAM."); }
            await target.WriteAsync(buffer, cancellationToken); hash.AppendData(buffer.Span);
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}

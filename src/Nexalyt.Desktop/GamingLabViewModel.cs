using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Desktop;

internal sealed record GamingHardwareSummary(int Count, double? CpuMean, double? RamMean, double? GpuMean)
{
    public IReadOnlyList<GamingHardwarePoint> Timeline { get; init; } = [];
    public string CpuLoad => Percent(CpuMean);
    // A hybrid system can expose only a handful of attributable adapter samples.
    // Keep individual points, but don't present sparse or mixed readings as session means.
    internal bool GpuRepresentative(Func<GamingHardwarePoint, double?> select) =>
        Count == Timeline.Count && CoversAdapter(Timeline, select);

    internal static bool CoversAdapter(IReadOnlyList<GamingHardwarePoint> points, Func<GamingHardwarePoint, double?> select)
    {
        if (points.Count == 0 || points.Any(p => p.SeparateAdapters is { Length: > 0 })) { return false; }
        var valid = points.Where(p => p.GpuIdentityVerified && select(p).HasValue).ToArray();
        // A single verified snapshot in a legacy archive can lack the adapter key.
        if (points.Count == 1) { return valid.Length == 1; }
        return valid.Length * 2 >= points.Count && valid.Length == points.Count(p => select(p).HasValue) &&
            valid.Select(p => p.GpuAdapterKey).Distinct().ToArray() is [not null];
    }
    private string GpuReading(Func<GamingHardwarePoint, double?> select, string unit) =>
        GpuRepresentative(select) ? Mean(select, unit) : "N/A";
    public string GpuLoad => HasSeparateAdapters ? "Tách GPU" : GpuRepresentative(p => p.Gpu) ? Percent(GpuMean) : "N/A";
    public string RamLoad => Percent(RamMean);
    public string CpuThermal => Mean(point => point.CpuTemperature, "°C");
    public string GpuThermal => HasSeparateAdapters && Timeline.Any(p => p.HasGpuTemperature) ? "theo GPU" : GpuReading(point => point.GpuTemperature, "°C");
    public string CpuClock => Clock();
    private bool HasSeparateAdapters => Timeline.Any(p => p.SeparateAdapters is { Length: > 0 });
    public string GpuSource => HasSeparateAdapters ? "Nhiều GPU · số đo riêng từng thiết bị" :
        Timeline.FirstOrDefault(point => point.GpuSource is not null)?.GpuSource ?? "Chưa có nguồn";
    internal string DeviceCoverage()
    {
        if (!HasSeparateAdapters) { return ""; }
        var devices = Timeline.SelectMany(p => p.SeparateAdapters ?? (p.GpuIdentityVerified &&
            p.GpuAdapterKey is not null && p.GameGpuName is not null ? [GamingAdapterSample.From(p)] : []));
        var lines = devices.GroupBy(a => a.Key).Take(8).Select(group =>
        {
            var rows = group.ToArray();
            string Metric(Func<GamingAdapterSample, double?> read, string unit)
            {
                var values = rows.Select(read).OfType<double>().ToArray();
                if (values.Length == 0) { return ""; }
                var min = $"{values.Min():0.#}";
                var max = $"{values.Max():0.#}";
                return $" · {(min == max ? min : min + "–" + max)}{unit} ({values.Length}/{Count})";
            }
            return group.First().Name + Metric(a => a.Load, "%") + Metric(a => a.Temperature, "°C") +
                Metric(a => a.Power, " W") + Metric(a => a.ClockMhz, " MHz") + Metric(a => a.UsedGiB, " GiB VRAM");
        });
        return "\nTừng thiết bị · nhỏ nhất–lớn nhất (mẫu có số đo/tổng)\n" + string.Join("\n", lines);
    }
    public string GpuClock => GpuReading(point => point.GpuClockMhz, "MHz");
    private string Clock() => Timeline.Any(point => point.CpuEffectiveMhz.HasValue)
        ? $"{Mean(point => point.CpuEffectiveMhz, "MHz")} hiệu dụng"
        : $"{Mean(point => point.CpuReportedMhz, "MHz")} Windows";
    public string CpuSessionReadings => $"{CpuThermal} · {CpuPower} · {Mean(Timeline.Any(point => point.CpuEffectiveMhz.HasValue) ? point => point.CpuEffectiveMhz : point => point.CpuReportedMhz, "MHz")}";
    public string GpuSessionReadings => HasSeparateAdapters
        ? $"Tải theo GPU · {Timeline.Count(p => p.HasGpuLoad)}/{Count} mốc" : Count > 0 && !GpuRepresentative(p => p.Gpu)
        ? $"Đã ghép GPU · {Timeline.Count(p => p.GpuIdentityVerified && p.Gpu.HasValue)}/{Count} mẫu"
        : $"{GpuThermal} · {GpuPower} · {GpuClock}";
    public string CpuPower => Mean(point => point.CpuPower, "W");
    public string GpuPower => GpuReading(point => point.GpuPower, "W");
    public string RamCapacity => Capacity(point => point.RamUsed, point => point.RamTotal);
    public string VramCapacity => HasSeparateAdapters && Timeline.Any(p => p.SeparateAdapters?.Any(a => a.UsedGiB.HasValue) == true)
        ? "theo GPU" : GpuRepresentative(p => p.VramTotal > 0 ? p.VramUsed : null)
        ? Capacity(point => point.VramUsed, point => point.VramTotal) : "N/A";
    private string Capacity(Func<GamingHardwarePoint, double?> used, Func<GamingHardwarePoint, double?> total)
    {
        var pairs = Timeline.Where(point => used(point).HasValue && total(point) is > 0).ToArray();
        return pairs.Length == 0 ? "N/A" : $"{pairs.Select(used).Average():0.#} / {pairs.Select(total).Average():0.#} GiB";
    }
    public string CpuDetails => Statistics("CPU toàn hệ thống", point => point.Cpu, "%") + "\n" +
        Statistics("Nhiệt CPU", point => point.CpuTemperature, "°C") + "\n" + Statistics("Công suất CPU", point => point.CpuPower, "W");
    public string GpuDetails => HasSeparateAdapters
        ? GpuSource + DeviceCoverage() + "\nTải từng thiết bị tính cho toàn hệ thống."
        : GpuSource + "\n" + AdapterStatistics("GPU toàn hệ thống", point => point.Gpu, "%") + "\n" +
        AdapterStatistics("Nhiệt GPU", point => point.GpuTemperature, "°C") + "\n" + AdapterStatistics("Công suất GPU", point => point.GpuPower, "W") +
        "\n" + (Timeline.Count > 0 && Timeline.All(p => p.GpuIdentityVerified)
            ? "Số đo cùng adapter đã xác minh; tải thiết bị không phải tải riêng của game."
            : "Chưa xác minh toàn bộ mẫu GPU cùng adapter của game; không dùng để kết luận nghẽn.");
    public string RamDetails => Statistics("RAM đã dùng", point => point.RamUsed, "GiB") + "\n" +
        (HasSeparateAdapters ? "VRAM" + DeviceCoverage() : AdapterStatistics("VRAM đã dùng của GPU được chọn", point => point.VramUsed, "GiB"));
    private string AdapterStatistics(string label, Func<GamingHardwarePoint, double?> select, string unit)
    {
        if (GpuRepresentative(select)) { return Statistics(label, select, unit); }
        var samples = Timeline.Select(select).OfType<double>().ToArray();
        return $"{label} · {samples.Length}/{Count} mẫu" +
            (samples.Length == 0 ? "" : $" · {samples.Min():0.#}–{samples.Max():0.#} {unit} tại các mốc đã ghi");
    }
    private string Statistics(string label, Func<GamingHardwarePoint, double?> select, string unit)
    {
        var values = Timeline.Select(select).OfType<double>().ToArray();
        return values.Length == 0 ? $"{label} · N/A — phiên không có mẫu hợp lệ." :
            $"{label} · {values.Length}/{Count} mẫu · Min {values.Min():0.#} / TB {values.Average():0.#} / Max {values.Max():0.#} {unit}";
    }
    private string Mean(Func<GamingHardwarePoint, double?> select, string unit) =>
        Timeline.Select(select).Average() is { } mean ? $"{mean:0.#} {unit}".TrimEnd() : "N/A";
    private static string Percent(double? value) => value is { } percent ? $"{percent:0.#}%" : "N/A";
    public string Text => Count == 0 ? "Không có mẫu phần cứng đồng thời."
        : $"{Count} mẫu hệ thống · CPU {Percent(CpuMean)} · RAM {Percent(RamMean)} · GPU hệ thống {GpuLoad}";
}

internal sealed record GamingStreamView(GameFrameSeries Stream, GameFrameMetrics? Metrics, bool UnlocatedLoss)
{
    internal IReadOnlyList<GamingTimedFrame>? SourceFrames { get; init; }
    public string Label => Stream.Label;
    public string Fps => Metrics is { } m ? $"{m.AverageFps:0.##}" : "N/A";
    public string OnePercentLow => Metrics?.OnePercentLow is { } value ? $"{(Metrics.PercentilesAreApproximate ? "≈ " : "")}{value:0.##}" : "N/A";
    public double? PointOneLow => !UnlocatedLoss && !Stream.TimelineContinuityUnknown ? Metrics?.PointOnePercentLow : null;
    public string Percentiles => Metrics is { HasPercentiles: true } m ? (PointOneLow is { } low ? $"0,1% Low {low:0.##} FPS · " : "") + $"{(m.PercentilesAreApproximate ? "≈ " : "")}p50 {m.MedianMilliseconds:0.##} ms · p95 {m.P95Milliseconds:0.##} ms · p99 {m.P99Milliseconds:0.##} ms" : "";
    public string P99 => Metrics is { HasPercentiles: true } m ? $"{(m.PercentilesAreApproximate ? "≈ " : "")}{m.P99Milliseconds:0.##}" : "N/A";
    public string Stutters => !UnlocatedLoss && Metrics is { } m && (m.Intervals >= 31 || m.StutterCandidates > 0) ? $"{m.StutterCandidates}" : "N/A";
    public string Details => Metrics is { } m
        ? $"{m.Intervals:N0} khoảng ứng dụng · {m.DurationSeconds:0.0} s hợp lệ · {Stream.NotDisplayed:N0} không hiển thị · {Stream.Generated:N0} tạo thêm · {Stream.FrameTypeUnknown + Stream.Excluded:N0} loại khỏi phép tính"
        : "Luồng chưa có đủ khoảng khung hình hợp lệ.";
}

internal sealed record GamingSessionView(string Name, string Source, GamingTrace Trace, GamingStreamView[] Streams,
    GamingHardwareSummary Hardware, DateTimeOffset At)
{
    internal GamingEvidence? Investigation { get; init; }
    public IReadOnlyList<GamingProcessPoint> Processes { get; init; } = [];
    internal IReadOnlyList<GamingHardwarePoint>? RecordedHardware { get; init; }
    public long? CaptureStart { get; init; }
    public DateTimeOffset? CaptureStartUtc { get; init; }
    public double? ClockUncertaintySeconds { get; init; }
    public double DurationSeconds { get; init; }
    public string? EndEvent { get; init; }
    public string? ImportName { get; init; }
    public string? SavedPath { get; set; }
    internal string? CsvSource { get; set; }
    internal string? ReloadPath => SavedPath ?? CsvSource;
    // Optional user label, never inferred from the host when opening an archive.
    internal string? DriverVersion { get; set; }
    internal GamingMachine? Machine { get; init; }
    internal string SetupDescription => Machine?.Description ?? (DriverVersion is not null
        ? $"Driver {DriverVersion} · nhãn tự nhập từ phiên cũ"
        : "Tệp này không lưu cấu hình lúc đo. Phiên đo mới sẽ tự lưu.");
    internal static bool ValidVersion(string? version) => version is null ||
        version.Length is > 0 and <= 32 && version.Split('.').All(s => s.Length != 0 && s.All(char.IsAsciiDigit));
    public string? AnalysisRange { get; init; }
    public string DisplayName => ImportName ?? Name;
    public string Label => $"{At:dd/MM HH:mm:ss} · {Path.GetFileName(SavedPath) ?? DisplayName}";
    public string LossLabel => Trace.HasKnownLoss ? "Có mất dữ liệu"
        : Trace.HasPreStopEtwSnapshot ? "ETW 0 trước Stop"
        : Trace.EventsLost is not null && Trace.BuffersLost is not null && Trace.OverflowedPresents is not null ? "Không báo mất" : "Thiếu bộ đếm";
    public string Quality => Trace.LimitReached ? "Một phần dữ liệu: chạm giới hạn dòng."
        : Trace.HasKnownLoss || Trace.HasPreStopEtwSnapshot
            ? $"ETW {(Trace.HasPreStopEtwSnapshot ? "kiểm tra trước Stop: " : "")}{LossCount(Trace.EventsLost)} sự kiện mất, {LossCount(Trace.BuffersLost)} buffer mất. PresentMon: {LossCount(Trace.OverflowedPresents)} present tràn trong toàn phiên thu (kể cả DWM); chưa xác định số frame game bị ảnh hưởng."
        : Trace.EventsLost is not null && Trace.BuffersLost is not null && Trace.OverflowedPresents is not null
            ? "Các mẫu không báo mất sự kiện ETW."
            : "Nguồn này không cung cấp đủ bộ đếm mất sự kiện ETW.";

    private static string LossCount(uint? count) => count?.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) ?? "N/A";
}

internal sealed record GamingComparisonRow(string Label, string Current, string Previous, string Delta, int Direction, bool IsHeading = false)
{
    // A movement in a single measure is descriptive. Ranking the pair has stricter requirements.
    public int Trend { get; init; } = Direction;
    public string ComparisonHint => $"{Label}  ·  A {Current}   /   B {Previous}\nA − B   {Delta}" + (Trend switch
    {
        1 => "  ·  A tốt hơn ở chỉ số này",
        -1 => "  ·  B tốt hơn ở chỉ số này",
        _ => ""
    });
}

internal sealed record GamingTraceFile(string Name, string Path);

// Comparison uses only the two selected ranges. Never pair device IDs from separate recordings.
internal sealed record GamingPair(string Title, string Why, string Note, string Scope, GamingComparisonRow[] Rows, string? Evidence)
{
    internal sealed record Reading(string Name, double A, double B, bool Higher)
    {
        internal int Order => Math.Round(A - B, 2).CompareTo(0d);
        internal string Leader => Order == 0 ? "=" : (Order > 0) == Higher ? "A" : "B";
        internal string Statement => FormattableString.Invariant($"{Name}: A={A:0.##}, B={B:0.##} · {(Higher ? "cao hơn tốt hơn" : "thấp hơn tốt hơn")} · {(Leader == "=" ? "ngang nhau" : Leader + " tốt hơn")}");
    }
    internal Reading[] Readings { get; init; } = [];
    internal string MeasurementText => string.Join("\n", Readings.Select(r => r.Statement));
    internal string LocalReport => $"{Title}\n\n{Why}\n\n{Note}";

    internal static GamingPair Create(string title, string why, string note, string scope, GamingSessionView first,
        GamingStreamView current, GamingSessionView second, GamingStreamView reference, bool eligible, bool confirmed)
    {
        var rows = new List<GamingComparisonRow>();
        var context = new System.Text.StringBuilder();
        context.Append(System.Globalization.CultureInfo.InvariantCulture, $"A=current B=reference; same_scene_settings_user_confirmed={confirmed}; rank_allowed={eligible}; ");
        context.Append(System.Globalization.CultureInfo.InvariantCulture, $"GPU_tracking_A/B={first.Trace.GpuTrackingRequested}/{second.Trace.GpuTrackingRequested}; ");
        if (first.Machine is { } leftProfile && second.Machine is { } rightProfile)
        {
            context.Append(System.Globalization.CultureInfo.InvariantCulture, $"machine_config_diff={leftProfile.DiffersFrom(rightProfile)}; matched_model_driver_changes={leftProfile.Changes(rightProfile).Length}; ");
        }
        else { context.Append("historical_driver_change=unknown; "); }
        var comparableTrace = GamingEvidence.Comparable(first, second);
        context.Append(System.Globalization.CultureInfo.InvariantCulture, $"trace_A/B={first.Investigation is not null}/{second.Investigation is not null}, comparable_trace={comparableTrace}; ");
        context.Append("A/B numeric pairs, - means missing. ");
        var readings = new List<Reading>();
        string? section = "Hiệu năng";
        void Row(string label, string code, double? a, double? b, bool approximate = false,
            string? keyMetric = null, bool higher = false)
        {
            if (a is null && b is null) { return; }
            if (section is not null)
            {
                rows.Add(new(section, "A · Đang xem", "B · Đối chiếu", "A − B", 0, IsHeading: true));
                section = null;
            }
            var trend = 0;
            if (keyMetric is not null && a.HasValue && b.HasValue)
            {
                var reading = new Reading(keyMetric, a.Value, b.Value, higher);
                readings.Add(reading);
                if (comparableTrace && !approximate && first.Trace.GpuTrackingRequested == second.Trace.GpuTrackingRequested)
                { trend = higher ? reading.Order : -reading.Order; }
            }
            var prefix = approximate ? "≈ " : "";
            var delta = a - b;
            // Show another digit when rounding both cells would hide a visible difference.
            var precise = delta is { } d && Math.Round(d, 2) != 0 && $"{a:0.##}" == $"{b:0.##}";
            string Format(double? value) => value is null ? "—" : precise ? $"{prefix}{value:0.###}" : $"{prefix}{value:0.##}";
            rows.Add(new(label, Format(a), Format(b), delta.HasValue ? $"{prefix}{delta:+0.##;-0.##;0}" : "—", eligible ? trend : 0) { Trend = trend });
            static string Number(double? value) => value?.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) ?? "-";
            context.Append(System.Globalization.CultureInfo.InvariantCulture, $"{code}={Number(a)}/{Number(b)}; ");
        }
        var x = current.Metrics!;
        var y = reference.Metrics!;
        var approx = x.PercentilesAreApproximate || y.PercentilesAreApproximate;
        context.Append(System.Globalization.CultureInfo.InvariantCulture, $"approx_quantiles={approx}; ");
        Row("FPS trung bình", "fps", x.AverageFps, y.AverageFps, keyMetric: "FPS trung bình", higher: true);
        Row("1% Low · FPS", "low1", x.OnePercentLow, y.OnePercentLow, approx, "1% Low", higher: true);
        Row("0,1% Low · FPS", "low01", current.PointOneLow, reference.PointOneLow, keyMetric: "0,1% Low", higher: true);
        Row("P50 · ms", "p50_ms", x.HasPercentiles ? x.MedianMilliseconds : null, y.HasPercentiles ? y.MedianMilliseconds : null, approx);
        Row("P95 · ms", "p95_ms", x.HasPercentiles ? x.P95Milliseconds : null, y.HasPercentiles ? y.P95Milliseconds : null, approx);
        Row("P99 · ms", "p99_ms", x.HasPercentiles ? x.P99Milliseconds : null, y.HasPercentiles ? y.P99Milliseconds : null, approx, "P99");
        static double? Peak(GameFrameSeries s) => s.Timeline.Length > 0 ? s.Timeline.Max(t => t.MaximumMilliseconds) : null;
        Row("Khung dài nhất · ms", "max_ms", Peak(current.Stream), Peak(reference.Stream), keyMetric: "Khung dài nhất (ms)");
        Row("Mốc khựng", "stutters", x.Intervals >= 31 ? x.StutterCandidates : null, y.Intervals >= 31 ? y.StutterCandidates : null);
        static double? Rate(GameFrameMetrics m) => m.Intervals >= 31 && m.DurationSeconds > 0 ? 60d * m.StutterCandidates / m.DurationSeconds : null;
        Row("Khựng/phút", "stutters_min", Rate(x), Rate(y), keyMetric: "Khựng/phút");
        Row("Thời lượng · giây", "seconds", x.DurationSeconds, y.DurationSeconds);
        Row("Khoảng khung hình", "intervals", x.Intervals, y.Intervals);
        static double? Time(GamingStreamView view, Func<GamingFrameTiming, double?> read)
        {
            var series = view.Stream.TimingTimeline ?? view.Stream.Timeline;
            return series.Where(t => t.Intervals > 0).Select(t => read(t.Timing)).Average();
        }
        void Timing(string metric, Func<GamingFrameTiming, double?> read) =>
            Row(metric + " · TB cụm (ms)", metric.Replace(" ", "") + "_bucketMean_ms", Time(current, read), Time(reference, read));
        if (first.Investigation is not null || second.Investigation is not null)
        {
            section = "Truy vết · đỉnh giữ lại";
            static double? Maximum(GamingSessionView s, GamingStreamView view, Nexalyt.Contracts.StallSource kind) =>
                s.Investigation?.Activities.Where(p => p.Kind == kind && p.Start >= (view.Stream.AnalysisStartSeconds ?? 0)
                    && p.End <= (view.Stream.AnalysisEndSeconds ?? s.DurationSeconds)).Max(p => (double?)((p.End - p.Start) * 1000));
            foreach (var kind in Enum.GetValues<Nexalyt.Contracts.StallSource>())
            { Row($"{kind} · ms", $"trace_{kind}_peak_ms", Maximum(first, current, kind), Maximum(second, reference, kind)); }
        }
        section = "Thời gian xử lý";
        Timing("CPU Busy", t => t.CpuBusy);
        Timing("CPU Wait", t => t.CpuWait);
        Timing("GPU Busy", t => t.GpuBusy);
        Timing("GPU Wait", t => t.GpuWait);
        var a = first.Hardware.Timeline;
        var b = second.Hardware.Timeline;
        section = "Hệ thống";
        Row("Mẫu cảm biến", "samples", a.Count, b.Count);
        void Metric(string name, string code, Func<GamingHardwarePoint, double?> read, bool peak = false)
        {
            Row(name, code, a.Select(read).Average(), b.Select(read).Average());
            if (peak) { Row("Đỉnh " + name, code + "_peak", a.Select(read).Max(), b.Select(read).Max()); }
        }
        Metric("CPU · %", "cpu_pct", p => p.Cpu, true);
        Metric("CPU · °C", "cpu_C", p => p.CpuTemperature, true);
        foreach (var c in GamingThermals.SystemChannels) { Metric(c.Label + " · °C", c.Key + "_C", c.Value, true); }
        Metric("CPU · W", "cpu_W", p => p.CpuPower, true);
        Metric("CPU hiệu dụng · MHz", "effective_MHz", p => p.CpuEffectiveMhz);
        Metric("CPU Windows · MHz", "reported_MHz", p => p.CpuReportedMhz);
        Metric("RAM · %", "ram_pct", p => p.Ram);
        Metric("RAM · GiB", "ram_GiB", p => p.RamUsed, true);
        Metric("Đọc · MB/s", "system_read_MBps", p => p.DiskReadBytesPerSecond / 1e6, true);
        Metric("Ghi · MB/s", "system_write_MBps", p => p.DiskWriteBytesPerSecond / 1e6, true);
        static ProcessResourceRow[] Game(GamingSessionView s) =>
            s.Processes.SelectMany(p => p.EvidenceRows).Where(p => p.IsGameTarget).ToArray();
        var ga = Game(first);
        var gb = Game(second);
        section = "Tiến trình game";
        Row("CPU game · %", "game_cpu_pct", ga.Average(p => p.CpuPercent), gb.Average(p => p.CpuPercent));
        Row("GPU game · %", "game_gpu_pct", ga.Average(p => p.GpuPercent), gb.Average(p => p.GpuPercent));
        Row("RAM game · MiB", "game_ws_MiB", ga.Where(p => p.WorkingSetAvailable).Select(p => (double?)p.WorkingSetBytes / 1048576).Average(),
            gb.Where(p => p.WorkingSetAvailable).Select(p => (double?)p.WorkingSetBytes / 1048576).Average());
        void Gpu(string label, string code, Func<GamingHardwarePoint, double?> read)
        {
            var l = first.Hardware.GpuRepresentative(read);
            var r = second.Hardware.GpuRepresentative(read);
            Row(label, code, l ? a.Select(read).Average() : null, r ? b.Select(read).Average() : null);
            Row("Đỉnh " + label, code + "_peak", l ? a.Select(read).Max() : null, r ? b.Select(read).Max() : null);
        }
        section = "GPU";
        Gpu("GPU · %", "gpu_pct", p => p.Gpu);
        Gpu("GPU · °C", "gpu_C", p => p.GpuTemperature);
        foreach (var c in GamingThermals.GpuChannels)
        { Gpu(c.Label + " · °C", c.Key + "_C", p => p.GpuHeat is { } heat ? c.Value(heat) : null); }
        Gpu("Xung VRAM · MHz", "vram_MHz", p => p.GpuHeat?.MemoryMhz);
        Gpu("Quạt GPU · RPM", "fan_RPM", p => p.GpuHeat?.FanRpm);
        Gpu("GPU · W", "gpu_W", p => p.GpuPower);
        Gpu("GPU · MHz", "gpu_MHz", p => p.GpuClockMhz);
        Gpu("VRAM · GiB", "vram_GiB", p => p.VramUsed);
        if (a.Any(p => p.SeparateAdapters is { Length: > 0 }) || b.Any(p => p.SeparateAdapters is { Length: > 0 }))
        {
            // Device names are for local grouping only. A unique model in each session is
            // not proof of the same physical adapter or of which one rendered the game.
            static IEnumerable<GamingAdapterSample[]> Devices(IReadOnlyList<GamingHardwarePoint> points) =>
                points.SelectMany(p => p.SeparateAdapters ?? (p.GpuIdentityVerified && p.GameGpuName is not null &&
                    p.GpuAdapterKey is not null ? [GamingAdapterSample.From(p)] : []))
                    .GroupBy(p => p.Key).Take(8).Select(set => set.ToArray());
            var devicesA = Devices(a).ToArray();
            var devicesB = Devices(b).ToArray();
            int index = 0;
            context.Append("devices matched by unique display name only, game attribution unknown; ");
            void Device(GamingAdapterSample[] l, GamingAdapterSample[] r)
            {
                section = null; // This adapter has its own heading, even without a shared GPU row.
                var name = (l.Length > 0 ? l : r)[0].Name;
                var code = FormattableString.Invariant($"dev{++index}");
                rows.Add(new(name, l.Length > 0 ? $"{l.Length}/{a.Count} mẫu" : "—",
                    r.Length > 0 ? $"{r.Length}/{b.Count} mẫu" : "—", "", 0, IsHeading: true));
                void Reading(string metric, string field, Func<GamingAdapterSample, double?> get)
                {
                    Row(metric, code + field, l.Average(get), r.Average(get));
                    Row("Đỉnh " + metric, code + field + "_peak", l.Max(get), r.Max(get));
                }
                Reading("Tải · %", "_pct", p => p.Load);
                Reading("Nhiệt · °C", "_C", p => p.Temperature);
                foreach (var c in GamingThermals.GpuChannels)
                { Reading(c.Label + " · °C", "_" + c.Key + "_C", p => p.Heat is { } heat ? c.Value(heat) : null); }
                Reading("Xung VRAM · MHz", "_vram_MHz", p => p.Heat?.MemoryMhz);
                Reading("Quạt GPU · RPM", "_fan_RPM", p => p.Heat?.FanRpm);
                Reading("Công suất · W", "_W", p => p.Power);
                Reading("Xung · MHz", "_MHz", p => p.ClockMhz);
                Reading("VRAM · GiB", "_GiB", p => p.UsedGiB);
            }
            var used = new HashSet<GamingAdapterSample[]>();
            foreach (var l in devicesA)
            {
                var name = l[0].Name;
                if (devicesA.Count(g => g[0].Name == name) == 1 &&
                    devicesB.Where(g => g[0].Name == name).ToArray() is [var r] &&
                    l.All(p => p.Name == name) && r.All(p => p.Name == name) &&
                    !name.StartsWith("GPU ", StringComparison.OrdinalIgnoreCase))
                { Device(l, r); used.Add(r); }
                else { Device(l, []); }
            }
            foreach (var r in devicesB.Where(g => !used.Contains(g))) { Device([], r); }
        }
        context.Append("\nĐối chiếu Nexalyt đã tính từ số gốc, không tính lại từ số làm tròn.\n");
        context.AppendJoin("\n", readings.Select(r => r.Statement));
        if (x.AverageFps != y.AverageFps && Math.Min(x.AverageFps, y.AverageFps) is > 0 and var lower)
        {
            var difference = Math.Abs(x.AverageFps - y.AverageFps);
            context.Append(System.Globalization.CultureInfo.InvariantCulture, $"\nChênh trung bình {difference:0.##} FPS ({100 * difference / lower:0.##}%).");
        }
        if (first.Trace.GpuTrackingRequested != second.Trace.GpuTrackingRequested)
        { context.Append("\nBắt buộc nêu A và B khác chế độ GPU Busy/Wait. Giữ cùng chế độ trước khi chọn driver."); }
        return new(title, why, note, scope, rows.ToArray(), context.ToString()) { Readings = readings.ToArray() };
    }
}

internal sealed class GamingLabViewModel : INotifyPropertyChanged
{
    private const int RetainedSessions = 4;
    private bool _admittingSession;
    internal Func<GamingSessionView, Task<bool>>? ConfirmUnsavedEviction { get; set; }
    private static bool HasSavedCopy(GamingSessionView session) => session.SavedPath is { } path && File.Exists(path);
    internal bool HasUnsavedSessions => Sessions.Any(session => !HasSavedCopy(session));
    private GamingSessionView? EvictionCandidate(GamingSessionView? keep) =>
        Sessions.Count >= RetainedSessions ? Sessions.Last(s => !ReferenceEquals(s, keep)) : null;

    private async Task<(bool Allowed, GamingSessionView? Eviction)> PrepareSessionAdmissionAsync(GamingSessionView? keep = null)
    {
        if (!CanOperate || _admittingSession) { return (false, null); }
        var oldest = EvictionCandidate(keep);
        // A file present now may disappear before publication. Only an explicit discard survives that change.
        if (oldest is null || HasSavedCopy(oldest)) { return (true, null); }
        _admittingSession = true;
        try
        {
            if (ConfirmUnsavedEviction is null || !await ConfirmUnsavedEviction(oldest))
            { SetStatus("Chưa mở phiên mới: giữ nguyên phiên chưa lưu. Lưu hoặc xác nhận bỏ phiên cũ trước."); return (false, null); }
            return (CanOperate && Sessions.Count == RetainedSessions && ReferenceEquals(EvictionCandidate(keep), oldest),
                HasSavedCopy(oldest) ? null : oldest);
        }
        finally { _admittingSession = false; }
    }
    private const int MaximumProcessSamples = GamingCapture.MaximumCaptureSeconds / 2 + 2;
    private readonly List<ProcessResourceSnapshot> _processSamples = [];
    private readonly List<(long Timestamp, double? Temperature, double? Power, double? Clock)> _intelSamples = [];
    private readonly List<(long Started, long Completed, GamingHardwarePoint Point, string? Alias, bool Ambiguous)> _hardwareSamples = [];
    private long _lastHardwareSample, _lastIntelSample;
    private int _hardwareStride = 1, _intelStride = 1, _processStride = 1;
    private long _lastProcessSample;
    private string? _stopEvent;
    private long? _captureStarted;
    public bool CanSaveSession => CanOperate && Session is not null;
    public bool CanReloadA => Session?.ReloadPath is not null;
    public bool CanReloadB => Comparison?.ReloadPath is not null;
    public string SessionStorage => Session is null ? "Chọn tệp .nxbench hoặc CSV PresentMon." :
        HasSavedCopy(Session) ? "" : "Lưu tạm trong RAM · mất khi đóng Nexalyt";
    private string? _liveGpuDetails;
    private IEnumerable<GamingHardwarePoint> GpuPoints => IsCapturing
        ? _hardwareSamples.Count == 0 ? [] : [_hardwareSamples[^1].Point]
        : AnalysisSession?.Hardware.Timeline ?? [];
    private string[] GameGpuNames => GpuPoints.Select(p => p.GameGpuName).OfType<string>()
        .Distinct(StringComparer.Ordinal).Take(8).ToArray();
    public string GameGpuDetails => IsCapturing ? _liveGpuDetails ?? "Đang chờ mẫu GPU."
        : AnalysisSession?.Hardware.GpuDetails ?? "Chọn phiên để xem GPU.";
    public string GameGpuLabel
    {
        get
        {
            if (GpuPoints.Any(p => p.SeparateAdapters is { Length: > 1 })) { return "Nhiều GPU"; }
            return GameGpuNames switch
            {
                [] => "Chưa có ánh xạ hoạt động GPU",
                [var name] => name,
                _ => "Nhiều GPU",
            };
        }
    }
    public string ComparisonCaption => !HasComparison ? "Chưa chọn B" : !SameGameStreams
        ? "Không thể đối chiếu" : CanRankPair ? "A so với B" : "A so với B · Chỉ tham khảo";
    public string CaptureTime => IsCapturing && CaptureDuration == 0 && _captureStarted is { } manual ? $"Đang thu {Stopwatch.GetElapsedTime(manual):hh\\:mm\\:ss} · dừng thủ công" : IsCapturing ? _captureStarted is { } started
        ? $"Đang thu {Stopwatch.GetElapsedTime(started):hh\\:mm\\:ss} / {TimeSpan.FromSeconds(CaptureDuration):hh\\:mm\\:ss}" : "Đang chuẩn bị…"
        : Session is { DurationSeconds: > 0 } session ? $"Đã thu {TimeSpan.FromSeconds(session.DurationSeconds):hh\\:mm\\:ss}" : "Chưa bắt đầu";
    internal void UpdateCaptureTime() => Notify(nameof(CaptureTime));
    private GamingTraceFile? _selectedTrace;
    public IReadOnlyList<GamingTraceFile> FolderTraces { get; private set; } = [];
    private string? _traceFolder;
    public string? TraceFolderName { get; private set; }
    public bool HasTraceFolder => _traceFolder is not null;
    internal Task RefreshFolderAsync() => _traceFolder is { } path ? LoadTraceFolderAsync(path) : Task.CompletedTask;
    public bool HasFolderTraces => FolderTraces.Count > 0;
    public GamingTraceFile? SelectedTrace
    {
        get => _selectedTrace;
        set { _selectedTrace = value; Notify(); Notify(nameof(CanOpenSelectedTrace)); }
    }
    public bool CanOpenSelectedTrace => CanOperate && SelectedTrace is not null;
    private int _captureDuration = 60;
    public int CaptureDuration
    {
        get => _captureDuration;
        set
        {
            if (!GamingCapture.IsValidDuration(value) || value == _captureDuration) { return; }
            _captureDuration = value;
            Notify();
            Notify(nameof(DurationLabel));
        }
    }

    public string DurationLabel => CaptureDuration == 0 ? "Dừng thủ công" : CaptureDuration % 60 == 0 ? $"{CaptureDuration / 60} phút"
        : CaptureDuration < 60 ? $"{CaptureDuration} giây" : $"{CaptureDuration / 60} phút {CaptureDuration % 60} giây";

    private GamingStreamView? _selectedRange;
    private GamingSessionView? _rangeSession;
    public GamingStreamView? AnalysisStream => _selectedRange ?? Stream;
    public GamingSessionView? AnalysisSession => _rangeSession ?? Session;
    public bool CanChooseAnalysisRange => CanOperate && AnalysisDuration > 0;
    public double AnalysisDuration => Stream?.Stream.TimelineEnd ?? 0;
    public string AnalysisLabel => _rangeSession?.AnalysisRange ?? "Toàn phiên";

    private GamingStreamView? _comparisonRange;
    private GamingSessionView? _comparisonRangeSession;
    private bool _comparisonConditionsConfirmed;
    public GamingStreamView? ComparisonAnalysisStream => _comparisonRange ?? OtherStream;
    public GamingSessionView? ComparisonAnalysisSession => _comparisonRangeSession ?? Comparison;
    public double ComparisonDuration => OtherStream?.Stream.TimelineEnd ?? 0;
    public bool CanChooseComparisonRange => CanOperate && ComparisonDuration > 0;
    public string ComparisonRangeLabel => ComparisonAnalysisSession?.AnalysisRange ?? "Toàn phiên";
    public bool ComparisonConditionsConfirmed
    {
        get => _comparisonConditionsConfirmed;
        set
        {
            if (!CanOperate || _comparisonConditionsConfirmed == value) { return; }
            _comparisonConditionsConfirmed = value;
            _pair = null;
            Notify(); Notify(nameof(ComparisonAssessment)); Notify(nameof(ComparisonSummary)); Notify(nameof(ComparisonCaption)); Notify(nameof(Pair));
        }
    }
    public double ComparisonTimeOffset => (AnalysisStream?.Stream.AnalysisStartSeconds ?? 0) - (ComparisonAnalysisStream?.Stream.AnalysisStartSeconds ?? 0);
    public double AnalysisPlotStart => AnalysisStream?.Stream.AnalysisStartSeconds ?? 0;
    public double AnalysisPlotEnd => AnalysisStream?.Stream.AnalysisEndSeconds ?? AnalysisDuration;
    public double ComparisonPlotStart => ComparisonAnalysisStream?.Stream.AnalysisStartSeconds ?? 0;
    public double ComparisonPlotEnd => ComparisonAnalysisStream?.Stream.AnalysisEndSeconds ?? ComparisonDuration;

    private static (GamingSessionView Session, GamingStreamView Stream)? SelectRange(GamingSessionView session, GamingStreamView stream, double start, double end)
    {
        if (!double.IsFinite(start) || !double.IsFinite(end) || start < 0 || end <= start ||
            end > Math.Ceiling(stream.Stream.TimelineEnd * 100) / 100 ||
            stream.Stream.SelectRange(start, end, session.CaptureStart) is not { } selected) { return null; }
        var metrics = selected.Calculate();
        var expanded = selected.AnalysisStartSeconds < start || selected.AnalysisEndSeconds > end;
        start = selected.AnalysisStartSeconds!.Value;
        end = selected.AnalysisEndSeconds!.Value;
        var points = session.Hardware.Timeline.Where(p => p.Seconds >= start && p.Seconds < end).ToArray();
        return (session with
        {
            AnalysisRange = $"{start:0.##}–{end:0.##} giây" + (metrics is { HasPercentiles: false } ? " · Theo cụm thời gian; không có phân vị" : expanded ? " · Mở rộng đến hết khung gián đoạn" : ""),
            Hardware = new(points.Length, points.Average(p => p.Cpu), points.Average(p => p.Ram), points.Average(p => p.Gpu)) { Timeline = points },
            Processes = session.Processes.Where(p => p.Seconds >= start && p.Seconds < end).ToArray(),
        }, new(selected, metrics, stream.UnlocatedLoss) { SourceFrames = stream.Stream.RangeFrames });
    }

    internal string? SetAnalysisRange(double start, double end)
    {
        if (!CanChooseAnalysisRange || Session is not { } session || Stream is not { } stream || SelectRange(session, stream, start, end) is not { } range)
        { return $"Chọn khoảng có khung hợp lệ từ 0 đến {AnalysisDuration:0.##} giây."; }
        (_rangeSession, _selectedRange) = range;
        _comparisonConditionsConfirmed = false;
        NotifyAnalysis(); return null;
    }

    internal string? SetComparisonRange(double start, double end)
    {
        if (!CanChooseComparisonRange || Comparison is not { } session || OtherStream is not { } stream || SelectRange(session, stream, start, end) is not { } range)
        { return $"Chọn khoảng đối chiếu có khung hợp lệ từ 0 đến {ComparisonDuration:0.##} giây."; }
        (_comparisonRangeSession, _comparisonRange) = range;
        _comparisonConditionsConfirmed = false;
        NotifyComparison(); return null;
    }

    internal string? SetComparisonScopes(double start, double end, double otherStart, double otherEnd)
    {
        if (!CanChooseAnalysisRange || !CanChooseComparisonRange || Session is not { } session || Stream is not { } stream ||
            Comparison is not { } other || OtherStream is not { } otherStream ||
            SelectRange(session, stream, start, end) is not { } range || SelectRange(other, otherStream, otherStart, otherEnd) is not { } reference)
        { return "Hai khoảng phải có dữ liệu hợp lệ trong đúng thời lượng của từng phiên."; }
        (_rangeSession, _selectedRange) = range;
        (_comparisonRangeSession, _comparisonRange) = reference;
        _comparisonConditionsConfirmed = false; NotifyAnalysis(); return null;
    }

    private void ResetReferenceRange()
    {
        _comparisonRangeSession = null;
        _comparisonRange = null;
        _comparisonConditionsConfirmed = false;
    }

    internal void ClearComparisonRange()
    {
        ResetReferenceRange();
        NotifyComparison();
    }

    private void InvalidateComparison()
    {
        _pair = null;
        _comparisonRows = null;
    }

    private void NotifyComparison()
    {
        InvalidateComparison();
        foreach (var name in new[] { nameof(ComparisonAnalysisStream), nameof(ComparisonAnalysisSession), nameof(ComparisonRangeLabel),
            nameof(ComparisonDuration), nameof(CanChooseComparisonRange), nameof(ComparisonTimeOffset),
            nameof(ComparisonSummary), nameof(ComparisonRows), nameof(ChartReference), nameof(ResourceComparison), nameof(ResourceLegend), nameof(ComparisonAssessment),
            nameof(AnalysisPlotStart), nameof(AnalysisPlotEnd), nameof(ComparisonPlotStart), nameof(ComparisonPlotEnd),
            nameof(ComparisonConditionsConfirmed), nameof(Pair) }) { Notify(name); }
    }

    internal void ClearAnalysisRange(bool both = false)
    {
        _selectedRange = null;
        _rangeSession = null;
        _comparisonConditionsConfirmed = false;
        if (both) { ResetReferenceRange(); }
        NotifyAnalysis();
    }

    internal bool UseDiagnosticSession(GamingSessionView session, GamingStreamView stream, GamingStreamView analysis)
    {
        if (!CanOperate || IsCapturing || !session.Streams.Any(s => ReferenceEquals(s, stream))) { return false; }
        if (!ReferenceEquals(stream, analysis) && (analysis.Stream.AnalysisStartSeconds is not { } from ||
            analysis.Stream.AnalysisEndSeconds is not { } to || !double.IsFinite(from) || !double.IsFinite(to) ||
            from < 0 || to <= from || to > Math.Ceiling(stream.Stream.TimelineEnd * 100) / 100 ||
            analysis.Stream.Application != stream.Stream.Application || analysis.Stream.ProcessId != stream.Stream.ProcessId ||
            analysis.Stream.SwapChain != stream.Stream.SwapChain || stream.Stream.SelectRange(from, to, session.CaptureStart) is null)) { return false; }
        if (!Sessions.Any(s => ReferenceEquals(s, session))) { if (!Publish(session)) { return false; } }
        else { Session = session; }
        Stream = stream;
        ClearAnalysisRange();
        if (!ReferenceEquals(stream, analysis))
        { return SetAnalysisRange(analysis.Stream.AnalysisStartSeconds!.Value, analysis.Stream.AnalysisEndSeconds!.Value) is null; }
        return true;
    }

    private void NotifyAnalysis()
    {
        _thermalSummary = null;
        NotifyComparison();
        foreach (var property in new[] { nameof(AnalysisSession), nameof(AnalysisStream), nameof(AnalysisLabel), nameof(CanChooseAnalysisRange),
            nameof(DiagnosticTitle), nameof(ThermalSummary), nameof(DiagnosticEmptyExplanation), nameof(ResourceScope), nameof(HasEvidence), nameof(Spikes),
            nameof(FeaturedSpikes), nameof(ChartSpikes), nameof(SpikeStatus), nameof(FrameCoverage), nameof(QualityLevel),
            nameof(FeaturedProcesses), nameof(ProcessSampleLabel), nameof(GameGpuLabel) })
        { Notify(property); }
    }

    public bool HasOtherSessions => Sessions.Count > 1;
    public GamingSessionView[] OtherSessions => Sessions.Where(session => !ReferenceEquals(session, Session)).ToArray();
    public bool HasFrameChoices => (Session?.Streams.Length ?? 0) > 1 || (Comparison?.Streams.Length ?? 0) > 1;
    public bool HasCurrentFrameChoices => (Session?.Streams.Length ?? 0) > 1;
    public bool HasComparisonFrameChoices => (Comparison?.Streams.Length ?? 0) > 1;
    public bool HasComparison => Comparison is not null;
    public string ComparisonButtonLabel => Comparison is { } comparison ? $"B  ·  {comparison.Label}" : "";
    public string SessionButtonLabel => Session is { } session ? $"A  ·  {session.Label}" : "Mở tệp .nxbench hoặc CSV";
    public bool HasSession => Session is not null;
    internal bool IsCapturing => _captureStop is not null;
    public GamingHardwareSummary? ResourceComparison => ChartReference is not null ? ComparisonAnalysisSession?.Hardware : null;
    public string ResourceLegend => ResourceComparison is null ? "Trung bình các mẫu hợp lệ" : "━━ Đang xem     ┄┄ Đối chiếu";
    public string ResourceScope => AnalysisSession is { } session ? $"{AnalysisLabel} · {session.Hardware.Count} mẫu · trung bình" : "Chưa có phiên";
    private string? _thermalSummary;
    public string ThermalSummary => _thermalSummary ??= AnalysisSession is { } s && AnalysisStream is { } stream
        ? GamingThermals.Drift(s, stream, false) + GamingThermals.Summary(s.Hardware.Timeline, false) : "";
    public string DiagnosticTitle => !HasEvidence ? "Chọn phiên để bắt đầu" : AnalysisSession!.Trace.HasKnownLoss || AnalysisSession.Trace.LimitReached
        ? "Lượt đo bị gián đoạn · đo lại cùng cảnh" : AnalysisStream!.Metrics!.StutterCandidates > 0
        ? SlowFrameSummary(AnalysisStream.Metrics)
        : GamingDiagnosis.Patterns(AnalysisStream.Stream).Count > 0 ? "Có biến động trong nhịp khung hình" : "Chưa phát hiện bất thường theo tiêu chí hiện tại";
    private static string SlowFrameSummary(GameFrameMetrics metrics)
    {
        var headline = $"Ghi nhận {metrics.StutterCandidates:N0} khung hình chậm bất thường";
        var retained = metrics.TimedSpikes.Count(s => s.Frame.Milliseconds is >= 50 and < GamingDiagnosis.InterruptionMs);
        if (retained < 2) { return headline; }
        var (busy, wait) = GamingDiagnosis.CountHeavyTiming(metrics);
        if (Math.Max(busy, wait) * 2 <= retained) { return headline; }
        var pattern = busy > wait ? "xử lý phía CPU" : "chờ phía CPU";
        return $"{headline} · {Math.Max(busy, wait)}/{retained} mốc đã giữ từ 50 ms đến dưới 1 giây chủ yếu là thời gian {pattern}.";
    }
    public string DiagnosticEmptyExplanation => !HasEvidence ? "Mở một phiên đã lưu hoặc đo một lượt chơi ở tab đầu tiên. Chẩn đoán trên máy không cần Gemini."
        : AnalysisSession!.Trace.HasKnownLoss || AnalysisSession.Trace.LimitReached ? "Nguồn ghi nhận mất sự kiện hoặc đã chạm giới hạn thu. Đo lại cùng cảnh để có lượt đối chứng liền mạch."
        : AnalysisStream!.Metrics!.Intervals < 31 ? $"Lượt này có {AnalysisStream.Metrics.Intervals} khoảng khung hình. Thu đoạn gameplay dài hơn để xem các mốc khựng và nhịp hình ảnh."
        : "Trong đoạn đang xem, chưa ghi nhận khung hình chậm bất thường theo tiêu chí hiện tại. Điều này không bảo đảm mọi cảnh đều mượt. Nếu bạn vẫn thấy khựng, hãy đo lại đúng đoạn xảy ra và chọn khoảng thời gian đó để xem.";
    public bool HasEvidence => AnalysisSession is not null && AnalysisStream?.Metrics is not null;
    // WPF uses the identity of the collection to maintain the current event.
    // Several notifications can describe the same immutable session/stream pair.
    private GamingSessionView? _eventSession;
    private GamingStreamView? _eventStream;
    private IReadOnlyList<GamingSpike> _events = [];
    public IReadOnlyList<GamingSpike> Spikes
    {
        get
        {
            var session = AnalysisSession;
            var stream = AnalysisStream;
            if (!ReferenceEquals(_eventSession, session) || !ReferenceEquals(_eventStream, stream))
            {
                _events = GamingDiagnosis.Events(session, stream);
                _eventSession = session;
                _eventStream = stream;
            }
            return _events;
        }
    }
    public IReadOnlyList<GameFrame>? ChartSpikes => Session?.Trace is { HasKnownLoss: false, LimitReached: false }
        ? AnalysisStream?.Metrics?.FirstSpikes : null;
    public string SpikeStatus => ChartSpikes is not { } spikes ? "Chọn phiên có khung hình hợp lệ"
        : spikes.Count == 0 && AnalysisStream?.Metrics is not { Intervals: >= 31 } ? "Cần ít nhất 31 khoảng hợp lệ"
        : spikes.Count == 0 ? (AnalysisStream?.Metrics?.StutterCandidates > 0 ? "Có đột biến · thiếu mốc chi tiết" : AnalysisStream is { } active && GamingDiagnosis.Patterns(active.Stream).Count > 0 ? "Không spike rời · có đoạn nhịp hình ảnh bất thường" : "Không có đột biến vượt ngưỡng") : $"Hiện {Math.Min(4, spikes.Count)} mốc lớn nhất · so với nhịp gần đó";
    public IReadOnlyList<GamingSpike> FeaturedSpikes => Spikes.Take(4).ToArray();
    private GamingProcessPoint? LatestProcessSample => AnalysisSession?.Processes is { Count: > 0 } samples ? samples[^1] : null;
    public IReadOnlyList<ProcessResourceRow> FeaturedProcesses => LatestProcessSample?.BackgroundRows.Take(5).ToArray() ?? [];
    public string ProcessSampleLabel => LatestProcessSample is { } sample
        ? $"Mẫu cuối · {sample.Seconds:0.0} s · RAM cư trú" : "Chưa có mẫu tiến trình cùng phiên";
    public string FrameCoverage => AnalysisStream?.Metrics is { } metrics
        ? $"{metrics.Intervals:N0} khoảng khung hợp lệ" : "Chưa có dữ liệu";
    public string QualityLevel => Session is not { } session || AnalysisStream?.Metrics is not { } metrics ? "Chưa có dữ liệu"
        : session.Trace.HasKnownLoss || session.Trace.LimitReached || metrics.Intervals < 31 ? "Hạn chế"
        : session.Trace.EventsLost is null || session.Trace.BuffersLost is null || session.Trace.OverflowedPresents is null
            ? "Chưa đủ dữ liệu về mất sự kiện" : "Frame không báo mất · cảm biến xem riêng";
    private bool MixedInvestigation => Session is { } a && Comparison is { } b &&
        !GamingEvidence.Comparable(a, b);
    private bool MixedGpuModes => Session is { } current && Comparison is { } other &&
        current.Trace.GpuTrackingRequested != other.Trace.GpuTrackingRequested;
    private bool ComparableStreams => SameGameStreams && !MixedGpuModes && !MixedInvestigation;
    private bool SameGameStreams => !ReferenceEquals(Session, Comparison) && AnalysisStream is { Metrics: not null } current &&
        ComparisonAnalysisStream is { Metrics: not null } previous &&
        string.Equals(current.Stream.Application, previous.Stream.Application, StringComparison.OrdinalIgnoreCase) &&
        Session?.Trace is { HasKnownLoss: false, LimitReached: false } &&
        Comparison?.Trace is { HasKnownLoss: false, LimitReached: false } &&
        !current.UnlocatedLoss && !previous.UnlocatedLoss && !current.Stream.TimelineContinuityUnknown && !previous.Stream.TimelineContinuityUnknown;

    public GameFrameSeries? ChartReference => ComparableStreams && Session?.CaptureStart.HasValue == Comparison?.CaptureStart.HasValue
        ? ComparisonAnalysisStream?.Stream : null;

    private GamingComparisonRow[]? _comparisonRows;
    public GamingComparisonRow[] ComparisonRows
    {
        get
        {
            if (_comparisonRows is not null) { return _comparisonRows; }
            var current = AnalysisStream;
            var previous = ComparisonAnalysisStream;
            // Numerical differences remain descriptive. Never rank or overlay different tracking modes.
            var comparable = SameGameStreams;
            var perMinute = comparable && UnequalDurations(current!.Metrics!, previous!.Metrics!);
            var approximate = current?.Metrics?.PercentilesAreApproximate == true || previous?.Metrics?.PercentilesAreApproximate == true;
            return _comparisonRows =
            [
                Compare("FPS trung bình", current?.Metrics?.AverageFps, previous?.Metrics?.AverageFps, "FPS", comparable),
                Compare("1% Low", current?.Metrics?.OnePercentLow, previous?.Metrics?.OnePercentLow, "FPS", comparable, approximate),
                Compare("P99 Frametime", current?.Metrics is { HasPercentiles: true } stats ? stats.P99Milliseconds : null, previous?.Metrics is { HasPercentiles: true } priorStats ? priorStats.P99Milliseconds : null, "ms", comparable, approximate, lowerIsBetter: true),
                Compare("Stutter", Stutters(current, perMinute), Stutters(previous, perMinute), perMinute ? "lần/phút" : "lần", comparable, lowerIsBetter: true),
                .. (current?.PointOneLow is not null && previous?.PointOneLow is not null
                    ? new[] { Compare("0,1% Low", current.PointOneLow, previous.PointOneLow, "FPS", comparable) }
                    : Array.Empty<GamingComparisonRow>()),
            ];
        }
    }

    private static bool UnequalDurations(GameFrameMetrics left, GameFrameMetrics right) =>
        Math.Max(left.DurationSeconds, right.DurationSeconds) > 1.1 * Math.Min(left.DurationSeconds, right.DurationSeconds);

    private static double? Stutters(GamingStreamView? stream, bool perMinute)
    {
        if (stream is not { UnlocatedLoss: false, Metrics: { Intervals: >= 31, DurationSeconds: > 0 } metrics }) { return null; }
        return perMinute ? metrics.StutterCandidates * 60d / metrics.DurationSeconds : metrics.StutterCandidates;
    }

    private GamingComparisonRow Compare(string label, double? current, double? previous, string unit, bool comparable, bool approximate = false, bool lowerIsBetter = false)
    {
        var change = comparable ? current - previous : null;
        var trend = !MixedInvestigation && !MixedGpuModes && !approximate && change is { } observed
            ? Math.Sign(Math.Round(observed, 2)) * (lowerIsBetter ? -1 : 1) : 0;
        var percent = !MixedInvestigation && !MixedGpuModes && previous is > 0 && change is { } value && Math.Round(value, 2) != 0
            ? $" ({value / previous.Value:+0.##%;-0.##%;0%})" : "";
        var prefix = approximate ? "≈ " : "";
        return new(label, current is { } left ? $"{prefix}{left:0.##} {unit}" : "N/A",
            previous is { } right ? $"{prefix}{right:0.##} {unit}" : "N/A",
            change is { } delta ? $"{prefix}{delta:+0.##;-0.##;0} {unit}{percent}" : "—",
            0) { Trend = trend };
    }

    public string SystemEvents => Session?.EndEvent ?? "Phiên này không có sự kiện vòng đời. Nhật ký Windows chưa được thu.";
    private readonly bool _captureInstalled = GamingCapture.Installed;
    private GamingTarget[] _targets = [];
    private GamingTarget? _target;
    private GamingSessionView? _session, _comparison;
    private GamingStreamView? _stream, _otherStream;
    private Task? _work;
    private TaskCompletionSource? _captureStop;
    private CancellationTokenSource? _import;
    private bool _pending, _closing, _captureBlocked, _captureReady, _permissionMissing;
    private string _status = "Chọn game hoặc mở một phiên.";

    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<GamingTarget> Targets => _targets;
    public ObservableCollection<GamingSessionView> Sessions { get; } = [];
    public bool CanOperate => !_pending && !_closing;
    public bool CanStart => CanOperate && _target is not null && _captureInstalled && _captureReady && !_captureBlocked;
    public bool PermissionMissing => _permissionMissing;
    public bool CanTryWithPermission => CanStart && _permissionMissing && GamingCapture.ElevatedRelayInstalled;
    public bool CanStop => _captureStop is { Task.IsCompleted: false };
    public string Status => _status;
    public string CaptureAvailability => _captureInstalled
        ? "Chọn thời lượng hoặc dừng thủ công. Kết thúc phiên có thể lưu đầy đủ để mở lại."
        : "Bản EXE này chưa kèm bộ thu. Vẫn có thể nhập trace.";

    public GamingTarget? Target
    {
        get => _target;
        set { if (_target == value) { return; } _target = value; Notify(); Notify(nameof(CanStart)); Notify(nameof(CanTryWithPermission)); }
    }

    public GamingSessionView? Session
    {
        get => _session;
        set
        {
            if (ReferenceEquals(_session, value)) { return; }
            _session = value;
            SelectPrimary(ChooseStream(value), sessionChanged: true);
        }
    }

    public GamingStreamView? Stream
    {
        get => _stream;
        set
        {
            if (ReferenceEquals(_stream, value) || !BelongsTo(Session, value)) { return; }
            SelectPrimary(value, sessionChanged: false);
        }
    }

    // A selector can briefly send its old value or null while WPF replaces ItemsSource.
    private static bool BelongsTo(GamingSessionView? session, GamingStreamView? stream) =>
        session is { Streams.Length: > 0 } ? session.Streams.Any(s => ReferenceEquals(s, stream)) : stream is null;

    private void SelectPrimary(GamingStreamView? value, bool sessionChanged)
    {
        // Commit both sides before notifying WPF. A binding may synchronously read the pair.
        _stream = value;
        _selectedRange = null;
        _rangeSession = null;
        _comparisonConditionsConfirmed = false;
        var clearReference = _comparison is not null && (_session is null || ReferenceEquals(_comparison, _session));
        if (clearReference) { _comparison = null; }
        var reference = ChooseStream(_comparison, value?.Stream.Application);
        var referenceChanged = !ReferenceEquals(_otherStream, reference);
        if (referenceChanged || clearReference)
        {
            _otherStream = reference;
            ResetReferenceRange();
        }
        InvalidateComparison();
        if (clearReference) { NotifyReferenceSession(); }
        if (sessionChanged) { NotifyPrimarySession(); }
        Notify(nameof(Stream));
        if (referenceChanged) { Notify(nameof(OtherStream)); }
        NotifyAnalysis();
    }

    private void NotifyPrimarySession()
    {
        Notify(nameof(Session)); Notify(nameof(CanReloadA));
        Notify(nameof(CurrentDriver)); Notify(nameof(LegacyDriverA)); Notify(nameof(MachineSummary)); Notify(nameof(SetupCaption));
        Notify(nameof(HasSession)); Notify(nameof(CanSaveSession)); Notify(nameof(SessionStorage));
        UpdateCaptureTime();
        Notify(nameof(SessionButtonLabel)); Notify(nameof(SystemEvents));
        NotifySessionChoices();
    }

    public GamingSessionView? Comparison
    {
        get => _comparison;
        set
        {
            if (ReferenceEquals(_comparison, value) || value is not null && (Session is null || ReferenceEquals(Session, value))) { return; }
            _comparison = value;
            _otherStream = ChooseStream(value, Stream?.Stream.Application);
            ResetReferenceRange();
            InvalidateComparison();
            NotifyReferenceSession();
            Notify(nameof(OtherStream));
            NotifyFrameChoices();
            NotifyComparison();
        }
    }

    internal void SwapSessions()
    {
        if (!CanOperate || Session is null || Comparison is null) { return; }
        (_session, _comparison) = (_comparison, _session);
        (_stream, _otherStream) = (_otherStream, _stream);
        (_selectedRange, _comparisonRange) = (_comparisonRange, _selectedRange);
        (_rangeSession, _comparisonRangeSession) = (_comparisonRangeSession, _rangeSession);
        InvalidateComparison();
        NotifyPrimarySession();
        NotifyReferenceSession();
        Notify(nameof(Stream)); Notify(nameof(OtherStream));
        NotifyAnalysis();
        SetStatus("Đã đổi A và B.");
    }

    private void NotifyReferenceSession()
    {
        Notify(nameof(Comparison)); Notify(nameof(CanReloadB));
        Notify(nameof(ReferenceDriver)); Notify(nameof(LegacyDriverB)); Notify(nameof(ReferenceSummary));
        Notify(nameof(HasComparison)); Notify(nameof(ComparisonButtonLabel));
    }

    public GamingStreamView? OtherStream
    {
        get => _otherStream;
        set
        {
            if (ReferenceEquals(_otherStream, value) || !BelongsTo(Comparison, value)) { return; }
            _otherStream = value;
            ClearComparisonRange();
            Notify();
        }
    }

    internal SystemOverview Overview { get; init; } = SystemOverview.Unavailable;
    public bool LegacyDriverA => Session is { Machine: null };
    public bool LegacyDriverB => Comparison is { Machine: null };
    public string MachineSummary => Session is null ? "" : "A · " + Session.SetupDescription;
    public string ReferenceSummary => Comparison is null ? "" : "B · " + Comparison.SetupDescription;
    public string SetupCaption => Session?.Machine is { } setup
        ? $"Cấu hình lúc đo · {setup.Graphics.Count(g => g.Version is not null)} driver GPU"
        : "Cấu hình và driver";
    // Preserve labels on older user exports without treating them as Windows readings.
    public string CurrentDriver
    {
        get => Session?.DriverVersion ?? "";
        set => SetDriver(Session, value, nameof(CurrentDriver));
    }

    public string ReferenceDriver
    {
        get => Comparison?.DriverVersion ?? "";
        set => SetDriver(Comparison, value, nameof(ReferenceDriver));
    }

    private void SetDriver(GamingSessionView? session, string value, string property)
    {
        if (!CanOperate || session is null || session.Machine is not null) { return; }
        var version = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (!GamingSessionView.ValidVersion(version)) { throw new ArgumentException("Chỉ nhập phiên bản bằng số và dấu chấm."); }
        if (version == session.DriverVersion) { return; }
        session.DriverVersion = version;
        session.SavedPath = null;
        session.CsvSource = null;
        Notify(nameof(CanReloadA)); Notify(nameof(CanReloadB));
        Notify(nameof(SessionStorage));
        Notify(property);
        Notify(nameof(MachineSummary)); Notify(nameof(ReferenceSummary));
        _pair = null;
        Notify(nameof(Pair));
    }

    private GamingPair? _pair;
    public GamingPair? Pair => _pair ??= CompareSessions();
    private bool CanRankPair => ComparableStreams && ComparisonConditionsConfirmed &&
        LossKnown(Session!) && LossKnown(Comparison!) &&
        !(Session?.Machine is { } a && Comparison?.Machine is { } b && a.DiffersFrom(b)) &&
        AnalysisStream?.Metrics is { Intervals: >= 1000, HasPercentiles: true, PercentilesAreApproximate: false, OnePercentLow: not null } x &&
        ComparisonAnalysisStream?.Metrics is { Intervals: >= 1000, HasPercentiles: true, PercentilesAreApproximate: false, OnePercentLow: not null } y &&
        !UnequalDurations(x, y);

    private GamingPair? CompareSessions()
    {
        if (Session is null || Comparison is null) { return null; }
        if (!SameGameStreams) { return new("Không xếp hạng hai phiên", ComparisonSummary, "", "", [], null); }
        var a = AnalysisStream!;
        var b = ComparisonAnalysisStream!;
        var x = a.Metrics!;
        var y = b.Metrics!;
        var approx = x.PercentilesAreApproximate || y.PercentilesAreApproximate;
        var both = Session.Machine is not null && Comparison.Machine is not null;
        var different = both && Session.Machine!.DiffersFrom(Comparison.Machine!);
        var changes = both ? Session.Machine!.Changes(Comparison.Machine!) : [];
        var eligible = CanRankPair;
        static string Label(string id, GamingSessionView session) =>
            session.DriverVersion is { } version ? $"{id} ({version})" : id;
        var left = changes.Length == 1 ? $"A ({changes[0].A.Version})" : Label("A", Session);
        var right = changes.Length == 1 ? $"B ({changes[0].B.Version})" : Label("B", Comparison);
        static int Order(double? a, double? b) => a.HasValue && b.HasValue
            ? Math.Sign(Math.Round(a.Value - b.Value, 2)) : 0;
        var fps = Math.Sign(Math.Round(x.AverageFps - y.AverageFps, 2));
        var low = Order(x.OnePercentLow, y.OnePercentLow);
        var tail = x.HasPercentiles && y.HasPercentiles ? Order(y.P99Milliseconds, x.P99Milliseconds) : 0;
        var rate = Order(Stutters(b, true), Stutters(a, true));
        string Leader(int sign) => sign > 0 ? left : right;
        var title = fps == 0 ? "FPS trung bình ngang nhau" :
            $"{Leader(fps)} cao hơn {Math.Abs(x.AverageFps - y.AverageFps):0.##} FPS";
        if (fps != 0 && Math.Min(x.AverageFps, y.AverageFps) > 0)
        { title += $" ({Math.Abs(x.AverageFps - y.AverageFps) / Math.Min(x.AverageFps, y.AverageFps):0.##%})"; }
        var rare = Order(a.PointOneLow, b.PointOneLow);
        var mixed = low * tail < 0 || low * rate < 0 || tail * rate < 0 || rare * (low + tail + rate) < 0;
        var smooth = mixed ? 0 : Math.Sign(low + tail + rate + rare);
        if (eligible)
        {
            title += mixed ? " · Độ mượt có đánh đổi" : smooth == 0 ? " · Độ mượt tương đương" :
                $" · {Leader(smooth)} mượt hơn trong lượt này";
        }
        else { title += " · Chỉ tham khảo"; }
        var reasons = new List<string>();
        if (low != 0) { reasons.Add($"{Leader(low)} giữ 1% Low cao hơn"); }
        if (rare != 0) { reasons.Add($"{Leader(rare)} có 0,1% Low cao hơn"); }
        if (tail != 0) { reasons.Add($"{Leader(tail)} có P99 thấp hơn"); }
        if (rate != 0) { reasons.Add($"{Leader(rate)} ít mốc khựng/phút hơn"); }
        var why = reasons.Count == 0 ? "Xem số đo của từng phiên bên dưới." : string.Join(" · ", reasons);
        if (mixed && low * tail < 0)
        { why += ". P99 là ngưỡng, còn 1% Low phản ánh cả độ dài các khung chậm nhất."; }
        var caveat = different ? "Khác cấu hình hoặc bản dựng Windows. Không thể tách riêng tác động của driver." :
            eligible ? "Đo lại cùng cảnh sau khi làm nóng cache shader, chỉ đổi driver để kiểm chứng." :
            MixedGpuModes ? (Session.Trace.GpuTrackingRequested ? "A bật, B tắt" : "A tắt, B bật") + " GPU Busy/Wait. Đo lại cùng chế độ trước khi chọn driver." :
            approx ? "Phân vị xấp xỉ. Dùng hai đoạn có dữ liệu từng khung." :
            !x.HasPercentiles || !y.HasPercentiles ? "Chọn hai đoạn có dữ liệu từng khung." : ComparisonAssessment;
        if (changes.Length > 0)
        {
            caveat = (changes.Length == 1 ? $"Driver khác nhau trên {changes[0].A.Model}. " :
                "Nhiều driver thay đổi cùng lúc. ") + caveat;
        }
        var scope = $"{left} · {Session.At:dd/MM HH:mm:ss} · {AnalysisLabel}     /     {right} · {Comparison.At:dd/MM HH:mm:ss} · {ComparisonRangeLabel}";
        return GamingPair.Create(title, why, caveat, scope, AnalysisSession!, a, ComparisonAnalysisSession!, b,
            eligible, ComparisonConditionsConfirmed);
    }

    public string ComparisonAssessment
    {
        get
        {
            if (!HasComparison) { return "Chọn phiên đối chiếu."; }
            if (!SameGameStreams) { return "Chọn hai phiên cùng game có dữ liệu liên tục."; }
            if (MixedInvestigation) { return "Chế độ hoặc độ phủ truy vết khác nhau · chỉ tham khảo"; }
            if (MixedGpuModes)
            {
                var modes = Session!.Trace.GpuTrackingRequested ? "bật / tắt" : "tắt / bật";
                return $"Khác chế độ GPU Busy/Wait ({modes}) · chỉ tham khảo";
            }
            if (Session?.Machine is { } a && Comparison?.Machine is { } b && a.DiffersFrom(b))
            { return "Khác cấu hình hoặc bản dựng Windows · chỉ tham khảo"; }
            if (!LossKnown(Session!) || !LossKnown(Comparison!)) { return "Thiếu bộ đếm mất dữ liệu; chỉ xem chênh lệch."; }
            var left = AnalysisStream!.Metrics!; var right = ComparisonAnalysisStream!.Metrics!;
            if (UnequalDurations(left, right))
            { return $"Thời lượng A {left.DurationSeconds:0.#} s · B {right.DurationSeconds:0.#} s. Chọn hai đoạn cùng độ dài."; }
            if (!ComparisonConditionsConfirmed) { return "Chưa xác nhận cùng cảnh và điều kiện đo."; }
            if (left.Intervals < 1000 || right.Intervals < 1000) { return "Mẫu ít; chưa đủ đánh giá phần đuôi frametime."; }
            if (!left.HasPercentiles || !right.HasPercentiles || left.PercentilesAreApproximate || right.PercentilesAreApproximate ||
                !left.OnePercentLow.HasValue || !right.OnePercentLow.HasValue) { return "Chỉ tham khảo · chọn hai đoạn có dữ liệu từng khung."; }
            return "Cặp đo có thể đối chiếu; chưa chứng minh cải thiện lặp lại được.";
        }
    }
    private static bool LossKnown(GamingSessionView session) => session.Trace is { EventsLost: 0, BuffersLost: 0, OverflowedPresents: 0 };
    public string ComparisonSummary
    {
        get
        {
            if (AnalysisStream?.Metrics is not { } left || ComparisonAnalysisStream?.Metrics is not { } right || ReferenceEquals(Session, Comparison))
            { return "Chọn hai phiên khác nhau để đối chiếu."; }
            var scope = $"Đang xem {AnalysisLabel} ({left.Intervals:N0} khoảng) · đối chiếu {ComparisonRangeLabel} ({right.Intervals:N0} khoảng). ";
            if (!string.Equals(AnalysisStream.Stream.Application, ComparisonAnalysisStream.Stream.Application, StringComparison.OrdinalIgnoreCase))
            { return scope + "Khác ứng dụng; không đánh giá cải thiện."; }
            if (Session!.Trace.HasKnownLoss || Comparison!.Trace.HasKnownLoss || Session.Trace.LimitReached || Comparison.Trace.LimitReached)
            { return scope + "Có phiên thiếu dữ liệu; không đánh giá cải thiện." + ((left.PercentilesAreApproximate || right.PercentilesAreApproximate) ? " Phân vị xấp xỉ." : ""); }
            if (!SameGameStreams) { return scope + ComparisonAssessment; }
            if (MixedGpuModes || MixedInvestigation)
            {
                return scope + ComparisonAssessment + ". Chênh lệch = đang xem trừ đối chiếu. Đo lại cùng chế độ và cùng cảnh để ghép đồ thị và đánh giá thay đổi.";
            }
            var approximate = left.PercentilesAreApproximate || right.PercentilesAreApproximate ? " Phân vị/1% Low xấp xỉ." : "";
            var quantiles = left.HasPercentiles && right.HasPercentiles ? $" P99 chênh {left.P99Milliseconds - right.P99Milliseconds:+0.##;-0.##;0} ms." : " Không có phân vị trong ít nhất một khoảng; không suy P99/1% Low.";
            var stutter = Stutters(AnalysisStream, true) is { } currentRate && Stutters(ComparisonAnalysisStream, true) is { } otherRate
                ? $" Khựng/phút {currentRate:0.##} so với {otherRate:0.##}." : "";
            return scope + ComparisonAssessment + $" FPS chênh {left.AverageFps - right.AverageFps:+0.##;-0.##;0}." + quantiles + approximate +
                stutter +
                (ChartReference is null ? " Đồ thị không ghép hai loại mốc thời gian khác nhau." : " Đồ thị căn theo đầu hai khoảng, không tự khớp cảnh.") +
                " Cài đặt/cảnh do người dùng xác nhận, không được đo tự động. Một cặp KPI chưa chứng minh tăng tốc; lặp cùng thao tác, chỉ thay một yếu tố.";
        }
    }

    internal void EnableCapture() { _captureReady = true; Notify(nameof(CanStart)); Notify(nameof(CanTryWithPermission)); }

    internal Task RefreshTargetsAsync()
    {
        if (!CanOperate) { return Task.CompletedTask; }
        return BeginAsync(async () =>
        {
            var previous = Target;
            _targets = await Task.Run(GamingCapture.FindTargets);
            Notify(nameof(Targets));
            Target = _targets.FirstOrDefault(item => item == previous);
            SetStatus(_targets.Length == 0 ? "Chưa thấy tiến trình có cửa sổ. Mở game rồi làm mới." : "Chọn game đang chạy.");
        });
    }

    private string? _lastBenchmarkFolder;
    internal static bool IsAvailableBenchmarkFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) { return false; }
        try { RequireLocalDirectory(path); return Directory.Exists(path); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        { return false; }
    }

    internal string BenchmarkFolder()
    {
        if (AppPreferences.Current.BenchmarkDirectory is { } configured)
        {
            if (IsAvailableBenchmarkFolder(configured)) { return configured; }
            SetStatus("Thư mục đã chọn không còn khả dụng. Hãy chọn thư mục cục bộ khác.");
        }
        if (_lastBenchmarkFolder is { } previous && IsAvailableBenchmarkFolder(previous)) { return previous; }
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(documents)) { documents = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents"); }
        try
        {
            RequireLocalDirectory(documents);
            var app = Path.Combine(documents, "Nexalyt");
            var folder = Path.Combine(app, "Benchmarks");
            foreach (var entry in new[] { app, folder })
            {
                Directory.CreateDirectory(entry);
                RequireLocalDirectory(entry);
            }
            _lastBenchmarkFolder = folder;
            return folder;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            SetStatus("Không mở được thư mục Nexalyt mặc định. Bạn có thể chọn thư mục cục bộ khác.");
            return IsAvailableBenchmarkFolder(documents) ? documents : string.Empty;
        }
    }

    internal Task LoadTraceFolderAsync(string path)
    {
        if (!CanOperate) { return Task.CompletedTask; }
        return BeginAsync(async () =>
        {
            var traces = await Task.Run(() =>
            {
                var folder = Path.GetFullPath(path);
                RequireLocalDirectory(folder);
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = false,
                    AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
                    IgnoreInaccessible = false
                };
                return Directory.EnumerateFiles(folder, "*", options).Where(file => Path.GetExtension(file).Equals(".csv", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(file).Equals(".nxbench", StringComparison.OrdinalIgnoreCase)).Take(501)
                    .OrderBy(file => Path.GetFileName(file), StringComparer.CurrentCultureIgnoreCase)
                    .Select(file => new GamingTraceFile(Path.GetFileName(file), file)).ToArray();
            });
            if (_closing) { return; }
            _traceFolder = path;
            Notify(nameof(HasTraceFolder));
            TraceFolderName = new DirectoryInfo(path).Name;
            var selectedPath = SelectedTrace?.Path;
            FolderTraces = traces.Take(500).ToArray();
            Notify(nameof(TraceFolderName));
            Notify(nameof(FolderTraces));
            Notify(nameof(HasFolderTraces));
            SelectedTrace = FolderTraces.FirstOrDefault(file => string.Equals(file.Path, selectedPath, StringComparison.OrdinalIgnoreCase))
                ?? (FolderTraces.Count > 0 ? FolderTraces[0] : null);
            SetStatus(traces.Length == 0 ? "Thư mục này không có tệp phiên / CSV."
                : traces.Length > 500 ? "Hiện tối đa 500 tệp. Dùng Mở tệp để chọn tệp khác."
                : $"{traces.Length:N0} tệp phiên / CSV · chọn tệp để mở.");
        });
    }

    internal static void RequireLocalDirectory(string path)
    {
        var root = Path.GetPathRoot(path);
        if (root is not { Length: 3 } || new DriveInfo(root).DriveType != DriveType.Fixed)
        { throw new InvalidDataException("Chọn thư mục cục bộ trên ổ cố định."); }
        for (var directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
        {
            if (File.GetAttributes(directory.FullName).HasFlag(FileAttributes.ReparsePoint))
            { throw new InvalidDataException("Không thể mở thư mục qua liên kết hoặc điểm chuyển hướng."); }
        }
    }

    private GamingSessionView? PinnedSession(bool? asReference) =>
        asReference switch { true => Session, false => Comparison, _ => null };

    // Unspecified destination keeps the automatic previous-session behavior of batch imports.
    internal async Task ImportAsync(string path, bool? asReference = null)
    {
        if (!CanOperate || _admittingSession || asReference == true && Session is null) { return; }
        var keep = PinnedSession(asReference);
        static bool SameFile(GamingSessionView? s, string file) =>
            s?.ReloadPath is { } source && string.Equals(file, source, StringComparison.OrdinalIgnoreCase);
        if (SameFile(keep, path))
        {
            SetStatus("Tệp này đã nằm ở phía còn lại. Chọn tệp khác hoặc đổi A/B.");
            return;
        }
        var existing = asReference.HasValue ? Sessions.FirstOrDefault(s => SameFile(s, path)) : null;
        var admission = existing is null ? await PrepareSessionAdmissionAsync(keep) : (Allowed: true, Eviction: (GamingSessionView?)null);
        if (!admission.Allowed || !CanOperate) { return; }
        await BeginAsync(async () =>
        {
            using var cancellation = new CancellationTokenSource();
            _import = cancellation;
            SetStatus("Đang đọc tệp…");
            var session = await Task.Run(async () =>
            {
                var fullPath = Path.GetFullPath(path);
                var root = Path.GetPathRoot(fullPath);
                if (root is not { Length: 3 } || new DriveInfo(root).DriveType != DriveType.Fixed ||
                    (File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
                { throw new InvalidDataException("Chỉ nhập tệp phiên / CSV trên ổ cố định cục bộ."); }
                RequireLocalDirectory(Path.GetDirectoryName(fullPath)!);
                using var file = File.Open(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (File.GetAttributes(file.SafeFileHandle).HasFlag(FileAttributes.ReparsePoint)) { throw new InvalidDataException("Trace phải là tệp cục bộ."); }
                if (file.Length > GamingTraceReader.MaximumImportBytes)
                { throw new InvalidDataException("Tệp trace lớn hơn giới hạn nhập 8 GiB."); }
                if (Path.GetExtension(fullPath).Equals(".nxbench", StringComparison.OrdinalIgnoreCase))
                {
                    var archive = await GamingBenchmarkArchive.ReadAsync(file, cancellation.Token).ConfigureAwait(false);
                    return archive.ToSession(Path.GetFileName(fullPath)) with { SavedPath = fullPath };
                }
                using var reader = new StreamReader(file);
                var trace = await GamingTraceReader.ReadAsync(reader, null, null, cancellation.Token).ConfigureAwait(false);
                return BuildSession(trace, "Trace nhập", new(0, null, null, null)) with { ImportName = Path.GetFileName(fullPath), CsvSource = fullPath };
            }, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (_closing || asReference.HasValue && !ReferenceEquals(keep, asReference.Value ? Session : Comparison)) { return; }
            if (existing is null)
            {
                Publish(session, admission.Eviction, asReference);
            }
            else
            {
                // Replace only after validation. A failed read leaves both sides untouched.
                var index = Sessions.IndexOf(existing);
                if (index < 0 || !SameFile(existing, path)) { return; }
                Sessions[index] = session;
                if (asReference == true) { Comparison = session; }
                else { Session = session; }
                NotifySessionChoices();
                SetStatus(asReference == true ? "Đã tải lại phiên B." : "Đã tải lại phiên A.");
            }
            _lastBenchmarkFolder = Path.GetDirectoryName(path);
        });
    }

    internal Task SaveSessionAsync(string path, GamingSessionView? selected = null)
    {
        var session = selected ?? Session;
        if (!CanOperate || session is null || !ReferenceEquals(Session, session) && !Sessions.Contains(session)) { return Task.CompletedTask; }
        return BeginAsync(async () =>
        {
            SetStatus("Đang lưu và xác minh phiên…");
            var destination = Path.GetFullPath(path);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await Task.Run(async () =>
            {
                var parent = Path.GetDirectoryName(destination)!;
                RequireLocalDirectory(parent);
                if (!Path.GetExtension(destination).Equals(".nxbench", StringComparison.OrdinalIgnoreCase))
                { throw new InvalidDataException("Chọn đuôi .nxbench để lưu đầy đủ phiên."); }
                if (File.Exists(destination)) { throw new InvalidDataException("Tệp đã tồn tại. Hãy chọn tên mới; Nexalyt không ghi đè."); }
                var partial = destination + "." + Guid.NewGuid().ToString("N") + ".partial";
                using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.Asynchronous))
                {
                    await GamingBenchmarkArchive.WriteAsync(file, GamingBenchmarkFile.From(session), cancellation.Token).ConfigureAwait(false);
                    file.Flush(flushToDisk: true);
                    await GamingBenchmarkArchive.ReadAsync(file, cancellation.Token).ConfigureAwait(false);
                }
                cancellation.Token.ThrowIfCancellationRequested();
                RequireLocalDirectory(parent);
                File.Move(partial, destination, overwrite: false);
            });
            session.SavedPath = destination;
            Notify(nameof(CanReloadA)); Notify(nameof(CanReloadB));
            Notify(nameof(SessionButtonLabel)); Notify(nameof(ComparisonButtonLabel)); NotifySessionChoices();
            _lastBenchmarkFolder = Path.GetDirectoryName(destination);
            Notify(nameof(SessionStorage));
            SetStatus("Đã lưu và xác minh · " + Path.GetFileName(destination));
        });
    }

    internal async Task StartAsync(bool elevated = false, bool gpuTiming = false, bool investigate = false)
    {
        if (!CanStart || elevated && !CanTryWithPermission || Target is not { } target) { return; }
        var admission = await PrepareSessionAdmissionAsync();
        if (!admission.Allowed || !CanStart || Target != target) { return; }
        _processSamples.Clear();
        _intelSamples.Clear();
        _hardwareSamples.Clear();
        _lastIntelSample = _lastHardwareSample = 0;
        _stopEvent = null;
        _hardwareStride = _intelStride = _processStride = 1;
        _lastProcessSample = 0;
        _liveGpuDetails = null;
        _heatCursor = default;
        _captureStarted = null;
        var duration = CaptureDuration;
        _captureStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Notify(nameof(GameGpuLabel));
        var signal = _captureStop.Task;
        Notify(nameof(CanStop));
        (long Qpc, DateTimeOffset Utc, double Error)? clock = null;
        var started = new Progress<long>(timestamp =>
        {
            var before = Stopwatch.GetTimestamp(); var utc = DateTimeOffset.UtcNow; var after = Stopwatch.GetTimestamp();
            clock = (before + (after - before) / 2, utc, .25 + Stopwatch.GetElapsedTime(before, after).TotalSeconds / 2);
            _captureStarted = timestamp; UpdateCaptureTime();
        });
        await BeginAsync(async () =>
        {
            SetStatus("Đang bắt đầu thu khung hình cho " + target.Name + "…");
            var machine = await Task.Run(() => WindowsOverviewInventory.CaptureGaming(Overview));
            if (signal.IsCompleted || _closing) { SetStatus("Đã dừng trước khi đo."); return; }
            if (investigate) { SetStatus("Truy vết · chờ quyền cho bộ thu Windows…"); }
            var (captured, investigation) = await Task.Run(() => GamingObservation.MeasureAsync(investigate, target, signal,
                () => GamingCapture.RunAsync(target, duration, signal, elevated, started, gpuTiming)));
            SetPermissionMissing(false);
            var endClockQpc = Stopwatch.GetTimestamp(); var endClockUtc = DateTimeOffset.UtcNow;
            var mappedClock = MapCaptureClock(captured.StartedAt, clock, endClockQpc, endClockUtc);
            var hardware = ReadHardware(captured.StartedAt, captured.EndedAt);
            if (_intelSamples.Count > 0 && hardware.Timeline.Count > 0)
            {
                var intel = _intelSamples.Where(sample => sample.Timestamp >= captured.StartedAt && sample.Timestamp <= captured.EndedAt)
                    .Select(sample => (Seconds: Stopwatch.GetElapsedTime(captured.StartedAt, sample.Timestamp).TotalSeconds, sample.Temperature, sample.Power, sample.Clock))
                    .ToArray();
                var next = 0;
                var merged = hardware.Timeline.Select(point =>
                {
                    while (next < intel.Length && intel[next].Seconds <= point.Seconds) { next++; }
                    if (next == 0 || point.Seconds - intel[next - 1].Seconds > 1.5) { return point; }
                    var sample = intel[next - 1];
                    return point with
                    {
                        CpuTemperature = sample.Temperature ?? point.CpuTemperature,
                        CpuPower = sample.Power ?? point.CpuPower,
                        CpuEffectiveMhz = sample.Clock,
                        IntelOffset = sample.Temperature.HasValue || sample.Power.HasValue || sample.Clock.HasValue ? point.Seconds - sample.Seconds : null,
                    };
                }).ToArray();
                hardware = hardware with { Timeline = Array.AsReadOnly(merged) };
            }
            if (captured.Trace.Streams.Any(stream => stream.IntervalCount > 0))
            {
                var session = await Task.Run(() => BuildSession(captured.Trace with { GpuTrackingRequested = gpuTiming }, "Live ETW", hardware));
                var processPoints = _processSamples.Where(sample => sample.StartedAt >= captured.StartedAt && sample.CompletedAt <= captured.EndedAt)
                    .Select(sample => new GamingProcessPoint(Stopwatch.GetElapsedTime(captured.StartedAt, sample.CompletedAt).TotalSeconds, sample.Rows) { ReadStartSeconds = Stopwatch.GetElapsedTime(captured.StartedAt, sample.StartedAt).TotalSeconds, CoverageNote = $"{sample.Inspected}/{sample.Enumerated} tiến trình; {sample.CpuReads} lượt CPU; {sample.UnavailableReads} không đọc được; " + (sample.Limited ? "phạm vi một phần" : "trong phạm vi") })
                    .ToArray();
                if (!_closing && investigation is { Until: > 0 } recorded && mappedClock.Utc is { } origin && mappedClock.Error is { } uncertainty)
                { investigation = await Task.Run(() => GamingObservation.ReadTasks(recorded, origin, uncertainty)); }
                if (!Publish(session with
                {
                    Investigation = investigation,
                    Machine = machine.Valid ? machine : null,
                    CaptureStart = captured.StartedAt,
                    CaptureStartUtc = mappedClock.Utc,
                    ClockUncertaintySeconds = mappedClock.Error,
                    DurationSeconds = Stopwatch.GetElapsedTime(captured.StartedAt, captured.EndedAt).TotalSeconds,
                    Processes = Array.AsReadOnly(processPoints),
                    EndEvent = $"{Stopwatch.GetElapsedTime(captured.StartedAt, captured.EndedAt).TotalSeconds:0.0} s · " + (_stopEvent ?? captured.Status) + (_hardwareStride > 1 ? $" · Cảm biến được lấy mẫu thưa, khoảng {_hardwareStride} s; thống kê frame vẫn dùng toàn bộ khoảng nhận được." : ""),
                }, admission.Eviction)) { return; }
            }
            var gpuStatus = gpuTiming && captured.Trace.Rows > 0
                ? captured.Trace.Streams.Any(s => s.Timeline.Any(p => p.Timing.GpuBusy.HasValue || p.Timing.GpuWait.HasValue))
                    ? " · GPU Busy / Wait" : " · PresentMon không trả thời gian GPU."
                : "";
            SetStatus(captured.Status + gpuStatus + (investigation is null ? "" : investigation.Until > 0
                ? $" · Truy vết {investigation.Until:0.#} s" : " · Không có dữ liệu truy vết"));
        });
    }

    internal void ObserveIntelCpu(long timestamp, double? temperature, double? power, double? clock)
    {
        // Fixed snapshot budget; manual long runs progressively reduce the retained sensor cadence.
        if (!IsCapturing || timestamp - _lastIntelSample < Stopwatch.Frequency * (long)_intelStride) { return; }
        CompactSamples(_intelSamples, GamingCapture.MaximumCaptureSeconds + 2, ref _intelStride);
        _lastIntelSample = timestamp;
        _intelSamples.Add((timestamp, temperature, power, clock));
    }

    private GamingHeatCursor _heatCursor;

    internal void ObserveHardware(Nexalyt.Modules.Telemetry.HistoryFrame frame,
        IReadOnlyList<Nexalyt.Contracts.MetricObservation> intelUhd, Nexalyt.Contracts.PerformanceCounterSnapshot? counters = null, MainViewModel? sources = null)
    {
        if (!IsCapturing || frame.CaptureCompleted - _lastHardwareSample < Stopwatch.Frequency * (long)_hardwareStride) { return; }
        CompactSamples(_hardwareSamples, GamingCapture.MaximumCaptureSeconds + 2, ref _hardwareStride);
        var (point, _, _) = MainViewModel.ProjectGamingHardware(frame, intelUhd);
        point = AttributeGameGpu(point, counters, frame, Target, intelUhd);
        if (_captureStarted is { } start && frame.CaptureStarted >= start && sources is not null)
        { point = point with { SystemHeat = sources.ReadGamingHeat(frame, start, ref _heatCursor) }; }
        var processAlias = counters is not null && Target is { } target
            ? Nexalyt.Contracts.PerformanceCounterReading.ProcessGpuAlias(counters.SessionId, target.ProcessId, target.StartTicks) : null;
        var processRow = counters?.Readings.FirstOrDefault(r => r.Kind == Nexalyt.Contracts.PerformanceCounterKind.OverviewProcessGpu && r.Alias == processAlias);
        _liveGpuDetails = point.GameGpuName ?? (counters is null ? "Chưa có mẫu bộ đếm GPU." :
            counters.SessionId != frame.Observations[0].SessionId || counters.Sequence != frame.Observations[0].Sequence ? "Mẫu GPU chưa đồng bộ với cảm biến." :
            processRow is null ? "Chưa có bộ đếm GPU khớp định danh tiến trình đã chọn." :
            processRow.Measurement.Value is not > 0 ? "Chưa có hoạt động GPU hợp lệ của tiến trình đã chọn." :
            processRow.ProcessAdapterAliases is null ? "Bộ đếm tiến trình có tải nhưng chưa xác định duy nhất adapter render." :
            "Đã ánh xạ bộ đếm tới " + string.Join(", ", processRow.ProcessAdapterAliases!) + "; chưa có tên adapter DXCore hợp lệ.");
        _lastHardwareSample = frame.CaptureCompleted;
        _hardwareSamples.Add((frame.CaptureStarted, frame.CaptureCompleted, point, point.GpuAdapterKey, false));
        Notify(nameof(GameGpuLabel));
    }

    internal static string? ResolveGameGpu(Nexalyt.Contracts.PerformanceCounterSnapshot? counters,
        Nexalyt.Modules.Telemetry.HistoryFrame frame, GamingTarget? target)
    {
        if (target is null || counters is null || counters.SessionId != frame.Observations[0].SessionId ||
            counters.Sequence != frame.Observations[0].Sequence) { return null; }
        var process = Nexalyt.Contracts.PerformanceCounterReading.ProcessGpuAlias(counters.SessionId, target.ProcessId, target.StartTicks);
        var matches = counters.Readings.Where(r => r.Kind == Nexalyt.Contracts.PerformanceCounterKind.OverviewProcessGpu &&
            r.Alias == process && r.Measurement is { Quality: Nexalyt.Domain.MeasurementQuality.Measured, Value: > 0 } && r.ProcessAdapterAliases is not null).ToArray();
        if (matches is not [var reading]) { return null; }
        var names = new List<string>();
        foreach (var alias in reading.ProcessAdapterAliases!)
        {
            var adapters = counters.Readings.Where(r => r.Kind == Nexalyt.Contracts.PerformanceCounterKind.WindowsGpuIntegratedRole &&
                r.Alias == alias && r.Measurement.Quality == Nexalyt.Domain.MeasurementQuality.Measured && (r.AdapterName is not null || r.AdapterLuid is > 0)).ToArray();
            if (adapters is not [var adapter]) { return null; }
            names.Add(GamingAdapterSample.Label(alias, adapter.AdapterName));
        }
        return string.Join(" + ", names.Order(StringComparer.Ordinal));
    }

    internal static GamingHardwarePoint AttributeGameGpu(GamingHardwarePoint point,
        Nexalyt.Contracts.PerformanceCounterSnapshot? counters, Nexalyt.Modules.Telemetry.HistoryFrame frame, GamingTarget? target,
        IReadOnlyList<Nexalyt.Contracts.MetricObservation>? sharedIntelGpu = null)
    {
        var name = ResolveGameGpu(counters, frame, target);
        var cleared = point with { GameGpuName = name, SeparateAdapters = null, Gpu = null, GpuHeat = null, GpuTemperature = null, GpuPower = null,
            GpuClockMhz = null, VramUsed = null, VramTotal = null, GpuIdentityVerified = false, GpuSource = null, GpuAdapterKey = null,
            GpuIdentityNote = name is null ? "Chưa xác minh adapter hoạt động của game."
                : "Game dùng nhiều adapter hoặc nguồn cảm biến chưa xác minh; không ghép số đo GPU." };
        if (name is null || counters is null || target is null) { return cleared; }
        var process = Nexalyt.Contracts.PerformanceCounterReading.ProcessGpuAlias(counters.SessionId, target.ProcessId, target.StartTicks);
        var aliases = counters.Readings.Single(r => r.Kind == Nexalyt.Contracts.PerformanceCounterKind.OverviewProcessGpu && r.Alias == process).ProcessAdapterAliases!;
        if (aliases.Count == 1) { return ReadAdapter(aliases[0]); }
        return cleared with
        {
            SeparateAdapters = aliases.Select(a => GamingAdapterSample.From(ReadAdapter(a))).ToArray(),
            GpuIdentityNote = "Nhiều GPU hoạt động. Xem riêng từng thiết bị, không cộng tải.",
        };

        GamingHardwarePoint ReadAdapter(string alias)
        {
            var adapter = counters.Readings.Single(r => r.Kind == Nexalyt.Contracts.PerformanceCounterKind.WindowsGpuIntegratedRole && r.Alias == alias);
            double? Value(Nexalyt.Contracts.PerformanceCounterKind kind) => counters.Readings.Where(r => r.Kind == kind &&
                (r.Alias == alias || adapter.AdapterLuid is { } luid && r.AdapterLuid == luid) &&
                r.Measurement.Quality == Nexalyt.Domain.MeasurementQuality.Measured).Select(r => r.Measurement.Value).ToArray() is { Length: 1 } values ? values[0] : null;
            double? IntelValue(string metric, string unit)
            {
                if (sharedIntelGpu is null || frame.Observations[0].TimestampFrequency != Stopwatch.Frequency || adapter.AdapterLuid is not { } luid) { return null; }
                var device = "intel-igpu-" + luid.ToString("X16", System.Globalization.CultureInfo.InvariantCulture);
                var values = sharedIntelGpu.Where(p => p.ProviderId == Nexalyt.Modules.Telemetry.CollectorProfile.IntelUhdProviderId &&
                    p.DeviceAlias == device && p.TimestampFrequency == Stopwatch.Frequency &&
                    frame.CaptureCompleted - p.CaptureCompleted is >= 0 and var age && age <= Stopwatch.Frequency * 1.5 &&
                    p.Capability.MetricId == metric && p.Capability.Unit == unit && p.Measurement.Unit == unit &&
                    p.Measurement.Quality == Nexalyt.Domain.MeasurementQuality.Measured).Select(p => p.Measurement.Value).ToArray();
                return values is [var value] ? value : null;
            }
            return cleared with
            {
                GameGpuName = GamingAdapterSample.Label(alias, adapter.AdapterName),
                GpuIdentityVerified = true, GpuSource = "Windows · " + GamingAdapterSample.Label(alias, adapter.AdapterName), GpuAdapterKey = counters.SessionId.ToString("N") + "/" + alias,
                GpuIdentityNote = "Đã đối chiếu adapter trong cùng mẫu; tải thiết bị, không phải tải riêng game.",
                Gpu = Value(Nexalyt.Contracts.PerformanceCounterKind.OverviewAdapterGpuLoad) ?? Value(Nexalyt.Contracts.PerformanceCounterKind.WindowsGpuEngineLoad),
                VramUsed = Value(Nexalyt.Contracts.PerformanceCounterKind.OverviewAdapterDedicatedBytes) / 1073741824d,
                VramTotal = Value(Nexalyt.Contracts.PerformanceCounterKind.WindowsGpuDedicatedCapacity) / 1073741824d,
                GpuTemperature = Value(Nexalyt.Contracts.PerformanceCounterKind.NvidiaNvapiCoreTemperature) ?? Value(Nexalyt.Contracts.PerformanceCounterKind.NvidiaTemperature) ?? IntelValue("gpu.intel.temperature", "°C"),
                GpuHeat = GamingGpuHeat.Read(Value),
                GpuPower = Value(Nexalyt.Contracts.PerformanceCounterKind.NvidiaPower) ?? IntelValue("gpu.intel.power", "W"),
                GpuClockMhz = Value(Nexalyt.Contracts.PerformanceCounterKind.NvidiaCoreClock) ?? IntelValue("gpu.intel.clock", "MHz"),
            };
        }
    }

    private GamingHardwareSummary ReadHardware(long startedAt, long endedAt)
    {
        var samples = _hardwareSamples.Where(sample => sample.Started >= startedAt && sample.Completed <= endedAt).ToArray();
        var ambiguous = samples.Any(sample => sample.Ambiguous) ||
            samples.Select(sample => sample.Alias).OfType<string>().Distinct(StringComparer.Ordinal).Skip(1).Any();
        var points = samples.Select(sample =>
        {
            var point = sample.Point with { Seconds = Stopwatch.GetElapsedTime(startedAt, sample.Completed).TotalSeconds };
            return ambiguous && point.GpuIdentityVerified ? point with { SeparateAdapters = [GamingAdapterSample.From(point)], GpuAdapterKey = null, Gpu = null, GpuHeat = null, GpuTemperature = null, GpuPower = null, GpuClockMhz = null, GpuSource = null, VramUsed = null, VramTotal = null, GpuIdentityVerified = false, GpuIdentityNote = "Nguồn GPU thay đổi/không duy nhất trong phiên; không ghép số đo." } : point;
        }).ToArray();
        return new(points.Length, points.Average(point => point.Cpu), points.Average(point => point.Ram),
            points.Average(point => point.Gpu))
        { Timeline = points };
    }

    internal void ObserveProcesses(ProcessResourceSnapshot sample)
    {
        var timestamp = sample.CompletedAt; var rows = sample.Rows;
        if (sample.Target is { } requested && (Target?.ProcessId != requested.ProcessId || Target?.StartTicks != requested.StartTicks)) { return; }
        if (!IsCapturing || rows.Length == 0 || timestamp - _lastProcessSample < Stopwatch.Frequency * 2L * _processStride) { return; }
        CompactSamples(_processSamples, MaximumProcessSamples, ref _processStride);
        _lastProcessSample = timestamp;
        _processSamples.Add(sample);
    }

    // Decimate retained sensor snapshots for manual long runs; frame statistics still consume every frame.
    internal static void CompactSamples<T>(List<T> samples, int capacity, ref int stride)
    {
        if (samples.Count < capacity) { return; }
        var kept = 0;
        for (var i = 0; i < samples.Count; i += 2) { samples[kept++] = samples[i]; }
        samples.RemoveRange(kept, samples.Count - kept);
        stride = checked(stride * 2);
    }

    internal void Stop(string reason = "Đã yêu cầu dừng.")
    {
        if (_captureStop?.TrySetResult() == true)
        {
            _stopEvent = reason;
            SetStatus("Đang đóng phiên thu…");
            Notify(nameof(CanStop));
        }
    }

    internal Task CloseAsync()
    {
        _closing = true;
        Stop();
        _import?.Cancel();
        return _work ?? Task.CompletedTask;
    }

    private Task BeginAsync(Func<Task> run)
    {
        _pending = true;
        Notify(nameof(CanOperate)); Notify(nameof(CanSaveSession)); Notify(nameof(CanOpenSelectedTrace)); Notify(nameof(CanChooseAnalysisRange)); Notify(nameof(CanChooseComparisonRange));
        Notify(nameof(CanStart)); Notify(nameof(CanTryWithPermission));
        return _work = RunAsync(run);
    }

    private async Task RunAsync(Func<Task> run)
    {
        await Task.Yield();
        try { if (!_closing) { await run(); } }
        catch (GamingCapturePermissionException)
        {
            SetPermissionMissing(true);
            SetStatus(GamingCapture.ElevatedRelayInstalled
                ? "Windows cần quyền thu. Bấm Bắt đầu benchmark để yêu cầu quyền cho phiên này."
                : "Windows chưa cấp quyền thu. Cần bản cài có trợ giúp cấp quyền hoặc tài khoản đã được cấp quyền thu.");
        }
        catch (UnauthorizedAccessException error)
        {
            SetStatus(error.Message.StartsWith("Windows chưa cấp quyền", StringComparison.Ordinal)
                ? error.Message : "Windows từ chối quyền đọc. Kiểm tra tệp hoặc quyền phiên hiệu năng.");
        }
        catch (InvalidDataException error)
        {
            SetStatus(error.Message);
        }
        catch (OperationCanceledException) { SetStatus("Đã hủy."); }
        catch (IOException error)
        {
            if (error.Message.StartsWith("Chưa xác nhận", StringComparison.Ordinal) ||
                error.Message.StartsWith("Phiên thu quá thời hạn", StringComparison.Ordinal))
            {
                _captureBlocked = true;
                SetStatus(error.Message);
            }
            else if (error.Message.StartsWith("Trình thu", StringComparison.Ordinal)) { SetStatus(error.Message); }
            else { SetStatus("Không đọc được tệp hoặc bộ thu. Kiểm tra bản cài và đường dẫn."); }
        }
        catch (InvalidOperationException) { SetStatus("Tiến trình đã thay đổi hoặc đã đóng. Hãy chọn lại."); }
        catch (ArgumentException) { SetStatus("Nguồn đã chọn không còn khả dụng."); }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223)
        { SetStatus("Bạn đã hủy cấp quyền. Chưa bắt đầu thu khung hình."); }
        catch (Win32Exception) { SetStatus("Windows không mở được tiến trình hoặc bộ thu."); }
        finally
        {
            _import = null;
            _captureStop = null;
            _processSamples.Clear();
            _intelSamples.Clear();
            _hardwareSamples.Clear();
            _pending = false;
            Notify(nameof(GameGpuLabel));
            UpdateCaptureTime();
            Notify(nameof(CanOperate)); Notify(nameof(CanSaveSession)); Notify(nameof(CanOpenSelectedTrace)); Notify(nameof(CanChooseAnalysisRange));
            Notify(nameof(CanStart)); Notify(nameof(CanTryWithPermission)); Notify(nameof(CanChooseComparisonRange));
            Notify(nameof(CanStop));
        }
    }

    internal static (DateTimeOffset? Utc, double? Error) MapCaptureClock(long captureStart,
        (long Qpc, DateTimeOffset Utc, double Error)? clock, long endQpc, DateTimeOffset endUtc)
    {
        if (clock is not { } anchor || captureStart < 0 || anchor.Qpc < captureStart || endQpc < anchor.Qpc ||
            !double.IsFinite(anchor.Error) || anchor.Error is < 0 or > 1) { return (null, null); }
        var delay = Stopwatch.GetElapsedTime(captureStart, anchor.Qpc).TotalSeconds;
        if (delay > .5 || 1 + anchor.Error + delay > 2 || delay > (anchor.Utc - DateTimeOffset.MinValue).TotalSeconds) { return (null, null); }
        var elapsed = Stopwatch.GetElapsedTime(anchor.Qpc, endQpc).TotalSeconds;
        if (elapsed > (DateTimeOffset.MaxValue - anchor.Utc).TotalSeconds || Math.Abs((endUtc - anchor.Utc.AddSeconds(elapsed)).TotalSeconds) > 1)
        { return (null, null); }
        return (anchor.Utc.AddSeconds(-delay), 1 + anchor.Error + delay);
    }

    private static GamingSessionView BuildSession(GamingTrace trace, string source, GamingHardwareSummary hardware)
    {
        var streams = trace.Streams.Where(stream => stream.IntervalCount > 0)
            .Select(stream => new GamingStreamView(stream, stream.Calculate(), trace.UnlocatedLoss)).ToArray();
        if (streams.Length == 0) { throw new InvalidDataException("Trace không có đủ hai khung hình ứng dụng cùng một luồng."); }
        return new(streams[0].Stream.Application, source, trace, streams, hardware, DateTimeOffset.Now);
    }

    private bool Publish(GamingSessionView session, GamingSessionView? approvedEviction = null, bool? asReference = null)
    {
        if (_closing) { return false; }
        var oldest = EvictionCandidate(PinnedSession(asReference));
        if (oldest is not null && !HasSavedCopy(oldest) && !ReferenceEquals(oldest, approvedEviction))
        { SetStatus("Đã giữ phiên cũ chưa lưu trong RAM. Phiên mới chưa được giữ lại. Hãy lưu phiên cũ trước khi thử lại."); return false; }
        var previous = Session;
        Sessions.Insert(0, session);
        if (asReference == true) { Comparison = session; }
        else
        {
            Session = session;
            if (asReference is null && Comparison is null && previous is not null &&
                ChooseStream(previous, Stream?.Stream.Application, matchingOnly: true) is not null) { Comparison = previous; }
        }
        if (oldest is not null)
        {
            if (ReferenceEquals(Comparison, oldest)) { Comparison = null; }
            Sessions.RemoveAt(Sessions.IndexOf(oldest));
        }
        NotifySessionChoices();
        SetStatus(session.SavedPath is null ? "Đã mở phiên · lưu tạm trong RAM." : "Đã mở phiên đã lưu · " + Path.GetFileName(session.SavedPath));
        return true;
    }

    private static GamingStreamView? ChooseStream(GamingSessionView? session, string? application = null, bool matchingOnly = false)
    {
        if (session is null) { return null; }
        var matching = application is null ? null : session.Streams.FirstOrDefault(stream =>
            string.Equals(stream.Stream.Application, application, StringComparison.OrdinalIgnoreCase));
        // The trace reader orders streams by valid frame count. Prefer the same application for comparison.
        return matching ?? (matchingOnly ? null : session.Streams.FirstOrDefault());
    }

    private void NotifySessionChoices()
    {
        Notify(nameof(OtherSessions));
        Notify(nameof(HasOtherSessions));
        NotifyFrameChoices();
    }

    private void NotifyFrameChoices()
    {
        Notify(nameof(HasFrameChoices));
        Notify(nameof(HasCurrentFrameChoices));
        Notify(nameof(HasComparisonFrameChoices));
    }

    private void SetPermissionMissing(bool value)
    {
        _permissionMissing = value;
        Notify(nameof(PermissionMissing));
        Notify(nameof(CanTryWithPermission));
    }

    private void SetStatus(string status) { _status = status; Notify(nameof(Status)); }
    private void Notify([CallerMemberName] string? property = null)
    {
        PropertyChanged?.Invoke(this, new(property));
        if (property == nameof(GameGpuLabel)) { PropertyChanged?.Invoke(this, new(nameof(GameGpuDetails))); }
        if (property == nameof(ComparisonRows)) { PropertyChanged?.Invoke(this, new(nameof(ComparisonCaption))); }
    }
}

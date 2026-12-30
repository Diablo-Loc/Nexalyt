using System.Diagnostics;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

// Optional, numeric-only extensions. A missing junction is never filled with hotspot or core.
public sealed record GamingGpuHeat(double? Hotspot, double? Junction, double? Memory, double? MemoryMhz, double? FanRpm)
{
    internal bool Valid => GamingThermals.ValidC(Hotspot) && GamingThermals.ValidC(Junction) &&
        GamingThermals.ValidC(Memory) && (MemoryMhz is null or >= 0 and <= 100000) && (FanRpm is null or >= 0 and <= 50000);

    internal static GamingGpuHeat? Read(Func<PerformanceCounterKind, double?> value)
    {
        var heat = new GamingGpuHeat(GamingThermals.C(value(PerformanceCounterKind.NvidiaHotspotTemperature)),
            GamingThermals.C(value(PerformanceCounterKind.NvidiaMemoryJunctionTemperature)),
            GamingThermals.C(value(PerformanceCounterKind.NvidiaMemoryTemperature)),
            value(PerformanceCounterKind.NvidiaMemoryClock), value(PerformanceCounterKind.NvidiaFanRpm));
        return !heat.Valid || heat is (null, null, null, null, null) ? null : heat;
    }
}

public sealed record GamingSystemHeat(double? CoreMax, double? Pch, double? Board, double? Vrm,
    double? DimmMax, double? DriveMax, double? AcpiMax, double? Battery, double? PortableAgeSeconds, double? AcerPch)
{
    internal bool Valid => GamingThermals.ValidC(CoreMax) && GamingThermals.ValidC(Pch) && GamingThermals.ValidC(Board) &&
        GamingThermals.ValidC(Vrm) && GamingThermals.ValidC(DimmMax) && GamingThermals.ValidC(DriveMax) &&
        GamingThermals.ValidC(AcpiMax) && GamingThermals.ValidC(Battery) && GamingThermals.ValidC(AcerPch) &&
        PortableAgeSeconds is null or >= 0 and <= 1.5;
}

internal static class GamingThermals
{
    internal static bool ValidC(double? value) => value is null or >= 0 and <= 150;
    internal static double? C(double? value) => ValidC(value) ? value : null;
    private static double? Max(double? a, double? b) => a is null || b > a ? b : a;

    // SourceQpc is the observation time. A stale snapshot cannot turn into a new observation.
    internal static GamingSystemHeat? Read(HistoryFrame frame, PortableSensorFrame? portable,
        double? acerPch, double? intelCore, double? spd)
    {
        double? core = C(intelCore), pch = null, board = null, vrm = null, dimm = C(spd), drive = null, acpi = null, battery = null, age = null;
        if (frame.Sources?.Counters is { } counters)
        {
            foreach (var row in counters.Readings)
            {
                if (row.Measurement is not { Quality: MeasurementQuality.Measured, Unit: "°C", Value: { } v }) { continue; }
                if (row.Kind == PerformanceCounterKind.ExternalDimmTemperature) { dimm = Max(dimm, C(v)); }
                if (row.Kind == PerformanceCounterKind.AcpiThermalZoneTemperature) { acpi = Max(acpi, C(v)); }
            }
        }
        if (frame.Sources?.Storage?.Observations[0] is { Capability.MetricId: "storage.nvme.temperature",
            Measurement: { Quality: MeasurementQuality.Measured, Unit: "°C" } } disk &&
            disk.TimestampFrequency == Stopwatch.Frequency && disk.CaptureCompleted >= frame.CaptureStarted &&
            disk.CaptureCompleted <= frame.CaptureCompleted) { drive = C(disk.Measurement.Value); }
        if (portable is not null && Stopwatch.GetElapsedTime(portable.SourceQpc, frame.CaptureCompleted).TotalSeconds is >= 0 and <= 1.5 and var seconds)
        {
            age = seconds;
            foreach (var module in MainViewModel.DimmReadings(portable.Sensors)) { dimm = Max(dimm, module.Value); }
            foreach (var sensor in portable.Sensors)
            {
                if (sensor.Kind != "Temperature" || C(sensor.Value) is not { } v) { continue; }
                var name = sensor.Name;
                bool Is(string root) => sensor.Device.StartsWith(root, StringComparison.Ordinal);
                if (Is("/intelcpu/") || Is("/amdcpu/"))
                {
                    if (name == "Core Max" || name.StartsWith("CPU Core #", StringComparison.Ordinal) ||
                        name.StartsWith("Core #", StringComparison.Ordinal) || name.StartsWith("P-Core #", StringComparison.Ordinal) ||
                        name.StartsWith("E-Core #", StringComparison.Ordinal))
                    { if (!name.Contains("Tj", StringComparison.OrdinalIgnoreCase)) { core = Max(core, v); } }
                }
                else if (sensor.Device == "/mainboard" || Is("/mainboard/") || Is("/lpc/"))
                {
                    if (name is "PCH" or "PCH Temperature" or "PCH Diode" or "PCH Core") { pch = Max(pch, v); }
                    else if (name is "Motherboard" or "System" or "Mainboard" or "System Temperature") { board = Max(board, v); }
                    else if (name is "VRM" or "VR MOS" or "VRM MOS" or "CPU VRM" or "MOS") { vrm = Max(vrm, v); }
                }
                else if (Is("/hdd/") || Is("/ssd/") || Is("/nvme/")) { drive = Max(drive, v); }
                else if (Is("/battery/")) { battery = Max(battery, v); }
            }
        }
        if (core is null && pch is null && board is null && vrm is null && dimm is null && drive is null &&
            acpi is null && battery is null && acerPch is null) { return null; }
        return new(core, pch, board, vrm, dimm, drive, acpi, battery, age, C(acerPch));
    }

    internal sealed record Channel(string Label, string Key, Func<GamingHardwarePoint, double?> Value);
    internal static readonly Channel[] SystemChannels =
    [
        new("Nhân CPU nóng nhất", "core_max", p => p.SystemHeat?.CoreMax),
        new("PCH", "pch", p => p.SystemHeat?.Pch),
        new("PCH · mẫu Acer", "pch_snapshot", p => p.SystemHeat?.AcerPch),
        new("Bo mạch", "board", p => p.SystemHeat?.Board),
        new("VRM", "vrm", p => p.SystemHeat?.Vrm),
        new("RAM · cao nhất", "dimm_max", p => p.SystemHeat?.DimmMax),
        new("Ổ lưu trữ · cao nhất", "drive_max", p => p.SystemHeat?.DriveMax),
        new("Vùng ACPI · cao nhất", "acpi_zone_max", p => p.SystemHeat?.AcpiMax),
        new("Pin", "battery", p => p.SystemHeat?.Battery)
    ];

    internal sealed record GpuChannel(string Label, string Key, Func<GamingGpuHeat, double?> Value);
    internal static readonly GpuChannel[] GpuChannels =
    [
        new("GPU Hotspot", "hotspot", h => h.Hotspot),
        new("VRAM Junction", "vram_junction", h => h.Junction),
        new("Nhiệt bộ nhớ GPU", "gpu_memory", h => h.Memory)
    ];

    internal static string GpuDetails(GamingGpuHeat? heat, bool numeric)
    {
        if (heat is null) { return ""; }
        var items = new List<string>();
        void Add(string name, string key, double? value, string unit)
        {
            if (value is { } v) { items.Add(numeric ? FormattableString.Invariant($"{key}={v:F2}") : $"{name} {v:0.#} {unit}"); }
        }
        foreach (var c in GpuChannels) { Add(c.Label, c.Key + "_C", c.Value(heat), "°C"); }
        Add("Xung VRAM", "memory_MHz", heat.MemoryMhz, "MHz");
        Add("Quạt GPU cao nhất", "fan_max_rpm", heat.FanRpm, "RPM");
        return items.Count == 0 ? "" : (numeric ? "," : " · ") + string.Join(numeric ? "," : " · ", items);
    }

    internal static IEnumerable<string> Facts(GamingHardwarePoint point)
    {
        if (point.GpuIdentityVerified && GpuDetails(point.GpuHeat, false) is { Length: > 0 } gpu) { yield return gpu[3..]; }
        var system = SystemChannels.Where(c => c.Value(point).HasValue).Select(c => $"{c.Label} {c.Value(point):0.#} °C");
        foreach (var row in system.Chunk(3)) { yield return string.Join(" · ", row); }
    }

    // Compare complete frame buckets in the first/last quarter of the selected scope.
    // Suppress the comparison for capture gaps, interruptions and under-sampled windows.
    internal static string Drift(GamingSessionView session, GamingStreamView stream, bool numeric, GamingHardwarePoint? nearest = null)
    {
        if (session.Hardware.Timeline.Count < 8) { return ""; }
        var series = stream.Stream;
        var from = series.AnalysisStartSeconds ?? 0;
        var to = series.AnalysisEndSeconds ?? session.DurationSeconds;
        var width = Math.Min(30, (to - from) / 4);
        if (width < 5 || series.TimelineContinuityUnknown || stream.UnlocatedLoss || session.Trace.HasKnownLoss ||
            session.Trace.LimitReached || series.Timeline.Skip(1).Any(t => t.GapBefore) || series.Timeline.Any(t => t.MaximumMilliseconds >= GamingDiagnosis.InterruptionMs))
        { return ""; }
        (double Fps, GamingHardwarePoint[] Samples)? Slice(double left, double right)
        {
            var frames = series.Timeline.Where(t => t.StartSeconds >= left && t.EndSeconds <= right).ToArray();
            if (frames.Length == 0 || frames.Sum(t => t.EndSeconds - t.StartSeconds) < width * .7 ||
                frames.Zip(frames.Skip(1)).Any(pair => Math.Abs(pair.Second.StartSeconds - pair.First.EndSeconds) > .1)) { return null; }
            var points = session.Hardware.Timeline.Where(p => p.Seconds >= frames[0].StartSeconds && p.Seconds < frames[^1].EndSeconds).ToArray();
            if (points.Length < 4 || points[^1].Seconds - points[0].Seconds < width * .5 ||
                points.Zip(points.Skip(1)).Any(pair => pair.Second.Seconds - pair.First.Seconds > 2.5)) { return null; }
            var ms = frames.Sum(t => t.MeanMilliseconds * t.Intervals);
            return ms > 0 ? (1000 * frames.Sum(t => (double)t.Intervals) / ms, points) : null;
        }
        if (Slice(from, from + width) is not { } a || Slice(to - width, to) is not { } b) { return ""; }
        var signals = new List<string>();
        void Check(string label, string key, Func<GamingHardwarePoint, double?> read)
        {
            if (a.Samples.Count(p => read(p).HasValue) < .7 * a.Samples.Length ||
                b.Samples.Count(p => read(p).HasValue) < .7 * b.Samples.Length ||
                a.Samples.Average(read) is not { } initial || b.Samples.Average(read) is not { } final || final - initial < 5) { return; }
            signals.Add(numeric ? FormattableString.Invariant($"{key}_C={initial:F1}/{final:F1}") : $"{label} {initial:0.#} → {final:0.#} °C");
        }
        Check("CPU", "cpu", p => p.CpuTemperature);
        foreach (var c in SystemChannels) { Check(c.Label, c.Key, c.Value); }
        if (a.Samples.Concat(b.Samples).Where(p => p.GpuIdentityVerified).Select(p => p.GpuAdapterKey).Distinct().ToArray() is [not null])
        {
            Check("GPU", "gpu", p => p.GpuIdentityVerified ? p.GpuTemperature : null);
            foreach (var c in GpuChannels)
            { Check(c.Label, c.Key, p => p.GpuIdentityVerified && p.GpuHeat is { } h ? c.Value(h) : null); }
        }
        foreach (var (d, i) in (nearest?.SeparateAdapters ?? []).Concat(Devices(session.Hardware.Timeline)).DistinctBy(a => a.Key).Take(8).Select((v, i) => (v, i)))
        {
            GamingAdapterSample? Device(GamingHardwarePoint p) => p.SeparateAdapters?.FirstOrDefault(a => a.Key == d.Key);
            var key = $"unattributed_{i+1}_";
            Check(d.Name, key + "gpu", p => Device(p)?.Temperature);
            foreach (var c in GpuChannels)
            { Check(d.Name + " · " + c.Label, key + c.Key, p => Device(p)?.Heat is { } h ? c.Value(h) : null); }
        }
        if (signals.Count == 0) { return ""; }
        var values = string.Join(" · ", signals);
        if (numeric) { return FormattableString.Invariant($"early_late_window_s={width:F1} fps={a.Fps:F2}/{b.Fps:F2} warming_only={values} "); }
        var advice = b.Fps < .9 * a.Fps
            ? "FPS giảm cùng lúc máy nóng lên. Chơi lại đúng cảnh khi máy nguội và khi đã nóng, kiểm tra khe gió và đối chiếu xung ở cùng tải. Đổi cảnh cũng có thể làm FPS giảm."
            : "Trong hai khoảng này FPS không giảm quá 10%. Xem thêm các mốc khựng riêng lẻ.";
        return $"Đầu → cuối khoảng đo (mỗi đoạn {width:0.#} s)  ·  {a.Fps:0.#} → {b.Fps:0.#} FPS\n{values}\n{advice}\n\n";
    }

    private static IEnumerable<GamingAdapterSample> Devices(IReadOnlyList<GamingHardwarePoint> points) =>
        points.SelectMany(p => p.SeparateAdapters ?? []).DistinctBy(a => a.Key).Take(8);

    // Observed span near the session peak, not time above an invented hardware limit.
    internal static string Summary(IReadOnlyList<GamingHardwarePoint> points, bool numeric, GamingHardwarePoint? nearest = null)
    {
        if (points.Count == 0) { return ""; }
        var lines = new List<string>();
        void Add(string name, string key, Func<GamingHardwarePoint, double?> read)
        {
            var max = points.Max(read);
            if (max is null) { return; }
            double sum = 0, peakAt = -1, span = 0, longest = 0;
            double? last = null;
            int n = 0;
            foreach (var p in points)
            {
                if (read(p) is not { } v) { last = null; continue; }
                n++;
                sum += v;
                if (v == max && peakAt < 0) { peakAt = p.Seconds; }
                if (v < max - 3) { last = null; continue; }
                span = last is { } t && p.Seconds - t is > 0 and <= 2.5 ? span + p.Seconds - t : 0;
                longest = Math.Max(longest, span);
                last = p.Seconds;
            }
            lines.Add(numeric ? FormattableString.Invariant($"{key}_C[n={n},mean={sum/n:F2},max={max:F2},at_s={peakAt:F2},near_peak_span_s={longest:F2}]")
                : n == 1 ? $"{name}  ·  {max:0.#} °C tại {peakAt:0.#} s (1 mẫu)"
                : $"{name}  ·  TB {sum/n:0.#} °C  ·  đỉnh {max:0.#} °C tại {peakAt:0.#} s  ·  {n} mẫu" +
                    (longest >= 3 ? $"  ·  gần đỉnh {longest:0.#} s" : ""));
        }
        Add("CPU tổng · package/die", "cpu", p => p.CpuTemperature);
        foreach (var c in SystemChannels) { Add(c.Label, c.Key, c.Value); }
        if (points.Any(p => p.SeparateAdapters is { Length: > 0 }))
        {
            var devices = (nearest?.SeparateAdapters ?? []).Concat(Devices(points)).DistinctBy(a => a.Key).Take(8);
            var i = 0;
            foreach (var d in devices)
            {
                GamingAdapterSample? Device(GamingHardwarePoint p) => p.SeparateAdapters?.FirstOrDefault(a => a.Key == d.Key);
                var key = $"unattributed_{++i}_";
                Add(d.Name + " · nhân", key + "gpu", p => Device(p)?.Temperature);
                foreach (var c in GpuChannels)
                { Add(d.Name + " · " + c.Label, key + c.Key, p => Device(p)?.Heat is { } h ? c.Value(h) : null); }
            }
        }
        else if (points.Where(p => p.GpuIdentityVerified).Select(p => p.GpuAdapterKey).Distinct().Take(2).ToArray() is [not null])
        {
            Add("Nhân GPU", "gpu", p => p.GpuIdentityVerified ? p.GpuTemperature : null);
            foreach (var c in GpuChannels)
            { Add(c.Label, c.Key, p => p.GpuIdentityVerified && p.GpuHeat is { } h ? c.Value(h) : null); }
        }
        if (lines.Count == 0) { return ""; }
        return numeric ? "thermal_scope " + string.Join(" ", lines) :
            string.Join("\n", lines) + "\nGần đỉnh = chuỗi mẫu cách đỉnh tối đa 3 °C. Đây là đỉnh quan sát được trong khoảng đang xem, không phải giới hạn nhiệt của thiết bị.";
    }

    internal static string Window(GamingHardwarePoint[] points)
    {
        var data = new List<string>();
        foreach (var c in SystemChannels)
        { if (points.Average(c.Value) is { } v) { data.Add(FormattableString.Invariant($"{c.Key}_C={v:F2}")); } }
        if (points.Where(p => p.GpuIdentityVerified).Select(p => p.GpuAdapterKey).Distinct().Take(2).ToArray() is [not null])
        {
            double? Mean(Func<GamingGpuHeat, double?> f) =>
                points.Average(p => p.GpuIdentityVerified && p.GpuHeat is { } h ? f(h) : null);
            foreach (var c in GpuChannels)
            { if (Mean(c.Value) is { } v) { data.Add(FormattableString.Invariant($"{c.Key}_C={v:F2}")); } }
            if (Mean(h => h.MemoryMhz) is { } mhz) { data.Add(FormattableString.Invariant($"memory_MHz={mhz:F2}")); }
            if (Mean(h => h.FanRpm) is { } rpm) { data.Add(FormattableString.Invariant($"fan_max_rpm={rpm:F2}")); }
        }
        return data.Count == 0 ? "" : "," + string.Join(",", data);
    }
}

internal struct GamingHeatCursor
{
    internal long Portable, Acer, Intel, Spd;
}

public sealed partial class MainViewModel
{
    private long _gamingAcerReceived, _gamingSpdReceived;

    internal GamingSystemHeat? ReadGamingHeat(HistoryFrame frame, long start, ref GamingHeatCursor cursor)
    {
        if (_time.TimestampFrequency != Stopwatch.Frequency) { return null; }
        bool Fresh(long qpc, ref long previous)
        {
            if (qpc <= previous || qpc < start || qpc > frame.CaptureCompleted ||
                Stopwatch.GetElapsedTime(qpc, frame.CaptureCompleted).TotalSeconds > 1.5) { return false; }
            previous = qpc;
            return true;
        }

        var portable = PortableSensors is { } sensors && Fresh(sensors.SourceQpc, ref cursor.Portable) ? sensors : null;
        var core = IntelCpu is { ReceivedAtQpc: { } received } intel && Fresh(received, ref cursor.Intel)
            ? intel.Cores.Max(c => c.C) : null;
        var spd = Fresh(_gamingSpdReceived, ref cursor.Spd) ? _spdTemperatures.Max(s => (double?)s.Celsius) : null;
        // This is a one-shot result. Never replay it as a PCH series on later frames.
        var pch = _acerSensors is { PchStatus: "Measured" } acer && Fresh(_gamingAcerReceived, ref cursor.Acer) &&
            (_time.GetUtcNow() - acer.Captured).TotalSeconds is >= 0 and <= 1.5 ? acer.PchTemperature : null;
        return GamingThermals.Read(frame, portable, pch, core, spd);
    }
}

using System.Diagnostics;
using System.IO;
using Nexalyt.Contracts;

namespace Nexalyt.Desktop;

// Saved evidence is relative to the capture. No PIDs, wall clock, raw IRPs or titles.
internal sealed record GameActivity(StallSource Kind, double Start, double End, string? Name, int Bytes, bool Game, string? Services, bool Shared);
internal sealed record GameFocus(double Seconds, bool Foreground);
internal sealed record GameTask(double Seconds, bool Started, string Name);
internal sealed record GamingEvidence(double Until, GameActivity[] Activities, GameFocus[] Focus, GameTask[] Tasks,
    bool TaskRead, bool Partial, string Stop)
{
    internal static bool Comparable(GamingSessionView a, GamingSessionView b) =>
        a.Investigation is null && b.Investigation is null ||
        a.Investigation is { Until: > 0 } ta && b.Investigation is { Until: > 0 } tb &&
        ta.Until + .5 >= a.DurationSeconds && tb.Until + .5 >= b.DurationSeconds;

    internal static readonly GamingEvidence Unavailable = new(0, [], [], [], false, true, "Unavailable");
    internal void Validate(double duration)
    {
        bool Inside(double value) => double.IsFinite(value) && value >= 0 && value <= Until;
        if (!double.IsFinite(Until) || Until < 0 || Until > duration + .001 || Until > LatencyProtocol.MaximumElapsedSeconds ||
            Stop is not ("Cancelled" or "DurationElapsed" or "EventLimit" or "ResourceLimit" or "Unavailable") ||
            (Stop == "Unavailable") != (Until == 0) ||
            Activities is null || Activities.Length > StallTrace.Capacity || Focus is null || Focus.Length > 2401 ||
            Tasks is null || Tasks.Length > 96 || !TaskRead && Tasks.Length > 0 ||
            Activities.Any(a => a is null || !Enum.IsDefined(a.Kind) || !Inside(a.Start) || !Inside(a.End) ||
                a.Start >= a.End || a.End - a.Start > 35.001 || a.Bytes < 0 || a.Name is not null && !LatencyProtocol.SafeName(a.Name) ||
                a.Services is { } names && (names.Length is 0 or > 400 || names.Any(c => char.IsControl(c) || c is '/' or '\\' or ':')) ||
                a.Shared && a.Services is null || a.Kind is StallSource.Dpc or StallSource.Isr && (a.Game || a.Services is not null)) ||
            Focus.Any(p => p is null || !Inside(p.Seconds)) || Tasks.Any(t => t is null || !Inside(t.Seconds) || !LatencyProtocol.SafeName(t.Name)))
        { throw new InvalidDataException("Bằng chứng truy vết không hợp lệ."); }
    }
}

internal sealed record GamingFinding(string Summary, string Detail, string Advice, string Projection)
{
    internal static GamingFinding At(GamingSessionView session, double start, double end, double lower, double upper, IReadOnlyList<GamingSpike>? checkpoints = null)
    {
        var lines = new List<string>();
        var data = new List<string>();
        var local = new List<string>();
        var advice = "";
        var summary = "";
        var trace = session.Investigation;
        var covered = trace is not null && trace.Until >= end && start >= lower && end <= upper;
        if (session.CaptureStart is { } origin)
        {
            var windows = session.Processes.Where(p => p.Seconds >= start && p.Seconds <= end + 5)
                .SelectMany(p => p.EvidenceRows).Where(r => r.CpuSampleCount == r.ProcessCount && r.CpuPercent.HasValue &&
                    r.CpuWindowStartQpc is { } a && r.CpuWindowEndQpc is { } b && a < b &&
                    Stopwatch.GetElapsedTime(origin, a).TotalSeconds < end && Stopwatch.GetElapsedTime(origin, b).TotalSeconds > start)
                .OrderByDescending(r => r.CpuPercent).ToArray();
            foreach (var row in windows.DistinctBy(r => (r.Name, r.IsGameTarget)).Take(4))
            {
                var a = Stopwatch.GetElapsedTime(origin, row.CpuWindowStartQpc!.Value).TotalSeconds;
                var b = Stopwatch.GetElapsedTime(origin, row.CpuWindowEndQpc!.Value).TotalSeconds;
                local.Add($"{row.DisplayName} · CPU {row.CpuPercent:0.##}% TB trong {a:0.##}–{b:0.##} s");
            }
        }
        if (covered && trace is not null)
        {
            var focus = trace.Focus.Where(p => p.Seconds >= start && p.Seconds < end).ToArray();
            if (focus.Length == 0 && trace.Focus.LastOrDefault(p => p.Seconds < start && p.Seconds >= lower) is { } before &&
                trace.Focus.FirstOrDefault(p => p.Seconds >= end && p.Seconds < upper) is { } after &&
                after.Seconds - before.Seconds <= .25 && before.Foreground != after.Foreground)
            {
                lines.Add($"Cửa sổ trước đổi trạng thái giữa {before.Seconds:0.###} và {after.Seconds:0.###} s. Chưa xác định trong khung.");
                data.Add("foreground_change_brackets_frame_timing_unknown=true");
            }
            var away = focus.Count(p => !p.Foreground);
            data.Add($"foreground_samples={focus.Length},game_not_foreground={away}");
            if (away > 0)
            {
                summary = $"Game không ở cửa sổ trước tại {focus.First(p => !p.Foreground).Seconds:0.##} s.";
                advice = "Tách đoạn chuyển cửa sổ và so lại phần chơi liên tục. Đây là trạng thái cửa sổ, chưa xác định thao tác Alt+Tab.";
            }
            var peaks = trace.Activities.Where(a => a.Start >= lower && a.End <= upper && a.Start < end && a.End > start)
                .OrderByDescending(a => Math.Min(end, a.End) - Math.Max(start, a.Start)).ToArray();
            foreach (var p in peaks.DistinctBy(a => a.Kind))
            {
                var ms = (p.End - p.Start) * 1000;
                var overlap = (Math.Min(end, p.End) - Math.Max(start, p.Start)) * 1000;
                var label = p.Kind switch
                {
                    StallSource.Read => "Đọc đĩa", StallSource.Write => "Ghi đĩa", StallSource.Dpc => "DPC",
                    StallSource.Isr => "ISR", _ => "Hard page fault",
                };
                var owner = p.Name ?? "chưa rõ nguồn";
                var service = p.Services is null ? "" : $" · {(p.Shared ? "chung tiến trình" : "dịch vụ cùng PID")} {p.Services}";
                var size = p.Kind is StallSource.Read or StallSource.Write ? $" · {p.Bytes / 1024d:0.#} KiB" : "";
                lines.Add($"{p.Start:0.000}–{p.End:0.000} s · {label} · {owner}{size} · {ms:0.###} ms, giao {overlap:0.###} ms{service}");
                // A peak spanning several frames is still a single occurrence.
                if (p.Name is not null && checkpoints is not null)
                {
                    var other = trace.Activities.Where(a => a.Kind == p.Kind && a.Game == p.Game &&
                        string.Equals(a.Name, p.Name, StringComparison.OrdinalIgnoreCase) &&
                        a.Start >= lower && a.End <= upper && (a.End <= start || a.Start >= end) &&
                        checkpoints.Any(c => c.StartSeconds < a.End && c.EndSeconds > a.Start && c.EndSeconds <= trace.Until)).ToArray();
                    if (other.Length > 0)
                    {
                        var strongest = other.MaxBy(a => a.End - a.Start)!;
                        lines.Add($"Cùng tên và loại tại {strongest.Start:0.###} s · thêm {other.Length} đỉnh giao khung khựng khác.");
                        data.Add(FormattableString.Invariant($"same_label_{p.Kind}_other_peaks_overlapping_retained_spikes={other.Length},another_s={strongest.Start:F3}"));
                    }
                }
                var role = p.Kind is StallSource.Dpc or StallSource.Isr ? "kernel" : p.Game ? "game" : p.Name is null ? "unknown" : "other";
                data.Add(FormattableString.Invariant($"kind={p.Kind},from_s={p.Start:F6},to_s={p.End:F6},overlap_ms={overlap:F3},bytes={p.Bytes},role={role},mapped={p.Name is not null},service_host={p.Services is not null},shared={p.Shared}"));
                if (summary.Length > 0 || overlap < Math.Min(1, (end - start) * 50)) { continue; }
                summary = $"{label} · {owner} trùng {overlap:0.###} ms với mốc này.";
                advice = p.Kind switch
                {
                    StallSource.Dpc or StallSource.Isr => "So các mốc khác xem cùng module có lặp lại với thời gian đáng kể. Chỉ tên module chưa đủ để đổi driver.",
                    StallSource.HardFault => "Đối chiếu lượng RAM còn trống và các lần đọc đĩa. Hard page fault có thể là nạp tệp vào bộ nhớ, chưa chứng minh thiếu RAM.",
                    _ when p.Game => "So lượt đi qua cùng cảnh lần hai để kiểm tra tác động bộ nhớ đệm. I/O của game chưa chứng minh luồng dựng hình phải chờ.",
                    _ => "So cùng cảnh khi tác vụ nền đã kết thúc. Không tắt dịch vụ chỉ vì trùng thời điểm.",
                };
            }
            if (session.ClockUncertaintySeconds is { } error)
            {
                var near = trace.Tasks.Where(t => t.Seconds >= Math.Max(lower, start - error) && t.Seconds < Math.Min(upper, end + error)).ToArray();
                foreach (var task in near.Take(3))
                { lines.Add($"{task.Seconds:0.##} s ± {error:0.##} s · {(task.Started ? "Bắt đầu" : "Kết thúc")} · {task.Name}"); }
                if (trace.TaskRead) { data.Add(FormattableString.Invariant($"nearby_task_starts={near.Count(t => t.Started)},task_ends={near.Count(t => !t.Started)},uncertainty_s={error:F2}")); }
            }
            if (!trace.TaskRead) { lines.Add("Không có mốc tác vụ đã đọc trong phiên."); }
            lines.Add("Đỉnh giữ lại theo từng nguồn · DPC/ISR từ 0,1 ms, I/O và lỗi trang từ 1 ms. Trùng thời gian chưa xác nhận nguyên nhân.");
            data.Add($"retained_peaks_only=true,partial={trace.Partial}");
        }
        else if (trace is not null)
        {
            lines.Add(trace.Until > 0 ? $"Truy vết chỉ đến {trace.Until:0.##} s · {trace.Stop}" : "Truy vết không khả dụng trong phiên này.");
        }
        if (trace is null) { lines.Add("Phiên không bật truy vết. Để thu thêm, chọn Thời lượng → Truy vết lượt tới trước khi đo."); }
        if (local.Count > 0) { lines.Add("Mẫu CPU giao mốc · trung bình cả cửa sổ"); lines.AddRange(local); }
        return new(summary, string.Join("\n", lines), advice,
            $"trace_covered={covered}; " + string.Join(" | ", data) + ". Retained peaks only. Overlap is not causation. No service-level attribution, window title, per-thread wait or file path.");
    }
}

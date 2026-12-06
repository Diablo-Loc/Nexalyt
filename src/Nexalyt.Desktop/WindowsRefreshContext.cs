using System.Globalization;
using Nexalyt.Domain;

namespace Nexalyt.Desktop;

// Frozen copies of already collected observations. This path starts no collector.
internal sealed record WindowsRefreshContext(DateTimeOffset At, IReadOnlyList<Measurement> Samples,
    IReadOnlyList<DiagnosticFinding> Findings)
{
    internal static WindowsRefreshContext Capture(IReadOnlyList<MetricCard> cards, DiagnosticEventBatch? events, DateTimeOffset now)
    {
        var eligible = cards.Where(card => card.Quality == MeasurementQuality.Measured && card.Observation is { } observation &&
            observation.Measurement.TimestampUtc <= now && now - observation.Measurement.TimestampUtc <= TimeSpan.FromSeconds(15))
            .Where(card =>
            {
                var sample = card.Observation!.Measurement;
                return sample.Value is { } value && double.IsFinite(value) &&
                    (sample.MetricId is "cpu.utilization" or "memory.physical.used.percent" && sample.Unit == "%" && value is >= 0 and <= 100 ||
                     sample.MetricId is "storage.volume.capacity" or "storage.volume.available" && sample.Unit == "GiB" && value >= 0);
            }).DistinctBy(card => card.Capability.MetricId).Take(4).ToArray();
        return new(now, eligible.Select(card => card.Observation!.Measurement).ToArray(),
            DiagnosticsAnalysis.System(eligible, events, now).Where(finding => finding.Rule != "SYS-EVIDENCE").Take(4).ToArray());
    }

    internal static string Describe(WindowsRefreshContext? before, WindowsRefreshContext? after, bool english = false)
    {
        if (before is null && after is null) { return ""; }
        string T(string vi, string en) => english ? en : vi;
        string Snapshot(WindowsRefreshContext? context, string title)
        {
            if (context is null) { return title + "\n" + T("Chưa có bối cảnh.", "Context unavailable."); }
            string Reading(string id)
            {
                var sample = context.Samples.FirstOrDefault(item => item.MetricId == id);
                return sample is null ? T("Chưa có mẫu Live hợp lệ", "No valid Live sample") :
                    FormattableString.Invariant($"{sample.Value:0.##} {sample.Unit} · {sample.TimestampUtc:HH:mm:ss} UTC");
            }
            var rows = new[] { title + " · " + context.At.ToString("HH:mm:ss 'UTC'", CultureInfo.InvariantCulture),
                "CPU · " + Reading("cpu.utilization"), "RAM · " + Reading("memory.physical.used.percent"),
                T("Ổ được giám sát còn trống · ", "Monitored volume free space · ") + Reading("storage.volume.available") };
            var findings = context.Findings.Select(finding => string.Join("\n", UiText.Translate(finding.Title),
                UiText.Translate(finding.Evidence), UiText.Translate(finding.FirstStep), UiText.Translate(finding.Missing)));
            return string.Join("\n", rows) + (context.Findings.Count > 0 ? "\n\n" + string.Join("\n\n", findings) :
                "\n" + T("Chưa có dấu hiệu từ các nguồn đang có. Phạm vi dữ liệu có thể còn thiếu.",
                    "No finding from the available sources. Coverage may be incomplete."));
        }
        return T("Bối cảnh tại thời điểm chạy", "Context around this run") + "\n\n" +
            Snapshot(before, T("Trước lượt kiểm tra", "Before this run")) + "\n\n" +
            Snapshot(after, T("Sau lượt kiểm tra", "After this run")) + "\n\n" +
            T("Chênh lệch giữa hai thời điểm chỉ để tham khảo. Tải ngay sau sửa có thể do chính DISM/SFC. Cần thử lại cùng thao tác để xác nhận độ mượt. Bối cảnh này chỉ giữ trong phiên app.",
                "Readings from different moments are context only. DISM/SFC itself may account for load immediately afterwards. Repeat the same task to assess responsiveness. This context lasts for this app session.");
    }
}

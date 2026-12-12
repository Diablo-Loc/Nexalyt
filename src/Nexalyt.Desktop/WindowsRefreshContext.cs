using System.Globalization;
using Nexalyt.Domain;

namespace Nexalyt.Desktop;

// Frozen copies of already collected observations. This path starts no collector.
internal sealed record WindowsRefreshContext(DateTimeOffset At, IReadOnlyList<Measurement> Samples,
    IReadOnlyList<DiagnosticFinding> Findings)
{
    internal static string Conclusion(WindowsRefreshContext? after, bool english)
    {
        string T(string vi, string en) => english ? en : vi;
        if (after is null || after.Samples.Count == 0 && after.Findings.Count == 0)
        { return T("Chưa có đủ số đo mới để đánh giá nguyên nhân gây chậm. Nếu vẫn gặp lỗi, mở Chẩn đoán.", "Fresh readings are insufficient to assess slowness. Open Diagnostics if the problem persists."); }
        var actions = new List<string>();
        foreach (var finding in after.Findings)
        {
            actions.Add(finding.Rule switch
            {
                "SYS-SPACE-01" => T("Ổ được giám sát còn ít chỗ trống. Vào Dọn dẹp, quét và xem trước các mục có thể xóa.", "The monitored volume has little free space. Open Cleanup, scan and preview removable items."),
                "SYS-CPU-01" => T("CPU có tải cao tại mẫu sau chạy; DISM/SFC có thể còn tạo tải. Chờ ổn định rồi thử lại cùng thao tác và đối chiếu Chẩn đoán.", "CPU load was high in the post-run sample; DISM/SFC may still account for load. Let it settle, repeat the same task and review Diagnostics."),
                "SYS-RAM-01" => T("RAM đang dùng nhiều tại mẫu sau chạy. Lưu công việc và xem ứng dụng dùng RAM trong Tổng quan; chưa kết luận cần đổi mục khởi động.", "RAM use was high in the post-run sample. Save your work and inspect apps in Overview; startup changes are not established as necessary."),
                _ => T("Có dấu hiệu trong nhật ký đã thu. Mở Chẩn đoán để đối chiếu trước khi xử lý tiếp.", "The collected logs contain a finding. Review Diagnostics before taking further action.")
            });
        }
        return actions.Count == 0 ? T("Số đo hiện có chưa cho thấy áp lực CPU, RAM hoặc dung lượng theo các quy tắc đang hỗ trợ. Nếu vẫn chậm, mở Chẩn đoán; kết quả toàn vẹn Windows không chứng minh mọi nguyên nhân gây chậm đã hết.",
            "Available readings show no CPU, RAM or free-space pressure under the supported rules. If the PC is still slow, open Diagnostics; Windows integrity does not establish that every cause of slowness is resolved.") : string.Join("\n\n", actions.Distinct());
    }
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
            Conclusion(after, english) + "\n\n" +
            Snapshot(before, T("Trước lượt kiểm tra", "Before this run")) + "\n\n" +
            Snapshot(after, T("Sau lượt kiểm tra", "After this run")) + "\n\n" +
            T("Chênh lệch giữa hai thời điểm chỉ để tham khảo. Tải ngay sau sửa có thể do chính DISM/SFC. Cần thử lại cùng thao tác để xác nhận độ mượt. Bối cảnh này chỉ giữ trong phiên app.",
                "Readings from different moments are context only. DISM/SFC itself may account for load immediately afterwards. Repeat the same task to assess responsiveness. This context lasts for this app session.");
    }
}

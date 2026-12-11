using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Nexalyt.Contracts;
namespace Nexalyt.Desktop;

internal sealed record DiagnosticReference(string Tool, double? DurationSeconds, double HighestDpcUs, double HighestIsrUs, string Definition, bool ClockWarning);
internal static class DiagnosticReferences
{
    internal static DiagnosticReference LatencyMon(string text)
    {
        if (text.Length > 256 * 1024 || !text.Contains("LatencyMon has been analyzing", StringComparison.Ordinal)) { throw new InvalidDataException("Không phải báo cáo LatencyMon được hỗ trợ."); }
        double Number(string label)
        {
            var match = Regex.Match(text, Regex.Escape(label) + @"\s*:\s*([0-9]+(?:\.[0-9]+)?)", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number) || number is < 0 or > 35_000_000) { throw new InvalidDataException("Thiếu hoặc sai đơn vị số đo tham chiếu."); }
            return number;
        }
        text = text.Replace("μs", "µs", StringComparison.Ordinal);
        var duration = Regex.Match(text, @"analyzing your system for\s+(\d{1,3}):(\d{2}):(\d{2})", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        if (duration.Success && (int.Parse(duration.Groups[2].Value, CultureInfo.InvariantCulture) > 59 || int.Parse(duration.Groups[3].Value, CultureInfo.InvariantCulture) > 59)) { throw new InvalidDataException("Thời lượng tham chiếu không hợp lệ."); }
        double? seconds = duration.Success ? int.Parse(duration.Groups[1].Value, CultureInfo.InvariantCulture) * 3600 + int.Parse(duration.Groups[2].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(duration.Groups[3].Value, CultureInfo.InvariantCulture) : null;
        return new("LatencyMon", seconds, Number("Highest DPC routine execution time (µs)"), Number("Highest ISR routine execution time (µs)"),
            "Cực đại thực thi routine do LatencyMon báo; không phải interrupt-to-DPC/interrupt-to-process. Phạm vi MSI và cách chuẩn hóa xung phải đối chiếu riêng.", text.Contains("Reported CPU speed (WMI)", StringComparison.Ordinal));
    }
    internal static DiagnosticReference Wpa(string text)
    {
        if (text.Length > 256 * 1024) { throw new InvalidDataException("WPA CSV vượt giới hạn."); }
        // Explicit inclusive MAX only. Never compare exclusive duration or SUM
        // to Nexalyt's inclusive single-routine maximum.
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries); if (lines.Length is < 2 or > 10000) { throw new InvalidDataException("WPA CSV không hợp lệ."); }
        var header = Csv(lines[0]); if (header.Distinct(StringComparer.Ordinal).Count() != header.Length) { throw new InvalidDataException("WPA CSV có cột trùng."); } var kind = Array.FindIndex(header, h => h is "DPC/ISR" or "Type");
        var peak = Array.FindIndex(header, h => h is "Max of Inclusive Duration (ms)" or "Max Inclusive Duration (ms)");
        if (kind < 0 || peak < 0) { throw new InvalidDataException("Xuất WPA DPC/ISR với cột Type (DPC/ISR) và Max of Inclusive Duration (ms). Không dùng Exclusive/Sum Duration."); }
        double dpc = 0, isr = 0; var foundDpc = false; var foundIsr = false;
        foreach (var line in lines.Skip(1))
        {
            var row = Csv(line); if (row.Length != header.Length) { throw new InvalidDataException("WPA CSV lệch cột."); }
            if (row[kind] is not ("DPC" or "ISR" or "Interrupt")) { continue; }
            if (!double.TryParse(row[peak], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value) || value is < 0 or > 35000) { throw new InvalidDataException("WPA duration không hợp lệ."); }
            if (row[kind] == "DPC") { dpc = Math.Max(dpc, value * 1000); foundDpc = true; } else { isr = Math.Max(isr, value * 1000); foundIsr = true; }
        }
        if (!foundDpc || !foundIsr) { throw new InvalidDataException("WPA export cần cả DPC và ISR để đối chiếu."); }
        return new("Microsoft WPA", null, dpc, isr, "MAX Inclusive Duration · milliseconds đổi sang microseconds đúng1000×. Khoảng lọc và cùng trace chưa được xác nhận.", false);
    }
    private static string[] Csv(string line)
    {
        var result = new List<string>(); var cell = new System.Text.StringBuilder(); var quoted = false;
        for (var i = 0; i < line.TrimEnd('\r').Length; i++)
        {
            var c = line[i];
            if (c == '"') { if (quoted && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; } else { quoted = !quoted; } }
            else if (c == ',' && !quoted) { result.Add(cell.ToString().Trim()); cell.Clear(); } else { cell.Append(c); }
        }
        if (quoted) { throw new InvalidDataException("WPA CSV chưa đóng dấu nháy."); } result.Add(cell.ToString().Trim()); return result.ToArray();
    }
    internal static DiagnosticCheck Compare(DiagnosticReference reference, LatencyReport report)
    {
        LatencyProtocol.Validate(report, report.Nonce);
        return new("Đối chiếu", reference.Tool, "Partial",
            $"Nexalyt DPC {report.HighestDpcUs:N2} / ISR {report.HighestIsrUs:N2} µs; {reference.Tool} {reference.HighestDpcUs:N2} / {reference.HighestIsrUs:N2} µs. " +
            $"Thời lượng Nexalyt {report.DurationSeconds:N1}s / tham chiếu {(reference.DurationSeconds is { } duration ? duration.ToString("N1", CultureInfo.CurrentCulture) + "s" : "không có trong CSV")}. " + reference.Definition +
            (reference.ClockWarning ? " Báo cáo có xung WMI/registry: cần đọc lưu ý của công cụ, không tự chỉnh BIOS để khớp số." : ""),
            "Báo cáo nhập, chưa xác nhận cùng cửa sổ/trace; không tự đánh dấu hiệu chuẩn đạt",
            "Dùng cùng khoảng thời gian, cùng CPU và định nghĩa inclusive; tách ISR50/67. Giữ cả số đo gốc và sai khác, không scale hoặc bỏ nhóm sự kiện.",
            "Đối chiếu cùng ETL trong WPA khi có bản ghi được đồng ý; theo dõi overhead của công cụ tham chiếu. Max aggregate khác nhau chưa đủ chỉ ra lỗi engine.", DateTimeOffset.UtcNow, reference.Tool + " · supplied reference/v1");
    }
    internal static async Task<DiagnosticCheck> OpenAsync(string path, LatencyReport report, CancellationToken token)
    {
        if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) { throw new IOException("ReferenceRedirected"); }
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        if (stream.Length is < 2 or > 256 * 1024) { throw new InvalidDataException("ReferenceSizeLimit"); }
        var bytes = new byte[(int)stream.Length]; await stream.ReadExactlyAsync(bytes, token); var text = System.Text.Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
        return Compare(path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? Wpa(text) : LatencyMon(text), report);
    }
}

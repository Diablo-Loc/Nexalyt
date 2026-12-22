using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Nexalyt.Desktop;

internal enum RepositoryIssue { None, Busy, Restart, Status, Cancelled, TimedOut, Unavailable, Access, Interrupted }
internal sealed record RepositoryReport(int? ExitCode)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public RepositoryIssue Issue { get; init; }
    internal string Summary => Issue switch
    {
        RepositoryIssue.Busy => WindowsRefreshViewModel.Text("WMI · tạm hoãn vì Windows đang cài đặt", "WMI · deferred during installation"),
        RepositoryIssue.Restart => WindowsRefreshViewModel.Text("WMI · chờ khởi động lại", "WMI · waiting for restart"),
        RepositoryIssue.Status => WindowsRefreshViewModel.Text("WMI · không đọc được trạng thái bảo trì", "WMI · servicing status unavailable"),
        RepositoryIssue.Cancelled => WindowsRefreshViewModel.Text("WMI · đã hủy", "WMI · cancelled"),
        RepositoryIssue.TimedOut => WindowsRefreshViewModel.Text("WMI · quá 45 giây, chưa có kết quả", "WMI · no result after 45 seconds"),
        RepositoryIssue.Access => WindowsRefreshViewModel.Text("WMI · Windows từ chối quyền truy cập", "WMI · access denied"),
        RepositoryIssue.Interrupted => WindowsRefreshViewModel.Text("WMI · mất kết nối", "WMI · disconnected"),
        RepositoryIssue.Unavailable => WindowsRefreshViewModel.Text("WMI · không thể chạy winmgmt.exe", "WMI · could not run winmgmt.exe"),
        _ => RefreshEvidence.Repository(ExitCode)
    };
    internal bool Inconsistent => ExitCode is 1358 or unchecked((int)0x8007054E);
}

// Local evidence only. Never put account names, addresses or raw event/log lines in a receipt.
internal static class RefreshEvidence
{
    private static string L(string vi, string en) => WindowsRefreshViewModel.Text(vi, en);
    internal static bool RestartRequired(int exit, string message)
    {
        if (exit is 3010 or 1641) { return true; }
        var positive = message.Replace("no restart is required", "", StringComparison.OrdinalIgnoreCase)
            .Replace("no reboot is required", "", StringComparison.OrdinalIgnoreCase)
            .Replace("no system restart is required", "", StringComparison.OrdinalIgnoreCase)
            .Replace("no system reboot is required", "", StringComparison.OrdinalIgnoreCase)
            .Replace("no system repair pending", "", StringComparison.OrdinalIgnoreCase)
            .Replace("no repair pending", "", StringComparison.OrdinalIgnoreCase)
            .Replace("không cần khởi động lại", "", StringComparison.OrdinalIgnoreCase);
        return positive.Contains("restart is required", StringComparison.OrdinalIgnoreCase) ||
            positive.Contains("reboot is required", StringComparison.OrdinalIgnoreCase) ||
            positive.Contains("repair pending", StringComparison.OrdinalIgnoreCase) ||
            positive.Contains("restart your computer to complete the repair", StringComparison.OrdinalIgnoreCase) ||
            positive.Contains("cần khởi động lại", StringComparison.OrdinalIgnoreCase);
    }

    internal static RepairEvidence? LocalizedSfc(string output)
    {
        // Match a specific whole verdict, not a word such as "repaired". Unknown locales fail closed.
        bool Has(string value) => output.Contains(value, StringComparison.OrdinalIgnoreCase);
        var healthy = Has("Windows-Ressourcenschutz hat keine Integritätsverletzungen gefunden") ||
            Has("Protección de recursos de Windows no encontró ninguna infracción de integridad") ||
            Has("Windows リソース保護は、整合性違反を検出しませんでした") ||
            Has("La protection des ressources Windows n’a trouvé aucune violation d’intégrité") ||
            Has("La protection des ressources Windows n'a trouvé aucune violation d'intégrité") ||
            Has("Windows 资源保护未找到任何完整性冲突");
        var violations = Has("Windows-Ressourcenschutz hat Integritätsverletzungen gefunden") ||
            Has("Windows-Ressourcenschutz hat beschädigte Dateien gefunden und konnte einige der Dateien nicht reparieren") ||
            Has("Protección de recursos de Windows encontró infracciones de integridad") ||
            Has("Protección de recursos de Windows encontró archivos dañados pero no pudo corregir algunos de ellos") ||
            Has("Windows リソース保護は、破損したファイルを検出しましたが、その一部を修正できませんでした");
        var reported = Has("Windows-Ressourcenschutz hat beschädigte Dateien gefunden und erfolgreich repariert") ||
            Has("Protección de recursos de Windows encontró archivos dañados y los reparó correctamente") ||
            Has("Windows リソース保護は、破損したファイルを検出し、正常に修復しました");
        if (healthy && (violations || reported) || violations && reported) { return RepairEvidence.Unknown; }
        return healthy ? RepairEvidence.Healthy : violations ? RepairEvidence.Violations : reported ? RepairEvidence.RepairReported : null;
    }

    internal static string Explain(string code) => code.ToUpperInvariant() switch
    {
        "0X800F081F" => L("Thiếu nguồn sửa. Chọn install.wim đúng bản Windows.", "Missing source. Choose a matching install.wim."),
        "0X800F0831" or "0X80073712" => L("Kiểm tra gói thành phần trong CBS và nguồn DISM.", "Review CBS package errors and the DISM source."),
        "0X80070070" => L("Giải phóng dung lượng ổ Windows rồi thử lại.", "Free space on the Windows volume and retry."),
        "0X80070005" => L("Bị từ chối truy cập. Kiểm tra quyền và chính sách.", "Access denied. Review permissions and policy."),
        "0X80070422" => L("Kiểm tra dịch vụ bị vô hiệu hóa và chính sách quản trị.", "Check disabled services and management policy."),
        "0X800F0902" => L("Windows đang bảo trì. Thử lại sau khi hoàn tất.", "Retry once servicing finishes."),
        "0X80072EFD" or "0X80072EFE" or "0X80D02002" => L("Kiểm tra đường truyền, proxy và VPN khi tải cập nhật.", "Review connectivity, proxy and VPN during update downloads."),
        "0X800F0920" or "0X800F0821" => L("Kiểm tra thao tác chờ quá lâu trong CBS.", "Review the delayed operation in CBS."),
        _ => ""
    };

    internal static string Codes(string text)
    {
        var codes = Regex.Matches(text, @"\b0x8[A-Fa-f0-9]{7}\b", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200))
            .Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(c => Explain(c).Length != 0).Take(5);
        return string.Join("\n", codes.Select(c => Explain(c) is { Length: > 0 } hint ? c + " · " + hint : c));
    }

    internal static string Repository(int? code) => code switch
    {
        0 => L("WMI · kiểm tra kho thành công", "WMI · repository check passed"),
        1358 or unchecked((int)0x8007054E) => L("WMI · kho không nhất quán. Xem lỗi WMI trước khi phục hồi.", "WMI · inconsistent repository. Review WMI errors before recovery."),
        null => L("WMI · chưa xác nhận kết quả", "WMI · result not confirmed"),
        _ => L($"WMI · kiểm tra không hoàn tất (0x{code:X8})", $"WMI · check incomplete (0x{code:X8})")
    };

    internal static string Network(int flags) => (flags & 0x440) != 0
        ? L("Windows ghi nhận Internet", "Windows reports Internet access")
        : L("Windows chưa xác nhận Internet. Kiểm tra gateway, DNS hoặc VPN.", "Windows has not confirmed Internet access. Check gateway, DNS or VPN.");

    internal static string Connection()
    {
        object? instance = null;
        try
        {
            if (!WindowsRepair.ElevatedUi())
            {
                var type = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"), true)!;
                instance = Activator.CreateInstance(type);
                if (instance is not null) { return Network((int)((dynamic)instance).GetConnectivity()); }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or System.Reflection.TargetInvocationException or
            System.Security.SecurityException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or TypeLoadException) { }
        finally { if (instance is not null && Marshal.IsComObject(instance)) { Marshal.ReleaseComObject(instance); } }
        return L("Internet · chỉ kiểm tra cấu hình cục bộ", "Internet · local configuration only");
    }

    internal static string AfterBoot()
    {
        using var reader = new EventLogReader(new EventLogQuery("Application", PathType.LogName,
            "*[System[Provider[@Name='Microsoft-Windows-Wininit'] and EventID=1001]]") { ReverseDirection = true });
        using var item = reader.ReadEvent(TimeSpan.FromMilliseconds(400));
        var now = DateTime.UtcNow;
        if (item?.TimeCreated is { } at && at.ToUniversalTime() <= now &&
            (now - at.ToUniversalTime()).TotalMilliseconds <= Environment.TickCount64)
        {
            return $"Wininit · ID 1001 · {at:g} · " + L("Đã ghi nhật ký kiểm tra ổ đĩa. Xem chi tiết trong nhật ký Ứng dụng.",
                "A disk check was logged. Review the Application log for its outcome.");
        }
        return L("Không thấy nhật ký Wininit 1001 từ lần khởi động này.", "No Wininit 1001 record seen since boot.");
    }

    internal static string Events()
    {
        var rows = new List<string>();
        foreach (var (label, channel) in new[] {
            ("AppX", "Microsoft-Windows-AppXDeploymentServer/Operational"),
            ("Store", "Microsoft-Windows-Store/Operational"),
            ("WMI", "Microsoft-Windows-WMI-Activity/Operational") })
        {
            try
            {
                using var reader = new EventLogReader(new EventLogQuery(channel, PathType.LogName,
                    "*[System[(Level=1 or Level=2) and TimeCreated[timediff(@SystemTime) >= 0 and timediff(@SystemTime) <= 604800000]]]")
                    { ReverseDirection = true });
                using var item = reader.ReadEvent(TimeSpan.FromMilliseconds(400));
                if (item?.TimeCreated is { } at)
                {
                    rows.Add($"{label} · ID {item.Id} · {at:g} · " + (label == "WMI"
                        ? L("Xem kết quả kiểm tra kho riêng.", "Review the separate repository check.")
                        : L("Kiểm tra cập nhật ứng dụng và thử mở lại Store.", "Check app updates and reopen Store.")));
                }
                else { rows.Add(label + L(" · không thấy lỗi trong 7 ngày", " · no errors seen in 7 days")); }
            }
            catch (Exception ex) when (ex is EventLogException or IOException or InvalidOperationException or
                ArgumentException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException)
            { rows.Add(label + L(" · nhật ký không khả dụng", " · log unavailable")); }
        }
        return string.Join("\n", rows);
    }
}

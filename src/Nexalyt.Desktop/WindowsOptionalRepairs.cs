using System.IO;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace Nexalyt.Desktop;

// User-selected troubleshooting only. Never a step in automatic Windows maintenance.
internal static class WindowsOptionalRepairs
{
    internal static readonly RepairChoice[] Choices =
    [
        new(WindowsRepairTask.FlushDns, "DNS · Làm mới cache tra cứu", true,
            "Dùng khi website phân giải sai địa chỉ. Xóa cache DNS hiện có, cần UAC; không đổi IP, DNS server hoặc VPN. Lần truy cập tiếp theo cần tra cứu lại. Không chứng minh kết nối đã hết lỗi."),
        new(WindowsRepairTask.ResetStoreCache, "Microsoft Store · Xử lý cache", true,
            "Chạy wsreset.exe từ tài khoản đang mở Nexalyt. Windows có thể yêu cầu xác nhận quyền. Microsoft Store có thể mở và dùng Internet. Không dùng -i, không gỡ/cài lại ứng dụng. Cần thử lại mở Store hoặc tải ứng dụng để xác minh."),
        new(WindowsRepairTask.UserPolicyReport, "Chính sách · Xem kết quả áp dụng", false,
            "Chỉ đọc báo cáo chính sách của tài khoản hiện tại trên máy này. Có thể chứa tên tài khoản, miền và nhóm quyền; chỉ hiển thị trong phiên app, không lưu nội dung vào nhật ký hoặc tự gửi. Không gpupdate, không xóa/đổi chính sách.")
    ];
    internal static bool IsTask(WindowsRepairTask task) => task is WindowsRepairTask.FlushDns or WindowsRepairTask.ResetStoreCache or WindowsRepairTask.UserPolicyReport;
    internal static bool StandardUser(WindowsRepairTask task) => task is WindowsRepairTask.ResetStoreCache or WindowsRepairTask.UserPolicyReport;
    internal static (string File, string[] Arguments) Command(WindowsRepairTask task) => task switch
    {
        WindowsRepairTask.FlushDns => ("ipconfig.exe", ["/flushdns"]),
        WindowsRepairTask.ResetStoreCache => ("WSReset.exe", []),
        WindowsRepairTask.UserPolicyReport => ("gpresult.exe", ["/scope", "user", "/r"]),
        _ => throw new ArgumentOutOfRangeException(nameof(task))
    };
    internal static RepairResult Interpret(WindowsRepairTask task, int code, string output)
    {
        _ = Command(task);
        if (code != 0) { return new("Failed", "Công cụ Windows báo lỗi; chưa xác nhận tác vụ hoàn tất.", code, false, output)
            { NextStep = "Giữ mã lỗi và đọc kết quả. Không tự đổi quyền, chính sách, cấu hình mạng hoặc chạy lại liên tục." }; }
        if (task == WindowsRepairTask.FlushDns)
        {
            var known = output.Contains("Successfully flushed the DNS Resolver Cache", StringComparison.OrdinalIgnoreCase) ||
                output.Contains("đã xóa thành công bộ nhớ đệm phân giải DNS", StringComparison.OrdinalIgnoreCase) ||
                output.Contains("đã xóa thành công bộ đệm ẩn của trình phân giải DNS", StringComparison.OrdinalIgnoreCase);
            return new(known ? "Partial" : "Unverified", known ? "Windows báo đã làm mới cache DNS; kết nối còn cần kiểm tra lại." : "Công cụ DNS đã kết thúc; chưa diễn giải chắc chắn kết quả.", code, false, output)
            { NextStep = "Thử lại đúng website từng lỗi. Không coi tác vụ DNS là bằng chứng tăng tốc Internet; không tự reset TCP/IP hoặc Winsock." };
        }
        return task == WindowsRepairTask.ResetStoreCache ?
            new("Partial", "Công cụ xử lý cache Store đã kết thúc; chưa xác minh Store hoạt động bình thường.", code, false, output)
            { NextStep = "Thử mở Store và lặp lại đúng thao tác từng lỗi. Không tự cài lại Store hoặc đăng nhập hộ người dùng." } :
            new(output.Length == 0 ? "Unverified" : "Partial", "Đã nhận kết quả công cụ chính sách; chưa đánh giá có xung đột hay lỗi.", code, false, output)
            { NextStep = "Đọc chính sách áp dụng và nguồn quản lý. Với máy thuộc cơ quan, đối chiếu cùng quản trị viên; không tự xóa Group Policy hoặc chạy gpupdate /force." };
    }
    internal static void AssertStandardContext(WindowsRepairTask task)
    {
        if (!StandardUser(task)) { throw new IOException("OptionalToolRequiresReviewedHelper"); }
        using var account = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(account).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("OptionalToolRequiresStandardUser"); }
    }
    internal static string JournalEvidence(RepairResult result) => FormattableString.Invariant($"{result.Summary} Exit={result.ExitCode}. {result.NextStep}");
    internal static async Task<RepairResult> RunStandardAsync(WindowsRepairTask task, IProgress<string> progress)
    {
        AssertStandardContext(task);
        WindowsRepair.AssertInstalled(Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"));
        var operation = Guid.NewGuid();
        using var journal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, operation, "Windows Repair · " + task,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant($"OptionalRepair/v1|{operation:N}|{task}")))));
        journal.Append("Authorized", task == WindowsRepairTask.ResetStoreCache
            ? "Selected Store cache reset from current account. Windows handles its own permission prompt. No reinstall or automatic retry."
            : "Explicit selected standard-user Windows tool; no elevation, policy application, reinstall or automatic retry.");
        journal.Append("Started", task.ToString());
        try
        {
            var result = await WindowsRepair.RunFixedToolAsync(task, text => { progress.Report(text); return Task.CompletedTask; });
            // Policy output may contain organization/account identifiers: keep it only in RAM for the viewed result.
            journal.Append(result.State is "Failed" or "Partial" ? result.State : "RecoveryRequired",
                JournalEvidence(result));
            return result;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
            or TimeoutException or InvalidDataException or InvalidOperationException or NotSupportedException or OperationCanceledException or System.Security.SecurityException)
        { journal.Append("RecoveryRequired", "Selected tool result is unverified. No automatic retry. " + error.GetType().Name); throw; }
    }
}

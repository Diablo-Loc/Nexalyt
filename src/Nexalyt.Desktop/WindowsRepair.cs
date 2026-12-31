using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace Nexalyt.Desktop;

internal enum WindowsRepairTask { CheckHealth, ScanHealth, RestoreHealth, VerifyFiles, RepairFiles, AnalyzeComponents, CleanComponents, AnalyzeDelivery, CleanDelivery, FlushDns, ResetStoreCache, UserPolicyReport, CheckSystemVolume, ApplyPolicies, ResetIp, ResetWinsock, OnlineScan, ScheduleCheck, RecoverUpdate }
internal sealed record RepairChoice(WindowsRepairTask Task, string Name, bool Changes, string Description);
internal sealed record RepairResult(string State, string Summary, int ExitCode, bool Restart, string Output)
{
    public string NextStep { get; init; } = "Giữ kết quả gốc; chỉ thực hiện bước tiếp theo sau khi xem xét và xác nhận.";
    public RepairEvidence Evidence { get; init; }
}
internal enum RepairEvidence { Unknown, Healthy, Repairable, NonRepairable, Violations, RepairReported, PendingRestart, SourceUnavailable }
// One fixed Windows tool per explicit consent. No shell, arbitrary arguments, driver or forced servicing termination.
internal static class WindowsRepair
{
    internal static readonly RepairChoice[] Choices =
    [
        new(WindowsRepairTask.CheckHealth, "DISM · Kiểm tra nhanh", false, "Đọc trạng thái hỏng đã được Windows ghi nhận; không phải quét toàn bộ."),
        new(WindowsRepairTask.ScanHealth, "DISM · Quét ảnh Windows", false, "Quét component store, không yêu cầu sửa. Có thể mất nhiều phút."),
        new(WindowsRepairTask.VerifyFiles, "SFC · Kiểm tra tệp hệ thống", false, "Kiểm tra tệp được Windows bảo vệ, không yêu cầu thay thế tệp."),
        new(WindowsRepairTask.RestoreHealth, "DISM · Sửa ảnh Windows", true, "Có thay đổi hệ thống, có thể tải nguồn sửa từ Windows Update. Không có Undo trong Nexalyt."),
        new(WindowsRepairTask.RepairFiles, "SFC · Sửa tệp hệ thống", true, "Có thể thay thế tệp hệ thống hỏng; không có Undo trong Nexalyt.")
    ];
    internal static (string File, string[] Arguments) Command(WindowsRepairTask task) => task switch
    {
        // System32 is the fixed working directory. No caller-supplied path or command.
        WindowsRepairTask.OnlineScan => ("chkdsk.exe", ["/scan"]),
        WindowsRepairTask.ScheduleCheck or WindowsRepairTask.RecoverUpdate => WindowsCleanupTasks.FixedScript(task),
        WindowsRepairTask.CheckSystemVolume => ("chkdsk.exe", []),
        WindowsRepairTask.ApplyPolicies => ("gpupdate.exe", ["/force", "/wait:600"]),
        WindowsRepairTask.ResetIp => ("netsh.exe", ["int", "ip", "reset"]),
        WindowsRepairTask.ResetWinsock => ("netsh.exe", ["winsock", "reset"]),
        WindowsRepairTask.CheckHealth => ("Dism.exe", ["/Online", "/Cleanup-Image", "/CheckHealth", "/English"]),
        WindowsRepairTask.ScanHealth => ("Dism.exe", ["/Online", "/Cleanup-Image", "/ScanHealth", "/English"]),
        WindowsRepairTask.RestoreHealth => ("Dism.exe", ["/Online", "/Cleanup-Image", "/RestoreHealth", "/English"]),
        WindowsRepairTask.VerifyFiles => ("sfc.exe", ["/verifyonly"]),
        WindowsRepairTask.RepairFiles => ("sfc.exe", ["/scannow"]),
        _ when WindowsOptionalRepairs.IsTask(task) => WindowsOptionalRepairs.Command(task),
        _ when WindowsCleanupTasks.IsTask(task) => WindowsCleanupTasks.Command(task),
        _ => throw new ArgumentOutOfRangeException(nameof(task))
    };
    internal static RepairResult Interpret(WindowsRepairTask task, int code, string output)
    {
        if (BundleTool(task))
        {
            // Do not return or persist network settings, policy identifiers or file names.
            if (task is WindowsRepairTask.ScheduleCheck or WindowsRepairTask.RecoverUpdate)
            { return WindowsCleanupTasks.InterpretFixed(task, code, output); }
            if (task == WindowsRepairTask.OnlineScan)
            {
                return new(code == 0 ? "Completed" : code is 1 or 2 ? "Partial" : "Failed",
                    code == 0 ? "CHKDSK /scan · không phát hiện lỗi." : "Xem kết quả CHKDSK và kiểm tra lại ổ Windows.", code, false, "");
            }
            var ok = code == 0;
            var network = task is WindowsRepairTask.ResetIp or WindowsRepairTask.ResetWinsock;
            var state = !ok ? "Failed" : task == WindowsRepairTask.CheckSystemVolume ? "Completed" : "Partial";
            var summary = !ok ? "Công cụ chưa hoàn tất. Kiểm tra mã thoát." :
                network ? "Lệnh mạng kết thúc. Khởi động lại rồi kiểm tra kết nối." :
                task == WindowsRepairTask.CheckSystemVolume ? "CHKDSK trả mã 0 khi kiểm tra chỉ đọc." : "Đã chạy gpupdate. Kiểm tra chính sách đã áp dụng.";
            return new(state, summary, code, network && ok || code is 3010 or 1641, "");
        }
        if (WindowsOptionalRepairs.IsTask(task)) { return WindowsOptionalRepairs.Interpret(task, code, output); }
        if (WindowsCleanupTasks.IsTask(task)) { return WindowsCleanupTasks.Interpret(task, code, output); }
        _ = Command(task);
        var normalized = string.Join(' ', output.Replace("\0", "", StringComparison.Ordinal).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        bool Has(string text) => normalized.Contains(text, StringComparison.OrdinalIgnoreCase);
        var restart = RefreshEvidence.RestartRequired(code, normalized);
        var dism = task is WindowsRepairTask.CheckHealth or WindowsRepairTask.ScanHealth or WindowsRepairTask.RestoreHealth;
        RepairResult Result(string state, string summary, string next, RepairEvidence evidence = RepairEvidence.Unknown) => new(state, summary, code, restart, output) { NextStep = next, Evidence = evidence };
        if (code == 740 || code == 5 || Has("Error: 740") || Has("0x80070005"))
        { return Result("Failed", "Windows từ chối quyền truy cập; chưa hoàn tất tác vụ.", "Xem output và xác nhận đúng UAC cho helper. Không đổi ACL, tắt bảo mật hoặc tự nâng quyền toàn bộ Nexalyt để vượt lỗi."); }
        if (code == 1618 || Has("0x800f0902") || Has("another servicing") || Has("another installation is already in progress"))
        { return Result("Failed", "Windows đang bận một tác vụ cài đặt hoặc bảo trì khác.", "Đợi tác vụ Windows hiện tại hoàn tất rồi chủ động kiểm tra lại. Không dừng cưỡng bức servicing hay reset Windows Update."); }
        if (dism && (code == unchecked((int)0x800f0906) || code == unchecked((int)0x800f0954)) || Has("0x800f0906") || Has("0x800f0954"))
        { return Result("Failed", "Windows chưa lấy được nguồn sửa chữa cần thiết.", "Đối chiếu kết nối và chính sách nguồn sửa trong môi trường của bạn; quản trị viên có thể cần cung cấp nguồn phù hợp. Không tự đổi proxy, chính sách Windows Update hoặc chạy sửa lại.", RepairEvidence.SourceUnavailable); }
        if (Has("0x800f0831"))
        { return Result("Failed", "Windows báo thiếu hoặc hỏng gói thành phần liên quan.", "Giữ mã lỗi và CBS.log/DISM.log để đối chiếu gói thiếu với hướng dẫn Microsoft; chưa đủ căn cứ chọn nguồn sửa hay xóa gói thủ công."); }
        if (dism && code == unchecked((int)0x800f081f) || Has("0x800f081f") || Has("The source files could not be found"))
        { return Result("Failed", "Windows chưa tìm được nguồn tệp để sửa; chưa khắc phục lỗi.", "Cần nguồn Windows phù hợp phiên bản/build hoặc quản trị viên hỗ trợ. Giữ output; không tự reset Windows Update hoặc thử nguồn không rõ.", RepairEvidence.SourceUnavailable); }
        if (restart && (Has("repair pending") || Has("restart your computer to complete the repair")))
        { restart = true; return Result("Partial", "Windows báo có sửa chữa đang chờ hoàn tất.", "Lưu công việc rồi chủ động khởi động lại khi thuận tiện; sau đó kiểm tra lại.", RepairEvidence.PendingRestart); }
        if (code is not (0 or 3010 or 1641))
        { return Result("Failed", "Công cụ Windows báo lỗi; chưa xác nhận hoàn tất.", "Giữ mã lỗi và output gốc; chưa chạy sửa chữa khác hoặc thay đổi quyền chỉ để bỏ qua lỗi này."); }
        var sfc = task is WindowsRepairTask.VerifyFiles or WindowsRepairTask.RepairFiles;
        if (sfc && RefreshEvidence.LocalizedSfc(normalized) is { } localized)
        {
            return localized switch
            {
                RepairEvidence.Healthy => Result("Completed", "SFC không phát hiện vi phạm toàn vẹn.", "", localized),
                RepairEvidence.RepairReported when task == WindowsRepairTask.RepairFiles =>
                    Result("Partial", "SFC báo đã sửa. Cần xác minh lại.", "", localized),
                RepairEvidence.Violations => Result("Partial", "SFC phát hiện vi phạm toàn vẹn.", "Kiểm tra kết quả SFC và CBS.log.", localized),
                _ => Result("Unverified", "Cần đọc kết quả SFC.", "", RepairEvidence.Unknown)
            };
        }
        if (sfc && Has("Windows Resource Protection could not perform the requested operation"))
        { return Result("Failed", "SFC không hoàn tất được lượt kiểm tra/sửa chữa.", "Xem CBS.log và hướng dẫn SFC của Microsoft để chọn bước tiếp; không suy ra tệp hệ thống đã ổn và không tự đổi quyền thư mục Windows."); }
        if (!sfc && Has("component store cannot be repaired"))
        { return Result("Partial", "Windows báo kho thành phần không thể sửa bằng lượt kiểm tra này.", "Sao lưu dữ liệu cần thiết; đối chiếu nguồn sửa chữa chính thức hoặc nhờ hỗ trợ. Không tự lặp RestoreHealth hay reset Windows.", RepairEvidence.NonRepairable); }
        if (!sfc && Has("component store is repairable"))
        { return Result("Partial", "Windows đã ghi nhận hỏng kho thành phần có thể sửa.", "Có thể chọn RestoreHealth sau khi đọc cảnh báo và xác nhận riêng; sau sửa cần chạy ScanHealth rồi đối chiếu triệu chứng.", RepairEvidence.Repairable); }
        if (sfc && (Has("found corrupt files but was unable") || Has("found integrity violations") || Has("đã tìm thấy vi phạm tính toàn vẹn") || Has("đã phát hiện vi phạm tính toàn vẹn")))
        { return Result("Partial", "SFC phát hiện vấn đề; chưa xác nhận đã sửa hết.", "Kiểm tra ảnh Windows bằng DISM; chỉ chọn sửa chữa sau xác nhận. Giữ CBS.log để đối chiếu tệp lỗi; sau đó chạy SFC kiểm tra lại.", RepairEvidence.Violations); }
        if (task == WindowsRepairTask.RestoreHealth && Has("The restore operation completed successfully.") || task == WindowsRepairTask.RepairFiles && (Has("successfully repaired them") || Has("đã sửa chữa thành công") || Has("đã sửa thành công")))
        { return Result("Partial", "Windows báo đã sửa; hiệu quả còn cần kiểm chứng.", "Chọn ScanHealth hoặc SFC chỉ kiểm tra, rồi thử lại thao tác từng gây lỗi. Không coi thông báo sửa xong là bằng chứng mọi lỗi đã hết.", RepairEvidence.RepairReported); }
        if (!sfc && Has("No component store corruption detected.") || sfc && (Has("Windows Resource Protection did not find any integrity violations.") || Has("không tìm thấy bất kỳ vi phạm tính toàn vẹn nào") || Has("không tìm thấy vi phạm tính toàn vẹn nào") || Has("không phát hiện bất kỳ vi phạm tính toàn vẹn nào")))
        { return Result("Completed", "Windows không ghi nhận hỏng trong phạm vi kiểm tra này; không kết luận toàn bộ máy không có lỗi.", task == WindowsRepairTask.CheckHealth ? "CheckHealth chỉ đọc trạng thái đã ghi nhận. Nếu vẫn có lỗi, chọn ScanHealth để quét sâu hơn; không cần sửa khi chưa có căn cứ." : "Nếu triệu chứng vẫn còn, đối chiếu Diagnostics và ứng dụng liên quan. Kết quả này không loại trừ mọi lỗi driver/phần cứng/ứng dụng.", RepairEvidence.Healthy); }
        return Result("Unverified", "Công cụ đã kết thúc nhưng chưa diễn giải chắc chắn kết quả (có thể do ngôn ngữ).", "Giữ output và mã thoát gốc; đối chiếu tài liệu công cụ trước bước tiếp theo. Không suy ra thành công từ mã thoát.");
    }
    internal sealed record Wire(string Kind, string Text, RepairResult? Result = null, RefreshProgress? Progress = null, RefreshResult? Refresh = null);
    internal static Task<RefreshResult> RunRefreshAsync(IProgress<RefreshProgress> progress, CancellationToken token) => WindowsRefresh.RunTransportAsync(progress, token);
    internal static bool BundleTool(WindowsRepairTask task) => task is WindowsRepairTask.CheckSystemVolume or
        WindowsRepairTask.ApplyPolicies or WindowsRepairTask.ResetIp or WindowsRepairTask.ResetWinsock or
        WindowsRepairTask.OnlineScan or WindowsRepairTask.ScheduleCheck or WindowsRepairTask.RecoverUpdate;
    internal static Task<RepairResult> RunAsync(WindowsRepairTask task, IProgress<string> progress) => RunAsync(task, progress, default);
    internal static async Task<RepairResult> RunAsync(WindowsRepairTask task, IProgress<string> progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _ = Command(task);
        if (WindowsOptionalRepairs.StandardUser(task)) { return await WindowsOptionalRepairs.RunStandardAsync(task, progress); }
        return await RunAdminAsync(task, progress, null, token);
    }

    // The refresh runner has already persisted the selected DNS step as running.
    // Its writer holds the exclusive ledger lock through the final result.
    internal static Task<RepairResult> RetryDnsAsync(MaintenanceJournal active, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(active);
        active.RequireActiveRefresh();
        return RunAdminAsync(WindowsRepairTask.FlushDns, new Progress<string>(), active, token);
    }

    private static async Task<RepairResult> RunAdminAsync(WindowsRepairTask task, IProgress<string> progress, MaintenanceJournal? refresh, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (refresh is not null && task != WindowsRepairTask.FlushDns) { throw new IOException("RefreshJournalTaskRejected"); }
        using var parent = Process.GetCurrentProcess();
        if (ElevatedUi() && !BundleTool(task) && task is not (WindowsRepairTask.FlushDns or WindowsRepairTask.CleanDelivery))
        { throw new IOException("Nexalyt UI phải chạy quyền thường."); }
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe");
        AssertInstalled(exe);
        var id = Guid.NewGuid(); var pipeName = "Nexalyt-Repair-" + id.ToString("N");
        using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        start.ArgumentList.Add("--windows-repair-helper"); start.ArgumentList.Add(id.ToString("N"));
        start.ArgumentList.Add(parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var journal = refresh is not null ? null : new MaintenanceJournal(MaintenanceJournal.DefaultRoot, id, (WindowsCleanupTasks.IsTask(task) ? "Dọn hệ thống · " : "Windows Repair · ") + task,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"Repair/v1|{id:N}|{task}"))), administrative: ElevatedUi());
        journal?.Append("Authorized", $"Người dùng xác nhận {task}. Chỉ công cụ System32 cố định; UAC riêng; không Undo.");
        Process? child = null;
        try
        {
            progress.Report("Chờ bạn xác nhận UAC của Windows…");
            child = await AdministrationSession.StartHelperAsync(start, requireSession: refresh is not null && !ElevatedUi());
            using var connect = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await pipe.WaitForConnectionAsync(connect.Token);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("Repair helper không khớp tiến trình đã mở."); }
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true);

            if (token.IsCancellationRequested)
            {
                pipe.Dispose();
                journal?.Append("Cancelled", "Đã dừng trước khi chuyển lệnh.");
                return new("Cancelled", "Đã dừng", 1223, false, "");
            }
            journal?.Append("Started", "Helper đã kết nối, sắp chạy " + task + ". Không cưỡng bức dừng công cụ servicing.");
            // Once the request is committed, drain the response and verify exit even on cancellation.
            await pipe.WriteAsync(new byte[] { checked((byte)task) }, CancellationToken.None);
            await pipe.FlushAsync(CancellationToken.None);
            RepairResult? result = null;
            while (await reader.ReadLineAsync(CancellationToken.None) is { } line)
            {
                if (line.Length > 400000) { throw new IOException("Repair reply quá lớn."); }
                var item = JsonSerializer.Deserialize<Wire>(line) ?? throw new IOException("Repair reply không hợp lệ.");
                if (item.Kind == "Output") { progress.Report(item.Text); }
                else if (item.Kind == "Result" && item.Result is { } final) { result = final; }
                else if (item.Kind == "Error") { throw new IOException("Helper: " + item.Text); }
                else { throw new IOException("Repair message không hợp lệ."); }
            }
            await AdministrationSession.WaitForHelperExitAsync(child, CancellationToken.None);
            if (AdministrationSession.HelperExitCode(child) != 0 || result is null) { throw new IOException("Chưa nhận đủ kết quả hoặc helper thoát lỗi."); }
            journal?.Append(result.State is "Completed" or "Partial" or "Failed" ? result.State : result.State is "Ready" or "NotNeeded" or "Blocked" ? "Skipped" : "RecoveryRequired",
                $"{result.Summary} Exit={result.ExitCode}; Restart={result.Restart}. {result.NextStep}\n" + result.Output[^Math.Min(result.Output.Length, 1600)..]);
            return result;
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
        { journal?.Append("Cancelled", "Người dùng từ chối UAC; chưa gửi lệnh chạy công cụ Windows."); return new("Cancelled", "Đã hủy UAC; không chạy Repair.", 1223, false, ""); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // A helper may still be waiting for the request, or sending output. Signal
            // EOF before joining it. Already running servicing still drains normally.
            pipe.Dispose();
            if (child is not null) { await AdministrationSession.WaitForHelperExitAsync(child, CancellationToken.None); }
            var details = $"{error.Message} HelperExit={(child is null ? "not started" : AdministrationSession.HelperExitCode(child))}.";
            journal?.Append("RecoveryRequired", "Chưa xác minh kết quả; không tự chạy lại/dừng servicing. " + details[..Math.Min(details.Length, 1000)]);
            throw new IOException(details, error);
        }
        finally
        {
            // No kill: the helper finishes its exact servicing child even if the UI disconnects.
            if (child is not null) { await AdministrationSession.WaitForHelperExitAsync(child, CancellationToken.None); child.Dispose(); }
        }
    }
    internal static bool ElevatedUi()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User is null || identity.IsSystem || identity.IsAnonymous || !Environment.UserInteractive ||
            identity.User.IsWellKnown(WellKnownSidType.LocalServiceSid) || identity.User.IsWellKnown(WellKnownSidType.NetworkServiceSid))
        { throw new System.Security.SecurityException("InteractiveAccountRequired"); }
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
    internal static void AssertInstalled(string exe)
    {
        var expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nexalyt", "ui", "Nexalyt.exe");
        if (!string.Equals(Path.GetFullPath(exe), expected, StringComparison.OrdinalIgnoreCase)) { throw new IOException("Repair chỉ bật từ bản cài Nexalyt trong Program Files."); }
        var directory = Path.GetDirectoryName(exe)!;
        var files = Directory.EnumerateFiles(directory).Take(65).ToArray();
        if (files.Length > 64) { throw new IOException("Repair package inventory vượt giới hạn."); }
        foreach (var packageFile in files)
        {
            if ((File.GetAttributes(packageFile) & FileAttributes.ReparsePoint) != 0) { throw new IOException("Repair package reparse file."); }
            ProtectedPath(packageFile, false);
        }
        for (var part = directory; part is not null && part.Length > 3; part = Path.GetDirectoryName(part)) { ProtectedPath(part, true); }
        for (var part = exe; part is not null; part = Path.GetDirectoryName(part))
        { if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) { throw new IOException("Repair package có đường dẫn chuyển hướng."); } }
    }
    internal static void ProtectedPath(string path, bool directory)
    {
        var security = directory ? (FileSystemSecurity)new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl();
        var descriptor = new RawSecurityDescriptor(security.GetSecurityDescriptorBinaryForm(), 0);
        static bool Trusted(SecurityIdentifier? sid) => sid?.Value is "S-1-5-18" or "S-1-5-32-544" or "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
        if (!Trusted(descriptor.Owner) || descriptor.DiscretionaryAcl is null) { throw new IOException("Repair package/tool owner không đáng tin."); }
        foreach (var entry in descriptor.DiscretionaryAcl)
        {
            if (entry is not CommonAce ace || ace.IsCallback) { throw new IOException("Repair ACL không được hỗ trợ."); }
            if ((ace.AceFlags & AceFlags.InheritOnly) != 0) { continue; }
            if (ace.AceQualifier == AceQualifier.AccessAllowed && (unchecked((uint)ace.AccessMask) & 0x500D0116u) != 0 && !Trusted(ace.SecurityIdentifier))
            { throw new IOException("Repair package/tool có quyền ghi không an toàn."); }
        }
    }
    internal static async Task<RepairResult> RunFixedToolAsync(WindowsRepairTask task, Func<string, Task> report,
        Func<bool, Task>? pulse = null)
    {
        if (WindowsOptionalRepairs.StandardUser(task)) { WindowsOptionalRepairs.AssertStandardContext(task); }
        return await RunToolAsync(task, Command(task), report, pulse);
    }
    internal static Task<RepairResult> ReadSourceImageAsync(WindowsRepairSource.Lease source, int? index = null) =>
        RunToolAsync(WindowsRepairTask.ScanHealth, ("Dism.exe", WindowsRepairSource.MetadataArguments(source.Choice with { Index = index ?? source.Choice.Index })), _ => Task.CompletedTask);
    internal static Task<RepairResult> RepairFromSourceAsync(WindowsRepairSource.Lease source)
    {
        if (!source.Validated) { throw new IOException("RepairSourceNotValidated"); }
        return RunToolAsync(WindowsRepairTask.RestoreHealth, ("Dism.exe", WindowsRepairSource.RepairArguments(source.Choice)), _ => Task.CompletedTask);
    }
    // WSReset can request highestAvailable. Let Windows open the fixed protected
    // binary from this user's session. Never force elevation or supply arguments.
    internal static ProcessStartInfo StoreCommand() => new(Path.Combine(Environment.SystemDirectory, "WSReset.exe"))
    {
        UseShellExecute = true, Verb = "open", WorkingDirectory = Environment.SystemDirectory
    };

    private static async Task<RepairResult> RunToolAsync(WindowsRepairTask task, (string File, string[] Arguments) command, Func<string, Task> report,
        Func<bool, Task>? pulse = null)
    {
        if (task == WindowsRepairTask.RecoverUpdate) { WindowsCleanupTasks.VerifySource(WindowsRepairTask.CleanDelivery); }
        if (task == WindowsRepairTask.ScheduleCheck) { ProtectedPath(Path.Combine(Environment.SystemDirectory, "chkntfs.exe"), false); }
        if (task == WindowsRepairTask.OnlineScan && new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).DriveFormat != "NTFS")
        { return new("Blocked", "CHKDSK /scan cần NTFS.", -1, false, ""); }
        var path = Path.Combine(Environment.SystemDirectory, command.File);
        ProtectedPath(path, false);
        using var lease = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) { throw new IOException("WindowsToolReparseRejected"); }
        if (task == WindowsRepairTask.ResetStoreCache)
        {
            var store = StoreCommand();
            if (path != store.FileName || command.Arguments.Length != 0) { throw new IOException("UnexpectedStoreCommand"); }
            WindowsOptionalRepairs.AssertStandardContext(task);
            using var reset = Process.Start(store) ?? throw new IOException("StoreProcessUnavailable");
            using var waitForStore = new CancellationTokenSource();
            try
            {
                if (!await WatchToolAsync(task, reset.WaitForExitAsync(waitForStore.Token), () => TimeSpan.Zero, null))
                { throw new TimeoutException("OptionalToolTimeout"); }
                return Interpret(task, reset.ExitCode, "");
            }
            finally { waitForStore.Cancel(); }
        }
        var start = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory, RedirectStandardOutput = true, RedirectStandardError = true };
        if (command.File == "sfc.exe") { start.StandardOutputEncoding = Encoding.Unicode; start.StandardErrorEncoding = Encoding.Unicode; }
        if (task is WindowsRepairTask.AnalyzeDelivery or WindowsRepairTask.CleanDelivery or WindowsRepairTask.ScheduleCheck or WindowsRepairTask.RecoverUpdate)
        {
            start.StandardOutputEncoding = Encoding.UTF8; start.StandardErrorEncoding = Encoding.UTF8;
            start.Environment["PSModulePath"] = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules");
        }
        // Never answer interactive prompts or agree to a logoff/restart on the user's behalf.
        start.RedirectStandardInput = true;
        foreach (var argument in command.Arguments) { start.ArgumentList.Add(argument); }
        using var process = Process.Start(start) ?? throw new IOException("Windows tool failed to start.");
        if (start.RedirectStandardInput) { process.StandardInput.Close(); }
        var output = new StringBuilder(); var sync = new object(); var last = Stopwatch.GetTimestamp();
        using var writes = new SemaphoreSlim(1, 1); var connected = true;
        using var drainStop = new CancellationTokenSource();
        async Task Drain(StreamReader stream)
        {
            var buffer = new char[1024];
            while (await stream.ReadAsync(buffer.AsMemory(), drainStop.Token) is var count && count > 0)
            {
                string? progress = null;
                lock (sync)
                {
                    output.Append(buffer, 0, count); if (output.Length > 48000) { output.Remove(0, output.Length - 48000); }
                    if (Stopwatch.GetElapsedTime(last).TotalMilliseconds >= 500) { progress = output.ToString(); last = Stopwatch.GetTimestamp(); }
                }
                if (progress is not null && connected && !BundleTool(task))
                {
                    await writes.WaitAsync();
                    try { await report(progress).WaitAsync(TimeSpan.FromSeconds(2)); }
                    catch (Exception error) when (error is IOException or TimeoutException or ObjectDisposedException) { connected = false; }
                    finally { writes.Release(); }
                }
            }
        }
        var drains = Task.WhenAll(Drain(process.StandardOutput), Drain(process.StandardError));
        // A child may inherit a pipe. Once the fixed process exits we must not
        // wait forever for its descendants or trust a truncated success message.
        TimeSpan Cpu()
        {
            try { return process.TotalProcessorTime; }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            { return TimeSpan.Zero; }
        }
        async Task ReportActivity(bool active)
        {
            await writes.WaitAsync();
            try
            {
                if (connected && pulse is not null) { await pulse(active).WaitAsync(TimeSpan.FromSeconds(2)); }
            }
            catch (Exception e) when (e is IOException or TimeoutException or ObjectDisposedException) { connected = false; }
            finally { writes.Release(); }
        }
        bool expired;
        using (var wait = new CancellationTokenSource())
        {
            try
            {
                expired = !await WatchToolAsync(task, process.WaitForExitAsync(wait.Token), Cpu, pulse is null ? null : ReportActivity);
            }
            finally { wait.Cancel(); }
        }
        drainStop.CancelAfter(expired ? TimeSpan.Zero : TimeSpan.FromSeconds(5));
        try { await drains.WaitAsync(TimeSpan.FromSeconds(8)); }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException or IOException)
        {
            if (!expired)
            { return new("Unverified", "Windows đã thoát, chưa đọc hết kết quả.", process.ExitCode, process.ExitCode is 3010 or 1641, ""); }
        }
        if (expired) { throw new TimeoutException("OptionalToolTimeout"); }
        return Interpret(task, process.ExitCode, output.ToString());
    }
    // Only optional, independent commands may time out. Never abandon servicing
    // or a disk/network/configuration write. A pulse is activity, not a percentage.
    internal static async Task<bool> WatchToolAsync(WindowsRepairTask task, Task exit, Func<TimeSpan> cpu,
        Func<bool, Task>? pulse, Func<TimeSpan, Task>? tick = null)
    {
        var limit = task switch
        {
            WindowsRepairTask.FlushDns => TimeSpan.FromSeconds(30),
            WindowsRepairTask.UserPolicyReport => TimeSpan.FromMinutes(1),
            WindowsRepairTask.ResetStoreCache => TimeSpan.FromMinutes(2),
            _ => Timeout.InfiniteTimeSpan
        };
        if (limit != Timeout.InfiniteTimeSpan)
        {
            using var stop = new CancellationTokenSource();
            var clock = tick is null ? Task.Delay(limit, stop.Token) : tick(limit);
            await Task.WhenAny(exit, clock);
            stop.Cancel();
            if (!exit.IsCompleted) { return false; }
        }
        else if (pulse is not null)
        {
            var previous = cpu();
            using var stop = new CancellationTokenSource();
            while (!exit.IsCompleted)
            {
                var interval = TimeSpan.FromSeconds(30);
                await Task.WhenAny(exit, tick is null ? Task.Delay(interval, stop.Token) : tick(interval));
                if (exit.IsCompleted) { break; }
                var sample = cpu();
                await pulse(sample > previous);
                previous = sample;
            }
            stop.Cancel();
        }
        await exit;
        return true;
    }

    // Called only after the user confirms and the normal close path drains.
    // A positive timeout implies force-close on Windows. Do not use one.
    internal static ProcessStartInfo RestartCommand() => new(Path.Combine(Environment.SystemDirectory, "shutdown.exe"))
    {
        UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory,
        ArgumentList = { "/r", "/t", "0" }
    };

    internal static async Task<bool> RequestRestartAsync()
    {
        try
        {
            AssertInstalled(Environment.ProcessPath!);
            var command = RestartCommand();
            ProtectedPath(command.FileName, false);
            using var lease = File.Open(command.FileName, FileMode.Open, FileAccess.Read, FileShare.Read);
            if ((File.GetAttributes(command.FileName) & FileAttributes.ReparsePoint) != 0) { return false; }
            using var process = Process.Start(command);
            if (process is null) { return false; }
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            return process.ExitCode == 0;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
    }

    // Read-only. No repository path, salvage, reset, service control or caller-supplied arguments.
    internal static async Task<RepositoryReport> VerifyRepositoryAsync(Func<bool> connected, CancellationToken token)
    {
        try
        {
            var status = WindowsServicingState.Observe(WindowsCleanupTasks.ReadServicingState);
            if (status.Unreadable) { return new(null) { Issue = RepositoryIssue.Status }; }
            if (status.RestartRequired) { return new(null) { Issue = RepositoryIssue.Restart }; }
            if (status.ActiveTask && !status.ComponentWorkerOnly) { return new(null) { Issue = RepositoryIssue.Busy }; }
            var root = Path.Combine(Environment.SystemDirectory, "wbem");
            var path = Path.Combine(root, "winmgmt.exe");
            ProtectedPath(root, true);
            ProtectedPath(path, false);
            using var lease = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (((File.GetAttributes(root) | File.GetAttributes(path)) & FileAttributes.ReparsePoint) != 0)
            { return new(null) { Issue = RepositoryIssue.Unavailable }; }
            token.ThrowIfCancellationRequested();
            if (!connected()) { return new(null) { Issue = RepositoryIssue.Interrupted }; }
            var start = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory };
            start.ArgumentList.Add("/verifyrepository");
            using var process = Process.Start(start);
            if (process is null) { return new(null) { Issue = RepositoryIssue.Unavailable }; }
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(45));
            await process.WaitForExitAsync(limit.Token);
            return new(process.ExitCode);
        }
        catch (OperationCanceledException) { return new(null) { Issue = token.IsCancellationRequested ? RepositoryIssue.Cancelled : RepositoryIssue.TimedOut }; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or
            InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return new(null) { Issue = ex is UnauthorizedAccessException or System.Security.SecurityException or
                System.ComponentModel.Win32Exception { NativeErrorCode: 5 } ? RepositoryIssue.Access : RepositoryIssue.Unavailable };
        }
    }

    internal static async Task<int> HelperAsync(string[] args)
    {
        if (args is not ["--windows-repair-helper", var token, var pidText, var ticksText] || !Guid.TryParseExact(token, "N", out var id) || !int.TryParse(pidText, out var pid) || !long.TryParse(ticksText, out var ticks)) { return 2; }
        using var account = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(account).IsInRole(WindowsBuiltInRole.Administrator)) { return 3; }
        AssertInstalled(Environment.ProcessPath!);
        using var parent = Process.GetProcessById(pid); using var self = Process.GetCurrentProcess();
        if (parent.StartTime.ToUniversalTime().Ticks != ticks || parent.SessionId != self.SessionId || !string.Equals(parent.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) { return 4; }
        using var pipe = new NamedPipeClientStream(".", "Nexalyt-Repair-" + id.ToString("N"), PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10000);
        if (!RegistryMaintenanceHelper.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || server != (uint)pid) { return 4; }
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true };
        using var handshake = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var input = new byte[1]; await pipe.ReadExactlyAsync(input, handshake.Token);
        if (input[0] is WindowsRefresh.OldSystemTemp or WindowsRefresh.AllSystemTemp)
        { return await WindowsRefresh.RunHelperAsync(id, parent, pipe, writer, systemTemp: input[0] == WindowsRefresh.AllSystemTemp); }
        if (input[0] == WindowsRefresh.ProbeRequest)
        {
            if (!WindowsRefresh.ProbeAllowed) { return 4; }
            return await WindowsRefresh.RunHelperAsync(id, parent, pipe, writer, probe: true);
        }
        if (input[0] is WindowsRefresh.Request or WindowsRefresh.VerificationRequest or WindowsRepairSource.Request or WindowsRefreshMaintenance.Request or WindowsRefreshMaintenance.VerificationRequest or WindowsRefreshPlan.Request)
        {
            RepairSourceChoice? source = null;
            RefreshPlan? plan = null;
            if (input[0] == WindowsRefreshPlan.Request)
            { var mask = new byte[1]; await pipe.ReadExactlyAsync(mask, handshake.Token); plan = RefreshPlan.Decode(mask[0]); }
            if (input[0] == WindowsRepairSource.Request)
            {
                var length = new byte[2]; await pipe.ReadExactlyAsync(length, handshake.Token);
                var count = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(length);
                if (count is 0 or > 512) { return 4; }
                var payload = new byte[count]; await pipe.ReadExactlyAsync(payload, handshake.Token);
                source = JsonSerializer.Deserialize<RepairSourceChoice>(payload) ?? throw new IOException("RepairSourceRequestInvalid");
                WindowsRepairSource.ValidateChoice(source);
            }
            return await WindowsRefresh.RunHelperAsync(id, parent, pipe, writer, input[0] is WindowsRefresh.VerificationRequest or WindowsRefreshMaintenance.VerificationRequest,
                source, input[0] is WindowsRefreshMaintenance.Request or WindowsRefreshMaintenance.VerificationRequest or WindowsRefreshPlan.Request, plan);
        }
        var task = (WindowsRepairTask)input[0]; if (parent.HasExited || !Enum.IsDefined(task) || WindowsOptionalRepairs.StandardUser(task)) { return 4; }
        try
        {
        AssertInstalled(Environment.ProcessPath!);
        await writer.WriteLineAsync(JsonSerializer.Serialize(new Wire("Output", "Helper UAC đã nhận đúng tác vụ " + task + "; đang xác minh công cụ System32.")));
        Task Report(string text) => writer.WriteLineAsync(JsonSerializer.Serialize(new Wire("Output", text)));
        var result = BundleTool(task) && (parent.HasExited || !pipe.IsConnected || WindowsCleanupTasks.ServicingPending())
            ? new RepairResult("Blocked", "Windows đang bận hoặc cần khởi động lại.", -1, false, "")
            : WindowsCleanupTasks.IsTask(task)
            ? await WindowsCleanupTasks.RunHelperAsync(task, Report)
            : await RunFixedToolAsync(task, Report);
        try { await writer.WriteLineAsync(JsonSerializer.Serialize(new Wire("Result", "", result))).WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (Exception error) when (error is IOException or TimeoutException or ObjectDisposedException) { return 6; }

        return 0;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            try { await writer.WriteLineAsync(JsonSerializer.Serialize(new Wire("Error", error.GetType().Name + ": " + error.Message))).WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (Exception sendError) when (sendError is IOException or ObjectDisposedException or TimeoutException) { }
            return 7;
        }
    }
}


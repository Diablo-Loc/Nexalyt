using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace Nexalyt.Desktop;

internal enum WindowsRepairTask { CheckHealth, ScanHealth, RestoreHealth, VerifyFiles, RepairFiles }
internal sealed record RepairChoice(WindowsRepairTask Task, string Name, bool Changes, string Description);
internal sealed record RepairResult(string State, string Summary, int ExitCode, bool Restart, string Output);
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
        WindowsRepairTask.CheckHealth => ("Dism.exe", ["/Online", "/Cleanup-Image", "/CheckHealth", "/English"]),
        WindowsRepairTask.ScanHealth => ("Dism.exe", ["/Online", "/Cleanup-Image", "/ScanHealth", "/English"]),
        WindowsRepairTask.RestoreHealth => ("Dism.exe", ["/Online", "/Cleanup-Image", "/RestoreHealth", "/English"]),
        WindowsRepairTask.VerifyFiles => ("sfc.exe", ["/verifyonly"]),
        WindowsRepairTask.RepairFiles => ("sfc.exe", ["/scannow"]),
        _ => throw new ArgumentOutOfRangeException(nameof(task))
    };
    internal static RepairResult Interpret(WindowsRepairTask task, int code, string output)
    {
        _ = Command(task);
        var restart = code is 3010 or 1641 || output.Contains("restart is required", StringComparison.OrdinalIgnoreCase) || output.Contains("reboot is required", StringComparison.OrdinalIgnoreCase);
        if (code is not (0 or 3010 or 1641)) { return new("Failed", "Công cụ Windows báo lỗi; chưa xác nhận hoàn tất. Xem kết quả gốc và mã lỗi.", code, restart, output); }
        bool Has(string text) => output.Contains(text, StringComparison.OrdinalIgnoreCase);
        if (Has("No component store corruption detected.") || Has("Windows Resource Protection did not find any integrity violations."))
        { return new("Completed", "Windows không ghi nhận hỏng trong phạm vi kiểm tra này; không phải kết luận toàn bộ máy không có lỗi.", code, restart, output); }
        if (Has("component store is repairable") || Has("component store cannot be repaired") || Has("found corrupt files but was unable") || Has("found integrity violations"))
        { return new("Partial", "Windows phát hiện vấn đề. Đọc kết quả trước khi chọn sửa chữa; chưa xác nhận đã khắc phục.", code, restart, output); }
        if (task == WindowsRepairTask.RestoreHealth && Has("The restore operation completed successfully.") || task == WindowsRepairTask.RepairFiles && Has("successfully repaired them"))
        { return new("Partial", "Windows báo đã sửa. Cần chạy lại kiểm tra và thử lại triệu chứng để xác minh hiệu quả.", code, restart, output); }
        return new("Unverified", "Công cụ đã kết thúc nhưng chưa diễn giải chắc chắn kết quả (có thể do ngôn ngữ). Giữ kết quả gốc, không suy ra thành công từ mã thoát.", code, restart, output);
    }
    internal sealed record Wire(string Kind, string Text, RepairResult? Result = null);
    internal static async Task<RepairResult> RunAsync(WindowsRepairTask task, IProgress<string> progress)
    {
        _ = Command(task);
        using var account = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(account).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("Nexalyt UI phải chạy quyền thường."); }
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe");
        AssertInstalled(exe);
        var id = Guid.NewGuid(); var pipeName = "Nexalyt-Repair-" + id.ToString("N");
        using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        start.ArgumentList.Add("--windows-repair-helper"); start.ArgumentList.Add(id.ToString("N"));
        using var journal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, id, "Windows Repair · " + task,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"Repair/v1|{id:N}|{task}"))));
        journal.Append("Authorized", $"Người dùng xác nhận {task}. Chỉ công cụ System32 cố định; UAC riêng; không Undo.");
        Process? child = null;
        try
        {
            progress.Report("Chờ bạn xác nhận UAC của Windows…");
            child = Process.Start(start) ?? throw new IOException("Không mở được helper.");
            using var connect = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await pipe.WaitForConnectionAsync(connect.Token);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("Repair helper không khớp tiến trình đã mở."); }
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true);

            journal.Append("Started", "Helper đã kết nối, sắp chạy " + task + ". Không cưỡng bức dừng công cụ servicing.");
            await pipe.WriteAsync(new byte[] { checked((byte)task) });
            await pipe.FlushAsync();
            RepairResult? result = null;
            while (await reader.ReadLineAsync() is { } line)
            {
                if (line.Length > 400000) { throw new IOException("Repair reply quá lớn."); }
                var item = JsonSerializer.Deserialize<Wire>(line) ?? throw new IOException("Repair reply không hợp lệ.");
                if (item.Kind == "Output") { progress.Report(item.Text); }
                else if (item.Kind == "Result" && item.Result is { } final) { result = final; }
                else if (item.Kind == "Error") { throw new IOException("Helper: " + item.Text); }
                else { throw new IOException("Repair message không hợp lệ."); }
            }
            await child.WaitForExitAsync();
            if (child.ExitCode != 0 || result is null) { throw new IOException("Chưa nhận đủ kết quả hoặc helper thoát lỗi."); }
            journal.Append(result.State is "Completed" or "Partial" or "Failed" ? result.State : "RecoveryRequired",
                $"{result.Summary} Exit={result.ExitCode}; Restart={result.Restart}.\n" + result.Output[^Math.Min(result.Output.Length, 2000)..]);
            return result;
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
        { journal.Append("Cancelled", "Người dùng từ chối UAC; chưa gửi lệnh chạy công cụ Windows."); return new("Cancelled", "Đã hủy UAC; không chạy Repair.", 1223, false, ""); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (child is not null) { await child.WaitForExitAsync(); }
            var details = $"{error.Message} HelperExit={(child is null ? "not started" : child.ExitCode)}.";
            journal.Append("RecoveryRequired", "Chưa xác minh kết quả; không tự chạy lại/dừng servicing. " + details[..Math.Min(details.Length, 1000)]);
            throw new IOException(details, error);
        }
        finally
        {
            // No kill: the helper finishes its exact servicing child even if the UI disconnects.
            if (child is not null) { await child.WaitForExitAsync(); child.Dispose(); }
        }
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
    internal static async Task<int> HelperAsync(string[] args)
    {
        if (args is not ["--windows-repair-helper", var token] || !Guid.TryParseExact(token, "N", out var id)) { return 2; }
        using var account = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(account).IsInRole(WindowsBuiltInRole.Administrator)) { return 3; }
        using var pipe = new NamedPipeClientStream(".", "Nexalyt-Repair-" + id.ToString("N"), PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10000);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true };
        using var handshake = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var input = new byte[1]; await pipe.ReadExactlyAsync(input, handshake.Token);
        var task = (WindowsRepairTask)input[0]; if (!Enum.IsDefined(task)) { return 4; }
        try
        {
        AssertInstalled(Environment.ProcessPath!);
        await writer.WriteLineAsync(JsonSerializer.Serialize(new Wire("Output", "Helper UAC đã nhận đúng tác vụ " + task + "; đang xác minh công cụ System32.")));
        var command = Command(task); var path = Path.Combine(Environment.SystemDirectory, command.File);
        ProtectedPath(path, false);
        using var lease = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) { return 5; }
        var start = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory, RedirectStandardOutput = true, RedirectStandardError = true };
        if (command.File == "sfc.exe") { start.StandardOutputEncoding = Encoding.Unicode; start.StandardErrorEncoding = Encoding.Unicode; }
        foreach (var argument in command.Arguments) { start.ArgumentList.Add(argument); }
        using var process = Process.Start(start) ?? throw new IOException("Windows tool failed to start.");
        var output = new StringBuilder(); var sync = new object(); var last = Stopwatch.GetTimestamp();
        using var writes = new SemaphoreSlim(1, 1); var connected = true;
        async Task Drain(StreamReader stream)
        {
            var buffer = new char[1024];
            while (await stream.ReadAsync(buffer) is var count && count > 0)
            {
                string? progress = null;
                lock (sync)
                {
                    output.Append(buffer, 0, count); if (output.Length > 48000) { output.Remove(0, output.Length - 48000); }
                    if (Stopwatch.GetElapsedTime(last).TotalMilliseconds >= 500) { progress = output.ToString(); last = Stopwatch.GetTimestamp(); }
                }
                if (progress is not null && connected)
                {
                    await writes.WaitAsync();
                    try { await writer.WriteLineAsync(JsonSerializer.Serialize(new Wire("Output", progress))).WaitAsync(TimeSpan.FromSeconds(2)); }
                    catch (Exception error) when (error is IOException or TimeoutException or ObjectDisposedException) { connected = false; pipe.Dispose(); /* Keep draining; never abandon servicing. */ }
                    finally { writes.Release(); }
                }
            }
        }
        await Task.WhenAll(Drain(process.StandardOutput), Drain(process.StandardError), process.WaitForExitAsync());
        var result = Interpret(task, process.ExitCode, output.ToString());
        if (!connected) { return 6; }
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


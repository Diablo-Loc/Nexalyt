using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

// Only a freshly reviewed, registered interactive uninstaller. Never a shell, QuietUninstallString,
// Windows Settings handoff, arbitrary picker, automatic retry, forced exit or automatic residue deletion.
internal static class UninstallLaunch
{
    internal sealed record Registration(InstalledApplication App, string Command, bool Msi, bool Blocked);
    internal sealed class Plan(Registration registration, string file, string arguments, string binaryHash)
    {
        internal Registration Registration { get; } = registration;
        internal string File { get; } = file;
        internal string Arguments { get; } = arguments;
        internal string BinaryHash { get; } = binaryHash;
        internal long Created { get; } = Stopwatch.GetTimestamp();
        internal Guid Id { get; } = Guid.NewGuid();
        private int _used;
        internal void Claim(Registration current, string hash)
        {
            if (Stopwatch.GetElapsedTime(Created) > TimeSpan.FromMinutes(2) || current != Registration || hash != BinaryHash ||
                Interlocked.Exchange(ref _used, 1) != 0) { throw new IOException("UninstallReviewExpiredOrChanged"); }
        }
    }

    internal static (RegistryHive Hive, RegistryView View, string Key) Entry(string entryId)
    {
        var fields = entryId.Split('|');
        if (fields.Length != 3 || fields[0] is not ("CurrentUser" or "LocalMachine") || fields[1] is not ("Registry32" or "Registry64") ||
            fields[2].Length is 0 or > 255 || fields[2].Any(c => char.IsControl(c) || c is '\\' or '/')) { throw new IOException("UninstallRegistrationInvalid"); }
        return (fields[0] == "CurrentUser" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine,
            fields[1] == "Registry32" ? RegistryView.Registry32 : RegistryView.Registry64, fields[2]);
    }

    internal static Registration Read(InstalledApplication selected)
    {
        var entry = Entry(selected.EntryId);
        using var hive = RegistryKey.OpenBaseKey(entry.Hive, entry.View);
        using var key = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + entry.Key, writable: false) ?? throw new IOException("UninstallRegistrationMissing");
        string Text(string name, string fallback = "")
        {
            var value = key.GetValue(name, fallback, RegistryValueOptions.DoNotExpandEnvironmentNames);
            return value is string text && text.Length <= 4096 && !text.Any(char.IsControl) ? text : throw new IOException("UninstallMetadataInvalid");
        }
        var current = selected with { Name = Text("DisplayName"), Version = Text("DisplayVersion", "—"), Publisher = Text("Publisher", "Chưa xác định"), InstallLocation = Text("InstallLocation") };
        if (!UninstallAnalysis.SameEntry(selected, current)) { throw new IOException("UninstallSelectionChanged"); }
        return new(current, Text("UninstallString"), key.GetValue("WindowsInstaller") is int msi && msi == 1,
            key.GetValue("SystemComponent") is int system && system != 0 || key.GetValue("NoRemove") is int noRemove && noRemove != 0);
    }

    internal static (string File, string Arguments) Command(Registration registration)
    {
        var entry = Entry(registration.App.EntryId);
        if (registration.Blocked || registration.App.Name.Length is 0 or > 512 || registration.App.Name.Contains("Nexalyt", StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(registration.App.Name, @"defender|antivirus|anti-virus|endpoint|anti.?cheat|security update|hotfix", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        { throw new IOException("UninstallProtectedEntry"); }
        if (registration.Msi)
        {
            if (!Guid.TryParseExact(entry.Key, "B", out var product)) { throw new IOException("UninstallMsiProductInvalid"); }
            return (Path.Combine(Environment.SystemDirectory, "msiexec.exe"), "/x " + product.ToString("B") + " /norestart");
        }
        var command = Environment.ExpandEnvironmentVariables(registration.Command).Trim();
        if (command.Length is 0 or > 4096 || command.Any(char.IsControl)) { throw new IOException("UninstallCommandInvalid"); }
        int end; string file;
        if (command[0] == '"')
        {
            end = command.IndexOf('"', 1); if (end < 2) { throw new IOException("UninstallCommandInvalid"); }
            file = command[1..end]; end++;
        }
        else
        {
            end = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (end < 0) { throw new IOException("UninstallExecutableRequired"); }
            end += 4; file = command[..end];
        }
        if (end < command.Length && !char.IsWhiteSpace(command[end])) { throw new IOException("UninstallCommandInvalid"); }
        var arguments = command[end..].Trim();
        var name = Path.GetFileNameWithoutExtension(file);
        if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !Path.IsPathFullyQualified(file) || file.StartsWith(@"\\", StringComparison.Ordinal) ||
            file.Contains('~') || file[2..].Contains(':') || !string.Equals(file, Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(name, @"^(cmd|powershell|pwsh|wscript|cscript|mshta|rundll32|regsvr32|explorer|control|msiexec|reg|schtasks|wmic|python\d*|node)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
            Regex.IsMatch(arguments.Replace("\"", "", StringComparison.Ordinal), @"(^|\s)[/-]{1,2}(s|silent|verysilent|quiet|q|qn|qb|passive|suppressmsgboxes|force|force-reboot|forcerestart|restart|reboot)(\s|$|[=+:])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        { throw new IOException("UninstallInteractiveCommandRequired"); }
        var roots = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData };
        var installRoot = UninstallAnalysis.InstallRoot(registration.App);
        if (!(installRoot is not null && file.StartsWith(installRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) &&
            !roots.Select(Environment.GetFolderPath).Where(root => root.Length > 0).Any(root => file.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
        { throw new IOException("UninstallLocationUnsupported"); }
        return (file, arguments);
    }

    private static FileStream Open(string file)
    {
        for (var current = file; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            if ((File.GetAttributes(current) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) { throw new IOException("UninstallPathChanged"); }
        }
        if (new DriveInfo(Path.GetPathRoot(file)!).DriveType != DriveType.Fixed) { throw new IOException("UninstallLocalDriveRequired"); }
        var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is <= 0 or > 268435456) { stream.Dispose(); throw new IOException("UninstallExecutableBudget"); }
        return stream;
    }
    internal static Plan Preview(InstalledApplication app)
    {
        if (UninstallStore.IsStore(app))
        {
            var package = UninstallStore.CurrentAsync(app).GetAwaiter().GetResult();
            using var tool = Open(UninstallStore.Tool);
            return new(new(app with { Store = package }, "", false, false), UninstallStore.Tool, "", Convert.ToHexString(SHA256.HashData(tool)));
        }
        var registration = Read(app); var command = Command(registration);
        using var file = Open(command.File);
        return new(registration, command.File, command.Arguments, Convert.ToHexString(SHA256.HashData(file)));
    }
    internal static async Task<int?> RunAsync(Plan plan)
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("UninstallNormalUiRequired"); }
        WindowsRepair.AssertInstalled(Environment.ProcessPath ?? "");
        if (UninstallStore.IsStore(plan.Registration.App))
        {
            var package = await UninstallStore.CurrentAsync(plan.Registration.App).ConfigureAwait(false);
            using (var tool = Open(UninstallStore.Tool))
            {
                if (plan.File != UninstallStore.Tool || plan.Arguments.Length != 0) { throw new IOException("StorePlanChanged"); }
                plan.Claim(new(plan.Registration.App with { Store = package }, "", false, false), Convert.ToHexString(SHA256.HashData(tool)));
            }
            using var storeJournal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, plan.Id, "Ứng dụng · gỡ Store đã xác nhận", StartupManager.Hash(package.FullName));
            storeJournal.Append("Started", "Đã xác nhận gỡ gói Store cho người dùng hiện tại; dữ liệu ứng dụng có thể bị xóa, không cam kết hoàn tác.");
            try
            {
                var removed = await UninstallStore.RemoveAsync(package).ConfigureAwait(false);
                storeJournal.Append(removed ? "Verified" : "ExternalUnverified", removed ? "Windows không còn đăng ký gói Store này cho người dùng hiện tại; chưa xác minh tài khoản khác hay dữ liệu ngoài gói." : "Gói Store vẫn còn đăng ký; không tự chạy lại.");
                return removed ? 0 : 1;
            }
            catch
            {
                storeJournal.Append("ExternalUnverified", "Chưa xác minh kết quả gỡ Store; kiểm tra lại, không tự chạy lại.");
                throw;
            }
        }
        var current = Read(plan.Registration.App); var command = Command(current);
        if (command.File != plan.File || command.Arguments != plan.Arguments) { throw new IOException("UninstallCommandChanged"); }
        using var journal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, plan.Id, "Ứng dụng · gỡ đã xác nhận", StartupManager.Hash(current.App.EntryId + plan.BinaryHash));
        Process? process;
        using (var file = Open(plan.File))
        {
            plan.Claim(current, Convert.ToHexString(SHA256.HashData(file)));
            journal.Append("Started", "Đã xác nhận trình gỡ của " + current.App.Name + "; chưa xác minh kết quả, không cam kết khôi phục ứng dụng.");
            process = Process.Start(new ProcessStartInfo(plan.File, plan.Arguments) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(plan.File)! });
        }
        // Release the executable lock after launch: uninstallers may remove their own binary.
        // A vendor can delegate to another process; even exit 0 is NOT proof that removal completed.
        using (process)
        {
            if (process is null) { journal.Append("ExternalUnverified", "Không giữ được tiến trình trình gỡ; cần kiểm tra sau gỡ."); return null; }
            await process.WaitForExitAsync().ConfigureAwait(false); // Never kill or retry the vendor process.
            var code = process.ExitCode;
            journal.Append("ExternalUnverified", "Trình gỡ đã thoát, mã " + code + ". Chờ mọi cửa sổ trình gỡ đóng rồi kiểm tra sau gỡ; chưa kết luận gỡ thành công.");
            return code;
        }
    }
    internal static string ExitSummary(Registration registration, int? code)
    {
        if (UninstallStore.IsStore(registration.App))
        {
            return code == 0 ? "Windows không còn đăng ký gói Store này cho người dùng hiện tại. Kiểm tra sau gỡ để đối chiếu lại; không kết luận đã sạch dữ liệu ngoài gói hoặc tài khoản khác." : "Gói Store vẫn còn đăng ký hoặc chưa xác minh được kết quả. Không tự gỡ lại; bấm Kiểm tra sau gỡ.";
        }
        if (registration.Msi)
        {
            var message = code switch
            {
                0 => "Windows Installer báo đã hoàn tất.",
                1602 => "Windows Installer báo bạn đã hủy.",
                1605 => "Windows Installer không tìm thấy sản phẩm đã đăng ký.",
                1618 => "Một tác vụ Windows Installer khác đang chạy. Đợi tác vụ đó hoàn tất; Nexalyt không tự thử lại.",
                1641 => "Windows Installer báo đã khởi động quy trình khởi động lại.",
                3010 => "Windows Installer yêu cầu khởi động lại. Lưu công việc và tự khởi động lại khi thuận tiện.",
                null => "Chưa nhận được mã kết quả từ Windows Installer.",
                _ => "Windows Installer báo lỗi " + code + ". Không tự thử lại."
            };
            return message + " Chưa kết luận đã gỡ sạch; bấm Kiểm tra sau gỡ để đối chiếu.";
        }
        // Vendor EXE exit codes are vendor-defined; MSI codes cannot be inferred here.
        return "Trình gỡ đã trả quyền điều khiển" + (code is null ? "; chưa nhận được mã kết quả" : ", mã " + code) + ". Đợi mọi cửa sổ trình gỡ đóng rồi bấm Kiểm tra sau gỡ; chưa kết luận gỡ thành công.";
    }
}

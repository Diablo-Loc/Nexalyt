using System.IO;

namespace Nexalyt.Desktop;

// Disk-manager scope only. Existing cleanup/uninstaller admission is unchanged.
internal static class StorageDeletionPolicy
{
    internal static StorageAssessment Assess(string path, bool directory, FileAttributes attributes, DateTimeOffset modified, DateTimeOffset now)
    {
        var reason = ProtectedReason(path, directory, attributes);
        if (reason is not null) { return new("Protected", reason, false); }
        var old = DeepStorage.Classify(path, directory, attributes, modified, now);
        if (!directory && old.Category is "Recommended" or "Safe") { return old; }
        return new("Review", directory
            ? "Thư mục có thể chứa dữ liệu cá nhân/ứng dụng. Xem trước toàn bộ nhánh; chỉ xác nhận mục bạn nhận biết."
            : "Chưa có bằng chứng là rác. Có thể chọn xóa nếu bạn nhận biết tệp; đuôi tệp và dung lượng không quyết định độ an toàn.", true);
    }

    internal static string? ProtectedReason(string path, bool directory, FileAttributes attributes)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.Length > 1500 ||
            !path.Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) ||
            path.Split(Path.DirectorySeparatorChar).Skip(1).Any(part => part.Contains('~', StringComparison.Ordinal) || part.Length > 0 && !CleanerFileAccess.Component(part)))
        { return "Đường dẫn mạng, alias hoặc thành phần chưa xác minh; chọn đường dẫn cục bộ đầy đủ."; }
        if ((attributes & (FileAttributes.System | FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device)) != 0)
        { return "Mục hệ thống, liên kết hoặc dữ liệu offline; giữ lại để tránh tác động ngoài phạm vi."; }
        var volume = Path.GetPathRoot(path)!;
        if (Same(path, volume)) { return "Không xóa gốc ổ đĩa."; }
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var critical = new[]
        {
            windows, Path.Combine(volume, "Boot"), Path.Combine(volume, "EFI"), Path.Combine(volume, "Recovery"),
            Path.Combine(volume, "System Volume Information"), Path.Combine(volume, "$Recycle.Bin"),
            Path.Combine(volume, "Windows.old"), Path.Combine(volume, "$Windows.~BT"), Path.Combine(volume, "$Windows.~WS"),
            Path.Combine(volume, "Config.Msi"), Path.Combine(volume, "Documents and Settings"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows"),
            Path.Combine(local, "Microsoft", "Windows"), Path.Combine(roaming, "Microsoft", "Windows"),
            Path.Combine(local, "Packages"), Path.Combine(local, "Microsoft", "Credentials"),
            Path.Combine(roaming, "Microsoft", "Credentials"), Path.Combine(roaming, "Microsoft", "Protect"),
            Path.Combine(local, "Microsoft", "Vault"), Path.Combine(roaming, "Microsoft", "Crypto"),
            Path.Combine(profile, ".ssh"), Path.Combine(profile, ".aws"), Path.Combine(profile, ".codex"),
            Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), MaintenanceJournal.DefaultRoot,
            UninstallFileRecovery.DefaultRoot, Path.Combine(local, "Nexalyt.Preferences")
        };
        if (critical.Where(root => root.Length > 3).Any(root => Within(path, root) || directory && Within(root, path)))
        { return "Thành phần Windows, phục hồi/khởi động, thông tin bảo mật hoặc dữ liệu Nexalyt đang dùng; không xóa ở đây."; }
        var boundaries = new[] { profile, Path.GetDirectoryName(profile)!, local, roaming,
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) };
        if (directory && boundaries.Where(root => root.Length > 3).Any(root => Same(path, root)))
        { return "Đây là gốc hồ sơ hoặc vùng dùng chung. Chọn thư mục con cụ thể để tránh xóa hàng loạt dữ liệu hệ thống/ứng dụng."; }
        if (Same(Path.GetDirectoryName(path) ?? "", volume) && new[] { "pagefile.sys", "swapfile.sys", "hiberfil.sys", "bootmgr", "BOOTNXT" }.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
        { return "Tệp bộ nhớ hoặc khởi động của Windows; không xóa."; }
        return null;
    }

    internal static bool Same(string a, string b) => a.TrimEnd(Path.DirectorySeparatorChar).Equals(b.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
    internal static bool Within(string path, string root) => Same(path, root) || path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}

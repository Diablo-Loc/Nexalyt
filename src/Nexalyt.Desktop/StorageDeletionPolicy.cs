using System.IO;

namespace Nexalyt.Desktop;

// Disk-manager scope only. Existing cleanup/uninstaller admission is unchanged.
internal static class StorageDeletionPolicy
{
    // A query snapshots only well-known policy roots, never a deletion admission.
    // Preview/execution still call the regular path/identity/ACL checks afresh.
    internal sealed class QueryContext
    {
        internal readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        internal readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        internal readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        internal readonly string Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        internal readonly string ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        internal readonly string ProgramFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        internal readonly string Common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        internal readonly string Temp = SafeCleaner.Root("Temp tài khoản");
        private readonly Dictionary<string, string[]> _roots = new(StringComparer.OrdinalIgnoreCase);
        internal string[] Roots(string volume, Func<string[]> create)
        { if (!_roots.TryGetValue(volume, out var roots)) { roots = create(); _roots.Add(volume, roots); } return roots; }
    }
    internal static StorageAssessment Assess(string path, bool directory, FileAttributes attributes, DateTimeOffset modified, DateTimeOffset now, QueryContext? context = null)
    {
        var reason = ProtectedReason(path, directory, attributes, context);
        if (reason is not null) { return new("Protected", reason, false); }
        if (!directory && Path.GetExtension(path).ToLowerInvariant() is ".tmp" or ".temp" or ".cache" && Within(path, context?.Temp ?? SafeCleaner.Root("Temp tài khoản")))
        {
            var old = DeepStorage.Classify(path, false, attributes, modified, now);
            if (old.Category is "Recommended" or "Safe") { return old; }
        }
        return new("Review", directory
            ? "Thư mục có thể chứa dữ liệu cá nhân/ứng dụng. Xem trước toàn bộ nhánh; chỉ xác nhận mục bạn nhận biết."
            : "Chưa có bằng chứng là rác. Có thể chọn xóa nếu bạn nhận biết tệp; đuôi tệp và dung lượng không quyết định độ an toàn.", true);
    }

    internal static string? ProtectedReason(string path, bool directory, FileAttributes attributes, QueryContext? context = null)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.Length > 1500 ||
            !path.Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) ||
            path.Split(Path.DirectorySeparatorChar).Skip(1).Any(part => part.Contains('~', StringComparison.Ordinal) || part.Length > 0 && !CleanerFileAccess.Component(part)))
        { return "Đường dẫn mạng, alias hoặc thành phần chưa xác minh; chọn đường dẫn cục bộ đầy đủ."; }
        if ((attributes & (FileAttributes.System | FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device)) != 0)
        { return "Mục hệ thống, liên kết hoặc dữ liệu offline; giữ lại để tránh tác động ngoài phạm vi."; }
        var volume = Path.GetPathRoot(path)!;
        if (Same(path, volume)) { return "Không xóa gốc ổ đĩa."; }
        var windows = context?.Windows ?? Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var profile = context?.Profile ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = context?.Local ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = context?.Roaming ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string[] CreateCritical() =>
        [
            windows, Path.Combine(volume, "Boot"), Path.Combine(volume, "EFI"), Path.Combine(volume, "Recovery"),
            Path.Combine(volume, "System Volume Information"), Path.Combine(volume, "$Recycle.Bin"),
            Path.Combine(volume, "Windows.old"), Path.Combine(volume, "$Windows.~BT"), Path.Combine(volume, "$Windows.~WS"),
            Path.Combine(volume, "Config.Msi"), Path.Combine(volume, "Documents and Settings"),
            Path.Combine(context?.ProgramFiles ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps"),
            Path.Combine(context?.Common ?? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows"),
            Path.Combine(local, "Microsoft", "Windows"), Path.Combine(roaming, "Microsoft", "Windows"),
            Path.Combine(local, "Packages"), Path.Combine(local, "Microsoft", "Credentials"),
            Path.Combine(roaming, "Microsoft", "Credentials"), Path.Combine(roaming, "Microsoft", "Protect"),
            Path.Combine(local, "Microsoft", "Vault"), Path.Combine(roaming, "Microsoft", "Crypto"),
            Path.Combine(profile, ".ssh"), Path.Combine(profile, ".aws"), Path.Combine(profile, ".codex"),
            Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), MaintenanceJournal.DefaultRoot,
            UninstallFileRecovery.DefaultRoot, Path.Combine(local, "Nexalyt.Preferences")
        ];
        var critical = context is null ? CreateCritical() : context.Roots(volume, CreateCritical);
        if (critical.Where(root => root.Length > 3).Any(root => Within(path, root) || directory && Within(root, path)))
        { return "Thành phần Windows, phục hồi/khởi động, thông tin bảo mật hoặc dữ liệu Nexalyt đang dùng; không xóa ở đây."; }
        var boundaries = new[] { profile, Path.GetDirectoryName(profile)!, local, roaming,
            context?.Common ?? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            context?.ProgramFiles ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), context?.ProgramFilesX86 ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) };
        if (directory && boundaries.Where(root => root.Length > 3).Any(root => Same(path, root)))
        { return "Đây là gốc hồ sơ hoặc vùng dùng chung. Chọn thư mục con cụ thể để tránh xóa hàng loạt dữ liệu hệ thống/ứng dụng."; }
        if (Same(Path.GetDirectoryName(path) ?? "", volume) && new[] { "pagefile.sys", "swapfile.sys", "hiberfil.sys", "bootmgr", "BOOTNXT" }.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
        { return "Tệp bộ nhớ hoặc khởi động của Windows; không xóa."; }
        return null;
    }

    internal static bool Same(string a, string b) => a.AsSpan().TrimEnd(Path.DirectorySeparatorChar).Equals(b.AsSpan().TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
    internal static bool Within(string path, string root)
    {
        if (Same(path, root)) { return true; }
        var prefix = root.AsSpan().TrimEnd(Path.DirectorySeparatorChar);
        return path.Length > prefix.Length && path[prefix.Length] == Path.DirectorySeparatorChar && path.AsSpan(0, prefix.Length).Equals(prefix, StringComparison.OrdinalIgnoreCase);
    }
}

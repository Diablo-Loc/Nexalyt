using System.IO;

namespace Nexalyt.Desktop;

// Explicit manual sources only. This catalog never creates automatic cleanup authority.
internal static class CleanupSources
{
    internal const string ConfiguredTemp = "TEMP được cấu hình";
    internal const string CrashDumps = "Bản kết xuất lỗi cũ";
    internal static bool IsGroup(string group) => group is ConfiguredTemp or CrashDumps || BrowserCleanupSources.IsGroup(group);
    internal static string Root(string group) => group switch
    {
        ConfiguredTemp => ValidateConfiguredTemp(Path.GetTempPath(),
            Path.GetDirectoryName(Environment.SystemDirectory)!,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            [Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
             Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
             Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
             Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
             Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")]),
        CrashDumps => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps"),
        _ when BrowserCleanupSources.IsGroup(group) => BrowserCleanupSources.Root(group),
        _ => throw new IOException("CleanupSourceNotAllowed")
    };
    internal static string ValidateConfiguredTemp(string path, string windows, string profile, IReadOnlyList<string> protectedTrees)
    {
        if (!Path.IsPathFullyQualified(path)) { throw new IOException("ConfiguredTempNotLocal"); }
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        static bool TempName(string value) => value.Equals("Temp", StringComparison.OrdinalIgnoreCase) || value.Equals("Tmp", StringComparison.OrdinalIgnoreCase);
        var leaf = Path.GetFileName(root);
        var sessionTemp = leaf.Length is > 0 and <= 10 && leaf.All(char.IsAsciiDigit) && TempName(Path.GetFileName(Path.GetDirectoryName(root)!));
        if (root.Length < 4 || !char.IsAsciiLetter(root[0]) || root[1..3] != ":\\" || root.Length > 2048 ||
            !TempName(leaf) && !sessionTemp)
        { throw new IOException("ConfiguredTempUnrecognized"); }
        static bool Under(string child, string parent) => !string.IsNullOrEmpty(parent) &&
            (child.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)), StringComparison.OrdinalIgnoreCase) ||
             child.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)) + "\\", StringComparison.OrdinalIgnoreCase));
        var protectedNames = new[] { ".git", ".ssh", ".aws", ".codex" };
        if (root.Split('\\').Any(part => part.Contains("Nexalyt", StringComparison.OrdinalIgnoreCase) || protectedNames.Contains(part, StringComparer.OrdinalIgnoreCase)) ||
            Under(root, windows) || root.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(profile)), StringComparison.OrdinalIgnoreCase) ||
            protectedTrees.Any(tree => Under(root, tree))) { throw new IOException("ConfiguredTempProtected"); }
        return root;
    }
    internal static bool SeparateTempSource(string configured, string accountTemp, string windowsTemp)
    {
        static string Canonical(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        static bool Under(string child, string parent) => child.Equals(parent, StringComparison.OrdinalIgnoreCase) || child.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase);
        var source = Canonical(configured);
        return new[] { Canonical(accountTemp), Canonical(windowsTemp) }.All(existing => !Under(source, existing) && !Under(existing, source));
    }
    internal static string Eligibility(string group, string relative, DateTimeOffset modified, DateTimeOffset now)
    {
        if (BrowserCleanupSources.IsGroup(group)) { return BrowserCleanupSources.Eligibility(group, relative, modified, now); }
        if (group == ConfiguredTemp) { return "Có thể xem trước · TEMP được cấu hình, mọi loại tệp"; }
        if (group == CrashDumps)
        {
            if (!CleanerFileAccess.Component(relative) || Path.GetExtension(relative).ToLowerInvariant() is not (".dmp" or ".dxdmp" or ".dxdmp_preview"))
            { return "Không phải tệp kết xuất lỗi trực tiếp được hỗ trợ"; }
            return modified > now.AddDays(-30) ? "Giữ bản kết xuất lỗi dưới 30 ngày" : "Có thể xem trước · bản kết xuất lỗi từ 30 ngày";
        }
        return "Nguồn không được phép";
    }
}

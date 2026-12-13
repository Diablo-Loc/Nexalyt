using System.IO;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

// Explicit manual sources only. This catalog never creates automatic cleanup authority.
internal static class CleanupSources
{
    internal const string ConfiguredTemp = "TEMP được cấu hình";
    internal const string RecentLinks = "Windows Recent · shortcuts";
    internal const string Thumbnails = "Explorer thumbnails";
    internal const string DirectX = "DirectX D3DSCache";
    internal const string Reports = "Archived WER reports";
    internal const string CrashDumps = "Bản kết xuất lỗi cũ";
    internal static bool IsGroup(string group) => group is ConfiguredTemp or CrashDumps or RecentLinks or Thumbnails or DirectX or Reports || BrowserCleanupSources.IsGroup(group);
    internal static string Root(string group) => group switch
    {
        Thumbnails => AccountCache(@"Microsoft\Windows\Explorer"),
        DirectX => AccountCache("D3DSCache"),
        Reports => AccountCache(@"Microsoft\Windows\WER\ReportArchive"),
        RecentLinks => RecentRoot(),
        ConfiguredTemp => ConfiguredTempRoot(),
        CrashDumps => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps"),
        _ when BrowserCleanupSources.IsGroup(group) => BrowserCleanupSources.Root(group),
        _ => throw new IOException("CleanupSourceNotAllowed")
    };
    private static string AccountCache(string relative)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!Path.IsPathFullyQualified(local)) { throw new IOException("MissingAccountCacheRoot"); }
        return Path.Combine(local, relative);
    }
    private static string RecentRoot()
    {
        var account = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var recent = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        if (!Path.IsPathFullyQualified(account) || !string.Equals(recent, Path.Combine(account, "Microsoft", "Windows", "Recent"), StringComparison.OrdinalIgnoreCase))
        { throw new IOException("RecentRootUnverified"); }
        return recent;
    }
    // Path.GetTempPath may prefer TMP. Manual cleanup must honor the user's %TEMP%.
    internal static string ManualTempPath() => Environment.GetEnvironmentVariable("TEMP") is { Length: > 0 } value
        ? value : Path.GetTempPath();
    private static string ConfiguredTempRoot()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var downloads = CurrentDownloadsProtection(profile);
        return ValidateConfiguredTemp(ManualTempPath(), Path.GetDirectoryName(Environment.SystemDirectory)!, profile,
            [Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
             Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
             Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
             Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), .. downloads]);
    }
    private static IReadOnlyList<string> CurrentDownloadsProtection(string profile)
    {
        // This fixed read only adds exclusions. It never supplies a cleanup root.
        const string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";
        const string valueName = "{374DE290-123F-4565-9164-39C4925E467B}";
        try
        {
            using var account = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using var key = account.OpenSubKey(keyPath, writable: false) ?? throw new IOException("ConfiguredTempProtectionUnavailable");
            return DownloadsProtection(key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames),
                key.GetValueKind(valueName), profile, path => MaintenanceInspection.RequirePlainPath(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        { throw new IOException("ConfiguredTempProtectionUnavailable", error); }
    }
    // Raw values and the metadata check are supplied in tests: no registry lookup,
    // profile resolution or filesystem probe is needed to exercise this policy.
    internal static IReadOnlyList<string> DownloadsProtection(object? raw, RegistryValueKind kind, string profile, Action<string> inspectProtection)
    {
        try
        {
            if (raw is not string value || kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString))
            { throw new IOException("ConfiguredTempProtectionUnavailable"); }
            var account = ProtectionPath(profile);
            const string userProfile = "%USERPROFILE%";
            if (kind == RegistryValueKind.ExpandString && value.StartsWith(userProfile, StringComparison.OrdinalIgnoreCase) &&
                (value.Length == userProfile.Length || value[userProfile.Length] == '\\'))
            { value = account + value[userProfile.Length..]; }
            var actual = ProtectionPath(value);
            var locations = new[] { Path.Combine(account, "Downloads"), actual }.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            foreach (var location in locations) { inspectProtection(location); }
            return Array.AsReadOnly(locations);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        { throw new IOException("ConfiguredTempProtectionUnavailable", error); }
    }
    private static string ProtectionPath(string path)
    {
        // Check raw aliases before GetFullPath: .NET may otherwise query the
        // filesystem to expand an 8.3 name, and may leave an unresolved alias.
        if (path.Length is < 3 or > 2048 || !char.IsAsciiLetter(path[0]) || path[1..3] != ":\\" ||
            path.Any(char.IsControl) || path.Contains('~', StringComparison.Ordinal) || path.Contains('%', StringComparison.Ordinal) ||
            path[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries).Any(part => !CleanerFileAccess.Component(part)))
        { throw new IOException("ConfiguredTempProtectionUnavailable"); }
        var canonical = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (canonical.Length > 2048) { throw new IOException("ConfiguredTempProtectionUnavailable"); }
        return canonical;
    }
    internal static string ValidateConfiguredTemp(string path, string windows, string profile, IReadOnlyList<string> protectedTrees)
    {
        if (path.Contains('~', StringComparison.Ordinal) || windows.Contains('~', StringComparison.Ordinal) || profile.Contains('~', StringComparison.Ordinal) ||
            protectedTrees.Any(tree => tree.Contains('~', StringComparison.Ordinal))) { throw new IOException("ConfiguredTempUnrecognized"); }
        if (!Path.IsPathFullyQualified(path)) { throw new IOException("ConfiguredTempNotLocal"); }
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        static bool TempName(string value) => value.Equals("Temp", StringComparison.OrdinalIgnoreCase) || value.Equals("Tmp", StringComparison.OrdinalIgnoreCase);
        var leaf = Path.GetFileName(root);
        var sessionTemp = leaf.Length is > 0 and <= 10 && leaf.All(char.IsAsciiDigit) && TempName(Path.GetFileName(Path.GetDirectoryName(root)!));
        if (root.Length < 4 || !char.IsAsciiLetter(root[0]) || root[1..3] != ":\\" || root.Length > 2048 ||
            !TempName(leaf) && !sessionTemp)
        { throw new IOException("ConfiguredTempUnrecognized"); }
        static bool Under(string child, string parent)
        {
            if (string.IsNullOrEmpty(parent)) { return false; }
            var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent));
            return child.Equals(directory, StringComparison.OrdinalIgnoreCase) ||
                child.StartsWith(Path.EndsInDirectorySeparator(directory) ? directory : directory + "\\", StringComparison.OrdinalIgnoreCase);
        }
        var protectedNames = new[] { ".git", ".ssh", ".aws", ".codex" };
        if (root.Split('\\').Any(part => part.Contains("Nexalyt", StringComparison.OrdinalIgnoreCase) || protectedNames.Contains(part, StringComparer.OrdinalIgnoreCase)) ||
            Under(root, windows) || root.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(profile)), StringComparison.OrdinalIgnoreCase) ||
            protectedTrees.Any(tree => Under(root, tree))) { throw new IOException("ConfiguredTempProtected"); }
        return root;
    }
    internal static bool SeparateTempSource(string configured, string accountTemp, string windowsTemp)
    {
        static string Canonical(string path)
        {
            if (path.Contains('~', StringComparison.Ordinal)) { throw new IOException("ConfiguredTempUnrecognized"); }
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        static bool Under(string child, string parent) => child.Equals(parent, StringComparison.OrdinalIgnoreCase) ||
            child.StartsWith(Path.EndsInDirectorySeparator(parent) ? parent : parent + "\\", StringComparison.OrdinalIgnoreCase);
        var source = Canonical(configured);
        return new[] { Canonical(accountTemp), Canonical(windowsTemp) }.All(existing => !Under(source, existing) && !Under(existing, source));
    }
    internal static string Eligibility(string group, string relative, DateTimeOffset modified, DateTimeOffset now)
    {
        if (BrowserCleanupSources.IsGroup(group)) { return BrowserCleanupSources.Eligibility(group, relative, modified, now); }
        if (group is Thumbnails or DirectX or Reports)
        {
            var parts = relative.Split('\\');
            if (parts.Any(p => !CleanerFileAccess.Component(p))) { return "Giữ đường dẫn lạ"; }
            var name = parts[^1];
            var known = group switch
            {
                Thumbnails => parts.Length == 1 && name.StartsWith("thumbcache_", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".db", StringComparison.OrdinalIgnoreCase),
                DirectX => parts.Length <= 2 && Path.GetExtension(name).ToLowerInvariant() is ".bin" or ".idx" or ".cache" or ".toc",
                _ => parts.Length == 2 && name.Equals("Report.wer", StringComparison.OrdinalIgnoreCase)
                    && (parts[0].StartsWith("AppCrash_", StringComparison.OrdinalIgnoreCase) || parts[0].StartsWith("AppHang_", StringComparison.OrdinalIgnoreCase))
            };
            return known && modified <= now.AddDays(group == Reports ? -30 : -7) ? "Có thể xem trước · bộ nhớ đệm cũ" : "Giữ mục mới hoặc không nhận diện được";
        }
        if (group == RecentLinks)
        {
            return CleanerFileAccess.Component(relative) && relative.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                ? "Có thể xem trước · lối tắt Recent" : "Giữ tệp gốc và Jump List";
        }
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

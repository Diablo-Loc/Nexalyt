using System.IO;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record AppRegistration(string Key, string Executable, RegistryHive Hive = RegistryHive.CurrentUser, RegistryView View = RegistryView.Registry64, string Name = "", string Fingerprint = "")
{
    public string DeepKey { get; init; } = "";
    public string ValueName { get; init; } = "";
    public string RawValue { get; init; } = "";
    public RegistryValueKind ValueKind { get; init; } = RegistryValueKind.String;
}
internal sealed record UninstallBaseline(InstalledApplication App, DateTimeOffset At, StorageScanResult? Before,
    IReadOnlyList<AppRegistration> Registrations, string ScopeNote);
internal sealed record UninstallReview(bool RegistrationMissing, bool CoverageComplete, bool ExclusiveScope,
    StorageScanResult? After, IReadOnlyList<StorageEntry> Files, IReadOnlyList<RegistryResidue> Registrations, string Summary);
// Evidence-led analysis only. Never executes UninstallString, uses Win32_Product, deletes registry or guesses publisher folders.
internal static class UninstallAnalysis
{
    internal static bool SameEntry(InstalledApplication a, InstalledApplication b) => a.EntryId == b.EntryId && a.Name == b.Name && a.Version == b.Version && a.Publisher == b.Publisher && a.InstallLocation == b.InstallLocation;
    internal static bool Complete(IReadOnlyList<InstalledApplication> apps) => !apps.Any(a => !a.RealEntry);
    internal static bool Absent(InstalledApplication app, IReadOnlyList<InstalledApplication> apps) => Complete(apps) && !apps.Any(a => a.EntryId == app.EntryId);
    internal static bool ConfirmedAbsent(InstalledApplication app, IReadOnlyList<InstalledApplication> apps)
    {
        if (!Absent(app, apps)) { return false; }
        var parts = app.EntryId.Split('|');
        if (parts.Length != 3 || !Enum.TryParse<RegistryHive>(parts[0], out var hive) || hive is not (RegistryHive.CurrentUser or RegistryHive.LocalMachine) || !Enum.TryParse<RegistryView>(parts[1], out var view) || view is not (RegistryView.Registry64 or RegistryView.Registry32) || parts[2].Length is 0 or > 255 || parts[2].IndexOfAny(['\\', '/']) >= 0) { return false; }
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var key = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + parts[2], false);
            return key is null; // Missing DisplayName/hidden inventory is never treated as a missing key.
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }
    internal static string? InstallRoot(InstalledApplication app)
    {
        try
        {
            var raw = app.InstallLocation.Trim().Trim('"');
            if (raw.Length is < 4 or > 1500 || raw.Contains('~', StringComparison.Ordinal) || raw.StartsWith(@"\\", StringComparison.Ordinal) || !Path.IsPathFullyQualified(raw)) { return null; }
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
            if (root.Split('\\').Any(p => p.Contains('~', StringComparison.Ordinal)) || root.Length <= 3 || root.Split('\\', StringSplitOptions.RemoveEmptyEntries).Length < 3) { return null; }
            var sensitive = new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86) };
            if (sensitive.Where(s => s.Length > 0).Any(s => Within(root, s))) { return null; }
            var boundaries = new[] { Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 };
            if (boundaries.Select(Environment.GetFolderPath).Any(p => p.Length > 0 && p.Equals(root, StringComparison.OrdinalIgnoreCase))) { return null; }
            return root;
        }
        catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException) { return null; }
    }
    internal static bool Within(string path, string root) => (Path.TrimEndingDirectorySeparator(path) + "\\").StartsWith(Path.TrimEndingDirectorySeparator(root) + "\\", StringComparison.OrdinalIgnoreCase);
    internal static bool Exclusive(InstalledApplication selected, IReadOnlyList<InstalledApplication> apps)
    {
        var root = InstallRoot(selected); if (root is null || !Complete(apps)) { return false; }
        return !apps.Where(a => a.RealEntry && a.EntryId != selected.EntryId).Select(InstallRoot).OfType<string>().Any(other => Within(root, other) || Within(other, root));
    }
    internal static string? IconExecutable(string value)
    {
        var raw = value.Trim(); var comma = raw.LastIndexOf(',');
        if (comma >= 0 && int.TryParse(raw[(comma + 1)..].Trim(), out _)) { raw = raw[..comma]; }
        raw = raw.Trim().Trim('"');
        return raw.Length <= 1500 && Path.IsPathFullyQualified(raw) && !raw.StartsWith(@"\\", StringComparison.Ordinal) && raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFullPath(raw) : null;
    }
    internal static IReadOnlyList<AppRegistration> ReadRegistrations(InstalledApplication app)
    {
        // Exact App Paths match only, no subtree/fuzzy/publisher scans. No registry write API in this reader.
        var matches = new List<AppRegistration>(); var executable = IconExecutable(app.DisplayIcon); if (executable is null) { return matches; }
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view); using var paths = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths", false);
                    if (paths is null) { continue; }
                    var names = paths.GetSubKeyNames(); if (names.Length > 256) { matches.Add(new($"{hive} · {view} · App Paths vượt giới hạn", "")); }
                    foreach (var name in names.Take(256))
                    {
                        using var item = paths.OpenSubKey(name, false);
                        if (item?.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string target && IconExecutable(target) is { } path && path.Equals(executable, StringComparison.OrdinalIgnoreCase))
                        { matches.Add(new($"{hive} · {view} · App Paths\\{name}", path, hive, view, name, UninstallRegistry.Fingerprint(item))); }
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
                { matches.Add(new($"{hive} · {view} · App Paths chưa đọc đủ", "")); }
            }
        }
        return matches;
    }
    internal static Task<UninstallBaseline> PrepareAsync(InstalledApplication app, IReadOnlyList<InstalledApplication> inventory, CancellationToken token) =>
        PrepareCoreAsync(DeepRegistry.Discover(app, token), app, inventory, token);
    // Supplied registry evidence keeps owned fixtures independent from host application inventory.
    internal static async Task<UninstallBaseline> PrepareCoreAsync(IReadOnlyList<AppRegistration> registrations, InstalledApplication app, IReadOnlyList<InstalledApplication> inventory, CancellationToken token)
    {
        if (!app.RealEntry || !inventory.Any(a => SameEntry(a, app))) { throw new IOException("ApplicationChanged"); }
        var root = InstallRoot(app); StorageScanResult? before = null;
        if (root is not null && Directory.Exists(root)) { before = await DeepStorage.ScanAsync([root], TimeSpan.FromSeconds(3), null, token, 10000).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(app, DateTimeOffset.UtcNow, before, registrations, root is null ? "Thiếu InstallLocation hợp lệ; không đoán thư mục từ tên/nhà phát hành." : Exclusive(app, inventory) ? "Nguồn: InstallLocation; chưa thấy ứng dụng khác đăng ký thư mục chồng lặp. Không chứng minh quyền sở hữu mọi tệp." : "Phạm vi chồng lặp/kiểm kê thiếu; chỉ xem, không cho dọn từ luồng này.");
    }
    internal static Task<UninstallReview> ReviewAsync(UninstallBaseline baseline, IReadOnlyList<InstalledApplication> apps, CancellationToken token) =>
        ReviewCoreAsync(ConfirmedAbsent(baseline.App, apps), baseline, apps, token);
    // Supplied registration-presence evidence is used only by isolated tests; production always reads the exact key above.
    internal static async Task<UninstallReview> ReviewCoreAsync(bool registrationMissing, UninstallBaseline baseline, IReadOnlyList<InstalledApplication> apps, CancellationToken token)
    {
        if (DateTimeOffset.UtcNow - baseline.At > TimeSpan.FromMinutes(30)) { throw new IOException("BaselineExpired"); }
        var app = baseline.App; var missing = registrationMissing && Absent(app, apps); var exclusive = Exclusive(app, apps); var root = InstallRoot(app); StorageScanResult? after = null;
        if (baseline.Before is not null && root is not null && Directory.Exists(root)) { after = await DeepStorage.ScanAsync([root], TimeSpan.FromSeconds(3), null, token, 10000).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        var originals = baseline.Before?.Files.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase) ?? [];
        var candidates = after?.Files.Select(f =>
        {
            var same = originals.TryGetValue(f.Path, out var old) && old.Bytes == f.Bytes && old.Modified == f.Modified;
            var removable = missing && exclusive && same && f.CanSelect;
            var reason = !missing ? "Ứng dụng còn đăng ký hoặc chưa đọc đủ nguồn; không dọn." : !exclusive ? "Nguồn thiếu/chồng lặp với ứng dụng khác; chỉ xem." : !same ? "Mới xuất hiện/đã đổi/ngoài mẫu trước gỡ; chưa đủ bằng chứng." : "Đã quan sát trước gỡ tại InstallLocation; không đổi kích thước/thời gian. Có thể là dữ liệu cá nhân, chỉ xóa sau xác nhận.";
            return new StorageEntry(f.Path, false, f.Bytes, f.Modified, new(removable ? "Review" : "Protected", removable ? reason : reason + " " + f.Reason, removable));
        }).ToArray() ?? [];
        var live = !baseline.Registrations.Any(r => r.DeepKey.Length > 0 || r.Executable.Length > 0) ? Array.Empty<AppRegistration>() : DeepRegistry.Discover(app, token);
        var registrationRows = baseline.Registrations.Where(r => r.DeepKey.Length > 0 || r.Executable.Length > 0).Select(r =>
        {
            var current = live.FirstOrDefault(n => n.Key == r.Key && n.Executable == r.Executable && n.Fingerprint == r.Fingerprint);
            var observed = baseline.Before?.Files.Any(f => f.Path.Equals(r.Executable, StringComparison.OrdinalIgnoreCase)) == true;
            var eligible = r.DeepKey.Length > 0 ? DeepRegistry.Eligible(r, current, baseline, missing, exclusive) : missing && exclusive && observed && current is not null && r.Hive == RegistryHive.CurrentUser && UninstallRegistry.ValidName(r.Name) && UninstallRegistry.MissingExecutable(r.Executable);
            return new RegistryResidue(r, eligible, eligible ? "Giá trị khớp đường dẫn cài đặt đã ghi nhận; khóa/giá trị không đổi, ứng dụng không còn đăng ký. Chỉ dọn đúng giá trị; có bản khôi phục. HKLM cần UAC." : "Chỉ xem: chưa đủ bằng chứng, executable còn tồn tại/không đọc được, khóa đã đổi hoặc phạm vi dùng chung/hệ thống. Không xóa khóa/cây Registry.");
        }).ToArray(); var status = !Complete(apps) ? "Kiểm kê ứng dụng chưa đầy đủ; chưa xác minh gỡ." : missing ? "Không còn mục đăng ký cũ trong các nguồn đã đọc; chưa chứng minh đã gỡ sạch." : "Ứng dụng vẫn còn mục đăng ký; có thể chưa gỡ, đã hủy hoặc đăng ký còn sót. Không tự xóa Registry.";
        return new(missing, Complete(apps), exclusive, after, candidates, registrationRows,
            status + $" {candidates.Length} tệp trong mẫu lớn nhất; thư mục chỉ xem; Registry có phạm vi chọn riêng. Không có tệp bị xóa.");
    }
}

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
    IReadOnlyList<AppRegistration> Registrations, string ScopeNote)
{
    public IReadOnlyList<string> DataRoots { get; init; } = [];
}
internal sealed record UninstallReview(bool RegistrationMissing, bool CoverageComplete, bool ExclusiveScope,
    StorageScanResult? After, IReadOnlyList<StorageEntry> Files, IReadOnlyList<RegistryResidue> Registrations, string Summary);
// Evidence-led analysis only. Never executes UninstallString, uses Win32_Product, deletes registry or guesses publisher folders.
internal static class UninstallAnalysis
{
    internal const int LegacyRetainedFiles = 4096;
    internal static bool ResiduePathAllowed(string path, string root, FileAttributes attributes = 0)
    {
        if (!Within(path, root) || path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
            InstallRoot(new InstalledApplication("Scope", "", "", "") { InstallLocation = root }) != root ||
            (attributes & (FileAttributes.System | FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Encrypted | FileAttributes.ReadOnly)) != 0) { return false; }
        var parts = path.Split('\\');
        var protectedNames = new[] { "Windows", "Common Files", "WindowsApps", "$Recycle.Bin", "System Volume Information", "Recovery", ".git", ".ssh", ".aws", ".codex" };
        if (parts.Any(part => part.Contains('~') || part.Contains("Nexalyt", StringComparison.OrdinalIgnoreCase) || protectedNames.Contains(part, StringComparer.OrdinalIgnoreCase))) { return false; }
        return Path.GetExtension(path).ToLowerInvariant() is not (".exe" or ".dll" or ".sys" or ".msi" or ".msp" or ".com" or ".bat" or ".cmd" or ".ps1" or ".lnk" or ".vhd" or ".vhdx" or ".iso" or ".nxbench" or ".nxmaint" or ".pfx" or ".pem" or ".key" or ".kdbx");
    }
    internal static bool ResidueMatches(UninstallBaseline baseline, string path, long bytes, DateTimeOffset modified) =>
        RootFor(baseline, path) is { } root && ResiduePathAllowed(path, root) &&
        baseline.Before is { Cancelled: false } before && (before.Files is UninstallEvidenceIndex index ? index.Matches(path, bytes, modified) : before.Files.Any(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase) && f.Bytes == bytes && f.Modified == modified));
    internal static string[] EvidenceRoots(InstalledApplication app, IReadOnlyList<string>? dataRoots = null)
    {
        if (UninstallStore.IsStore(app))
        {
            if (dataRoots is { Count: > 0 }) { throw new IOException("StorePackageDataManagedByWindows"); }
            return [];
        }
        if (dataRoots is { Count: > 8 }) { throw new IOException("TooManyApplicationDataRoots"); }
        var roots = new List<string>();
        if (InstallRoot(app) is { } install) { roots.Add(install); }
        foreach (var value in dataRoots ?? [])
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
            var bases = new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData }.Select(Environment.GetFolderPath);
            var sensitive = new[] { "Windows", "Microsoft", "Packages", "Credentials", "Protect", "Vault", "Crypto", "Nexalyt.Maintenance", ".ssh", ".aws", ".codex" };
            if (InstallRoot(app with { InstallLocation = root }) is null || !bases.Any(p => p.Length > 0 && Within(root, p) && !root.Equals(p, StringComparison.OrdinalIgnoreCase)) ||
                root.Equals(Path.TrimEndingDirectorySeparator(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) || root.Split('\\').Any(part => sensitive.Contains(part, StringComparer.OrdinalIgnoreCase)))
            { throw new IOException("ApplicationDataScopeRejected"); }
            if (roots.Any(other => Within(root, other) || Within(other, root))) { throw new IOException("OverlappingApplicationDataRoots"); }
            roots.Add(root);
        }
        return roots.ToArray();
    }
    internal static string? RootFor(UninstallBaseline baseline, string path) => EvidenceRoots(baseline.App, baseline.DataRoots).FirstOrDefault(root => Within(path, root));
    internal static bool SameEntry(InstalledApplication a, InstalledApplication b) => a.EntryId == b.EntryId && a.Name == b.Name && a.Version == b.Version && a.Publisher == b.Publisher && a.InstallLocation == b.InstallLocation && a.Store == b.Store;
    internal static bool Complete(IReadOnlyList<InstalledApplication> apps) => !apps.Any(a => !a.RealEntry);
    internal static bool CompleteFor(InstalledApplication app, IReadOnlyList<InstalledApplication> apps) => Complete(apps.Where(a => UninstallStore.IsStore(a) == UninstallStore.IsStore(app)).ToArray());
    internal static bool Absent(InstalledApplication app, IReadOnlyList<InstalledApplication> apps) => CompleteFor(app, apps) && !apps.Any(a => a.EntryId == app.EntryId);
    internal static bool ConfirmedAbsent(InstalledApplication app, IReadOnlyList<InstalledApplication> apps)
    {
        if (UninstallStore.IsStore(app)) { return false; } // Store absence comes only from a fresh Appx inventory, never Registry/file inference.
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
        if (UninstallStore.IsStore(app)) { return null; }
        try
        {
            var raw = app.InstallLocation.Trim().Trim('"');
            if (raw.Length is < 4 or > 1500 || raw.Contains('~', StringComparison.Ordinal) || raw.StartsWith(@"\\", StringComparison.Ordinal) || !Path.IsPathFullyQualified(raw)) { return null; }
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
            if (root.Split('\\').Any(p => p.Contains('~', StringComparison.Ordinal) || new[] { "WindowsApps", "WpSystem", "SystemApps" }.Contains(p, StringComparer.OrdinalIgnoreCase)) || root.Length <= 3 || root.Split('\\', StringSplitOptions.RemoveEmptyEntries).Length < 3) { return null; }
            var sensitive = new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86) };
            if (sensitive.Where(s => s.Length > 0).Any(s => Within(root, s))) { return null; }
            var boundaries = new[] { Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 };
            if (boundaries.Select(Environment.GetFolderPath).Any(p => p.Length > 0 && p.Equals(root, StringComparison.OrdinalIgnoreCase))) { return null; }
            return root;
        }
        catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException) { return null; }
    }
    internal static bool Within(string path, string root) => (Path.TrimEndingDirectorySeparator(path) + "\\").StartsWith(Path.TrimEndingDirectorySeparator(root) + "\\", StringComparison.OrdinalIgnoreCase);
    internal static bool Exclusive(InstalledApplication selected, IReadOnlyList<InstalledApplication> apps, IReadOnlyList<string>? dataRoots = null)
    {
        var roots = EvidenceRoots(selected, dataRoots); if (roots.Length == 0 || !CompleteFor(selected, apps)) { return false; }
        return !apps.Where(a => a.RealEntry && a.EntryId != selected.EntryId).Select(InstallRoot).OfType<string>().Any(other => roots.Any(root => Within(root, other) || Within(other, root)));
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
    internal static Task<UninstallBaseline> PrepareAsync(InstalledApplication app, IReadOnlyList<InstalledApplication> inventory, CancellationToken token, IProgress<StorageScanProgress>? progress = null, IReadOnlyList<string>? dataRoots = null) =>
        PrepareCoreAsync(UninstallStore.IsStore(app) ? [] : DeepRegistry.Discover(app, token), app, inventory, token, progress, dataRoots, UninstallEvidenceIndex.DefaultRoot);
    // Supplied registry evidence keeps owned fixtures independent from host application inventory.
    internal static async Task<UninstallBaseline> PrepareCoreAsync(IReadOnlyList<AppRegistration> registrations, InstalledApplication app, IReadOnlyList<InstalledApplication> inventory, CancellationToken token, IProgress<StorageScanProgress>? progress = null, IReadOnlyList<string>? dataRoots = null, string? evidenceRoot = null)
    {
        if (!app.RealEntry || !inventory.Any(a => SameEntry(a, app))) { throw new IOException("ApplicationChanged"); }
        if (UninstallStore.IsStore(app))
        {
            token.ThrowIfCancellationRequested();
            if (app.Store is not { } package || !UninstallStore.CanRemove(package) || !CompleteFor(app, inventory) || dataRoots is { Count: > 0 }) { throw new IOException("StoreSelectionUnverified"); }
            return new(app, DateTimeOffset.UtcNow, null, [], "Microsoft Store · gỡ đúng gói của người dùng hiện tại qua Windows. Có thể xóa dữ liệu ứng dụng; không cam kết hoàn tác. Không xóa tay WindowsApps hoặc Registry; không gỡ cho tài khoản khác.");
        }
        var root = InstallRoot(app); var roots = EvidenceRoots(app, dataRoots); StorageScanResult? before = null;
        if (roots.Length > 0) { before = await ScanAllAsync(roots, evidenceRoot ?? throw new IOException("UninstallEvidenceRootRequired"), token, progress).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(app, DateTimeOffset.UtcNow, before, registrations, root is null ? "Thiếu InstallLocation hợp lệ; không đoán thư mục từ tên/nhà phát hành." : Exclusive(app, inventory, dataRoots) ? "Nguồn: InstallLocation và thư mục dữ liệu đã xác nhận; chưa thấy ứng dụng khác đăng ký thư mục chồng lặp. Không chứng minh quyền sở hữu mọi tệp." : "Phạm vi chồng lặp/kiểm kê thiếu; chỉ xem, không cho dọn từ luồng này.") { DataRoots = Array.AsReadOnly((dataRoots ?? []).ToArray()) };
    }
    private static async Task<StorageScanResult> ScanAllAsync(string[] roots, string evidenceRoot, CancellationToken token, IProgress<StorageScanProgress>? progress, Func<string, long, DateTimeOffset, FileAttributes, StorageAssessment>? assess = null)
    {
        if (roots.Any(root => Within(evidenceRoot, root) || Within(root, evidenceRoot))) { throw new IOException("UninstallEvidenceOverlapsApplication"); }
        using var builder = new UninstallEvidenceIndex.Builder(evidenceRoot); using var traversal = new DeepStorage.Traversal();
        long entries = 0, files = 0, bytes = 0, skipped = 0; var elapsed = TimeSpan.Zero; var gaps = new List<string>(); StorageScanResult result;
        do
        {
            token.ThrowIfCancellationRequested();
            var baseEntries = entries; var baseFiles = files; var baseBytes = bytes; var baseSkipped = skipped; var baseElapsed = elapsed;
            var report = progress is null ? null : new Progress<StorageScanProgress>(p => progress.Report(p with { Entries = baseEntries + p.Entries, Files = baseFiles + p.Files, Bytes = baseBytes + p.Bytes, Skipped = baseSkipped + p.Skipped, Elapsed = baseElapsed + p.Elapsed }));
            result = await DeepStorage.ScanAsync(roots, TimeSpan.FromMinutes(30), report, token, retainedFiles: 1, traversal: traversal,
                observeFile: (path, size, modified, attributes) => builder.Append(path, size, modified, assess?.Invoke(path, size, modified, attributes))).ConfigureAwait(false);
            entries += result.Entries; files += result.FileCount; bytes += result.Bytes; skipped += result.Skipped; elapsed += result.Elapsed;
            gaps.AddRange(result.Gaps.Take(Math.Max(0, 32 - gaps.Count)));
            token.ThrowIfCancellationRequested();
        } while (!traversal.Ended);
        var index = builder.Seal(token);
        if (index.Count != files) { throw new IOException("UninstallEvidenceCountMismatch"); }
        if (assess is not null) { index.MakeTransient(); }
        return result with { Files = index, Entries = entries, FileCount = files, Bytes = bytes, Skipped = skipped, Elapsed = elapsed, Partial = skipped > 0, Cancelled = false, Limit = skipped > 0 ? "Có vùng chưa đọc được; chưa xác minh toàn bộ phạm vi" : "", Gaps = gaps };
    }
    internal static Task<UninstallReview> ReviewAsync(UninstallBaseline baseline, IReadOnlyList<InstalledApplication> apps, CancellationToken token, IProgress<StorageScanProgress>? progress = null)
    {
        if (!UninstallStore.IsStore(baseline.App)) { return ReviewCoreAsync(ConfirmedAbsent(baseline.App, apps), baseline, apps, token, progress); }
        token.ThrowIfCancellationRequested();
        var complete = CompleteFor(baseline.App, apps); var absent = Absent(baseline.App, apps);
        return Task.FromResult(new UninstallReview(absent, complete, false, null, [], [], !complete ? "Chưa đọc đủ ứng dụng Store; chưa xác minh việc gỡ." : absent ? "Windows không còn đăng ký gói Store này cho người dùng hiện tại. Không kết luận về tài khoản khác hay phần dư bên ngoài gói; không xóa tay dữ liệu gói." : "Gói Store vẫn còn đăng ký cho người dùng hiện tại, có thể đã cập nhật phiên bản. Chưa xác minh đã gỡ."));
    }
    // Supplied registration-presence evidence is used only by isolated tests; production always reads the exact key above.
    internal static async Task<UninstallReview> ReviewCoreAsync(bool registrationMissing, UninstallBaseline baseline, IReadOnlyList<InstalledApplication> apps, CancellationToken token, IProgress<StorageScanProgress>? progress = null)
    {
        var app = baseline.App; var missing = registrationMissing && Absent(app, apps); var exclusive = Exclusive(app, apps, baseline.DataRoots); var roots = EvidenceRoots(app, baseline.DataRoots); StorageScanResult? after = null;
        if (baseline.Before?.Files is UninstallEvidenceIndex originalIndex) { _ = UninstallEvidenceIndex.Open(originalIndex.Receipt, token); }
        using var lookup = (baseline.Before?.Files as UninstallEvidenceIndex)?.CreateLookup();
        if (baseline.Before is not null && roots.Length > 0)
        {
            var evidenceRoot = baseline.Before.Files is UninstallEvidenceIndex stored ? stored.Receipt.Root : UninstallEvidenceIndex.DefaultRoot;
            after = await ScanAllAsync(roots, evidenceRoot, token, progress, (path, size, modified, attributes) =>
            {
                var same = baseline.Before is { Cancelled: false } && (lookup?.Matches(path, size, modified) ?? ResidueMatches(baseline, path, size, modified));
                var removable = missing && exclusive && same && RootFor(baseline, path) is { } fileRoot && ResiduePathAllowed(path, fileRoot, attributes);
                var reason = !missing ? "Ứng dụng còn đăng ký hoặc chưa đọc đủ nguồn; không dọn." : !exclusive ? "Nguồn thiếu/chồng lặp với ứng dụng khác; chỉ xem." : !same ? "Mới xuất hiện hoặc đã đổi so với trước gỡ; chưa đủ bằng chứng." : "Đã đối chiếu bản ghi trước gỡ; không đổi kích thước/thời gian. Có thể là dữ liệu cá nhân, chỉ xóa sau xác nhận và sao lưu.";
                return new(removable ? "Review" : "Protected", reason, removable);
            }).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        var candidates = after?.Files ?? [];
        var live = !baseline.Registrations.Any(r => r.DeepKey.Length > 0 || r.Executable.Length > 0) ? Array.Empty<AppRegistration>() : DeepRegistry.Discover(app, token);
        var registrationRows = baseline.Registrations.Where(r => r.DeepKey.Length > 0 || r.Executable.Length > 0).Select(r =>
        {
            var current = live.FirstOrDefault(n => n.Key == r.Key && n.Executable == r.Executable && n.Fingerprint == r.Fingerprint);
            var observed = lookup?.Matches(r.Executable) ?? baseline.Before?.Files.Any(f => f.Path.Equals(r.Executable, StringComparison.OrdinalIgnoreCase)) == true;
            var eligible = r.DeepKey.Length > 0 ? DeepRegistry.Eligible(r, current, baseline, missing, exclusive) : missing && exclusive && observed && current is not null && r.Hive == RegistryHive.CurrentUser && UninstallRegistry.ValidName(r.Name) && UninstallRegistry.MissingExecutable(r.Executable);
            return new RegistryResidue(r, eligible, eligible ? "Giá trị khớp đường dẫn cài đặt đã ghi nhận; khóa/giá trị không đổi, ứng dụng không còn đăng ký. Chỉ dọn đúng giá trị; có bản khôi phục. HKLM cần UAC." : "Chỉ xem: chưa đủ bằng chứng, executable còn tồn tại/không đọc được, khóa đã đổi hoặc phạm vi dùng chung/hệ thống. Không xóa khóa/cây Registry.");
        }).ToArray(); var status = !CompleteFor(app, apps) ? "Kiểm kê ứng dụng chưa đầy đủ; chưa xác minh gỡ." : missing ? "Không còn mục đăng ký cũ trong các nguồn đã đọc; chưa chứng minh đã gỡ sạch." : "Ứng dụng vẫn còn mục đăng ký; có thể chưa gỡ, đã hủy hoặc đăng ký còn sót. Không tự xóa Registry.";
        return new(missing, CompleteFor(app, apps), exclusive, after, candidates, registrationRows,
            status + $" Đã đối chiếu {candidates.Count:N0} tệp đã đọc, không lấy mẫu theo dung lượng; {(after?.Partial == true ? "có vùng chưa đọc được" : "hết phạm vi đã quét")}. Thư mục chỉ xem; Registry có phạm vi chọn riêng. Không có tệp bị xóa.");
    }
}

// Protected metadata checkpoint, not a backup of an application or permission to remove residue.
// Reuses MaintenanceJournal/DPAPI and fresh per-operation admission; no new persistence engine.
internal static class UninstallCheckpoints
{
    internal const string Action = "Ứng dụng · bản ghi trước gỡ";
    private const string Marker = "NXAPPSNAPSHOT1:";
    private const int MaximumBytes = 2 * 1024 * 1024, ChunkBytes = 1600;
    private static readonly System.Text.Json.JsonSerializerOptions Json = new() { MaxDepth = 8, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
    private sealed record FileSample(string Path, long Bytes, DateTimeOffset Modified);
    private sealed record Document(int Version, InstalledApplication App, DateTimeOffset At, bool Observed, long FileCount, FileSample[] Files, AppRegistration[] Registrations, string Note, string[]? DataRoots = null,
        UninstallIndexReceipt? Index = null, long ObservedBytes = 0, long Skipped = 0, bool Partial = true, string[]? Gaps = null);
    private sealed record Segment(int Version, Guid Id, long Sequence, int Index, int Count, string Digest, string Data);
    private static (MaintenanceHistoryEntry Row, Segment Segment)[] Records(string root)
    {
        return MaintenanceJournal.ReadRecords(root, Action).Select(row =>
        {
            if (!row.Evidence.StartsWith(Marker, StringComparison.Ordinal)) { throw new IOException("UninstallCheckpointFormat"); }
            var segment = System.Text.Json.JsonSerializer.Deserialize<Segment>(row.Evidence[Marker.Length..], Json) ?? throw new IOException("UninstallCheckpointFormat");
            if (segment.Version != 1 || segment.Id == Guid.Empty || segment.Sequence <= 0 || segment.Sequence == long.MaxValue || segment.Count is < 1 or > 1311 || segment.Index < 0 || segment.Index > segment.Count ||
                segment.Digest is not { Length: 64 } || !segment.Digest.All(char.IsAsciiHexDigit) || segment.Data is null || segment.Data.Length > 2200 || row.State is not ("Started" or "SnapshotPart" or "Completed" or "Partial"))
            { throw new IOException("UninstallCheckpointInvalid"); }
            return (row, segment);
        }).ToArray();
    }
    private static void Validate(Document document)
    {
        if (document.Version is not (1 or 2) || document.App is null || !document.App.RealEntry || document.App.Name is not { Length: > 0 and <= 500 } || document.App.EntryId is not { Length: > 0 and <= 1500 } || document.App.InstallLocation is null || document.App.Version is null || document.App.Publisher is null || document.App.Source is null ||
            document.Files is null || document.Files.Length > UninstallAnalysis.LegacyRetainedFiles || document.Registrations is null || document.Registrations.Length > 512 || document.FileCount < document.Files.Length ||
            document.Note is null || document.Note.Length > 3000 || document.At > DateTimeOffset.UtcNow.AddSeconds(10) || !document.Observed && (document.Files.Length != 0 || document.FileCount != 0))
        { throw new IOException("UninstallCheckpointRejected"); }
        if (document.Version == 2 && (document.Index is null || document.Files.Length != 0 || !document.Observed || document.Index.Count != document.FileCount || document.Index.Bytes != document.ObservedBytes || document.Skipped < 0 || document.Gaps is null || document.Gaps.Length > 32) || document.Version == 1 && document.Index is not null) { throw new IOException("UninstallCheckpointIndexRejected"); }
        if (UninstallStore.IsStore(document.App))
        {
            // Display names/publishers are decoration; canonical package/version/location remain exact.
            if (document.App.Store is not { } package || !UninstallAnalysis.SameEntry(document.App, UninstallStore.Application(package) with { Name = document.App.Name, Publisher = document.App.Publisher }) || document.App.StoreInventoryGap || document.Observed || document.Files.Length != 0 || document.Registrations.Length != 0 || document.DataRoots is { Length: > 0 })
            { throw new IOException("StoreCheckpointScopeRejected"); }
        }
        var scopes = UninstallAnalysis.EvidenceRoots(document.App, document.DataRoots);
        if (document.Files.Any(file => file is null || file.Path is not { Length: > 0 and <= 1500 } || file.Bytes < 0 || scopes.Length == 0 || !Path.IsPathFullyQualified(file.Path) || !Path.GetFullPath(file.Path).Equals(file.Path, StringComparison.OrdinalIgnoreCase) || !scopes.Any(root => UninstallAnalysis.Within(file.Path, root))) ||
            document.Files.Select(f => f.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != document.Files.Length ||
            document.Registrations.Any(item => item is null || item.Key is null || item.Executable is null || item.DeepKey is null || item.RawValue is null || item.Fingerprint is null))
        { throw new IOException("UninstallCheckpointScopeRejected"); }
        try { _ = document.Files.Sum(file => file.Bytes); } catch (OverflowException error) { throw new IOException("UninstallCheckpointSizeLimit", error); }
    }
    internal static UninstallBaseline Save(UninstallBaseline baseline, string root)
    {
        var evidenceIndex = baseline.Before?.Files as UninstallEvidenceIndex;
        var document = new Document(evidenceIndex is null ? 1 : 2, baseline.App, baseline.At, baseline.Before is not null, baseline.Before?.FileCount ?? 0,
            evidenceIndex is null ? baseline.Before?.Files.Select(file => new FileSample(file.Path, file.Bytes, file.Modified)).ToArray() ?? [] : [], baseline.Registrations.ToArray(), baseline.ScopeNote, baseline.DataRoots.ToArray(),
            evidenceIndex?.Receipt, baseline.Before?.Bytes ?? 0, baseline.Before?.Skipped ?? 0, baseline.Before?.Partial ?? false, baseline.Before?.Gaps.ToArray() ?? []);
        Validate(document); var data = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(document, Json);
        while (document.Version == 1 && data.Length > MaximumBytes && (document.Files.Length > 0 || document.Registrations.Length > 0))
        {
            document = document.Files.Length >= document.Registrations.Length
                ? document with { Files = document.Files.Take(document.Files.Length / 2).ToArray() }
                : document with { Registrations = document.Registrations.Take(document.Registrations.Length / 2).ToArray() };
            document = document with { Note = baseline.ScopeNote[..Math.Min(2600, baseline.ScopeNote.Length)] + " Bản ghi tiếp tục đã rút gọn để giới hạn bộ nhớ: " + document.Files.Length + " tệp / " + document.Registrations.Length + " ghi nhận Registry; mục ngoài mẫu không được suy đoán là phần dư." };
            data = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(document, Json);
        }
        if (data.Length > MaximumBytes) { throw new IOException("UninstallCheckpointSizeLimit"); }
        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)); var id = Guid.NewGuid();
        var rows = Records(root); var generation = checked(rows.Length == 0 ? 1 : rows.Max(r => r.Segment.Sequence) + 1);
        var count = (data.Length + ChunkBytes - 1) / ChunkBytes;
        var header = new Segment(1, id, generation, 0, count, digest, "");
        // Each file keeps the journal's 128-record bound. One final commit covers
        // the whole digest; a crash/missing chunk never revives an older baseline.
        for (var offset = 0; offset < count; offset += 120)
        {
            using var journal = new MaintenanceJournal(root, offset == 0 ? id : Guid.NewGuid(), Action, digest);
            if (offset == 0) { journal.Append("Started", Marker + System.Text.Json.JsonSerializer.Serialize(header, Json)); }
            for (var index = offset; index < Math.Min(count, offset + 120); index++)
            {
                var chunk = header with { Index = index + 1, Data = Convert.ToBase64String(data, index * ChunkBytes, Math.Min(ChunkBytes, data.Length - index * ChunkBytes)).Replace('+', '-').Replace('/', '_').TrimEnd('=') };
                journal.Append("SnapshotPart", Marker + System.Text.Json.JsonSerializer.Serialize(chunk, Json));
            }
            journal.Append(offset + 120 >= count ? "Completed" : "Partial", Marker + System.Text.Json.JsonSerializer.Serialize(header with { Data = baseline.App.Name.Length > 160 ? baseline.App.Name[..160] + "…" : baseline.App.Name }, Json));
        }
        if (evidenceIndex is not null) { return baseline; }
        var paths = document.Files.Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var retained = baseline.Before?.Files.Where(file => paths.Contains(file.Path)).ToArray() ?? [];
        return baseline with { ScopeNote = document.Note, Registrations = document.Registrations, Before = baseline.Before is { } before ? before with { Files = retained } : null };
    }
    internal static string Summary(string evidence)
    {
        try
        {
            var header = System.Text.Json.JsonSerializer.Deserialize<Segment>(evidence[Marker.Length..], Json);
            return "Đã lưu bản ghi trước gỡ có bảo vệ: " + header?.Data + ". Có thể mở lại để đối chiếu; bản ghi cũ có thể là mẫu trước gỡ. Mỗi thao tác dọn cần kiểm tra mới và xác nhận riêng.";
        }
        catch (Exception error) when (error is System.Text.Json.JsonException or ArgumentException) { return "Bản ghi trước gỡ chưa đọc được; không dùng làm quyền xóa."; }
    }
    internal static UninstallBaseline? Load(string root)
    {
        var rows = Records(root); if (rows.Length == 0) { return null; }
        var generation = rows.Max(row => row.Segment.Sequence); var newest = rows.Where(row => row.Segment.Sequence == generation).ToArray();
        var completed = newest.Where(row => row.Row.State == "Completed").ToArray();
        if (completed.Length != 1 || newest.Count(row => row.Row.State == "Started") != 1) { return null; }
        var header = completed[0].Segment;
        if (newest.Any(row => row.Segment.Id != header.Id || row.Segment.Count != header.Count || row.Segment.Digest != header.Digest)) { throw new IOException("UninstallCheckpointMixed"); }
        var parts = newest.Where(row => row.Row.State == "SnapshotPart").OrderBy(row => row.Segment.Index).ToArray();
        if (parts.Length != header.Count || parts.Select(row => row.Segment.Index).Where((index, position) => index != position + 1).Any()) { throw new IOException("UninstallCheckpointIncomplete"); }
        using var stream = new MemoryStream();
        foreach (var part in parts)
        {
            var encoded = part.Segment.Data.Replace('-', '+').Replace('_', '/');
            var bytes = Convert.FromBase64String(encoded + new string('=', (4 - encoded.Length % 4) % 4)); if (bytes.Length > ChunkBytes || stream.Length + bytes.Length > MaximumBytes) { throw new IOException("UninstallCheckpointSizeLimit"); }
            stream.Write(bytes);
        }
        var payload = stream.ToArray();
        if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)) != header.Digest) { throw new IOException("UninstallCheckpointHashMismatch"); }
        var document = System.Text.Json.JsonSerializer.Deserialize<Document>(payload, Json) ?? throw new IOException("UninstallCheckpointInvalid"); Validate(document);
        IReadOnlyList<StorageEntry> files = document.Index is { } receipt ? UninstallEvidenceIndex.Open(receipt) : document.Files.Select(file => new StorageEntry(file.Path, false, file.Bytes, file.Modified, new("Protected", "Mẫu trước gỡ đã lưu; chỉ dùng đối chiếu, không cấp quyền xóa.", false))).ToArray();
        var before = document.Observed ? new StorageScanResult(document.At, UninstallAnalysis.EvidenceRoots(document.App, document.DataRoots), files, [], document.FileCount, document.FileCount,
            document.Index?.Bytes ?? files.Sum(file => file.Bytes), document.Skipped, document.Version == 1 || document.Partial, false, document.Version == 1 ? "Bản ghi mẫu cũ; ghi nhận lại để có dữ liệu đầy đủ" : "Đối chiếu đầy đủ tệp đã đọc; không lấy mẫu", TimeSpan.Zero, document.Gaps ?? []) : null;
        return new(document.App, document.At, before, document.Registrations, document.Note) { DataRoots = document.DataRoots ?? [] };
    }
}

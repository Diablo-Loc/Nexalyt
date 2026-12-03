using System.Diagnostics;
using System.IO;

namespace Nexalyt.Desktop;

internal sealed record MaintenanceFile(string Group, string Name, long Bytes, DateTimeOffset LastWriteUtc) : System.ComponentModel.INotifyPropertyChanged
{
    private bool _selected;
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public bool Selected { get => _selected; set { if (_selected == value) { return; } _selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    public bool CanSelect => Eligibility.StartsWith("Có thể", StringComparison.Ordinal);
    public string Eligibility => SafeCleaner.Eligibility(Group, Name, LastWriteUtc, DateTimeOffset.UtcNow);
    public string Size => MaintenanceInspection.Size(Bytes);
    public string Modified => LastWriteUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.CurrentCulture);
}
internal sealed record MaintenanceFootprint(string Group, int Files, long Bytes, int OlderFiles, long OlderBytes, int Skipped, bool Partial, string State);
internal sealed record MaintenanceSnapshot(DateTimeOffset At, string Volume, long Capacity, long Available,
    IReadOnlyList<MaintenanceFootprint> Groups, IReadOnlyList<MaintenanceFile> Largest)
{
    public bool Partial => Groups.Any(g => g.Partial);
}

// Read metadata only. Fixed local profile roots, no content reads/deletion/registry/privilege changes.
internal static class MaintenanceInspection
{
    internal const int MaximumEntries = 5000;
    internal const int MaximumDepth = 4;
    internal const int MaximumDirectories = 256;
    internal static string Size(long bytes) => Math.Abs((double)bytes) >= 1024 * 1024 * 1024
        ? $"{bytes / (1024d * 1024 * 1024):0.##} GiB" : Math.Abs((double)bytes) >= 1024 * 1024
        ? $"{bytes / (1024d * 1024):0.##} MiB" : $"{bytes / 1024d:0.##} KiB";
    internal static (long Capacity, long Available) Space(string volume)
    {
        var drive = new DriveInfo(volume);
        if (!drive.IsReady || drive.DriveType != DriveType.Fixed) { throw new IOException("Ổ Windows chưa sẵn sàng hoặc không phải ổ cục bộ cố định."); }
        var capacity = drive.TotalSize; var available = drive.AvailableFreeSpace;
        if (capacity <= 0 || available < 0 || available > capacity) { throw new IOException("Số đo dung lượng không hợp lệ."); }
        return (capacity, available);
    }
    internal static Task<MaintenanceSnapshot> ScanAsync(bool includeNvidia, CancellationToken token) => ScanCoreAsync(includeNvidia, false, token);
    internal static Task<MaintenanceSnapshot> ScanAutoAsync(CancellationToken token) => ScanCoreAsync(false, true, token);
    internal static Task<MaintenanceSnapshot> ScanNestedAutoAsync(CancellationToken token) => NestedAutoCoreAsync(SafeCleaner.Root("Temp tài khoản"), token);
    internal static async Task<MaintenanceSnapshot> NestedAutoCoreAsync(string root, CancellationToken token)
    {
        var temp = Path.GetFullPath(SafeCleaner.Root("Temp tài khoản")).TrimEnd('\\'); root = Path.GetFullPath(root).TrimEnd('\\');
        if (!root.Equals(temp, StringComparison.OrdinalIgnoreCase) && !root.StartsWith(temp + "\\", StringComparison.OrdinalIgnoreCase)) { throw new IOException("AutoTempScopeRejected"); }
        var now = DateTimeOffset.UtcNow;
        var result = await DeepStorage.ScanAsync([root], TimeSpan.FromSeconds(12), null, token, MaximumEntries,
            (path, bytes, modified) => AutoMaintenance.Candidate("Temp tài khoản", Path.GetRelativePath(root, path), bytes, modified, now, true));
        token.ThrowIfCancellationRequested();
        var candidates = result.Files.Where(file => file.CanSelect && AutoMaintenance.Candidate("Temp tài khoản", Path.GetRelativePath(root, file.Path), file.Bytes, file.Modified, now, true)).ToArray();
        var files = candidates.Take(40).Select(file => new MaintenanceFile("Temp tài khoản", Path.GetRelativePath(root, file.Path), file.Bytes, file.Modified)).ToArray();
        var volume = Path.GetPathRoot(Environment.SystemDirectory)!; var space = Space(volume);
        return new(now, volume, space.Capacity, space.Available,
            [new("Temp tài khoản", checked((int)result.FileCount), result.Bytes, candidates.Length, candidates.Sum(file => file.Bytes), checked((int)result.Skipped),
                result.Partial || result.Cancelled || result.FileCount > result.Files.Count,
                "Deep Storage dùng chung · 5.000 mục/12 giây; giữ 200 ứng viên lớn, hiển thị tối đa 40. Chỉ .tmp/.temp từ 30 ngày, gốc và tối đa 4 cấp con; ngoài phạm vi chỉ quan sát, không xóa. Dung lượng cũ thuộc mẫu giữ lại. " + result.Limit)], files);
    }
    internal static Task<MaintenanceSnapshot> ScanExpandedTempAsync(CancellationToken token) => ExpandedTempCoreAsync(SafeCleaner.Root("Temp tài khoản"), token);
    internal static async Task<MaintenanceSnapshot> ExpandedTempCoreAsync(string root, CancellationToken token)
    {
        var temp = Path.GetFullPath(SafeCleaner.Root("Temp tài khoản")).TrimEnd('\\');
        root = Path.GetFullPath(root).TrimEnd('\\');
        if (!root.Equals(temp, StringComparison.OrdinalIgnoreCase) && !root.StartsWith(temp + "\\", StringComparison.OrdinalIgnoreCase)) { throw new IOException("ExpandedTempScopeRejected"); }
        var now = DateTimeOffset.UtcNow;
        var result = await DeepStorage.ScanAsync([root], TimeSpan.FromSeconds(12), null, token, MaximumEntries,
            (path, _, modified) => modified <= now.AddDays(-7) && Path.GetExtension(path).ToLowerInvariant() is ".tmp" or ".temp" or ".cache");
        token.ThrowIfCancellationRequested();
        var candidates = result.Files.Where(file => file.CanSelect && file.Modified <= now.AddDays(-7) &&
            Path.GetExtension(file.Path).ToLowerInvariant() is ".tmp" or ".temp" or ".cache").ToArray();
        var rows = candidates.Take(40).Select(file => new MaintenanceFile(DeepStorage.Group(Path.GetDirectoryName(file.Path)!), Path.GetFileName(file.Path), file.Bytes, file.Modified)).ToArray();
        var volume = Path.GetPathRoot(Environment.SystemDirectory)!; var space = Space(volume);
        var sampled = result.FileCount > result.Files.Count;
        var scope = "Dùng chung Deep Storage · tối đa 5.000 mục/12 giây; chỉ tệp .tmp/.temp/.cache từ 7 ngày trong Temp tài khoản. Bảng giữ tối đa 40 ứng viên trong mẫu 200 tệp Temp cũ lớn nhất; dung lượng tệp cũ chỉ thuộc mẫu này, tổng quan sát gồm mọi loại tệp đã đọc. Không gồm NVIDIA/game/Downloads; không xóa thư mục. " + result.Limit;
        return new(now, volume, space.Capacity, space.Available,
            [new("Temp mở rộng", checked((int)result.FileCount), result.Bytes, candidates.Length, candidates.Sum(file => file.Bytes), checked((int)result.Skipped), result.Partial || result.Cancelled || sampled, scope)], rows);
    }
    private static Task<MaintenanceSnapshot> ScanCoreAsync(bool includeNvidia, bool automatic, CancellationToken token) => Task.Run(() =>
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!Path.IsPathFullyQualified(local)) { throw new IOException("Chưa xác định được thư mục tài khoản."); }
        var volume = Path.GetPathRoot(Environment.SystemDirectory) ?? throw new IOException("Chưa xác định được ổ Windows.");
        var space = Space(volume); var now = DateTimeOffset.UtcNow; var clock = Stopwatch.StartNew();
        var groups = new List<MaintenanceFootprint>(); var files = new List<MaintenanceFile>(40);
        var roots = new List<(string Name, string Path)> { ("Temp tài khoản", Path.Combine(local, "Temp")) };
        if (includeNvidia)
        {
            roots.Add(("NVIDIA DXCache", Path.Combine(local, "NVIDIA", "DXCache")));
            roots.Add(("NVIDIA GLCache", Path.Combine(local, "NVIDIA", "GLCache")));
        }
        foreach (var root in roots)
        { token.ThrowIfCancellationRequested(); groups.Add(Inspect(root.Name, root.Path, now, files, token, () => clock.Elapsed > TimeSpan.FromSeconds(12), automatic ? file => AutoMaintenance.Candidate(file.Group, file.Name, file.Bytes, file.LastWriteUtc, now) : null)); }
        return new MaintenanceSnapshot(now, volume, space.Capacity, space.Available, groups, CleanupCandidates(files));
    }, token);

    internal static MaintenanceFootprint Inspect(string group, string root, DateTimeOffset now, List<MaintenanceFile> largest,
        CancellationToken token, Func<bool>? expired = null, Func<MaintenanceFile, bool>? collect = null, bool retainManual = false)
    {
        var files = 0; var skipped = 0; var older = 0; long bytes = 0, olderBytes = 0; var entries = 0; var directories = 0; var partial = false;
        try
        {
            RequirePlainPath(root);
            if (!Directory.Exists(root)) { return new(group, 0, 0, 0, 0, 0, false, "Không tìm thấy thư mục; không suy ra toàn bộ nguồn không được hỗ trợ."); }
            var pending = new Stack<(string Path, int Depth)>(); pending.Push((root, 0));
            while (pending.TryPop(out var directory))
            {
                token.ThrowIfCancellationRequested();
                if (++directories > MaximumDirectories || expired?.Invoke() == true) { partial = true; break; }
                try
                {
                    RequirePlainPath(directory.Path);
                    foreach (var path in Directory.EnumerateFileSystemEntries(directory.Path, "*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
                    {
                        token.ThrowIfCancellationRequested();
                        if (++entries > MaximumEntries || expired?.Invoke() == true) { partial = true; break; }
                        try
                        {
                            var attr = File.GetAttributes(path);
                            if ((attr & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device)) != 0) { skipped++; partial = true; continue; }
                            if ((attr & FileAttributes.Directory) != 0)
                            {
                                if (directory.Depth < MaximumDepth && pending.Count < MaximumDirectories) { pending.Push((path, directory.Depth + 1)); }
                                else { skipped++; partial = true; }
                                continue;
                            }
                            var info = new FileInfo(path); var length = info.Length;
                            if (length < 0 || length > (1L << 50) - bytes) { skipped++; partial = true; continue; }
                            var at = new DateTimeOffset(DateTime.SpecifyKind(info.LastWriteTimeUtc, DateTimeKind.Utc));
                            files++; bytes = checked(bytes + length);
                            if (at <= now.AddDays(-7)) { older++; olderBytes = checked(olderBytes + length); }
                            var row = new MaintenanceFile(group, Path.GetRelativePath(root, path), length, at);
                            if (collect?.Invoke(row) != false) { largest.Add(row); }
                            if (!retainManual && largest.Count > 4 * SafeCleaner.MaximumSelected) { var sorted = CleanupCandidates(largest); largest.Clear(); largest.AddRange(sorted); }
                        }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                        { skipped++; partial = true; }
                    }
                    if (entries > MaximumEntries || expired?.Invoke() == true) { break; }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                { skipped++; partial = true; }
            }
            return new(group, files, bytes, older, olderBytes, skipped, partial,
                partial ? "Chỉ đọc được một phần · có mục bỏ qua hoặc đạt giới hạn." : "Đã kiểm kê metadata trong phạm vi hỗ trợ; không chứng nhận tệp an toàn để xóa.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        { return new(group, files, bytes, older, olderBytes, skipped + 1, true, "Không đọc được nguồn hoặc đường dẫn chuyển hướng; không thay đổi quyền."); }
    }
    // Retain useful review candidates before larger recent/unsupported files crowd
    // the bounded list. This does not authorize deletion or change the scan totals.
    internal static MaintenanceFile[] CleanupCandidates(IEnumerable<MaintenanceFile> files) =>
        files.GroupBy(file => file.Group.StartsWith("NVIDIA ", StringComparison.Ordinal))
            .SelectMany(group => group.OrderByDescending(file => file.CanSelect)
                .ThenByDescending(file => file.Bytes).Take(SafeCleaner.MaximumSelected))
            .OrderByDescending(file => file.CanSelect)
            .ThenByDescending(file => file.Bytes).ToArray();
    private static void RequirePlainPath(string path)
    {
        if (!Path.IsPathFullyQualified(path)) { throw new IOException("Đường dẫn không hợp lệ."); }
        for (var node = Path.GetFullPath(path); !string.IsNullOrEmpty(node); node = Path.GetDirectoryName(node))
        {
            try { if ((File.GetAttributes(node) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) { throw new IOException("Đường dẫn chuyển hướng hoặc ngoại tuyến."); } }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
}

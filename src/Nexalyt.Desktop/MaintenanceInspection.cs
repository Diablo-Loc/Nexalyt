using System.Diagnostics;
using System.IO;

namespace Nexalyt.Desktop;

internal sealed record MaintenanceFile(string Group, string Name, long Bytes, DateTimeOffset LastWriteUtc) : System.ComponentModel.INotifyPropertyChanged
{
    private bool _selected;
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public bool Selected { get => _selected; set { if (_selected == value) { return; } _selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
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
        ? $"{bytes / (1024d * 1024 * 1024):0.##} GiB" : $"{bytes / (1024d * 1024):0.##} MiB";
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
        return new MaintenanceSnapshot(now, volume, space.Capacity, space.Available, groups, files.OrderByDescending(f => f.Bytes).Take(40).ToArray());
    }, token);

    internal static MaintenanceFootprint Inspect(string group, string root, DateTimeOffset now, List<MaintenanceFile> largest,
        CancellationToken token, Func<bool>? expired = null, Func<MaintenanceFile, bool>? collect = null)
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
                            if (largest.Count > 80) { var sorted = largest.OrderByDescending(f => f.Bytes).Take(40).ToArray(); largest.Clear(); largest.AddRange(sorted); }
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

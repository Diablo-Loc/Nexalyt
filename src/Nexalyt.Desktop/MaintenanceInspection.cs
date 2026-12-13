using System.Diagnostics;
using System.IO;

namespace Nexalyt.Desktop;

internal sealed record MaintenanceFile(string Group, string Name, long Bytes, DateTimeOffset LastWriteUtc) : System.ComponentModel.INotifyPropertyChanged
{
    internal bool TempFolder { get; init; }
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
                            if (!PlainEntry(attr)) { skipped++; partial = true; continue; }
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
    internal static bool PlainEntry(FileAttributes attributes) => (attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device)) == 0;
    internal static void RequirePlainPath(string path, Action<FileAttributes>? rejected = null, Action? sourcePresent = null)
    {
        if (!Path.IsPathFullyQualified(path)) { throw new IOException("Đường dẫn không hợp lệ."); }
        var source = Path.GetFullPath(path);
        for (var node = source; !string.IsNullOrEmpty(node); node = Path.GetDirectoryName(node))
        {
            try
            {
                var attributes = File.GetAttributes(node);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                { rejected?.Invoke(attributes); throw new IOException("Đường dẫn chuyển hướng hoặc ngoại tuyến."); }
                if (node == source) { sourcePresent?.Invoke(); }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
}

internal sealed record MaintenanceScanPart(MaintenanceFootprint Footprint, IReadOnlyList<MaintenanceFile> Files)
{
    internal IReadOnlyList<MaintenanceFile> TempFolders { get; init; } = [];
}
internal sealed record CursorCoverage(long ObservedFiles, long ObservedBytes, long IgnoredFiles, long Inaccessible, long Linked, long DepthLimited, bool HasMore)
{
    internal long EligibleFiles { get; init; }
    internal long PathLimited { get; init; }
    internal long Offline { get; init; }
    internal long Unsupported { get; init; }
    internal bool EntryLimitReached { get; init; }
    internal bool DirectoryLimitReached { get; init; }
    internal bool CandidateLimitReached { get; init; }
    internal bool TimeLimitReached { get; init; }
    internal bool Interrupted { get; init; }
    internal bool OptionalAbsent { get; init; }
}

// A single-consumer, fixed-source scan session. Keep only the DFS ancestor
// enumerators within the held-path component bound, never a queue of the tree.
// The owner disposes a paused session when its scope is reset or the view closes.
internal sealed class MaintenanceScanCursor : IDisposable
{
    private const int MaximumRelativeName = 1500; // Same bound as SafeCleaner.Eligibility.
    private sealed class Frame(string path, int depth) : IDisposable
    {
        internal string Path { get; } = path;
        internal int Depth { get; } = depth;
        internal IEnumerator<string>? Entries { get; set; }
        internal string? Pending { get; set; }
        public void Dispose() { Entries?.Dispose(); Entries = null; Pending = null; }
    }
    private readonly string _group;
    private readonly string _root;
    private readonly bool _manual;
    private readonly bool _optionalSource;
    private readonly int _maximumDepth;
    private readonly Stack<Frame> _frames = new();
    private bool _disposed;
    private bool _incomplete;
    private bool _sourceObserved, _optionalAbsent;
    private long _observedFiles, _observedBytes, _eligibleFiles, _ignoredFiles, _inaccessible, _linked, _offline, _depthLimited, _pathLimited, _unsupported;
    private bool _entryLimitReached, _directoryLimitReached, _candidateLimitReached, _timeLimitReached, _interrupted;
    internal bool HasMore => !_disposed && _frames.Count > 0;
    internal MaintenanceScanCursor Reopen() => new(_group, _root, _manual);
    internal long AccessDenied { get; private set; }
    internal long ProtectedFiles { get; private set; }
    internal CursorCoverage Coverage => new(_observedFiles, _observedBytes, _ignoredFiles, _inaccessible, _linked, _depthLimited, HasMore)
    {
        EligibleFiles = _eligibleFiles, PathLimited = _pathLimited, Offline = _offline, Unsupported = _unsupported,
        EntryLimitReached = _entryLimitReached, DirectoryLimitReached = _directoryLimitReached,
        CandidateLimitReached = _candidateLimitReached, TimeLimitReached = _timeLimitReached, Interrupted = _interrupted,
        OptionalAbsent = _optionalAbsent
    };
    private static long Add(long current, long value = 1) => value > long.MaxValue - current ? long.MaxValue : current + value;

    internal MaintenanceScanCursor(string group, string root, bool manual)
    {
        if (manual ? !SafeCleaner.IsManualGroup(group)
            : group is not ("Temp tài khoản" or "NVIDIA DXCache" or "NVIDIA GLCache"))
        { throw new ArgumentException("ScanSourceNotAllowed", nameof(group)); }
        if (!Path.IsPathFullyQualified(root)) { throw new ArgumentException("AbsoluteScanRootRequired", nameof(root)); }
        _group = group; _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)); _manual = manual;
        _optionalSource = group is "NVIDIA DXCache" or "NVIDIA GLCache" or CleanupSources.CrashDumps || BrowserCleanupSources.IsGroup(group);
        if (_root.Length > 2048) { throw new IOException("ScanRootExceedsHeldPathBound"); }
        _maximumDepth = manual ? CleanerFileAccess.MaximumManualComponents - 1 : MaintenanceInspection.MaximumDepth;
        _frames.Push(new(_root, 0));
    }

    internal MaintenanceScanPart ReadNext(CancellationToken token, Func<bool>? expired = null,
        int maximumEntries = MaintenanceInspection.MaximumEntries, int maximumDirectories = MaintenanceInspection.MaximumDirectories,
        int maximumCandidates = SafeCleaner.MaximumManual, List<MaintenanceFile>? tempFolders = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        try
        {
            if (maximumEntries is < 1 or > MaintenanceInspection.MaximumEntries) { throw new ArgumentOutOfRangeException(nameof(maximumEntries)); }
            if (maximumDirectories is < 1 or > MaintenanceInspection.MaximumDirectories) { throw new ArgumentOutOfRangeException(nameof(maximumDirectories)); }
            if (maximumCandidates is < 1 or > SafeCleaner.MaximumManual) { throw new ArgumentOutOfRangeException(nameof(maximumCandidates)); }
        }
        catch { Dispose(); throw; }
        var candidateLimit = Math.Min(maximumCandidates, _manual || _group is "NVIDIA DXCache" or "NVIDIA GLCache"
            ? SafeCleaner.MaximumManual : SafeCleaner.MaximumSelected);
        var files = 0; var entries = 0; var directories = 0; var skipped = 0; var older = 0;
        long bytes = 0, olderBytes = 0; var partial = false;
        var rows = new List<MaintenanceFile>(Math.Min(candidateLimit, 128)); var now = DateTimeOffset.UtcNow; var timer = Stopwatch.StartNew();
        bool Expired()
        {
            if (timer.Elapsed >= TimeSpan.FromSeconds(12) || expired?.Invoke() == true) { _timeLimitReached = true; return true; }
            return false;
        }
        // A single pending entry may be read ahead at a part boundary. Its metadata
        // and counters belong to the next part; retaining it avoids duplicate/skipped entries.
        bool PrepareEntry()
        {
            while (_frames.TryPeek(out var frame))
            {
                token.ThrowIfCancellationRequested();
                if (Expired()) { return false; }
                if (frame.Entries is null)
                {
                    if (directories >= maximumDirectories) { _directoryLimitReached = true; return false; }
                    directories++;
                }
                var classified = false;
                try
                {
                    // A cursor may be paused between calls. Revalidate the full
                    // ancestor chain before resuming a retained enumeration.
                    MaintenanceInspection.RequirePlainPath(frame.Path, attributes =>
                    {
                        classified = true;
                        if ((attributes & FileAttributes.ReparsePoint) != 0) { _linked = Add(_linked); }
                        if ((attributes & FileAttributes.Offline) != 0) { _offline = Add(_offline); }
                    }, frame.Depth == 0 && !_sourceObserved ? () => _sourceObserved = true : null);
                    if (frame.Pending is not null) { return true; }
                    frame.Entries ??= Directory.EnumerateFileSystemEntries(frame.Path, "*", new EnumerationOptions
                    { AttributesToSkip = 0, IgnoreInaccessible = false }).GetEnumerator();
                    if (frame.Entries.MoveNext()) { frame.Pending = frame.Entries.Current; return true; }
                    // Only exhausted, non-root Temp folders, children before their parents.
                    if (tempFolders is not null && _manual && frame.Depth > 0 && SafeCleaner.TempSource(_group))
                    {
                        var folder = new MaintenanceFile(_group, Path.GetRelativePath(_root, frame.Path), 0, now) { TempFolder = true };
                        if (folder.CanSelect) { tempFolders.Add(folder); }
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
                {
                    // Absence is expected only for a fixed optional root that has
                    // never been observed. Do not downgrade denied, redirected or
                    // disappearing sources/branches to an empty successful scan.
                    if (!classified && _optionalSource && frame.Depth == 0 && !_sourceObserved &&
                        error is FileNotFoundException or DirectoryNotFoundException)
                    { _optionalAbsent = true; }
                    else { if (error is UnauthorizedAccessException or System.Security.SecurityException) { AccessDenied++; }
                        skipped++; partial = true; if (!classified) { _inaccessible = Add(_inaccessible); } }
                }
                _frames.Pop().Dispose();
            }
            return false;
        }
        MaintenanceScanPart Finish(bool interrupted = false)
        {
            var more = HasMore; _incomplete |= partial || interrupted; partial |= more || _incomplete;
            _entryLimitReached |= more && entries >= maximumEntries;
            _candidateLimitReached |= more && rows.Count >= candidateLimit;
            var state = interrupted ? "Đã dừng quét · giữ kết quả đã đọc; quét lại phần chưa đọc."
                : more ? "Còn phạm vi chưa đọc · có thể tiếp tục từ vị trí hiện tại."
                : partial ? "Đã kết thúc phần quét · có mục giữ lại hoặc ngoài phạm vi hỗ trợ."
                : _optionalAbsent ? "Nguồn tùy chọn chưa tồn tại tại vị trí hỗ trợ; chưa có tệp để dọn."
                : "Đã đọc hết phạm vi hỗ trợ; chưa xác nhận tệp an toàn để xóa.";
            return new(new(_group, files, bytes, older, olderBytes, skipped, partial, state), Array.AsReadOnly(rows.ToArray()));
        }
        try
        {
            token.ThrowIfCancellationRequested();
            while (HasMore && entries < maximumEntries && rows.Count < candidateLimit && !Expired() && PrepareEntry())
            {
                var frame = _frames.Peek(); var path = frame.Pending!; frame.Pending = null; entries++;
                try
                {
                    var attributes = File.GetAttributes(path);
                    if (!MaintenanceInspection.PlainEntry(attributes))
                    {
                        skipped++; partial = true;
                        if ((attributes & FileAttributes.ReparsePoint) != 0) { _linked = Add(_linked); }
                        if ((attributes & FileAttributes.Offline) != 0) { _offline = Add(_offline); }
                        if ((attributes & FileAttributes.Device) != 0) { _unsupported = Add(_unsupported); }
                        continue;
                    }
                    var relative = Path.GetRelativePath(_root, path); var components = relative.Split(Path.DirectorySeparatorChar);
                    var pathLimited = relative.Length > MaximumRelativeName || components.Any(part => !CleanerFileAccess.Component(part));
                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        if (pathLimited) { skipped++; partial = true; _pathLimited = Add(_pathLimited); }
                        else if (frame.Depth < _maximumDepth) { _frames.Push(new(path, frame.Depth + 1)); }
                        else { skipped++; partial = true; _depthLimited = Add(_depthLimited); }
                        continue;
                    }
                    var info = new FileInfo(path); var length = info.Length;
                    if (length < 0 || length > (1L << 50) - bytes) { skipped++; partial = true; _unsupported = Add(_unsupported); continue; }
                    var at = new DateTimeOffset(DateTime.SpecifyKind(info.LastWriteTimeUtc, DateTimeKind.Utc));
                    files++; bytes = checked(bytes + length);
                    _observedFiles = Add(_observedFiles); _observedBytes = Add(_observedBytes, length);
                    if (at <= now.AddDays(-7)) { older++; olderBytes = checked(olderBytes + length); }
                    var row = new MaintenanceFile(_group, relative, length, at);
                    if (pathLimited || components.Length > _maximumDepth + 1)
                    { skipped++; partial = true; _pathLimited = Add(_pathLimited); _ignoredFiles = Add(_ignoredFiles); }
                    else if (row.CanSelect) { rows.Add(row); _eligibleFiles = Add(_eligibleFiles); }
                    else { _ignoredFiles = Add(_ignoredFiles); ProtectedFiles++; }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
                {
                    if (error is UnauthorizedAccessException or System.Security.SecurityException) { AccessDenied++; }
                    skipped++; partial = true; _inaccessible = Add(_inaccessible);
                }
            }
            // Unwind exhausted held-path ancestors and retain at most one
            // look-ahead entry, so an exact entry/candidate boundary does not
            // advertise an extra data page when the source is exhausted.
            _ = PrepareEntry();
            token.ThrowIfCancellationRequested();
            return Finish();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A stop retires the live enumeration, but the bounded metadata prefix
            // already observed still belongs to this part and must be reported.
            _interrupted = true; Dispose(); return Finish(interrupted: true);
        }
        catch { Dispose(); throw; }
    }
    public void Dispose()
    {
        if (_disposed) { return; }
        _disposed = true;
        while (_frames.TryPop(out var frame)) { frame.Dispose(); }
    }
}

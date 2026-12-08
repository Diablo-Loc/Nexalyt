using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Nexalyt.Desktop;

internal sealed record StorageAssessment(string Category, string Reason, bool CanRemove);
internal sealed class StorageEntry(string path, bool directory, long bytes, DateTimeOffset modified, StorageAssessment assessment, bool partial = false) : INotifyPropertyChanged
{
    private bool _selected;
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Path { get; } = path;
    public bool Directory { get; } = directory;
    public long Bytes { get; } = bytes;
    public DateTimeOffset Modified { get; } = modified;
    public long FileCount { get; init; }
    internal static string FormatSize(long bytes) => bytes < 1024 ? $"{bytes:N0} B" : MaintenanceInspection.Size(bytes);
    public string Size => FormatSize(Bytes);
    public string Category => Assessment.Category;
    public string ActionHint => Directory ? "Xem tệp bên trong" : CanSelect ? "Chọn → xem trước" : "Giữ lại · xem lý do";
    public string ActionDetails => ActionHint + " · " + Reason;
    public string Reason => Assessment.Reason + (Partial ? " Tổng thư mục chưa đầy đủ." : "");
    internal StorageAssessment Assessment { get; } = assessment;
    public bool Partial { get; } = partial;
    public bool CanSelect => Assessment.CanRemove;
    public bool Selected { get => _selected; set { var selected = value && CanSelect; if (_selected == selected) { return; } _selected = selected; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
}
internal sealed class StorageDriveChoice(string root, string label, long total = 0, long available = 0, string volumeLabel = "")
{
    public string Root { get; } = root;
    public string Label { get; } = label;
    public string DisplayName => string.IsNullOrWhiteSpace(volumeLabel) ? Root : Root.TrimEnd('\\') + " " + volumeLabel;
    public string SpaceText => total > 0 ? $"{MaintenanceInspection.Size(Math.Max(0, total - available))} / {MaintenanceInspection.Size(total)}" : Label;
    public double UsedPercent => total > 0 ? Math.Clamp(100d * (total - available) / total, 0, 100) : 0;
    public bool Selected { get; set; }
}
internal sealed record StorageBudget(string Name, int Minutes);
internal sealed record StorageScanProgress(long Entries, long Files, long Bytes, long Skipped, TimeSpan Elapsed);
internal sealed record StorageScanResult(DateTimeOffset At, IReadOnlyList<string> Roots, IReadOnlyList<StorageEntry> Files,
    IReadOnlyList<StorageEntry> Directories, long Entries, long FileCount, long Bytes, long Skipped, bool Partial,
    bool Cancelled, string Limit, TimeSpan Elapsed, IReadOnlyList<string> Gaps);

// Cooperative metadata work: pace measured CPU of our own process instead of
// raising the Live budget or slowing every filesystem I/O wait unconditionally.
internal sealed class StorageWorkPacer : IDisposable
{
    private readonly Process _process = Process.GetCurrentProcess();
    private long _started = Stopwatch.GetTimestamp();
    private double? _cpu;
    internal async ValueTask YieldAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var elapsed = Stopwatch.GetElapsedTime(_started).TotalMilliseconds;
        if (elapsed < 100) { return; }
        double current;
        try { current = _process.TotalProcessorTime.TotalMilliseconds; }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        { await Task.Delay(30, token).ConfigureAwait(false); _started = Stopwatch.GetTimestamp(); return; }
        if (_cpu is null) { _cpu = current; _started = Stopwatch.GetTimestamp(); return; }
        // Account for the whole UI process, leaving headroom for the existing
        // collector and sensors. I/O wait is not incorrectly treated as CPU.
        var duty = Math.Clamp(Environment.ProcessorCount * .0075, .015, .3);
        var debt = (current - _cpu.Value) / duty - elapsed;
        if (debt > 1) { await Task.Delay((int)Math.Min(debt, 50), token).ConfigureAwait(false); }
        else if (elapsed >= 500) { _cpu = current; _started = Stopwatch.GetTimestamp(); }
    }
    public void Dispose() => _process.Dispose();
}

// Managed, metadata-only traversal. No content reads, UAC, links, driver or new native import.
internal static class DeepStorage
{
    internal const int TopLimit = 200;
    internal const long EntryLimit = 10_000_000;
    private const string GroupPrefix = "Deep Storage · ";
    internal static bool IsGroup(string group) => group.StartsWith(GroupPrefix, StringComparison.Ordinal);
    internal static string Group(string parent) => GroupPrefix + System.IO.Path.GetFullPath(parent);
    internal static string ResolveRoot(string group)
    {
        if (!IsGroup(group)) { throw new IOException("DeepStorageGroupRequired"); }
        var root = System.IO.Path.GetFullPath(group[GroupPrefix.Length..]);
        if (root.Length > 1500 || !System.IO.Path.IsPathFullyQualified(root) || root.Length < 3 || !char.IsAsciiLetter(root[0]) || root[1..3] != ":\\") { throw new IOException("LocalRootRequired"); }
        if (root.Split('\\').Any(part => part.Contains('~', StringComparison.Ordinal))) { throw new IOException("AmbiguousShortPathRejected"); }
        return root;
    }
    internal static StorageAssessment Classify(string path, bool directory, FileAttributes attributes, DateTimeOffset modified, DateTimeOffset now)
    {
        var full = System.IO.Path.GetFullPath(path);
        var parts = full.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        var protectedNames = new[] { "Windows", "Program Files", "Program Files (x86)", "ProgramData", "$Recycle.Bin", "System Volume Information", "Recovery", "$Windows.~BT", "$Windows.~WS", ".git", ".ssh", ".aws", ".codex" };
        var knownProtected = new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) };
        if (knownProtected.Where(p => !string.IsNullOrWhiteSpace(p)).Any(p => (full.TrimEnd('\\') + "\\").StartsWith(p.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) || parts.Any(p => p.Contains('~', StringComparison.Ordinal)))
        { return new("Protected", "Phạm vi Windows/ứng dụng hoặc đường dẫn alias chưa rõ; không dọn trực tiếp.", false); }
        if ((attributes & (FileAttributes.System | FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Encrypted | FileAttributes.ReadOnly)) != 0 ||
            parts.Any(p => protectedNames.Contains(p, StringComparer.OrdinalIgnoreCase) || p.Contains("Nexalyt", StringComparison.OrdinalIgnoreCase)) ||
            System.IO.Path.GetExtension(full).ToLowerInvariant() is ".sys" or ".dll" or ".exe" or ".msi" or ".vhd" or ".vhdx" or ".nxbench" or ".nxmaint")
        { return new("Protected", "Hệ thống/ứng dụng, dữ liệu Nexalyt hoặc thuộc tính cần bảo vệ; không dọn trực tiếp.", false); }
        if (directory) { return new("Review", "Dung lượng thư mục gồm các mục con đã đọc; không xóa đệ quy. Xem bảng tệp trước khi quyết định.", false); }
        var localTemp = System.IO.Path.TrimEndingDirectorySeparator(SafeCleaner.Root("Temp tài khoản")) + System.IO.Path.DirectorySeparatorChar;
        var extension = System.IO.Path.GetExtension(full).ToLowerInvariant();
        if (full.StartsWith(localTemp, StringComparison.OrdinalIgnoreCase) && extension is ".tmp" or ".temp" or ".cache")
        {
            if (modified <= now.AddDays(-30)) { return new("Recommended", "Tệp tạm từ 30 ngày trong Temp tài khoản; vẫn cần bạn nhận diện, xem trước và xác nhận.", true); }
            if (modified <= now.AddDays(-7)) { return new("Safe", "Khớp phạm vi tệp tạm cũ được hỗ trợ; đây là ứng viên, không bảo đảm ứng dụng không cần.", true); }
        }
        return new("Review", "Chưa có bằng chứng là rác; có thể là dữ liệu cá nhân/game. Chỉ chọn nếu bạn nhận biết và chấp nhận xóa vĩnh viễn.", true);
    }
    internal sealed class Frame(string path, IEnumerator<FileSystemInfo> items, int depth) : IDisposable
    {
        internal string Path { get; } = path;
        internal IEnumerator<FileSystemInfo> Items { get; } = items;
        internal int Depth { get; } = depth;
        internal long Bytes;
        internal bool Partial;
        public void Dispose() => Items.Dispose();
    }
    internal sealed class Traversal : IDisposable
    {
        internal Stack<Frame> Frames { get; } = new();
        internal int RootIndex;
        internal bool Ended;
        internal string[]? Scope;
        internal bool HasMore => !Ended;
        public void Dispose()
        {
            while (Frames.TryPop(out var frame)) { frame.Dispose(); }
            Ended = true;
        }
    }
    internal static Task<StorageScanResult> ScanAsync(IReadOnlyList<string> roots, TimeSpan budget, IProgress<StorageScanProgress>? progress,
        CancellationToken token, long entryLimit = EntryLimit, Func<string, long, DateTimeOffset, bool>? retainFile = null, int retainedFiles = TopLimit, Traversal? traversal = null, Action<string, long, DateTimeOffset, FileAttributes>? observeFile = null, Action<string, DateTimeOffset, FileAttributes>? observeDirectory = null, Func<string, bool>? exclude = null) => Task.Run(async () =>
    {
        if (roots.Count is < 1 or > 26 || budget < TimeSpan.FromMilliseconds(1) || budget > TimeSpan.FromMinutes(30) || entryLimit is < 1 or > EntryLimit || retainedFiles is < 1 or > 4096) { throw new IOException("InvalidScanScope"); }
        var scope = roots.Select(System.IO.Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        for (var i = 0; i < scope.Length; i++)
        {
            if (!System.IO.Path.IsPathFullyQualified(scope[i]) || scope[i].Length > 1500 || scope[i].StartsWith("\\\\", StringComparison.Ordinal)) { throw new IOException("LocalScanScopeRequired"); }
            for (var ancestor = new DirectoryInfo(scope[i]); ancestor is not null; ancestor = ancestor.Parent)
            {
                if (ancestor.Exists && (ancestor.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) { throw new IOException("LinkedOrOfflineScanRoot"); }
            }
            if (scope.Where((_, index) => index != i).Any(other => (scope[i].TrimEnd('\\') + "\\").StartsWith(other.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) { throw new IOException("OverlappingScanRoots"); }
        }
        if (traversal is not null)
        {
            ObjectDisposedException.ThrowIf(traversal.Ended, traversal);
            if (traversal.Scope is null) { traversal.Scope = scope; }
            else if (!scope.SequenceEqual(traversal.Scope, StringComparer.OrdinalIgnoreCase)) { throw new IOException("ScanContinuationScopeChanged"); }
        }
        var clock = Stopwatch.StartNew(); var nextProgress = TimeSpan.Zero; using var pacer = new StorageWorkPacer();
        long entries = 0, files = 0, bytes = 0, skipped = 0; var partial = false; var cancelled = false; var limit = "";
        var gaps = new List<string>(); var topFiles = new PriorityQueue<StorageEntry, long>(); var topDirectories = new PriorityQueue<StorageEntry, long>();
        static void Rank(PriorityQueue<StorageEntry, long> queue, StorageEntry entry, int maximum = TopLimit) { queue.Enqueue(entry, entry.Bytes); if (queue.Count > maximum) { queue.Dequeue(); } }
        void Gap(string path, string reason) { skipped++; partial = true; if (gaps.Count < 32) { gaps.Add(path + " · " + reason); } }
        for (var rootIndex = traversal?.RootIndex ?? 0; rootIndex < scope.Length; rootIndex++)
        {
            var root = scope[rootIndex];
            var stack = traversal?.Frames ?? new Stack<Frame>();
            var paused = false;
            if (traversal is not null) { traversal.RootIndex = rootIndex; }
            void Enter(string path, int depth)
            {
                var info = new DirectoryInfo(path);
                if ((info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) { throw new IOException("LinkOrOfflineDirectory"); }
                try { observeDirectory?.Invoke(info.FullName, new DateTimeOffset(info.LastWriteTimeUtc), info.Attributes); }
                catch (StorageIndexLimitException) { throw; }
                catch (IOException error) { throw new StorageIndexWriteException(error); }
                stack.Push(new(path, info.EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = 0, ReturnSpecialDirectories = false, BufferSize = 16384 }).GetEnumerator(), depth));
            }
            void Finish()
            {
                var frame = stack.Pop(); frame.Dispose();
                if (topDirectories.Count < TopLimit || topDirectories.TryPeek(out _, out var smallest) && frame.Bytes > smallest)
                {
                    var assessment = Classify(frame.Path, true, FileAttributes.Directory, DateTimeOffset.MinValue, DateTimeOffset.UtcNow);
                    Rank(topDirectories, new(frame.Path, true, frame.Bytes, DateTimeOffset.MinValue, assessment, frame.Partial));
                }
                if (stack.TryPeek(out var parent)) { parent.Bytes = checked(parent.Bytes + frame.Bytes); parent.Partial |= frame.Partial; }
            }
            try
            {
                try
                {
                    if (stack.Count == 0) { Enter(root, 0); }
                    else { foreach (var open in stack) { MaintenanceInspection.RequirePlainPath(open.Path); } }
                }
                catch (Exception error) when (error is not (StorageIndexLimitException or StorageIndexWriteException) && error is (IOException or UnauthorizedAccessException or System.Security.SecurityException))
                {
                    Gap(root, "Không truy cập được hoặc là liên kết/offline");
                    while (stack.TryPop(out var rejected)) { rejected.Dispose(); }
                    if (traversal is not null) { traversal.RootIndex = rootIndex + 1; }
                    continue;
                }
                while (stack.TryPeek(out var frame))
                {
                    if (token.IsCancellationRequested || entries >= entryLimit || clock.Elapsed >= budget)
                    {
                        cancelled = token.IsCancellationRequested; partial = true;
                        limit = cancelled ? "Đã hủy theo yêu cầu" : entries >= entryLimit ? "Đạt giới hạn mục" : "Đạt thời gian đã chọn";
                        paused = traversal is not null && !cancelled;
                        foreach (var open in stack) { open.Partial = true; }
                        break;
                    }
                    FileSystemInfo? item;
                    try { if (!frame.Items.MoveNext()) { Finish(); continue; } item = frame.Items.Current; }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Gap(frame.Path, "Không đọc hết thư mục"); frame.Partial = true; Finish(); continue; }
                    entries++;
                    if (exclude?.Invoke(item.FullName) == true) { continue; }
                    try
                    {
                        var attributes = item.Attributes;
                        if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device)) != 0 || item.FullName.Length > 1500)
                        { Gap(item.FullName, "Liên kết, offline hoặc đường dẫn ngoài giới hạn"); frame.Partial = true; continue; }
                        if ((attributes & FileAttributes.Directory) != 0)
                        {
                            if (frame.Depth >= 128) { Gap(item.FullName, "Đạt độ sâu 128"); frame.Partial = true; continue; }
                            Enter(item.FullName, frame.Depth + 1);
                        }
                        else if (item is FileInfo file)
                        {
                            var length = file.Length; if (length < 0) { throw new IOException("InvalidLength"); }
                            var modified = new DateTimeOffset(file.LastWriteTimeUtc); files++; bytes = checked(bytes + length); frame.Bytes = checked(frame.Bytes + length);
                            try { observeFile?.Invoke(file.FullName, length, modified, attributes); }
                            catch (StorageIndexLimitException) { throw; }
                            catch (IOException error) { throw new StorageIndexWriteException(error); }
                            // Filtering changes only the retained sample; inventory totals still include all observed files.
                            if ((retainFile is null || retainFile(file.FullName, length, modified)) && (topFiles.Count < retainedFiles || topFiles.TryPeek(out _, out var smallest) && length > smallest)) { Rank(topFiles, new(file.FullName, false, length, modified, Classify(file.FullName, false, attributes, modified, DateTimeOffset.UtcNow)), retainedFiles); }
                        }
                    }
                    catch (Exception error) when (error is not (StorageIndexLimitException or StorageIndexWriteException) && error is (IOException or UnauthorizedAccessException or System.Security.SecurityException))
                    { Gap(item.FullName, "Không truy cập được hoặc đã thay đổi"); frame.Partial = true; }
                    if (clock.Elapsed >= nextProgress) { progress?.Report(new(entries, files, bytes, skipped, clock.Elapsed)); nextProgress = clock.Elapsed + TimeSpan.FromMilliseconds(500); }
                    if ((entries & 255) == 0 && !token.IsCancellationRequested) { await pacer.YieldAsync(CancellationToken.None).ConfigureAwait(false); }
                }
                if (paused)
                {
                    long nestedBytes = 0;
                    foreach (var open in stack)
                    {
                        nestedBytes = checked(nestedBytes + open.Bytes);
                        Rank(topDirectories, new(open.Path, true, nestedBytes, DateTimeOffset.MinValue,
                            Classify(open.Path, true, FileAttributes.Directory, DateTimeOffset.MinValue, DateTimeOffset.UtcNow), true));
                        open.Bytes = 0;
                    }
                }
                else { while (stack.Count > 0) { Finish(); } }
                if (traversal is not null && !paused) { traversal.RootIndex = rootIndex + 1; }
            }
            finally { if (!paused) { while (stack.TryPop(out var remaining)) { remaining.Dispose(); } } }
            if (cancelled || limit.Length > 0) { break; }
        }
        if (traversal is not null && (cancelled || traversal.RootIndex >= scope.Length)) { traversal.Dispose(); }
        return new StorageScanResult(DateTimeOffset.UtcNow, scope, topFiles.UnorderedItems.Select(x => x.Element).OrderByDescending(x => x.Bytes).ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToArray(),
            topDirectories.UnorderedItems.Select(x => x.Element).OrderByDescending(x => x.Bytes).ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToArray(), entries, files, bytes, skipped, partial, cancelled, limit, clock.Elapsed, gaps);
    }, CancellationToken.None);
}

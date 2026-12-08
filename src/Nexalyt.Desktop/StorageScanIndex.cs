using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Nexalyt.Desktop;

internal sealed class StorageIndexWriteException(Exception inner) : IOException("StorageIndexWriteFailed", inner);
internal sealed class StorageIndexLimitException() : IOException("StorageIndexQuotaReached");
internal sealed record StorageIndexPage(IReadOnlyList<StorageEntry> Files, long Matches, bool HasMore)
{
    internal IReadOnlyList<StorageEntry> MapRows { get; init; } = [];
    internal long ObservedBytes { get; init; }
    internal long ObservedFiles { get; init; }
}

// Session-only metadata index. The owner-only CreateNew file is deleted by its
// held handle on close. Queries never revisit the user's filesystem.
internal sealed class StorageScanIndex : IDisposable
{
    internal const long MaximumBytes = 512L * 1024 * 1024;
    private readonly FileStream _file;
    private readonly BinaryWriter _writer;
    private readonly SemaphoreSlim _queryGate = new(1, 1);
    private readonly string _directory;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private long _records;
    private long _writtenBytes;
    internal long WrittenBytes => _writtenBytes;
    internal bool IsPrivatePath(string path) => StorageDeletionPolicy.Within(path, _directory);
    private bool _appendMode = true;
    private string _previousPath = "";
    private string[] _roots = [];
    private readonly object _summaryLock = new();
    private readonly Dictionary<string, (long Bytes, long Files, bool Directory, DateTimeOffset Modified)> _summary = new(StringComparer.OrdinalIgnoreCase);
    internal void SetRoots(IReadOnlyList<string> roots) => _roots = roots.Select(Path.GetFullPath).ToArray();
    internal IReadOnlyList<StorageEntry> LiveSummary()
    {
        lock (_summaryLock)
        {
            return _summary.OrderByDescending(pair => pair.Value.Bytes).Take(200).Select(pair => new StorageEntry(pair.Key, pair.Value.Directory, pair.Value.Bytes, pair.Value.Modified,
                new("Review", "Quét đang diễn ra; chưa cho thao tác xóa.", false), partial: true) { FileCount = pair.Value.Files }).ToArray();
        }
    }
    private void Summarize(string path, long bytes, DateTimeOffset modified, bool directory)
    {
        foreach (var root in _roots)
        {
            var prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { continue; }
            var relative = path[prefix.Length..]; var separator = relative.IndexOf(Path.DirectorySeparatorChar);
            if (relative.Length == 0) { return; }
            var key = separator < 0 ? path : prefix + relative[..separator];
            lock (_summaryLock)
            {
                if (!_summary.TryGetValue(key, out var before) && _summary.Count >= 16384) { return; }
                _summary[key] = (checked(before.Bytes + (directory ? 0 : bytes)), before.Files + (directory ? 0 : 1), separator >= 0 || directory, modified);
            }
            return;
        }
    }
    private static Row ReadRow(BinaryReader reader, ref string previous)
    {
        var shared = reader.ReadInt32(); var length = reader.ReadInt32();
        if (shared < 0 || shared > previous.Length || length is < -3000 or > 6000 || length < 0 && (length & 1) != 0) { throw new IOException("StorageIndexCorrupt"); }
        var size = Math.Abs(length); var data = reader.ReadBytes(size); if (data.Length != size) { throw new EndOfStreamException(); }
        string suffix;
        if (length >= 0) { suffix = Utf8.GetString(data); }
        else { var raw = new char[size / 2]; for (var i = 0; i < raw.Length; i++) { raw[i] = (char)(data[i * 2] | data[i * 2 + 1] << 8); } suffix = new string(raw); }
        var path = previous[..shared] + suffix;
        if (path.Length is < 1 or > 1500) { throw new IOException("StorageIndexCorrupt"); }
        previous = path;
        return new(path, reader.ReadInt64(), DateTimeOffset.FromFileTime(reader.ReadInt64()), (FileAttributes)reader.ReadUInt32());
    }
    internal long Count { get; private set; }
    internal long Bytes { get; private set; }
    internal StorageScanIndex()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("NormalIndexAccountRequired"); }
        var parentPath = Path.GetTempPath();
        using var parent = new CleanerFileAccess(parentPath, journalOnly: true);
        _directory = Path.Combine(parentPath, "Nexalyt-StorageIndex-" + Guid.NewGuid().ToString("N"));
        var directoryAcl = new DirectorySecurity(); directoryAcl.SetAccessRuleProtection(true, false); directoryAcl.SetOwner(identity.User!);
        foreach (var sid in new[] { identity.User!, new SecurityIdentifier("S-1-5-18"), new SecurityIdentifier("S-1-5-32-544") })
        { directoryAcl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); }
        new DirectoryInfo(_directory).Create(directoryAcl);
        using var held = new CleanerFileAccess(_directory, journalOnly: true); held.ValidatePrivateRoot();
        var security = new FileSecurity(); security.SetAccessRuleProtection(true, false); security.SetOwner(identity.User!);
        foreach (var sid in new[] { identity.User!, new SecurityIdentifier("S-1-5-18"), new SecurityIdentifier("S-1-5-32-544") })
        { security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, AccessControlType.Allow)); }
        _file = new FileInfo(Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".index")).Create(
            FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 65536, FileOptions.DeleteOnClose, security);
        _writer = new BinaryWriter(_file, Encoding.Unicode, true);
    }
    internal void Append(string path, long bytes, DateTimeOffset modified, FileAttributes attributes)
    {
        if (path.Length is 0 or > 1500 || bytes < 0) { throw new IOException("StorageIndexRecordRejected"); }
        var common = 0;
        while (common < _previousPath.Length && common < path.Length && _previousPath[common] == path[common]) { common++; }
        // Share only complete directory components; Unicode surrogate pairs cannot be split.
        while (common > 0 && path[common - 1] != Path.DirectorySeparatorChar) { common--; }
        byte[] suffix; var rawUtf16 = false;
        try { suffix = Utf8.GetBytes(path[common..]); }
        catch (EncoderFallbackException)
        {
            // NTFS names are UTF-16 code units. Preserve an unpaired surrogate
            // exactly rather than silently indexing a different replacement name.
            rawUtf16 = true; var tail = path[common..]; suffix = new byte[tail.Length * 2];
            for (var i = 0; i < tail.Length; i++) { suffix[i * 2] = (byte)tail[i]; suffix[i * 2 + 1] = (byte)(tail[i] >> 8); }
        }
        if (_writtenBytes + suffix.Length + 28 > MaximumBytes) { throw new StorageIndexLimitException(); }
        if (!_appendMode) { _file.Seek(0, SeekOrigin.End); _appendMode = true; }
        _writer.Write(common); _writer.Write(rawUtf16 ? -suffix.Length : suffix.Length); _writer.Write(suffix); _previousPath = path;
        _writer.Write(bytes); _writer.Write(modified.ToFileTime()); _writer.Write((uint)attributes);
        _writtenBytes += suffix.Length + 28;
        _records++; if ((attributes & FileAttributes.Directory) == 0) { Count++; Bytes = checked(Bytes + bytes); }
        Summarize(path, bytes, modified, (attributes & FileAttributes.Directory) != 0);
    }
    private sealed record Row(string Path, long Bytes, DateTimeOffset Modified, FileAttributes Attributes);
    internal Task<StorageIndexPage> QueryAsync(string search, string category, string filter, int order, StorageEntry? after, CancellationToken token, string? within = null) => Task.Run(async () =>
    {
        await _queryGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
        _writer.Flush(); _file.Position = 0; _appendMode = false;
        using var reader = new BinaryReader(_file, Encoding.Unicode, true);
        var previousPath = "";
        int Compare(Row a, Row b)
        {
            var primary = order switch { 1 => a.Bytes.CompareTo(b.Bytes), 2 => 0, 3 => b.Modified.CompareTo(a.Modified), _ => b.Bytes.CompareTo(a.Bytes) };
            return primary != 0 ? primary : StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path);
        }
        var comparer = Comparer<Row>.Create(Compare);
        var queue = new PriorityQueue<Row, Row>(Comparer<Row>.Create((a, b) => Compare(b, a)));
        var anchor = after is null ? null : new Row(after.Path, after.Bytes, after.Modified, 0);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30); long matches = 0, observedBytes = 0, observedFiles = 0;
        for (long index = 0; index < _records; index++)
        {
            token.ThrowIfCancellationRequested();
            var row = ReadRow(reader, ref previousPath);
            if ((row.Attributes & FileAttributes.Directory) != 0 || within is not null && !row.Path.StartsWith(within.TrimEnd((char)92) + "\\", StringComparison.OrdinalIgnoreCase)) { continue; }
            if (row.Bytes < 0) { throw new IOException("StorageIndexCorrupt"); }
            observedBytes = checked(observedBytes + row.Bytes); observedFiles++;
            if (row.Path.Contains(search, StringComparison.OrdinalIgnoreCase) && (filter != "large" || row.Bytes >= 1024L * 1024 * 1024) && (filter != "old" || row.Modified <= cutoff))
            {
                StorageAssessment? assessment = null;
                if (category != "Tất cả" || filter == "temp") { assessment = StorageDeletionPolicy.Assess(row.Path, false, row.Attributes, row.Modified, DateTimeOffset.UtcNow); }
                if ((category == "Tất cả" || assessment!.Category == category) && (filter != "temp" || assessment!.Category is "Safe" or "Recommended"))
                {
                    matches++;
                    if (anchor is null || Compare(row, anchor) > 0)
                    {
                        if (queue.Count < DeepStorage.TopLimit + 1) { queue.Enqueue(row, row); }
                        else if (Compare(row, queue.Peek()) < 0) { queue.Dequeue(); queue.Enqueue(row, row); }
                    }
                }
            }
            if ((index & 2047) == 0) { await Task.Delay(1, token).ConfigureAwait(false); }
        }
        var ordered = queue.UnorderedItems.Select(item => item.Element).Order(comparer).ToArray();
        return new StorageIndexPage(ordered.Take(DeepStorage.TopLimit).Select(row => new StorageEntry(row.Path, false, row.Bytes, row.Modified,
            StorageDeletionPolicy.Assess(row.Path, false, row.Attributes, row.Modified, DateTimeOffset.UtcNow))).ToArray(), matches, ordered.Length > DeepStorage.TopLimit) { ObservedBytes = observedBytes, ObservedFiles = observedFiles };
        }
        finally { _queryGate.Release(); }
    }, token);

    // Aggregates every observed descendant for the immediate children of a folder.
    // Only child directories are retained (bounded); direct files use a top-page heap.
    internal Task<StorageIndexPage> BrowseAsync(IReadOnlyList<string> roots, string? folder, int order, StorageEntry? after, CancellationToken token) => Task.Run(async () =>
    {
        await _queryGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
        _writer.Flush(); _file.Position = 0; _appendMode = false;
        using var reader = new BinaryReader(_file, Encoding.Unicode, true);
        var previousPath = "";
        var directories = new Dictionary<string, (long Bytes, long Files, DateTimeOffset Modified)>(StringComparer.OrdinalIgnoreCase);
        int Compare(StorageEntry a, StorageEntry b)
        {
            var kind = b.Directory.CompareTo(a.Directory); if (kind != 0) { return kind; }
            var primary = order switch { 1 => a.Bytes.CompareTo(b.Bytes), 2 => 0, 3 => b.Modified.CompareTo(a.Modified), _ => b.Bytes.CompareTo(a.Bytes) };
            return primary != 0 ? primary : StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path);
        }
        var comparer = Comparer<StorageEntry>.Create(Compare);
        var files = new PriorityQueue<StorageEntry, StorageEntry>(Comparer<StorageEntry>.Create((a, b) => Compare(b, a)));
        var mapFiles = new PriorityQueue<StorageEntry, long>();
        var prefix = folder?.TrimEnd((char)92) + "\\";
        long matches = 0, observedBytes = 0, observedFiles = 0;
        void DirectoryRow(string path, Row row, bool exact)
        {
            if (!directories.TryGetValue(path, out var total) && directories.Count >= 16384) { throw new IOException("DirectoryFanoutLimit"); }
            var isFile = (row.Attributes & FileAttributes.Directory) == 0;
            directories[path] = (checked(total.Bytes + (isFile ? row.Bytes : 0)), total.Files + (isFile ? 1 : 0), exact ? row.Modified : total.Modified);
        }
        for (long index = 0; index < _records; index++)
        {
            token.ThrowIfCancellationRequested();
            var row = ReadRow(reader, ref previousPath);
            if (row.Bytes < 0) { throw new IOException("StorageIndexCorrupt"); }
            var directory = (row.Attributes & FileAttributes.Directory) != 0;
            if (folder is null)
            {
                var root = roots.FirstOrDefault(root => row.Path.TrimEnd((char)92).Equals(root.TrimEnd((char)92), StringComparison.OrdinalIgnoreCase) || row.Path.StartsWith(root.TrimEnd((char)92) + "\\", StringComparison.OrdinalIgnoreCase));
                if (root is null) { continue; }
                DirectoryRow(root, row, row.Path.TrimEnd((char)92).Equals(root.TrimEnd((char)92), StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                if (!row.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { continue; }
                var relative = row.Path[prefix.Length..]; var separator = relative.IndexOf((char)92);
                if (separator >= 0) { DirectoryRow(prefix + relative[..separator], row, false); }
                else if (directory) { DirectoryRow(row.Path, row, true); }
                else
                {
                    matches++;
                    var file = new StorageEntry(row.Path, false, row.Bytes, row.Modified, StorageDeletionPolicy.Assess(row.Path, false, row.Attributes, row.Modified, DateTimeOffset.UtcNow));
                    mapFiles.Enqueue(file, file.Bytes); if (mapFiles.Count > 200) { mapFiles.Dequeue(); }
                    if (after is null || Compare(file, after) > 0)
                    {
                        if (files.Count < DeepStorage.TopLimit + 1) { files.Enqueue(file, file); }
                        else if (Compare(file, files.Peek()) < 0) { files.Dequeue(); files.Enqueue(file, file); }
                    }
                }
            }
            if (!directory) { observedBytes = checked(observedBytes + row.Bytes); observedFiles++; }
            if ((index & 2047) == 0) { await Task.Delay(1, token).ConfigureAwait(false); }
        }
        matches += directories.Count;
        var folderRows = directories.Select(pair => new StorageEntry(pair.Key, true, pair.Value.Bytes, pair.Value.Modified,
            StorageDeletionPolicy.Assess(pair.Key, true, 0, pair.Value.Modified, DateTimeOffset.UtcNow)) { FileCount = pair.Value.Files }).ToArray();
        var children = folderRows
            .Concat(files.UnorderedItems.Select(item => item.Element)).Where(row => after is null || Compare(row, after) > 0).Order(comparer).Take(DeepStorage.TopLimit + 1).ToArray();
        return new StorageIndexPage(children.Take(DeepStorage.TopLimit).ToArray(), matches, children.Length > DeepStorage.TopLimit) { ObservedBytes = observedBytes, ObservedFiles = observedFiles, MapRows = folderRows.Concat(mapFiles.UnorderedItems.Select(item => item.Element)).OrderByDescending(row => row.Bytes).Take(200).ToArray() };
        }
        finally { _queryGate.Release(); }
    }, token);
    public void Dispose()
    {
        _writer.Dispose(); _file.Dispose();
        // Only this freshly created empty directory is removed. No recursive cleanup.
        try { MaintenanceInspection.RequirePlainPath(_directory); Directory.Delete(_directory, false); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}

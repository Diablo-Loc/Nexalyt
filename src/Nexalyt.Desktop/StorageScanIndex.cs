using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Nexalyt.Desktop;

internal sealed class StorageIndexWriteException(Exception inner) : IOException("StorageIndexWriteFailed", inner);
internal sealed class StorageIndexLimitException() : IOException("StorageIndexQuotaReached");
internal sealed record StorageIndexPage(IReadOnlyList<StorageEntry> Files, long Matches, bool HasMore)
{
    internal int? LocatedPage { get; init; }
    internal StorageEntry? StartAnchor { get; init; }
    internal IReadOnlyList<StorageEntry> MapRows { get; init; } = [];
    internal IReadOnlyList<StorageMapNode> MapNodes { get; init; } = [];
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
    // Cache only metadata labels, never deletion admission; bounded to 4 MiB.
    private byte[] _assessmentCategories = [];
    private static readonly string[] AssessmentNames = ["", "Review", "Protected", "Recommended", "Safe"];
    private string? _assessmentRoots;
    private DateTimeOffset _assessmentExpires = DateTimeOffset.MaxValue;
    internal long LastAssessmentEvaluations { get; private set; }
    private void PrepareAssessments(StorageDeletionPolicy.QueryContext context, DateTimeOffset now)
    {
        var roots = string.Join('\0', context.Windows, context.Profile, context.Local, context.Roaming, context.ProgramFiles, context.ProgramFilesX86, context.Common, context.Temp);
        if (_assessmentRoots != roots || now >= _assessmentExpires)
        { _assessmentCategories = []; _assessmentExpires = now.AddMinutes(10); _assessmentRoots = roots; }
        var count = (int)Math.Min(_records, 4 * 1024 * 1024);
        if (_assessmentCategories.Length < count) { Array.Resize(ref _assessmentCategories, count); }
        LastAssessmentEvaluations = 0;
    }
    private string AssessmentCategory(Row row, long index, StorageDeletionPolicy.QueryContext context, DateTimeOffset now)
    {
        if (index < _assessmentCategories.Length && _assessmentCategories[index] is > 0 and <= 4) { return AssessmentNames[_assessmentCategories[index]]; }
        var category = context.Category(row.Path, row.Attributes, row.Modified, now);
        LastAssessmentEvaluations++;
        if (index < _assessmentCategories.Length) { _assessmentCategories[index] = (byte)Array.IndexOf(AssessmentNames, category); }
        // Invalidate when the immutable file timestamp crosses either Temp age boundary.
        if (category != "Protected" && row.Modified <= now && row.Modified >= now.AddDays(-30) && Path.GetExtension(row.Path).ToLowerInvariant() is ".tmp" or ".temp" or ".cache" && StorageDeletionPolicy.Within(row.Path, context.Temp))
        {
            foreach (var days in new[] { 7, 30 })
            { var boundary = row.Modified.AddDays(days); if (boundary > now && boundary < _assessmentExpires) { _assessmentExpires = boundary; } }
        }
        return category;
    }
    private sealed class DirectorySpan(string path, string previous, long offset, long record)
    {
        internal readonly string Path = path, Prefix = path.TrimEnd('\\') + "\\", Previous = previous;
        internal readonly long Offset = offset, Record = record;
        internal long? End;
    }
    private readonly Dictionary<string, DirectorySpan> _spans = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stack<DirectorySpan> _openSpans = new();
    private readonly HashSet<string> _nonContiguous = new(StringComparer.OrdinalIgnoreCase);
    private string _lastDirectory = "";
    private long _deepSpanBytes, _shallowSpanBytes;
    internal long LastReadRecords { get; private set; }
    private (string? Folder, int Order, string? Anchor, long Records, string Roots, StorageIndexPage Page)? _browseCache;
    private (string? Folder, long Records, string Roots, IReadOnlyList<StorageMapNode> Nodes)? _mapCache;
    private void Checkpoint(string path, bool directory)
    {
        var slash = path.LastIndexOf('\\');
        if (slash > 1 && !path.AsSpan(0, slash).Equals(_lastDirectory, StringComparison.OrdinalIgnoreCase))
        {
            _lastDirectory = path[..slash];
            for (var parent = _lastDirectory; parent.Length >= 3; parent = Path.GetDirectoryName(parent) ?? "")
            {
                if (_spans.TryGetValue(parent, out var closed) && closed.End is not null) { _spans.Remove(parent); _nonContiguous.Add(parent); }
            }
        }
        while (_openSpans.TryPeek(out var open) && !path.StartsWith(open.Prefix, StringComparison.OrdinalIgnoreCase)) { open.End = _records; _openSpans.Pop(); }
        if (!directory || _spans.ContainsKey(path) || _nonContiguous.Contains(path)) { return; }
        var shallow = _roots.Any(root => path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && path[root.Length..].Count(c => c == '\\') <= 3);
        var cost = 256L + 4L * path.Length + 2L * _previousPath.Length;
        if (_spans.Count >= 20000 || (shallow ? _shallowSpanBytes + cost > 2 * 1024 * 1024 : _deepSpanBytes + cost > 6 * 1024 * 1024)) { return; }
        var span = new DirectorySpan(path, _previousPath, _writtenBytes, _records); _spans.Add(path, span); _openSpans.Push(span);
        if (shallow) { _shallowSpanBytes += cost; } else { _deepSpanBytes += cost; }
    }
    private (string Previous, long First, long End) BeginRead(string? folder)
    {
        LastReadRecords = 0;
        if (folder is not null && _spans.TryGetValue(folder, out var span))
        { _file.Position = span.Offset; return (span.Previous, span.Record, span.End ?? _records); }
        _file.Position = 0; return ("", 0, _records);
    }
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
        Checkpoint(path, (attributes & FileAttributes.Directory) != 0);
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
    internal Task<StorageIndexPage> QueryAsync(string search, string category, string filter, int order, StorageEntry? after, CancellationToken token, string? within = null, IProgress<(long Read, long Total, long Matches)>? progress = null, StorageEntry? locate = null, int locateOffset = 0) => Task.Run(async () =>
    {
        await _queryGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
        _writer.Flush(); _file.Position = 0; _appendMode = false;
        using var reader = new BinaryReader(_file, Encoding.Unicode, true);
        var range = BeginRead(within); var previousPath = range.Previous; using var pacer = new StorageWorkPacer();
        int Compare(Row a, Row b)
        {
            var primary = order switch { 1 => a.Bytes.CompareTo(b.Bytes), 2 => 0, 3 => b.Modified.CompareTo(a.Modified), _ => b.Bytes.CompareTo(a.Bytes) };
            return primary != 0 ? primary : StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path);
        }
        var comparer = Comparer<Row>.Create(Compare);
        var queue = new PriorityQueue<Row, Row>(Comparer<Row>.Create((a, b) => Compare(b, a)));
        // Locate a map file in global order without loading all paths or walking pages.
        // Two preceding pages suffice for both direct focus and Previous from a jump.
        var preceding = new PriorityQueue<Row, Row>(comparer);
        var following = new PriorityQueue<Row, Row>(Comparer<Row>.Create((a, b) => Compare(b, a)));
        var target = locate is null ? null : new Row(locate.Path, locate.Bytes, locate.Modified, 0);
        long rank = 0; var found = false;
        var anchor = after is null ? null : new Row(after.Path, after.Bytes, after.Modified, 0);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30); long matches = 0, observedBytes = 0, observedFiles = 0;
        var map = new StorageMapBuilder(); long matchedBytes = 0;
        var assessmentContext = new StorageDeletionPolicy.QueryContext();
        var tempPrefix = assessmentContext.Temp.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var assessedAt = DateTimeOffset.UtcNow; PrepareAssessments(assessmentContext, assessedAt);
        var queryClock = System.Diagnostics.Stopwatch.StartNew(); var nextProgress = TimeSpan.Zero;
        var wildcard = search.Contains('*', StringComparison.Ordinal) || search.Contains('?', StringComparison.Ordinal);
        var mapRoots = new Dictionary<string, (long Bytes, long Files)>(StringComparer.OrdinalIgnoreCase);
        for (long index = range.First; index < range.End; index++)
        {
            token.ThrowIfCancellationRequested();
            LastReadRecords++;
            if ((index & 255) == 0) { await pacer.YieldAsync(token).ConfigureAwait(false); }
            if ((index & 4095) == 0 && queryClock.Elapsed >= nextProgress)
            { progress?.Report((index - range.First, range.End - range.First, matches)); nextProgress = queryClock.Elapsed + TimeSpan.FromMilliseconds(500); }
            var row = ReadRow(reader, ref previousPath);
            if ((row.Attributes & FileAttributes.Directory) != 0 || within is not null && !row.Path.StartsWith(within.TrimEnd((char)92) + "\\", StringComparison.OrdinalIgnoreCase)) { continue; }
            if (row.Bytes < 0) { throw new IOException("StorageIndexCorrupt"); }
            observedBytes = checked(observedBytes + row.Bytes); observedFiles++;
            var nameMatch = wildcard ? System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(search, Path.GetFileName(row.Path), true) || System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(search, row.Path, true) : row.Path.Contains(search, StringComparison.OrdinalIgnoreCase);
            if (nameMatch && (filter != "large" || row.Bytes >= 1024L * 1024 * 1024) && (filter != "old" || row.Modified <= cutoff))
            {
                // Recommended/Safe can only come from this existing Temp scope.
                // Reject impossible candidates before the full protected-path assessment.
                if ((category is "Recommended" or "Safe" || filter == "temp") &&
                    (!row.Path.StartsWith(tempPrefix, StringComparison.OrdinalIgnoreCase) || Path.GetExtension(row.Path).ToLowerInvariant() is not (".tmp" or ".temp" or ".cache"))) { continue; }
                var assessment = category != "Tất cả" || filter == "temp" ? AssessmentCategory(row, index, assessmentContext, assessedAt) : null;
                if ((category == "Tất cả" || assessment == category) && (filter != "temp" || assessment is "Safe" or "Recommended"))
                {
                    matches++;
                    if (target is not null)
                    {
                        if (Compare(row, target) < 0)
                        {
                            rank++;
                            if (preceding.Count < 2 * DeepStorage.TopLimit + 1) { preceding.Enqueue(row, row); }
                            else if (Compare(row, preceding.Peek()) > 0) { preceding.Dequeue(); preceding.Enqueue(row, row); }
                        }
                        else
                        {
                            found |= StorageDeletionPolicy.Same(row.Path, target.Path);
                            if (following.Count < DeepStorage.TopLimit + 1) { following.Enqueue(row, row); }
                            else if (Compare(row, following.Peek()) < 0) { following.Dequeue(); following.Enqueue(row, row); }
                        }
                    }
                    matchedBytes = checked(matchedBytes + row.Bytes);
                    var mapRoot = within ?? Path.GetPathRoot(row.Path)!;
                    map.Observe(mapRoot, row.Path, row.Bytes, row.Modified, row.Attributes);
                    mapRoots.TryGetValue(mapRoot, out var mapTotal); mapRoots[mapRoot] = (mapTotal.Bytes + row.Bytes, mapTotal.Files + 1);
                    if (anchor is null || Compare(row, anchor) > 0)
                    {
                        if (queue.Count < DeepStorage.TopLimit + 1) { queue.Enqueue(row, row); }
                        else if (Compare(row, queue.Peek()) < 0) { queue.Dequeue(); queue.Enqueue(row, row); }
                    }
                }
            }
        }
        var ordered = queue.UnorderedItems.Select(item => item.Element).Order(comparer).ToArray();
        int? locatedPage = null; StorageEntry? startAnchor = null;
        if (found)
        {
            locatedPage = Math.Max(0, checked((int)(rank / DeepStorage.TopLimit)) + Math.Clamp(locateOffset, -1, 0));
            var before = preceding.UnorderedItems.Select(item => item.Element).Order(comparer).ToArray();
            var countBefore = checked((int)(rank - (long)locatedPage.Value * DeepStorage.TopLimit));
            var start = before.Length - countBefore;
            if (start > 0) { var row = before[start - 1]; startAnchor = new(row.Path, false, row.Bytes, row.Modified, new("Context", "Page anchor", false)); }
            ordered = before.Skip(start).Concat(following.UnorderedItems.Select(item => item.Element).Order(comparer)).Take(DeepStorage.TopLimit + 1).ToArray();
        }
        return new StorageIndexPage(ordered.Take(DeepStorage.TopLimit).Select(row => new StorageEntry(row.Path, false, row.Bytes, row.Modified,
            StorageDeletionPolicy.Assess(row.Path, false, row.Attributes, row.Modified, DateTimeOffset.UtcNow))).ToArray(), matches, ordered.Length > DeepStorage.TopLimit) { LocatedPage = locatedPage, StartAnchor = startAnchor, ObservedBytes = matchedBytes, ObservedFiles = matches, MapNodes = map.Complete(within is null ? mapRoots.Select(pair => new StorageEntry(pair.Key, true, pair.Value.Bytes, cutoff, new("Context", "Thư mục chứa kết quả lọc; tổng chỉ gồm tệp khớp.", false)) { FileCount = pair.Value.Files }).ToArray() : [], within, matchedBytes, matches) };
        }
        finally { _queryGate.Release(); }
    }, token);

    // Aggregates every observed descendant for the immediate children of a folder.
    // Only child directories are retained (bounded); direct files use a top-page heap.
    internal Task<StorageIndexPage> BrowseAsync(IReadOnlyList<string> roots, string? folder, int order, StorageEntry? after, CancellationToken token, bool includeMap = true) => Task.Run(async () =>
    {
        await _queryGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
        token.ThrowIfCancellationRequested();
        var cacheAnchor = after is null ? null : $"{after.Directory}|{after.Path}|{after.Bytes}|{after.Modified.UtcTicks}";
        var rootKey = string.Join('\0', roots);
        if (_browseCache is { } cached && cached.Folder == folder && cached.Order == order && cached.Anchor == cacheAnchor && cached.Records == _records && cached.Roots == rootKey && (!includeMap || cached.Page.MapNodes.Count > 0 || cached.Page.ObservedBytes == 0))
        { LastReadRecords = 0; return cached.Page; }
        _writer.Flush(); _file.Position = 0; _appendMode = false;
        using var reader = new BinaryReader(_file, Encoding.Unicode, true);
        var range = BeginRead(folder); var previousPath = range.Previous; using var pacer = new StorageWorkPacer();
        var directories = new Dictionary<string, (long Bytes, long Files, DateTimeOffset Modified)>(StringComparer.OrdinalIgnoreCase);
        int Compare(StorageEntry a, StorageEntry b)
        {
            var kind = b.Directory.CompareTo(a.Directory); if (kind != 0) { return kind; }
            var primary = order switch { 1 => a.Bytes.CompareTo(b.Bytes), 2 => 0, 3 => b.Modified.CompareTo(a.Modified), _ => b.Bytes.CompareTo(a.Bytes) };
            return primary != 0 ? primary : StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path);
        }
        var comparer = Comparer<StorageEntry>.Create(Compare);
        int CompareFile(Row a, Row b)
        { var primary = order switch { 1 => a.Bytes.CompareTo(b.Bytes), 2 => 0, 3 => b.Modified.CompareTo(a.Modified), _ => b.Bytes.CompareTo(a.Bytes) }; return primary != 0 ? primary : StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path); }
        var files = new PriorityQueue<Row, Row>(Comparer<Row>.Create((a, b) => CompareFile(b, a)));
        var mapFiles = new PriorityQueue<Row, long>();
        var mapCached = _mapCache is { } prior && prior.Folder == folder && prior.Records == _records && prior.Roots == rootKey;
        var map = includeMap && !mapCached ? new StorageMapBuilder() : null;
        var anchor = after is null ? null : new Row(after.Path, after.Bytes, after.Modified, 0);
        var prefix = folder?.TrimEnd((char)92) + "\\";
        long matches = 0, observedBytes = 0, observedFiles = 0;
        void DirectoryRow(string path, Row row, bool exact)
        {
            if (!directories.TryGetValue(path, out var total) && directories.Count >= 16384) { throw new IOException("DirectoryFanoutLimit"); }
            var isFile = (row.Attributes & FileAttributes.Directory) == 0;
            directories[path] = (checked(total.Bytes + (isFile ? row.Bytes : 0)), total.Files + (isFile ? 1 : 0), exact ? row.Modified : total.Modified);
        }
        for (long index = range.First; index < range.End; index++)
        {
            token.ThrowIfCancellationRequested();
            LastReadRecords++;
            if ((index & 255) == 0) { await pacer.YieldAsync(token).ConfigureAwait(false); }
            var row = ReadRow(reader, ref previousPath);
            if (row.Bytes < 0) { throw new IOException("StorageIndexCorrupt"); }
            var directory = (row.Attributes & FileAttributes.Directory) != 0;
            string mapRoot;
            if (folder is null)
            {
                var root = roots.FirstOrDefault(root => row.Path.TrimEnd((char)92).Equals(root.TrimEnd((char)92), StringComparison.OrdinalIgnoreCase) || row.Path.StartsWith(root.TrimEnd((char)92) + "\\", StringComparison.OrdinalIgnoreCase));
                if (root is null) { continue; }
                mapRoot = root;
                DirectoryRow(root, row, row.Path.TrimEnd((char)92).Equals(root.TrimEnd((char)92), StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                if (!row.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { continue; }
                var relative = row.Path[prefix.Length..]; var separator = relative.IndexOf((char)92);
                mapRoot = separator >= 0 ? prefix + relative[..separator] : folder!;
                if (separator >= 0) { DirectoryRow(prefix + relative[..separator], row, false); }
                else if (directory) { DirectoryRow(row.Path, row, true); }
                else
                {
                    matches++;
                    if (mapFiles.Count < 200 || row.Bytes > mapFiles.Peek().Bytes) { mapFiles.Enqueue(row, row.Bytes); if (mapFiles.Count > 200) { mapFiles.Dequeue(); } }
                    if (after is null || after.Directory || CompareFile(row, anchor!) > 0)
                    {
                        if (files.Count < DeepStorage.TopLimit + 1) { files.Enqueue(row, row); }
                        else if (CompareFile(row, files.Peek()) < 0) { files.Dequeue(); files.Enqueue(row, row); }
                    }
                }
            }
            if (!directory) { observedBytes = checked(observedBytes + row.Bytes); observedFiles++; map?.Observe(mapRoot, row.Path, row.Bytes, row.Modified, row.Attributes); }
        }
        matches += directories.Count;
        var folderRows = directories.Select(pair => new StorageEntry(pair.Key, true, pair.Value.Bytes, pair.Value.Modified,
            StorageDeletionPolicy.Assess(pair.Key, true, 0, pair.Value.Modified, DateTimeOffset.UtcNow)) { FileCount = pair.Value.Files }).ToArray();
        static StorageEntry FileEntry(Row row) => new(row.Path, false, row.Bytes, row.Modified, StorageDeletionPolicy.Assess(row.Path, false, row.Attributes, row.Modified, DateTimeOffset.UtcNow));
        var children = folderRows
            .Concat(files.UnorderedItems.Select(item => FileEntry(item.Element))).Where(row => after is null || Compare(row, after) > 0).Order(comparer).Take(DeepStorage.TopLimit + 1).ToArray();
        var nodes = includeMap ? mapCached ? _mapCache!.Value.Nodes : map!.Complete(folderRows, folder, observedBytes, observedFiles) : [];
        if (includeMap) { _mapCache = (folder, _records, rootKey, nodes); }
        var result = new StorageIndexPage(children.Take(DeepStorage.TopLimit).ToArray(), matches, children.Length > DeepStorage.TopLimit) { ObservedBytes = observedBytes, ObservedFiles = observedFiles, MapRows = folderRows.Concat(mapFiles.UnorderedItems.Select(item => FileEntry(item.Element))).OrderByDescending(row => row.Bytes).Take(200).ToArray(), MapNodes = nodes };
        _browseCache = (folder, order, cacheAnchor, _records, rootKey, result); return result;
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

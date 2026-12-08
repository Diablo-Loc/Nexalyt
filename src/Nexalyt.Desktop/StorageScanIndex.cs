using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Nexalyt.Desktop;

internal sealed class StorageIndexWriteException(Exception inner) : IOException("StorageIndexWriteFailed", inner);
internal sealed class StorageIndexLimitException() : IOException("StorageIndexQuotaReached");
internal sealed record StorageIndexPage(IReadOnlyList<StorageEntry> Files, long Matches, bool HasMore);

// Session-only metadata index. The owner-only CreateNew file is deleted by its
// held handle on close. Queries never revisit the user's filesystem.
internal sealed class StorageScanIndex : IDisposable
{
    internal const long MaximumBytes = 512L * 1024 * 1024;
    private readonly FileStream _file;
    private readonly BinaryWriter _writer;
    private readonly string _directory;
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
        if (_file.Length + path.Length * 2L + 32 > MaximumBytes) { throw new StorageIndexLimitException(); }
        _file.Position = _file.Length;
        _writer.Write(path.Length); _writer.Write(Encoding.Unicode.GetBytes(path));
        _writer.Write(bytes); _writer.Write(modified.ToFileTime()); _writer.Write((uint)attributes);
        Count++; Bytes = checked(Bytes + bytes);
    }
    private sealed record Row(string Path, long Bytes, DateTimeOffset Modified, FileAttributes Attributes);
    internal Task<StorageIndexPage> QueryAsync(string search, string category, string filter, int order, StorageEntry? after, CancellationToken token) => Task.Run(async () =>
    {
        _writer.Flush(); _file.Position = 0;
        using var reader = new BinaryReader(_file, Encoding.Unicode, true);
        int Compare(Row a, Row b)
        {
            var primary = order switch { 1 => a.Bytes.CompareTo(b.Bytes), 2 => 0, 3 => b.Modified.CompareTo(a.Modified), _ => b.Bytes.CompareTo(a.Bytes) };
            return primary != 0 ? primary : StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path);
        }
        var comparer = Comparer<Row>.Create(Compare);
        var queue = new PriorityQueue<Row, Row>(Comparer<Row>.Create((a, b) => Compare(b, a)));
        var anchor = after is null ? null : new Row(after.Path, after.Bytes, after.Modified, 0);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30); long matches = 0;
        for (long index = 0; index < Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var characters = reader.ReadInt32(); if (characters is < 1 or > 1500) { throw new IOException("StorageIndexCorrupt"); }
            var text = reader.ReadBytes(characters * 2); if (text.Length != characters * 2) { throw new EndOfStreamException(); }
            var row = new Row(Encoding.Unicode.GetString(text), reader.ReadInt64(), DateTimeOffset.FromFileTime(reader.ReadInt64()), (FileAttributes)reader.ReadUInt32());
            if (row.Bytes < 0) { throw new IOException("StorageIndexCorrupt"); }
            if (row.Path.Contains(search, StringComparison.OrdinalIgnoreCase) && (filter != "large" || row.Bytes >= 1024L * 1024 * 1024) && (filter != "old" || row.Modified <= cutoff))
            {
                StorageAssessment? assessment = null;
                if (category != "Tất cả" || filter == "temp") { assessment = DeepStorage.Classify(row.Path, false, row.Attributes, row.Modified, DateTimeOffset.UtcNow); }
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
            DeepStorage.Classify(row.Path, false, row.Attributes, row.Modified, DateTimeOffset.UtcNow))).ToArray(), matches, ordered.Length > DeepStorage.TopLimit);
    }, token);
    public void Dispose()
    {
        _writer.Dispose(); _file.Dispose();
        // Only this freshly created empty directory is removed. No recursive cleanup.
        try { MaintenanceInspection.RequirePlainPath(_directory); Directory.Delete(_directory, false); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}

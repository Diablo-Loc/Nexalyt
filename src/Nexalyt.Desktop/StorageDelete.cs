using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Nexalyt.Desktop;

internal enum StorageDeleteMode { Recycle, Permanent }
internal sealed record StorageDeleteEntry(string Path, bool Directory, string ParentIdentity, CleanerFileAccess.Facts Facts);
internal sealed record StorageDeleteTarget(string Path, bool Directory, IReadOnlyList<StorageDeleteEntry> Entries, string Digest)
{
    internal long Bytes => Entries.Where(entry => !entry.Directory).Sum(entry => entry.Facts.Length);
    internal int Files => Entries.Count(entry => !entry.Directory);
    internal int Folders => Entries.Count(entry => entry.Directory);
}
internal sealed class StorageDeletePlan(IReadOnlyList<StorageDeleteTarget> targets, IReadOnlyList<string> skipped, StorageDeleteMode mode)
{
    internal Guid Id { get; } = Guid.NewGuid();
    internal DateTimeOffset At { get; } = DateTimeOffset.UtcNow;
    internal IReadOnlyList<StorageDeleteTarget> Targets { get; } = targets;
    internal IReadOnlyList<string> Skipped { get; } = skipped;
    internal StorageDeleteMode Mode { get; set; } = mode;
    internal int Used;
    internal string Fingerprint => StartupManager.Hash($"StorageDelete/v1|{Id:N}|{At:O}|{Mode}\n" + string.Join('\n', Targets.Select(target => target.Path + "|" + target.Digest)));
    internal string Summary => $"{Targets.Count} mục đã chọn · {Targets.Sum(target => target.Files):N0} tệp · {Targets.Sum(target => target.Folders):N0} thư mục · {MaintenanceInspection.Size(Targets.Sum(target => target.Bytes))}";
}
internal sealed record StorageDeleteResult(int Completed, int Kept, int Failed, long Bytes, string Details)
{
    internal string Summary => $"Đã xử lý {Completed} mục · giữ lại {Kept} · lỗi/chưa xác minh {Failed} · {MaintenanceInspection.Size(Bytes)} dung lượng logic.";
}

internal static class StorageDelete
{
    internal const int MaximumRoots = 40, MaximumEntries = 100000;
    private const long MaximumMetadata = 64 * 1024 * 1024;
    internal static IReadOnlyList<StorageEntry> Normalize(IReadOnlyList<StorageEntry> selected)
    {
        if (selected.Count is 0 or > MaximumRoots) { throw new IOException("Chọn từ 1 đến 40 mục gốc; mỗi thư mục được kiểm tra đầy đủ nội dung."); }
        var unique = selected.DistinctBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        return unique.Where(entry => !unique.Any(parent => parent.Directory && !StorageDeletionPolicy.Same(entry.Path, parent.Path) && StorageDeletionPolicy.Within(entry.Path, parent.Path))).ToArray();
    }
    internal static StorageDeleteTarget Inspect(string path, bool directory, CancellationToken token, bool administrative = false)
    {
        var clock = Stopwatch.StartNew(); long metadata = 0;
        var entries = new List<StorageDeleteEntry>();
        void Visit(string item, bool isDirectory, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (depth > 128 || entries.Count >= MaximumEntries || clock.Elapsed > TimeSpan.FromMinutes(2)) { throw new IOException("Nhánh vượt giới hạn kiểm tra. Chọn các thư mục con để xử lý từng phần; chưa xóa."); }
            metadata = checked(metadata + item.Length * 2L + 256);
            if (metadata > MaximumMetadata) { throw new IOException("Nhánh có quá nhiều metadata. Chọn thư mục con; chưa xóa."); }
            using var root = new CleanerFileAccess(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(item))!, administrative: administrative);
            using var leaf = root.StorageNode(Path.GetFileName(Path.TrimEndingDirectorySeparator(item)), isDirectory);
            var facts = CleanerFileAccess.Query(leaf.Handle);
            if (!isDirectory && facts.Links != 1) { throw new IOException("Tệp có nhiều liên kết cứng; giữ lại để tránh tác động tên khác."); }
            if (StorageDeletionPolicy.ProtectedReason(item, isDirectory, (FileAttributes)facts.Attributes) is { } blocked) { throw new IOException(blocked + " · " + item); }
            entries.Add(new(item, isDirectory, root.Identity, facts));
            if (!isDirectory) { return; }
            // Complete inventory, never a top-files sample. Sorting makes the digest stable.
            var children = new DirectoryInfo(item).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = 0, ReturnSpecialDirectories = false })
                .Take(MaximumEntries - entries.Count + 1).OrderBy(child => child.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            if (children.Length + entries.Count > MaximumEntries) { throw new IOException("Nhánh vượt giới hạn kiểm tra; chưa xóa."); }
            foreach (var child in children) { Visit(child.FullName, (child.Attributes & FileAttributes.Directory) != 0, depth + 1); }
            if (CleanerFileAccess.Query(leaf.Handle) != facts) { throw new IOException("Thư mục đổi trong lúc kiểm tra. Xem trước lại."); }
        }
        var full = Path.GetFullPath(path);
        if (StorageDeletionPolicy.ProtectedReason(full, directory, 0) is { } reason) { throw new IOException(reason); }
        Visit(full, directory, 0);
        return new(full, directory, entries.AsReadOnly(), Digest(entries));
    }
    internal static string Digest(IEnumerable<StorageDeleteEntry> entries)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var entry in entries)
        {
            hash.AppendData(Encoding.UTF8.GetBytes($"{entry.Path}|{entry.Directory}|{entry.ParentIdentity}|{entry.Facts}\n"));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    internal static StorageDeletePlan Preview(IReadOnlyList<StorageEntry> selected, StorageDeleteMode mode, CancellationToken token)
    {
        var targets = new List<StorageDeleteTarget>(); var skipped = new List<string>(); long entries = 0;
        foreach (var entry in Normalize(selected))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var target = Inspect(entry.Path, entry.Directory, token);
                if (target.Entries[0].Facts.Directory != entry.Directory || !entry.Directory && (target.Entries[0].Facts.Length != entry.Bytes || target.Entries[0].Facts.Written != entry.Modified.ToFileTime())) { throw new IOException("Tệp đổi sau quét. Quét/xem trước lại."); }
                entries += target.Entries.Count;
                if (entries > MaximumEntries) { throw new IOException("Tổng lựa chọn vượt giới hạn kiểm tra; tách thành các lượt nhỏ."); }
                targets.Add(target);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { skipped.Add(entry.Path + " · " + Explain(error)); }
        }
        return new(targets.AsReadOnly(), skipped.AsReadOnly(), mode);
    }
    internal static string Explain(Exception error) => error is UnauthorizedAccessException || CleanerFileAccess.IsAccessDenied(error)
        ? "Windows từ chối quyền truy cập. Chưa tác động; cần quyền quản trị hoặc đóng ứng dụng đang dùng."
        : error.Message is "TargetUnavailable" ? "Mục đang được dùng, đã đổi hoặc không mở được; giữ lại và kiểm tra lại."
        : error.Message is "UntrustedWriter" or "UntrustedSecurity" ? "Quyền sở hữu/ghi chưa an toàn; không tự sửa quyền."
        : error.Message;

    internal static Task<StorageDeleteResult> ExecuteAsync(StorageDeletePlan plan, nint owner, CancellationToken token, string? ledger = null)
    {
        var completion = new TaskCompletionSource<StorageDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.SetResult(Execute(plan, owner, ledger ?? MaintenanceJournal.DefaultRoot, token)); }
            catch (Exception error) { completion.SetException(error); }
        }) { IsBackground = true, Name = "Nexalyt.StorageDelete" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return completion.Task;
    }
    internal static StorageDeleteResult Execute(StorageDeletePlan plan, nint owner, string ledger, CancellationToken token)
    {
        if (plan.Targets.Count is 0 or > MaximumRoots || DateTimeOffset.UtcNow < plan.At || DateTimeOffset.UtcNow - plan.At > TimeSpan.FromMinutes(5) || Interlocked.Exchange(ref plan.Used, 1) != 0)
        { throw new IOException("Xem trước hết hạn/đã dùng. Kiểm tra lại trước khi xóa."); }
        using var journal = new MaintenanceJournal(ledger, plan.Id, plan.Mode == StorageDeleteMode.Recycle ? "Ổ đĩa · chuyển vào Thùng rác" : "Ổ đĩa · xóa vĩnh viễn", plan.Fingerprint);
        journal.Append("Authorized", plan.Summary + " · " + plan.Mode);
        int completed = 0, kept = plan.Skipped.Count, failed = 0; long bytes = 0; var details = new List<string>(plan.Skipped);
        var processed = 0;
        foreach (var target in plan.Targets)
        {
            if (token.IsCancellationRequested) { break; }
            processed++;
            var started = false;
            try
            {
                if (Inspect(target.Path, target.Directory, token).Digest != target.Digest) { throw new IOException("Nội dung/định danh đổi sau xem trước; giữ lại, không tự thử lại."); }
                journal.Append("Started", target.Path + " · " + target.Digest); started = true;
                if (plan.Mode == StorageDeleteMode.Recycle) { StorageShellRecycle.Recycle(target, owner, token); }
                else { Permanent(target, token); }
                completed++; bytes = checked(bytes + target.Bytes); journal.Append("ItemCompleted", target.Path + " · " + plan.Mode);
                details.Add(target.Path + " · " + (plan.Mode == StorageDeleteMode.Recycle ? "đã xác minh trong Thùng rác" : "đã xác minh xóa vĩnh viễn"));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or OperationCanceledException)
            {
                if (started) { failed++; } else { kept++; }
                var detail = target.Path + " · " + Explain(error); details.Add(detail);
                journal.Append(started ? "RecoveryRequired" : "Kept", detail);
                if (started) { break; }
            }
        }
        kept += plan.Targets.Count - processed;
        var result = new StorageDeleteResult(completed, kept, failed, bytes, string.Join('\n', details));
        journal.Append(failed > 0 ? "RecoveryRequired" : "Completed", result.Summary); return result;
    }
    private static void Permanent(StorageDeleteTarget target, CancellationToken token)
    {
        // Existing held disposition only. Directories are attempted after their
        // previewed children; new/unpreviewed children make the final removal fail.
        foreach (var entry in target.Entries.Reverse())
        {
            token.ThrowIfCancellationRequested();
            using var root = new CleanerFileAccess(Path.GetDirectoryName(entry.Path)!);
            using var leaf = root.StorageNode(Path.GetFileName(entry.Path), entry.Directory, delete: true);
            var facts = CleanerFileAccess.Query(leaf.Handle);
            var current = facts with { Changed = entry.Facts.Changed, Written = entry.Facts.Written, Length = entry.Facts.Length, Allocation = entry.Facts.Allocation };
            if (root.Identity != entry.ParentIdentity || (entry.Directory ? current != entry.Facts : facts != entry.Facts)) { throw new IOException("Mục đổi trước khi xóa; đã dừng."); }
            CleanerFileAccess.DeleteHeld(leaf.Handle); leaf.CloseFile();
            if (!leaf.Absent()) { throw new IOException("Chưa xác minh mục đã xóa; không tự thử lại."); }
        }
    }
}

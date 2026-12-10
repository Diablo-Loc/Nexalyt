using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Nexalyt.Desktop;

internal sealed record FileRecoveryReceipt(int Version, Guid Id, string Group, string Name, string ParentIdentity, long Bytes, long Written, string Sha256)
{
    public string? InstallRoot { get; init; }
    public bool RequiresAdministrator { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DirectorySecurity { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DirectoryIdentity { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Directory => Version == 3;
    public string Label => $"{Name} · {(Directory ? "Thư mục rỗng" : MaintenanceInspection.Size(Bytes))} · {DeepStorage.ResolveRoot(Group)}";
}
// Adjunct protected payload store; the existing MaintenanceJournal remains the only action/history ledger.
internal static class UninstallFileRecovery
{
    internal const long MaximumFileBytes = 4L * 1024 * 1024 * 1024;
    internal const int MaximumStoreEntries = 16384; // Bulk residue selection; the existing 4 GiB byte quota/free reserve remain fixed.
    internal const long MaximumPlanBytes = MaximumFileBytes; // Disk quota, not an in-memory payload budget.
    private const int ChunkBytes = 1024 * 1024;
    private const long FreeReserve = 256L * 1024 * 1024;
    internal const string Action = "Ứng dụng · bản khôi phục tệp";
    private const string RestoreAction = "Ứng dụng · khôi phục tệp";
    private const string Marker = "NXAPPFILE1:";
    private static readonly byte[] Entropy = "Nexalyt.Maintenance.FileRecovery/v1"u8.ToArray();
    private sealed record Payload(FileRecoveryReceipt Receipt, byte[] Content);
    internal static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexalyt.Maintenance.FileBackup");
    private static string Evidence(FileRecoveryReceipt r) => Marker + JsonSerializer.Serialize(r);
    private static void Validate(FileRecoveryReceipt r)
    {
        if (r.Version is not (1 or 2 or 3) || r.Id == Guid.Empty || !DeepStorage.IsGroup(r.Group) || !CleanerFileAccess.Component(r.Name) || r.Bytes is < 0 or > MaximumFileBytes || r.Sha256.Length != 64 || !r.Sha256.All(char.IsAsciiHexDigit) || r.ParentIdentity.Length is 0 or > 1800 || Evidence(r).Length > 2800 || !(r.InstallRoot is { } install ? r.Directory ? DirectoryPathAllowed(Path.Combine(DeepStorage.ResolveRoot(r.Group), r.Name), install) : UninstallAnalysis.ResiduePathAllowed(Path.Combine(DeepStorage.ResolveRoot(r.Group), r.Name), install) : DeepStorage.Classify(Path.Combine(DeepStorage.ResolveRoot(r.Group), r.Name), false, 0, DateTimeOffset.FromFileTime(r.Written), DateTimeOffset.UtcNow).CanRemove))
        { throw new IOException("FileRecoveryReceiptRejected"); }
        if (r.Directory ? r.InstallRoot is null || r.Bytes != 0 || r.DirectorySecurity is not { Length: > 0 and <= 1200 } || r.DirectoryIdentity is not { Length: <= 1900 } || !r.DirectoryIdentity.StartsWith(r.ParentIdentity + "/", StringComparison.Ordinal) || StartupManager.Hash(r.DirectorySecurity) != r.Sha256 : r.DirectorySecurity is not null || r.DirectoryIdentity is not null)
        { throw new IOException("DirectoryRecoveryReceiptRejected"); }
        // Admission includes the largest possible new identity. Never delete a
        // directory whose eventual mapping cannot fit the existing journal quota.
        if (r.Directory) { _ = DirectoryMapEvidence(r, new string('F', 1900)); }
    }
    private static CleanerFileAccess OpenStore(string directory, bool administrative = false)
    {
        using var parent = new CleanerFileAccess(Path.GetDirectoryName(directory)!, journalOnly: true, administrative: administrative);
        if (!Directory.Exists(directory))
        {
            using var identity = WindowsIdentity.GetCurrent(); var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false); acl.SetOwner(identity.User!);
            foreach (var sid in new[] { identity.User!, new SecurityIdentifier("S-1-5-18"), new SecurityIdentifier("S-1-5-32-544") })
            { acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); }
            new DirectoryInfo(directory).Create(acl);
        }
        var root = new CleanerFileAccess(directory, journalOnly: true, administrative: administrative);
        try { root.ValidatePrivateRoot(); return root; } catch { root.Dispose(); throw; }
    }
    internal static void EnsureCapacity(long bytes, int count, CancellationToken token, string? store = null)
    {
        if (bytes < 0 || count < 1 || count > MaximumStoreEntries) { throw new IOException("FileBackupQuotaReached"); }
        using var root = OpenStore(store ?? DefaultRoot); using var heldLock = root.Lock();
        long total = 0; var entries = 0;
        foreach (var path in Directory.EnumerateFileSystemEntries(root.Path))
        {
            token.ThrowIfCancellationRequested();
            var info = new FileInfo(path);
            if ((info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) { throw new IOException("FileBackupStoreRejected"); }
            total = checked(total + info.Length); entries++;
        }
        // Conservative whole-selection overhead. Capture repeats exact admission
        // under the store lock for every file; this preview never reserves space.
        var required = checked(bytes + (bytes / ChunkBytes + 2L * count) * 4096 + 4096L * count);
        if ((long)entries + count > MaximumStoreEntries || required > MaximumPlanBytes - total ||
            new DriveInfo(Path.GetPathRoot(root.Path)!).AvailableFreeSpace < required + FreeReserve)
        { throw new IOException("FileBackupQuotaOrFreeSpace"); }
    }
    internal static FileRecoveryReceipt Capture(CleanerTarget target, SafeFileHandle source, CancellationToken token, string? store = null, string? ledger = null, MaintenanceJournal? journal = null, string? installRoot = null, bool administrative = false)
    {
        token.ThrowIfCancellationRequested(); var current = CleanerFileAccess.Query(source);
        if (!DeepStorage.IsGroup(target.Group) || current != target.Facts || !SafeCleaner.Regular(current) || current.Length > MaximumFileBytes) { throw new IOException("FileBackupTargetChangedOrTooLarge"); }
        CleanerFileAccess.RequireDefaultStream(source);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[ChunkBytes];
        try
        {
            long offset = 0;
            while (offset < current.Length)
            {
                token.ThrowIfCancellationRequested(); var count = RandomAccess.Read(source, buffer.AsSpan(0, (int)Math.Min(buffer.Length, current.Length - offset)), offset);
                if (count == 0) { throw new EndOfStreamException(); }
                hash.AppendData(buffer, 0, count); offset += count;
            }
            if (CleanerFileAccess.Query(source) != current) { throw new IOException("FileChangedDuringBackup"); }
            var receipt = new FileRecoveryReceipt(2, Guid.NewGuid(), target.Group, target.Name, target.RootIdentity, current.Length, current.Written, Convert.ToHexString(hash.GetHashAndReset())) { InstallRoot = installRoot, RequiresAdministrator = administrative }; Validate(receipt);
            using var root = OpenStore(store ?? DefaultRoot, administrative); using var heldLock = root.Lock();
            long total = 0; var entries = 0;
            var required = checked(current.Length + (current.Length / ChunkBytes + 1) * 4096 + 4096);
            foreach (var path in Directory.EnumerateFileSystemEntries(root.Path))
            {
                if (++entries > MaximumStoreEntries) { throw new IOException("FileBackupQuotaReached"); }
                token.ThrowIfCancellationRequested(); var info = new FileInfo(path); if ((info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) { throw new IOException("FileBackupStoreRejected"); }
                total = checked(total + info.Length);
            }
            if (required > MaximumPlanBytes - total || new DriveInfo(Path.GetPathRoot(root.Path)!).AvailableFreeSpace < required + FreeReserve) { throw new IOException("FileBackupQuotaOrFreeSpace"); }
            using (var handle = root.RecoveryFile(receipt.Id.ToString("N") + ".nxmaint", true))
            using (var file = new FileStream(handle, FileAccess.ReadWrite))
            using (var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, true))
            {
                writer.Write(0x3246584E); offset = 0; long index = 0;
                while (offset < current.Length)
                {
                    token.ThrowIfCancellationRequested(); var size = (int)Math.Min(buffer.Length, current.Length - offset);
                    var used = 0; while (used < size) { var count = RandomAccess.Read(source, buffer.AsSpan(used, size - used), offset + used); if (count == 0) { throw new EndOfStreamException(); } used += count; }
                    var plain = buffer.AsSpan(0, size).ToArray();
                    try { var encrypted = ProtectedData.Protect(plain, ChunkEntropy(receipt, index++), DataProtectionScope.CurrentUser); writer.Write(encrypted.Length); writer.Write(encrypted); }
                    finally { CryptographicOperations.ZeroMemory(plain); }
                    offset += size;
                }
                writer.Flush(); file.Flush(true);
            }
            if (CleanerFileAccess.Query(source) != current) { throw new IOException("FileChangedDuringBackup"); }
            using (var verify = root.RecoveryFile(receipt.Id.ToString("N") + ".nxmaint", false))
            using (var file = new FileStream(verify, FileAccess.Read)) { ReadChunks(file, receipt, null, token); }
            if (journal is null) { using var ownJournal = new MaintenanceJournal(ledger ?? MaintenanceJournal.DefaultRoot, Guid.NewGuid(), Action, StartupManager.Hash(Evidence(receipt)), administrative); ownJournal.Append("Completed", Evidence(receipt)); }
            else { journal.Append("BackupVerified", Evidence(receipt)); }
            token.ThrowIfCancellationRequested(); return receipt;
        }
        finally { CryptographicOperations.ZeroMemory(buffer); }
    }
    private static byte[] ChunkEntropy(FileRecoveryReceipt receipt, long index) =>
        SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("Nexalyt.FileRecovery/v2|" + receipt.Id.ToString("N") + "|" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + receipt.Sha256));
    // Authentication binds each block to its receipt and position. Verify before any destination is created.
    private static void ReadChunks(Stream file, FileRecoveryReceipt receipt, Stream? output, CancellationToken token)
    {
        file.Position = 0; using var reader = new BinaryReader(file, System.Text.Encoding.UTF8, true);
        if (reader.ReadInt32() != 0x3246584E) { throw new IOException("FileBackupFormatRejected"); }
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); long offset = 0; long index = 0;
        while (offset < receipt.Bytes)
        {
            token.ThrowIfCancellationRequested(); var length = reader.ReadInt32();
            if (length is <= 0 or > ChunkBytes + 4096) { throw new IOException("FileBackupChunkRejected"); }
            var encrypted = reader.ReadBytes(length); if (encrypted.Length != length) { throw new EndOfStreamException(); }
            var plain = ProtectedData.Unprotect(encrypted, ChunkEntropy(receipt, index++), DataProtectionScope.CurrentUser);
            try
            {
                if (plain.Length != Math.Min(ChunkBytes, receipt.Bytes - offset)) { throw new IOException("FileBackupChunkSizeRejected"); }
                hash.AppendData(plain); output?.Write(plain); offset += plain.Length;
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        if (file.Position != file.Length || Convert.ToHexString(hash.GetHashAndReset()) != receipt.Sha256) { throw new IOException("FileBackupHashMismatch"); }
    }
    private static Payload Read(CleanerFileAccess root, FileRecoveryReceipt receipt)
    {
        Validate(receipt); if (receipt.Version != 1 || receipt.Bytes > 8 * 1024 * 1024) { throw new IOException("LegacyBackupSizeRejected"); }
        using var handle = root.RecoveryFile(receipt.Id.ToString("N") + ".nxmaint", false);
        var facts = CleanerFileAccess.Query(handle); if (facts.Length is <= 0 or > 16 * 1024 * 1024) { throw new IOException("FileBackupSizeRejected"); }
        using var file = new FileStream(handle, FileAccess.Read); var encrypted = new byte[(int)facts.Length]; file.ReadExactly(encrypted);
        var plain = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
        try
        {
            var payload = JsonSerializer.Deserialize<Payload>(plain) ?? throw new IOException("FileBackupInvalid");
            if (payload.Receipt != receipt || payload.Content.LongLength != receipt.Bytes || Convert.ToHexString(SHA256.HashData(payload.Content)) != receipt.Sha256) { CryptographicOperations.ZeroMemory(payload.Content); throw new IOException("FileBackupHashMismatch"); }
            return payload;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    internal static void Restore(FileRecoveryReceipt receipt, string? store = null, string? ledger = null, bool administrative = false, CancellationToken token = default)
    {
        if (receipt.RequiresAdministrator && !administrative) { throw new IOException("AdministrativeRestoreRequired"); }
        if (receipt.Directory) { RestoreDirectory(receipt, ledger ?? MaintenanceJournal.DefaultRoot, administrative, token); return; }
        Validate(receipt); using var backups = OpenStore(store ?? DefaultRoot, administrative); using var heldLock = backups.Lock();
        Payload? legacy = null;
        using var backupHandle = receipt.Version == 2 ? backups.RecoveryFile(receipt.Id.ToString("N") + ".nxmaint", false) : null;
        using var input = backupHandle is null ? null : new FileStream(backupHandle, FileAccess.Read);
        try
        {
            // Keep the verified backup exclusively open through the second streaming pass.
            if (input is not null) { ReadChunks(input, receipt, null, token); } else { legacy = Read(backups, receipt); }
            token.ThrowIfCancellationRequested();
            using var root = new CleanerFileAccess(DeepStorage.ResolveRoot(receipt.Group), administrative: administrative);
            if (!MatchesRecoveredParent(root.Path, receipt.ParentIdentity, root.Identity, ledger ?? MaintenanceJournal.DefaultRoot, administrative)) { throw new IOException("FileRestoreParentChanged"); }
            if (new DriveInfo(Path.GetPathRoot(root.Path)!).AvailableFreeSpace < receipt.Bytes + FreeReserve) { throw new IOException("FileRestoreFreeSpace"); }
            using var journal = new MaintenanceJournal(ledger ?? MaintenanceJournal.DefaultRoot, Guid.NewGuid(), RestoreAction, StartupManager.Hash(Evidence(receipt)), administrative);
            journal.Append("Authorized", Evidence(receipt)); journal.Append("Started", Evidence(receipt));
            try
            {
                using var handle = root.RecoveryFile(receipt.Name, true);
                using var file = new FileStream(handle, FileAccess.ReadWrite);
                if (input is not null) { ReadChunks(input, receipt, file, token); } else { file.Write(legacy!.Content); }
                file.Flush(true); file.Position = 0;
                if (Convert.ToHexString(SHA256.HashData(file)) != receipt.Sha256) { throw new IOException("FileRestoreReadbackFailed"); }
                File.SetLastWriteTimeUtc(handle, DateTime.FromFileTimeUtc(receipt.Written)); file.Flush(true);
                journal.Append("Completed", Evidence(receipt));
            }
            catch { journal.Append("RecoveryRequired", Evidence(receipt)); throw; }
        }
        finally { if (legacy is not null) { CryptographicOperations.ZeroMemory(legacy.Content); } }
    }
    internal static IReadOnlyList<FileRecoveryReceipt> Pending(IReadOnlyList<MaintenanceHistoryEntry> backups, IReadOnlyList<MaintenanceHistoryEntry> restores)
    {
        var done = restores.Where(r => r.State == "Completed").Select(r => r.Evidence).ToHashSet(StringComparer.Ordinal); var result = new List<FileRecoveryReceipt>();
        foreach (var entry in backups.Where(r => r.Action == Action && r.State is "Completed" or "BackupVerified" && !done.Contains(r.Evidence)))
        {
            if (!entry.Evidence.StartsWith(Marker, StringComparison.Ordinal)) { continue; }
            try { var receipt = JsonSerializer.Deserialize<FileRecoveryReceipt>(entry.Evidence[Marker.Length..]); if (receipt is not null) { Validate(receipt); result.Add(receipt); } }
            catch (Exception error) when (error is IOException or JsonException or ArgumentException) { }
        }
        if (result.GroupBy(receipt => receipt.Id).Any(group => group.Distinct().Count() != 1)) { throw new IOException("RecoveryIdentityConflict"); }
        return result.Distinct().ToArray();
    }
    private const string DirectoryMapAction = "Ứng dụng · danh tính thư mục khôi phục";
    private sealed record DirectoryMap(FileRecoveryReceipt Receipt, string Current);
    private sealed record CompactDirectoryMap(int Version, Guid ReceiptId, string ReceiptSha256, string Current);
    internal static string DirectoryMapEvidence(FileRecoveryReceipt receipt, string current)
    {
        if (!receipt.Directory || current.Length is 0 or > 1900) { throw new IOException("DirectoryMapInvalid"); }
        var evidence = JsonSerializer.Serialize(new CompactDirectoryMap(2, receipt.Id, StartupManager.Hash(Evidence(receipt)), current));
        if (evidence.Length > 3000) { throw new IOException("DirectoryMapQuotaRejected"); }
        return evidence;
    }
    private static string NodeIdentity(string parent, CleanerFileAccess.Facts facts) => $"{parent}/{facts.Volume:X16}:{facts.Low:X16}:{facts.High:X16}";
    internal static bool DirectoryPathAllowed(string path, string scope) =>
        !path.Equals(Path.TrimEndingDirectorySeparator(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
        !path.Split('\\').Any(part => new[] { "Microsoft", "Packages", "Credentials", "Protect", "Vault", "Crypto", "Installer", "Boot", "EFI" }.Contains(part, StringComparer.OrdinalIgnoreCase)) &&
        (path.Equals(scope, StringComparison.OrdinalIgnoreCase)
            ? UninstallAnalysis.ResiduePathAllowed(Path.Combine(path, "directory-recovery-check.dat"), scope)
            : UninstallAnalysis.ResiduePathAllowed(path, scope));
    internal static FileRecoveryReceipt[] PreviewDirectories(UninstallBaseline baseline, IReadOnlyList<StorageEntry> files, CancellationToken token)
    {
        var roots = UninstallAnalysis.EvidenceRoots(baseline.App, baseline.DataRoots);
        var result = new Dictionary<string, FileRecoveryReceipt>(StringComparer.OrdinalIgnoreCase);
        using var lookup = (baseline.Before?.Files as UninstallEvidenceIndex)?.CreateLookup();
        using var pacer = new StorageWorkPacer();
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            var scope = roots.FirstOrDefault(root => UninstallAnalysis.Within(file.Path, root));
            if (scope is null || !file.CanSelect || !(lookup?.Matches(file.Path, file.Bytes, file.Modified) ?? UninstallAnalysis.ResidueMatches(baseline, file.Path, file.Bytes, file.Modified))) { throw new IOException("DirectoryBaselineRequired"); }
            for (var path = Path.GetDirectoryName(file.Path); path is not null && UninstallAnalysis.Within(path, scope); path = Path.GetDirectoryName(path))
            {
                if (result.ContainsKey(path)) { continue; }
                if (result.Count >= MaximumStoreEntries) { throw new IOException("DirectoryPlanQuotaReached"); }
                // Never widen from a selected known file to an unrelated empty sibling.
                if (!DirectoryPathAllowed(path, scope)) { break; }
                using var parent = new CleanerFileAccess(Path.GetDirectoryName(path)!);
                using var node = parent.EmptyDirectory(Path.GetFileName(path), false);
                var facts = CleanerFileAccess.Query(node.Handle); var security = CleanerFileAccess.Security(node.Handle);
                var receipt = new FileRecoveryReceipt(3, Guid.NewGuid(), DeepStorage.Group(parent.Path), Path.GetFileName(path), parent.Identity, 0, facts.Written, StartupManager.Hash(security))
                { InstallRoot = scope, DirectorySecurity = security, DirectoryIdentity = NodeIdentity(parent.Identity, facts) };
                Validate(receipt); result.Add(path, receipt);
            }
            pacer.YieldAsync(token).AsTask().GetAwaiter().GetResult();
        }
        return result.OrderByDescending(pair => pair.Key.Count(c => c == '\\')).Select(pair => pair.Value).ToArray();
    }
    internal static bool DeleteEmptyDirectory(FileRecoveryReceipt receipt, string ledger, bool administrative = false, MaintenanceJournal? active = null, CancellationToken token = default)
    {
        Validate(receipt); if (!receipt.Directory) { throw new IOException("DirectoryReceiptRequired"); }
        token.ThrowIfCancellationRequested();
        using var parent = new CleanerFileAccess(DeepStorage.ResolveRoot(receipt.Group), administrative: administrative);
        if (parent.Identity != receipt.ParentIdentity) { throw new IOException("DirectoryParentChanged"); }
        using var node = parent.EmptyDirectory(receipt.Name, true);
        if (NodeIdentity(parent.Identity, CleanerFileAccess.Query(node.Handle)) != receipt.DirectoryIdentity || CleanerFileAccess.Security(node.Handle) != receipt.DirectorySecurity) { throw new IOException("DirectoryChanged"); }
        // A nonempty directory is rejected by the filesystem atomically. No
        // recursive walk/delete, pathname fallback or race-prone emptiness claim.
        using var ownJournal = active is null ? new MaintenanceJournal(ledger, Guid.NewGuid(), Action, StartupManager.Hash(Evidence(receipt)), administrative) : null;
        var journal = active ?? ownJournal!;
        journal.Append("BackupVerified", Evidence(receipt)); token.ThrowIfCancellationRequested();
        if (!CleanerFileAccess.DeleteEmptyHeldDirectory(node.Handle))
        { journal.Append("Partial", "DirectoryKept:" + receipt.Id.ToString("N")); return false; }
        node.CloseFile();
        if (!node.Absent()) { journal.Append("RecoveryRequired", Evidence(receipt)); throw new IOException("DirectoryDeletionUnverified"); }
        journal.Append("Completed", Evidence(receipt)); return true;
    }
    private static void RestoreDirectory(FileRecoveryReceipt receipt, string ledger, bool administrative, CancellationToken token)
    {
        Validate(receipt); token.ThrowIfCancellationRequested();
        if (!Pending(ledger, administrative).Contains(receipt)) { throw new IOException("DirectoryRecoveryNotAuthorized"); }
        using var parent = new CleanerFileAccess(DeepStorage.ResolveRoot(receipt.Group), administrative: administrative);
        if (!MatchesRecoveredParent(parent.Path, receipt.ParentIdentity, parent.Identity, ledger, administrative)) { throw new IOException("DirectoryRestoreParentChanged"); }
        _ = DirectoryMapEvidence(receipt, parent.Identity + "/0000000000000000:0000000000000000:0000000000000000");
        using var journal = new MaintenanceJournal(ledger, Guid.NewGuid(), RestoreAction, StartupManager.Hash(Evidence(receipt)), administrative);
        journal.Append("Started", Evidence(receipt));
        try
        {
            using var node = parent.RecoveryDirectory(receipt.Name, receipt.DirectorySecurity!);
            File.SetLastWriteTimeUtc(node, DateTime.FromFileTimeUtc(receipt.Written));
            var current = NodeIdentity(parent.Identity, CleanerFileAccess.Query(node));
            using var map = new MaintenanceJournal(ledger, Guid.NewGuid(), DirectoryMapAction, StartupManager.Hash(Evidence(receipt)), administrative);
            map.Append("Completed", DirectoryMapEvidence(receipt, current));
            journal.Append("Completed", Evidence(receipt));
        }
        catch { journal.Append("RecoveryRequired", Evidence(receipt)); throw; }
    }
    private static bool MatchesRecoveredParent(string path, string original, string current, string ledger, bool administrative)
    {
        if (original == current) { return true; }
        var backups = MaintenanceJournal.ReadRecoveryRecords(ledger, Action, administrative);
        var captures = backups.Where(row => row.State == "BackupVerified").Select(row => row.Evidence).ToHashSet(StringComparer.Ordinal);
        var receipts = Pending(backups, []).Where(row => row.Directory).ToDictionary(row => row.Id);
        foreach (var entry in MaintenanceJournal.ReadRecoveryRecords(ledger, DirectoryMapAction, administrative).Where(row => row.State == "Completed"))
        {
            DirectoryMap map;
            try
            {
                using var document = JsonDocument.Parse(entry.Evidence);
                if (document.RootElement.TryGetProperty("Version", out var version))
                {
                    var compact = JsonSerializer.Deserialize<CompactDirectoryMap>(entry.Evidence) ?? throw new IOException("DirectoryMapInvalid");
                    if (!version.TryGetInt32(out var schema) || schema != 2 || compact.Version != 2 || !receipts.TryGetValue(compact.ReceiptId, out var receipt) || compact.ReceiptSha256 != StartupManager.Hash(Evidence(receipt)) || compact.Current is not { Length: > 0 and <= 1900 }) { throw new IOException("DirectoryMapUnverified"); }
                    map = new(receipt, compact.Current);
                }
                else { map = JsonSerializer.Deserialize<DirectoryMap>(entry.Evidence) ?? throw new IOException("DirectoryMapInvalid"); }
            }
            catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException) { throw new IOException("DirectoryMapInvalid", error); }
            if (map.Receipt is null || map.Current is not { Length: > 0 and <= 1900 }) { throw new IOException("DirectoryMapInvalid"); }
            Validate(map.Receipt);
            if (!map.Receipt.Directory || !captures.Contains(Evidence(map.Receipt))) { throw new IOException("DirectoryMapUnverified"); }
            var restoredPath = Path.Combine(DeepStorage.ResolveRoot(map.Receipt.Group), map.Receipt.Name);
            var oldPrefix = map.Receipt.DirectoryIdentity!;
            if (UninstallAnalysis.Within(path, restoredPath) && (original == oldPrefix || original.StartsWith(oldPrefix + "/", StringComparison.Ordinal)) && map.Current + original[oldPrefix.Length..] == current) { return true; }
        }
        return false;
    }
    internal static IReadOnlyList<FileRecoveryReceipt> Pending(string ledger, bool administrative = false)
    {
        var backups = MaintenanceJournal.ReadRecoveryRecords(ledger, Action, administrative);
        var kept = backups.Where(row => row.State == "Partial" && row.Evidence.StartsWith("DirectoryKept:", StringComparison.Ordinal)).Select(row => row.Evidence[14..]).ToHashSet(StringComparer.Ordinal);
        return Pending(backups, MaintenanceJournal.ReadRecoveryRecords(ledger, RestoreAction, administrative))
            .Where(receipt => !receipt.Directory || !kept.Contains(receipt.Id.ToString("N")))
            .OrderBy(receipt => receipt.Directory ? 0 : 1).ThenBy(receipt => receipt.Directory ? DeepStorage.ResolveRoot(receipt.Group).Count(c => c == '\\') : 0).ToArray();
    }
}

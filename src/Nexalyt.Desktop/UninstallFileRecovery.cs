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
    public string Label => $"{Name} · {MaintenanceInspection.Size(Bytes)} · {DeepStorage.ResolveRoot(Group)}";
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
        if (r.Version is not (1 or 2) || r.Id == Guid.Empty || !DeepStorage.IsGroup(r.Group) || !CleanerFileAccess.Component(r.Name) || r.Bytes is < 0 or > MaximumFileBytes || r.Sha256.Length != 64 || !r.Sha256.All(char.IsAsciiHexDigit) || r.ParentIdentity.Length is 0 or > 1800 || Evidence(r).Length > 2800 || !(r.InstallRoot is { } install ? UninstallAnalysis.ResiduePathAllowed(Path.Combine(DeepStorage.ResolveRoot(r.Group), r.Name), install) : DeepStorage.Classify(Path.Combine(DeepStorage.ResolveRoot(r.Group), r.Name), false, 0, DateTimeOffset.FromFileTime(r.Written), DateTimeOffset.UtcNow).CanRemove))
        { throw new IOException("FileRecoveryReceiptRejected"); }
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
            if (root.Identity != receipt.ParentIdentity) { throw new IOException("FileRestoreParentChanged"); }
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
        return result;
    }
    internal static IReadOnlyList<FileRecoveryReceipt> Pending(string ledger, bool administrative = false) => Pending(MaintenanceJournal.ReadRecoveryRecords(ledger, Action, administrative), MaintenanceJournal.ReadRecoveryRecords(ledger, RestoreAction, administrative));
}

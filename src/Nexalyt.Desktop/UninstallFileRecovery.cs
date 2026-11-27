using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Nexalyt.Desktop;

internal sealed record FileRecoveryReceipt(int Version, Guid Id, string Group, string Name, string ParentIdentity, long Bytes, long Written, string Sha256)
{
    public string Label => $"{Name} · {MaintenanceInspection.Size(Bytes)} · {DeepStorage.ResolveRoot(Group)}";
}
// Adjunct protected payload store; the existing MaintenanceJournal remains the only action/history ledger.
internal static class UninstallFileRecovery
{
    internal const long MaximumFileBytes = 8 * 1024 * 1024;
    internal const long MaximumPlanBytes = 64 * 1024 * 1024;
    internal const string Action = "Ứng dụng · bản khôi phục tệp";
    private const string RestoreAction = "Ứng dụng · khôi phục tệp";
    private const string Marker = "NXAPPFILE1:";
    private static readonly byte[] Entropy = "Nexalyt.Maintenance.FileRecovery/v1"u8.ToArray();
    private sealed record Payload(FileRecoveryReceipt Receipt, byte[] Content);
    internal static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexalyt.Maintenance.FileBackup");
    private static string Evidence(FileRecoveryReceipt r) => Marker + JsonSerializer.Serialize(r);
    private static void Validate(FileRecoveryReceipt r)
    {
        if (r.Version != 1 || r.Id == Guid.Empty || !DeepStorage.IsGroup(r.Group) || !CleanerFileAccess.Component(r.Name) || r.Bytes is < 0 or > MaximumFileBytes || r.Sha256.Length != 64 || !r.Sha256.All(char.IsAsciiHexDigit) || r.ParentIdentity.Length is 0 or > 1800 || Evidence(r).Length > 2800 || !DeepStorage.Classify(Path.Combine(DeepStorage.ResolveRoot(r.Group), r.Name), false, 0, DateTimeOffset.FromFileTime(r.Written), DateTimeOffset.UtcNow).CanRemove)
        { throw new IOException("FileRecoveryReceiptRejected"); }
    }
    private static CleanerFileAccess OpenStore(string directory)
    {
        using var parent = new CleanerFileAccess(Path.GetDirectoryName(directory)!, journalOnly: true);
        if (!Directory.Exists(directory))
        {
            using var identity = WindowsIdentity.GetCurrent(); var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false); acl.SetOwner(identity.User!);
            foreach (var sid in new[] { identity.User!, new SecurityIdentifier("S-1-5-18"), new SecurityIdentifier("S-1-5-32-544") })
            { acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); }
            new DirectoryInfo(directory).Create(acl);
        }
        var root = new CleanerFileAccess(directory, journalOnly: true);
        try { root.ValidatePrivateRoot(); return root; } catch { root.Dispose(); throw; }
    }
    internal static FileRecoveryReceipt Capture(CleanerTarget target, SafeFileHandle source, CancellationToken token, string? store = null, string? ledger = null, MaintenanceJournal? journal = null)
    {
        token.ThrowIfCancellationRequested(); var current = CleanerFileAccess.Query(source);
        if (!DeepStorage.IsGroup(target.Group) || current != target.Facts || !SafeCleaner.Regular(current) || current.Length > MaximumFileBytes) { throw new IOException("FileBackupTargetChangedOrTooLarge"); }
        CleanerFileAccess.RequireDefaultStream(source);
        var content = new byte[checked((int)current.Length)];
        try
        {
            var offset = 0;
            while (offset < content.Length) { token.ThrowIfCancellationRequested(); var count = RandomAccess.Read(source, content.AsSpan(offset), offset); if (count == 0) { throw new EndOfStreamException(); } offset += count; }
            if (CleanerFileAccess.Query(source) != current) { throw new IOException("FileChangedDuringBackup"); }
            var receipt = new FileRecoveryReceipt(1, Guid.NewGuid(), target.Group, target.Name, target.RootIdentity, current.Length, current.Written, Convert.ToHexString(SHA256.HashData(content))); Validate(receipt);
            using var root = OpenStore(store ?? DefaultRoot); using var heldLock = root.Lock();
            long total = 0; var entries = 0;
            foreach (var path in Directory.EnumerateFileSystemEntries(root.Path))
            {
                if (++entries > 200) { throw new IOException("FileBackupQuotaReached"); }
                var info = new FileInfo(path); if ((info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) { throw new IOException("FileBackupStoreRejected"); }
                total = checked(total + info.Length); if (total + content.Length * 2 + 32768 > 256 * 1024 * 1024) { throw new IOException("FileBackupQuotaReached"); }
            }
            var plain = JsonSerializer.SerializeToUtf8Bytes(new Payload(receipt, content)); byte[] encrypted;
            try { encrypted = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser); } finally { CryptographicOperations.ZeroMemory(plain); }
            using (var handle = root.RecoveryFile(receipt.Id.ToString("N") + ".nxmaint", true))
            using (var file = new FileStream(handle, FileAccess.ReadWrite)) { file.Write(encrypted); file.Flush(true); }
            var loaded = Read(root, receipt);
            CryptographicOperations.ZeroMemory(loaded.Content);
            if (journal is null) { using var ownJournal = new MaintenanceJournal(ledger ?? MaintenanceJournal.DefaultRoot, Guid.NewGuid(), Action, StartupManager.Hash(Evidence(receipt))); ownJournal.Append("Completed", Evidence(receipt)); }
            else { journal.Append("BackupVerified", Evidence(receipt)); } // Means backup verified, not that the source was deleted.
            token.ThrowIfCancellationRequested(); return receipt;
        }
        finally { CryptographicOperations.ZeroMemory(content); }
    }
    private static Payload Read(CleanerFileAccess root, FileRecoveryReceipt receipt)
    {
        Validate(receipt); using var handle = root.RecoveryFile(receipt.Id.ToString("N") + ".nxmaint", false);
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
    internal static void Restore(FileRecoveryReceipt receipt, string? store = null, string? ledger = null)
    {
        Validate(receipt); using var backups = OpenStore(store ?? DefaultRoot); var payload = Read(backups, receipt);
        try
        {
            using var root = new CleanerFileAccess(DeepStorage.ResolveRoot(receipt.Group));
            if (root.Identity != receipt.ParentIdentity) { throw new IOException("FileRestoreParentChanged"); }
            using var journal = new MaintenanceJournal(ledger ?? MaintenanceJournal.DefaultRoot, Guid.NewGuid(), RestoreAction, StartupManager.Hash(Evidence(receipt)));
            journal.Append("Authorized", Evidence(receipt)); journal.Append("Started", Evidence(receipt));
            try
            {
                using var handle = root.RecoveryFile(receipt.Name, true); // Atomic CreateNew: never overwrite an existing/recreated name.
                using var file = new FileStream(handle, FileAccess.ReadWrite); file.Write(payload.Content); file.Flush(true); file.Position = 0;
                if (Convert.ToHexString(SHA256.HashData(file)) != receipt.Sha256) { throw new IOException("FileRestoreReadbackFailed"); }
                File.SetLastWriteTimeUtc(handle, DateTime.FromFileTimeUtc(receipt.Written)); file.Flush(true);
                journal.Append("Completed", Evidence(receipt));
            }
            catch { journal.Append("RecoveryRequired", Evidence(receipt)); throw; } // Preserve any partial/new file, never erase or retry it.
        }
        finally { CryptographicOperations.ZeroMemory(payload.Content); }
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
    internal static IReadOnlyList<FileRecoveryReceipt> Pending(string ledger) => Pending(MaintenanceJournal.ReadRecords(ledger, Action), MaintenanceJournal.ReadAction(ledger, RestoreAction));
}

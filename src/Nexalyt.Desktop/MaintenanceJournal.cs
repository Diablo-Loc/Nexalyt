using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Nexalyt.Desktop;

// One append-only, account-protected file per consented operation. No key or arbitrary executable/command is stored.
internal sealed class MaintenanceJournal : IDisposable
{
    internal static string LegacyRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexalyt.Maintenance");
    internal static string RecoveryRoot => LegacyRoot + ".Recovered";
    internal static string DefaultRoot => Directory.Exists(RecoveryRoot) ? RecoveryRoot : LegacyRoot;
    // Explicitly consented new authority. Old files/ACLs are never changed or
    // imported as grants: an unsafe old store may be missing newer revocations.
    internal static void StartFresh(string oldRoot, string newRoot)
    {
        if (Path.GetFullPath(oldRoot).Equals(Path.GetFullPath(newRoot), StringComparison.OrdinalIgnoreCase) ||
            Directory.Exists(newRoot) || File.Exists(newRoot)) { throw new IOException("FreshJournalDestinationExists"); }
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(oldRoot))));
        using var journal = new MaintenanceJournal(newRoot, Guid.NewGuid(), "Khởi tạo nhật ký an toàn", fingerprint);
        journal.Append("Started", "Chủ máy xác nhận bắt đầu nhật ký mới; không sửa hoặc xóa nhật ký cũ.");
        journal.Append("Completed", "Nhật ký mới có quyền riêng theo tài khoản. Dữ liệu cũ giữ nguyên, không nhập quyền thao tác/khôi phục cũ. Các thay đổi mới cần xác nhận mới.");
    }
    private static readonly byte[] Entropy = "Nexalyt.Maintenance.Journal/v1"u8.ToArray();
    internal sealed record Entry(int Version, long Sequence, string Previous, Guid Operation, DateTimeOffset At, long Tick,
        string Action, string State, string Evidence, string Fingerprint);
    private readonly CleanerFileAccess _root;
    private readonly SafeFileHandle _lock;
    private readonly FileStream _file;
    private readonly Guid _operation;
    private readonly string _action;
    private readonly string _fingerprint;
    private readonly string _directory;
    private string _previous = "";
    private long _sequence;
    private bool _failed;
    internal MaintenanceJournal(string directory, Guid operation, string action, string fingerprint, bool administrative = false)
    {
        if (operation == Guid.Empty || action.Length > 80 || fingerprint.Length != 64) { throw new IOException("JournalPlanInvalid"); }
        var parentPath = Path.GetDirectoryName(directory) ?? throw new IOException("JournalParentInvalid");
        using var parent = new CleanerFileAccess(parentPath, journalOnly: true, administrative: administrative);
        if (!Directory.Exists(directory))
        {
            using var identity = WindowsIdentity.GetCurrent();
            var security = new DirectorySecurity(); security.SetAccessRuleProtection(true, false); security.SetOwner(identity.User!);
            foreach (var sid in new[] { identity.User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
            { security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); }
            new DirectoryInfo(directory).Create(security);
        }
        _root = new CleanerFileAccess(directory, journalOnly: true, administrative: administrative);
        try
        {
            _root.ValidatePrivateRoot(); _lock = _root.Lock();
            long bytes = 0; var count = 0;
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                if (++count >= 1000) { throw new IOException("JournalQuotaReached"); }
                var info = new FileInfo(path); if ((info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Offline)) != 0) { throw new IOException("JournalEntryRejected"); }
                bytes = checked(bytes + info.Length); if (bytes > 31 * 1024 * 1024) { throw new IOException("JournalQuotaReached"); }
            }
            var handle = _root.File(operation.ToString("N") + ".nxmaint", create: true);
            try { _file = new FileStream(handle, FileAccess.Write, 4096, false); }
            catch { handle.Dispose(); throw; }
        }
        catch { _lock?.Dispose(); _root.Dispose(); throw; }
        _operation = operation; _action = action; _fingerprint = fingerprint; _directory = Path.GetFullPath(directory);
    }
    internal void Append(string state, string evidence)
    {
        if (_failed || state.Length > 80 || evidence.Length > 3000 || _sequence >= 128 || _file.Length > 1024 * 1024) { throw new IOException("JournalEntryLimit"); }
        var plain = JsonSerializer.SerializeToUtf8Bytes(new Entry(1, _sequence + 1, _previous, _operation, DateTimeOffset.UtcNow,
            System.Diagnostics.Stopwatch.GetTimestamp(), _action, state, evidence, _fingerprint));
        byte[] encrypted;
        try { encrypted = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser); }
        catch { _failed = true; throw; }
        finally { CryptographicOperations.ZeroMemory(plain); }
        var line = Encoding.ASCII.GetBytes(Convert.ToBase64String(encrypted) + "\n");
        try { _file.Write(line); _file.Flush(true); } // Must finish before any effect; never retry an uncertain append.
        catch { _failed = true; throw; }
        _sequence++; _previous = Convert.ToHexString(SHA256.HashData(encrypted));
    }
    internal static IReadOnlyList<MaintenanceHistoryEntry> Read(string directory) => ReadCore(directory, null);
    internal static IReadOnlyList<MaintenanceHistoryEntry> ReadAction(string directory, string action, bool administrative = false) => ReadCore(directory, action, administrative: administrative);
    internal static IReadOnlyList<MaintenanceHistoryEntry> ReadRecords(string directory, string action, bool administrative = false) => ReadCore(directory, action, true, administrative: administrative);
    // Recovery is a complete catalog, not the recent-history display. Retain only
    // receipt-bearing states after verifying each whole chain. Generic checkpoint
    // and authority readers keep their existing, smaller record budgets.
    internal static IReadOnlyList<MaintenanceHistoryEntry> ReadRecoveryRecords(string directory, string action, bool administrative = false) =>
        ReadCore(directory, action, true, administrative: administrative, recoveryRecords: true);
    // Unknown/corrupt history may contain a newer revocation. Never fall back to
    // an older grant. An active operation excludes only its own held writer
    // while its existing journal lock prevents concurrent configuration changes.
    internal static IReadOnlyList<MaintenanceHistoryEntry> ReadAuthorityAction(string directory, string action, MaintenanceJournal? activeJournal = null, bool administrative = false) =>
        ReadCore(directory, action, strictAuthority: true, pendingOperation: activeJournal?.ActiveOperation(directory), administrative: administrative);
    internal void RequireActiveRefresh()
    {
        if (_action != WindowsRefresh.Action || _sequence == 0 || ActiveOperation(DefaultRoot) == Guid.Empty)
        { throw new IOException("RefreshJournalRequired"); }
    }
    private Guid ActiveOperation(string directory)
    {
        if (_failed || !_file.CanWrite || !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)),
            Path.TrimEndingDirectorySeparator(_directory), StringComparison.OrdinalIgnoreCase)) { throw new IOException("AuthorityJournalOwnershipUnverified"); }
        return _operation;
    }
    // An authority must never infer a missing final record from a partially read
    // history. Verify the entire exact held file, or reject the selected receipt.
    internal static IReadOnlyList<MaintenanceHistoryEntry> ReadOperation(string directory, Guid operation, string action, bool administrative = false)
    {
        if (operation == Guid.Empty || action.Length is 0 or > 80) { throw new IOException("JournalOperationRejected"); }
        return ReadCore(directory, action, true, operation, administrative: administrative);
    }
    private static MaintenanceHistoryEntry[] ReadCore(string directory, string? action, bool records = false, Guid? selectedOperation = null, bool strictAuthority = false, Guid? pendingOperation = null, bool administrative = false, bool recoveryRecords = false)
    {
        if (!Directory.Exists(directory)) { if (selectedOperation.HasValue) { throw new IOException("JournalOperationUnavailable"); } return []; }
        using var root = new CleanerFileAccess(directory, journalOnly: true, administrative: administrative); root.ValidatePrivateRoot();
        var rows = new List<MaintenanceHistoryEntry>(); var files = 0; long total = 0;
        var paths = selectedOperation is { } selected ? new[] { Path.Combine(directory, selected.ToString("N") + ".nxmaint") } : Directory.EnumerateFileSystemEntries(directory);
        foreach (var path in paths)
        {
            if (++files > 1000)
            {
                if (strictAuthority || recoveryRecords) { throw new IOException("AuthorityHistoryUnverified"); }
                rows.Add(new(DateTimeOffset.UtcNow, action ?? "Lịch sử bảo trì", "Chỉ đọc một phần", "Đạt giới hạn 1.000 mục; chưa tải toàn bộ hồ sơ.")); break;
            }
            var name = Path.GetFileName(path); if (name == ".lock") { continue; }
            if (name.Length != 40 || !name.EndsWith(".nxmaint", StringComparison.Ordinal) || !Guid.TryParseExact(name[..32], "N", out var operation))
            {
                if (strictAuthority || recoveryRecords) { throw new IOException("AuthorityHistoryUnverified"); }
                rows.Add(new(DateTimeOffset.UtcNow, "Lịch sử bảo trì", "Mục không hợp lệ", "Giữ nguyên mục ngoài định dạng; không tự sửa hoặc xóa.")); continue;
            }
            if (pendingOperation == operation) { continue; }
            Entry? last = null; var incomplete = false; var verified = new List<Entry>();
            try
            {
                using var handle = root.File(name); var facts = CleanerFileAccess.Query(handle);
                if (facts.Directory || facts.Links != 1 || facts.Pending || (facts.Attributes & 0x401604) != 0 || facts.Length is <= 0 or > 1024 * 1024) { throw new IOException("JournalFileRejected"); }
                total = checked(total + facts.Length); if (total > 32 * 1024 * 1024) { throw new IOException("JournalReadQuota"); }
                using var stream = new FileStream(handle, FileAccess.Read); var bytes = new byte[(int)facts.Length]; stream.ReadExactly(bytes);
                var text = Encoding.ASCII.GetString(bytes); incomplete = !text.EndsWith('\n');
                var previous = ""; long sequence = 0;
                foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (line.Length > 16384 || sequence >= 128) { throw new IOException("JournalRecordLimit"); }
                    var encrypted = Convert.FromBase64String(line); var plain = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
                    Entry entry;
                    try { entry = JsonSerializer.Deserialize<Entry>(plain) ?? throw new IOException("JournalRecordInvalid"); }
                    finally { CryptographicOperations.ZeroMemory(plain); }
                    if (entry.Previous is null || entry.Fingerprint is null || entry.Action is null || entry.State is null || entry.Evidence is null ||
                        entry.Version != 1 || entry.Operation != operation || entry.Sequence != ++sequence || entry.Previous != previous || entry.Fingerprint.Length != 64 ||
                        entry.Action.Length > 80 || entry.State.Length > 80 || entry.Evidence.Length > 3000 || last is not null && (entry.Fingerprint != last.Fingerprint || entry.Action != last.Action)) { throw new IOException("JournalChainInvalid"); }
                    previous = Convert.ToHexString(SHA256.HashData(encrypted)); last = entry;
                    if (records && entry.Action == action && (!recoveryRecords || entry.State is "Started" or "BackupVerified" or "Completed" or "Partial" or "RecoveryRequired")) { verified.Add(entry); }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or FormatException or ArgumentException)
            {
                if (selectedOperation.HasValue && CleanerFileAccess.IsMissing(error)) { throw new FileNotFoundException("JournalOperationAbsent", name); }
                incomplete = true;
            }
            if (strictAuthority && (last is null || incomplete && last.Action == action)) { throw new IOException("AuthorityHistoryUnverified"); }
            if (records)
            {
                if (recoveryRecords && incomplete) { throw new IOException("RecoveryHistoryUnverified"); }
                if (selectedOperation.HasValue && (incomplete || verified.Count == 0 || last?.Action != action)) { throw new IOException("JournalOperationUnverified"); }
                rows.AddRange(verified.Select(e => new MaintenanceHistoryEntry(e.At, e.Action, e.State, e.Evidence))); continue;
            }
            var final = !incomplete && last?.State is "Completed" or "Partial" or "Cancelled" or "Failed" or "Skipped";
            rows.Add(new(last?.At ?? DateTimeOffset.UtcNow, last?.Action ?? "Bảo trì Windows",
                final ? last!.State : "Cần kiểm tra · chưa xác nhận hoàn tất",
                final ? last!.Evidence : "Nhật ký bị gián đoạn/không xác minh được; tác động có thể đã xảy ra. Không tự chạy lại và không có Undo. " + (last?.Evidence ?? "")));
        }
        if (selectedOperation.HasValue) { return rows.ToArray(); } // Exact receipts retain verified append order, independent of wall-clock changes.
        if (records)
        {
            if (rows.Count > (recoveryRecords ? 32768 : 8192)) { throw new IOException("JournalRecordReadQuota"); }
            return rows.OrderByDescending(row => row.At).ToArray(); // Preserve newest-first consumers without truncating multipart checkpoints.
        }
        return rows.Where(row => action is null || row.Action == action)
            .Select(row => action is null && row.Action == AutoMaintenance.RecommendedAction && row.State == "Completed" ? row with { Evidence = AutoMaintenance.RecommendedDescription(row.Evidence) } : row)
            .Select(row => action is null && row.Action == AutoMaintenance.ProfileAction && row.State == "Completed" ? row with { Evidence = AutoMaintenance.ProfileDescription(row.Evidence) } : action is null && row.Action == UninstallCheckpoints.Action && row.State == "Completed" ? row with { Evidence = UninstallCheckpoints.Summary(row.Evidence) } : row).Select(row => action is null && row.Action == MaintenanceFollowups.Action && row.State == "Completed" ? MaintenanceFollowups.HistoryRow(row) : row).OrderByDescending(r => r.At).Take(action is null ? 100 : 1000).ToArray();
    }
    public void Dispose() { _file.Dispose(); _lock.Dispose(); _root.Dispose(); }
}

using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Nexalyt.Desktop;

internal sealed record RecycleSnapshot(string Drive, long Items, long Bytes, DateTimeOffset At);
// Shell owns its account-specific Recycle Bin. No enumeration/deletion of $Recycle.Bin paths.
internal static class RecycleBinAccess
{
    internal static void ValidateDrive(string drive)
    {
        if (string.IsNullOrEmpty(drive) || drive.Length != 3 || !char.IsAsciiLetter(drive[0]) || drive[1..] != ":\\") { throw new IOException("Chỉ nhận gốc ổ cục bộ cố định."); }
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.IsSystem || identity.IsAnonymous || identity.ImpersonationLevel != TokenImpersonationLevel.None || new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("NormalAccountRequired"); }
        var info = new DriveInfo(drive); if (!info.IsReady || info.DriveType != DriveType.Fixed) { throw new IOException("Ổ không được hỗ trợ hoặc chưa sẵn sàng."); }
    }
    internal static RecycleSnapshot Query(string drive)
    {
        ValidateDrive(drive); var info = new QueryInfo { Size = (uint)Marshal.SizeOf<QueryInfo>() };
        var code = SHQueryRecycleBinW(drive, ref info);
        if (code != 0 || info.Bytes < 0 || info.Items < 0 || info.Items == 0 && info.Bytes != 0) { throw new IOException($"Windows không trả được số đo Recycle Bin (0x{code:X8})."); }
        return new(drive, info.Items, info.Bytes, DateTimeOffset.UtcNow);
    }
    internal static Task<MaintenanceHistoryEntry> EmptyAsync(RecycleSnapshot selected, nint owner, CancellationToken token)
    {
        var completion = new TaskCompletionSource<MaintenanceHistoryEntry>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.SetResult(Empty(selected, owner, token)); }
            catch (Exception error) { completion.SetException(error); }
        })
        { IsBackground = true, Name = "Nexalyt.RecycleBin" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return completion.Task;
    }
    private static MaintenanceHistoryEntry Empty(RecycleSnapshot selected, nint owner, CancellationToken token) =>
        EmptyCore(selected, owner, MaintenanceJournal.DefaultRoot, Query, (window, drive) => SHEmptyRecycleBinW(window, drive, 0), token);
    // Production uses the fixed Shell bindings above. Tests inject an isolated simulated bin, never the user's bin.
    internal static MaintenanceHistoryEntry EmptyCore(RecycleSnapshot selected, nint owner, string journalRoot,
        Func<string, RecycleSnapshot> query, Func<nint, string, int> empty, CancellationToken token = default)
    {
        ValidateDrive(selected.Drive);
        var now = query(selected.Drive);
        ValidateSnapshot(now, selected.Drive);
        var age = DateTimeOffset.UtcNow - selected.At;
        if (age < TimeSpan.Zero || age > TimeSpan.FromMinutes(5) || now.Items != selected.Items || now.Bytes != selected.Bytes || now.Items == 0)
        { throw new IOException("Recycle Bin đã đổi/hết hạn hoặc rỗng. Kiểm tra lại trước khi xác nhận."); }
        var operation = Guid.NewGuid();
        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"Recycle/v1|{operation:N}|{selected}")));
        using var journal = new MaintenanceJournal(journalRoot, operation, "Dọn Recycle Bin " + selected.Drive, fingerprint);
        journal.Append("Authorized", $"Chọn toàn bộ Recycle Bin của tài khoản trên {selected.Drive}; {selected.Items} mục; {selected.Bytes} bytes. Windows còn yêu cầu xác nhận. Không có Undo.");
        if (token.IsCancellationRequested) { journal.Append("Cancelled", "Đã hủy trước khi gọi Windows; chưa yêu cầu xóa."); return new(DateTimeOffset.UtcNow, "Recycle Bin", "Cancelled", "Đã hủy trước tác động."); }
        journal.Append("Started", "Yêu cầu Windows dọn; không tắt hộp thoại xác nhận, tiến trình hoặc âm thanh của Windows.");
        int code; RecycleSnapshot after;
        try
        {
            code = empty(owner, selected.Drive); // Production always retains native confirmation (flags=0).
            after = query(selected.Drive); ValidateSnapshot(after, selected.Drive);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            const string unknown = "Windows đã được gọi nhưng chưa lấy/xác minh được kết quả. Không suy ra thùng rác rỗng hay số byte đã thu hồi; không tự thử lại.";
            journal.Append("RecoveryRequired", unknown); return new(DateTimeOffset.UtcNow, "Recycle Bin " + selected.Drive, "RecoveryRequired", unknown);
        }
        var unchanged = after.Items == selected.Items && after.Bytes == selected.Bytes;
        var cancelled = code is unchecked((int)0x80004004) or unchecked((int)0x800704C7);
        var state = cancelled && unchanged ? "Cancelled" : code == 0 && after.Items == 0 ? "Completed" : code != 0 && unchanged && !cancelled ? "Failed" : "Partial";
        var evidence = $"Windows 0x{code:X8}; Recycle Bin {selected.Drive}: {selected.Items} → {after.Items} mục, {MaintenanceInspection.Size(selected.Bytes)} → {MaintenanceInspection.Size(after.Bytes)}. " +
            "Đây là số đo Recycle Bin trước/sau, không phải số byte toàn ổ chắc chắn thu hồi; có thể có thay đổi đồng thời. Không có Undo.";
        journal.Append(state, evidence); return new(DateTimeOffset.UtcNow, "Recycle Bin " + selected.Drive, state, evidence);
    }
    private static void ValidateSnapshot(RecycleSnapshot snapshot, string drive)
    {
        if (!string.Equals(snapshot.Drive, drive, StringComparison.OrdinalIgnoreCase) || snapshot.Items < 0 || snapshot.Bytes < 0 || snapshot.Items == 0 && snapshot.Bytes != 0)
        { throw new IOException("Recycle Bin snapshot không hợp lệ hoặc không khớp ổ đã chọn."); }
    }
    [StructLayout(LayoutKind.Sequential)] internal struct QueryInfo { internal uint Size; internal long Bytes; internal long Items; }
    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SHQueryRecycleBinW(string root, ref QueryInfo info);
    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SHEmptyRecycleBinW(nint window, string root, uint flags);
}

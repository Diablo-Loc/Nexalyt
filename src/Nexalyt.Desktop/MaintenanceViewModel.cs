using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.CompilerServices;

namespace Nexalyt.Desktop;

internal sealed record MaintenanceHistoryEntry(DateTimeOffset At, string Action, string State, string Evidence)
{
    public string Time => At.ToLocalTime().ToString("dd/MM HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture);
}
internal sealed partial class MaintenanceViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private bool _busy;
    internal bool IsWorking => _busy;
    private bool _selectionConsumed;
    private bool _journalAvailable = true;
    private bool _adminRefreshJournal;
    internal bool RefreshJournalAvailable => _journalAvailable || _adminRefreshJournal;
    private Task? _active;
    private readonly List<MaintenanceHistoryEntry> _transient = [];
    private CancellationTokenSource? _scan;
    private (string Volume, long Before)? _pendingStorage;
    internal MaintenanceSnapshot? Snapshot { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<MaintenanceHistoryEntry> History { get; } = [];
    public IReadOnlyList<MaintenanceFile> Files => Snapshot?.Largest ?? [];
    public IReadOnlyList<MaintenanceFile> TempFiles => Files.Where(f => !IsShader(f)).ToArray();
    public IReadOnlyList<MaintenanceFile> ShaderFiles => Files.Where(IsShader).ToArray();
    public string TempSelection => SelectionSummary(false);
    public string ShaderSelection => SelectionSummary(true);
    private string SelectionSummary(bool shader)
    {
        var selected = PreviewSelection(shader);
        return selected.Length == 0 ? "Chưa chọn tệp" : $"Đã chọn {selected.Length} tệp · {MaintenanceInspection.Size(selected.Sum(f => f.Bytes))}";
    }
    public string TempEmptyState => Snapshot is null ? "Bấm Quét tệp để bắt đầu." : "Không có tệp Temp trong mẫu đã đọc.";
    public string ShaderEmptyState => Snapshot?.Groups.Any(g => g.Group.StartsWith("NVIDIA ", StringComparison.Ordinal)) == true
        ? "Không có tệp cache trong mẫu đã đọc." : "Bật kiểm kê cache, rồi bấm Quét tệp.";
    public bool IncludeNvidia { get; set; }
    public bool CanScan => !_busy && !_lifetime.IsCancellationRequested;
    public bool CanPreview => CanScan && _journalAvailable && !_selectionConsumed && Snapshot is not null;
    public bool CanCleanTempSelected => CanPreview && PreviewSelection(false).Length is > 0 and <= SafeCleaner.MaximumSelected;
    public bool CanCleanShaderSelected => CanPreview && PreviewSelection(true).Length is > 0 and <= SafeCleaner.MaximumSelected;
    private static bool IsShader(MaintenanceFile file) => file.Group.StartsWith("NVIDIA ", StringComparison.Ordinal);
    internal MaintenanceFile[] PreviewSelection(bool shader) =>
        Files.Where(f => f.Selected && f.CanSelect && IsShader(f) == shader).ToArray();
    public bool HasCleanupResult { get; private set; }
    public string CleanerSelection => Files.Any(f => f.Selected)
        ? $"Đã chọn {Files.Count(f => f.Selected)} tệp · {MaintenanceInspection.Size(Files.Where(f => f.Selected).Sum(f => f.Bytes))}"
        : "Chưa chọn tệp";
    public string CleanupAvailability => _journalAvailable ? (PreviewSelection(false).Length > SafeCleaner.MaximumSelected || PreviewSelection(true).Length > SafeCleaner.MaximumSelected ? "Tối đa 40 tệp mỗi nhóm." : "") : "Dọn tệp đang khóa: chưa xác minh được nhật ký. Xem Lịch sử & Phiên ghi.";
    internal void AcceptCleanupSnapshot(MaintenanceSnapshot snapshot)
    {
        foreach (var file in Files) { file.PropertyChanged -= CleanupSelectionChanged; }
        Snapshot = snapshot; _selectionConsumed = false;
        foreach (var file in Files) { file.PropertyChanged += CleanupSelectionChanged; }
        Notify(); NotifyCleanupSelection();
    }
    private void CleanupSelectionChanged(object? sender, PropertyChangedEventArgs args) => NotifyCleanupSelection();
    private void NotifyCleanupSelection()
    { Changed(nameof(CleanerSelection)); Changed(nameof(TempSelection)); Changed(nameof(ShaderSelection)); Changed(nameof(CanCleanTempSelected)); Changed(nameof(CanCleanShaderSelected)); Changed(nameof(CleanupAvailability)); }
    public IReadOnlyList<string> RecycleDrives { get; private set; } = [];
    private string _recycleDrive = Path.GetPathRoot(Environment.SystemDirectory)!;
    public string RecycleDrive { get => _recycleDrive; set { if (value == _recycleDrive) { return; } if (!CanScan || !RecycleDrives.Contains(value)) { return; } _recycleDrive = value; Recycle = null; InvalidateRecycleScope(); Changed(nameof(RecycleDrive)); Changed(nameof(RecycleStatus)); Changed(nameof(CanEmptyRecycle)); Changed(nameof(CanManage)); Changed(nameof(CanChangeStartup)); Changed(nameof(CanRestoreStartup)); Changed(nameof(CanAutoStart)); } }
    internal RecycleSnapshot? Recycle { get; private set; }
    public string RecycleStatus => Recycle is { } s ? $"{s.Drive} · {s.Items:N0} mục · {MaintenanceInspection.Size(s.Bytes)} · {s.At.ToLocalTime():HH:mm:ss}" : "Chưa kiểm tra Recycle Bin của ổ đã chọn.";
    public bool CanEmptyRecycle => CanScan && _journalAvailable && Recycle is { Items: > 0 };
    public bool CanCancel => _busy && _scan is { IsCancellationRequested: false } && (!RepairActive || CleanupQueueActive || AutoRunning || WindowsRefreshRunning);
    internal void CancelScan() { if (!RepairActive || CleanupQueueActive || AutoRunning || WindowsRefreshRunning) { _scan?.Cancel(); Changed(nameof(ActiveMaintenanceSummary)); Changed(nameof(CanCancel)); Changed(nameof(CanAutoCancel)); Changed(nameof(CanProfileCancel)); } }
    public string ActiveMaintenanceSummary => _scan?.IsCancellationRequested == true ? "Đã yêu cầu dừng · chờ bước hiện tại kết thúc." : WindowsRefreshRunning ? "Đang kiểm tra và sửa Windows; chờ công cụ hiện tại kết thúc." : AutoRunning ? AutoStatus : CleanupQueueActive ? Status : RepairActive ? RepairStatus : Status;
    public bool CanOpenStorage => CanScan && Snapshot is not null && DateTimeOffset.UtcNow - Snapshot.At < TimeSpan.FromMinutes(10) && _pendingStorage is null;
    public bool CanVerify => !_busy && _pendingStorage is not null;
    public string Status { get; private set; } = "Quét để xem tệp có thể dọn.";
    public string CleanupDetails { get; private set; } = "Chưa thực hiện dọn trực tiếp. Không có Undo cho xóa vĩnh viễn.";
    public bool HasJournalProblem => !_journalAvailable;
    public bool CanRecoverJournal => CanManage && HasJournalProblem && !Directory.Exists(MaintenanceJournal.RecoveryRoot) && !File.Exists(MaintenanceJournal.RecoveryRoot);
    internal async Task RecoverJournalAsync()
    {
        if (!CanRecoverJournal) { return; }
        SetBusy(true);
        try { _active = Task.Run(() => MaintenanceJournal.StartFresh(MaintenanceJournal.LegacyRoot, MaintenanceJournal.RecoveryRoot)); await _active; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or CryptographicException)
        { JournalStatus = "Chưa khởi tạo được nhật ký mới. Giữ nguyên dữ liệu cũ và mọi mục tạo dở; không tự thử lại hoặc sửa quyền."; }
        finally { _active = null; SetBusy(false); }
        await LoadHistoryAsync();
    }
    public string AdvancedAvailability => _journalAvailable ? "" : "Chưa xác minh được nhật ký bảo trì. Vẫn có thể quét và kiểm kê; các thao tác thay đổi của Nexalyt đang tạm khóa.";
    public string JournalStatus { get; private set; } = "Thao tác dọn trực tiếp có nhật ký lưu bền, bảo vệ theo tài khoản Windows. Các lần quét/mở công cụ chỉ giữ trong RAM.";
    public string FreeSpace => Snapshot is { } s ? MaintenanceInspection.Size(s.Available) : "—";
    public string Footprint => Snapshot is { } s ? MaintenanceInspection.Size(s.Groups.Sum(g => g.Bytes)) : "—";
    public string Older => Snapshot is { } s ? MaintenanceInspection.Size(s.Groups.Sum(g => g.OlderBytes)) : "—";
    public string Coverage => Snapshot is { } s ? $"{s.At.ToLocalTime():HH:mm:ss} · {s.Groups.Sum(g => g.Files):N0} tệp quan sát · " + (s.Partial ? "Kết quả một phần" : "Trong giới hạn kiểm kê") : "Chưa kiểm tra";
    public string SourceDetails => Snapshot is { } s ? string.Join("\n", s.Groups.Select(g => $"{g.Group}: {g.Files:N0} tệp · {MaintenanceInspection.Size(g.Bytes)} · bỏ qua {g.Skipped:N0}. {g.State}")) : "Không đọc nội dung tệp; không quét Downloads, game hoặc toàn bộ ổ đĩa.";
    public string Recommendation => Snapshot is not { } s ? "Kiểm tra trước để xem có cần bảo trì dung lượng hay không." :
        s.Available < s.Capacity * .1 ? "Ổ Windows còn dưới 10% dung lượng khả dụng. Ưu tiên xem Temporary files trong Windows; giữ tệp cá nhân chưa xác định." :
        s.Groups.Any(g => g.OlderBytes > 0) ? "Có tệp tạm cũ trong phạm vi đã đọc. Có thể xem xét trong Windows, nhưng tuổi tệp không chứng minh có thể xóa an toàn." :
        "Chưa thấy lý do cần dọn từ các mục đã kiểm tra. Không cần dọn chỉ để kỳ vọng FPS hoặc tốc độ tăng.";
    internal async Task ScanAsync(bool expandedTemp = false)
    {
        if (_busy || _lifetime.IsCancellationRequested) { return; }
        using var scan = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = scan;
        SetBusy(true); Status = expandedTemp ? "Đang đọc Temp mở rộng bằng Deep Storage · tối đa 5.000 mục/12 giây · không xóa tệp." : "Đang kiểm kê metadata · tối đa 5.000 mục/nguồn, 4 tầng · không xóa tệp."; Changed(nameof(Status));
        try
        {
            var work = expandedTemp ? MaintenanceInspection.ScanExpandedTempAsync(scan.Token) : MaintenanceInspection.ScanAsync(IncludeNvidia, scan.Token); _active = work;
            var result = await work;
            if (scan.IsCancellationRequested) { Status = "Đã dừng kiểm tra; không thay đổi tệp."; return; }
            AcceptCleanupSnapshot(result); Status = "Đã quét. Chọn tệp để xem trước.";
            Add("Kiểm tra dung lượng / Temp", result.Partial ? "Đọc một phần" : "Đã kiểm kê", $"{result.Groups.Sum(g => g.Files)} tệp; {MaintenanceInspection.Size(result.Groups.Sum(g => g.Bytes))} quan sát. Không có tệp bị xóa.");
        }
        catch (OperationCanceledException) { Status = "Đã dừng kiểm tra; không có tác vụ xóa hay sửa nào chạy."; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { Status = "Chưa kiểm tra được nguồn. Không nâng quyền hoặc thay đổi Windows."; Add("Kiểm tra", "Không hoàn tất", Status); }
        finally { _active = null; _scan = null; SetBusy(false); Notify(); }
    }
    internal void SelectEligible()
    {
        if (!CanPreview) { return; }
        var largestTemp = Files.Where(f => f.CanSelect && !IsShader(f))
            .OrderByDescending(f => f.Bytes).Take(SafeCleaner.MaximumSelected).ToArray();
        var proposed = new HashSet<MaintenanceFile>(largestTemp, ReferenceEqualityComparer.Instance);
        foreach (var file in Files)
        {
            if (!IsShader(file)) { file.Selected = proposed.Contains(file); }
        }
    }
    internal async Task<CleanerPlan?> PreviewAsync(bool shader)
    {
        if (!CanPreview) { return null; }
        var selected = PreviewSelection(shader);
        if (selected.Length is 0 or > SafeCleaner.MaximumSelected) { return null; }
        SetBusy(true);
        try { var work = Task.Run(() => SafeCleaner.Preview(selected, shader)); _active = work; return await work; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { Status = "Không lập được bản xem trước. Kiểm tra lại phạm vi; không có tệp nào bị xóa."; return null; }
        finally { _active = null; SetBusy(false); Notify(); }
    }
    internal async Task ExecuteAsync(CleanerPlan plan)
    {
        if (_busy || _lifetime.IsCancellationRequested || plan.Targets.Count == 0) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop; _selectionConsumed = true;
        SetBusy(true); Status = "Đang dọn đúng mục đã xác nhận · đang dùng/đổi/không an toàn sẽ bỏ qua."; Notify();
        try
        {
            var work = Task.Run(() => SafeCleaner.Execute(plan, MaintenanceJournal.DefaultRoot, stop.Token)); _active = work;
            var result = await work; Status = $"{result.State}: đã xóa {result.Deleted} tệp / {MaintenanceInspection.Size(result.LogicalBytes)}; bỏ qua {result.Skipped}, lỗi/chưa xác minh {result.Failed}. Xem kết quả bên dưới.";
            CleanupDetails = result.Summary + "\n\n" + result.Details; CleanupResultSummary = result.Summary; Changed(nameof(CleanupResultSummary)); HasCleanupResult = true; Changed(nameof(HasCleanupResult));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException)
        { Status = "Dọn không hoàn tất hoặc nhật ký chưa xác minh. Đã dừng, không tự nâng quyền/thử lại. Kiểm tra Lịch sử trước khi dọn tiếp."; CleanupDetails = Status; CleanupResultSummary = Status; Changed(nameof(CleanupResultSummary)); HasCleanupResult = true; Changed(nameof(HasCleanupResult)); }
        finally { _active = null; _scan = null; SetBusy(false); Notify(); }
        await LoadHistoryAsync();
    }
    internal async Task LoadHistoryAsync()
    {
        _adminRefreshJournal = false;
        try
        {
            if (RecycleDrives.Count == 0)
            { RecycleDrives = await Task.Run(() => DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed).Take(26).Select(d => d.Name).ToArray()); Changed(nameof(RecycleDrives)); }
            var entries = await Task.Run(() => MaintenanceJournal.Read(MaintenanceJournal.DefaultRoot));
            _journalAvailable = true; History.Clear(); foreach (var row in entries.Concat(_transient).OrderByDescending(r => r.At).Take(100)) { History.Add(row); }
            await RefreshStartupRecoveryAsync();
            JournalStatus = "Nhật ký dọn trực tiếp lưu bền và bảo vệ theo tài khoản Windows; hiển thị tối đa 100 thao tác gần nhất. Không có Undo cho xóa vĩnh viễn.";
            if (MaintenanceJournal.DefaultRoot == MaintenanceJournal.RecoveryRoot)
            { JournalStatus += " Đang dùng nhật ký mới. Dữ liệu cũ giữ nguyên riêng; không tự dùng bản ghi cũ để khôi phục hay cấp quyền thay đổi."; }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        { _journalAvailable = false; JournalStatus = "Nhật ký không đọc/xác minh được hoặc quyền ghi chưa an toàn. Đã khóa dọn trực tiếp; không tự sửa quyền. Vẫn có thể quét và dùng công cụ Windows."; }
        // Only the Windows refresh workflow supports an elevated interactive UI.
        // Keep standard-account cleanup and startup guards independent.
        if (!_journalAvailable)
        {
            try
            {
                _adminRefreshJournal = await Task.Run(() =>
                {
                    if (!WindowsRepair.ElevatedUi()) { return false; }
                    _ = WindowsRefresh.ReadLatest();
                    return true;
                });
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { _adminRefreshJournal = false; }
        }
        await RefreshUninstallRegistryBackupsAsync();
        Changed(nameof(JournalStatus)); Changed(nameof(HasJournalProblem)); Changed(nameof(AdvancedAvailability)); Changed(nameof(CanRecoverJournal));
        Changed(nameof(CanDeepPreview)); UninstallNotify(); ServiceNotify(); TaskNotify(); TuningNotify();
        Changed(nameof(CanPreview)); Changed(nameof(CanEmptyRecycle)); CleanupNotify();
        Changed(nameof(CanChangeStartup)); Changed(nameof(CanRestoreStartup)); Changed(nameof(StartupHint));
        NotifyCleanupSelection();
    }
    internal async Task QueryRecycleAsync()
    {
        if (_busy) { return; }
        SetBusy(true); var drive = RecycleDrive;
        try { var work = Task.Run(() => RecycleBinAccess.Query(drive)); _active = work; Recycle = await work; Status = "Đã đọc Recycle Bin; chưa có mục nào bị xóa."; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        { Recycle = null; Status = "Không đọc được Recycle Bin của ổ đã chọn; không báo số 0 thay cho lỗi."; }
        finally { _active = null; SetBusy(false); Changed(nameof(RecycleStatus)); Changed(nameof(CanEmptyRecycle)); Notify(); }
    }
    internal async Task EmptyRecycleAsync(RecycleSnapshot selected, nint owner)
    {
        if (_busy || _lifetime.IsCancellationRequested || selected != Recycle) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop; SetBusy(true);
        Status = "Đang chờ Windows xác nhận/dọn Recycle Bin. Có thể chọn Hủy trong hộp thoại Windows."; Notify();
        try
        {
            var work = RecycleBinAccess.EmptyAsync(selected, owner, stop.Token); _active = work; var result = await work;
            Status = result.State + ": " + result.Evidence; CleanupDetails = Status; HasCleanupResult = true; Changed(nameof(HasCleanupResult));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException)
        { Status = "Recycle Bin chưa hoàn tất/xác minh; giữ cảnh báo trong Lịch sử, không tự thử lại hoặc nâng quyền."; CleanupDetails = Status; HasCleanupResult = true; Changed(nameof(HasCleanupResult)); }
        finally { _active = null; _scan = null; Recycle = null; SetBusy(false); Changed(nameof(RecycleStatus)); Changed(nameof(CanEmptyRecycle)); Notify(); }
        await LoadHistoryAsync();
    }
    internal async Task StopForCloseAsync()
    {
        _lifetime.Cancel();
        if (_active is { } work)
        {
            try { await work.WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (TimeoutException) when (work.IsCompleted) { /* The tool timed out. The operation already reported its own outcome. */ }
            catch (TimeoutException) { Status = "Đang chờ thao tác tệp kết thúc an toàn; chưa đóng app. Hãy chờ rồi đóng lại."; Notify(); throw new IOException("MaintenanceCleanupPending"); }
            catch (Exception error) when (error is OperationCanceledException or IOException or InvalidDataException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or System.Security.SecurityException) { }
        }
    }
    internal async Task WaitForIdleAsync(CancellationToken token)
    {
        while (_busy)
        {
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void ChangedState(object? sender, PropertyChangedEventArgs args)
            { if (!_busy) { ready.TrySetResult(); } }
            PropertyChanged += ChangedState;
            try { if (_busy) { await ready.Task.WaitAsync(token); } }
            finally { PropertyChanged -= ChangedState; }
        }
        token.ThrowIfCancellationRequested();
    }
    internal void OpenTool(MaintenanceTool tool)
    {
        if (_busy || _lifetime.IsCancellationRequested) { return; }
        try
        {
            if (tool == MaintenanceTool.Storage && !CanOpenStorage) { Status = "Kiểm tra lại trước, hoặc xác minh lượt Windows đang chờ."; Changed(nameof(Status)); return; }
            var before = tool == MaintenanceTool.Storage ? MaintenanceInspection.Space(Snapshot!.Volume).Available : (long?)null;
            WindowsMaintenanceTools.Open(tool);
            if (before is { } bytes) { _pendingStorage = (Snapshot!.Volume, bytes); }
            Status = "Đã gửi yêu cầu mở Windows. Bạn xem và xác nhận tại đó; Nexalyt chưa xác minh có thao tác bảo trì nào hoàn tất.";
            Add(ToolName(tool), "Đã yêu cầu mở", "Chưa xác nhận nội dung Windows đã thực hiện. Không có Undo trong Nexalyt.");
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        { Status = "Không mở được công cụ Windows. Chưa xác nhận có thay đổi nào; không tự nâng quyền hoặc thử lại."; Add(ToolName(tool), "Không mở được", Status); }
        Notify();
    }
    internal static string ToolName(MaintenanceTool tool) => tool switch
    {
        MaintenanceTool.Storage => "Dọn dung lượng trong Windows",
        MaintenanceTool.Applications => "Ứng dụng trong Windows",
        MaintenanceTool.Startup => "Startup trong Windows",
        MaintenanceTool.Troubleshooting => "Khắc phục sự cố Windows",
        MaintenanceTool.Recovery => "Phục hồi Windows",
        _ => "Không hỗ trợ"
    };
    internal void VerifyStorage()
    {
        if (_pendingStorage is not { } pending || _busy) { return; }
        try
        {
            var after = MaintenanceInspection.Space(pending.Volume).Available; var delta = after - pending.Before;
            Status = $"Dung lượng khả dụng: {MaintenanceInspection.Size(pending.Before)} → {MaintenanceInspection.Size(after)} (chênh {(delta > 0 ? "+" : "")}{MaintenanceInspection.Size(delta)}). Đây là biến động toàn ổ; không chứng minh tất cả do dọn dẹp. Nexalyt chưa xác minh các tệp Windows đã xử lý.";
            Add("Đo lại sau công cụ Windows", "Đã đo · tác vụ ngoài chưa xác minh", Status); _pendingStorage = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { Status = "Không đo lại được dung lượng. Giữ lượt đang chờ; không báo bảo trì thành công."; }
        Notify();
    }
    private void Add(string action, string state, string evidence)
    { var row = new MaintenanceHistoryEntry(DateTimeOffset.UtcNow, action, state, evidence); _transient.Insert(0, row); while (_transient.Count > 50) { _transient.RemoveAt(_transient.Count - 1); } History.Insert(0, row); while (History.Count > 100) { History.RemoveAt(History.Count - 1); } }
    private void SetBusy(bool value) { _busy = value; Changed(nameof(CanDeepEditQuery)); Changed(nameof(CanDeepNext)); Changed(nameof(CanDeepPrevious)); Changed(nameof(CanDeepContinue)); Changed(nameof(CanDeepUp)); Changed(nameof(CanRecoverJournal)); NotifyCleanupSelection(); CleanupNotify(); Changed(nameof(CanRunCheck)); Changed(nameof(CanSuggestedRepair)); Changed(nameof(CanScan)); Changed(nameof(CanCancel)); Changed(nameof(CanOpenStorage)); Changed(nameof(CanVerify)); Changed(nameof(CanPreview)); Changed(nameof(CanEmptyRecycle)); Changed(nameof(CanManage)); Changed(nameof(CanChangeStartup)); Changed(nameof(CanRestoreStartup)); Changed(nameof(CanAutoStart)); Changed(nameof(CanDeepStart)); Changed(nameof(CanDeepPreview)); Changed(nameof(CanOpenSelectedApp)); UninstallNotify(); ServiceNotify(); TaskNotify(); TuningNotify(); }
    private void Notify()
    { foreach (var name in new[] { nameof(Files), nameof(TempFiles), nameof(ShaderFiles), nameof(TempEmptyState), nameof(ShaderEmptyState), nameof(Status), nameof(CleanupDetails), nameof(FreeSpace), nameof(Footprint), nameof(Older), nameof(Coverage), nameof(SourceDetails), nameof(Recommendation), nameof(CanOpenStorage), nameof(CanVerify), nameof(CanPreview) }) { Changed(name); } }
    private void Changed([CallerMemberName] string? name = null)
    { PropertyChanged?.Invoke(this, new(name)); if (name is nameof(Status) or nameof(AutoStatus) or nameof(RepairStatus)) { PropertyChanged?.Invoke(this, new(nameof(ActiveMaintenanceSummary))); } }
    public void Dispose() { UiText.Instance.PropertyChanged -= CleanupLanguageChanged; foreach (var file in Files) { file.PropertyChanged -= CleanupSelectionChanged; } _lifetime.Cancel(); if (_active is { IsCompleted: false } active) { _ = active.ContinueWith(_ => { DisposeCleanupCursors(); _deepTraversal?.Dispose(); _deepIndex?.Dispose(); ReleaseUninstallReviewIndexes(all: true); }, TaskScheduler.Default); } else { DisposeCleanupCursors(); _deepTraversal?.Dispose(); _deepIndex?.Dispose(); ReleaseUninstallReviewIndexes(all: true); } _lifetime.Dispose(); }
}

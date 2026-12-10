using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Nexalyt.Desktop;

internal sealed partial class MaintenanceViewModel
{
    private IReadOnlyList<ScheduledItem> _tasks = [];
    private bool _tasksFresh;
    private string? _taskCursor;
    private bool _tasksComplete;
    internal bool TasksFresh => _tasksFresh;
    public bool CanContinueTasks => CanManage && _tasksFresh && !_tasksComplete;
    public string TaskCapability => !_tasksFresh ? "Dữ liệu cũ · tải lại" : ScheduledSelected?.Capability ?? "Chọn tác vụ";
    public LocalAdministrationAdvice TaskAdvice => ScheduledSelected?.Advice ?? LocalAdministrationAdvice.Unknown;
    public string TaskToggleLabel => ScheduledSelected?.ToggleLabel ?? "Chọn tác vụ";
    private IReadOnlyList<TaskReceipt> _taskRecoveries = [];
    private string _taskSearch = "";
    private string _taskFilter = "Tất cả";
    public string TaskFilter { get => _taskFilter; set { if (_taskFilter == value || !AdministrationFilters.Contains(value)) { return; } _taskFilter = value; Changed(); Changed(nameof(ScheduledRows)); if (!_busy && _taskSelected is { } selected && !ScheduledRows.Contains(selected)) { ScheduledSelected = null; } } }
    private ScheduledItem? _taskSelected;
    public string TaskSearch { get => _taskSearch; set { _taskSearch = value; Changed(); Changed(nameof(ScheduledRows)); if (!_busy && _taskSelected is { } selected && !ScheduledRows.Contains(selected)) { ScheduledSelected = null; } } }
    public IReadOnlyList<ScheduledItem> ScheduledRows => _tasks.Where(t => (t.Path + " " + t.Actions).Contains(_taskSearch, StringComparison.OrdinalIgnoreCase) && AdministrationFilterMatches(TaskFilter, t.CanToggle, t.Enabled, t.Definition.Length == 0)).ToArray();
    public ScheduledItem? ScheduledSelected { get => _taskSelected; set { if (_busy || _taskSelected == value) { return; } _taskSelected = value; Changed(); TaskNotify(); } }
    public IReadOnlyList<TaskReceipt> TaskRecoveries => _taskRecoveries;
    private TaskReceipt? _taskRecovery;
    public TaskReceipt? TaskRecovery { get => _taskRecovery; set { _taskRecovery = value; Changed(); Changed(nameof(CanTaskRestore)); } }
    public string ScheduledStatus { get; private set; } = "Đọc tác vụ cục bộ, gồm mục ẩn. Không chạy hoặc xóa tác vụ.";
    public bool CanTaskChange => CanManage && _tasksFresh && _journalAvailable && ScheduledSelected is { CanToggle: true } task && _tasks.Contains(task);
    public bool CanTaskRestore => CanManage && _tasksFresh && _journalAvailable && TaskRecovery is { } recovery && _taskRecoveries.Contains(recovery) && _tasks.Any(row => ScheduledTasks.CanRestore(row, recovery));
    public string ScheduledDetails => (!_tasksFresh ? "Dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi.\n\n" : "") + (ScheduledSelected is not { } t ? "Chọn tác vụ để xem lịch, lệnh và phạm vi được hỗ trợ." : $"{t.Path}\n{(t.Enabled ? "Đang bật" : "Đang tắt")} · trạng thái Windows: {t.State}\nTài khoản: {t.Principal}\nLịch/trigger: {t.TriggerSummary}\nLệnh:\n{t.Actions}\nLần chạy gần nhất: {t.LastRun} · lần tới: {t.NextRun}\nMã kết quả lần trước: {t.LastResult} (không phải đánh giá sức khỏe)\n{t.Note}\nBật có thể cho lịch/trigger đã có chạy sau đó. Tắt không dừng tác vụ đã chạy. Khôi phục chỉ đổi cờ bật/tắt; không hoàn tác công việc tác vụ đã thực hiện.");
    private void TaskNotify() { foreach (var n in new[] { nameof(ScheduledStatus), nameof(ScheduledSelected), nameof(ScheduledDetails), nameof(CanTaskChange), nameof(CanTaskRestore), nameof(TaskRecoveries), nameof(TaskRecovery), nameof(CanContinueTasks), nameof(TaskCapability), nameof(TaskAdvice), nameof(TaskToggleLabel) }) { Changed(n); } }
    internal async Task ReadTasksAsync()
    { if (!CanManage) { return; } await ReadTaskPageCoreAsync((cursor, token) => ScheduledTasks.ReadPage(token, cursor), true); await RefreshTaskHistoryAsync(); }
    internal Task ReadTasksCoreAsync(Func<CancellationToken, IReadOnlyList<ScheduledItem>> read) => ReadTaskPageCoreAsync((_, token) => new(read(token), null, true), true);
    internal async Task ContinueTasksAsync()
    {
        if (!CanContinueTasks) { return; }
        await ReadTaskPageCoreAsync((cursor, token) => ScheduledTasks.ReadPage(token, cursor), false); await RefreshTaskHistoryAsync();
    }
    internal async Task ReadTaskPageCoreAsync(Func<string?, CancellationToken, AdministrationPage<ScheduledItem>> read, bool reset, CancellationToken token = default)
    {
        if (!CanManage) { return; }
        var selected = _taskSelected;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, token); _scan = stop;
        _tasksFresh = false; _taskSelected = null; TaskRecovery = null; SetBusy(true); ScheduledStatus = "Đang đọc Task Scheduler cục bộ…"; TaskNotify();
        try
        {
            var work = Task.Run(() => read(reset ? null : _taskCursor, stop.Token)); _active = work; var page = await work;
            stop.Token.ThrowIfCancellationRequested();
            _tasks = MergeTaskPage(reset ? [] : _tasks, page.Items); _taskCursor = page.Cursor; _tasksComplete = page.Complete; _tasksFresh = true;
            _taskSelected = ScheduledRows.FirstOrDefault(t => t.Path == selected?.Path && t.Definition == selected.Definition);
            Changed(nameof(ScheduledRows)); ScheduledStatus = $"{_tasks.Count(t => t.Definition.Length > 0)} tác vụ · {_tasks.Count(t => t.Definition.Length == 0)} nguồn chưa đọc đủ. " + (page.Complete ? "Đã hết danh sách kiểm kê." : "Còn nguồn chưa đọc · có thể quét tiếp.") + " Không đổi Windows.";
        }
        catch (Exception e) when (e is IOException or COMException or UnauthorizedAccessException or OperationCanceledException or System.Text.Json.JsonException) { ScheduledStatus = AdministrationFailure(e) + "; dữ liệu cũ chỉ để xem; tải lại trước khi thay đổi."; }
        finally { _active = null; _scan = null; SetBusy(false); TaskNotify(); }
    }
    internal static ScheduledItem[] MergeTaskPage(IEnumerable<ScheduledItem> before, IEnumerable<ScheduledItem> page) => before.Concat(page).GroupBy(t => (t.Path.ToUpperInvariant(), t.Definition.Length == 0 ? t.Note : "")).Select(g => g.Last()).OrderBy(t => t.Path, StringComparer.OrdinalIgnoreCase).ToArray();
    private async Task RefreshTaskHistoryAsync()
    {
        await LoadHistoryAsync();
        try { _taskRecoveries = await Task.Run(() => ScheduledTasks.Pending(MaintenanceJournal.DefaultRoot)); TaskRecovery = _taskRecoveries.Count > 0 ? _taskRecoveries[0] : null; }
        catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException) { _taskRecoveries = []; TaskRecovery = null; }
        TaskNotify();
    }
    internal TaskReceipt? PreviewTask() => CanTaskChange && ScheduledSelected is { } t ? new TaskReceipt(1, t.Path, t.Enabled, t.Definition, DateTimeOffset.UtcNow) { RequiresAdministrator = t.RequiresAdministrator } : null;
    internal async Task ChangeTaskAsync(TaskReceipt receipt, bool restore)
    {
        if (!CanManage || !_tasksFresh || !_journalAvailable || restore && (!_taskRecoveries.Contains(receipt) || !_tasks.Any(row => ScheduledTasks.CanRestore(row, receipt))) || !restore && (!CanTaskChange || ScheduledSelected?.Path != receipt.Path)) { return; }
        SetBusy(true); TaskNotify();
        try { var work = receipt.RequiresAdministrator ? ServiceMaintenanceHelper.RunTaskAsync(receipt, restore) : Task.Run(() => ScheduledTasks.Change(receipt, restore)); _active = work; var result = await work; ScheduledStatus = result.State + " · " + result.Evidence; }
        catch (Exception e) when (e is IOException or COMException or UnauthorizedAccessException or CryptographicException or System.Xml.XmlException or System.ComponentModel.Win32Exception or OperationCanceledException) { ScheduledStatus = AdministrationFailure(e) + " Giữ trạng thái gốc/lịch sử; không tự thử lại."; }
        finally { _active = null; SetBusy(false); TaskNotify(); }
        var outcome = ScheduledStatus;
        await ReadTaskAfterOperationCoreAsync(receipt.Path, _ => ScheduledTasks.ReadExact(receipt.Path));
        await RefreshTaskHistoryAsync(); ScheduledStatus = _tasksFresh ? outcome : outcome + "\n" + ScheduledStatus; TaskNotify();
    }
    internal async Task ReadTaskAfterOperationCoreAsync(string path, Func<CancellationToken, ScheduledItem> read)
    {
        if (!CanManage) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        _tasksFresh = false; _taskSelected = null; SetBusy(true); TaskNotify();
        try
        {
            var work = Task.Run(() => read(stop.Token)); _active = work; var item = await work;
            stop.Token.ThrowIfCancellationRequested();
            if (!StringComparer.OrdinalIgnoreCase.Equals(item.Path, path)) { throw new IOException("TaskReadbackIdentityMismatch"); }
            _tasks = MergeTaskPage(_tasks, [item]); _tasksFresh = true;
            _taskSelected = ScheduledRows.FirstOrDefault(t => t.Path == item.Path); Changed(nameof(ScheduledRows));
        }
        catch (Exception e) when (e is IOException or COMException or UnauthorizedAccessException or OperationCanceledException or System.Xml.XmlException or System.Security.SecurityException)
        { ScheduledStatus = "Chưa tải lại được đúng tác vụ sau thao tác; dữ liệu cũ chỉ để xem. Tải lại trước khi tiếp tục. " + AdministrationFailure(e); }
        finally { _active = null; _scan = null; SetBusy(false); TaskNotify(); }
    }
}

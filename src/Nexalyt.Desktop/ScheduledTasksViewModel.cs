using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Nexalyt.Desktop;

internal sealed partial class MaintenanceViewModel
{
    private IReadOnlyList<ScheduledItem> _tasks = [];
    private bool _tasksFresh;
    private IReadOnlyList<TaskReceipt> _taskRecoveries = [];
    private string _taskSearch = "";
    private ScheduledItem? _taskSelected;
    public string TaskSearch { get => _taskSearch; set { _taskSearch = value; Changed(); Changed(nameof(ScheduledRows)); } }
    public IReadOnlyList<ScheduledItem> ScheduledRows => _tasks.Where(t => (t.Path + " " + t.Actions).Contains(_taskSearch, StringComparison.OrdinalIgnoreCase)).ToArray();
    public ScheduledItem? ScheduledSelected { get => _taskSelected; set { if (_busy || _taskSelected == value) { return; } _taskSelected = value; Changed(); TaskNotify(); } }
    public IReadOnlyList<TaskReceipt> TaskRecoveries => _taskRecoveries;
    private TaskReceipt? _taskRecovery;
    public TaskReceipt? TaskRecovery { get => _taskRecovery; set { _taskRecovery = value; Changed(); Changed(nameof(CanTaskRestore)); } }
    public string ScheduledStatus { get; private set; } = "Đọc tác vụ cục bộ, gồm mục ẩn. Không chạy hoặc xóa tác vụ.";
    public bool CanTaskChange => CanManage && _tasksFresh && _journalAvailable && ScheduledSelected is { CanToggle: true } task && _tasks.Contains(task);
    public bool CanTaskRestore => CanManage && _tasksFresh && _journalAvailable && TaskRecovery is { } recovery && _taskRecoveries.Contains(recovery) && _tasks.Any(row => row.Path == recovery.Path && row.CanToggle && row.Definition == recovery.Definition);
    public string ScheduledDetails => (!_tasksFresh ? "Dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi.\n\n" : "") + (ScheduledSelected is not { } t ? "Chọn tác vụ để xem lịch, lệnh và phạm vi được hỗ trợ." : $"{t.Path}\n{(t.Enabled ? "Đang bật" : "Đang tắt")} · trạng thái Windows: {t.State}\nTài khoản: {t.Principal}\nLịch/trigger: {t.TriggerSummary}\nLệnh:\n{t.Actions}\nLần chạy gần nhất: {t.LastRun} · lần tới: {t.NextRun}\nMã kết quả lần trước: {t.LastResult} (không phải đánh giá sức khỏe)\n{t.Note}\nBật có thể cho lịch/trigger đã có chạy sau đó. Tắt không dừng tác vụ đã chạy. Khôi phục chỉ đổi cờ bật/tắt; không hoàn tác công việc tác vụ đã thực hiện.");
    private void TaskNotify() { foreach (var n in new[] { nameof(ScheduledStatus), nameof(ScheduledSelected), nameof(ScheduledDetails), nameof(CanTaskChange), nameof(CanTaskRestore), nameof(TaskRecoveries), nameof(TaskRecovery) }) { Changed(n); } }
    internal async Task ReadTasksAsync()
    { if (!CanManage) { return; } await ReadTasksCoreAsync(ScheduledTasks.Read); await RefreshTaskHistoryAsync(); }
    internal async Task ReadTasksCoreAsync(Func<CancellationToken, IReadOnlyList<ScheduledItem>> read)
    {
        if (!CanManage) { return; }
        _tasksFresh = false; _taskSelected = null; TaskRecovery = null; SetBusy(true); ScheduledStatus = "Đang đọc Task Scheduler cục bộ…"; TaskNotify();
        try { var work = Task.Run(() => read(_lifetime.Token)); _active = work; _tasks = (await work).ToArray(); _tasksFresh = true; _taskSelected = null; Changed(nameof(ScheduledRows)); ScheduledStatus = $"{_tasks.Count(t => t.Definition.Length > 0)} tác vụ có định nghĩa · {_tasks.Count(t => t.Definition.Length == 0)} nguồn thiếu/không hỗ trợ. Không có thay đổi."; }
        catch (Exception e) when (e is IOException or COMException or UnauthorizedAccessException or OperationCanceledException) { ScheduledStatus = "Nguồn chưa đọc được; dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi."; }
        finally { _active = null; SetBusy(false); TaskNotify(); }
    }
    private async Task RefreshTaskHistoryAsync()
    {
        await LoadHistoryAsync();
        try { _taskRecoveries = await Task.Run(() => ScheduledTasks.Pending(MaintenanceJournal.DefaultRoot)); TaskRecovery = _taskRecoveries.Count > 0 ? _taskRecoveries[0] : null; }
        catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException) { _taskRecoveries = []; TaskRecovery = null; }
        TaskNotify();
    }
    internal TaskReceipt? PreviewTask() => CanTaskChange && ScheduledSelected is { } t ? new(1, t.Path, t.Enabled, t.Definition, DateTimeOffset.UtcNow) : null;
    internal async Task ChangeTaskAsync(TaskReceipt receipt, bool restore)
    {
        if (!CanManage || !_tasksFresh || !_journalAvailable || restore && (!_taskRecoveries.Contains(receipt) || !_tasks.Any(row => row.Path == receipt.Path && row.CanToggle && row.Definition == receipt.Definition)) || !restore && (!CanTaskChange || ScheduledSelected?.Path != receipt.Path)) { return; }
        SetBusy(true); TaskNotify();
        try { var work = Task.Run(() => ScheduledTasks.Change(receipt, restore)); _active = work; var result = await work; ScheduledStatus = result.State + " · " + result.Evidence; }
        catch (Exception e) when (e is IOException or COMException or UnauthorizedAccessException or CryptographicException or System.Xml.XmlException) { ScheduledStatus = "Chưa hoàn tất/xác minh; giữ trạng thái gốc và Lịch sử. Không ghi đè, không nâng quyền tự động và không chạy lại."; }
        finally { _active = null; SetBusy(false); TaskNotify(); }
        var outcome = ScheduledStatus; await ReadTasksAsync(); ScheduledStatus = _tasksFresh ? outcome : outcome + "\n" + ScheduledStatus; TaskNotify();
    }
}

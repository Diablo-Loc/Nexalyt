using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nexalyt.Desktop;

internal sealed partial class MaintenanceViewModel
{
    private long _autoGeneration;
    private AutoScope _autoScope = AutoScope.Default;
    private bool _autoScopeLoaded, _autoScopeValid, _autoDirty, _autoAllowTemp;
    public bool AutoAllowTemp
    {
        get => _autoAllowTemp;
        set { if (_busy) { return; } _autoAllowTemp = value; _autoDirty = value != _autoScope.AllowTemp; Changed(); Changed(nameof(CanAutoStart)); Changed(nameof(AutoProfileSummary)); }
    }
    private bool _autoConfigExpanded = true;
    public bool AutoConfigExpanded { get => _autoConfigExpanded; set { _autoConfigExpanded = value; Changed(); } }
    public bool AutoRunning { get; private set; }
    public bool CanAutoStart => CanManage && _autoScopeLoaded && _autoScopeValid && !_autoDirty;
    public bool CanAutoCancel => AutoRunning && _scan is { IsCancellationRequested: false };
    public string AutoProfileSummary => _autoDirty ? "Cấu hình đã đổi · lưu phạm vi trước khi bắt đầu" : !_autoScopeValid ? "Chưa xác minh được cấu hình tự động" : _autoScope.AllowTemp ? "Đã cho phép dọn Temp trong phạm vi đã lưu" : "Chỉ kiểm tra · chưa cấp quyền xóa tự động";
    public string AutoStatus { get; private set; } = "Sẵn sàng kiểm tra. Không tự thay đổi Windows.";
    public string AutoReport { get; private set; } = "Chưa chạy lượt làm mới nào trong lần mở này.";
    public string AutoDetails { get; private set; } = "Kết quả chi tiết sẽ xuất hiện sau khi chạy.";
    public ObservableCollection<AutoStep> AutoSteps { get; } =
    [new(0, "Kiểm tra", "Chờ", "Đọc metadata trong phạm vi hỗ trợ"), new(1, "Chọn tác vụ", "Chờ", "Chỉ chọn việc cần thiết, đã được phép"),
     new(2, "Dọn Temp", "Chờ", "Giữ nguyên nếu chưa được cấp phép"), new(3, "Kết quả & lịch sử", "Chờ", "Kiểm chứng và lưu kết quả")];
    internal async Task LoadAutoScopeAsync()
    {
        if (_busy || _autoDirty) { return; }
        try
        {
            _autoScope = await Task.Run(() => AutoMaintenance.Load(MaintenanceJournal.DefaultRoot));
            _autoAllowTemp = _autoScope.AllowTemp; _autoScopeValid = true; AutoConfigExpanded = _autoScope.Revision == Guid.Empty;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException)
        { _autoScope = AutoScope.Default; _autoAllowTemp = false; _autoScopeValid = false; AutoStatus = "Chưa đọc/xác minh được cấu hình hoặc lịch sử. Không tự dùng quyền xóa cũ; vẫn có thể kiểm tra chỉ đọc ở Dọn dẹp."; }
        _autoScopeLoaded = true; Changed(nameof(AutoAllowTemp)); Changed(nameof(AutoProfileSummary)); Changed(nameof(CanAutoStart)); Changed(nameof(AutoStatus));
    }
    internal async Task SaveAutoScopeAsync()
    {
        if (!CanManage) { return; } var allowed = AutoAllowTemp; SetBusy(true);
        try
        {
            var work = Task.Run(() => AutoMaintenance.Save(MaintenanceJournal.DefaultRoot, allowed)); _active = work;
            _autoScope = await work; _autoDirty = false; _autoScopeLoaded = true; _autoScopeValid = true;
            AutoStatus = allowed ? "Đã lưu quyền dọn Temp. Lượt sau chỉ cần Bắt đầu làm mới, không hỏi lại từng tệp trong phạm vi này." : "Đã lưu chế độ chỉ kiểm tra. Không tự xóa dữ liệu.";
            AutoConfigExpanded = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException)
        { _autoScopeValid = false; AutoStatus = "Chưa lưu được cấu hình. Không cấp quyền xóa hoặc tự sửa quyền ghi nhật ký."; }
        finally { _active = null; SetBusy(false); Changed(nameof(AutoProfileSummary)); Changed(nameof(AutoStatus)); Changed(nameof(CanAutoStart)); }
        await LoadHistoryAsync();
    }
    internal async Task StartAutoAsync()
    {
        if (!CanAutoStart) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        AutoRunning = true; SetBusy(true); Changed(nameof(CanAutoCancel)); AutoStatus = "Đang kiểm tra và chọn việc phù hợp…"; Changed(nameof(AutoStatus));
        for (var index = 0; index < AutoSteps.Count; index++) { AutoSteps[index] = AutoSteps[index] with { State = "Chờ", Detail = "" }; }
        var generation = ++_autoGeneration;
        var progress = new Progress<AutoStep>(step => { if (!AutoRunning || generation != _autoGeneration) { return; } AutoSteps[step.Index] = step; AutoStatus = step.Title + " · " + step.State; Changed(nameof(AutoStatus)); });
        try
        {
            var work = Task.Run(() => AutoMaintenance.RunAsync(_autoScope, progress, stop.Token)); _active = work; var result = await work;
            AutoStatus = result.State switch { "Completed" => "Hoàn thành trong phạm vi đã kiểm tra", "Skipped" => "Đã kiểm tra · không có việc cần dọn", "Cancelled" => "Đã hủy an toàn", "Partial" => "Hoàn thành một phần · xem kết quả", "Failed" => "Không hoàn tất · dữ liệu được giữ nguyên khi chưa đủ điều kiện", _ => "Cần kiểm tra · kết quả chưa được xác minh đầy đủ" };
            AutoReport = $"Đã xóa {result.Deleted} tệp · {MaintenanceInspection.Size(result.LogicalBytes)} nội dung · {result.Skipped} tệp bỏ qua · {result.Failed} tệp lỗi/chưa rõ. " + result.Summary;
            if (result.Deleted > 0) { _selectionConsumed = true; CleanupDetails = result.Summary; Changed(nameof(CleanupDetails)); }
            AutoDetails = result.Details;
            for (var index = 0; index < result.Steps.Count; index++) { AutoSteps[index] = result.Steps[index]; }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or OperationCanceledException or JsonException or System.Security.SecurityException)
        { AutoStatus = "Chưa hoàn tất/xác minh. Xem lịch sử trước khi chạy lại."; AutoReport = "Không suy ra số tệp hay dung lượng đã dọn khi chưa có kết quả xác minh."; }
        finally { _active = null; _scan = null; AutoRunning = false; SetBusy(false); Changed(nameof(AutoStatus)); Changed(nameof(AutoReport)); Changed(nameof(AutoDetails)); Changed(nameof(CanAutoCancel)); }
        await LoadHistoryAsync();
    }
}

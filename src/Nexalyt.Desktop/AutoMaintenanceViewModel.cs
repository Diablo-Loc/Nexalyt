using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nexalyt.Desktop;

internal sealed partial class MaintenanceViewModel
{
    internal Func<DiagnosticEventBatch?>? ExistingDiagnosticEvents { get; set; }
    internal Func<DiagnosticEventBatch?, IReadOnlyList<DiagnosticFinding>>? AssessMaintenance { get; set; }
    private DiagnosticEventBatch? _maintenanceEvents;
    private bool _followupRead;
    internal async Task CheckFollowupAsync()
    {
        if (_busy || _followupRead || _lifetime.IsCancellationRequested) { return; }
        _followupRead = true; SetBusy(true);
        try
        {
            var load = Task.Run(() => MaintenanceFollowups.Load(MaintenanceJournal.DefaultRoot)); _active = load; var record = await load;
            if (record is null) { return; }
            AutoReport = MaintenanceFollowups.Describe(record); AutoDetails = AutoReport;
            var bootRead = WindowsDiagnosticEvents.ReadBootAsync(_lifetime.Token); _active = bootRead; var boot = await bootRead;
            if (!MaintenanceFollowups.NewBoot(record, boot, DateTimeOffset.UtcNow))
            {
                AutoStatus = boot is null || record.Boot is null ? "Chưa xác minh được mốc restart · chỉ đọc lịch sử, không chạy lại tác vụ" : "Chưa ghi nhận mốc khởi động mới sau lượt bảo trì · không chạy lại tác vụ";
                return;
            }
            if (record.CheckedBoot == boot) { AutoStatus = "Đã đối chiếu sau mốc khởi động này · không chạy lại tác vụ"; return; }
            var space = "Dung lượng hiện tại chưa đọc được.";
            try
            {
                var read = Task.Run(() => MaintenanceInspection.Space(Path.GetPathRoot(Environment.SystemDirectory)!)); _active = read; var value = await read;
                space = "Ổ Windows hiện khả dụng " + MaintenanceInspection.Size(value.Available) + "; không quy chênh lệch cho bảo trì.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
            DiagnosticEventBatch events;
            try { var read = WindowsDiagnosticEvents.ReadAsync(_lifetime.Token); _active = read; events = await read; _maintenanceEvents = events; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException || error is OperationCanceledException && !_lifetime.IsCancellationRequested)
            { events = new([], "Chưa đọc được nhật ký sau khởi động.") { MissingChannel = true }; }
            _lifetime.Token.ThrowIfCancellationRequested();
            // Old crashes stay in History; they are not evidence of recurrence after this boot.
            events = MaintenanceFollowups.SinceBoot(events, boot!.Value, DateTimeOffset.UtcNow);
            var findings = AssessMaintenance?.Invoke(events) ?? DiagnosticsAnalysis.System([], events, DateTimeOffset.UtcNow);
            var first = findings.Count == 0 ? null : findings[0];
            var report = "Windows ghi nhận mốc khởi động mới sau lượt trước. " + space + " " + events.Coverage +
                (first is null ? " Chưa đủ dữ liệu chẩn đoán." : " " + first.Title + ". " + first.FirstStep) +
                " Đây chỉ là đối chiếu chỉ đọc, không chứng minh Windows đã hết lỗi. DISM/SFC chưa tự chạy lại; nếu còn chờ kiểm tra toàn vẹn, vào Sửa chữa Windows chọn kiểm tra và xác nhận UAC riêng.";
            var save = Task.Run(() => MaintenanceFollowups.Save(MaintenanceJournal.DefaultRoot, record with { Phase = "Rechecked", CheckedBoot = boot, Report = report[..Math.Min(report.Length, 1000)] })); _active = save; await save;
            AutoStatus = "Đã đối chiếu chỉ đọc sau khởi động · không tự tiếp tục dọn/sửa"; AutoDetails = AutoReport + "\n" + report; AutoReport = AutoDetails;
        }
        catch (OperationCanceledException) { AutoStatus = "Đã dừng đối chiếu; không tự chạy tác vụ thay đổi."; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException)
        { AutoStatus = "Theo dõi lượt trước chưa xác minh được; xem Lịch sử, không tự chạy lại hoặc sửa nhật ký."; }
        finally { _active = null; SetBusy(false); Changed(nameof(AutoStatus)); Changed(nameof(AutoReport)); Changed(nameof(AutoDetails)); }
    }
    private bool _autoNestedTemp;
    public bool AutoNestedTemp { get => _autoNestedTemp; set { if (_busy || value == _autoNestedTemp) { return; } _autoNestedTemp = value; if (value) { AutoAllowTemp = true; } AutoDraftChanged(); } }
    private long _autoGeneration;
    private AutoScope _autoScope = AutoScope.Default;
    private bool _autoScopeLoaded, _autoScopeValid, _autoDirty, _autoAllowTemp;
    private string _autoProfile = "Chỉ kiểm tra";
    private bool _autoGameMode, _autoPowerEnabled, _autoServicesEnabled;
    private bool _autoCheckWindows, _autoRepairDetected;
    public bool AutoCheckWindows { get => _autoCheckWindows; set { if (_busy || value == _autoCheckWindows) { return; } _autoCheckWindows = value; if (!value) { _autoRepairDetected = false; } AutoDraftChanged(); } }
    public bool AutoRepairDetected { get => _autoRepairDetected; set { if (_busy || value == _autoRepairDetected) { return; } _autoRepairDetected = value; if (value) { _autoCheckWindows = true; if (_autoProfile == "Chỉ kiểm tra") { _autoProfile = "Cân bằng"; } } AutoDraftChanged(); } }
    private PowerPlanRow? _autoPowerPlan;
    private string _autoServicesProfile = "Cân bằng";
    public IReadOnlyList<string> AutoPresets { get; } = AutoMaintenance.Profiles;
    public int AutoPreset
    {
        get => Array.IndexOf(AutoMaintenance.Profiles, _autoProfile);
        set
        {
            if (_busy || value < 0 || value >= AutoPresets.Count || _autoProfile == AutoPresets[value]) { return; }
            _autoProfile = AutoPresets[value];
            if (_autoProfile == "Chỉ kiểm tra") { _autoNestedTemp = false; _autoAllowTemp = false; _autoRepairDetected = false; }
            if (!AutoExpertOptions) { _autoGameMode = false; _autoPowerEnabled = false; _autoServicesEnabled = false; }
            AutoDraftChanged();
        }
    }
    public bool AutoExpertOptions => _autoProfile is "Gaming" or "Expert";
    public bool AutoGameMode { get => _autoGameMode; set { if (!_busy && AutoExpertOptions && _autoGameMode != value) { _autoGameMode = value; AutoDraftChanged(); } } }
    public bool AutoPowerEnabled { get => _autoPowerEnabled; set { if (!_busy && AutoExpertOptions && _autoPowerEnabled != value) { _autoPowerEnabled = value; AutoDraftChanged(); } } }
    public bool AutoServicesEnabled { get => _autoServicesEnabled; set { if (!_busy && AutoExpertOptions && _autoServicesEnabled != value) { _autoServicesEnabled = value; AutoDraftChanged(); } } }
    public PowerPlanRow? AutoPowerPlan { get => _autoPowerPlan; set { if (!_busy && !Equals(_autoPowerPlan, value)) { _autoPowerPlan = value; AutoDraftChanged(); } } }
    public string AutoServicesProfile { get => _autoServicesProfile; set { if (!_busy && ServiceProfilePlans.Known(value) && _autoServicesProfile != value) { _autoServicesProfile = value; AutoDraftChanged(); } } }
    public IReadOnlyList<string> AutoServicesProfiles { get; } = ["Cân bằng", "Gaming"];
    private void AutoDraftChanged()
    {
        _autoDirty = true;
        foreach (var name in new[] { nameof(AutoNestedTemp), nameof(AutoCheckWindows), nameof(AutoRepairDetected), nameof(AutoPreset), nameof(AutoAllowTemp), nameof(AutoExpertOptions), nameof(AutoGameMode), nameof(AutoPowerEnabled), nameof(AutoServicesEnabled), nameof(AutoPowerPlan), nameof(AutoServicesProfile), nameof(AutoProfileSummary), nameof(CanAutoStart) }) { Changed(name); }
    }
    public bool AutoAllowTemp
    {
        get => _autoAllowTemp;
        set { if (_busy || _autoAllowTemp == value) { return; } _autoAllowTemp = value; if (!value) { _autoNestedTemp = false; } if (value && _autoProfile == "Chỉ kiểm tra") { _autoProfile = "Cân bằng"; } AutoDraftChanged(); }
    }
    private bool _autoConfigExpanded = true;
    public bool AutoConfigExpanded { get => _autoConfigExpanded; set { _autoConfigExpanded = value; Changed(); } }
    public bool AutoRunning { get; private set; }
    public bool CanAutoStart => CanManage && _autoScopeLoaded && _autoScopeValid && !_autoDirty;
    public bool CanAutoCancel => AutoRunning && _scan is { IsCancellationRequested: false };
    public string AutoProfileSummary => _autoDirty ? "Cấu hình đã đổi · lưu phạm vi trước khi bắt đầu" : !_autoScopeValid ? "Chưa xác minh được cấu hình tự động" : $"{_autoProfile} · " + (_autoScope.AllowTemp ? "đã cho phép Temp có giới hạn" : "giữ nguyên tệp") + (_autoScope.CheckWindows ? " · kiểm tra Windows" + (_autoScope.RepairDetected ? "/sửa có điều kiện" : " · không sửa") : "") + (_autoScope.GameMode ? " · bật Game Mode khi cần" : "") + (_autoScope.PowerPlan is not null || _autoScope.Services is not null ? " · tác vụ nâng cao cần xác nhận riêng" : "");
    public string AutoStatus { get; private set; } = "Sẵn sàng kiểm tra. Không tự thay đổi Windows.";
    public string AutoReport { get; private set; } = "Chưa chạy lượt làm mới nào trong lần mở này.";
    public string AutoDetails { get; private set; } = "Kết quả chi tiết sẽ xuất hiện sau khi chạy.";
    public string AutoMeasurements { get; private set; } = "Chưa có lượt chạy để đối chiếu trước/sau. Không tự đo FPS hoặc thay Power Plan.";
    public ObservableCollection<AutoStep> AutoSteps { get; } =
    [new(0, "Kiểm tra", "Chờ", "Đọc metadata trong phạm vi hỗ trợ"), new(1, "Chọn tác vụ", "Chờ", "Chỉ chọn việc cần thiết, đã được phép"),
     new(2, "Dọn Temp", "Chờ", "Giữ nguyên nếu chưa được cấp phép"), new(3, "Kết quả & lịch sử", "Chờ", "Kiểm chứng và lưu kết quả")];
    internal async Task LoadAutoScopeAsync()
    {
        if (_busy || _autoDirty) { return; }
        try
        {
            _autoScope = await Task.Run(() => AutoMaintenance.Load(MaintenanceJournal.DefaultRoot));
            _autoNestedTemp = _autoScope.NestedTemp; _autoAllowTemp = _autoScope.AllowTemp; _autoProfile = _autoScope.Profile ?? (_autoScope.AllowTemp ? "Cân bằng" : "Chỉ kiểm tra"); _autoCheckWindows = _autoScope.CheckWindows; _autoRepairDetected = _autoScope.RepairDetected;
            _autoGameMode = _autoScope.GameMode; _autoPowerEnabled = _autoScope.PowerPlan is not null; _autoServicesEnabled = _autoScope.Services is not null; _autoServicesProfile = _autoScope.Services ?? "Cân bằng";
            if (_autoPowerEnabled)
            {
                try { PowerPlans = await Task.Run(PowerPlanTools.List); _autoPowerPlan = PowerPlans.SingleOrDefault(p => p.Id == _autoScope.PowerPlan); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.ComponentModel.Win32Exception)
                { PowerPlans = []; _autoPowerPlan = null; }
                if (_autoPowerPlan is null) { AutoStatus = "Hồ sơ đã đọc; Power Plan đã lưu chưa khả dụng. Sẽ bỏ qua nguồn thiếu, không chọn gói thay thế."; }
                Changed(nameof(PowerPlans));
            }
            _autoScopeValid = true; _autoDirty = false; AutoConfigExpanded = _autoScope.Revision == Guid.Empty;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException or System.ComponentModel.Win32Exception)
        { _autoScope = AutoScope.Default; _autoAllowTemp = false; _autoNestedTemp = false; _autoCheckWindows = false; _autoRepairDetected = false; _autoProfile = "Chỉ kiểm tra"; _autoGameMode = false; _autoPowerEnabled = false; _autoServicesEnabled = false; _autoPowerPlan = null; _autoScopeValid = false; AutoStatus = "Chưa đọc/xác minh được cấu hình hoặc lịch sử. Không tự dùng quyền xóa cũ; vẫn có thể kiểm tra chỉ đọc ở Dọn dẹp."; }
        _autoScopeLoaded = true; foreach (var name in new[] { nameof(AutoNestedTemp), nameof(AutoCheckWindows), nameof(AutoRepairDetected), nameof(AutoAllowTemp), nameof(AutoPreset), nameof(AutoExpertOptions), nameof(AutoGameMode), nameof(AutoPowerEnabled), nameof(AutoServicesEnabled), nameof(AutoPowerPlan), nameof(AutoServicesProfile), nameof(AutoProfileSummary), nameof(CanAutoStart), nameof(AutoStatus) }) { Changed(name); }
    }
    internal async Task SaveAutoScopeAsync()
    {
        if (!CanManage) { return; }
        if (AutoPowerEnabled && AutoPowerPlan is null) { AutoStatus = "Chọn một Power Plan đã đọc trước khi lưu; không tự tạo gói nguồn."; Changed(nameof(AutoStatus)); return; }
        var allowed = AutoAllowTemp; var profile = _autoProfile; var gameMode = AutoGameMode; var power = AutoPowerEnabled ? AutoPowerPlan?.Id : null; var services = AutoServicesEnabled ? AutoServicesProfile : null; SetBusy(true);
        try
        {
            var checkWindows = AutoCheckWindows; var repairDetected = AutoRepairDetected; var nested = AutoNestedTemp;
            var work = Task.Run(() => AutoMaintenance.Save(MaintenanceJournal.DefaultRoot, allowed, profile, gameMode, power, services, checkWindows, repairDetected, nested)); _active = work;
            _autoScope = await work; _autoDirty = false; _autoScopeLoaded = true; _autoScopeValid = true;
            AutoStatus = "Đã lưu đúng phạm vi. Kiểm tra/sửa Windows và tác vụ nâng cao vẫn xem trước, xác nhận mỗi lượt; không tự cấp quyền Bin/cache/Startup.";
            AutoConfigExpanded = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException)
        { _autoScopeValid = false; AutoStatus = "Chưa lưu được cấu hình. Không cấp quyền xóa hoặc tự sửa quyền ghi nhật ký."; }
        finally { _active = null; SetBusy(false); Changed(nameof(AutoProfileSummary)); Changed(nameof(AutoStatus)); Changed(nameof(CanAutoStart)); }
        await LoadHistoryAsync();
    }
    internal async Task<AutoApproval?> PreviewAutoAsync()
    {
        if (!CanAutoStart) { return null; } SetBusy(true);
        try { var work = Task.Run(() => AutoMaintenance.PreviewExtras(_autoScope, MaintenanceJournal.DefaultRoot, _lifetime.Token)); _active = work; return await work; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or OperationCanceledException or System.Security.SecurityException)
        { AutoStatus = "Chưa kiểm tra được hồ sơ; không chạy tác vụ thay đổi."; Changed(nameof(AutoStatus)); return null; }
        finally { _active = null; SetBusy(false); }
    }
    internal async Task StartRecommendedAsync(bool confirmed)
    {
        if (!confirmed || !CanManage) { return; }
        AutoApproval? approval = null; SetBusy(true);
        try
        {
            var work = Task.Run(() => AutoMaintenance.PrepareRecommended(MaintenanceJournal.DefaultRoot, confirmed)); _active = work;
            approval = await work; _autoDirty = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException)
        { AutoStatus = "Chưa lưu/xác minh được phạm vi lượt này; không dọn hoặc sửa Windows. Xem lịch sử trước khi thử lại."; Changed(nameof(AutoStatus)); }
        finally { _active = null; SetBusy(false); }
        if (approval is null) { return; }
        await LoadAutoScopeAsync();
        if (_autoScope != approval.Scope) { AutoStatus = "Phạm vi đã đổi; không chạy lượt chưa khớp xác nhận."; Changed(nameof(AutoStatus)); return; }
        await StartAutoAsync(approval);
    }
    internal async Task StartAutoAsync(AutoApproval? approval = null)
    {
        if (!CanAutoStart) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        AutoRunning = true; SetBusy(true); Changed(nameof(CanAutoCancel)); AutoStatus = "Đang kiểm tra và chọn việc phù hợp…"; AutoMeasurements = "Đang thu số đo trong phạm vi lượt này; chưa có kết quả trước/sau."; Changed(nameof(AutoStatus)); Changed(nameof(AutoMeasurements));
        for (var index = 0; index < AutoSteps.Count; index++) { AutoSteps[index] = AutoSteps[index] with { State = "Chờ", Detail = "" }; }
        var generation = ++_autoGeneration;
        var progress = new Progress<AutoStep>(step => { if (!AutoRunning || generation != _autoGeneration) { return; } AutoSteps[step.Index] = step; AutoStatus = step.Title + " · " + step.State; Changed(nameof(AutoStatus)); });
        try
        {
            AutoStatus = "Đối chiếu số đo và nhật ký bằng Diagnostics · chỉ đọc…"; Changed(nameof(AutoStatus));
            var events = new[] { ExistingDiagnosticEvents?.Invoke(), _maintenanceEvents }.OfType<DiagnosticEventBatch>().OrderByDescending(batch => batch.WindowEndUtc).FirstOrDefault();
            var age = DateTimeOffset.UtcNow - (events?.WindowEndUtc ?? DateTimeOffset.MinValue);
            if (events is null || age < TimeSpan.Zero || age > TimeSpan.FromMinutes(5))
            {
                try { var read = WindowsDiagnosticEvents.ReadAsync(stop.Token); _active = read; events = await read; _maintenanceEvents = events; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException || error is OperationCanceledException && !stop.IsCancellationRequested)
                { events = new([], "Chưa đọc được nhật ký Windows cho lượt này; không coi thiếu nguồn là không có lỗi.") { MissingChannel = true }; }
            }
            stop.Token.ThrowIfCancellationRequested();
            // Capture immutable findings on the UI thread; do not poll sensors or read bound cards on the worker.
            var findings = (AssessMaintenance?.Invoke(events) ?? DiagnosticsAnalysis.System([], events, DateTimeOffset.UtcNow)).ToList();
            findings.Add(new("DIAG-COVERAGE", "Phạm vi bằng chứng", events.Coverage, events.Coverage, "Không coi gần nhau về thời điểm là quan hệ nguyên nhân.", "Mở Diagnostics để xem đủ bằng chứng.", "Thu đúng lúc tái hiện hiện tượng.", "Số đo thiếu/cũ không được dùng để kết luận."));
            var work = Task.Run(() => AutoMaintenance.RunAsync(_autoScope, progress, stop.Token, approval, findings)); _active = work; var result = await work;
            AutoStatus = result.State switch { "Completed" => "Hoàn thành trong phạm vi đã kiểm tra", "Skipped" => "Đã kiểm tra · không có việc cần dọn", "Cancelled" => "Đã hủy an toàn", "Partial" => "Hoàn thành một phần · xem kết quả", "Failed" => "Không hoàn tất · dữ liệu được giữ nguyên khi chưa đủ điều kiện", _ => "Cần kiểm tra · kết quả chưa được xác minh đầy đủ" };
            AutoReport = $"Đã xóa {result.Deleted} tệp · {MaintenanceInspection.Size(result.LogicalBytes)} nội dung · {result.Adjusted} thay đổi cấu hình xác minh · {result.Skipped} tệp bỏ qua · {result.Failed} tệp lỗi/chưa rõ. " + result.Summary + (result.RestartRequired ? " Cần bạn lưu công việc và tự khởi động lại; sau đó kiểm tra lại triệu chứng." : "");
            if (result.Deleted > 0) { _selectionConsumed = true; CleanupDetails = result.Summary; Changed(nameof(CleanupDetails)); }
            AutoDetails = result.Details;
            AutoMeasurements = $"Thời gian {result.ElapsedSeconds:0.##} giây · " + result.Measurements;
            for (var index = 0; index < result.Steps.Count; index++) { AutoSteps[index] = result.Steps[index]; }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or OperationCanceledException or JsonException or System.Security.SecurityException)
        { AutoStatus = "Chưa hoàn tất/xác minh. Xem lịch sử trước khi chạy lại."; AutoReport = "Không suy ra số tệp hay dung lượng đã dọn khi chưa có kết quả xác minh."; AutoMeasurements = "Chưa có kết quả đo xác minh cho lượt này."; }
        finally { _active = null; _scan = null; AutoRunning = false; SetBusy(false); Changed(nameof(AutoStatus)); Changed(nameof(AutoReport)); Changed(nameof(AutoDetails)); Changed(nameof(AutoMeasurements)); Changed(nameof(CanAutoCancel)); }
        await LoadHistoryAsync();
    }
}

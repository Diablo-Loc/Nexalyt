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
                " Đây chỉ là đối chiếu chỉ đọc, không chứng minh Windows đã hết lỗi. DISM/SFC chưa tự chạy lại; nếu còn chờ kiểm tra toàn vẹn, vào Làm mới Windows → Chi tiết → Công cụ, chọn kiểm tra và xác nhận riêng.";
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
    private readonly string[] _presetLabels = ["Chỉ kiểm tra", "Cơ bản · tự chọn tác vụ", "Nâng cao · Gaming", "Nâng cao · Expert"];
    public IReadOnlyList<string> AutoPresetLabels => _presetLabels.Select(UiText.Translate).ToArray();
    public string AutoPresetDescription => AutoExpertOptions
        ? "Mở thêm Game Mode, Power Plan và profile dịch vụ. Bạn chọn từng tác vụ; tên hồ sơ không tự tăng hiệu năng."
        : "Chọn các việc cần làm ở từng bước. Chọn mức tùy chỉnh chưa lưu cấu hình hoặc thay đổi Windows.";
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
        foreach (var name in new[] { nameof(AutoNestedTemp), nameof(AutoCheckWindows), nameof(AutoRepairDetected), nameof(AutoPreset), nameof(AutoAllowTemp), nameof(AutoExpertOptions), nameof(AutoGameMode), nameof(AutoPowerEnabled), nameof(AutoServicesEnabled), nameof(AutoPowerPlan), nameof(AutoServicesProfile), nameof(AutoProfileSummary), nameof(AutoDraftSummary), nameof(AutoPresetDescription), nameof(CanAutoStart) }) { Changed(name); }
    }
    public string AutoDraftSummary => BuildAutoDraftSummary(false);
    internal string BuildAutoDraftSummary(bool display)
    {
        string Text(string value) => display ? UiText.Translate(value) : value;
        string Format(string template, params object[] values) => string.Format(System.Globalization.CultureInfo.CurrentCulture, Text(template), values);
        return string.Join('\n', new[]
        {
            Format("Mức tùy chỉnh: {0}", Text(_presetLabels[Math.Clamp(AutoPreset, 0, _presetLabels.Length - 1)])),
            Text(AutoAllowTemp ? AutoNestedTemp ? "Temp: .tmp/.temp từ 30 ngày, gồm tối đa 4 cấp con; tối đa 40 tệp / 256 MiB." : "Temp: .tmp/.temp từ 30 ngày tại gốc; tối đa 40 tệp / 256 MiB." : "Temp: giữ nguyên."),
            Text(AutoCheckWindows ? AutoRepairDetected ? "Windows: kiểm tra và chỉ sửa khi xác nhận có hỏng; xác nhận riêng mỗi lượt." : "Windows: chỉ kiểm tra, không sửa; xác nhận riêng mỗi lượt." : "Windows: không chạy kiểm tra hoặc sửa."),
            Text(AutoGameMode ? "Game Mode: cho phép bật khi cần." : "Game Mode: giữ nguyên."),
            AutoPowerEnabled ? Format("Power Plan: {0}; xác nhận riêng mỗi lượt.", AutoPowerPlan?.Label ?? Text("Chưa chọn gói nguồn")) : Text("Power Plan: giữ nguyên."),
            AutoServicesEnabled ? Format("Dịch vụ: profile {0}; chỉ các mục đã lưu, xác nhận riêng mỗi lượt.", AutoServicesProfile) : Text("Dịch vụ: giữ nguyên."),
            Text(_autoDirty ? "Bản nháp chưa lưu; chưa cấp quyền thực hiện." : "Phạm vi đã lưu; khi chạy vẫn kiểm tra điều kiện của từng tác vụ.")
        });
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
    private AutoResult? _autoResult;
    internal string BuildAutoReport(bool display)
    {
        string Text(string value) => display ? UiText.Translate(value) : value;
        if (_autoResult is not { } result) { return Text(AutoReport); }
        var report = string.Format(System.Globalization.CultureInfo.CurrentCulture, Text("Đã xóa {0} tệp · {1} nội dung · {2} thay đổi cấu hình xác minh · {3} tệp bỏ qua · {4} tệp lỗi/chưa rõ."),
            result.Deleted, MaintenanceInspection.Size(result.LogicalBytes), result.Adjusted, result.Skipped, result.Failed);
        return report + " " + Text(result.JournalVerified ? "Nhật ký lượt này đã được xác minh." : "Nhật ký lượt này chưa được xác minh; xem chi tiết trước khi chạy lại.") +
            (result.RestartRequired ? " " + Text("Cần bạn lưu công việc và tự khởi động lại; sau đó kiểm tra lại triệu chứng.") : "");
    }
    internal void BeginAutoResult()
    {
        _autoResult = null;
        for (var index = 0; index < AutoSteps.Count; index++) { AutoSteps[index] = AutoSteps[index] with { State = "Chờ", Detail = "" }; }
        AutoReport = "Lượt này chưa có tổng kết xác minh.";
        AutoDetails = "Lượt này chưa trả kết quả xác minh. Nhật ký lượt trước vẫn ở Lịch sử.";
        AutoMeasurements = "Chưa có số đo trước/sau cho lượt này.";
        foreach (var name in new[] { nameof(AutoReport), nameof(AutoDetails), nameof(AutoMeasurements) }) { Changed(name); }
    }
    internal void AcceptAutoResult(AutoResult result)
    {
        _autoResult = result;
        AutoStatus = result.State switch { "Completed" => "Hoàn thành trong phạm vi đã kiểm tra", "Skipped" => "Đã kiểm tra · không có việc cần dọn", "Cancelled" => "Đã hủy an toàn", "Partial" => "Hoàn thành một phần · xem kết quả", "Failed" => "Không hoàn tất · dữ liệu được giữ nguyên khi chưa đủ điều kiện", _ => "Cần kiểm tra · kết quả chưa được xác minh đầy đủ" };
        AutoReport = BuildAutoReport(false) + " " + result.Summary;
        AutoDetails = result.Details;
        AutoMeasurements = $"Thời gian {result.ElapsedSeconds:0.##} giây · " + result.Measurements;
    }
    internal void AutoResultUnavailable()
    {
        _autoResult = null;
        AutoStatus = "Chưa hoàn tất/xác minh. Xem lịch sử trước khi chạy lại.";
        AutoReport = "Không suy ra số tệp hay dung lượng đã dọn khi chưa có kết quả xác minh.";
        AutoDetails = "Lượt này chưa trả tổng kết xác minh. Xem nhật ký từng tác vụ; không dùng chi tiết lượt trước làm kết quả lượt này.";
        AutoMeasurements = "Chưa có kết quả đo xác minh cho lượt này.";
    }
    internal void AutoPreviewCancelled()
    { AutoStatus = "Đã hủy xem trước; chưa chạy tác vụ."; Changed(nameof(AutoStatus)); }
    internal void AutoLanguageChanged()
    {
        foreach (var name in new[] { nameof(AutoPresetLabels), nameof(AutoPreset), nameof(AutoPresetDescription), nameof(AutoDraftSummary), nameof(AutoStatus), nameof(AutoReport), nameof(AutoMeasurements) }) { Changed(name); }
    }
    public ObservableCollection<AutoStep> AutoSteps { get; } =
    [new(0, "Kiểm tra", "Chờ", "Đọc metadata trong phạm vi hỗ trợ"), new(1, "Chọn tác vụ", "Chờ", "Chỉ chọn việc cần thiết, đã được phép"),
     new(2, "Dọn Temp", "Chờ", "Giữ nguyên nếu chưa được cấp phép"), new(3, "Cấu hình hiệu năng", "Chờ", "Chỉ tác vụ đã chọn và được phép"),
     new(4, "Kiểm tra Windows", "Chờ", "Chỉ kiểm tra/sửa trong phạm vi đã duyệt"), new(5, "Kết quả & lịch sử", "Chờ", "Kiểm chứng và lưu kết quả")];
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
        _autoScopeLoaded = true; foreach (var name in new[] { nameof(AutoNestedTemp), nameof(AutoCheckWindows), nameof(AutoRepairDetected), nameof(AutoAllowTemp), nameof(AutoPreset), nameof(AutoPresetDescription), nameof(AutoDraftSummary), nameof(AutoExpertOptions), nameof(AutoGameMode), nameof(AutoPowerEnabled), nameof(AutoServicesEnabled), nameof(AutoPowerPlan), nameof(AutoServicesProfile), nameof(AutoProfileSummary), nameof(CanAutoStart), nameof(AutoStatus) }) { Changed(name); }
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
        finally { _active = null; SetBusy(false); Changed(nameof(AutoProfileSummary)); Changed(nameof(AutoDraftSummary)); Changed(nameof(AutoStatus)); Changed(nameof(CanAutoStart)); }
        await LoadHistoryAsync();
    }
    internal async Task<AutoApproval?> PreviewAutoAsync()
    {
        if (!CanAutoStart) { return null; }
        BeginAutoResult(); AutoStatus = "Đang kiểm tra phạm vi đã lưu; chưa thực hiện tác vụ."; Changed(nameof(AutoStatus)); SetBusy(true);
        try { var work = Task.Run(() => AutoMaintenance.PreviewExtras(_autoScope, MaintenanceJournal.DefaultRoot, _lifetime.Token)); _active = work; return await work; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or OperationCanceledException or System.Security.SecurityException)
        { AutoResultUnavailable(); AutoStatus = "Chưa kiểm tra được hồ sơ; không chạy tác vụ thay đổi."; Changed(nameof(AutoStatus)); return null; }
        finally { _active = null; SetBusy(false); Changed(nameof(AutoReport)); Changed(nameof(AutoDetails)); Changed(nameof(AutoMeasurements)); }
    }
    internal async Task StartRecommendedAsync(bool confirmed)
    {
        if (!confirmed || !CanManage) { return; }
        var approval = await PrepareRecommendedRunAsync(() => Task.Run(() => AutoMaintenance.PrepareRecommended(MaintenanceJournal.DefaultRoot, confirmed)));
        if (approval is not null) { await StartAutoAsync(approval); }
    }
    // The production delegate uses the fixed protected journal. Tests can reject
    // preparation without probing the host profile or changing Windows.
    internal async Task<AutoApproval?> PrepareRecommendedRunAsync(Func<Task<AutoApproval>> prepare)
    {
        if (!CanManage) { return null; }
        BeginAutoResult(); AutoStatus = "Đang chuẩn bị phạm vi đề xuất; chưa thực hiện tác vụ."; Changed(nameof(AutoStatus));
        SetBusy(true);
        try
        {
            var work = prepare(); _active = work; return await work;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException)
        { AutoResultUnavailable(); AutoStatus = "Chưa lưu/xác minh được phạm vi lượt này; không dọn hoặc sửa Windows. Xem lịch sử trước khi thử lại."; Changed(nameof(AutoStatus)); return null; }
        finally { _active = null; SetBusy(false); Changed(nameof(AutoReport)); Changed(nameof(AutoDetails)); Changed(nameof(AutoMeasurements)); }
    }
    internal async Task StartAutoAsync(AutoApproval? approval = null)
    {
        if (approval?.Recommended is not null ? !CanManage : !CanAutoStart) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        BeginAutoResult();
        AutoRunning = true; SetBusy(true); Changed(nameof(CanAutoCancel)); AutoStatus = "Đang kiểm tra và chọn việc phù hợp…"; Changed(nameof(AutoStatus));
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
            var work = Task.Run(() => AutoMaintenance.RunAsync(approval?.Recommended is not null ? approval.Scope : _autoScope, progress, stop.Token, approval, findings)); _active = work; var result = await work;
            AcceptAutoResult(result);
            if (result.Deleted > 0) { _selectionConsumed = true; CleanupDetails = result.Summary; Changed(nameof(CleanupDetails)); }
            for (var index = 0; index < result.Steps.Count; index++) { AutoSteps[index] = result.Steps[index]; }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or OperationCanceledException or JsonException or System.Security.SecurityException)
        { AutoResultUnavailable(); }
        finally { _active = null; _scan = null; AutoRunning = false; SetBusy(false); Changed(nameof(AutoStatus)); Changed(nameof(AutoReport)); Changed(nameof(AutoDetails)); Changed(nameof(AutoMeasurements)); Changed(nameof(CanAutoCancel)); }
        await LoadHistoryAsync();
    }
}

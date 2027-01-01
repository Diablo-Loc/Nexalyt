using System.IO;
using System.Security.Cryptography;

namespace Nexalyt.Desktop;

internal sealed record ServiceModeChoice(string Label, uint Value, bool Delayed = false);
internal sealed partial class MaintenanceViewModel
{
    private ServiceItem[] _services = [];
    private bool _servicesFresh, _autorunsFresh;
    private AutorunItem[] _autoruns = [];
    private string _serviceSearch = "", _autorunSearch = "", _serviceProfile = "Cân bằng";
    private ServiceItem? _serviceSelected;
    private string? _serviceCursor;
    private bool _serviceComplete;
    internal bool ServicesFresh => _servicesFresh;
    public bool CanContinueServices => CanManage && _servicesFresh && !_serviceComplete;
    private string _serviceFilter = "Tất cả";
    public IReadOnlyList<string> AdministrationFilters { get; } = ["Tất cả", "Có thể thao tác", "Đang chạy / bật", "Đã dừng / tắt", "Chưa đọc đủ", "Được bảo vệ"];
    public IReadOnlyList<string> ServiceFilters { get; } = ["Tất cả", "Có thể thao tác", "Đang chạy / bật", "Đã dừng / tắt", "Tạm dừng", "Đang chuyển trạng thái", "Chưa đọc đủ", "Được bảo vệ"];
    public string ServiceFilter { get => _serviceFilter; set { if (_serviceFilter == value || !ServiceFilters.Contains(value)) { return; } _serviceFilter = value; Changed(); Changed(nameof(Services)); if (!_busy && _serviceSelected is { } selected && !Services.Contains(selected)) { ServiceSelected = null; } } }
    private AdministrationNeeds _administrationNeeds = new();
    public bool AutomaticApplicationUpdates { get => _administrationNeeds.AutomaticApplicationUpdates; set { if (AutomaticApplicationUpdates == value) { return; } _administrationNeeds = new(value); Changed(); Changed(nameof(ServiceAdvice)); } }
    public string ServiceCapability => !_servicesFresh ? "Dữ liệu cũ · tải lại" : ServiceSelected?.Capability ?? "Chọn dịch vụ";
    public LocalAdministrationAdvice ServiceAdvice => ServiceSelected is { } item ? ServiceCatalog.Recommend(item, _administrationNeeds) : LocalAdministrationAdvice.Unknown;
    public string ServiceConfigureReason => !CanManage ? "Đang có tác vụ khác." : !_servicesFresh ? "Tải lại dữ liệu trước khi thao tác." : !_journalAvailable ? "Nhật ký chưa sẵn sàng; không ghi thay đổi." : ServiceSelected?.Policy ?? "Chọn dịch vụ";
    private AutorunItem? _autorunSelected;
    public IReadOnlyList<string> ServiceProfiles { get; } = ["Cân bằng", "Gaming", "Expert"];
    public string ServiceProfile { get => _serviceProfile; set { if (_busy || _serviceProfile == value || !ServiceProfiles.Contains(value)) { return; } _serviceProfile = value; _servicePlan = null; _profileDirty = false; ProfileOperation = value == "Gaming" ? "Dừng tạm" : "Kiểu khởi động"; Changed(); ServiceNotify(); } }
    public string ServiceProfileNote => ServiceProfile == "Expert" ? "Expert: thao tác riêng từng dịch vụ sau xem trước và UAC." : ServiceProfile == "Gaming" ? "Gaming: lưu những dịch vụ ứng dụng bạn chọn để dừng tạm hoặc đổi kiểu khởi động. Không tự tắt dịch vụ Windows; không cam kết FPS." : "Cân bằng: lưu cấu hình khởi động do bạn chọn. Mặc định giữ nguyên mọi dịch vụ; khôi phục chỉ các thay đổi Nexalyt đã ghi.";
    public IReadOnlyList<ServiceModeChoice> ServiceModes { get; } = [new("Tự động", 2), new("Tự động (khởi động trễ)", 2, true), new("Thủ công", 3), new("Vô hiệu hóa", 4)];
    private ServiceModeChoice _serviceMode = new("Thủ công", 3);
    public ServiceModeChoice ServiceMode { get => _serviceMode; set { if (_busy || _serviceMode == value) { return; } _serviceMode = value; Changed(); ServiceNotify(); } }
    public string ServiceSearch { get => _serviceSearch; set { _serviceSearch = value; Changed(); Changed(nameof(Services)); if (!_busy && _serviceSelected is { } selected && !Services.Contains(selected)) { ServiceSelected = null; } } }
    public string AutorunSearch { get => _autorunSearch; set { _autorunSearch = value; Changed(); Changed(nameof(Autoruns)); } }
    public IReadOnlyList<ServiceItem> Services => _services.Where(s => (s.Name + " " + s.Display + " " + s.Publisher).Contains(_serviceSearch, StringComparison.OrdinalIgnoreCase) && ServiceFilterMatches(ServiceFilter, s)).ToArray();
    internal static bool ServiceFilterMatches(string filter, ServiceItem item) => filter switch
    {
        "Đang chạy / bật" => item.State == 4 && item.Limit.Length == 0,
        "Đã dừng / tắt" => item.State == 1 && item.Limit.Length == 0,
        "Tạm dừng" => item.State == 7 && item.Limit.Length == 0,
        "Đang chuyển trạng thái" => item.State is 2 or 3 or 5 or 6 && item.Limit.Length == 0,
        _ => AdministrationFilterMatches(filter, item.CanChange, item.State == 4, item.Limit.Length > 0)
    };
    internal static bool AdministrationFilterMatches(string filter, bool supported, bool active, bool unread) => filter switch
    { "Có thể thao tác" => supported, "Đang chạy / bật" => active, "Đã dừng / tắt" => !active && !unread, "Chưa đọc đủ" => unread, "Được bảo vệ" => !supported && !unread, _ => true };
    public IReadOnlyList<AutorunItem> Autoruns => _autoruns.Where(s => (s.Name + " " + s.Source + " " + s.Command).Contains(_autorunSearch, StringComparison.OrdinalIgnoreCase)).ToArray();
    public ServiceItem? ServiceSelected { get => _serviceSelected; set { if (_busy || _serviceSelected == value) { return; } _serviceSelected = value; if (value is not null) { _serviceMode = ServiceModes.FirstOrDefault(mode => mode.Value == value.Start && (value.Start != 2 || mode.Delayed == value.Delayed)) ?? _serviceMode; Changed(nameof(ServiceMode)); } Changed(); ServiceNotify(); } }
    public AutorunItem? AutorunSelected { get => _autorunSelected; set { if (_busy || _autorunSelected == value) { return; } _autorunSelected = value; Changed(); ServiceNotify(); } }
    public string ServiceStatus { get; private set; } = "Chưa kiểm kê. Chỉ đọc khi tải danh sách; không chạy/dừng dịch vụ.";
    public string AutorunStatus { get; private set; } = "Run, RunOnce 32/64-bit và thư mục Startup; Scheduled Tasks có vùng quản lý riêng bên cạnh. Winlogon/driver chỉ quản lý trong Windows.";
    public string ServiceDetails => (!_servicesFresh ? "Dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi.\n\n" : "") + (ServiceSelected is not { } s ? "Chọn một dịch vụ để xem nguồn và tác động." : $"{s.Display} ({s.Name})\n{s.Status} · {s.Mode}\nNhà phát hành (metadata tệp): {s.Publisher}\nTệp/lệnh SCM: {s.Binary}\nTài khoản: {s.Account}\nTrigger: {s.Triggers} · chỉ đọc, giữ nguyên định nghĩa\nCần dịch vụ: {(s.Dependencies.Length == 0 ? "không ghi nhận" : s.Dependencies)}\nDịch vụ phụ thuộc: {(s.Dependents.Length == 0 ? "không ghi nhận" : s.Dependents)}\n{(s.CanChange ? "Có thể đổi kiểu khởi động qua UAC. Vô hiệu hóa có thể làm tính năng ứng dụng không tự hoạt động; không có bằng chứng tăng FPS. Đổi kiểu khởi động áp dụng lần sau. Start/Stop có xác nhận riêng; không dừng dây chuyền. Trigger có thể tự chạy lại sau Stop." : s.Policy)}");
    public string AutorunDetails => (!_autorunsFresh ? "Dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi.\n\n" : "") + (AutorunSelected is not { } s ? "Chọn mục để xem lệnh và phạm vi hỗ trợ." : $"{s.Name}\n{s.Source} · {s.State}\nNhà phát hành: {s.Publisher}\nLệnh/đường dẫn: {s.Command}\n{s.Note}\nKhông chạy lệnh này và không xóa entry/shortcut. Bật/tắt có hiệu lực lần đăng nhập sau.");
    public bool CanServiceChange => CanOperateService && ServiceSelected!.CanConfigure && (ServiceSelected.Start != ServiceMode.Value || ServiceMode.Value == 2 && ServiceSelected.Delayed != ServiceMode.Delayed);
    public bool CanServiceConfigure => CanOperateService && ServiceSelected!.CanConfigure;
    private bool CanOperateService => CanManage && _servicesFresh && _journalAvailable && ServiceSelected is { CanChange: true } service && _services.Contains(service);
    public bool CanServiceStart => CanOperateService && ServiceSelected is { State: 1, Start: not 4 };
    public bool CanServiceStop => CanOperateService && ServiceSelected is { State: 4 } s && (s.Controls & 1) != 0;
    public bool CanServicePause => CanOperateService && ServiceSelected is { State: 4 } s && (s.Controls & 2) != 0;
    public bool CanServiceContinue => CanOperateService && ServiceSelected is { State: 7 } s && (s.Controls & 2) != 0;
    public bool ShowServicePause => ServiceSelected is { CanChange: true, State: 4 } s && (s.Controls & 2) != 0;
    public bool ShowServiceContinue => ServiceSelected is { CanChange: true, State: 7 } s && (s.Controls & 2) != 0;
    public string ServiceConfigurationHint => ServiceConfigureReason.Length > 0 ? ServiceConfigureReason : CanServiceChange ? "Xem trước kiểu khởi động mới; chưa thay đổi Windows." : "Đang giữ kiểu khởi động hiện tại. Chọn kiểu khác để xem trước.";
    public bool CanServiceRestart => CanServiceStop && ServiceSelected!.Start != 4;
    public string ServiceRuntimeReason => ServiceConfigureReason.Length > 0 ? ServiceConfigureReason : ServiceSelected is { State: 7 } ? "Đang tạm dừng: chọn Tiếp tục trước khi dừng hoặc khởi động lại." : ServiceSelected is { Start: 4 } ? "Đã vô hiệu hóa: đổi kiểu khởi động trước khi chạy." : "Chỉ hiện thao tác dịch vụ hỗ trợ. Có xem trước, xác nhận và kiểm tra lại trạng thái.";
    public bool CanAutorunChange => CanManage && _autorunsFresh && _journalAvailable && AutorunSelected is { Supported.CanToggle: true } autorun && _autoruns.Contains(autorun);
    public bool CanAutorunRestore => CanAutorunChange && StartupManager.FindRestore(AutorunSelected!.Supported!, History.ToArray()) is not null;
    private IReadOnlyList<ServiceReceipt> _serviceRecoveries = [];
    public IReadOnlyList<ServiceReceipt> ServiceRecoveries => _serviceRecoveries;
    private ServiceReceipt? _serviceRecovery;
    public ServiceReceipt? ServiceRecovery { get => _serviceRecovery; set { _serviceRecovery = value; Changed(); Changed(nameof(CanServiceRestore)); } }
    public bool CanServiceRestore => CanManage && _servicesFresh && _journalAvailable && ServiceRecovery is { } recovery && _serviceRecoveries.Contains(recovery) && _services.Any(row => ServiceCatalog.CanRestore(row, recovery));
    private void ServiceNotify()
    {
        foreach (var name in new[] { nameof(ServiceStatus), nameof(AutorunStatus), nameof(ServiceSelected), nameof(AutorunSelected), nameof(ServiceDetails), nameof(AutorunDetails), nameof(ServiceProfileNote), nameof(CanServiceChange), nameof(CanServiceStart), nameof(CanServiceStop), nameof(CanServicePause), nameof(CanServiceContinue), nameof(CanServiceRestart), nameof(ShowServicePause), nameof(ShowServiceContinue), nameof(ServiceConfigurationHint), nameof(ServiceRuntimeReason), nameof(CanServiceRestore), nameof(CanAutorunChange), nameof(CanAutorunRestore), nameof(ServiceRecoveries), nameof(ServiceRecovery) }) { Changed(name); }
        ProfileNotify();
        foreach (var name in new[] { nameof(CanContinueServices), nameof(ServiceCapability), nameof(ServiceAdvice), nameof(ServiceConfigureReason) }) { Changed(name); }
        Changed(nameof(CanServiceConfigure));
    }
    internal async Task ReadServicesAsync()
    {
        if (!CanManage) { return; }
        await ReadServicePageCoreAsync((cursor, token) => ServiceCatalog.ReadPage(token, cursor), true);
        await RefreshServiceHistoryAsync();
    }
    internal Task ReadServicesCoreAsync(Func<CancellationToken, IReadOnlyList<ServiceItem>> read) => ReadServicePageCoreAsync((_, token) => new(read(token), null, true), true);
    internal async Task ContinueServicesAsync()
    {
        if (!CanContinueServices) { return; }
        await ReadServicePageCoreAsync((cursor, token) => ServiceCatalog.ReadPage(token, cursor), false);
        await RefreshServiceHistoryAsync();
    }
    internal async Task ReadServicePageCoreAsync(Func<string?, CancellationToken, AdministrationPage<ServiceItem>> read, bool reset, CancellationToken token = default)
    {
        if (!CanManage) { return; }
        var selected = _serviceSelected;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, token); _scan = stop; _servicesFresh = false; _serviceSelected = null; ServiceRecovery = null; SetBusy(true); ServiceStatus = "Đang đọc SCM cục bộ · tối đa 8 giây/1.500 mục…"; ServiceNotify();
        try
        {
            var work = Task.Run(() => read(reset ? null : _serviceCursor, stop.Token)); _active = work; var page = await work;
            stop.Token.ThrowIfCancellationRequested();
            _services = MergeServicePage(reset ? [] : _services, page.Items); _serviceCursor = page.Cursor; _serviceComplete = page.Complete;
            _servicesFresh = true; _serviceSelected = Services.FirstOrDefault(s => s.Name == selected?.Name && s.Fingerprint == selected.Fingerprint);
            if (_serviceSelected is { } current) { _serviceMode = ServiceModes.FirstOrDefault(m => m.Value == current.Start && (current.Start != 2 || m.Delayed == current.Delayed)) ?? _serviceMode; Changed(nameof(ServiceMode)); }
            Changed(nameof(Services)); ServiceStatus = $"{_services.Count(s => s.Type != 0)} dịch vụ · {_services.Count(s => s.Limit.Length > 0)} nguồn chưa đọc đủ. " + (page.Complete ? "Đã hết danh sách kiểm kê." : "Còn nguồn chưa đọc · có thể quét tiếp.") + " Không đổi Windows.";
        }
        catch (Exception e) when (e is OperationCanceledException || InventoryReadFailure(e))
        { ServiceStatus = InventoryReadStatus(e, "dịch vụ"); }
        finally { _active = null; _scan = null; SetBusy(false); ServiceNotify(); }
    }
    internal static ServiceItem[] MergeServicePage(IEnumerable<ServiceItem> before, IEnumerable<ServiceItem> page) => before.Concat(page).GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()).OrderBy(s => s.Display, StringComparer.OrdinalIgnoreCase).ToArray();
    private async Task RefreshServiceHistoryAsync()
    {
        await LoadHistoryAsync();
        try { _serviceRecoveries = await Task.Run(() => ServiceCatalog.Pending(MaintenanceJournal.ReadRecoveryRecords(MaintenanceJournal.DefaultRoot, ServiceCatalog.ApplyAction).Concat(MaintenanceJournal.ReadRecoveryRecords(MaintenanceJournal.DefaultRoot, ServiceCatalog.RestoreAction)).ToArray())); ServiceRecovery = _serviceRecoveries.Count > 0 ? _serviceRecoveries[0] : null; }
        catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException) { _serviceRecoveries = []; ServiceRecovery = null; }
        ServiceNotify();
        if (!_profileDirty) { await LoadServiceProfileAsync(); }
    }
    internal ServiceReceipt? PreviewService(string operation = "Configure")
    {
        if (!(operation == "Start" ? CanServiceStart : operation == "Stop" ? CanServiceStop : operation == "Pause" ? CanServicePause : operation == "Continue" ? CanServiceContinue : CanServiceChange) || ServiceSelected is not { } selected) { return null; }
        var receipt = new ServiceReceipt(1, selected, operation == "Start" ? 4u : operation == "Stop" ? 1u : operation == "Pause" ? 7u : operation == "Continue" ? 4u : ServiceMode.Value, DateTimeOffset.UtcNow) { Operation = operation };
        try { ServiceCatalog.Validate(receipt); return receipt; }
        catch (IOException) { ServiceStatus = "Kiểu khởi động đang chọn không đổi/ngoài phạm vi hoặc bằng chứng quá lớn. Không có tác động."; ServiceNotify(); return null; }
    }
    internal IReadOnlyList<ServiceReceipt> PreviewServicePlan(bool restart = false)
    {
        if (ServiceSelected is not { } item || (restart ? !CanServiceRestart : !CanServiceChange)) { return []; }
        try { return BuildServicePlan(item, ServiceMode, restart); }
        catch (IOException) { ServiceStatus = "Không tạo được bản xem trước hợp lệ; tải lại và xem lý do bảo vệ."; ServiceNotify(); return []; }
    }
    internal static IReadOnlyList<ServiceReceipt> BuildServicePlan(ServiceItem item, ServiceModeChoice mode, bool restart = false)
    {
        var result = new List<ServiceReceipt>(); var at = DateTimeOffset.UtcNow;
        if (restart)
        {
            var run = Guid.NewGuid().ToString("N");
            result.Add(new(1, item, 1, at) { Operation = "Stop", RestartRun = run });
            result.Add(new(1, item with { State = 1, Controls = 0 }, 4, at) { Operation = "Start", RestartRun = run });
        }
        else
        {
            if (mode.Value is < 2 or > 4 || mode.Delayed && mode.Value != 2) { throw new IOException("ServiceModeRejected"); }
            if (item.Start != mode.Value) { result.Add(new(1, item, mode.Value, at)); item = item with { Start = mode.Value }; }
            if (mode.Value == 2 && item.Delayed != mode.Delayed) { result.Add(new(1, item, mode.Delayed ? 1u : 0u, at) { Operation = "Delay" }); }
        }
        foreach (var receipt in result) { ServiceCatalog.Validate(receipt); }
        return result;
    }
    internal Task RunServicePlanAsync(IReadOnlyList<ServiceReceipt> plan) => RunServicePlanCoreAsync(plan, receipt => ChangeServiceAsync(receipt, false));
    internal async Task RunServicePlanCoreAsync(IReadOnlyList<ServiceReceipt> plan, Func<ServiceReceipt, Task<bool>> execute)
    {
        if (plan.Count is < 1 or > 2 || plan[0].Before != ServiceSelected) { return; }
        // Only an exact, freshly generated two-step plan can be executed; never accept arbitrary chains.
        var restart = plan[0].RestartRun is not null;
        var expected = BuildServicePlan(plan[0].Before, ServiceMode, restart);
        if (expected.Count != plan.Count || plan.Where((r, i) => r.Before != expected[i].Before || r.After != expected[i].After || r.Operation != expected[i].Operation || restart && r.RestartRun != plan[0].RestartRun).Any()) { return; }
        var completed = 0;
        foreach (var receipt in plan)
        {
            if (ServiceSelected is not { } current) { break; }
            try { ServiceCatalog.Match(current, receipt, false); } catch (IOException) { break; }
            // Runtime controls can legitimately change while stopped; fingerprint deliberately excludes them.
            if (!await execute(receipt with { Before = current })) { break; }
            completed++;
        }
        ServiceStatus = (completed == plan.Count ? $"Đã xác minh {completed}/{plan.Count} bước." : $"Dừng sau {completed}/{plan.Count} bước; chưa hoàn tất toàn bộ. Xem trạng thái và lịch sử trước khi tiếp tục.") + "\n" + ServiceStatus;
        ServiceNotify();
    }
    internal async Task<bool> ChangeServiceAsync(ServiceReceipt receipt, bool restore)
    {
        if (!CanManage || !_servicesFresh || !_journalAvailable || restore && (!_serviceRecoveries.Contains(receipt) || !_services.Any(row => ServiceCatalog.CanRestore(row, receipt))) || !restore && (!CanOperateService || ServiceSelected != receipt.Before)) { return false; }
        var completed = false;
        SetBusy(true); ServiceStatus = "Chờ xác nhận UAC cho đúng dịch vụ đã xem trước…"; ServiceNotify();
        try { var work = ServiceMaintenanceHelper.RunAsync(receipt, restore); _active = work; var result = await work; completed = result.State == "Completed"; ServiceStatus = result.State + " · " + result.Evidence; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or System.ComponentModel.Win32Exception or OperationCanceledException) { ServiceStatus = AdministrationFailure(e) + " Giữ lịch sử; không tự thử lại hoặc ghi đè thay đổi mới."; }
        finally { _active = null; SetBusy(false); ServiceNotify(); }
        // Refresh actual rows without replacing the operation result.
        var outcome = ServiceStatus;
        await ReadServiceAfterOperationCoreAsync(receipt.Before.Name, _ => ServiceCatalog.ReadExact(receipt.Before.Name));
        await RefreshServiceHistoryAsync(); ServiceStatus = _servicesFresh ? outcome : outcome + "\n" + ServiceStatus; ServiceNotify();
        return completed && _servicesFresh;
    }
    internal async Task ReadServiceAfterOperationCoreAsync(string name, Func<CancellationToken, ServiceItem> read)
    {
        if (!CanManage) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        _servicesFresh = false; _serviceSelected = null; SetBusy(true); ServiceNotify();
        try
        {
            var work = Task.Run(() => read(stop.Token)); _active = work; var item = await work;
            stop.Token.ThrowIfCancellationRequested();
            if (!StringComparer.OrdinalIgnoreCase.Equals(item.Name, name)) { throw new IOException("ServiceReadbackIdentityMismatch"); }
            _services = MergeServicePage(_services, [item]); _servicesFresh = true;
            _serviceSelected = _services.FirstOrDefault(s => s.Name == item.Name);
            if (_serviceSelected is not null && !Services.Contains(_serviceSelected))
            { _serviceFilter = "Tất cả"; _serviceSearch = ""; Changed(nameof(ServiceFilter)); Changed(nameof(ServiceSearch)); }
            if (_serviceSelected is not null) { _serviceMode = ServiceModes.FirstOrDefault(m => m.Value == item.Start && (item.Start != 2 || m.Delayed == item.Delayed)) ?? _serviceMode; Changed(nameof(ServiceMode)); }
            Changed(nameof(Services));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        { ServiceStatus = "Chưa tải lại được đúng dịch vụ sau thao tác; dữ liệu cũ chỉ để xem. Tải lại trước khi tiếp tục. " + AdministrationFailure(e); }
        finally { _active = null; _scan = null; SetBusy(false); ServiceNotify(); }
    }
    // Both the manual inventory and the advisor share these read-only sources.
    // An unavailable provider must leave its rows stale and release the busy flag.
    private static string InventoryReadStatus(Exception error, string source)
    {
        var reason = error switch
        {
            OperationCanceledException => "Đã hủy kiểm kê",
            UnauthorizedAccessException or System.Security.SecurityException or
                System.ComponentModel.Win32Exception { NativeErrorCode: 5 } => "Windows từ chối quyền đọc " + source,
            System.Runtime.InteropServices.COMException com when (com.HResult & 0xffff) == 5 => "Windows từ chối quyền đọc " + source,
            TimeoutException => "Hết thời gian đọc " + source,
            _ => "Không đọc được " + source
        };
        return reason + ", dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi.";
    }

    internal static bool InventoryReadFailure(Exception error) =>
        error is IOException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
            or System.Security.SecurityException or System.Runtime.InteropServices.COMException or System.Xml.XmlException
            or System.Text.Json.JsonException or ArgumentException or InvalidOperationException or NotSupportedException
            or FormatException or OverflowException or TimeoutException or System.Runtime.InteropServices.InvalidComObjectException
            or System.Runtime.InteropServices.InvalidOleVariantTypeException or InvalidCastException;

    internal static string AdministrationFailure(Exception error)
    {
        var code = error is System.ComponentModel.Win32Exception w ? w.NativeErrorCode : error is System.Runtime.InteropServices.COMException c ? c.HResult & 0xFFFF : 0;
        if (error is UnauthorizedAccessException || code == 5) { return "Windows từ chối quyền thao tác; chưa xác minh thay đổi."; }
        if (error is OperationCanceledException) { return "Đã hủy hoặc hết thời gian chờ; kiểm tra trạng thái thực và lịch sử."; }
        if (error is CryptographicException) { return "Nhật ký/bản khôi phục chưa xác minh được; không tiếp tục ghi."; }
        return "Chưa hoàn tất/xác minh: " + error.Message[..Math.Min(error.Message.Length, 400)];
    }
    internal async Task ReadAutorunsAsync()
    { if (!CanManage) { return; } await ReadAutorunsCoreAsync(AdvancedAutoruns.Read); await LoadHistoryAsync(); ServiceNotify(); }
    internal async Task ReadAutorunsCoreAsync(Func<CancellationToken, IReadOnlyList<AutorunItem>> read)
    {
        if (!CanManage) { return; }
        _autorunsFresh = false; _autorunSelected = null; SetBusy(true); ServiceNotify();
        try { var work = Task.Run(() => read(_lifetime.Token)); _active = work; _autoruns = (await work).ToArray(); _autorunsFresh = true; Changed(nameof(Autoruns)); AutorunStatus = $"{_autoruns.Length} mục theo nguồn; không phải mọi nguồn autorun Windows."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or System.Security.SecurityException) { AutorunStatus = "Nguồn chưa đọc đủ; dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi."; }
        finally { _active = null; SetBusy(false); ServiceNotify(); }
    }
    internal async Task ChangeAutorunAsync(bool restore)
    {
        if (!CanAutorunChange || AutorunSelected?.Supported is not { } selected || restore && !CanAutorunRestore) { return; }
        SetBusy(true);
        try { var work = Task.Run(() => StartupManager.Change(selected, restore)); _active = work; var result = await work; AutorunStatus = result.Evidence.Split("NXSTARTUP1:", StringSplitOptions.None)[0]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or System.Security.SecurityException) { AutorunStatus = "Chưa xác minh thay đổi. Giữ bản gốc trong Lịch sử; không tự thử lại hoặc ghi đè trạng thái đã đổi."; }
        finally { _active = null; SetBusy(false); }
        var outcome = AutorunStatus; await ReadAutorunsAsync(); AutorunStatus = _autorunsFresh ? outcome : outcome + "\n" + AutorunStatus; ServiceNotify();
    }
}

using System.IO;
using System.Security.Cryptography;

namespace Nexalyt.Desktop;

internal sealed record ServiceModeChoice(string Label, uint Value);
internal sealed partial class MaintenanceViewModel
{
    private IReadOnlyList<ServiceItem> _services = [];
    private bool _servicesFresh, _autorunsFresh;
    private AutorunItem[] _autoruns = [];
    private string _serviceSearch = "", _autorunSearch = "", _serviceProfile = "Cân bằng";
    private ServiceItem? _serviceSelected;
    private AutorunItem? _autorunSelected;
    public IReadOnlyList<string> ServiceProfiles { get; } = ["Cân bằng", "Gaming", "Expert"];
    public string ServiceProfile { get => _serviceProfile; set { if (_busy || _serviceProfile == value || !ServiceProfiles.Contains(value)) { return; } _serviceProfile = value; _servicePlan = null; _profileDirty = false; ProfileOperation = value == "Gaming" ? "Dừng tạm" : "Kiểu khởi động"; Changed(); ServiceNotify(); } }
    public string ServiceProfileNote => ServiceProfile == "Expert" ? "Expert: thao tác riêng từng dịch vụ sau xem trước và UAC." : ServiceProfile == "Gaming" ? "Gaming: lưu những dịch vụ ứng dụng bạn chọn để dừng tạm hoặc đổi kiểu khởi động. Không tự tắt dịch vụ Windows; không cam kết FPS." : "Cân bằng: lưu cấu hình khởi động do bạn chọn. Mặc định giữ nguyên mọi dịch vụ; khôi phục chỉ các thay đổi Nexalyt đã ghi.";
    public IReadOnlyList<ServiceModeChoice> ServiceModes { get; } = [new("Tự động", 2), new("Thủ công", 3), new("Vô hiệu hóa", 4)];
    private ServiceModeChoice _serviceMode = new("Thủ công", 3);
    public ServiceModeChoice ServiceMode { get => _serviceMode; set { if (_busy || _serviceMode == value) { return; } _serviceMode = value; Changed(); ServiceNotify(); } }
    public string ServiceSearch { get => _serviceSearch; set { _serviceSearch = value; Changed(); Changed(nameof(Services)); } }
    public string AutorunSearch { get => _autorunSearch; set { _autorunSearch = value; Changed(); Changed(nameof(Autoruns)); } }
    public IReadOnlyList<ServiceItem> Services => _services.Where(s => (s.Name + " " + s.Display + " " + s.Publisher).Contains(_serviceSearch, StringComparison.OrdinalIgnoreCase)).ToArray();
    public IReadOnlyList<AutorunItem> Autoruns => _autoruns.Where(s => (s.Name + " " + s.Source + " " + s.Command).Contains(_autorunSearch, StringComparison.OrdinalIgnoreCase)).ToArray();
    public ServiceItem? ServiceSelected { get => _serviceSelected; set { if (_busy || _serviceSelected == value) { return; } _serviceSelected = value; Changed(); ServiceNotify(); } }
    public AutorunItem? AutorunSelected { get => _autorunSelected; set { if (_busy || _autorunSelected == value) { return; } _autorunSelected = value; Changed(); ServiceNotify(); } }
    public string ServiceStatus { get; private set; } = "Chưa kiểm kê. Chỉ đọc khi tải danh sách; không chạy/dừng dịch vụ.";
    public string AutorunStatus { get; private set; } = "Run, RunOnce 32/64-bit và thư mục Startup; Scheduled Tasks có vùng quản lý riêng bên cạnh. Winlogon/driver chỉ quản lý trong Windows.";
    public string ServiceDetails => (!_servicesFresh ? "Dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi.\n\n" : "") + (ServiceSelected is not { } s ? "Chọn một dịch vụ để xem nguồn và tác động." : $"{s.Display} ({s.Name})\n{s.Status} · {s.Mode}\nNhà phát hành (metadata tệp): {s.Publisher}\nTệp/lệnh SCM: {s.Binary}\nTài khoản: {s.Account}\nTrigger: {s.Triggers} · chỉ đọc, giữ nguyên định nghĩa\nCần dịch vụ: {(s.Dependencies.Length == 0 ? "không ghi nhận" : s.Dependencies)}\nDịch vụ phụ thuộc: {(s.Dependents.Length == 0 ? "không ghi nhận" : s.Dependents)}\n{(s.CanChange ? "Có thể đổi kiểu khởi động qua UAC. Vô hiệu hóa có thể làm tính năng ứng dụng không tự hoạt động; không có bằng chứng tăng FPS. Đổi kiểu khởi động áp dụng lần sau. Start/Stop có xác nhận riêng; không dừng dây chuyền. Trigger có thể tự chạy lại sau Stop." : s.Policy)}");
    public string AutorunDetails => (!_autorunsFresh ? "Dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi.\n\n" : "") + (AutorunSelected is not { } s ? "Chọn mục để xem lệnh và phạm vi hỗ trợ." : $"{s.Name}\n{s.Source} · {s.State}\nNhà phát hành: {s.Publisher}\nLệnh/đường dẫn: {s.Command}\n{s.Note}\nKhông chạy lệnh này và không xóa entry/shortcut. Bật/tắt có hiệu lực lần đăng nhập sau.");
    public bool CanServiceChange => CanOperateService && ServiceSelected!.Start != ServiceMode.Value;
    private bool CanOperateService => CanManage && _servicesFresh && _journalAvailable && ServiceSelected is { CanChange: true } service && _services.Contains(service);
    public bool CanServiceStart => CanOperateService && ServiceSelected is { State: 1, Start: not 4 };
    public bool CanServiceStop => CanOperateService && ServiceSelected is { State: 4 } s && (s.Controls & 1) != 0;
    public bool CanAutorunChange => CanManage && _autorunsFresh && _journalAvailable && AutorunSelected is { Supported.CanToggle: true } autorun && _autoruns.Contains(autorun);
    public bool CanAutorunRestore => CanAutorunChange && StartupManager.FindRestore(AutorunSelected!.Supported!, History.ToArray()) is not null;
    private IReadOnlyList<ServiceReceipt> _serviceRecoveries = [];
    public IReadOnlyList<ServiceReceipt> ServiceRecoveries => _serviceRecoveries;
    private ServiceReceipt? _serviceRecovery;
    public ServiceReceipt? ServiceRecovery { get => _serviceRecovery; set { _serviceRecovery = value; Changed(); Changed(nameof(CanServiceRestore)); } }
    public bool CanServiceRestore => CanManage && _servicesFresh && _journalAvailable && ServiceRecovery is { } recovery && _serviceRecoveries.Contains(recovery) && _services.Any(row => row.Name == recovery.Before.Name && row.CanChange);
    private void ServiceNotify()
    {
        foreach (var name in new[] { nameof(ServiceStatus), nameof(AutorunStatus), nameof(ServiceSelected), nameof(AutorunSelected), nameof(ServiceDetails), nameof(AutorunDetails), nameof(ServiceProfileNote), nameof(CanServiceChange), nameof(CanServiceStart), nameof(CanServiceStop), nameof(CanServiceRestore), nameof(CanAutorunChange), nameof(CanAutorunRestore), nameof(ServiceRecoveries), nameof(ServiceRecovery) }) { Changed(name); }
        ProfileNotify();
    }
    internal async Task ReadServicesAsync()
    {
        if (!CanManage) { return; }
        await ReadServicesCoreAsync(ServiceCatalog.Read);
        await RefreshServiceHistoryAsync();
    }
    internal async Task ReadServicesCoreAsync(Func<CancellationToken, IReadOnlyList<ServiceItem>> read)
    {
        if (!CanManage) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop; _servicesFresh = false; _serviceSelected = null; ServiceRecovery = null; SetBusy(true); ServiceStatus = "Đang đọc SCM cục bộ · tối đa 8 giây/1.500 mục…"; ServiceNotify();
        try { var work = Task.Run(() => read(stop.Token)); _active = work; _services = (await work).ToArray(); _servicesFresh = true; _serviceSelected = null; Changed(nameof(Services)); ServiceStatus = $"{_services.Count(s => s.Type != 0)} dịch vụ quan sát; {_services.Count(s => s.Limit.Length > 0)} nguồn thiếu/giới hạn. Không có thay đổi hệ thống."; }
        catch (OperationCanceledException) { ServiceStatus = "Đã hủy kiểm kê; dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Security.SecurityException) { ServiceStatus = "Không đọc được SCM/nguồn; dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi."; }
        finally { _active = null; _scan = null; SetBusy(false); ServiceNotify(); }
    }
    private async Task RefreshServiceHistoryAsync()
    {
        await LoadHistoryAsync();
        try { _serviceRecoveries = await Task.Run(() => ServiceCatalog.Pending(MaintenanceJournal.ReadRecords(MaintenanceJournal.DefaultRoot, ServiceCatalog.ApplyAction).Concat(MaintenanceJournal.ReadRecords(MaintenanceJournal.DefaultRoot, ServiceCatalog.RestoreAction)).ToArray())); ServiceRecovery = _serviceRecoveries.Count > 0 ? _serviceRecoveries[0] : null; }
        catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException) { _serviceRecoveries = []; ServiceRecovery = null; }
        ServiceNotify();
        await LoadServiceProfileAsync();
    }
    internal ServiceReceipt? PreviewService(string operation = "Configure")
    {
        if (!(operation == "Start" ? CanServiceStart : operation == "Stop" ? CanServiceStop : CanServiceChange) || ServiceSelected is not { } selected) { return null; }
        var receipt = new ServiceReceipt(1, selected, operation == "Start" ? 4u : operation == "Stop" ? 1u : ServiceMode.Value, DateTimeOffset.UtcNow) { Operation = operation };
        try { ServiceCatalog.Validate(receipt); return receipt; }
        catch (IOException) { ServiceStatus = "Kiểu khởi động đang chọn không đổi/ngoài phạm vi hoặc bằng chứng quá lớn. Không có tác động."; ServiceNotify(); return null; }
    }
    internal async Task ChangeServiceAsync(ServiceReceipt receipt, bool restore)
    {
        if (!CanManage || !_servicesFresh || !_journalAvailable || restore && (!_serviceRecoveries.Contains(receipt) || !_services.Any(row => row.Name == receipt.Before.Name && row.CanChange)) || !restore && (!CanOperateService || ServiceSelected != receipt.Before)) { return; }
        SetBusy(true); ServiceStatus = "Chờ xác nhận UAC cho đúng dịch vụ đã xem trước…"; ServiceNotify();
        try { var work = ServiceMaintenanceHelper.RunAsync(receipt, restore); _active = work; var result = await work; ServiceStatus = result.State + " · " + result.Evidence; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or System.ComponentModel.Win32Exception or OperationCanceledException) { ServiceStatus = "Chưa hoàn tất/xác minh. Giữ lịch sử và trạng thái gốc; không tự thử lại. Nếu trạng thái đã đổi bên ngoài, khôi phục sẽ bị chặn."; }
        finally { _active = null; SetBusy(false); ServiceNotify(); }
        // Refresh actual rows without replacing the operation result.
        var outcome = ServiceStatus; await ReadServicesAsync(); ServiceStatus = _servicesFresh ? outcome : outcome + "\n" + ServiceStatus; ServiceNotify();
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

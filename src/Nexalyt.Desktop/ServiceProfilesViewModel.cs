using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nexalyt.Desktop;

internal sealed partial class MaintenanceViewModel
{
    private ServiceProfileSettings? _servicePlan;
    private bool _profileDirty;
    private bool _profileRunning;
    public ServiceProfileEntry? ProfileEntrySelected { get; set; }
    public IReadOnlyList<ServiceProfileEntry> ServicePlanRows => _servicePlan?.Entries ?? [];
    public IReadOnlyList<string> ProfileOperations { get; } = ["Kiểu khởi động", "Dừng tạm"];
    private string _profileOperation = "Kiểu khởi động";
    public string ProfileOperation { get => _profileOperation; set { if (_busy || _profileOperation == value || !ProfileOperations.Contains(value)) { return; } _profileOperation = value; ProfileNotify(); } }
    public string ProfileStatus { get; private set; } = "Đọc dịch vụ để tải profile đã lưu. Mặc định chưa chọn dịch vụ nào.";
    public bool CanProfileEdit => CanManage && _journalAvailable && ServiceProfilePlans.Known(ServiceProfile);
    public bool CanProfileAdd => CanProfileEdit && _servicesFresh && ServiceSelected is { CanChange: true } service && _services.Contains(service) && (ProfileOperation == "Dừng tạm" || service.CanConfigure && (ServiceMode.Value != 2 || ServiceMode.Delayed == service.Delayed));
    public bool CanProfileApply => CanProfileEdit && _servicesFresh && !_profileDirty && _servicePlan is { Entries.Length: > 0 };
    public bool CanProfileRestore => CanProfileEdit && _servicesFresh && ProfilePending().Length > 0;
    public bool CanProfileCancel => _profileRunning && _scan is { IsCancellationRequested: false };
    public string ProfileRecoveryPreview => string.Join("\n", ProfilePending().Select(r => r.Before.Display + ": " + (r.Operation == "Configure" ? ServiceCatalog.Mode(r.Before.Start) : r.Before.State == 4 ? "Khởi động lại" : "Dừng")));
    private ServiceReceipt[] ProfilePending()
    {
        var rows = _serviceRecoveries.Where(r => r.ProfileName == ServiceProfile && r.ProfileRun is not null).ToArray();
        var run = rows.OrderByDescending(r => r.At).FirstOrDefault()?.ProfileRun;
        return rows.Where(r => r.ProfileRun == run).OrderByDescending(r => r.ProfileStep).ToArray();
    }
    private void ProfileNotify()
    {
        foreach (var name in new[] { nameof(ServicePlanRows), nameof(ProfileStatus), nameof(CanProfileEdit), nameof(CanProfileAdd), nameof(CanProfileApply), nameof(CanProfileRestore), nameof(CanProfileCancel), nameof(ProfileOperation) }) { Changed(name); }
    }
    internal async Task LoadServiceProfileAsync()
    {
        _servicePlan = null; _profileDirty = false; ProfileEntrySelected = null;
        if (!ServiceProfilePlans.Known(ServiceProfile)) { ProfileNotify(); return; }
        var profile = ServiceProfile;
        try { var plan = await Task.Run(() => ServiceProfilePlans.Load(MaintenanceJournal.DefaultRoot, profile)); if (ServiceProfile == profile) { _servicePlan = plan; ProfileStatus = $"{profile} · {plan.Entries.Length} mục đã lưu. Lưu cấu hình không tự cấp quyền áp dụng."; } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException) { ProfileStatus = "Chưa đọc/xác minh được profile; chưa cho áp dụng. Giữ nguyên dịch vụ."; }
        ProfileNotify();
    }
    internal void AddProfileService()
    {
        if (!CanProfileAdd || ServiceSelected is not { } item) { return; }
        var plan = _servicePlan ?? new(1, 0, ServiceProfile, []);
        var entry = new ServiceProfileEntry(item.Name, item.Fingerprint, ProfileOperation == "Dừng tạm" ? "Stop" : "Configure", ServiceMode.Value);
        var next = plan with { Entries = [.. plan.Entries.Where(e => e.Name != item.Name), entry] };
        try { ServiceProfilePlans.Validate(next); _servicePlan = next; _profileDirty = true; ProfileStatus = "Đã sửa danh sách, chưa lưu/chưa áp dụng. Dừng tạm không thay kiểu khởi động; trigger có thể chạy lại."; }
        catch (IOException e) { ProfileStatus = e.Message; }
        ProfileNotify();
    }
    internal void RemoveProfileService()
    {
        if (!CanProfileEdit || _servicePlan is null || ProfileEntrySelected is not { } selected) { return; }
        _servicePlan = _servicePlan with { Entries = _servicePlan.Entries.Where(e => e != selected).ToArray() }; _profileDirty = true; ProfileEntrySelected = null;
        ProfileStatus = "Danh sách đã sửa; lưu trước khi áp dụng."; ProfileNotify();
    }
    internal async Task SaveServiceProfileAsync()
    {
        if (!CanProfileEdit || _servicePlan is null) { return; }
        var plan = _servicePlan; SetBusy(true);
        try { var work = Task.Run(() => ServiceProfilePlans.Save(MaintenanceJournal.DefaultRoot, plan.Profile, plan.Entries)); _active = work; _servicePlan = await work; _profileDirty = false; ProfileStatus = "Đã lưu profile có bảo vệ theo tài khoản Windows. Chưa thay đổi dịch vụ."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException) { ProfileStatus = "Chưa xác minh lưu profile; không tự áp dụng."; }
        finally { _active = null; SetBusy(false); ProfileNotify(); }
    }
    internal async Task<ServiceProfilePreview?> PreviewServiceProfileAsync()
    {
        if (!CanProfileApply || _servicePlan is not { } plan) { return null; }
        SetBusy(true);
        try
        {
            var work = Task.Run(() =>
            {
                if (JsonSerializer.Serialize(ServiceProfilePlans.Load(MaintenanceJournal.DefaultRoot, plan.Profile)) != JsonSerializer.Serialize(plan)) { throw new IOException("Profile đã đổi; đọc lại trước khi xem trước."); }
                return ServiceProfilePlans.Build(plan, ServiceCatalog.ReadForProfile(plan, _lifetime.Token));
            }); _active = work; var preview = await work; ProfileStatus = preview.Receipts.Length == 0 ? "Mọi mục đã đúng trạng thái; không cần thay đổi." : $"Đã kiểm tra {preview.Receipts.Length} thay đổi. Chưa áp dụng."; return preview;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.ComponentModel.Win32Exception or OperationCanceledException) { ProfileStatus = e is IOException ? e.Message : "Chưa đọc đủ nguồn; không áp dụng profile."; return null; }
        finally { _active = null; SetBusy(false); ProfileNotify(); }
    }
    internal async Task RunServiceProfileAsync(ServiceProfilePreview? preview, bool restore)
    {
        if (!CanProfileEdit || !_servicesFresh || (!restore && (preview is null || preview.Profile != ServiceProfile || _profileDirty))) { return; }
        var receipts = restore ? ProfilePending() : preview!.Receipts;
        if (receipts.Length == 0) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop; _profileRunning = true; SetBusy(true); var done = 0; var state = "Completed";
        try
        {
            if (!restore && JsonSerializer.Serialize(ServiceProfilePlans.Load(MaintenanceJournal.DefaultRoot, preview!.Profile)) != JsonSerializer.Serialize(preview.Settings)) { throw new IOException("Profile đã đổi sau xem trước."); }
            foreach (var receipt in receipts)
            {
                stop.Token.ThrowIfCancellationRequested(); ProfileStatus = $"{(restore ? "Khôi phục" : "Áp dụng")} {done + 1}/{receipts.Length}: {receipt.Before.Display}. UAC riêng cho từng thao tác; hủy dừng trước mục tiếp theo."; ProfileNotify();
                var work = ServiceMaintenanceHelper.RunAsync(receipt, restore); _active = work; var result = await work;
                if (result.State != "Completed") { state = result.State; break; } done++;
            }
        }
        catch (OperationCanceledException) { state = "Cancelled"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.ComponentModel.Win32Exception) { state = "Unverified"; }
        finally { _active = null; _scan = null; _profileRunning = false; SetBusy(false); }
        var resultText = $"{(state == "Completed" ? "Hoàn thành" : done > 0 ? "Kết quả một phần" : "Chưa hoàn tất")} · {done}/{receipts.Length} thao tác đã xác minh. {state}. Các mục chưa làm được giữ nguyên; kiểm tra Lịch sử để khôi phục đúng thao tác đã ghi.";
        await ReadServicesAsync(); ProfileStatus = resultText; ProfileNotify();
    }
}

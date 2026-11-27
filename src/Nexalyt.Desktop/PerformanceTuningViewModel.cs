using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nexalyt.Desktop;

internal sealed partial class MaintenanceViewModel
{
    public IReadOnlyList<TweakRow> TweakRows { get; private set; } = [];
    private TweakRow? _tweakSelected;
    public TweakRow? TweakSelected { get => _tweakSelected; set { if (_busy) { return; } _tweakSelected = value; Changed(); TuningNotify(); } }
    public int TweakTarget { get; set; } = 1;
    public IReadOnlyList<string> TweakTargets { get; } = ["Tắt · 0", "Bật · 1"];
    public IReadOnlyList<TweakReceipt> TweakRecoveries { get; private set; } = [];
    private TweakReceipt? _tweakRecovery;
    public TweakReceipt? TweakRecovery { get => _tweakRecovery; set { _tweakRecovery = value; Changed(); TuningNotify(); } }
    public string TweakStatus { get; private set; } = "Chưa đọc cấu hình. Không tự áp dụng bất kỳ tùy chọn nào.";
    public string TweakDetails => TweakSelected is { } row ? row.Definition.Impact + "\nNguồn: HKCU\\" + row.Definition.Key + " · " + row.Definition.ValueName + "\n" + row.State.Status + "\nGiá trị Registry không chứng minh hiệu ứng đã được Windows áp dụng; policy hoặc ứng dụng khác có thể ghi đè. Khôi phục giữ đúng giá trị gốc, kể cả khi ban đầu chưa có giá trị." : "Chọn tùy chọn để xem tác động và cách kiểm chứng. Không thay Defender, Windows Update hoặc service.";
    public bool CanTweakApply => CanManage && _journalAvailable && TweakSelected?.State.Supported == true;
    public bool CanTweakRestore => CanManage && _journalAvailable && TweakRecovery is not null;
    public IReadOnlyList<PowerPlanRow> PowerPlans { get; private set; } = [];
    private PowerPlanRow? _powerPlan;
    public PowerPlanRow? PowerPlan { get => _powerPlan; set { if (_busy) { return; } _powerPlan = value; Changed(); TuningNotify(); } }
    public IReadOnlyList<PowerSetting> PowerSettings { get; } = PowerPlanTools.Settings;
    public PowerSetting PowerSetting { get; set; } = PowerPlanTools.Settings[0];
    public IReadOnlyList<string> PowerOperations { get; } = ["Dùng gói này", "Sửa thông số khi cắm điện"];
    public int PowerOperation { get; set; }
    public string PowerTarget { get; set; } = "100";
    public string PowerStatus { get; private set; } = "Chưa đọc Power Plan. Không tự tạo gói High Performance hoặc thay gói đang dùng.";
    public string PowerCurrent { get; private set; } = "Chưa xác định";
    public IReadOnlyList<PowerReceipt> PowerRecoveries { get; private set; } = [];
    private PowerReceipt? _powerRecovery;
    public PowerReceipt? PowerRecovery { get => _powerRecovery; set { _powerRecovery = value; Changed(); TuningNotify(); } }
    public bool CanPowerPreview => CanManage && _journalAvailable && PowerPlan is not null;
    public bool CanPowerInspect => CanManage && PowerPlan is not null;
    public bool CanPowerRestore => CanManage && _journalAvailable && PowerRecovery is not null;
    private static bool TuningError(Exception e) => e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException or System.ComponentModel.Win32Exception or ArgumentException;
    private void TuningNotify()
    {
        foreach (var name in new[] { nameof(TweakRows), nameof(TweakStatus), nameof(TweakDetails), nameof(TweakSelected), nameof(TweakRecoveries), nameof(TweakRecovery), nameof(CanTweakApply), nameof(CanTweakRestore), nameof(PowerPlans), nameof(PowerPlan), nameof(PowerStatus), nameof(PowerCurrent), nameof(PowerRecoveries), nameof(PowerRecovery), nameof(CanPowerPreview), nameof(CanPowerInspect), nameof(CanPowerRestore) }) { Changed(name); }
    }
    internal async Task ReadTweaksAsync()
    {
        if (!CanManage) { return; } SetBusy(true);
        try { var work = Task.Run(() => WindowsTweaks.Read()); _active = work; TweakRows = await work; _tweakSelected = null; TweakStatus = $"{TweakRows.Count} tùy chọn · {TweakRows.Count(r => !r.State.Supported)} nguồn chỉ đọc/chưa xác minh. Không có thay đổi."; }
        catch (Exception e) when (TuningError(e)) { TweakStatus = "Chưa đọc đủ cấu hình; giữ nguyên Windows."; }
        finally { _active = null; SetBusy(false); }
        await LoadHistoryAsync();
        try { TweakRecoveries = await Task.Run(() => WindowsTweaks.Pending(MaintenanceJournal.DefaultRoot)); TweakRecovery = TweakRecoveries.Count > 0 ? TweakRecoveries[0] : null; }
        catch (Exception e) when (TuningError(e)) { TweakRecoveries = []; TweakRecovery = null; }
        TuningNotify();
    }
    internal TweakReceipt? PreviewTweak()
    {
        if (!CanTweakApply || TweakSelected is not { } row) { return null; }
        var receipt = new TweakReceipt(1, row.Definition.Id, row.State, TweakTarget, DateTimeOffset.UtcNow);
        try { WindowsTweaks.Validate(receipt); return receipt; } catch (IOException) { TweakStatus = "Giá trị đã đúng hoặc chưa được hỗ trợ; không có thay đổi."; TuningNotify(); return null; }
    }
    internal async Task ChangeTweakAsync(TweakReceipt receipt, bool restore)
    {
        if (!CanManage || !_journalAvailable || restore && !TweakRecoveries.Contains(receipt) || !restore && (!CanTweakApply || TweakSelected?.Definition.Id != receipt.Id)) { return; }
        SetBusy(true); string outcome;
        try { var work = Task.Run(() => WindowsTweaks.Change(receipt, restore)); _active = work; outcome = (await work).Evidence; }
        catch (Exception e) when (TuningError(e)) { outcome = "Chưa hoàn tất/xác minh. Không tự thử lại hoặc ghi đè trạng thái mới; xem Lịch sử để khôi phục."; }
        finally { _active = null; SetBusy(false); }
        await ReadTweaksAsync(); TweakStatus = outcome; TuningNotify();
    }
    internal async Task ReadPowerAsync()
    {
        if (!CanManage) { return; } SetBusy(true);
        try { var work = Task.Run(async () => (Plans: await PowerPlanTools.List(), Active: await PowerPlanTools.Active())); _active = work; var read = await work; PowerPlans = read.Plans; _powerPlan = PowerPlans.FirstOrDefault(p => p.Id == read.Active); PowerCurrent = read.Plans.FirstOrDefault(p => p.Id == read.Active)?.Label ?? read.Active.ToString("D"); PowerStatus = $"{PowerPlans.Count} gói do Windows cung cấp. Đây là gói nguồn, không đồng nghĩa Power Mode/OEM chế độ quạt."; }
        catch (Exception e) when (TuningError(e)) { PowerStatus = "Power Plan chưa đọc được; không tự nâng quyền hoặc tạo gói thay thế."; PowerPlans = []; _powerPlan = null; PowerCurrent = "Chưa xác minh"; }
        finally { _active = null; SetBusy(false); }
        await LoadHistoryAsync();
        try { PowerRecoveries = await Task.Run(() => PowerPlanTools.Pending(MaintenanceJournal.DefaultRoot)); PowerRecovery = PowerRecoveries.Count > 0 ? PowerRecoveries[0] : null; }
        catch (Exception e) when (TuningError(e)) { PowerRecoveries = []; PowerRecovery = null; }
        TuningNotify();
    }
    internal async Task InspectPowerAsync()
    {
        if (!CanManage || PowerPlan is not { } plan) { return; } var setting = PowerSetting; SetBusy(true);
        try { var work = Task.Run(() => PowerPlanTools.ReadSetting(plan.Id, setting.Id)); _active = work; var read = await work; PowerStatus = $"{plan.Name} · {setting.Name}: AC {read.Ac}, DC {read.Dc} · {setting.Unit}. Chỉ đọc; không thay cấu hình."; }
        catch (Exception e) when (TuningError(e)) { PowerStatus = "Thông số không được gói/Windows này cung cấp hoặc chưa đọc được. Không tự giả định giá trị."; }
        finally { _active = null; SetBusy(false); TuningNotify(); }
    }
    internal async Task<PowerReceipt?> PreviewPowerAsync()
    {
        if (!CanPowerPreview || PowerPlan is not { } plan) { return null; }
        uint value = 0;
        if (PowerOperation != 0 && !uint.TryParse(PowerTarget, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out value)) { PowerStatus = "Nhập số nguyên theo đơn vị của thông số đã chọn."; TuningNotify(); return null; }
        var operation = PowerOperation; var setting = PowerSetting; SetBusy(true);
        try { var work = Task.Run(() => PowerPlanTools.Preview(plan.Id, operation == 0 ? "Switch" : "Setting", setting.Id, value)); _active = work; return await work; }
        catch (Exception e) when (TuningError(e)) { PowerStatus = e is IOException ? e.Message : "Chưa kiểm tra được Power Plan; không áp dụng."; return null; }
        finally { _active = null; SetBusy(false); TuningNotify(); }
    }
    internal async Task ChangePowerAsync(PowerReceipt receipt, bool restore)
    {
        if (!CanManage || !_journalAvailable || restore && !PowerRecoveries.Contains(receipt) || !restore && PowerPlan?.Id != receipt.Plan) { return; }
        SetBusy(true); string outcome;
        try { var work = Task.Run(() => PowerPlanTools.Change(receipt, restore)); _active = work; outcome = (await work).Evidence; }
        catch (Exception e) when (TuningError(e)) { outcome = "Chưa hoàn tất/xác minh Power Plan; không tự nâng quyền hoặc thử lại. Giữ bản gốc trong Lịch sử."; }
        finally { _active = null; SetBusy(false); }
        await ReadPowerAsync(); PowerStatus = outcome; TuningNotify();
    }
}

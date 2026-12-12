using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nexalyt.Desktop;

internal sealed partial class MaintenanceViewModel
{
    public IReadOnlyList<TweakRow> TweakRows { get; private set; } = [];
    public IReadOnlyList<string> TweakGroups { get; } = ["Tất cả", .. WindowsTweaks.Catalog.Select(t => t.Group).Distinct().Order(StringComparer.CurrentCulture)];
    private string _tweakGroup = "Tất cả", _tweakFilter = "";
    public string TweakGroup { get => _tweakGroup; set { if (_tweakGroup == value) { return; } _tweakGroup = value; Changed(); FilterTweaks(); } }
    public string TweakFilter { get => _tweakFilter; set { if (_tweakFilter == value) { return; } _tweakFilter = value; Changed(); FilterTweaks(); } }
    public IReadOnlyList<TweakRow> VisibleTweakRows { get; private set; } = [];
    internal void SetTweakRows(IReadOnlyList<TweakRow> rows) { TweakRows = rows; FilterTweaks(); }
    private static bool MatchesTweak(WindowsTweak definition, string search)
    {
        static string Fold(string value) => value.Replace('đ', 'd').Replace('Đ', 'D');
        var text = Fold(definition.Name + " " + UiText.Translate(definition.Name) + " " + definition.Group + " " + UiText.Translate(definition.Group) + " " + definition.Id + " " + definition.Key + " " + definition.ValueName);
        return System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, Fold(search.Trim()), System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
    }
    private void FilterTweaks()
    {
        _tweakSelected = null; TweakTargets = []; TweakTarget = -1;
        VisibleTweakRows = TweakRows.Where(r => (_tweakGroup == "Tất cả" || r.Definition.Group == _tweakGroup) && MatchesTweak(r.Definition, _tweakFilter)).ToArray();
        Changed(nameof(VisibleTweakRows)); TuningNotify();
    }
    private TweakRow? _tweakSelected;
    public TweakRow? TweakSelected { get => _tweakSelected; set { if (_busy || ReferenceEquals(_tweakSelected, value)) { return; } _tweakSelected = value; TweakTargets = value?.Definition.Options.Select(option => option.Label).ToArray() ?? []; TweakTarget = value is null ? -1 : Math.Max(0, value.Definition.Options.ToList().FindIndex(option => option.Value == value.State.Value)); Changed(); TuningNotify(); } }
    public int TweakTarget { get; set; } = 1;
    public IReadOnlyList<string> TweakTargets { get; private set; } = [];
    public IReadOnlyList<TweakReceipt> TweakRecoveries { get; private set; } = [];
    private TweakReceipt? _tweakRecovery;
    public TweakReceipt? TweakRecovery { get => _tweakRecovery; set { if (Equals(_tweakRecovery, value)) { return; } _tweakRecovery = value; TuningNotify(); } }
    public string TweakStatus { get; private set; } = "Chưa đọc cấu hình. Không tự áp dụng bất kỳ tùy chọn nào.";
    public string TweakDetails => TweakSelected is { } row ? "Mức rủi ro: " + row.Definition.Risk + ". " + row.Definition.Impact + "\nNguồn: " + (row.Definition.Machine ? "HKLM" : "HKCU") + "\\" + row.Definition.Key + " · " + row.Definition.ValueName + "\nTham chiếu: " + row.Definition.Source + "\n" + row.State.Status + "\nKiểu: " + (row.Definition.StringValue ? "REG_SZ (giá trị số dạng chuỗi)" : "REG_DWORD") + ". Phạm vi: " + string.Join("; ", row.Definition.Options.Select(option => option.Label)) + "\nGiá trị Registry không chứng minh hiệu ứng đã được Windows áp dụng; policy hoặc ứng dụng khác có thể ghi đè. Khôi phục giữ đúng cấu hình gốc, kể cả khi ban đầu chưa có giá trị; không phục hồi dữ liệu lịch sử mà Windows có thể đã xóa." : "Chọn tùy chọn để xem tác động và cách kiểm chứng. Không thay Defender, Windows Update hoặc service.";
    public bool CanTweakApply => CanManage && _journalAvailable && TweakSelected?.State.Supported == true && TweakTarget >= 0 && TweakTarget < TweakSelected.Definition.Options.Count;
    public bool CanTweakRestore => CanManage && _journalAvailable && TweakRecovery is not null;
    public bool CanOpenTweakSettings => CanManage && TweakSelected is not null;
    public bool CanOpenBackgroundSettings => CanManage && TweakSelected?.Definition.Id == "background-apps";
    public string TuningVerificationDetails { get; private set; } = "Chưa chuẩn bị. Chỉ đọc trạng thái và lập phạm vi để duyệt; không áp dụng hoặc tự lưu quyền thay đổi.";
    public IReadOnlyList<PowerPlanRow> PowerPlans { get; private set; } = [];
    private PowerPlanRow? _powerPlan;
    public PowerPlanRow? PowerPlan { get => _powerPlan; set { if (_busy || Equals(_powerPlan, value)) { return; } _powerPlan = value; _powerReactivate = false; TuningNotify(); } }
    public IReadOnlyList<PowerSetting> PowerSettings { get; } = PowerPlanTools.Settings;
    private PowerSetting _powerSetting = PowerPlanTools.Settings[0];
    public PowerSetting PowerSetting { get => _powerSetting; set { if (_busy || value is null || !PowerSettings.Contains(value) || value == _powerSetting) { return; } _powerSetting = value; _powerTarget = ""; _powerChoices = value.Maximum <= 6 ? Enumerable.Range((int)value.Minimum, (int)(value.Maximum - value.Minimum + 1)).Select(number => number.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray() : []; Changed(); TuningNotify(); } }
    public IReadOnlyList<string> PowerOperations { get; } = ["Dùng gói này", "Sửa thông số AC / DC"];
    private int _powerOperation;
    public int PowerOperation { get => _powerOperation; set { if (_busy || value is < 0 or > 1 || value == _powerOperation) { return; } _powerOperation = value; _powerReactivate = false; Changed(); TuningNotify(); } }
    private Guid? _powerActiveId;
    private bool _powerReactivate;
    public bool PowerReactivate { get => _powerReactivate; set { var next = value && CanPowerReactivate; if (_busy || next == _powerReactivate) { return; } _powerReactivate = next; Changed(); } }
    public bool CanPowerReactivate => CanManage && PowerOperation == 1 && PowerPlan?.Id == _powerActiveId;
    private string _powerTarget = "";
    public string PowerTarget { get => _powerTarget; set { var next = value ?? ""; if (_busy || next == _powerTarget) { return; } _powerTarget = next; Changed(); TuningNotify(); } }
    public bool PowerInputValid => uint.TryParse(PowerTarget, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value) && value >= PowerSetting.Minimum && value <= PowerSetting.Maximum;
    public string PowerInputHint => UiText.Translate("Giá trị mới") + $": {PowerSetting.Minimum}–{PowerSetting.Maximum} · " + UiText.Translate(PowerPlanTools.Battery(PowerSetting.Id) ? "Pin (DC)" : "Cắm điện (AC)");
    private string[] _powerChoices = [];
    public IReadOnlyList<string> PowerChoices => _powerChoices;
    internal void SetPowerSnapshot(IReadOnlyList<PowerPlanRow> plans, Guid active)
    { PowerPlans = plans; _powerActiveId = active; _powerPlan = plans.FirstOrDefault(plan => plan.Id == active); _powerReactivate = false; PowerCurrent = _powerPlan?.Name ?? "Chưa xác minh"; TuningNotify(); }
    public string PowerStatus { get; private set; } = "Chưa đọc Power Plan. Không tự tạo gói High Performance hoặc thay gói đang dùng.";
    public string PowerCurrent { get; private set; } = "Chưa xác định";
    public IReadOnlyList<PowerReceipt> PowerRecoveries { get; private set; } = [];
    public string TuningRecoveryStatus { get; private set; } = "Bấm Đọc bản khôi phục để kiểm tra.";
    private PowerReceipt? _powerRecovery;
    public PowerReceipt? PowerRecovery { get => _powerRecovery; set { if (Equals(_powerRecovery, value)) { return; } _powerRecovery = value; TuningNotify(); } }
    public bool CanPowerPreview => CanManage && _journalAvailable && PowerPlan is not null && (PowerOperation == 0 || PowerInputValid);
    public bool CanPowerInspect => CanManage && PowerPlan is not null;
    public bool CanPowerRestore => CanManage && _journalAvailable && PowerRecovery is not null;
    private static bool TuningError(Exception e) => e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException or System.ComponentModel.Win32Exception or ArgumentException;
    private void TuningNotify()
    {
        foreach (var name in new[] { nameof(TweakRows), nameof(TweakTargets), nameof(TweakTarget), nameof(TweakStatus), nameof(TweakDetails), nameof(TweakSelected), nameof(TweakRecoveries), nameof(TweakRecovery), nameof(CanTweakApply), nameof(CanTweakRestore), nameof(CanOpenBackgroundSettings), nameof(CanOpenTweakSettings), nameof(TuningVerificationDetails), nameof(PowerPlans), nameof(PowerPlan), nameof(PowerStatus), nameof(PowerCurrent), nameof(PowerRecoveries), nameof(PowerRecovery), nameof(TuningRecoveryStatus), nameof(CanPowerPreview), nameof(CanPowerInspect), nameof(CanPowerRestore), nameof(PowerInputValid), nameof(PowerInputHint), nameof(PowerChoices), nameof(PowerTarget), nameof(PowerOperation), nameof(PowerReactivate), nameof(CanPowerReactivate) }) { Changed(name); }
    }
    internal async Task ReadTweaksAsync()
    {
        if (!CanManage) { return; } SetBusy(true);
        try { var work = Task.Run(() => WindowsTweaks.Read()); _active = work; SetTweakRows(await work); TweakStatus = $"{TweakRows.Count} tùy chọn · {TweakRows.Count(r => r.State.Readable)} đọc được · {TweakRows.Count(r => r.State.Supported)} đủ điều kiện xem trước. Chưa thay đổi cấu hình."; }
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
        var receipt = new TweakReceipt(1, row.Definition.Id, row.State, row.Definition.Options[TweakTarget].Value, DateTimeOffset.UtcNow);
        try { WindowsTweaks.Validate(receipt); return receipt; } catch (IOException) { TweakStatus = "Giá trị đã đúng hoặc chưa được hỗ trợ; không có thay đổi."; TuningNotify(); return null; }
    }
    internal async Task PrepareTuningVerificationAsync()
    {
        if (!CanManage) { return; } var selected = TweakSelected?.Definition; SetBusy(true);
        try
        {
            var work = Task.Run(async () =>
            {
                var active = await PowerPlanTools.Active(); var plans = await PowerPlanTools.List();
                var plan = plans.Single(p => p.Id == active);
                var preference = "Chọn một tùy chỉnh để xem hướng kiểm chứng theo chức năng.";
                if (selected is not null)
                {
                    var row = WindowsTweaks.Read().Single(r => r.Definition.Id == selected.Id);
                    preference = row.Definition.Name + ": " + row.Display + "\n" + row.Definition.Impact;
                }
                if (await PowerPlanTools.Active() != active) { throw new IOException("PowerPlanChangedDuringPreparation"); }
                return "CHỈ ĐỌC · " + DateTimeOffset.Now.ToString("dd/MM/yyyy HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture) +
                    "\n" + preference + "\nGói nguồn đang dùng: " + plan.Label +
                    "\n\nGiá trị lưu đúng không đồng nghĩa hiệu lực đã được Windows áp dụng. Mở lại ứng dụng hoặc đăng nhập lại chỉ khi chức năng cần; Nexalyt không tự thực hiện." +
                    "\nĐánh giá hiệu năng: giữ cùng tác vụ/cảnh game, thiết lập và thời lượng; đổi một mục mỗi lượt. Dùng Hardware Monitor hoặc Gaming Lab để đối chiếu dữ liệu thật. Không suy ra tăng FPS từ một cờ Registry, xung CPU hoặc RAM trống." +
                    "\nKhôi phục trong Nexalyt khi không phù hợp; nếu cấu hình đã đổi bên ngoài, không ghi đè.";
            });
            _active = work; TuningVerificationDetails = await work;
        }
        catch (Exception e) when (TuningError(e)) { TuningVerificationDetails = "Chưa đọc đủ trạng thái; không có thay đổi. Dùng công cụ Windows và các dữ liệu còn khả dụng; không kết luận hiệu lực."; }
        finally { _active = null; SetBusy(false); TuningNotify(); }
    }
    internal static string VerificationPreview(TweakRow visual, PowerPlanRow plan, PowerSettingState maximum, PowerSettingState minimum, DateTimeOffset at)
    {
        const uint next = 50;
        var powerAllowed = maximum.Ac == 100 && minimum.Ac <= next;
        var preference = visual.Definition.Id == "file-extensions" && visual.State.Supported && visual.State.Exists ? "1. Ẩn đuôi tệp Explorer: " + visual.State.Display + " → " + (visual.State.Value == 1 ? "Tắt (0)" : "Bật (1)") + ". Khôi phục: " + visual.State.Display + "." : "1. Không đề nghị đổi đuôi tệp: cần giá trị gốc 0/1 và đủ điều kiện ghi.";
        var power = powerAllowed ? "2. CPU tối đa AC: " + maximum.Ac + "% → " + next + "%. Khôi phục AC " + maximum.Ac + "%; DC giữ " + maximum.Dc + "% và CPU tối thiểu giữ " + minimum.Ac + "%." : "2. Không đề nghị đổi CPU: khoảng min/max chưa phù hợp, không tự đổi thêm thông số.";
        return "CHƯA THỰC HIỆN · đọc lúc " + at.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture) + "\n" +
            preference + "\n" + power + "\nGói nguồn: " + plan.Label + "\n\n" +
            "Mỗi mục cần duyệt riêng. Trước khi ghi: đọc lại, kiểm tra xung đột và lưu gốc trong nhật ký có bảo vệ; bản chuẩn bị này không thay thế bước đó. Không tự tạo quyền tự động.\n" +
            "Thử riêng từng mục, tối đa 3 phút/lượt gồm khôi phục; quyền lượt cũ không dùng lại. Chỉ thử AC khi đang cắm điện; không đổi gói, DC, Boost, service hay ACL.\n" +
            "Hiệu lực Explorer: quan sát tên một tệp .txt tự tạo trong cửa sổ mở mới ở cả ba pha gốc/thay đổi/khôi phục. Không đổi nội dung hoặc liên kết tệp, không thêm API Shell, không khởi động lại Explorer. Nếu chưa nhận thì khôi phục và báo chưa xác minh.\n" +
            "Hiệu lực CPU: cùng tác vụ tính toán một luồng tối đa 15 giây/pha gốc–50%–khôi phục; đo công việc/giây và thời gian CPU. PDH hiện có chỉ là xung Windows báo, không phải xung hiệu dụng APERF/MPERF. Không bật thêm helper/driver. Duyệt riêng kích hoạt lại đúng cùng gói sau áp dụng/khôi phục. Mức 50% có thể làm máy chậm tạm thời, không phải đề xuất tối ưu; không suy ra FPS hoặc điện năng từ điểm tác vụ.\n" +
            "Nếu không có thay đổi quan sát được, ghi Chưa xác minh và vẫn khôi phục. Nếu trạng thái gốc đã đổi bên ngoài, dừng thay vì ghi đè. Background Apps không nằm trong lượt thử này.";
    }
    internal async Task ChangeTweakAsync(TweakReceipt receipt, bool restore)
    {
        if (!CanManage || !_journalAvailable || restore && !TweakRecoveries.Contains(receipt) || !restore && (!CanTweakApply || TweakSelected?.Definition.Id != receipt.Id)) { return; }
        SetBusy(true); string outcome;
        try { var work = WindowsTweaks.ChangeAsync(receipt, restore); _active = work; outcome = (await work).Evidence; }
        catch (Exception e) when (TuningError(e)) { outcome = "Chưa hoàn tất/xác minh. Không tự thử lại hoặc ghi đè trạng thái mới; xem Lịch sử để khôi phục."; }
        finally { _active = null; SetBusy(false); }
        await ReadTweaksAsync(); TweakStatus = outcome; TuningNotify();
    }
    internal async Task ReadPowerAsync()
    {
        if (!CanManage) { return; } SetBusy(true);
        try { var work = Task.Run(async () => (Plans: await PowerPlanTools.List(), Active: await PowerPlanTools.Active())); _active = work; var read = await work; SetPowerSnapshot(read.Plans, read.Active); PowerStatus = $"{PowerPlans.Count} gói do Windows cung cấp. Đây là gói nguồn, không đồng nghĩa Power Mode/OEM chế độ quạt."; }
        catch (Exception e) when (TuningError(e)) { PowerStatus = "Power Plan chưa đọc được; không tự nâng quyền hoặc tạo gói thay thế."; PowerPlans = []; _powerPlan = null; _powerActiveId = null; _powerReactivate = false; PowerCurrent = "Chưa xác minh"; }
        finally { _active = null; SetBusy(false); }
        await LoadHistoryAsync();
        try { PowerRecoveries = await Task.Run(() => PowerPlanTools.Pending(MaintenanceJournal.DefaultRoot)); PowerRecovery = PowerRecoveries.Count > 0 ? PowerRecoveries[0] : null; }
        catch (Exception e) when (TuningError(e)) { PowerRecoveries = []; PowerRecovery = null; }
        TuningNotify();
    }
    internal async Task ReadTuningRecoveriesAsync(Func<(IReadOnlyList<TweakReceipt> Tweaks, IReadOnlyList<PowerReceipt> Power)>? inspect = null)
    {
        if (!CanManage) { return; } TuningRecoveryStatus = "Đang đọc bản khôi phục…"; SetBusy(true); TuningNotify();
        try
        {
            var work = Task.Run(inspect ?? (() => (Tweaks: WindowsTweaks.Pending(MaintenanceJournal.DefaultRoot), Power: PowerPlanTools.Pending(MaintenanceJournal.DefaultRoot))));
            _active = work; var read = await work;
            TweakRecoveries = read.Tweaks; TweakRecovery = read.Tweaks.Count > 0 ? read.Tweaks[0] : null;
            PowerRecoveries = read.Power; PowerRecovery = read.Power.Count > 0 ? read.Power[0] : null;
            TuningRecoveryStatus = read.Tweaks.Count == 0 && read.Power.Count == 0
                ? "Không có bản khôi phục đã xác minh để hiển thị."
                : "Chỉ khôi phục khi cấu hình hiện tại còn khớp bản ghi.";
        }
        catch (Exception error) when (TuningError(error)) { TweakRecoveries = []; TweakRecovery = null; PowerRecoveries = []; PowerRecovery = null; TuningRecoveryStatus = "Chưa đọc được bản khôi phục. Bấm đọc lại; chưa thay đổi cấu hình."; }
        finally { _active = null; SetBusy(false); TuningNotify(); }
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
        if (!CanManage || !_journalAvailable || PowerPlan is not { } plan) { return null; }
        uint value = 0;
        if (PowerOperation != 0 && (!uint.TryParse(PowerTarget, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out value) || value < PowerSetting.Minimum || value > PowerSetting.Maximum)) { PowerStatus = "Giá trị chưa hợp lệ. Chọn hoặc nhập số trong phạm vi hiển thị; chưa thay đổi cấu hình."; TuningNotify(); return null; }
        if (PowerReactivate && !CanPowerReactivate) { _powerReactivate = false; TuningNotify(); return null; }
        var operation = PowerOperation; var setting = PowerSetting; var reactivate = PowerReactivate; SetBusy(true);
        try { var work = Task.Run(() => PowerPlanTools.Preview(plan.Id, operation == 0 ? "Switch" : "Setting", setting.Id, value, reactivate: reactivate)); _active = work; return await work; }
        catch (Exception e) when (TuningError(e)) { PowerStatus = PowerPreviewFailure(e); return null; }
        finally { _active = null; SetBusy(false); TuningNotify(); }
    }
    internal static string PowerPreviewFailure(Exception error) => error.Message switch
    {
        "PowerValueRejected" or "PowerValueUnchangedOrUnsupported" => "Giá trị đã đúng hoặc không phù hợp thông số đã chọn; chưa thay đổi cấu hình.",
        "SameActivePlanRequiredForReactivation" or "OtherPowerSettingsChanged" or "PowerPlanChangedDuringPreparation" => "Gói nguồn đã thay đổi hoặc không còn là gói đang dùng. Đọc lại trước khi xác nhận.",
        _ => "Chưa xác minh được lựa chọn nguồn điện. Đọc lại gói và thông số; chưa thay đổi cấu hình."
    };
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

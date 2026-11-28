using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nexalyt.Desktop;

internal sealed record PowerPlanRow(Guid Id, string Name) { public string Label => Name + " · " + Id.ToString("D"); }
internal sealed record PowerSetting(string Id, string Name, Guid Subgroup, Guid Setting, uint Minimum, uint Maximum, string Unit);
internal sealed record PowerSettingState(string Fingerprint, uint Ac, uint Dc);
internal sealed record PowerReceipt(int Version, string Operation, Guid Plan, Guid BeforeActive, string BeforePlanHash, string TargetHash, string SettingId, PowerSettingState? Before, uint After, DateTimeOffset At, bool InactiveOnly = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Reactivate = false)
{
    [System.Text.Json.Serialization.JsonIgnore] public string Label => Operation == "Switch" ? "Power Plan → " + Plan : PowerPlanTools.Setting(SettingId).Name + " · " + Plan;
}
// Fixed System32 powercfg commands, no shell, arbitrary executable, UAC, policy, driver or reboot.
internal static class PowerPlanTools
{
    internal const string Action = "Power Plan · áp dụng", RestoreAction = "Power Plan · khôi phục";
    private const string Marker = "NXPOWER1:";
    private const string GuidPattern = @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}";
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Process? _unconfirmed;
    private static readonly PowerSetting[] AcSettings = [
        new("cpu-max-ac", "Trạng thái bộ xử lý tối đa khi cắm điện", Guid.Parse("54533251-82be-4824-96c1-47b60b740d00"), Guid.Parse("bc5038f7-23e0-4960-96da-33abaf5935ec"), 1, 100, "%"),
        new("display-ac", "Tắt màn hình khi cắm điện", Guid.Parse("7516b95f-f776-4464-8c53-06167f40cc99"), Guid.Parse("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e"), 0, 7200, "giây · 0 = không tự tắt"),
        new("cpu-min-ac", "Trạng thái bộ xử lý tối thiểu khi cắm điện", Guid.Parse("54533251-82be-4824-96c1-47b60b740d00"), Guid.Parse("893dee8e-2bef-41e0-89c6-b55d0929964c"), 0, 100, "% · tăng có thể tăng điện/nhiệt; không được vượt mức tối đa"),
        new("cpu-boost-ac", "Expert · chính sách CPU Boost khi cắm điện", Guid.Parse("54533251-82be-4824-96c1-47b60b740d00"), Guid.Parse("be337238-0d82-4146-a960-4f3749d470c7"), 0, 6, "0 tắt · 1 bật · 2 aggressive · 3 efficient enabled · 4 efficient aggressive · 5 aggressive at guaranteed · 6 efficient aggressive at guaranteed; phụ thuộc CPU/OEM, có thể tăng nhiệt/giảm tốc độ"),
        new("sleep-ac", "Ngủ sau khi cắm điện và không hoạt động", Guid.Parse("238c9fa8-0aad-41ed-83f4-97be242c8f20"), Guid.Parse("29f6c1db-86da-48c5-9fdb-f2b67b1f44da"), 0, 14400, "giây · 0 = không tự ngủ; ảnh hưởng tác vụ dài, không thay hibernate"),
        new("usb-suspend-ac", "Expert · USB selective suspend khi cắm điện", Guid.Parse("2a737441-1930-4402-8d77-b2bebba308a3"), Guid.Parse("48e6b7a6-50f5-4782-a5d4-53bb8f07e226"), 0, 1, "0 tắt · 1 bật; mặc định nên giữ cấu hình Windows, chỉ đổi để điều tra thiết bị USB; có thể tăng điện năng khi tắt")
,
        new("pcie-link-ac", "Expert · tiết kiệm liên kết PCI Express khi cắm điện", Guid.Parse("501a4d13-42af-4429-9fd1-a8218c268e20"), Guid.Parse("ee12f906-d277-404b-b6da-e5fa1a576df5"), 0, 2, "0 tắt · 1 vừa · 2 tối đa; phụ thuộc thiết bị/firmware, tắt có thể tăng điện và nhiệt; không mặc định tăng FPS"),
        new("disk-idle-ac", "Tắt ổ đĩa sau khi không hoạt động và cắm điện", Guid.Parse("0012ee47-9041-4b5d-9b77-535fba8b1442"), Guid.Parse("6738e2c4-e8a5-4a42-b16a-e040e769756e"), 0, 7200, "giây · 0 = không tự tắt; chủ yếu ổ quay, thiết bị có thể bỏ qua, đánh thức ổ có độ trễ"),
        new("cpu-energy-ac", "Expert · ưu tiên tiết kiệm năng lượng CPU khi cắm điện", Guid.Parse("54533251-82be-4824-96c1-47b60b740d00"), Guid.Parse("36687f9e-e3a5-4dbf-b1dc-15eb381c6863"), 0, 100, "0 thiên hiệu năng · 100 thiên tiết kiệm; chỉ khi CPU/Windows cung cấp, OEM/Power Mode có thể ghi đè; không bảo đảm cải thiện hiệu năng"),
        new("cooling-ac", "Expert · chính sách làm mát khi cắm điện", Guid.Parse("54533251-82be-4824-96c1-47b60b740d00"), Guid.Parse("94d3a615-a899-4ac5-ae2b-e4d8f634367f"), 0, 1, "0 thụ động · 1 chủ động; chỉ là chính sách Windows, không điều khiển trực tiếp quạt; firmware/OEM có thể bỏ qua")
    ];
    internal static readonly PowerSetting[] Settings = [.. AcSettings, .. AcSettings.Select(setting => setting with { Id = setting.Id[..^2] + "dc", Name = setting.Name.Replace("khi cắm điện", "khi dùng pin", StringComparison.Ordinal) + " · DC" })];
    internal static bool Battery(string id) => id.EndsWith("-dc", StringComparison.Ordinal);
    internal static uint Value(PowerSettingState state, string id) => Battery(id) ? state.Dc : state.Ac;
    internal static uint Other(PowerSettingState state, string id) => Battery(id) ? state.Ac : state.Dc;
    internal static PowerSetting Setting(string id) => Settings.SingleOrDefault(s => s.Id == id) ?? throw new IOException("PowerSettingOutsideCatalog");
    private static async Task<string> Drain(StreamReader reader)
    {
        var text = new StringBuilder(); var buffer = new char[1024];
        while (await reader.ReadAsync(buffer) is var size && size > 0) { if (text.Length + size > 131072) { throw new IOException("PowerOutputLimit"); } text.Append(buffer, 0, size); }
        return text.ToString();
    }
    private static async Task<string> Run(params string[] arguments)
    {
        await Gate.WaitAsync(); Process? process = null; Task<string>? outputTask = null, errorTask = null;
        try
        {
            if (_unconfirmed is not null) { throw new IOException("PowerToolCleanupUnconfirmed_RestartRequired"); }
            var path = Path.Combine(Environment.SystemDirectory, "powercfg.exe"); WindowsRepair.ProtectedPath(path, false);
            using var lease = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) { throw new IOException("PowerToolReparseRejected"); }
            var start = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in arguments) { start.ArgumentList.Add(arg); }
            process = Process.Start(start) ?? throw new IOException("PowerToolStartFailed");
            var output = outputTask = Drain(process.StandardOutput); var error = errorTask = Drain(process.StandardError);
            var exited = await Task.Run(() => process.WaitForExit(10000));
            if (!exited) { throw new IOException("PowerToolTimedOut"); }
            await Task.WhenAll(output, error).WaitAsync(TimeSpan.FromSeconds(2));
            if (process.ExitCode != 0) { throw new IOException("Windows từ chối Power Plan; mã " + process.ExitCode.ToString(CultureInfo.InvariantCulture) + ". Không tự nâng quyền."); }
            return await output;
        }
        finally
        {
            try
            {
                if (process is not null)
                {
                    if (!process.WaitForExit(0)) { try { process.Kill(entireProcessTree: false); } catch (InvalidOperationException) when (process.WaitForExit(0)) { } }
                    if (!process.WaitForExit(2000)) { _unconfirmed = process; }
                    else
                    {
                        var drains = Task.WhenAll(outputTask ?? Task.FromResult(""), errorTask ?? Task.FromResult(""));
                        try { await drains.WaitAsync(TimeSpan.FromSeconds(2)); } catch (Exception e) when (drains.IsCompleted && e is not OutOfMemoryException) { }
                        process.StandardOutput.Dispose(); process.StandardError.Dispose(); process.Dispose();
                    }
                }
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or TimeoutException) { _unconfirmed = process; }
            finally { Gate.Release(); }
        }
    }
    internal static Guid ParseActive(string text)
    { var ids = Regex.Matches(text, GuidPattern).Select(m => Guid.Parse(m.Value)).Distinct().ToArray(); return ids.Length == 1 ? ids[0] : throw new IOException("PowerActiveUnverified"); }
    internal static IReadOnlyList<PowerPlanRow> ParseList(string text)
    {
        var rows = new List<PowerPlanRow>();
        foreach (var line in text.Split('\n'))
        {
            var match = Regex.Match(line, GuidPattern); if (!match.Success) { continue; }
            var name = line[(match.Index + match.Length)..].Trim().TrimEnd('*').Trim().Trim('(', ')');
            if (rows.Count >= 32 || name.Length > 150 || name.Any(char.IsControl) || rows.Any(p => p.Id == Guid.Parse(match.Value))) { throw new IOException("PowerListUnverified"); }
            rows.Add(new(Guid.Parse(match.Value), name));
        }
        return rows.Count > 0 ? rows : throw new IOException("PowerListUnavailable");
    }
    internal static Task<Guid> Active() => ActiveCore();
    private static async Task<Guid> ActiveCore() => ParseActive(await Run("/getactivescheme"));
    internal static async Task<IReadOnlyList<PowerPlanRow>> List() => ParseList(await Run("/list"));
    private static Task<string> Query(Guid plan, Guid? subgroup = null) => plan == Guid.Empty ? throw new IOException("PowerGuidRejected") : subgroup is { } group ? Run("/qh", plan.ToString("D"), group.ToString("D")) : Run("/query", plan.ToString("D"));
    private static async Task CheckCpuRange(Guid plan, string setting, uint value)
    {
        if (!setting.StartsWith("cpu-min-", StringComparison.Ordinal) && !setting.StartsWith("cpu-max-", StringComparison.Ordinal)) { return; }
        var other = await ReadSetting(plan, (setting.StartsWith("cpu-min-", StringComparison.Ordinal) ? "cpu-max-" : "cpu-min-") + (Battery(setting) ? "dc" : "ac"));
        if (setting.StartsWith("cpu-min-", StringComparison.Ordinal) ? value > Value(other, setting) : value < Value(other, setting)) { throw new IOException("Mức CPU tối thiểu không được vượt mức tối đa; đọc lại cả hai thông số."); }
    }
    internal static PowerSettingState ParseSetting(string text, PowerSetting setting)
    {
        var index = text.IndexOf(setting.Setting.ToString("D"), StringComparison.OrdinalIgnoreCase); if (index < 0) { throw new IOException("PowerSettingNotExposed"); }
        var section = text[(index + 36)..]; var next = Regex.Match(section, GuidPattern); if (next.Success) { section = section[..next.Index]; }
        var values = Regex.Matches(section, @"0x[0-9a-fA-F]{8}"); if (values.Count < 2) { throw new IOException("PowerSettingValuesUnverified"); }
        var ac = values[^2]; var dc = values[^1]; var selected = Battery(setting.Id) ? dc : ac; var fingerprint = section.Remove(selected.Index, selected.Length).Insert(selected.Index, Battery(setting.Id) ? "<DC>" : "<AC>").Replace("\r\n", "\n");
        return new(StartupManager.Hash(fingerprint), uint.Parse(ac.Value.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture), uint.Parse(dc.Value.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }
    internal static async Task<PowerSettingState> ReadSetting(Guid plan, string setting) => ParseSetting(await Query(plan, Setting(setting).Subgroup), Setting(setting));
    internal static string VerificationSignature(string text, PowerSetting setting)
    {
        var index = text.IndexOf(setting.Setting.ToString("D"), StringComparison.OrdinalIgnoreCase); if (index < 0) { throw new IOException("PowerSettingNotExposed"); }
        var start = index + 36; var section = text[start..]; var next = Regex.Match(section, GuidPattern); if (next.Success) { section = section[..next.Index]; }
        var values = Regex.Matches(section, @"0x[0-9a-fA-F]{8}"); if (values.Count < 2) { throw new IOException("PowerSettingValuesUnverified"); }
        var selected = Battery(setting.Id) ? values[^1] : values[^2]; return StartupManager.Hash(text.Remove(start + selected.Index, selected.Length).Insert(start + selected.Index, Battery(setting.Id) ? "<DC>" : "<AC>").Replace("\r\n", "\n"));
    }
    private static async Task<string> WholePlanSignature(Guid plan, string setting) => VerificationSignature(await Run("/qh", plan.ToString("D")), Setting(setting));
    internal static async Task<PowerReceipt> Preview(Guid plan, string operation, string setting, uint value, bool inactiveOnly = false, bool reactivate = false)
    {
        WindowsTweaks.NormalAccount(); var active = await Active();
        if (reactivate && operation != "Setting") { throw new IOException("Chỉ kích hoạt lại cùng gói khi sửa thông số của gói đang dùng."); }
        if (operation == "Switch") { if (plan == active) { throw new IOException("Gói này đang được dùng; không cần đổi."); } return new(1, operation, plan, active, StartupManager.Hash(await Query(active)), StartupManager.Hash(await Query(plan)), "", null, 0, DateTimeOffset.UtcNow); }
        if (operation != "Setting") { throw new IOException("PowerOperationRejected"); }
        var definition = Setting(setting); var before = await ReadSetting(plan, setting);
        var receipt = new PowerReceipt(1, operation, plan, active, reactivate ? await WholePlanSignature(plan, setting) : "", "", setting, before, value, DateTimeOffset.UtcNow, inactiveOnly, reactivate); Validate(receipt);
        if (value == Value(before, setting) || inactiveOnly && plan == active || Value(before, setting) < definition.Minimum || Value(before, setting) > definition.Maximum) { throw new IOException("PowerValueUnchangedOrUnsupported"); }
        await CheckCpuRange(plan, setting, value); return receipt;
    }
    internal static void Validate(PowerReceipt receipt)
    {
        if (receipt.Version != 1 || receipt.Plan == Guid.Empty || receipt.BeforeActive == Guid.Empty || receipt.At > DateTimeOffset.UtcNow.AddSeconds(10)) { throw new IOException("PowerReceiptRejected"); }
        if (receipt.Reactivate && (receipt.Operation != "Setting" || receipt.InactiveOnly || receipt.Plan != receipt.BeforeActive || receipt.BeforePlanHash.Length != 64)) { throw new IOException("SameActivePlanRequiredForReactivation"); }
        if (receipt.Operation == "Switch") { if (receipt.BeforePlanHash.Length != 64 || receipt.TargetHash.Length != 64 || receipt.Plan == receipt.BeforeActive || receipt.InactiveOnly) { throw new IOException("PowerSwitchRejected"); } }
        else if (receipt.Operation == "Setting") { var s = Setting(receipt.SettingId); if (receipt.Before is null || receipt.Before.Fingerprint.Length != 64 || receipt.After < s.Minimum || receipt.After > s.Maximum || receipt.After == Value(receipt.Before, receipt.SettingId) || Value(receipt.Before, receipt.SettingId) < s.Minimum || Value(receipt.Before, receipt.SettingId) > s.Maximum) { throw new IOException("PowerValueRejected"); } }
        else { throw new IOException("PowerOperationRejected"); }
    }
    internal static async Task<MaintenanceHistoryEntry> Change(PowerReceipt receipt, bool restore, string? ledger = null)
    {
        WindowsTweaks.NormalAccount(); Validate(receipt); if (!restore && DateTimeOffset.UtcNow - receipt.At > TimeSpan.FromMinutes(5)) { throw new IOException("PowerPreviewExpired"); }
        var evidence = Marker + JsonSerializer.Serialize(receipt);
        using var journal = new MaintenanceJournal(ledger ?? MaintenanceJournal.DefaultRoot, Guid.NewGuid(), restore ? RestoreAction : Action, StartupManager.Hash(evidence));
        var active = await Active();
        if (receipt.Operation == "Switch")
        {
            if (active != (restore ? receipt.Plan : receipt.BeforeActive) || StartupManager.Hash(await Query(receipt.BeforeActive)) != receipt.BeforePlanHash || StartupManager.Hash(await Query(receipt.Plan)) != receipt.TargetHash) { throw new IOException("PowerPlanChanged"); }
        }
        else
        {
            var current = await ReadSetting(receipt.Plan, receipt.SettingId);
            if (active != receipt.BeforeActive || receipt.InactiveOnly && active == receipt.Plan || current.Fingerprint != receipt.Before!.Fingerprint || Value(current, receipt.SettingId) != (restore ? receipt.After : Value(receipt.Before, receipt.SettingId)) || Other(current, receipt.SettingId) != Other(receipt.Before, receipt.SettingId)) { throw new IOException("PowerSettingChanged"); }
            if (receipt.Reactivate && await WholePlanSignature(receipt.Plan, receipt.SettingId) != receipt.BeforePlanHash) { throw new IOException("OtherPowerSettingsChanged"); }
        }
        journal.Append("Authorized", evidence); journal.Append("Started", evidence);
        try
        {
            if (receipt.Operation == "Switch") { await Run("/setactive", (restore ? receipt.BeforeActive : receipt.Plan).ToString("D")); if (await Active() != (restore ? receipt.BeforeActive : receipt.Plan)) { throw new IOException("PowerSwitchReadbackUnverified"); } }
            else
            {
                var s = Setting(receipt.SettingId); var target = restore ? Value(receipt.Before!, receipt.SettingId) : receipt.After;
                await CheckCpuRange(receipt.Plan, receipt.SettingId, target);
                await Run(Battery(receipt.SettingId) ? "/setdcvalueindex" : "/setacvalueindex", receipt.Plan.ToString("D"), s.Subgroup.ToString("D"), s.Setting.ToString("D"), target.ToString(CultureInfo.InvariantCulture));
                if (receipt.Reactivate)
                {
                    if (await Active() != receipt.Plan || await WholePlanSignature(receipt.Plan, receipt.SettingId) != receipt.BeforePlanHash) { throw new IOException("PowerPlanChangedBeforeReactivation"); }
                    await Run("/setactive", receipt.Plan.ToString("D")); journal.Append("ReactivatedSamePlan", evidence);
                }
                var after = await ReadSetting(receipt.Plan, receipt.SettingId);
                if (Value(after, receipt.SettingId) != (restore ? Value(receipt.Before!, receipt.SettingId) : receipt.After) || Other(after, receipt.SettingId) != Other(receipt.Before!, receipt.SettingId) || after.Fingerprint != receipt.Before!.Fingerprint || await Active() != receipt.BeforeActive) { throw new IOException("PowerReadbackUnverified"); }
                if (receipt.Reactivate && await WholePlanSignature(receipt.Plan, receipt.SettingId) != receipt.BeforePlanHash) { throw new IOException("OtherPowerSettingsChangedAfterReactivation"); }
            }
            journal.Append("Completed", evidence); return new(DateTimeOffset.UtcNow, restore ? RestoreAction : Action, "Completed", "Cấu hình đã đọc lại khớp; tác động hiệu năng chưa đo. " + receipt.Label);
        }
        catch { journal.Append("RecoveryRequired", evidence); throw; }
    }
    internal static IReadOnlyList<PowerReceipt> Pending(string root)
    {
        var restored = MaintenanceJournal.ReadRecords(root, RestoreAction).Where(r => r.State == "Completed").Select(r => r.Evidence).ToHashSet(StringComparer.Ordinal);
        return MaintenanceJournal.ReadRecords(root, Action).Where(r => r.State is "Started" or "Completed" or "RecoveryRequired" && r.Evidence.StartsWith(Marker, StringComparison.Ordinal) && !restored.Contains(r.Evidence)).Select(r => r.Evidence).Distinct(StringComparer.Ordinal).Select(e => JsonSerializer.Deserialize<PowerReceipt>(e[Marker.Length..]) ?? throw new IOException("PowerHistoryInvalid")).Where(r => { Validate(r); return true; }).ToArray();
    }
}

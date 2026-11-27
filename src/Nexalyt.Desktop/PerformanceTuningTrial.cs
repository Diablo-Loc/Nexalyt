using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

// Explicit development role only; no user preference key and no active-plan activation.
internal static class PerformanceTuningTrial
{
    internal static async Task RunAsync(string trialText, string planText)
    {
        WindowsTweaks.NormalAccount();
        if (!Guid.TryParseExact(trialText, "N", out var trial) || !Guid.TryParseExact(planText, "D", out var plan)) { throw new IOException("OwnedTuningTrialGuidRequired"); }
        var active = await PowerPlanTools.Active(); var plans = await PowerPlanTools.List();
        if (active == plan || plans.Single(p => p.Id == plan).Name != "Nexalyt owned tuning trial " + plan.ToString("N")) { throw new IOException("OwnedInactivePlanRequired"); }
        var preview = "Chỉ thử trên mục tự tạo:\n\n" + string.Join("\n", WindowsTweaks.Catalog.Select(t => "• " + t.Name)) +
            "\n\nVà các thông số AC được Windows cung cấp trên bản sao Power Plan không kích hoạt.\n\n" +
            "Không ghi khóa Windows thật, không đổi gói đang dùng, không nâng quyền. Lưu nhật ký thật, đọc lại và khôi phục từng mục. Nếu lỗi, giữ bằng chứng và mục chưa khôi phục.\n\nTiếp tục lượt thử riêng?";
        if (MessageBox.Show(preview, "Nexalyt · xem trước lượt kiểm chứng 05D", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) { return; }
        var reportPath = Path.Combine(Path.GetTempPath(), "Nexalyt-05D-" + trial.ToString("N") + ".json");
        using var report = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        var watch = Stopwatch.StartNew(); var events = new List<string>(); var state = "Unverified"; var restoredAll = false;
        var path = @"Software\Nexalyt.Tests\Tuning-" + trial.ToString("N");
        await Task.Run(async () =>
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using var already = root.OpenSubKey(path); if (already is not null) { throw new IOException("OwnedTrialKeyAlreadyExists"); }
            using var owned = root.CreateSubKey(path, true); owned.SetValue("Control", trial.ToString("N"), RegistryValueKind.String);
            try
            {
                var index = 0;
                foreach (var definition in WindowsTweaks.Catalog)
                {
                    if (watch.Elapsed > TimeSpan.FromMinutes(2)) { throw new IOException("OwnedTrialBudgetReached"); }
                    using var key = owned.CreateSubKey(definition.Id, true); key.SetValue("Control", "keep", RegistryValueKind.String);
                    if (index % 3 != 0) { key.SetValue(definition.ValueName, index % 2, RegistryValueKind.DWord); } index++;
                    var before = WindowsTweaks.ReadCore(key, definition.ValueName);
                    var receipt = new TweakReceipt(1, definition.Id, before, before.Value == 1 ? 0 : 1, DateTimeOffset.UtcNow);
                    try
                    {
                        Require(WindowsTweaks.Change(receipt, false, ownedFixture: key));
                        if (!WindowsTweaks.Pending(MaintenanceJournal.DefaultRoot).Contains(receipt)) { throw new IOException("DurableTweakReceiptMissing"); }
                        Require(WindowsTweaks.Change(receipt, true, ownedFixture: key));
                        var after = WindowsTweaks.ReadCore(key, definition.ValueName);
                        if (after != before || (string?)key.GetValue("Control") != "keep") { throw new IOException("OwnedTweakRestoreMismatch"); }
                        events.Add(definition.Id + ": applied, durable receipt reopened, exact original restored; control preserved");
                    }
                    catch
                    {
                        // Retry only state-matched recovery on the same held owned key, never reapply.
                        var now = WindowsTweaks.ReadCore(key, definition.ValueName);
                        if (now.Value == receipt.After && now.Exists && now.Identity == receipt.Before.Identity) { Require(WindowsTweaks.Change(receipt, true, ownedFixture: key)); }
                        throw;
                    }
                }
                foreach (var setting in PowerPlanTools.Settings)
                {
                    if (watch.Elapsed > TimeSpan.FromMinutes(2)) { throw new IOException("OwnedTrialBudgetReached"); }
                    PowerSettingState before;
                    try { before = await PowerPlanTools.ReadSetting(plan, setting.Id); }
                    catch (IOException) { events.Add(setting.Id + ": not exposed/readable; skipped, no write"); continue; }
                    var target = before.Ac == setting.Minimum ? Math.Min(setting.Minimum + 1, setting.Maximum) : setting.Minimum;
                    if (setting.Id == "cpu-max-ac") { var min = await PowerPlanTools.ReadSetting(plan, "cpu-min-ac"); target = before.Ac == 100 ? Math.Max(min.Ac, 99u) : 100u; }
                    var receipt = await PowerPlanTools.Preview(plan, "Setting", setting.Id, target, inactiveOnly: true);
                    try
                    {
                        Require(await PowerPlanTools.Change(receipt, false));
                        if (!PowerPlanTools.Pending(MaintenanceJournal.DefaultRoot).Contains(receipt)) { throw new IOException("DurablePowerReceiptMissing"); }
                        Require(await PowerPlanTools.Change(receipt, true));
                        if (await PowerPlanTools.ReadSetting(plan, setting.Id) != before || await PowerPlanTools.Active() != active) { throw new IOException("OwnedPowerRestoreMismatch"); }
                        events.Add(setting.Id + ": AC applied/restored; DC and active plan unchanged; durable receipt reopened");
                    }
                    catch
                    {
                        var now = await PowerPlanTools.ReadSetting(plan, setting.Id);
                        if (now.Ac == receipt.After && now.Fingerprint == before.Fingerprint && now.Dc == before.Dc) { Require(await PowerPlanTools.Change(receipt, true)); }
                        throw;
                    }
                }
                if ((string?)owned.GetValue("Control") != trial.ToString("N") || await PowerPlanTools.Active() != active) { throw new IOException("OwnedTrialControlChanged"); }
                restoredAll = true; state = events.Any(e => e.Contains(": not exposed/readable", StringComparison.Ordinal)) ? "CompletedWithSkippedSources" : "Completed";
            }
            catch (Exception e) when (e is not OutOfMemoryException) { state = "UnverifiedOrRecoveryRequired"; events.Add(e.GetType().Name + ": " + e.Message); }
            finally
            {
                owned.Close();
                if (restoredAll) { root.DeleteSubKeyTree(path, false); events.Add("Only owned Registry fixture removed after complete restoration"); }
                var payload = new { State = state, RestoredAll = restoredAll, OwnedPreferencesOnly = true, Trial = trial, Plan = plan, ActiveBefore = active, ElapsedSeconds = watch.Elapsed.TotalSeconds, Events = events };
                var bytes = JsonSerializer.SerializeToUtf8Bytes(payload);
                await report.WriteAsync(bytes); report.Flush(true);
            }
        });
        MessageBox.Show(state + "\n\n" + events.Count.ToString(CultureInfo.CurrentCulture) + " kết quả đã lưu. Không đổi cấu hình Windows đang dùng.\n\n" + reportPath,
            "Nexalyt · kết quả kiểm chứng 05D", MessageBoxButton.OK, state == "Completed" ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }
    private static void Require(MaintenanceHistoryEntry entry) { if (entry.State != "Completed") { throw new IOException("OwnedTrialWriteUnverified"); } }
}

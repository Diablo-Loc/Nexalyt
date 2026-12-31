using System.IO;
using Microsoft.Win32;
using Nexalyt.Desktop;
using System.Windows.Controls;
using System.Windows.Data;

namespace Nexalyt.Tests;

[TestClass]
public sealed class PerformanceTuningTests
{
    private static readonly string[] BoostChoices = ["0", "1", "2", "3", "4", "5", "6"];
    [TestMethod]
    public async Task RecoveryReadDistinguishesNotReadEmptyAndUnavailableWithoutHostLookup()
    {
        using var model = new MaintenanceViewModel();
        StringAssert.Contains(model.TuningRecoveryStatus, "để kiểm tra");
        await model.ReadTuningRecoveriesAsync(() => ([], []));
        StringAssert.Contains(model.TuningRecoveryStatus, "Không có bản khôi phục đã xác minh");
        await model.ReadTuningRecoveriesAsync(() => throw new IOException("Supplied journal read failure"));
        StringAssert.Contains(model.TuningRecoveryStatus, "Chưa đọc được");
        Assert.IsFalse(model.TuningRecoveryStatus.Contains("Không có", StringComparison.Ordinal));
        Assert.IsFalse(model.CanTweakRestore); Assert.IsFalse(model.CanPowerRestore);
        Assert.IsTrue(model.CanManage);
    }
    [DoNotParallelize] // Changing the shared UI language notifies every live maintenance model on this thread.
    [STATestMethod]
    public void AuthoredSettingNamesTranslateWhileAnActualPlanNameRemainsUntouched()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        try
        {
            UiText.SetLanguage("en");
            var definition = WindowsTweaks.Definition("file-extensions");
            var authored = new TextBlock { DataContext = new TweakRow(definition, new(true, 0, new string('A', 64), "Supplied")) };
            authored.SetBinding(TextBlock.TextProperty, new Binding("Definition.Name")); UiText.Localize(authored);
            Assert.AreNotEqual(definition.Name, authored.Text);
            Assert.AreEqual(UiText.Translate(definition.Name), authored.Text);
            var opaque = new TextBlock { DataContext = new PowerPlanRow(Guid.NewGuid(), "Nguồn điện") };
            opaque.SetBinding(TextBlock.TextProperty, new Binding("Name")); UiText.Localize(opaque);
            Assert.AreEqual("Nguồn điện", opaque.Text, "An actual user-named power plan is metadata, not authored UI copy.");
            using var model = new MaintenanceViewModel(); model.SetTweakRows([new(definition, new(true, 0, new string('A', 64), "Supplied"))]);
            model.TweakFilter = "Hide extensions"; Assert.AreEqual("file-extensions", model.VisibleTweakRows.Single().Definition.Id);
        }
        finally { UiText.SetLanguage(language); }
    }
    [TestMethod]
    public void ChangingPowerSettingClearsAnOldTargetAndExposesItsActualBounds()
    {
        using var model = new MaintenanceViewModel();
        var active = new PowerPlanRow(Guid.NewGuid(), "Supplied active plan");
        model.SetPowerSnapshot([active], active.Id); model.PowerOperation = 1;
        model.PowerTarget = "100"; Assert.IsTrue(model.CanPowerPreview);
        var changed = new HashSet<string?>(); model.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        model.PowerSetting = PowerPlanTools.Setting("cpu-boost-ac");
        Assert.AreEqual("", model.PowerTarget); Assert.IsFalse(model.CanPowerPreview);
        CollectionAssert.AreEqual(BoostChoices, model.PowerChoices.ToArray());
        StringAssert.Contains(model.PowerInputHint, "0–6");
        Assert.IsTrue(changed.Contains(nameof(model.PowerTarget))); Assert.IsTrue(changed.Contains(nameof(model.CanPowerPreview)));
        foreach (var setting in model.PowerSettings)
        {
            model.PowerSetting = setting;
            model.PowerTarget = setting.Minimum.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.IsTrue(model.PowerInputValid, setting.Id + " minimum must be selectable.");
            model.PowerTarget = setting.Maximum.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.IsTrue(model.PowerInputValid, setting.Id + " maximum must be selectable.");
            model.PowerTarget = ((ulong)setting.Maximum + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.IsFalse(model.PowerInputValid, setting.Id + " must reject values above its range.");
            if (setting.Maximum <= 6)
            { Assert.AreEqual((int)(setting.Maximum - setting.Minimum + 1), model.PowerChoices.Count); }
            else { Assert.IsEmpty(model.PowerChoices); }
            StringAssert.Contains(model.PowerInputHint, PowerPlanTools.Battery(setting.Id) ? "DC" : "AC");
        }
    }

    [TestMethod]
    public void PowerReactivationRequiresEditingTheSuppliedActivePlanAndResetsOnScopeChanges()
    {
        using var model = new MaintenanceViewModel();
        var active = new PowerPlanRow(Guid.NewGuid(), "Supplied active"); var inactive = new PowerPlanRow(Guid.NewGuid(), "Supplied inactive");
        model.SetPowerSnapshot([active, inactive], active.Id);
        Assert.IsFalse(model.CanPowerReactivate); model.PowerReactivate = true; Assert.IsFalse(model.PowerReactivate);
        model.PowerOperation = 1; Assert.IsTrue(model.CanPowerReactivate);
        model.PowerReactivate = true; Assert.IsTrue(model.PowerReactivate);
        model.PowerPlan = inactive; Assert.IsFalse(model.PowerReactivate); Assert.IsFalse(model.CanPowerReactivate);
        model.PowerReactivate = true; Assert.IsFalse(model.PowerReactivate);
        model.PowerPlan = active; model.PowerReactivate = true; Assert.IsTrue(model.PowerReactivate);
        model.PowerOperation = 0; Assert.IsFalse(model.PowerReactivate); Assert.IsFalse(model.CanPowerReactivate);
        model.PowerOperation = 2; Assert.AreEqual(0, model.PowerOperation);
        model.PowerOperation = 1; model.PowerReactivate = true;
        model.SetPowerSnapshot([active, inactive], inactive.Id);
        Assert.IsFalse(model.PowerReactivate); Assert.AreEqual(inactive, model.PowerPlan);
    }

    [TestMethod]
    public async Task InvalidPowerInputReturnsBeforeAnyWindowsToolCanRun()
    {
        using var model = new MaintenanceViewModel();
        Assert.IsNull(await model.PreviewPowerAsync());
        var supplied = new PowerPlanRow(Guid.NewGuid(), "Supplied only; no host lookup");
        model.SetPowerSnapshot([supplied], supplied.Id); model.PowerOperation = 1;
        model.PowerSetting = PowerPlanTools.Setting("cpu-boost-ac");
        foreach (var input in new[] { "", "100", "7", "-1", "+1", "1.5", "not a number", "4294967296" })
        {
            model.PowerTarget = input;
            Assert.IsFalse(model.CanPowerPreview, input);
            Assert.IsNull(await model.PreviewPowerAsync(), input);
            Assert.IsFalse(model.IsWorking); StringAssert.Contains(model.PowerStatus, "chưa thay đổi cấu hình");
        }
        Assert.AreEqual(supplied, model.PowerPlan);
    }

    [TestMethod]
    public void PowerPreviewFailuresExplainTheNextStepWithoutExposingInternalCodesOrPaths()
    {
        foreach (var code in new[] { "PowerValueRejected", "PowerValueUnchangedOrUnsupported", "SameActivePlanRequiredForReactivation", "OtherPowerSettingsChanged", "PowerPlanChangedDuringPreparation", @"UnknownFailure C:\SuppliedPrivatePath\account.txt" })
        {
            var message = MaintenanceViewModel.PowerPreviewFailure(new IOException(code));
            Assert.IsTrue(message.Length > 30); Assert.IsFalse(message.Contains(code, StringComparison.Ordinal));
            Assert.IsFalse(message.Contains(@"C:\", StringComparison.Ordinal));
        }
        var known = MaintenanceViewModel.PowerPreviewFailure(new IOException("PowerValueRejected"));
        StringAssert.Contains(known, "Giá trị");
        StringAssert.Contains(MaintenanceViewModel.PowerPreviewFailure(new IOException("OtherPowerSettingsChanged")), "Đọc lại");
    }

    [TestMethod]
    public void BatteryPowerParserMasksDcAndRetainsAcAndLegacyAcSemantics()
    {
        var setting = PowerPlanTools.Setting("cpu-max-dc");
        var source = setting.Setting + "\nMinimum 0x00000001\nMaximum 0x00000064\nAC 0x00000064\nDC 0x00000032";
        var original = PowerPlanTools.ParseSetting(source, setting);
        var changed = PowerPlanTools.ParseSetting(source.Replace("DC 0x00000032", "DC 0x00000031", StringComparison.Ordinal), setting);
        Assert.AreEqual(50u, PowerPlanTools.Value(original, setting.Id)); Assert.AreEqual(100u, PowerPlanTools.Other(original, setting.Id));
        Assert.AreEqual(original.Fingerprint, changed.Fingerprint);
        Assert.AreEqual(PowerPlanTools.VerificationSignature(source, setting), PowerPlanTools.VerificationSignature(source.Replace("DC 0x00000032", "DC 0x00000031", StringComparison.Ordinal), setting));
        Assert.AreNotEqual(original.Fingerprint, PowerPlanTools.ParseSetting(source.Replace("AC 0x00000064", "AC 0x00000063", StringComparison.Ordinal), setting).Fingerprint);
        var receipt = new PowerReceipt(1, "Setting", Guid.NewGuid(), Guid.NewGuid(), "", "", setting.Id, original, 49, DateTimeOffset.UtcNow, true);
        PowerPlanTools.Validate(receipt); Assert.Throws<IOException>(() => PowerPlanTools.Validate(receipt with { After = 101 }));
    }
    [TestMethod]
    public void EffectProposalRequiresOriginalValueAndDoesNotRaiseAnExistingCpuLimit()
    {
        var visual = new TweakRow(WindowsTweaks.Definition("file-extensions"), new(true, 0, new string('A', 64), "Supplied only"));
        var plan = new PowerPlanRow(Guid.NewGuid(), "Supplied plan");
        var proposal = MaintenanceViewModel.VerificationPreview(visual, plan, new("max", 100, 100), new("min", 5, 5), DateTimeOffset.UtcNow);
        StringAssert.Contains(proposal, "100% → 50%");
        StringAssert.Contains(proposal, "không phải xung hiệu dụng");
        var blocked = MaintenanceViewModel.VerificationPreview(visual, plan, new("max", 80, 100), new("min", 5, 5), DateTimeOffset.UtcNow);
        StringAssert.Contains(blocked, "Không đề nghị đổi CPU");
        blocked = MaintenanceViewModel.VerificationPreview(visual with { State = visual.State with { Exists = false, Value = null } }, plan, new("max", 100, 100), new("min", 60, 5), DateTimeOffset.UtcNow);
        StringAssert.Contains(blocked, "Không đề nghị đổi đuôi tệp");
        StringAssert.Contains(blocked, "Không đề nghị đổi CPU");
    }
    [TestMethod]
    public void ReadOnlyValueRemainsVisibleButCannotAuthorizeWriteOrRecovery()
    {
        var path = @"Software\Nexalyt.Tests\Tuning-" + Guid.NewGuid().ToString("N");
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        try
        {
            using var key = root.CreateSubKey(path, true); var definition = WindowsTweaks.Definition("background-apps");
            var missing = WindowsTweaks.ReadWithoutWriteAdmission(key, definition.ValueName, "Fixture write denied");
            Assert.IsTrue(missing.Readable); Assert.IsFalse(missing.Exists); Assert.IsFalse(missing.Supported);
            key.SetValue(definition.ValueName, 0, RegistryValueKind.DWord);
            var state = WindowsTweaks.ReadWithoutWriteAdmission(key, definition.ValueName, "Fixture write denied");
            Assert.AreEqual(0, state.Value); Assert.IsTrue(state.Readable); Assert.IsFalse(state.Supported);
            var receipt = new TweakReceipt(1, definition.Id, state, 1, DateTimeOffset.UtcNow);
            Assert.Throws<IOException>(() => WindowsTweaks.ChangeCore(key, definition.ValueName, receipt, false));
            Assert.Throws<IOException>(() => WindowsTweaks.ChangeCore(key, definition.ValueName, receipt, true));
            Assert.AreEqual(0, key.GetValue(definition.ValueName));
            using var model = new MaintenanceViewModel(); model.SetTweakRows([new(definition, state)]); model.TweakSelected = model.VisibleTweakRows[0];
            Assert.IsFalse(model.CanTweakApply); Assert.IsNull(model.PreviewTweak()); Assert.IsTrue(model.CanOpenBackgroundSettings);
        }
        finally { if (path.StartsWith(@"Software\Nexalyt.Tests\Tuning-", StringComparison.Ordinal)) { root.DeleteSubKeyTree(path, false); } }
    }
    [STATestMethod]
    public void SelectingAndFilteringTwowayBoundRowsDoesNotRecreateItemsOrLoop()
    {
        using var model = new MaintenanceViewModel();
        var rows = WindowsTweaks.Catalog.Select(d => new TweakRow(d, new TweakState(true, 0, new string('A', 64), "Fixture only"))).ToArray();
        model.SetTweakRows(rows);
        var grid = new DataGrid { DataContext = model, AutoGenerateColumns = false };
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.VisibleTweakRows)));
        grid.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(model.TweakSelected)) { Mode = BindingMode.TwoWay });
        var items = grid.ItemsSource; var changes = 0;
        model.PropertyChanged += (_, _) => { if (++changes > 200) { throw new InvalidOperationException("Binding notification loop"); } };
        grid.SelectedItem = rows[0]; Assert.AreEqual(rows[0], model.TweakSelected); Assert.AreSame(items, grid.ItemsSource);
        model.PowerPlan = new(Guid.NewGuid(), "Fixture"); Assert.AreEqual(rows[0], grid.SelectedItem); Assert.AreSame(items, grid.ItemsSource);
        model.TweakFilter = "no-such-preference"; Assert.AreEqual(0, grid.Items.Count); Assert.IsNull(model.TweakSelected);
        model.TweakFilter = "EnableTransparency"; Assert.AreEqual(1, grid.Items.Count);
        grid.SelectedItem = rows.Single(r => r.Definition.Id == "transparency"); Assert.AreEqual("transparency", model.TweakSelected?.Definition.Id);
    }
    [TestMethod]
    public void ExpandedPreferencesRestorePresentValuesAndPreserveControl()
    {
        var id = Guid.NewGuid().ToString("N"); var path = @"Software\Nexalyt.Tests\Tuning-" + id;
        var ledger = SafeCleanerTests.CreateFixture();
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        try
        {
            using var key = root.CreateSubKey(path, true); key.SetValue("Control", "untouched", RegistryValueKind.String);
            foreach (var definition in WindowsTweaks.Catalog)
            {
                var original = definition.Options[1].Value; var target = definition.Options[0].Value;
                key.SetValue(definition.ValueName, definition.StringValue ? original.ToString(System.Globalization.CultureInfo.InvariantCulture) : (object)original, definition.StringValue ? RegistryValueKind.String : RegistryValueKind.DWord);
                var before = WindowsTweaks.ReadCore(key, definition.ValueName, definition);
                var receipt = new TweakReceipt(1, definition.Id, before, target, DateTimeOffset.UtcNow);
                Assert.AreEqual("Completed", WindowsTweaks.Change(receipt, false, ledger, key).State);
                Assert.AreEqual("Completed", WindowsTweaks.Change(receipt, true, ledger, key).State);
                Assert.AreEqual(before, WindowsTweaks.ReadCore(key, definition.ValueName, definition));
                Assert.AreEqual("untouched", key.GetValue("Control"));
            }
            Assert.AreEqual(0, WindowsTweaks.Pending(ledger).Count);
        }
        finally
        {
            if (path.StartsWith(@"Software\Nexalyt.Tests\Tuning-", StringComparison.Ordinal)) { root.DeleteSubKeyTree(path, false); }
            if (Directory.Exists(ledger)) { SafeCleanerTests.RemoveFixture(ledger); }
        }
    }
    [TestMethod]
    public void NumericStringRoundtripPreservesExactOriginalAndRefusesWrongTypeOrConflicts()
    {
        var path = @"Software\Nexalyt.Tests\Tuning-" + Guid.NewGuid().ToString("N");
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        try
        {
            using var key = root.CreateSubKey(path, true); var definition = WindowsTweaks.Definition("keyboard-delay");
            key.SetValue("Control", "keep", RegistryValueKind.String);
            key.SetValue(definition.ValueName, "003", RegistryValueKind.String);
            var before = WindowsTweaks.ReadCore(key, definition.ValueName, definition);
            var receipt = new TweakReceipt(1, definition.Id, before, 1, DateTimeOffset.UtcNow);
            WindowsTweaks.ChangeCore(key, definition.ValueName, receipt, false);
            Assert.AreEqual("1", key.GetValue(definition.ValueName));
            key.SetValue(definition.ValueName, "01", RegistryValueKind.String);
            Assert.Throws<IOException>(() => WindowsTweaks.ChangeCore(key, definition.ValueName, receipt, true));
            key.SetValue(definition.ValueName, "1", RegistryValueKind.String);
            WindowsTweaks.ChangeCore(key, definition.ValueName, receipt, true);
            Assert.AreEqual("003", key.GetValue(definition.ValueName));
            Assert.AreEqual(RegistryValueKind.String, key.GetValueKind(definition.ValueName));
            Assert.AreEqual("keep", key.GetValue("Control"));
            key.SetValue(definition.ValueName, 3, RegistryValueKind.DWord);
            Assert.IsFalse(WindowsTweaks.ReadCore(key, definition.ValueName, definition).Supported);
            key.SetValue(definition.ValueName, "4", RegistryValueKind.String);
            Assert.IsFalse(WindowsTweaks.ReadCore(key, definition.ValueName, definition).Supported);
            Assert.Throws<IOException>(() => WindowsTweaks.Validate(receipt with { After = 4 }));
            Assert.Throws<IOException>(() => WindowsTweaks.ChangeCore(key, "Control", receipt, false));
            key.DeleteValue(definition.ValueName);
            var absent = WindowsTweaks.ReadCore(key, definition.ValueName, definition);
            var absentReceipt = new TweakReceipt(1, definition.Id, absent, 2, DateTimeOffset.UtcNow);
            WindowsTweaks.ChangeCore(key, definition.ValueName, absentReceipt, false);
            WindowsTweaks.ChangeCore(key, definition.ValueName, absentReceipt, true);
            Assert.IsFalse(key.GetValueNames().Contains(definition.ValueName));
        }
        finally { root.DeleteSubKeyTree(path, false); }
    }
    [TestMethod]
    public void MultiValueLabelsAndPreviewMappingUseActualValuesAndLegacyReceiptsRemainStable()
    {
        var definition = WindowsTweaks.Definition("hidden-files");
        using var model = new MaintenanceViewModel();
        var row = new TweakRow(definition, new(true, 2, new string('A', 64), "Supplied"));
        model.SetTweakRows([row]); model.TweakSelected = row;
        Assert.AreEqual(1, model.TweakTarget); StringAssert.Contains(model.TweakTargets[0], "Hiện");
        Assert.AreEqual(1, definition.Options[0].Value); StringAssert.Contains(row.Display, "Ẩn");
        var choices = model.TweakTargets; model.PowerPlan = new(Guid.NewGuid(), "Supplied"); Assert.AreSame(choices, model.TweakTargets);
        model.TweakFilter = "none-such"; Assert.AreEqual(0, model.TweakTargets.Count); Assert.AreEqual(-1, model.TweakTarget);
        var old = new TweakReceipt(1, "game-mode", new(true, 0, new string('A', 64), "Supplied"), 1, DateTimeOffset.UtcNow);
        var serialized = System.Text.Json.JsonSerializer.Serialize(old);
        Assert.IsFalse(serialized.Contains("StringValue", StringComparison.Ordinal));
        Assert.IsFalse(serialized.Contains("RawValue", StringComparison.Ordinal));
        StringAssert.Contains(old.Before.Display, "Tắt (0)");
        WindowsTweaks.Validate(System.Text.Json.JsonSerializer.Deserialize<TweakReceipt>(serialized)!);
        Assert.AreEqual(WindowsTweaks.Catalog.Length, WindowsTweaks.Catalog.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count());
        foreach (var item in WindowsTweaks.Catalog) { Assert.IsTrue(item.Options.Count >= 2); Assert.AreEqual(item.Options.Count, item.Options.Select(c => c.Value).Distinct().Count()); }
    }
    [TestMethod]
    public void PreferenceSearchAcceptsVietnameseWithoutAccentsAndNotifiesPlaceholder()
    {
        using var model = new MaintenanceViewModel();
        model.SetTweakRows(WindowsTweaks.Catalog.Select(d => new TweakRow(d, new(false, null, "", "Supplied"))).ToArray());
        var notified = false;
        model.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(model.TweakFilter)) { notified = true; } };
        model.TweakFilter = "toc do lap phim";
        Assert.IsTrue(notified); Assert.AreEqual("keyboard-speed", model.VisibleTweakRows.Single().Definition.Id);
        model.TweakFilter = "  KeyboardDelay  "; Assert.AreEqual("keyboard-delay", model.VisibleTweakRows.Single().Definition.Id);
        model.TweakFilter = "Quyen rieng tu"; Assert.IsTrue(model.VisibleTweakRows.Count > 0); Assert.IsTrue(model.VisibleTweakRows.All(row => row.Definition.Group == "Quyền riêng tư"));
        model.TweakFilter = ""; Assert.AreEqual(WindowsTweaks.Catalog.Length, model.VisibleTweakRows.Count);
    }
    [TestMethod]
    public async Task ExplicitOwnedInactivePlanRoundtrip()
    {
        var supplied = Environment.GetEnvironmentVariable("NEXALYT_OWNED_TUNING_PLAN");
        if (string.IsNullOrEmpty(supplied)) { Assert.Inconclusive("Explicit owned inactive plan required; no real plan is changed by ordinary tests."); }
        var plan = Guid.Parse(supplied);
        var active = await PowerPlanTools.Active(); Assert.AreNotEqual(active, plan);
        var rows = await PowerPlanTools.List();
        Assert.AreEqual("Nexalyt owned tuning trial " + plan.ToString("N"), rows.Single(p => p.Id == plan).Name);
        var ledger = SafeCleanerTests.CreateFixture();
        var before = await PowerPlanTools.ReadSetting(plan, "cpu-max-ac");
        var receipt = await PowerPlanTools.Preview(plan, "Setting", "cpu-max-ac", before.Ac == 100 ? 99u : 100u, inactiveOnly: true);
        try
        {
            Assert.AreEqual("Completed", (await PowerPlanTools.Change(receipt, false, ledger)).State);
            Assert.AreEqual(receipt, PowerPlanTools.Pending(ledger).Single());
            Assert.AreEqual(active, await PowerPlanTools.Active());
            Assert.AreEqual("Completed", (await PowerPlanTools.Change(receipt, true, ledger)).State);
            Assert.AreEqual(before, await PowerPlanTools.ReadSetting(plan, "cpu-max-ac"));
            Assert.AreEqual(active, await PowerPlanTools.Active());
            Assert.AreEqual(0, PowerPlanTools.Pending(ledger).Count);
        }
        finally
        {
            // Preserve the ledger if apply/restore was interrupted; controller owns plan cleanup.
            if (Directory.Exists(ledger) && PowerPlanTools.Pending(ledger).Count == 0) { SafeCleanerTests.RemoveFixture(ledger); }
        }
    }
    [TestMethod]
    public void OwnedRegistryRoundtripPreservesAbsentOriginalAndRejectsExternalChanges()
    {
        var id = Guid.NewGuid().ToString("N"); var path = @"Software\Nexalyt.Tests\Tuning-" + id;
        var ledger = SafeCleanerTests.CreateFixture();
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        try
        {
            using var key = root.CreateSubKey(path, true); var definition = WindowsTweaks.Definition("game-mode");
            key.SetValue("Control", "untouched", RegistryValueKind.String);
            var before = WindowsTweaks.ReadCore(key, definition.ValueName); Assert.IsFalse(before.Exists); Assert.IsTrue(before.Supported);
            var receipt = new TweakReceipt(1, definition.Id, before, 1, DateTimeOffset.UtcNow);
            Assert.AreEqual("Completed", WindowsTweaks.Change(receipt, false, ledger, key).State);
            Assert.AreEqual(receipt, WindowsTweaks.Pending(ledger).Single());
            key.SetValue(definition.ValueName, 0, RegistryValueKind.DWord);
            Assert.Throws<IOException>(() => WindowsTweaks.Change(receipt, true, ledger, key));
            Assert.AreEqual(0, key.GetValue(definition.ValueName)); key.SetValue(definition.ValueName, 1, RegistryValueKind.DWord);
            Assert.AreEqual("Completed", WindowsTweaks.Change(receipt, true, ledger, key).State);
            Assert.IsFalse(key.GetValueNames().Contains(definition.ValueName)); Assert.AreEqual("untouched", key.GetValue("Control"));
            Assert.AreEqual(0, WindowsTweaks.Pending(ledger).Count);
            key.SetValue(definition.ValueName, "1", RegistryValueKind.String); Assert.IsFalse(WindowsTweaks.ReadCore(key, definition.ValueName).Supported);
            Assert.Throws<IOException>(() => WindowsTweaks.Validate(receipt with { After = 2 }));
            Assert.Throws<IOException>(() => WindowsTweaks.Definition("disable-defender"));
        }
        finally
        {
            if (path.StartsWith(@"Software\Nexalyt.Tests\Tuning-", StringComparison.Ordinal)) { root.DeleteSubKeyTree(path, false); }
            if (Directory.Exists(ledger)) { SafeCleanerTests.RemoveFixture(ledger); }
        }
    }
    [TestMethod]
    public void PowerParserUsesSelectedSettingAndPreservesDcAndOtherMetadata()
    {
        var setting = PowerPlanTools.Settings[0];
        var text = "Windows localisé " + setting.Setting + "\nMinimum 0x00000001\nMaximum 0x00000064\nAC 0x00000064\nDC 0x00000032\nOther " + Guid.NewGuid() + "\nAC 0x00000000\nDC 0x00000000";
        var before = PowerPlanTools.ParseSetting(text, setting); Assert.AreEqual(100u, before.Ac); Assert.AreEqual(50u, before.Dc);
        var after = PowerPlanTools.ParseSetting(text.Replace("AC 0x00000064", "AC 0x00000063", StringComparison.Ordinal), setting);
        Assert.AreEqual(99u, after.Ac); Assert.AreEqual(before.Fingerprint, after.Fingerprint);
        Assert.AreNotEqual(before.Fingerprint, PowerPlanTools.ParseSetting(text.Replace("DC 0x00000032", "DC 0x00000031", StringComparison.Ordinal), setting).Fingerprint);
        Assert.AreEqual(PowerPlanTools.VerificationSignature(text, setting), PowerPlanTools.VerificationSignature(text.Replace("AC 0x00000064", "AC 0x00000063", StringComparison.Ordinal), setting));
        Assert.AreNotEqual(PowerPlanTools.VerificationSignature(text, setting), PowerPlanTools.VerificationSignature(text.Replace("DC 0x00000032", "DC 0x00000031", StringComparison.Ordinal), setting));
        Assert.AreNotEqual(PowerPlanTools.VerificationSignature(text, setting), PowerPlanTools.VerificationSignature(text + "\nUnrelated setting changed", setting));
        Assert.Throws<IOException>(() => PowerPlanTools.ParseSetting("No matching source", setting));
        var guid = Guid.NewGuid(); Assert.AreEqual(guid, PowerPlanTools.ParseActive("Gói: " + guid));
        Assert.Throws<IOException>(() => PowerPlanTools.ParseActive(guid + " " + Guid.NewGuid()));
        Assert.AreEqual(1, PowerPlanTools.ParseList("Gói: " + guid + " (Essai) *").Count);
        var receipt = new PowerReceipt(1, "Setting", guid, Guid.NewGuid(), "", "", setting.Id, before, 99, DateTimeOffset.UtcNow, true);
        PowerPlanTools.Validate(receipt); Assert.Throws<IOException>(() => PowerPlanTools.Validate(receipt with { After = 101 }));
        Assert.Throws<IOException>(() => PowerPlanTools.Validate(receipt with { Operation = "Any command" }));
    }
}

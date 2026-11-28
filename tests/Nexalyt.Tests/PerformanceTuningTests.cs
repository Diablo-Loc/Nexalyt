using System.IO;
using Microsoft.Win32;
using Nexalyt.Desktop;
using System.Windows.Controls;
using System.Windows.Data;

namespace Nexalyt.Tests;

[TestClass]
public sealed class PerformanceTuningTests
{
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
        var ledger = Path.Combine(Path.GetTempPath(), "NXC-Fixture-Tuning-" + id);
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        try
        {
            using var key = root.CreateSubKey(path, true); key.SetValue("Control", "untouched", RegistryValueKind.String);
            foreach (var definition in WindowsTweaks.Catalog)
            {
                key.SetValue(definition.ValueName, 1, RegistryValueKind.DWord);
                var before = WindowsTweaks.ReadCore(key, definition.ValueName);
                var receipt = new TweakReceipt(1, definition.Id, before, 0, DateTimeOffset.UtcNow);
                Assert.AreEqual("Completed", WindowsTweaks.Change(receipt, false, ledger, key).State);
                Assert.AreEqual("Completed", WindowsTweaks.Change(receipt, true, ledger, key).State);
                Assert.AreEqual(before, WindowsTweaks.ReadCore(key, definition.ValueName));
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
    public async Task ExplicitOwnedInactivePlanRoundtrip()
    {
        var supplied = Environment.GetEnvironmentVariable("NEXALYT_OWNED_TUNING_PLAN");
        if (string.IsNullOrEmpty(supplied)) { Assert.Inconclusive("Explicit owned inactive plan required; no real plan is changed by ordinary tests."); }
        var plan = Guid.Parse(supplied);
        var active = await PowerPlanTools.Active(); Assert.AreNotEqual(active, plan);
        var rows = await PowerPlanTools.List();
        Assert.AreEqual("Nexalyt owned tuning trial " + plan.ToString("N"), rows.Single(p => p.Id == plan).Name);
        var ledger = Path.Combine(Path.GetTempPath(), "NXC-Fixture-Tuning-" + Guid.NewGuid().ToString("N"));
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
        var ledger = Path.Combine(Path.GetTempPath(), "NXC-Fixture-Tuning-" + id);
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

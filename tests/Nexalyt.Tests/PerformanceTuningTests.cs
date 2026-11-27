using System.IO;
using Microsoft.Win32;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class PerformanceTuningTests
{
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
        Assert.Throws<IOException>(() => PowerPlanTools.ParseSetting("No matching source", setting));
        var guid = Guid.NewGuid(); Assert.AreEqual(guid, PowerPlanTools.ParseActive("Gói: " + guid));
        Assert.Throws<IOException>(() => PowerPlanTools.ParseActive(guid + " " + Guid.NewGuid()));
        Assert.AreEqual(1, PowerPlanTools.ParseList("Gói: " + guid + " (Essai) *").Count);
        var receipt = new PowerReceipt(1, "Setting", guid, Guid.NewGuid(), "", "", setting.Id, before, 99, DateTimeOffset.UtcNow, true);
        PowerPlanTools.Validate(receipt); Assert.Throws<IOException>(() => PowerPlanTools.Validate(receipt with { After = 101 }));
        Assert.Throws<IOException>(() => PowerPlanTools.Validate(receipt with { Operation = "Any command" }));
    }
}

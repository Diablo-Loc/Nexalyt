using System.IO;
using Microsoft.Win32;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;
[TestClass]
public sealed class AppGpuPreferenceTests
{
    [TestMethod]
    public void ModeEditPreservesOtherFlagsAndRejectsUnknownOrDuplicateGpuFields()
    {
        Assert.AreEqual("AutoHDREnable=1;GpuPreference=2;SwapEffectUpgradeEnable=0;", AppGpuPreferences.SetMode("AutoHDREnable=1;GpuPreference=1;SwapEffectUpgradeEnable=0;", 2));
        Assert.AreEqual("NotGpuPreference=1;GpuPreference=2;", AppGpuPreferences.SetMode("NotGpuPreference=1;GpuPreference=1;", 2));
        Assert.AreEqual("AutoHDREnable=1;GpuPreference=0;", AppGpuPreferences.SetMode("AutoHDREnable=1;", 0));
        Assert.Throws<IOException>(() => AppGpuPreferences.SetMode("GpuPreference=1;GpuPreference=2;", 0));
        Assert.Throws<IOException>(() => AppGpuPreferences.SetMode("GpuPreference=9;", 0));
        Assert.Throws<IOException>(() => AppGpuPreferences.SetMode("Some future format", 1));
        Assert.Throws<IOException>(() => AppGpuPreferences.SetMode(null, 3));
    }
    [TestMethod]
    public void OwnedAppPreferenceRoundtripPersistsExactOriginalAndRefusesConflicts()
    {
        var folder = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture();
        var keyPath = @"Software\Nexalyt.Tests\Gpu-" + Guid.NewGuid().ToString("N");
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        try
        {
            using var key = root.CreateSubKey(keyPath, true); var app = Path.Combine(folder, "owned-only.exe"); File.WriteAllBytes(app, [77, 90, 1, 2]);
            key.SetValue("Keep", "control", RegistryValueKind.String);
            const string original = "AutoHDREnable=1;GpuPreference=1;SwapEffectUpgradeEnable=0;";
            key.SetValue(app, original, RegistryValueKind.String);
            var receipt = AppGpuPreferences.Preview(app, 2, key);
            Assert.AreEqual("Completed", AppGpuPreferences.Change(receipt, false, ledger, key).State);
            Assert.AreEqual(receipt, AppGpuPreferences.Pending(ledger).Single());
            key.SetValue(app, "GpuPreference=0;", RegistryValueKind.String);
            Assert.Throws<IOException>(() => AppGpuPreferences.Change(receipt, true, ledger, key));
            key.SetValue(app, receipt.After, RegistryValueKind.String);
            Assert.AreEqual("Completed", AppGpuPreferences.Change(receipt, true, ledger, key).State);
            Assert.AreEqual(original, key.GetValue(app)); Assert.AreEqual("control", key.GetValue("Keep"));
            Assert.AreEqual(0, AppGpuPreferences.Pending(ledger).Count);
            key.DeleteValue(app);
            receipt = AppGpuPreferences.Preview(app, 1, key);
            AppGpuPreferences.Change(receipt, false, ledger, key);
            AppGpuPreferences.Change(receipt, true, ledger, key);
            Assert.IsFalse(key.GetValueNames().Contains(app));
            receipt = AppGpuPreferences.Preview(app, 2, key); File.AppendAllText(app, "changed");
            Assert.Throws<IOException>(() => AppGpuPreferences.Change(receipt, false, ledger, key));
            Assert.IsFalse(key.GetValueNames().Contains(app));
        }
        finally { root.DeleteSubKeyTree(keyPath, false); SafeCleanerTests.RemoveFixture(folder); SafeCleanerTests.RemoveFixture(ledger); }
    }
    [TestMethod]
    public void MachineTweaksCannotUseOrdinaryWriterOrArbitraryId()
    {
        foreach (var definition in WindowsTweaks.Catalog.Where(d => d.Machine))
        {
            var receipt = new TweakReceipt(1, definition.Id, new(true, 0, new string('A', 64), "Supplied"), 1, DateTimeOffset.UtcNow);
            Assert.Throws<IOException>(() => WindowsTweaks.Change(receipt, false));
        }
        Assert.Throws<IOException>(() => WindowsTweaks.Definition("arbitrary-hklm-path"));
    }
}

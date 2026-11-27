using System.IO;
using System.Runtime.InteropServices;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class ServicesAutorunsTests
{
    private static ServiceItem Owned => new("NXSCTrial_" + Guid.NewGuid().ToString("N"), "Owned trial", @"C:\OwnedTrial\TrialService.exe", "LocalSystem", 16, 3, 1, "", "", "", 1, false, 0, 0, "Owned validation");
    [TestMethod]
    public void PolicyAllowsVerifiedDependencyAndTriggerMetadataButProtectsSystemServices()
    {
        var s = Owned; Assert.IsTrue(s.CanChange); Assert.IsTrue((s with { Dependencies = "OwnDependency", Dependents = "OwnDependent", State = 4 }).CanChange); Assert.IsTrue((s with { Triggers = 1, TriggerDefinition = new string('A', 64) }).CanChange);
        foreach (var blocked in new[] { s with { Type = 1 }, s with { Type = 32 }, s with { Start = 0 }, s with { Publisher = "Microsoft Corporation" }, s with { Triggers = 1 }, s with { Protection = 1 }, s with { Delayed = true }, s with { Publisher = "Chưa xác định" }, s with { Name = "VendorSecurityService" }, s with { Error = 3 } }) { Assert.IsFalse(blocked.CanChange, blocked.ToString()); }
    }
    [TestMethod]
    public void OriginalConfigurationIsRequiredForApplyAndExactPostStateForRestore()
    {
        var s = Owned; var receipt = new ServiceReceipt(1, s, 4, DateTimeOffset.UtcNow);
        ServiceCatalog.Match(s, receipt, false); ServiceCatalog.Match(s with { Start = 4 }, receipt, true);
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s with { Binary = @"C:\Other\service.exe" }, receipt, false));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s with { Account = "OtherAccount" }, receipt, false));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s with { State = 4 }, receipt, false));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s, receipt, true));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s, receipt with { At = DateTimeOffset.UtcNow.AddMinutes(-6) }, false));
        ServiceCatalog.Match(s with { Start = 4 }, receipt with { At = DateTimeOffset.UtcNow.AddDays(-1) }, true);
        Assert.Throws<IOException>(() => ServiceCatalog.Validate(receipt with { After = 3 }));
        Assert.Throws<IOException>(() => ServiceCatalog.Validate(receipt with { Before = s with { Name = "x\\arbitrary" } }));
    }
    [TestMethod]
    public void NativeStringParserRejectsOutsideUnterminatedAndUnalignedPointers()
    {
        var block = Marshal.AllocHGlobal(16);
        try
        {
            for (var i = 0; i < 8; i++) { Marshal.WriteInt16(block, i * 2, 65); }
            Assert.Throws<IOException>(() => ServiceCatalog.Text(block, 16, block));
            Assert.Throws<IOException>(() => ServiceCatalog.Text(block, 16, block + 16));
            Assert.Throws<IOException>(() => ServiceCatalog.Text(block, 16, block + 1));
            Marshal.WriteInt16(block, 2, 0); Assert.AreEqual("A", ServiceCatalog.Text(block, 16, block));
            Marshal.WriteInt16(block, 6, 0); Marshal.WriteInt16(block, 8, 0); Assert.AreEqual("A; A", ServiceCatalog.Text(block, 16, block, true));
        }
        finally { Marshal.FreeHGlobal(block); }
    }
    [TestMethod]
    public void RecoveryRetainsUnverifiedEffectsAndDoesNotTreatCancelledOrFailedRestoreAsSuccess()
    {
        var receipt = new ServiceReceipt(1, Owned, 4, DateTimeOffset.UtcNow); var evidence = ServiceMaintenanceHelper.Evidence(receipt); var at = DateTimeOffset.UtcNow;
        var applied = new MaintenanceHistoryEntry(at, ServiceCatalog.ApplyAction, "Completed", evidence);
        var pending = applied with { State = "RecoveryRequired" }; var cancelled = applied with { State = "Cancelled" };
        Assert.AreEqual(1, ServiceCatalog.Pending([applied, pending, cancelled]).Count);
        Assert.AreEqual(0, ServiceCatalog.Pending([cancelled]).Count);
        Assert.AreEqual(1, ServiceCatalog.Pending([applied with { State = "Started" }]).Count);
        var restored = new MaintenanceHistoryEntry(at.AddSeconds(1), ServiceCatalog.RestoreAction, "Completed", evidence);
        Assert.AreEqual(0, ServiceCatalog.Pending([applied, restored]).Count);
        Assert.AreEqual(1, ServiceCatalog.Pending([applied, restored with { State = "RecoveryRequired" }]).Count);
    }
    [STATestMethod]
    [DoNotParallelize]
    public void ViewConstructsOnStaAndDoesNotReadOrMutateSystemAtConstruction()
    {
        using var model = new MaintenanceViewModel(); var view = new ServicesAutorunsView(model);
        Assert.AreSame(model, view.DataContext); Assert.IsFalse(model.CanServiceChange); Assert.IsFalse(model.CanAutorunChange); Assert.AreEqual(0, model.Services.Count);
    }
    [TestMethod]
    public void SelectingServiceDoesNotReplaceTheBoundItemCollections()
    {
        using var model = new MaintenanceViewModel(); var names = new List<string?>();
        model.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        var item = Owned; model.ServiceSelected = item;
        Assert.AreSame(item, model.ServiceSelected); Assert.IsFalse(names.Contains(nameof(model.Services))); Assert.IsFalse(names.Contains(nameof(model.Autoruns)));
        var count = names.Count; model.ServiceSelected = item; Assert.AreEqual(count, names.Count);
    }
    [TestMethod]
    public void StartStopReceiptsRequireExactRuntimeStateAndPreserveConfiguration()
    {
        var s = Owned; var r = new ServiceReceipt(1, s, 4, DateTimeOffset.UtcNow) { Operation = "Start" };
        ServiceCatalog.Match(s, r, false); var running = s with { State = 4, Controls = 1 };
        ServiceCatalog.VerifyResult(running, r, false); ServiceCatalog.Match(running, r, true); ServiceCatalog.VerifyResult(s, r, true);
        Assert.AreEqual("Stop", ServiceCatalog.EffectiveOperation(r, true));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s, r, true));
        Assert.Throws<IOException>(() => ServiceCatalog.VerifyResult(running with { Triggers = 1, TriggerDefinition = new string('A', 64) }, r, false));
        Assert.Throws<IOException>(() => ServiceCatalog.Validate(r with { Before = s with { Start = 4 } }));
        var stop = new ServiceReceipt(1, running, 1, DateTimeOffset.UtcNow) { Operation = "Stop" };
        ServiceCatalog.Validate(stop); Assert.Throws<IOException>(() => ServiceCatalog.Validate(stop with { Before = running with { Controls = 0 } }));
    }
    [TestMethod]
    public void TriggerFingerprintIsPositionIndependentAndIncludesSubtypeAndData()
    {
        var buffer = Marshal.AllocHGlobal(256);
        try
        {
            for (var i = 0; i < 256; i++) { Marshal.WriteByte(buffer, i, 0); }
            Marshal.WriteIntPtr(buffer, 8, buffer + 32); Marshal.WriteInt32(buffer, 32, 20); Marshal.WriteInt32(buffer, 36, 1); Marshal.WriteIntPtr(buffer, 40, buffer + 96);
            Marshal.Copy(Guid.NewGuid().ToByteArray(), 0, buffer + 96, 16);
            var first = ServiceCatalog.TriggerHash(buffer, 256, 1); Assert.AreEqual(64, first.Length);
            Marshal.WriteByte(buffer, 96, (byte)(Marshal.ReadByte(buffer, 96) ^ 1)); Assert.AreNotEqual(first, ServiceCatalog.TriggerHash(buffer, 256, 1));
            Marshal.WriteIntPtr(buffer, 40, buffer + 250); Assert.Throws<IOException>(() => ServiceCatalog.TriggerHash(buffer, 256, 1));
            Assert.Throws<IOException>(() => ServiceCatalog.TriggerHash(buffer, 256, 33));
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}

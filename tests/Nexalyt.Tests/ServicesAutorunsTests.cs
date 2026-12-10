using System.IO;
using System.Runtime.InteropServices;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class ServicesAutorunsTests
{
    [TestMethod]
    public void ActualServiceNamesSupportSpacesAndUnicodeButNeverRegistryPathTraversal()
    {
        Assert.IsTrue(ServiceCatalog.ValidName("Third Party Agent")); Assert.IsTrue(ServiceCatalog.ValidName("Dịch vụ ứng dụng"));
        foreach (var name in new[] { "", ".", "..", "Owned/Other", "Owned\\Other", "Owned\nOther" }) { Assert.IsFalse(ServiceCatalog.ValidName(name)); }
    }
    [TestMethod]
    public void AdministrativeBrokerAcceptsExactlyOneTypedOperationAndNoOrdinaryTaskEscalation()
    {
        var service = new ServiceReceipt(1, Owned, 4, DateTimeOffset.UtcNow);
        var task = new TaskReceipt(1, @"\Owned\Task", true, new('A', 64), DateTimeOffset.UtcNow) { RequiresAdministrator = true };
        ServiceMaintenanceHelper.ValidateScope(service, null); ServiceMaintenanceHelper.ValidateScope(null, task);
        Assert.Throws<IOException>(() => ServiceMaintenanceHelper.ValidateScope(null, null));
        Assert.Throws<IOException>(() => ServiceMaintenanceHelper.ValidateScope(service, task));
        Assert.Throws<IOException>(() => ServiceMaintenanceHelper.ValidateScope(null, task with { RequiresAdministrator = false }));
        Assert.Throws<IOException>(() => ServiceMaintenanceHelper.ValidateScope(null, task with { Path = @"\Microsoft\Owned" }));
    }
    [TestMethod]
    public void ConfigurationRecoveryIgnoresRuntimeTransitionsButNotChangedConfiguration()
    {
        var item = Owned; var receipt = new ServiceReceipt(1, item, 4, DateTimeOffset.UtcNow);
        ServiceCatalog.Match(item with { State = 4 }, receipt, false);
        ServiceCatalog.Match(item with { Start = 4, State = 4 }, receipt, true);
        ServiceCatalog.VerifyResult(item with { Start = 4, State = 4 }, receipt, false);
        Assert.Throws<IOException>(() => ServiceCatalog.Match(item with { Start = 2, State = 4 }, receipt, true));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(item with { Start = 4, Account = "Other" }, receipt, true));
        var runtime = receipt with { Operation = "Start", After = 4 };
        Assert.Throws<IOException>(() => ServiceCatalog.Match(item with { State = 4 }, runtime, false));
    }
    [TestMethod]
    public void DelayedServicesAllowRuntimeWithoutPretendingConfigurationRecoveryIsSupported()
    {
        var item = Owned with { Delayed = true };
        Assert.IsTrue(item.CanChange); Assert.IsFalse(item.CanConfigure);
        ServiceCatalog.Validate(new(1, item, 4, DateTimeOffset.UtcNow) { Operation = "Start" });
        Assert.Throws<IOException>(() => ServiceCatalog.Validate(new(1, item, 4, DateTimeOffset.UtcNow)));
        var text = System.Text.Json.JsonSerializer.Serialize(item);
        Assert.IsFalse(text.Contains("Advice", StringComparison.Ordinal)); Assert.IsFalse(text.Contains("Capability", StringComparison.Ordinal));
    }
    [TestMethod]
    public void LocalAdviceRequiresExplicitNeedsAndNeverOverridesProtectedOrDependentServices()
    {
        var updater = Owned with { Name = "GoogleUpdaterService", Publisher = "Google LLC", Start = 2 };
        Assert.AreEqual("Giữ nguyên", ServiceCatalog.Recommend(updater, new()).SuggestedAction);
        Assert.AreEqual("Thủ công", ServiceCatalog.Recommend(updater, new(false)).SuggestedAction);
        Assert.AreEqual("Giữ nguyên", ServiceCatalog.Recommend(updater with { Dependents = "OwnedB" }, new(false)).SuggestedAction);
        Assert.AreEqual("Giữ nguyên", ServiceCatalog.Recommend(updater with { Publisher = "Microsoft Corporation" }, new(false)).SuggestedAction);
        Assert.AreEqual("Giữ nguyên", ServiceCatalog.Recommend(updater with { Triggers = 1, TriggerDefinition = new('A', 64) }, new(false)).SuggestedAction);
        Assert.AreEqual("Giữ nguyên", ServiceCatalog.Recommend(updater with { Publisher = "Unknown Vendor" }, new(false)).SuggestedAction);
    }
    [STATestMethod]
    public void ContinuationMergesWithoutDuplicatesAndFailedReadDisablesStaleActions()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var item = Owned;
        ProductExperienceTests.PumpFixtureTask(model.ReadServicePageCoreAsync((cursor, _) => { Assert.IsNull(cursor); return new([item], "after-A", false); }, true));
        Assert.IsTrue(model.CanContinueServices); model.ServiceSelected = item;
        ProductExperienceTests.PumpFixtureTask(model.ReadServicePageCoreAsync((cursor, _) => { Assert.AreEqual("after-A", cursor); return new([item, item with { Name = "OwnedB" }], null, true); }, false));
        Assert.AreEqual(2, model.Services.Count); Assert.AreEqual(item, model.ServiceSelected); Assert.IsFalse(model.CanContinueServices);
        model.ServiceFilter = "Đang chạy / bật"; Assert.AreEqual(0, model.Services.Count);
        model.ServiceFilter = "Tất cả"; Assert.AreEqual(2, model.Services.Count);
        ProductExperienceTests.PumpFixtureTask(model.ReadServicePageCoreAsync((_, _) => throw new IOException("Owned fixture read failure"), true));
        Assert.AreEqual(2, model.Services.Count); Assert.IsFalse(model.CanServiceStart); Assert.IsFalse(model.ServicesFresh);
    }
    [STATestMethod]
    public void SupportedIndividualActionDoesNotRequireAnExpertProfile()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel();
        ProductExperienceTests.PumpFixtureTask(model.ReadServicesCoreAsync(_ => [Owned]));
        model.ServiceSelected = model.Services.Single();
        model.ServiceMode = model.ServiceModes.Single(mode => mode.Value == 4);
        Assert.AreEqual("Cân bằng", model.ServiceProfile);
        Assert.IsTrue(model.CanServiceChange);
        Assert.IsNotNull(model.PreviewService());
        model.ServiceMode = model.ServiceModes.Single(mode => mode.Value == model.ServiceSelected.Start);
        Assert.IsFalse(model.CanServiceChange);
        Assert.IsTrue(model.CanServiceStart);
        Assert.IsNotNull(model.PreviewService("Start"));
    }
    [TestMethod]
    public void ProfilesOrderOnlySelectedStopsAndRejectChangedOrUnselectedDependents()
    {
        var a = Owned with { Name = "OwnedA", State = 4, Controls = 1, Dependents = "OwnedB" };
        var b = Owned with { Name = "OwnedB", State = 4, Controls = 1, Dependencies = "OwnedA" };
        var config = new ServiceProfileSettings(1, 1, "Gaming", [new(a.Name, a.Fingerprint, "Stop", 3), new(b.Name, b.Fingerprint, "Stop", 3)]);
        var preview = ServiceProfilePlans.Build(config, [a, b]);
        Assert.AreEqual(2, preview.Receipts.Length); Assert.AreEqual("OwnedB", preview.Receipts[0].Before.Name); Assert.AreEqual("OwnedA", preview.Receipts[1].Before.Name);
        Assert.AreEqual(preview.Receipts[0].ProfileRun, preview.Receipts[1].ProfileRun); Assert.AreEqual(1, preview.Receipts[1].ProfileStep);
        Assert.Throws<IOException>(() => ServiceProfilePlans.Build(config with { Entries = [config.Entries[0]] }, [a, b]));
        Assert.Throws<IOException>(() => ServiceProfilePlans.Build(config, [a, b with { Binary = @"C:\Changed\other.exe" }]));
        Assert.Throws<IOException>(() => ServiceProfilePlans.Validate(config with { Entries = [config.Entries[0], config.Entries[0]] }));
        var unchanged = new ServiceProfileSettings(1, 1, "Cân bằng", [new(a.Name, a.Fingerprint, "Configure", a.Start)]);
        Assert.AreEqual(0, ServiceProfilePlans.Build(unchanged, [a]).Receipts.Length);
    }
    [TestMethod]
    public void SavedProfilesAreIndependentAndReloadedFromProtectedJournal()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var owned = Owned; var row = new ServiceProfileEntry(owned.Name, owned.Fingerprint, "Configure", 4);
            Assert.AreEqual(0, ServiceProfilePlans.Load(root, "Cân bằng").Entries.Length);
            var saved = ServiceProfilePlans.Save(root, "Cân bằng", [row]);
            Assert.AreEqual(saved.Sequence, ServiceProfilePlans.Load(root, "Cân bằng").Sequence);
            Assert.AreEqual(row, ServiceProfilePlans.Load(root, "Cân bằng").Entries.Single());
            Assert.AreEqual(0, ServiceProfilePlans.Load(root, "Gaming").Entries.Length);
            var preview = ServiceProfilePlans.Build(saved, [owned]); var r = preview.Receipts.Single();
            var history = new[] { new MaintenanceHistoryEntry(DateTimeOffset.UtcNow, ServiceCatalog.ApplyAction, "Completed", ServiceMaintenanceHelper.Evidence(r)) };
            Assert.AreEqual("Cân bằng", ServiceCatalog.Pending(history).Single().ProfileName);
            var cleared = ServiceProfilePlans.Save(root, "Cân bằng", []); Assert.IsTrue(cleared.Sequence > saved.Sequence);
            Assert.AreEqual(0, ServiceProfilePlans.Load(root, "Cân bằng").Entries.Length);
        }
        finally { if (Directory.Exists(root)) { SafeCleanerTests.RemoveFixture(root); } }
    }
    private static ServiceItem Owned => new("NXSCTrial_" + Guid.NewGuid().ToString("N"), "Owned trial", @"C:\OwnedTrial\TrialService.exe", "LocalSystem", 16, 3, 1, "", "", "", 1, false, 0, 0, "Owned validation");
    [TestMethod]
    public void PolicyAllowsVerifiedDependencyAndTriggerMetadataButProtectsSystemServices()
    {
        var s = Owned; Assert.IsTrue(s.CanChange); Assert.IsTrue((s with { Dependencies = "OwnDependency", Dependents = "OwnDependent", State = 4 }).CanChange); Assert.IsTrue((s with { Triggers = 1, TriggerDefinition = new string('A', 64) }).CanChange);
        foreach (var blocked in new[] { s with { Type = 1 }, s with { Type = 32 }, s with { Start = 0 }, s with { Publisher = "Microsoft Corporation" }, s with { Triggers = 1 }, s with { Protection = 1 }, s with { Publisher = "Chưa xác định" }, s with { Name = "VendorSecurityService" }, s with { Error = 3 } }) { Assert.IsFalse(blocked.CanChange, blocked.ToString()); }
    }
    [TestMethod]
    public void OriginalConfigurationIsRequiredForApplyAndExactPostStateForRestore()
    {
        var s = Owned; var receipt = new ServiceReceipt(1, s, 4, DateTimeOffset.UtcNow);
        ServiceCatalog.Match(s, receipt, false); ServiceCatalog.Match(s with { Start = 4 }, receipt, true);
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s with { Binary = @"C:\Other\service.exe" }, receipt, false));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s with { Account = "OtherAccount" }, receipt, false));
        ServiceCatalog.Match(s with { State = 4 }, receipt, false); // Configuration does not start/stop the service.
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

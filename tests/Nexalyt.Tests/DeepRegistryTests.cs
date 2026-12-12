using System.IO;
using System.Security.AccessControl;
using Microsoft.Win32;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class DeepRegistryTests
{
    [TestMethod]
    public void DiscoveryPagesContinueBeyond6000KeysAnd200RowsWithoutLosingTheQueue()
    {
        var reads = 0;
        var root = new DeepRegistry.DiscoveryNode(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Owned");
        var discovery = new DeepRegistry.Discovery([root], node =>
        {
            reads++; var parts = node.Path.Split('\\');
            if (parts.Length == 2) { return new(Enumerable.Range(0, 128).Select(i => "Branch" + i).ToArray(), []); }
            if (parts.Length == 3) { return new(Enumerable.Range(0, 64).Select(i => "Leaf" + i).ToArray(), []); }
            return new([], [new AppRegistration(node.Path, @"C:\Owned\missing.exe") { DeepKey = node.Path }]);
        });
        var rows = new List<AppRegistration>(); var pages = 0;
        while (!discovery.Complete)
        {
            var page = discovery.ReadPage(CancellationToken.None, 37, 19); Assert.IsTrue(page.Length <= 19);
            rows.AddRange(page); pages++;
        }
        Assert.AreEqual(8321, reads); Assert.AreEqual(reads, discovery.Visited);
        Assert.AreEqual(8192, rows.Count); Assert.AreEqual(rows.Count, rows.Select(row => row.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.IsTrue(pages > 200);
    }
    [TestMethod]
    public void DiscoveryUsesFullAllowedDepthAndCancellationCannotConsumeAQueuedNode()
    {
        var discovery = new DeepRegistry.Discovery([new(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Owned")], node =>
            node.Path.Split('\\').Length < 8 ? new(["Nested", "Microsoft", "Classes"], []) : new([], [new AppRegistration(node.Path, @"C:\Owned\missing.exe") { DeepKey = node.Path }]));
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => discovery.ReadPage(cancel.Token));
        Assert.AreEqual(0, discovery.Visited); Assert.IsFalse(discovery.Complete);
        var rows = new List<AppRegistration>(); while (!discovery.Complete) { rows.AddRange(discovery.ReadPage(CancellationToken.None, 2, 1)); }
        Assert.AreEqual(1, rows.Count); Assert.AreEqual(8, rows[0].DeepKey.Split('\\').Length);
        Assert.IsFalse(rows[0].DeepKey.Contains("Microsoft", StringComparison.Ordinal));
    }
    [TestMethod]
    public void ExactReobservationKeepsLeafIdentityAndNeverAdoptsANewValue()
    {
        var root = SafeCleanerTests.CreateFixture(); var path = @"Software\NXOwnedDiscovery" + Guid.NewGuid().ToString("N");
        try
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64); using var key = hive.CreateSubKey(path);
            var value = Path.Combine(root, "owned.exe"); key.SetValue("Owned", value);
            var app = new InstalledApplication("Owned", "1", "Fixture", "Supplied") { InstallLocation = root };
            var before = new AppRegistration($"CurrentUser · Registry64 · {path} · Owned", value, RegistryHive.CurrentUser, RegistryView.Registry64, Path.GetFileName(path), DeepRegistry.FingerprintWithout(key)) { DeepKey = path, ValueName = "Owned", RawValue = value };
            var same = DeepRegistry.Reobserve(app, before, CancellationToken.None); Assert.AreEqual(before, same);
            key.SetValue("New", value); Assert.AreNotEqual(before.Fingerprint, DeepRegistry.Reobserve(app, before, CancellationToken.None)!.Fingerprint);
            key.DeleteValue("Owned"); Assert.IsNull(DeepRegistry.Reobserve(app, before, CancellationToken.None));
            Assert.AreEqual(value, key.GetValue("New"));
        }
        finally
        {
            Assert.IsTrue(Guid.TryParseExact(path[@"Software\NXOwnedDiscovery".Length..], "N", out _));
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64); hive.DeleteSubKeyTree(path, false); SafeCleanerTests.RemoveFixture(root);
        }
    }
    [STATestMethod]
    [DoNotParallelize]
    public void RecoveryCatalogRetainsOlderReceiptsBeyondRecentHistoryAndRejectsCorruption()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var root = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            var app = new InstalledApplication("Owned catalog", "1", "Fixture", "Supplied") { InstallLocation = root };
            var receipt = new DeepRegistryReceipt(2, RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\OwnedVendor\Catalog", "Owned", root, RegistryValueKind.String, new string('A', 64), new string('B', 64), app, root, DateTimeOffset.UtcNow);
            using (var journal = new MaintenanceJournal(ledger, Guid.NewGuid(), "Ứng dụng · Registry nâng cao", new string('A', 64))) { journal.Append("Completed", RegistryMaintenanceHelper.Evidence(receipt)); }
            for (var i = 0; i < 105; i++) { using var other = new MaintenanceJournal(ledger, Guid.NewGuid(), "Owned unrelated fixture", new string('A', 64)); other.Append("Completed", "Owned metadata only"); }
            Assert.AreEqual(100, MaintenanceJournal.Read(ledger).Count);
            Assert.IsFalse(MaintenanceJournal.Read(ledger).Any(row => row.Action == "Ứng dụng · Registry nâng cao"));
            using var model = new MaintenanceViewModel();
            ProductExperienceTests.PumpFixtureTask(model.RefreshUninstallRegistryBackupsAsync(ledger));
            Assert.AreEqual(receipt, model.UninstallRecoveries.Single());
            using (var journal = new MaintenanceJournal(ledger, Guid.NewGuid(), "Ứng dụng · khôi phục Registry nâng cao", new string('A', 64))) { journal.Append("Completed", RegistryMaintenanceHelper.Evidence(receipt)); }
            ProductExperienceTests.PumpFixtureTask(model.RefreshUninstallRegistryBackupsAsync(ledger));
            Assert.AreEqual(0, model.UninstallRecoveries.Count);
            File.AppendAllText(Directory.GetFiles(ledger, "*.nxmaint")[0], "broken");
            ProductExperienceTests.PumpFixtureTask(model.RefreshUninstallRegistryBackupsAsync(ledger));
            StringAssert.Contains(model.UninstallRegistryBackupStatus, "Không đọc đủ");
            Assert.AreEqual(0, model.UninstallRecoveries.Count); Assert.IsNull(model.UninstallRegistryRestore);
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
    }
    [TestMethod]
    public void RecoveryOffersAllPendingValuesAndExcludesOnlyVerifiedRestores()
    {
        var path = Path.Combine(SafeCleaner.Root("Temp tài khoản"), "NXU-Owned-" + Guid.NewGuid().ToString("N"));
        var app = new InstalledApplication("Owned recovery", "1", "Fixture", "Supplied") { InstallLocation = path };
        var a = new DeepRegistryReceipt(2, RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\OwnedVendor\App", "A", path, RegistryValueKind.String, new string('A', 64), new string('B', 64), app, path, DateTimeOffset.UtcNow);
        var b = a with { Hive = RegistryHive.LocalMachine, ValueName = "B" };
        var now = DateTimeOffset.UtcNow;
        MaintenanceHistoryEntry Delete(DeepRegistryReceipt r) => new(now, "Ứng dụng · Registry nâng cao", "Completed", RegistryMaintenanceHelper.Evidence(r));
        Assert.AreEqual(2, DeepRegistry.Recoveries([Delete(a), Delete(b), Delete(a)]).Count);
        var restored = new MaintenanceHistoryEntry(now.AddSeconds(1), "Ứng dụng · khôi phục Registry nâng cao", "Completed", RegistryMaintenanceHelper.Evidence(a));
        var pending = DeepRegistry.Recoveries([Delete(a), Delete(b), restored]);
        Assert.AreEqual(1, pending.Count); Assert.AreEqual(b, pending[0]);
        Assert.AreEqual(2, DeepRegistry.Recoveries([Delete(a), Delete(b), restored with { State = "RecoveryRequired" }]).Count);
    }
    [TestMethod]
    public void PolicyRejectsSharedSystemBranchesAndUnrelatedPaths()
    {
        Assert.IsTrue(DeepRegistry.AllowedKey(@"Software\OwnedVendor\OwnedApp\Settings"));
        Assert.IsTrue(DeepRegistry.AllowedKey(@"Software\GitForWindows"));
        Assert.IsTrue(DeepRegistry.AllowedKey(UninstallRegistry.AppPaths + @"\owned.exe"));
        foreach (var path in new[] { @"SYSTEM\CurrentControlSet\Services\App", @"Software\Microsoft\Windows\CurrentVersion\Run", @"Software\Classes\CLSID\App", @"Software\Policies\App", @"Software\Vendor\Shared", @"Software\Wow6432Node\Vendor", @"Software\Vendor\..\App" }) { Assert.IsFalse(DeepRegistry.AllowedKey(path), path); }
        Assert.AreEqual(@"C:\Apps\Owned\data", DeepRegistry.CorrelatedPath(@"C:\Apps\Owned\data", @"C:\Apps\Owned"));
        foreach (var path in new[] { @"C:\Apps\Other", @"C:\Apps\OwnedBackup", @"C:\Apps\Owned\..\Other", @"%LOCALAPPDATA%\Owned", @"\\server\Owned", @"C:\PROGRA~1\Owned" }) { Assert.IsNull(DeepRegistry.CorrelatedPath(path, @"C:\Apps\Owned")); }
    }
    [TestMethod]
    public async Task ExistingReferencedPathCannotBecomeARegistryResidueJustBecauseRegistrationDisappeared()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var file = Path.Combine(root, "owned.dat"); File.WriteAllText(file, "control");
            var app = new InstalledApplication("Owned fixture", "1", "Fixture", "Supplied") { EntryId = "owned", InstallLocation = root };
            var evidence = SafeCleanerTests.CreateFixture();
            UninstallBaseline before;
            try { before = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence); } finally { SafeCleanerTests.RemoveFixture(evidence); }
            var target = new AppRegistration("Owned reference", file, RegistryHive.CurrentUser, RegistryView.Registry64, "", new string('A', 64))
            { DeepKey = @"Software\OwnedVendor\OwnedApp", ValueName = "InstallFile", RawValue = file };
            Assert.IsFalse(DeepRegistry.Eligible(target, target, before, true, true));
            var directoryTarget = target with { Executable = root, RawValue = root };
            Assert.IsFalse(DeepRegistry.Eligible(directoryTarget, directoryTarget, before, true, true));
            File.Delete(file); // Only this test's exact freshly created file.
            Assert.IsTrue(DeepRegistry.Eligible(target, target, before, true, true));
            Assert.IsFalse(DeepRegistry.Eligible(target, target, before, false, true));
            Assert.IsFalse(DeepRegistry.Eligible(target, target, before, true, false));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void SelectedNamedValueRoundTripsAndRefusesConcurrentChanges()
    {
        var files = SafeCleanerTests.CreateFixture(); var path = @"Software\Nexalyt.Tests\DeepRegistry\" + Guid.NewGuid().ToString("N");
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using var key = root.CreateSubKey(path); key.SetValue("InstallDir", files, RegistryValueKind.String); key.SetValue("Keep", "untouched", RegistryValueKind.String);
            var app = new InstalledApplication("Owned fixture", "1", "Fixture", "Supplied") { EntryId = "owned", InstallLocation = files };
            var receipt = new DeepRegistryReceipt(2, RegistryHive.LocalMachine, RegistryView.Registry64, @"Software\OwnedVendor\OwnedApp", "InstallDir", files, RegistryValueKind.String, DeepRegistry.FingerprintWithout(key), DeepRegistry.FingerprintWithout(key, "InstallDir"), app, files, DateTimeOffset.UtcNow);
            DeepRegistry.ChangeCore(key, receipt, false); Assert.IsNull(key.GetValue("InstallDir")); Assert.AreEqual("untouched", key.GetValue("Keep"));
            DeepRegistry.ChangeCore(key, receipt, true); Assert.AreEqual(files, key.GetValue("InstallDir")); Assert.AreEqual("untouched", key.GetValue("Keep"));
            Assert.ThrowsExactly<IOException>(() => DeepRegistry.ChangeCore(key, receipt, true));
            key.SetValue("Keep", "changed"); Assert.ThrowsExactly<IOException>(() => DeepRegistry.ChangeCore(key, receipt, false)); Assert.AreEqual(files, key.GetValue("InstallDir"));
            Assert.ThrowsExactly<IOException>(() => DeepRegistry.ChangeCore(key, receipt with { KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run" }, false));
        }
        finally
        {
            Assert.IsTrue(path.StartsWith(@"Software\Nexalyt.Tests\DeepRegistry\", StringComparison.Ordinal)); Assert.IsTrue(Guid.TryParseExact(path.Split('\\')[^1], "N", out _));
            using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64); root.DeleteSubKeyTree(path, false); SafeCleanerTests.RemoveFixture(files);
        }
    }
    [TestMethod]
    public async Task ProtocolRejectsOversizedTruncatedAndCancelledFrames()
    {
        using var stream = new MemoryStream(); using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await RegistryMaintenanceHelper.WriteAsync(stream, "owned", stop.Token); stream.Position = 0; Assert.AreEqual("owned", await RegistryMaintenanceHelper.ReadAsync(stream, stop.Token));
        using var invalid = new MemoryStream(BitConverter.GetBytes(20000)); await Assert.ThrowsExactlyAsync<IOException>(() => RegistryMaintenanceHelper.ReadAsync(invalid, stop.Token));
        using var truncated = new MemoryStream(BitConverter.GetBytes(10)); await Assert.ThrowsExactlyAsync<EndOfStreamException>(() => RegistryMaintenanceHelper.ReadAsync(truncated, stop.Token));
        await Assert.ThrowsExactlyAsync<IOException>(() => RegistryMaintenanceHelper.WriteAsync(stream, new string('a', 20000), stop.Token));
    }
    [TestMethod]
    public void CreatorOwnerIsNotConfusedWithWorldWritableRegistryPermissions()
    {
        RegistryMaintenanceHelper.AssertProtectedDescriptor(new RawSecurityDescriptor("O:SYG:BAD:(A;CI;KA;;;CO)(A;CI;KA;;;SY)(A;CI;KA;;;BA)(A;CI;KR;;;BU)"));
        Assert.ThrowsExactly<IOException>(() => RegistryMaintenanceHelper.AssertProtectedDescriptor(new RawSecurityDescriptor("O:SYG:BAD:(A;CI;KA;;;WD)")));
        Assert.ThrowsExactly<IOException>(() => RegistryMaintenanceHelper.AssertProtectedDescriptor(new RawSecurityDescriptor("O:BUG:BAD:(A;CI;KA;;;CO)")));
        Assert.ThrowsExactly<IOException>(() => RegistryMaintenanceHelper.AssertProtectedDescriptor(new RawSecurityDescriptor("O:SYG:BAD:(A;CI;KW;;;BU)")));
    }
    [TestMethod]
    public void ReadOnlyAndExplicitValueWriteModesAreEnforced()
    {
        var parent = @"Software\NXOwnedRegistryTest" + Guid.NewGuid().ToString("N"); var path = parent + @"\App";
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using (var setup = root.CreateSubKey(path)) { setup.SetValue("Owned", "before"); }
            using (var read = DeepRegistry.Open(RegistryHive.CurrentUser, RegistryView.Registry64, path, false))
            { Assert.ThrowsExactly<UnauthorizedAccessException>(() => read.SetValue("Owned", "not allowed")); }
            using var key = DeepRegistry.Open(RegistryHive.CurrentUser, RegistryView.Registry64, path, true);
            key.SetValue("Owned", "after"); Assert.AreEqual("after", key.GetValue("Owned"));
            key.DeleteValue("Owned", true); Assert.IsNull(key.GetValue("Owned"));
            Assert.AreEqual(0, key.SubKeyCount, "Production value operations must leave the key structure untouched.");
        }
        finally
        {
            Assert.IsTrue(parent.StartsWith(@"Software\NXOwnedRegistryTest", StringComparison.Ordinal)); Assert.IsTrue(Guid.TryParseExact(parent[@"Software\NXOwnedRegistryTest".Length..], "N", out _));
            using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64); root.DeleteSubKeyTree(parent, false);
        }
    }
    [TestMethod]
    public void OversizedLeafRemainsReadonlyAndCannotProduceADeletionFingerprint()
    {
        var path = @"Software\Nexalyt.Tests\DeepRegistry\" + Guid.NewGuid().ToString("N");
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64); using var key = root.CreateSubKey(path);
            for (var index = 0; index < 65; index++) { key.SetValue("Owned" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), "control"); }
            Assert.ThrowsExactly<IOException>(() => DeepRegistry.FingerprintWithout(key)); Assert.ThrowsExactly<IOException>(() => DeepRegistry.ForeignPath(key, @"C:\Apps\Owned"));
            Assert.AreEqual(65, key.ValueCount);
        }
        finally
        {
            Assert.IsTrue(path.StartsWith(@"Software\Nexalyt.Tests\DeepRegistry\", StringComparison.Ordinal)); Assert.IsTrue(Guid.TryParseExact(path.Split('\\')[^1], "N", out _));
            using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64); root.DeleteSubKeyTree(path, false);
        }
    }
    [TestMethod]
    public void MultipleValuesAdvanceOnlyVerifiedTransitionsAndRestoreInReverseOrder()
    {
        var files = SafeCleanerTests.CreateFixture(); var path = @"Software\NXOwnedRegistryTest" + Guid.NewGuid().ToString("N");
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64); using var key = root.CreateSubKey(path);
            key.SetValue("A", Path.Combine(files, "a.exe")); key.SetValue("B", Path.Combine(files, "b.exe")); key.SetValue("Keep", "control");
            var app = new InstalledApplication("Owned", "1", "Fixture", "Supplied") { EntryId = "owned", InstallLocation = files };
            var fp = DeepRegistry.FingerprintWithout(key);
            AppRegistration Row(string name) => new(name, Path.Combine(files, name.ToLowerInvariant() + ".exe"), RegistryHive.CurrentUser, RegistryView.Registry64, "", fp) { DeepKey = path, ValueName = name, RawValue = Path.Combine(files, name.ToLowerInvariant() + ".exe") };
            var baseline = new UninstallBaseline(app, DateTimeOffset.UtcNow, null, new[] { Row("A"), Row("B") }, "Owned");
            var a = DeepRegistry.Prepare(baseline.Registrations[0], baseline); DeepRegistry.ChangeCore(key, a, false);
            baseline = DeepRegistry.Advance(baseline, a, false);
            var b = DeepRegistry.Prepare(baseline.Registrations[1], baseline); DeepRegistry.ChangeCore(key, b, false);
            Assert.Throws<IOException>(() => DeepRegistry.ChangeCore(key, a, true)); // Older receipt cannot overwrite a later transition.
            DeepRegistry.ChangeCore(key, b, true); DeepRegistry.ChangeCore(key, a, true);
            Assert.AreEqual(fp, DeepRegistry.FingerprintWithout(key)); Assert.AreEqual("control", key.GetValue("Keep"));
            DeepRegistry.ChangeCore(key, a, false); key.SetValue("Keep", "changed");
            Assert.AreEqual(fp, DeepRegistry.Advance(baseline with { Registrations = new[] { Row("B") } }, a, false).Registrations[0].Fingerprint);
            Assert.Throws<IOException>(() => DeepRegistry.Prepare(Row("B"), baseline)); Assert.AreEqual(Path.Combine(files, "b.exe"), key.GetValue("B"));
        }
        finally
        {
            Assert.IsTrue(Guid.TryParseExact(path[@"Software\NXOwnedRegistryTest".Length..], "N", out _));
            using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64); root.DeleteSubKeyTree(path, false); SafeCleanerTests.RemoveFixture(files);
        }
    }
}

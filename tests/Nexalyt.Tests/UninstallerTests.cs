using System.IO;
using Microsoft.Win32;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class UninstallerTests
{
    private static InstalledApplication App(string root, string id = "fixture") => new("Owned Trial", "1", "Fixture", "Supplied fixture") { EntryId = id, InstallLocation = root };
    [TestMethod]
    public async Task MissingRegistrationDoesNotMeanCleanAndChangedFilesAreNotSelectable()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var file = Path.Combine(root, "owned.dat"); File.WriteAllBytes(file, [1, 2, 3]);
            var app = App(root); var before = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None);
            var installed = await UninstallAnalysis.ReviewCoreAsync(true, before, [app], CancellationToken.None);
            Assert.IsFalse(installed.RegistrationMissing); Assert.IsFalse(installed.Files.Single().CanSelect); Assert.IsTrue(File.Exists(file));
            var removed = await UninstallAnalysis.ReviewCoreAsync(true, before, [], CancellationToken.None);
            Assert.IsTrue(removed.RegistrationMissing); Assert.IsTrue(removed.Files.Single().CanSelect); StringAssert.Contains(removed.Summary, "chưa chứng minh");
            File.AppendAllText(file, "changed");
            var changed = await UninstallAnalysis.ReviewCoreAsync(true, before, [], CancellationToken.None);
            Assert.IsFalse(changed.Files.Single().CanSelect); StringAssert.Contains(changed.Files.Single().Reason, "đã đổi");
            Assert.IsTrue(File.Exists(file));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task OverlapUnknownSourceAndExpiredBaselineBlockCleanup()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            File.WriteAllBytes(Path.Combine(root, "owned.dat"), [3]); var app = App(root);
            var before = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None);
            var overlap = App(Path.Combine(root, "shared"), "other");
            Assert.IsFalse(UninstallAnalysis.Exclusive(app, [overlap]));
            var shared = await UninstallAnalysis.ReviewCoreAsync(true, before, [overlap], CancellationToken.None); Assert.IsFalse(shared.Files.Single().CanSelect);
            var unknown = new InstalledApplication("Source unavailable", "", "", "fixture");
            var partial = await UninstallAnalysis.ReviewCoreAsync(true, before, [unknown], CancellationToken.None);
            Assert.IsFalse(partial.RegistrationMissing); Assert.IsFalse(partial.CoverageComplete); Assert.IsFalse(partial.Files.Single().CanSelect);
            await Assert.ThrowsExactlyAsync<IOException>(() => UninstallAnalysis.ReviewCoreAsync(true, before with { At = DateTimeOffset.UtcNow.AddMinutes(-31) }, [], CancellationToken.None));
            using var stop = new CancellationTokenSource(); stop.Cancel();
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => UninstallAnalysis.PrepareCoreAsync([], app, [app], stop.Token));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void RootsAndIconMatchingDoNotGuessSharedOrPersonalScope()
    {
        Assert.IsNull(UninstallAnalysis.InstallRoot(App(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles))));
        Assert.IsNull(UninstallAnalysis.InstallRoot(App(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))));
        Assert.IsNull(UninstallAnalysis.InstallRoot(App(@"\\server\share\app")));
        Assert.IsNull(UninstallAnalysis.InstallRoot(App(@"C:\PROGRA~1\App")));
        Assert.IsNull(UninstallAnalysis.IconExecutable("some.exe"));
        Assert.AreEqual(@"C:\Apps\Example\app.exe", UninstallAnalysis.IconExecutable("\"C:\\Apps\\Example\\app.exe\",0"));
    }
    [TestMethod]
    [DoNotParallelize]
    public void UninstallerPageCanRealizeWithoutReadingRegistryOrUninstalling()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var model = new MaintenanceViewModel();
                var view = new UninstallerView(model, _ => throw new AssertFailedException("No cleanup confirmation expected"));
                view.Measure(new System.Windows.Size(1100, 800)); view.Arrange(new System.Windows.Rect(0, 0, 1100, 800)); view.UpdateLayout();
                Assert.AreEqual(0, model.UninstallApps.Count); Assert.IsFalse(model.CanUninstallDelete); Assert.IsFalse(model.CanUninstallOpen);
            }
            catch (Exception error) { failure = error; }
        })
        { IsBackground = true }; thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(5))); Assert.IsNull(failure, failure?.ToString());
    }
    [TestMethod]
    public void OwnedRegistryDefaultValueCanBeRemovedAndRestoredWithoutTouchingOtherValues()
    {
        var root = SafeCleanerTests.CreateFixture(); var keyPath = @"Software\Nexalyt.Tests\Uninstaller\" + Guid.NewGuid().ToString("N");
        try
        {
            using var account = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using (var key = account.CreateSubKey(keyPath + @"\owned.exe"))
            {
                key.SetValue("", Path.Combine(root, "missing.exe"), RegistryValueKind.String); key.SetValue("Path", "keep", RegistryValueKind.String);
            }
            using var read = account.OpenSubKey(keyPath + @"\owned.exe", true)!;
            var target = new AppRegistration("Isolated fixture", Path.Combine(root, "missing.exe"), RegistryHive.CurrentUser, RegistryView.Registry64, "owned.exe", UninstallRegistry.Fingerprint(read));
            var ledger = Path.Combine(root, "ledger");
            var result = UninstallRegistry.ApplyCore(account, keyPath, target, ledger);
            Assert.AreEqual("Completed", result.State); Assert.IsNull(read.GetValue("")); Assert.AreEqual("keep", read.GetValue("Path"));
            var receipt = UninstallRegistry.RestoreReceipt(MaintenanceJournal.Read(ledger)); Assert.IsNotNull(receipt);
            UninstallRegistry.RestoreCore(account, keyPath, receipt, ledger);
            Assert.AreEqual(target.Executable, read.GetValue("")); Assert.AreEqual("keep", read.GetValue("Path"));
            Assert.ThrowsExactly<IOException>(() => UninstallRegistry.RestoreCore(account, keyPath, receipt, ledger));
            read.DeleteValue(""); read.SetValue("Path", "changed");
            Assert.ThrowsExactly<IOException>(() => UninstallRegistry.RestoreCore(account, keyPath, receipt, ledger));
            Assert.AreEqual("changed", read.GetValue("Path")); Assert.IsNull(read.GetValue(""));
        }
        finally
        {
            Assert.IsTrue(keyPath.StartsWith(@"Software\Nexalyt.Tests\Uninstaller\", StringComparison.Ordinal));
            Assert.IsTrue(Guid.TryParseExact(keyPath.Split('\\')[^1], "N", out _));
            using var account = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64); account.DeleteSubKeyTree(keyPath, false);
            SafeCleanerTests.RemoveFixture(root);
        }
    }
    [TestMethod]
    public void SelectionAndBusyNotificationsDoNotReplaceTheBoundApplicationList()
    {
        using var model = new MaintenanceViewModel(); var notifications = new List<string?>();
        model.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        var selected = App(@"C:\Apps\OwnedTrial"); model.UninstallSelected = selected;
        Assert.AreSame(selected, model.UninstallSelected); Assert.IsFalse(notifications.Contains(nameof(model.UninstallApps)));
        var count = notifications.Count; model.UninstallSelected = selected; Assert.AreEqual(count, notifications.Count);
    }
    [TestMethod]
    public async Task RegistryCoverageGapsAreNotPresentedAsApplicationResidues()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var app = App(root); var gap = new AppRegistration("Source depth limit · not a residue", "");
            var before = await UninstallAnalysis.PrepareCoreAsync([gap], app, [app], CancellationToken.None);
            var after = await UninstallAnalysis.ReviewCoreAsync(true, before, [], CancellationToken.None);
            Assert.AreEqual(1, before.Registrations.Count); Assert.AreEqual(0, after.Registrations.Count);
            Assert.AreEqual("Source depth limit · not a residue", before.Registrations[0].Key);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
}

using System.IO;
using System.Reflection;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class StartupSeparationTests
{
    [STATestMethod]
    [DoNotParallelize]
    public void MaintenanceContainsOnlyStartupAndAdvancedContainsOnlyServicesAndTasks()
    {
        using var model = Model(); var maintenance = new MaintenanceView(model); var advanced = new ServicesAutorunsView(model);
        var navigation = (System.Windows.Controls.ListBox)maintenance.FindName("WideSections");
        Assert.AreEqual("Khởi động", navigation.Items[1]);
        Assert.IsNull(maintenance.FindName("InstalledAppCards")); Assert.IsNull(maintenance.FindName("AppUninstall"));
        Assert.IsNull(maintenance.FindName("AppsMode"));
        var sections = (System.Windows.Controls.TabControl)advanced.FindName("ServiceSections");
        Assert.AreEqual(2, sections.Items.Count); Assert.IsNull(advanced.FindName("ServicesAutorunsViewTable2"));
        Assert.IsNotNull(advanced.FindName("ServicesAutorunsViewTable1")); Assert.IsNotNull(advanced.FindName("ServicesAutorunsViewTable3"));
        Assert.IsFalse(model.IsWorking); Assert.AreEqual(0, model.Services.Count); Assert.AreEqual(0, model.ScheduledRows.Count);
    }
    private static MaintenanceViewModel Model()
    {
        var model = new MaintenanceViewModel();
        typeof(MaintenanceViewModel).GetField("_journalAvailable", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(model, true);
        return model;
    }
    private static StartupItem Startup => new("Supplied startup", "CurrentUser · Run · 64-bit", @"C:\SuppliedVendor\app.exe", "Supplied vendor", "Đang bật", Convert.ToBase64String([2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]), true);
    private static ServiceItem Service => new("SuppliedService", "Supplied service", @"C:\SuppliedVendor\service.exe", "LocalService", 0x10, 2, 1, "", "", "", 1, false, 0, 0, "Supplied vendor");
    private static ScheduledItem TaskItem => new("\\SuppliedTask", "Supplied task", true, 3, "Supplied user", "Not executed", new string('A', 64), true, "Supplied", "—", "—", 0);

    [TestMethod]
    public void StartupClassificationUsesExactSourceBoundariesAndDoesNotMergeRegistrations()
    {
        Assert.AreEqual(StartupGroup.Logon, StartupCatalog.Describe(Startup).Group);
        Assert.AreEqual(StartupGroup.Logon, StartupCatalog.Describe(Startup with { Source = "CommonStartup" }).Group);
        Assert.AreEqual(StartupGroup.Once, StartupCatalog.Describe(Startup with { Source = "LocalMachine · RunOnce · Registry32" }).Group);
        foreach (var source in new[] { "Vendor · Run · unknown", "FakeRunOnce", "DriversFake · LocalMachine", "ExplorerFake · CurrentUser" })
        {
            var row = Startup with { Source = source };
            Assert.AreEqual(StartupGroup.Unclassified, StartupCatalog.Describe(row).Group, source);
            Assert.IsFalse(MaintenanceView.MatchesStartupSource(row, 1));
            Assert.IsFalse(MaintenanceView.MatchesStartupSource(row, 2));
            Assert.IsFalse(MaintenanceView.MatchesStartupSource(row, 3));
            Assert.IsFalse(MaintenanceView.MatchesStartupSource(row, 10));
        }
        var driver = Startup with { Source = "Drivers · LocalMachine · Registry64\\SYSTEM", CanToggle = false, Approval = null };
        Assert.AreEqual(StartupGroup.System, StartupCatalog.Describe(driver).Group);
        var sameName = Startup with { Source = "LocalMachine · Run · 64-bit", CanToggle = false, Approval = null };
        var rows = StartupCatalog.Collect([Startup, sameName], (_, _) => [], CancellationToken.None);
        Assert.AreEqual(2, rows.Count); Assert.AreEqual(1, rows.Count(row => row.CanToggle));
    }

    [TestMethod]
    public async Task InvalidStartupDataKeepsOldRowsReadonlyAndStartupOnlyDiscardsInstalledRows()
    {
        using var model = Model();
        await model.ReadAppsCoreAsync(() => ([Startup], [new InstalledApplication("Supplied", "1", "Supplied", "Fixture") { EntryId = "Fixture" }]), startupOnly: true);
        Assert.AreEqual(0, model.InstalledApplications.Count);
        model.SelectedStartup = Startup; Assert.IsTrue(model.CanChangeStartup);
        await model.ReadAppsCoreAsync(() => throw new InvalidDataException("Supplied malformed inventory"), startupOnly: true);
        Assert.AreEqual(1, model.StartupItems.Count); Assert.IsNull(model.SelectedStartup);
        model.SelectedStartup = Startup;
        Assert.IsFalse(model.CanChangeStartup); Assert.IsFalse(model.CanRestoreStartup);
        StringAssert.Contains(model.AppsStatus, "dữ liệu cũ");
    }

    [TestMethod]
    public void DeepInventoryIsFixedBoundedAndCannotEnableMutations()
    {
        var rows = StartupCatalog.Collect([Startup], (probe, _) => [Startup with { Name = probe.Category, Source = probe.Category }], CancellationToken.None);
        Assert.AreEqual(StartupCatalog.Probes.Count + 1, rows.Count);
        Assert.AreEqual(1, rows.Count(row => row.CanToggle));
        Assert.IsTrue(rows.Where(row => row.Name != Startup.Name).All(row => row.Approval is null));
        foreach (var category in new[] { "Winlogon", "AppInit", "IFEO", "Active Setup", "BootExecute", "AppCertDlls", "LSA", "Print Monitors" })
        { Assert.IsTrue(rows.Any(row => row.Source == category), category); }
        var queries = 0;
        var capped = StartupCatalog.Collect(Enumerable.Repeat(Startup, StartupCatalog.MaximumRows + 1), (_, _) => { queries++; return []; }, CancellationToken.None);
        Assert.AreEqual(StartupCatalog.MaximumRows + 1, capped.Count); Assert.AreEqual(0, queries);
        Assert.IsTrue(MaintenanceViewModel.IsStartupSourceIssue(capped[^1]));
        Assert.ThrowsExactly<OperationCanceledException>(() => StartupCatalog.Collect([], (_, _) => [], new CancellationToken(true)));
    }
    [TestMethod]
    public void FailedSourceRemainsAnExplicitGapAndRunOnceCannotBorrowRunApproval()
    {
        var queries = 0;
        var rows = StartupCatalog.Collect([], (probe, _) => ++queries == 1 ? throw new UnauthorizedAccessException("Supplied missing source") : [], CancellationToken.None);
        Assert.AreEqual(StartupCatalog.Probes.Count, queries); Assert.AreEqual(1, rows.Count);
        Assert.IsTrue(MaintenanceViewModel.IsStartupSourceIssue(rows[0]));
        var once = StartupCatalog.ToStartup(new("Supplied once", "CurrentUser · RunOnce", "Not executed", "Supplied", "Chạy một lần · chỉ đọc", "Supplied"));
        Assert.IsFalse(once.CanToggle); Assert.IsNull(once.Approval); Assert.IsTrue(MaintenanceView.MatchesStartupGroup(once, 1));
    }
    [TestMethod]
    public async Task ServiceRefreshFailureRevokesSelectionPreviewProfileAndExecution()
    {
        using var model = Model(); model.ServiceProfile = "Expert";
        await model.ReadServicesCoreAsync(_ => [Service]); model.ServiceSelected = model.Services[0];
        Assert.IsFalse(model.CanServiceChange); // Selection starts at the current mode, not an implicit change.
        model.ServiceMode = model.ServiceModes.Single(mode => mode.Value == 3);
        Assert.IsTrue(model.CanServiceChange); var before = model.PreviewService(); Assert.IsNotNull(before);
        await model.ReadServicesCoreAsync(_ => throw new IOException("Supplied failure"));
        Assert.IsNull(model.ServiceSelected); Assert.AreEqual(1, model.Services.Count); Assert.IsFalse(model.CanServiceChange);
        model.ServiceSelected = Service;
        Assert.IsNull(model.PreviewService()); Assert.IsFalse(model.CanProfileAdd); Assert.IsFalse(model.CanProfileApply); Assert.IsFalse(model.CanProfileRestore);
        await model.ChangeServiceAsync(before, false); await model.RunServiceProfileAsync(null, true);
        StringAssert.Contains(model.ServiceStatus, "dữ liệu cũ");
        await model.ReadServicesCoreAsync(_ => [Service]); model.ServiceSelected = Service;
        model.ServiceMode = model.ServiceModes.Single(mode => mode.Value == 3);
        Assert.IsTrue(model.CanServiceChange);
        model.ServiceSelected = Service with { Binary = @"C:\SuppliedOther\changed.exe" }; Assert.IsFalse(model.CanServiceChange);
    }
    [TestMethod]
    public async Task TaskAndAutorunFailureRetainsRowsButRejectsStaleActions()
    {
        using var model = Model();
        var autorun = new AutorunItem(Startup.Name, Startup.Source, Startup.Command, Startup.Publisher, Startup.State, "Supplied", Startup);
        await model.ReadAutorunsCoreAsync(_ => [autorun]); model.AutorunSelected = autorun; Assert.IsTrue(model.CanAutorunChange);
        await model.ReadAutorunsCoreAsync(_ => throw new OperationCanceledException("Supplied cancel"));
        Assert.IsNull(model.AutorunSelected); model.AutorunSelected = autorun;
        Assert.IsFalse(model.CanAutorunChange); Assert.IsFalse(model.CanAutorunRestore); Assert.AreEqual(1, model.Autoruns.Count);
        await model.ChangeAutorunAsync(false); StringAssert.Contains(model.AutorunStatus, "dữ liệu cũ");
        await model.ReadTasksCoreAsync(_ => [TaskItem]); model.ScheduledSelected = TaskItem; Assert.IsTrue(model.CanTaskChange);
        var receipt = model.PreviewTask(); Assert.IsNotNull(receipt);
        await model.ReadTasksCoreAsync(_ => throw new UnauthorizedAccessException("Supplied failure"));
        Assert.IsNull(model.ScheduledSelected); model.ScheduledSelected = TaskItem;
        Assert.IsFalse(model.CanTaskChange); Assert.IsFalse(model.CanTaskRestore); Assert.IsNull(model.PreviewTask()); Assert.AreEqual(1, model.ScheduledRows.Count);
        await model.ChangeTaskAsync(receipt, false); StringAssert.Contains(model.ScheduledStatus, "dữ liệu cũ");
        await model.ReadTasksCoreAsync(_ => [TaskItem]); model.ScheduledSelected = TaskItem; Assert.IsTrue(model.CanTaskChange);
    }
    [TestMethod]
    public async Task StartupOnlySnapshotNeverExposesInstalledApplicationsAndFiltersDeepSources()
    {
        using var model = Model();
        await model.ReadAppsCoreAsync(() => ([Startup, Startup with { Name = "Boot", Source = "BootExecute · LocalMachine", CanToggle = false, Approval = null }], []), startupOnly: true);
        Assert.AreEqual(0, model.InstalledApplications.Count); Assert.IsFalse(model.AppsStatusLine.Contains("desktop", StringComparison.Ordinal));
        model.SelectedStartup = Startup; Assert.IsTrue(model.CanChangeStartup);
        model.SelectedStartup = Startup with { Source = "Different registration" }; Assert.IsFalse(model.CanChangeStartup);
        Assert.IsTrue(MaintenanceView.MatchesStartupSource(model.StartupItems[1], 6));
        Assert.IsFalse(MaintenanceView.MatchesStartupSource(model.StartupItems[1], 1));
    }
}

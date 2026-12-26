using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class MaintenanceAuditTests
{
    private static MaintenanceViewModel Model()
    {
        var model = new MaintenanceViewModel();
        typeof(MaintenanceViewModel).GetField("_journalAvailable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(model, true);
        return model;
    }
    private sealed class QueuedContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<Action> _actions = new();
        public override void Post(SendOrPostCallback callback, object? state) => _actions.Enqueue(() => callback(state));
        internal void Drain() { while (_actions.TryDequeue(out var action)) { action(); } }
    }
    [TestMethod]
    public void PostedProgressRechecksLifetimeOnDeliveryInsteadOfOverwritingFinalResults()
    {
        var previous = SynchronizationContext.Current; var context = new QueuedContext(); var active = true; var text = "initial";
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            var progress = new MaintenanceOperationProgress(value => text = value, () => active);
            SynchronizationContext.SetSynchronizationContext(null);
            progress.Report("queued before completion"); active = false; text = "final"; context.Drain();
            Assert.AreEqual("final", text);
            progress.Report("late after completion"); context.Drain(); Assert.AreEqual("final", text);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
    [TestMethod]
    public async Task ManualTimeoutEndsBusyStateWithoutRetryOrLateProgress()
    {
        using var model = Model();
        var choice = model.RepairChoices[0];
        IProgress<string>? late = null;
        var calls = 0;
        var history = 0;
        await model.RepairCoreAsync(choice, (_, progress) =>
        {
            calls++;
            late = progress;
            return Task.FromException<RepairResult>(new TimeoutException("private-detail"));
        }, () => { history++; return Task.CompletedTask; });
        late!.Report("late");
        Assert.AreEqual(1, calls);
        Assert.AreEqual(1, history);
        Assert.IsTrue(model.CanManage);
        Assert.IsFalse(model.RepairActive);
        Assert.IsFalse(model.CanSuggestedRepair);
        StringAssert.Contains(model.RepairStatus, choice.Name);
        Assert.IsFalse((model.RepairStatus + model.RepairOutput + model.RepairNextStep).Contains("private-detail"));
        Assert.AreNotEqual("late", model.RepairOutput);
    }
    [TestMethod]
    public async Task ManualRepairFinalOutputCannotBecomeRunningAgainFromLateProgress()
    {
        using var model = Model(); IProgress<string>? captured = null; var calls = 0;
        var choice = model.RepairChoices.Single(row => row.Task == WindowsRepairTask.CheckHealth);
        await model.RepairCoreAsync(choice, (task, progress) =>
        {
            Assert.AreEqual(WindowsRepairTask.CheckHealth, task); captured = progress; calls++;
            return Task.FromResult(new RepairResult("Completed", "Supplied check complete", 0, false, "Supplied final output"));
        }, () => Task.CompletedTask);
        var finalStatus = model.RepairStatus; captured!.Report("Supplied delayed output");
        Assert.AreEqual(finalStatus, model.RepairStatus); Assert.AreEqual("Supplied final output", model.RepairOutput);
        Assert.AreEqual(1, calls); Assert.IsTrue(model.CanManage); Assert.IsFalse(model.RepairActive);
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task AnalysisTimeoutKeepsFailedGroupOutAndHonorsCancellation(bool cancel)
    {
        using var model = Model();
        var rows = model.CleanupGroups.Where(row => row.Kind is CleanupKind.Components or CleanupKind.Delivery).ToArray();
        foreach (var row in rows) { row.Selected = true; }
        var calls = 0;
        await model.AnalyzeCleanupCoreAsync((_, _) =>
        {
            if (++calls == 1)
            {
                return cancel ? Task.FromCanceled<RepairResult>(new CancellationToken(true))
                    : Task.FromException<RepairResult>(new TimeoutException("sensitive"));
            }
            return Task.FromResult(new RepairResult("Ready", "supported", 0, false, ""));
        }, () => Task.CompletedTask);
        Assert.AreEqual(cancel ? 1 : 2, calls);
        Assert.IsFalse(rows[0].Ready);
        Assert.IsFalse(rows[0].Details.Contains("sensitive"));
        Assert.AreEqual(!cancel, rows[1].Ready);
        if (!cancel) { Assert.IsFalse(rows[0].Selected); }
        Assert.IsTrue(model.CanManage);
    }
    [TestMethod]
    public async Task CleanupAnalysisPreservesEachFinalResultAndAdmitsTheSupportedAction()
    {
        using var model = Model(); var rows = model.CleanupGroups.Where(row => row.Kind is CleanupKind.Components or CleanupKind.Delivery).ToArray();
        foreach (var row in rows) { row.Selected = true; }
        IProgress<string>? first = null; var calls = 0;
        await model.AnalyzeCleanupCoreAsync((task, progress) =>
        {
            Assert.IsTrue(task is WindowsRepairTask.AnalyzeComponents or WindowsRepairTask.AnalyzeDelivery);
            if (calls++ == 0) { first = progress; }
            else { first!.Report("Delayed output from the previous source"); }
            return Task.FromResult(new RepairResult("Ready", "Supplied eligibility confirmed", 0, false, "Supplied " + task));
        }, () => Task.CompletedTask);
        Assert.AreEqual(2, calls); Assert.IsTrue(rows.All(row => row.Ready && row.Selected));
        var details = rows.Select(row => row.Details).ToArray(); first!.Report("Late after all analysis finished");
        CollectionAssert.AreEqual(details, rows.Select(row => row.Details).ToArray());
        Assert.IsTrue(model.CanCleanupAction); Assert.AreEqual("Xem trước", model.CleanupAction);
    }
    [TestMethod]
    public void MalformedStartupReceiptScopeCannotCrashRecoveryOrBorrowAuthority()
    {
        var before = Convert.ToBase64String(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        var after = Convert.ToBase64String(new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        var row = new StartupItem("Supplied", "CurrentUser · Run · 64-bit", @"C:\Supplied\App.exe", "Supplied vendor", "Đang tắt", after, true);
        var receipt = new StartupReceipt(row.Name, StartupManager.Hash(row.Command), before, after) { Operation = Guid.NewGuid() };
        MaintenanceHistoryEntry Record(StartupReceipt item) => new(DateTimeOffset.UtcNow, StartupManager.DisableAction, "Completed", "NXSTARTUP1:" + JsonSerializer.Serialize(item));
        Assert.IsNotNull(StartupManager.FindRestore(row, [Record(receipt)]), "Recognized legacy HKCU receipts remain compatible.");
        Assert.IsNull(StartupManager.FindRestore(row, [Record(receipt with { Scope = null! })]));
        Assert.IsNull(StartupManager.FindRestore(row, [Record(receipt with { Scope = new string('x', 129) })]));
    }
    [TestMethod]
    public async Task RefreshClearsOneRunOptionsEvenWhenRunnerThrowsBeforeReturningTask()
    {
        var calls = 0;
        using var model = new WindowsRefreshViewModel(() => null, (_, _) => throw new AssertFailedException("Wrong runner"),
            plannedRunner: (plan, _, _) =>
            {
                Assert.IsTrue(plan.Network && plan.Store && plan.Policies); calls++;
                throw new System.ComponentModel.Win32Exception(5, "Supplied permission failure");
            });
        model.Network = model.Store = model.Policies = true;
        await model.RunAsync();
        Assert.AreEqual(1, calls); Assert.IsFalse(model.IsBusy); Assert.IsTrue(model.HasDetails);
        Assert.IsFalse(model.Network || model.Store || model.Policies);
        StringAssert.Contains(model.Details, "Supplied permission failure");
    }
    [TestMethod]
    public async Task StartupCoverageExplainsActionSupportAndSourceGapsWithoutNativeLookup()
    {
        using var model = Model(); var language = UiText.Instance.Language;
        try
        {
            UiText.SetLanguage("vi");
            var row = new StartupItem("Supplied", "CurrentUser · Run · 64-bit", "Not executed", "Supplied publisher", "Đang bật", null, true);
            await model.ReadAppsCoreAsync(() => ([row, row with { Name = "Supplied folder", Source = "Startup", CanToggle = false }], []), startupOnly: true);
            var report = model.StartupAvailabilityReport();
            StringAssert.Contains(report, "Nhật ký thay đổi: Sẵn sàng"); StringAssert.Contains(report, "Có thể bật/tắt: 1");
            StringAssert.Contains(report, "Chưa hỗ trợ bật/tắt: 1");
            await model.ReadAppsCoreAsync(() => throw new IOException("Supplied read failure"), startupOnly: true);
            StringAssert.Contains(model.StartupAvailabilityReport(), "Dữ liệu cũ · chỉ xem");
            Assert.IsFalse(model.CanChangeStartup);
        }
        finally { UiText.SetLanguage(language); }
    }
    [STATestMethod]
    public void CompactWindowsRefreshProgressDoesNotRebuildTheVisibleStepContainers()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var completion = new TaskCompletionSource<RefreshResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        IProgress<RefreshProgress>? progress = null;
        var view = new WindowsRefreshView(() => null, (updates, _) => { progress = updates; return completion.Task; }, loadHistory: false);
        var size = new System.Windows.Size(425, 317);
        void Arrange()
        {
            view.Measure(size); view.Arrange(new System.Windows.Rect(size)); view.UpdateLayout();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(static () => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
        Arrange(); var run = view.Model.RunAsync(); Arrange();
        var list = (System.Windows.Controls.ItemsControl)view.FindName("StepList");
        var source = list.ItemsSource; var first = list.ItemContainerGenerator.ContainerFromIndex(0);
        for (var index = 0; index < 20; index++)
        {
            progress!.Report(new(0, "Running", "Supplied progress " + index)); Arrange();
            Assert.AreSame(source, list.ItemsSource); Assert.AreSame(first, list.ItemContainerGenerator.ContainerFromIndex(0));
        }
        completion.SetResult(new(Guid.NewGuid(), "Completed", false, false,
            Enumerable.Range(0, 4).Select(index => new RefreshProgress(index, "Completed", "Supplied final result")).ToArray()));
        ProductExperienceTests.PumpFixtureTask(run);
        Assert.IsFalse(view.Model.IsBusy);
    }
}

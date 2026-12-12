using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class WindowsRefreshMaintenanceTests
{
    private sealed class Updates : IProgress<RefreshProgress> { public void Report(RefreshProgress value) { } }
    private static RepairResult Healthy(WindowsRepairTask task) => WindowsRepair.Interpret(task, 0,
        task == WindowsRepairTask.ScanHealth ? "No component store corruption detected." : "Windows Resource Protection did not find any integrity violations.");
    private static RepairResult Analyze(bool ready) => WindowsCleanupTasks.Interpret(WindowsRepairTask.AnalyzeComponents, 0,
        "Component Store Cleanup Recommended : " + (ready ? "Yes" : "No"));
    private static WindowsServicingState Idle() => new(false, false);

    [TestMethod]
    public void EveryFixedModeRejectsTasksOutsideItsConsent()
    {
        foreach (var task in Enum.GetValues<WindowsRepairTask>())
        {
            var read = task is WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles;
            var repair = task is WindowsRepairTask.RestoreHealth or WindowsRepairTask.RepairFiles;
            Assert.AreEqual(read, WindowsRefresh.AllowsTask(true, false, task));
            Assert.AreEqual(read || repair, WindowsRefresh.AllowsTask(false, false, task));
            Assert.AreEqual(read || task == WindowsRepairTask.AnalyzeComponents, WindowsRefresh.AllowsTask(true, true, task));
            Assert.AreEqual(read || repair || task is WindowsRepairTask.AnalyzeComponents or WindowsRepairTask.CleanComponents, WindowsRefresh.AllowsTask(false, true, task));
        }
        Assert.IsFalse(WindowsRefresh.AllowsTask(false, true, (WindowsRepairTask)255));
    }

    [TestMethod]
    public async Task HealthySystemWithNoCleanupRecommendationOnlyRunsThreeChecks()
    {
        var calls = new List<WindowsRepairTask>(); var saved = new List<RefreshResult>();
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        { calls.Add(task); return Task.FromResult(task == WindowsRepairTask.AnalyzeComponents ? Analyze(false) : Healthy(task)); },
            saved.Add, new Updates(), () => true, Idle, false, default);
        Assert.HasCount(3, calls); Assert.AreEqual("Completed", result.State); Assert.AreEqual("NotNeeded", result.Maintenance!.State);
        Assert.IsFalse(result.RepairAttempted); Assert.IsFalse(result.Maintenance.Attempted);
        Assert.IsTrue(saved.Take(saved.Count - 1).All(snapshot => snapshot.State == "Running"));
    }

    [TestMethod]
    public async Task RepairThenRecommendedCleanupIsBoundedAndRechecksBothIntegritySourcesAfterCleanup()
    {
        var calls = new List<WindowsRepairTask>(); var analyses = 0; var stores = 0; var files = 0;
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        {
            calls.Add(task);
            var output = task switch
            {
                WindowsRepairTask.ScanHealth when ++stores == 1 => "The component store is repairable.",
                WindowsRepairTask.RestoreHealth => "The restore operation completed successfully.",
                WindowsRepairTask.VerifyFiles when ++files == 1 => "Windows Resource Protection found integrity violations.",
                WindowsRepairTask.RepairFiles => "Windows Resource Protection found corrupt files and successfully repaired them.",
                WindowsRepairTask.CleanComponents => "The operation completed successfully.",
                _ => ""
            };
            return Task.FromResult(task == WindowsRepairTask.AnalyzeComponents ? Analyze(++analyses == 1) : output.Length > 0 ? WindowsRepair.Interpret(task, 0, output) : Healthy(task));
        }, _ => { }, new Updates(), () => true, Idle, false, default);
        Assert.AreEqual("Completed", result.State); Assert.IsTrue(result.RepairAttempted);
        Assert.AreEqual("Verified", result.Maintenance!.State); Assert.IsTrue(result.Maintenance.Attempted);
        Assert.HasCount(11, calls); Assert.AreEqual(WindowsRepairTask.ScanHealth, calls[^2]); Assert.AreEqual(WindowsRepairTask.VerifyFiles, calls[^1]);
        Assert.AreEqual(1, calls.Count(task => task == WindowsRepairTask.CleanComponents));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task PendingRestartOrBusyWindowsStopsBeforeEveryTool(bool restart)
    {
        var calls = 0;
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task => { calls++; return Task.FromResult(Healthy(task)); },
            _ => { }, new Updates(), () => true, () => new(restart, !restart), false, default);
        Assert.AreEqual(0, calls); Assert.AreEqual(restart, result.RestartRequired); Assert.IsFalse(result.RepairAttempted);
        Assert.AreNotEqual("Completed", result.State); Assert.IsFalse(result.Maintenance!.Attempted);
    }

    [TestMethod]
    public async Task VerificationOnlyMayReportRemainingCleanupButNeverRunsIt()
    {
        var calls = new List<WindowsRepairTask>();
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        { calls.Add(task); return Task.FromResult(task == WindowsRepairTask.AnalyzeComponents ? Analyze(true) : Healthy(task)); },
            _ => { }, new Updates(), () => true, Idle, true, default);
        Assert.IsTrue(result.VerificationOnly); Assert.HasCount(3, calls); Assert.AreEqual("Partial", result.State);
        Assert.IsFalse(result.RepairAttempted); Assert.IsFalse(result.Maintenance!.Attempted);
        Assert.IsFalse(calls.Any(task => task is WindowsRepairTask.CleanComponents or WindowsRepairTask.RestoreHealth or WindowsRepairTask.RepairFiles));
    }

    [TestMethod]
    public async Task UnknownRecommendationCannotAuthorizeCleanupAndBusyTransitionPreservesIntegrityResult()
    {
        foreach (var busy in new[] { false, true })
        {
            var reads = 0; var calls = new List<WindowsRepairTask>();
            var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
            { calls.Add(task); return Task.FromResult(task == WindowsRepairTask.AnalyzeComponents ? new("Unverified", "Supplied unknown output", 0, false, "") : Healthy(task)); },
                _ => { }, new Updates(), () => true, () => new(false, busy && ++reads > 1), false, default);
            Assert.AreEqual("Partial", result.State); Assert.IsFalse(result.Maintenance!.Attempted);
            Assert.AreEqual("Completed", result.Steps[1].State); Assert.AreEqual("Completed", result.Steps[2].State);
            Assert.IsFalse(calls.Contains(WindowsRepairTask.CleanComponents));
        }
    }

    [TestMethod]
    public async Task CancellationAfterActiveCleanupPreventsFollowupToolsAndCannotClaimCompletion()
    {
        using var stop = new CancellationTokenSource(); var calls = new List<WindowsRepairTask>();
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        {
            calls.Add(task);
            if (task == WindowsRepairTask.CleanComponents) { stop.Cancel(); return Task.FromResult(WindowsCleanupTasks.Interpret(task, 0, "The operation completed successfully.")); }
            return Task.FromResult(task == WindowsRepairTask.AnalyzeComponents ? Analyze(true) : Healthy(task));
        }, _ => { }, new Updates(), () => true, Idle, false, stop.Token);
        Assert.AreEqual("Partial", result.State); Assert.IsTrue(result.Maintenance!.Attempted); Assert.AreEqual("Unverified", result.Maintenance.State);
        Assert.AreEqual(WindowsRepairTask.CleanComponents, calls[^1]);
    }

    [TestMethod]
    public async Task PersistenceFailureBeforeCleanupPreventsTheMutation()
    {
        var calls = new List<WindowsRepairTask>();
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        { calls.Add(task); return Task.FromResult(task == WindowsRepairTask.AnalyzeComponents ? Analyze(true) : Healthy(task)); },
            snapshot => { if (snapshot.State == "Running" && snapshot.Steps[3].Task == WindowsRepairTask.CleanComponents) { throw new IOException("Owned supplied persistence failure"); } },
            new Updates(), () => true, Idle, false, default);
        Assert.AreEqual("Unverified", result.State); Assert.IsFalse(calls.Contains(WindowsRepairTask.CleanComponents));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ARemainingRecommendationOrFailedIntegrityRecheckCannotClaimCompletion(bool integrityFailure)
    {
        var analyses = 0; var cleaned = false; var calls = new List<WindowsRepairTask>();
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        {
            calls.Add(task);
            if (task == WindowsRepairTask.CleanComponents) { cleaned = true; return Task.FromResult(WindowsCleanupTasks.Interpret(task, 0, "The operation completed successfully.")); }
            if (task == WindowsRepairTask.AnalyzeComponents) { return Task.FromResult(Analyze(++analyses == 1 || !integrityFailure)); }
            if (cleaned && integrityFailure) { return Task.FromResult(WindowsRepair.Interpret(task, 0, "The component store is repairable.")); }
            return Task.FromResult(Healthy(task));
        }, _ => { }, new Updates(), () => true, Idle, false, default);
        Assert.AreEqual("Partial", result.State); Assert.AreEqual("Unverified", result.Maintenance!.State);
        Assert.IsTrue(result.Maintenance.Attempted); Assert.AreEqual(1, calls.Count(task => task == WindowsRepairTask.CleanComponents));
    }

    [TestMethod]
    public async Task NewReceiptsReopenWithBoundedElevenToolDetailsAndRejectFalseReadonlyCleanup()
    {
        RefreshResult? result = null;
        await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task => Task.FromResult(task == WindowsRepairTask.AnalyzeComponents ? Analyze(false) : Healthy(task)),
            snapshot => result = snapshot, new Updates(), () => true, Idle, false, default);
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var directory = Path.Combine(root, "maintenance");
            using (var journal = new MaintenanceJournal(directory, result!.Operation, WindowsRefresh.Action, new string('C', 64)))
            {
                Assert.ThrowsExactly<IOException>(() => WindowsRefresh.Save(journal, result with { VerificationOnly = true, Maintenance = new("Verified", "Invalid readonly mutation", true) }));
                for (var index = 0; index < 11; index++) { WindowsRefresh.SaveToolLog(journal, WindowsRepairTask.AnalyzeComponents,
                    new("Partial", new string('S', 240), 0, false, new string('L', 12000)) { NextStep = new string('N', 400) }); }
                WindowsRefresh.Save(journal, result);
            }
            Assert.AreEqual("NotNeeded", WindowsRefresh.ReadLatest(directory)!.Maintenance!.State);
            Assert.IsTrue(WindowsRefresh.ReadDetails(result!.Operation, directory).Length <= 16000);
            var nextOperation = Guid.NewGuid();
            using (var journal = new MaintenanceJournal(directory, nextOperation, WindowsRefresh.Action, new string('D', 64)))
            {
                var pending = result with { Operation = nextOperation, State = "Running", Maintenance = new("Pending", "Integrity passed; maintenance pending", false) };
                WindowsRefresh.Save(journal, pending);
            }
            var interrupted = WindowsRefresh.ReadLatest(directory)!;
            Assert.AreEqual("Unverified", interrupted.State); Assert.AreEqual("Unverified", interrupted.Maintenance!.State);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
}

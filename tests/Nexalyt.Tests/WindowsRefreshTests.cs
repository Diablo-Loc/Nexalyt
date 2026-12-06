using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class WindowsRefreshTests
{
    private sealed class Updates : IProgress<RefreshProgress>
    {
        public List<RefreshProgress> Items { get; } = [];
        public void Report(RefreshProgress value) => Items.Add(value);
    }
    private static RepairResult Supplied(WindowsRepairTask task, string output, int exit = 0) => WindowsRepair.Interpret(task, exit, output);
    private static RepairResult Healthy(WindowsRepairTask task) => Supplied(task, task == WindowsRepairTask.ScanHealth
        ? "No component store corruption detected." : "Windows Resource Protection did not find any integrity violations.");

    [TestMethod]
    public async Task HealthyWindowsOnlyRunsTwoChecksAndSkipsAdditionalVerification()
    {
        var tasks = new List<WindowsRepairTask>(); var saved = new List<RefreshResult>(); var updates = new Updates();
        var result = await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task => { tasks.Add(task); return Task.FromResult(Healthy(task)); }, saved.Add, updates, () => true, default);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.VerifyFiles }, tasks);
        Assert.AreEqual("Completed", result.State); Assert.IsFalse(result.RepairAttempted); Assert.AreEqual("Skipped", result.Steps[3].State);
        Assert.AreSame(result, saved[^1]); Assert.IsTrue(saved.Take(saved.Count - 1).All(row => row.State == "Running"));
    }

    [TestMethod]
    public async Task BothKindsOfCorruptionAreRepairedOnceAndMustPassFreshVerification()
    {
        var expected = new Queue<(WindowsRepairTask Task, string Text)>([
            (WindowsRepairTask.ScanHealth, "The component store is repairable."),
            (WindowsRepairTask.RestoreHealth, "The restore operation completed successfully."),
            (WindowsRepairTask.ScanHealth, "No component store corruption detected."),
            (WindowsRepairTask.VerifyFiles, "Windows Resource Protection found integrity violations."),
            (WindowsRepairTask.RepairFiles, "Windows Resource Protection found corrupt files and successfully repaired them."),
            (WindowsRepairTask.VerifyFiles, "Windows Resource Protection did not find any integrity violations.")]);
        var result = await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task =>
        { var next = expected.Dequeue(); Assert.AreEqual(next.Task, task); return Task.FromResult(Supplied(task, next.Text)); }, _ => { }, new Updates(), () => true, default);
        Assert.HasCount(0, expected); Assert.AreEqual("Completed", result.State); Assert.IsTrue(result.RepairAttempted);
        Assert.IsTrue(result.Steps.All(step => step.State == "Completed"));
    }

    [TestMethod]
    public async Task RepairMessageCannotSubstituteForVerificationAndNeverLoopsOnRemainingCorruption()
    {
        var calls = 0;
        var result = await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task =>
        {
            calls++;
            return Task.FromResult(task switch
            {
                WindowsRepairTask.ScanHealth => Healthy(task),
                WindowsRepairTask.VerifyFiles => Supplied(task, "Windows Resource Protection found integrity violations."),
                WindowsRepairTask.RepairFiles => Supplied(task, "Windows Resource Protection found corrupt files and successfully repaired them."),
                _ => throw new AssertFailedException()
            });
        }, _ => { }, new Updates(), () => true, default);
        Assert.AreEqual(4, calls); Assert.AreEqual("Partial", result.State); Assert.AreEqual("Partial", result.Steps[3].State);
    }

    [TestMethod]
    public async Task MissingSourceStopsBeforeSfcAndRebootDefersVerification()
    {
        var calls = 0;
        var result = await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task =>
        {
            calls++; return Task.FromResult(task == WindowsRepairTask.ScanHealth ? Supplied(task, "The component store is repairable.") :
                Supplied(task, "The source files could not be found. 0x800f081f", unchecked((int)0x800f081f)));
        }, _ => { }, new Updates(), () => true, default);
        Assert.AreEqual(2, calls); Assert.AreEqual("Partial", result.State); Assert.AreEqual("Failed", result.Steps[1].State);
        Assert.AreEqual("Skipped", result.Steps[2].State);
        var pending = WindowsRepair.Interpret(WindowsRepairTask.VerifyFiles, 0, "There is a system repair pending which requires reboot to complete.");
        Assert.IsTrue(pending.Restart); Assert.AreEqual(RepairEvidence.PendingRestart, pending.Evidence);
        calls = 0;
        result = await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task => { calls++; return Task.FromResult(pending); }, _ => { }, new Updates(), () => true, default);
        Assert.AreEqual(1, calls); Assert.AreEqual("RestartRequired", result.State); Assert.IsTrue(result.RestartRequired);
    }

    [TestMethod]
    public async Task DisconnectOrCancellationDrainsActiveTaskAndPreventsEveryNextTask()
    {
        using var cancel = new CancellationTokenSource();
        var calls = 0; var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = WindowsRefresh.RunCoreAsync(Guid.NewGuid(), async task =>
        { calls++; started.SetResult(); await finish.Task; return Healthy(task); }, _ => { }, new Updates(), () => true, cancel.Token);
        await started.Task; cancel.Cancel(); Assert.IsFalse(pending.IsCompleted); finish.SetResult();
        var result = await pending; Assert.AreEqual(1, calls); Assert.AreEqual("Cancelled", result.State);
        var connected = true; calls = 0;
        result = await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task =>
        { calls++; connected = false; return Task.FromResult(Healthy(task)); }, _ => { }, new Updates(), () => connected, default);
        Assert.AreEqual(1, calls); Assert.AreEqual("Cancelled", result.State);
    }

    [TestMethod]
    public async Task UnknownOrFailedEvidenceNeverGrantsRepairOrHealthyOutcome()
    {
        foreach (var input in new[] { Healthy(WindowsRepairTask.ScanHealth) with { State = "Failed" },
            Supplied(WindowsRepairTask.ScanHealth, "The component store is repairable.") with { State = "Failed" },
            Supplied(WindowsRepairTask.ScanHealth, "Other language / unknown result"),
            Supplied(WindowsRepairTask.ScanHealth, "The component store cannot be repaired.") })
        {
            var calls = 0;
            var result = await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), _ => { calls++; return Task.FromResult(input); }, _ => { }, new Updates(), () => true, default);
            Assert.AreEqual(1, calls); Assert.AreNotEqual("Completed", result.State); Assert.IsFalse(result.RepairAttempted);
        }
        var multiline = Supplied(WindowsRepairTask.VerifyFiles, "Windows Resource\0 Protection\r\ndid not find any integrity violations.");
        Assert.AreEqual(RepairEvidence.Healthy, multiline.Evidence);
    }

    [TestMethod]
    public async Task ReceiptFailurePreventsTheNextToolAndSnapshotsFitExistingJournalBound()
    {
        var saved = new List<RefreshResult>();
        await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task => Task.FromResult(Healthy(task)), saved.Add, new Updates(), () => true, default);
        Assert.IsTrue(saved.All(row => System.Text.Json.JsonSerializer.Serialize(row).Length + 11 <= 3000));
        var calls = 0;
        await Assert.ThrowsExactlyAsync<IOException>(async () => await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task =>
            { calls++; return Task.FromResult(Healthy(task)); }, _ => throw new IOException("owned persistence failure"), new Updates(), () => true, default));
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public void ReopenedResultsRemainHistoricalAndUnfinishedReceiptCannotLookSuccessful()
    {
        var fixture = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(fixture, "refresh-history"); var operation = Guid.NewGuid();
            var steps = Enumerable.Range(0, 4).Select(step => new RefreshProgress(step, "Pending", new string('ệ', 240))).ToArray();
            using (var journal = new MaintenanceJournal(ledger, operation, WindowsRefresh.Action, new string('A', 64)))
            { WindowsRefresh.Save(journal, new(operation, "Running", false, false, steps)); }
            Assert.AreEqual("Unverified", WindowsRefresh.ReadLatest(ledger)!.State);
            using (var journal = new MaintenanceJournal(ledger, Guid.NewGuid(), WindowsRefresh.Action, new string('B', 64)))
            { journal.Append("Started", "Unfinished unknown format"); }
            Assert.ThrowsExactly<IOException>(() => WindowsRefresh.ReadLatest(ledger));
        }
        finally { SafeCleanerTests.RemoveFixture(fixture); }
    }
}

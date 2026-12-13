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
    [DataRow(false)]
    [DataRow(true)]
    public async Task VerificationOnlyIsBoundedToTwoChecksEvenWhenCorruptionRemains(bool corrupt)
    {
        var tasks = new List<WindowsRepairTask>(); var saved = new List<RefreshResult>();
        var result = await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task =>
        {
            tasks.Add(task);
            Assert.IsTrue(task is WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles);
            return Task.FromResult(!corrupt ? Healthy(task) : Supplied(task, task == WindowsRepairTask.ScanHealth
                ? "The component store is repairable." : "Windows Resource Protection found integrity violations."));
        }, saved.Add, new Updates(), () => true, true, CancellationToken.None);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.VerifyFiles }, tasks);
        Assert.IsTrue(result.VerificationOnly); Assert.IsFalse(result.RepairAttempted);
        Assert.AreEqual(corrupt ? "Partial" : "Completed", result.State); Assert.IsFalse(result.RecoverySuggested, "Read-only findings alone do not establish that normal repair has failed.");
        Assert.IsTrue(saved.All(row => row.VerificationOnly && !row.RepairAttempted));
    }

    [TestMethod]
    public async Task VerificationOnlyNeverReportsPositiveCompletionWhenRestartIsPending()
    {
        var tasks = new List<WindowsRepairTask>(); var saved = new List<RefreshResult>();
        var result = await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task =>
        {
            tasks.Add(task); return Task.FromResult(task == WindowsRepairTask.ScanHealth ? Healthy(task) :
                Supplied(task, "Windows Resource Protection did not find any integrity violations. Reboot\r\nis required.", 0));
        }, saved.Add, new Updates(), () => true, true, CancellationToken.None);
        Assert.AreEqual("RestartRequired", result.State); Assert.IsTrue(result.RestartRequired); Assert.IsTrue(result.VerificationOnly);
        Assert.IsFalse(result.RecoverySuggested); Assert.IsFalse(result.RepairAttempted);
        Assert.IsTrue(saved.Any(row => row.State == "Running" && row.RestartRequired));
        Assert.IsFalse(saved.Any(row => row.State == "Completed")); Assert.AreEqual(2, tasks.Count);
    }

    [TestMethod]
    public async Task RecoverySuggestionRequiresKnownSourceOrUnrepairedCorruption()
    {
        foreach (var pair in new[] {
            (Supplied(WindowsRepairTask.ScanHealth, "The component store cannot be repaired."), true),
            (Supplied(WindowsRepairTask.ScanHealth, "0x800f081f The source files could not be found."), true),
            (Supplied(WindowsRepairTask.ScanHealth, "Unknown language / result"), false),
            (Supplied(WindowsRepairTask.ScanHealth, "0x80070005 Access denied", 5), false),
            (Healthy(WindowsRepairTask.ScanHealth), false) })
        {
            var result = await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task => Task.FromResult(task == WindowsRepairTask.ScanHealth ? pair.Item1 : Healthy(task)),
                _ => { }, new Updates(), () => true, CancellationToken.None);
            Assert.AreEqual(pair.Item2, result.RecoverySuggested);
        }
    }

    [TestMethod]
    [DataRow(unchecked((int)0x800f081f), "")]
    [DataRow(unchecked((int)0x800f0906), "Windows chưa tải được tệp cần thiết.")]
    [DataRow(unchecked((int)0x800f0954), "")]
    public async Task ExactSourceExitCodesRemainActionableWithoutEnglishOutput(int exitCode, string output)
    {
        var source = Supplied(WindowsRepairTask.RestoreHealth, output, exitCode);
        Assert.AreEqual("Failed", source.State); Assert.AreEqual(RepairEvidence.SourceUnavailable, source.Evidence);
        Assert.IsFalse(source.Restart);
        Assert.AreEqual(RepairEvidence.Unknown, Supplied(WindowsRepairTask.VerifyFiles, "", exitCode).Evidence,
            "A DISM-specific exit code must not invent a source diagnosis for SFC.");
        var tasks = new List<WindowsRepairTask>();
        var result = await WindowsRefresh.RunCoreAsync(Guid.NewGuid(), task =>
        {
            tasks.Add(task);
            return Task.FromResult(task == WindowsRepairTask.ScanHealth
                ? Supplied(task, "The component store is repairable.") : source);
        }, _ => { }, new Updates(), () => true, CancellationToken.None);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.RestoreHealth }, tasks);
        Assert.AreEqual("Partial", result.State); Assert.IsTrue(result.RecoverySuggested);
        Assert.IsFalse(result.RestartRequired); Assert.IsTrue(result.RepairAttempted);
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
        Assert.AreEqual(2, result.AffectedGroups); Assert.AreEqual(2, result.VerifiedRepairs);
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
        Assert.AreEqual(1, result.AffectedGroups); Assert.AreEqual(0, result.VerifiedRepairs);
        Assert.IsTrue(result.RecoverySuggested);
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
        Assert.IsFalse(result.RecoverySuggested);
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

    [TestMethod]
    public void OldReceiptsDefaultToFullRunAndToolLogsRemainBoundedInTheExactProtectedOperation()
    {
        var operation = Guid.NewGuid();
        var steps = Enumerable.Range(0, 4).Select(step => new RefreshProgress(step, "Completed", "Owned test evidence")).ToArray();
        var oldJson = System.Text.Json.JsonSerializer.Serialize(new { Operation = operation, State = "Completed", RestartRequired = false, RepairAttempted = false, Steps = steps });
        var oldResult = System.Text.Json.JsonSerializer.Deserialize<RefreshResult>(oldJson)!;
        Assert.IsFalse(oldResult.VerificationOnly); Assert.IsFalse(oldResult.RecoverySuggested);
        var fixture = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(fixture, "refresh-detail-log");
            using (var journal = new MaintenanceJournal(ledger, operation, WindowsRefresh.Action, new string('A', 64)))
            {
                Assert.ThrowsExactly<IOException>(() => WindowsRefresh.Save(journal, oldResult with { VerificationOnly = true, RepairAttempted = true }));
                Assert.ThrowsExactly<IOException>(() => WindowsRefresh.Save(journal, oldResult with { RecoverySuggested = true }));
                WindowsRefresh.SaveToolLog(journal, WindowsRepairTask.VerifyFiles,
                    new("Unverified", "Owned supplied failure", 42, false, new string('\\', 12000) + "\r\nNX-ERROR-42"));
                WindowsRefresh.Save(journal, oldResult with { VerificationOnly = true });
            }
            var reopened = WindowsRefresh.ReadLatest(ledger)!;
            Assert.IsTrue(reopened.VerificationOnly); Assert.AreEqual("Completed", reopened.State);
            var details = WindowsRefresh.ReadDetails(operation, ledger);
            StringAssert.Contains(details, "NX-ERROR-42"); StringAssert.Contains(details, "Exit=42");
            StringAssert.Contains(details, "Bounded tail"); Assert.IsTrue(details.Length < 4000);
            Assert.ThrowsExactly<FileNotFoundException>(() => WindowsRefresh.ReadDetails(Guid.NewGuid(), ledger));
            using (var journal = new MaintenanceJournal(ledger, Guid.NewGuid(), WindowsRefresh.Action, new string('B', 64)))
            { WindowsRefresh.SaveToolLog(journal, WindowsRepairTask.ScanHealth, Healthy(WindowsRepairTask.ScanHealth)); }
            Assert.ThrowsExactly<IOException>(() => WindowsRefresh.ReadLatest(ledger), "A final tool log alone must not select an older successful snapshot.");
        }
        finally { SafeCleanerTests.RemoveFixture(fixture); }
    }
}

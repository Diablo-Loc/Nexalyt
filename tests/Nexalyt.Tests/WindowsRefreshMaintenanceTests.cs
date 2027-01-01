using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class WindowsRefreshMaintenanceTests
{
    [TestMethod]
    [DataRow("scan")]
    [DataRow("restore")]
    [DataRow("files")]
    [DataRow("analysis")]
    public async Task FailedCheckStillRunsIndependentToolsAndKeepsTheFailure(string mode)
    {
        var root = SafeCleanerTests.CreateFixture();
        var operation = Guid.NewGuid();
        var plan = new RefreshPlan(true, true, true);
        var calls = new List<WindowsRepairTask>();
        var effects = new List<RefreshAction>();
        var failed = mode switch
        {
            "scan" => WindowsRepairTask.ScanHealth,
            "restore" => WindowsRepairTask.RestoreHealth,
            "files" => WindowsRepairTask.VerifyFiles,
            _ => WindowsRepairTask.AnalyzeComponents
        };
        Task<RepairResult> Tool(WindowsRepairTask task)
        {
            calls.Add(task);
            if (task == failed) { return Task.FromResult(WindowsRepair.Interpret(task, 5, "fixture")); }
            if (task == WindowsRepairTask.ScanHealth && mode == "restore")
            { return Task.FromResult(WindowsRepair.Interpret(task, 0, "The component store is repairable.")); }
            return Task.FromResult(Healthy(task));
        }
        try
        {
            RefreshResult result;
            using (var journal = new MaintenanceJournal(root, operation, WindowsRefresh.Action, new string('C', 64)))
            {
                void Save(RefreshResult value) => WindowsRefresh.Save(journal, value);
                var core = await WindowsRefreshMaintenance.RunAsync(operation, Tool, x => Save(WindowsRefreshPlan.Attach(x, plan)),
                    new Updates(), () => true, Idle, false, default, true);
                Assert.IsTrue(WindowsRefreshPlan.EndedChecks(core));
                Assert.AreEqual(1, calls.Count(t => t == WindowsRepairTask.VerifyFiles));
                Assert.DoesNotContain(WindowsRepairTask.RepairFiles, calls);
                Assert.DoesNotContain(WindowsRepairTask.CleanComponents, calls);
                var first = await WindowsRefreshPlan.RunPhaseAsync(WindowsRefreshPlan.Attach(core, plan), true, Tool,
                    Save, new Updates(), () => true, Idle, default, true);
                result = await WindowsRefreshPlan.RunPhaseAsync(first, false, Tool, Save, new Updates(), () => true, Idle, default, true);
            }
            var done = await RefreshBatch.FinishAsync(result, new(), action =>
            {
                effects.Add(action);
                return Task.FromResult(new RefreshEffect(action, "Completed"));
            }, new Updates(), default, root);
            CollectionAssert.AreEqual(plan.Tasks, calls.TakeLast(3).ToArray());
            CollectionAssert.AreEqual(new[] { RefreshAction.Account, RefreshAction.SystemTemp }, effects);
            Assert.AreNotEqual("Completed", done.State);
            var reopened = WindowsRefresh.ReadLatest(root)!;
            Assert.AreEqual(done.State, reopened.State);
            Assert.AreEqual(2, reopened.Batch!.Results.Count);
            Assert.IsTrue(reopened.Steps.Any(s => s.Task == failed && s.Detail.Contains("Exit=5", StringComparison.Ordinal)));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task DeferredWindowsRunsDnsOldUserTempAndReportOnly(bool restart)
    {
        var calls = new List<WindowsRepairTask>();
        WindowsServicingState Busy() => new(restart, !restart);
        var core = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), _ => throw new AssertFailedException(),
            _ => { }, new Updates(), () => true, Busy, false, default);
        var plan = new RefreshPlan(true, true, true);
        Task<RepairResult> Run(WindowsRepairTask task)
        {
            calls.Add(task);
            return Task.FromResult(WindowsRepair.Interpret(task, 0, "fixture"));
        }
        var first = await WindowsRefreshPlan.RunPhaseAsync(WindowsRefreshPlan.Attach(core, plan), true, Run,
            _ => { }, new Updates(), () => true, Busy, default, true);
        Assert.AreEqual("Running", first.State);
        var final = await WindowsRefreshPlan.RunPhaseAsync(first, false, Run,
            _ => { }, new Updates(), () => true, Busy, default, true);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.FlushDns, WindowsRepairTask.UserPolicyReport }, calls);
        var seen = new List<RefreshAction>();
        var finished = await RefreshBatch.FinishAsync(final, new(Delivery: true, GroupPolicy: true, Winsock: true), action =>
        {
            seen.Add(action);
            return Task.FromResult(new RefreshEffect(action, "Completed"));
        }, new Updates(), default);
        CollectionAssert.AreEqual(new[] { RefreshAction.Account }, seen);
        Assert.AreEqual(restart ? "RestartRequired" : "Partial", finished.State);
        Assert.AreEqual(4, finished.Batch!.Results.Count(r => r.State == "Skipped"));
        Assert.AreEqual("Skipped", final.Followthrough!.Tools[1].State);
    }

    [TestMethod]
    [DataRow("Successfully flushed the DNS Resolver Cache", "Completed", "Completed")]
    [DataRow("fixture", "Unverified", "Partial")]
    public async Task DnsDuringWaitIsNotRepeatedWhenWindowsBecomesReady(string output, string dnsState, string state)
    {
        var id = Guid.NewGuid();
        var plan = new RefreshPlan(true);
        var calls = new List<WindowsRepairTask>();
        var saves = new List<RefreshResult>();
        var seconds = 0;
        RefreshExtra? early = null;
        WindowsServicingState Servicing() => new(false, seconds < 22);
        Task<RepairResult> Run(WindowsRepairTask task)
        {
            calls.Add(task);
            return Task.FromResult(task == WindowsRepairTask.AnalyzeComponents ? Analyze(false) :
                task == WindowsRepairTask.FlushDns ? WindowsRepair.Interpret(task, 0, output) : Healthy(task));
        }
        var core = await WindowsRefreshMaintenance.RunAsync(id, Run, r => saves.Add(WindowsRefreshPlan.Attach(r, plan, early)),
            new Updates(), () => true, Servicing, false, default, true,
            async step => early ??= await WindowsRefreshPlan.DuringWaitAsync(id, plan, Run, saves.Add, new Updates(), () => true, Servicing, default),
            (delay, _) => { seconds += (int)delay.TotalSeconds; return Task.CompletedTask; });
        var result = await WindowsRefreshPlan.RunPhaseAsync(WindowsRefreshPlan.Attach(core, plan, early), true, Run, saves.Add,
            new Updates(), () => true, Servicing, default, true);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.FlushDns, WindowsRepairTask.ScanHealth, WindowsRepairTask.VerifyFiles,
            WindowsRepairTask.AnalyzeComponents }, calls);
        Assert.AreEqual(state, result.State);
        Assert.AreEqual("Running", saves[0].Followthrough!.Tools.Single().State);
        Assert.IsTrue(saves.Skip(1).All(r => r.Followthrough!.Tools.Single().State == dnsState));
    }

    [TestMethod]
    public async Task MissingDismRunsOnlyReadOnlySfcAndSelectedIndependentWork()
    {
        var calls = new List<WindowsRepairTask>();
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        {
            calls.Add(task);
            if (task == WindowsRepairTask.ScanHealth)
            { throw new WindowsRefresh.CheckUnavailableException(new FileNotFoundException("sensitive")); }
            return Task.FromResult(Healthy(task));
        }, _ => { }, new Updates(), () => true, Idle, false, default, true);
        Assert.IsTrue(WindowsRefreshPlan.EndedChecks(result));
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.VerifyFiles }, calls);
        Assert.IsFalse(result.RepairAttempted);
        Assert.DoesNotContain("sensitive", result.Steps[1].Detail);
        Assert.Contains("HRESULT", result.Steps[1].Detail);
        Assert.DoesNotContain("Exit=", result.Steps[1].Detail);
    }

    [TestMethod]
    public async Task CheckCancellationAndLostAuthorityNeverContinue()
    {
        var count = 0;
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        {
            count++;
            return Task.FromResult(WindowsRepair.Interpret(task, 1223, "fixture"));
        }, _ => { }, new Updates(), () => true, Idle, false, default, true);
        Assert.AreEqual(1, count);
        Assert.AreEqual("Cancelled", result.State);
        var helper = await WindowsRefreshPlan.RunPhaseAsync(WindowsRefreshPlan.Attach(result, new(true, true, true)), true,
            _ => throw new AssertFailedException(), _ => { }, new Updates(), () => true, Idle, default, true);
        await RefreshBatch.FinishAsync(helper, new(), _ => throw new AssertFailedException(), new Updates(), default);
        var connected = true;
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => WindowsRefreshPlan.DuringWaitAsync(Guid.NewGuid(),
            new(true), _ => throw new AssertFailedException(), _ => connected = false, new Updates(), () => connected, Idle, default));
    }

    [TestMethod]
    public async Task ExhaustedRetryDoesNotMultiplyWorkerWaitOrRunConcurrentSfc()
    {
        var seconds = 0;
        var calls = 0;
        var core = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), t =>
        {
            calls++;
            return Task.FromResult(WindowsRepair.Interpret(t, 1618, "busy"));
        }, _ => { }, new Updates(), () => true, () => new(false, calls > 0), false, default, true,
            delay: (delay, _) => { seconds += (int)delay.TotalSeconds; return Task.CompletedTask; });
        Assert.AreEqual(WindowsRefreshMaintenance.BusyWaitSeconds + 2, seconds);
        Assert.AreEqual(1, calls);
        Assert.AreEqual("Failed", core.State);
        Assert.IsFalse(core.RepairAttempted);
    }

    [TestMethod]
    public async Task FailedComponentCleanupKeepsIndependentTasksButNeverRetriesTheWrite()
    {
        var calls = new List<WindowsRepairTask>();
        var core = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        {
            calls.Add(task);
            return Task.FromResult(task switch
            {
                WindowsRepairTask.CleanComponents => WindowsCleanupTasks.Interpret(task, 5, "denied"),
                WindowsRepairTask.AnalyzeComponents => Analyze(true),
                _ => Healthy(task)
            });
        }, _ => { }, new Updates(), () => true, Idle, false, default);
        Assert.AreEqual(1, calls.Count(t => t == WindowsRepairTask.CleanComponents));
        Assert.IsTrue(WindowsRefreshPlan.Deferred(core));
        Assert.Contains("Exit=5", core.Steps[3].Detail);
        var result = await RefreshBatch.FinishAsync(core, new(), action =>
        {
            Assert.AreEqual(RefreshAction.Account, action);
            return Task.FromResult(new RefreshEffect(action, "Completed"));
        }, new Updates(), default);
        Assert.AreEqual("Partial", result.State);
        Assert.IsTrue(result.Batch!.Results is [{ State: "Completed" }, { State: "Skipped" }]);
    }

    [TestMethod]
    [DataRow("scan")]
    [DataRow("repair")]
    [DataRow("after-files")]
    public async Task MidRunRestartPreservesVerifiedStepsAndIndependentTools(string point)
    {
        var calls = new List<WindowsRepairTask>();
        var root = SafeCleanerTests.CreateFixture();
        var id = Guid.NewGuid();
        WindowsServicingState Read() => new(calls.Count >= (point == "after-files" ? 2 : 1), false);
        Task<RepairResult> Tool(WindowsRepairTask task)
        {
            calls.Add(task);
            return Task.FromResult(task switch
            {
                WindowsRepairTask.ScanHealth when point == "repair" => WindowsRepair.Interpret(task, 0, "The component store is repairable."),
                WindowsRepairTask.ScanHealth when point == "scan" => WindowsRepair.Interpret(task, 5, "denied"),
                WindowsRepairTask.VerifyFiles => WindowsRepair.Interpret(task, 5, "denied"),
                WindowsRepairTask.FlushDns => WindowsRepair.Interpret(task, 0, "Successfully flushed the DNS Resolver Cache"),
                WindowsRepairTask.UserPolicyReport => WindowsRepair.Interpret(task, 0, "private"),
                WindowsRepairTask.ScanHealth => Healthy(task),
                _ => throw new AssertFailedException(task.ToString())
            });
        }
        try
        {
            using (var journal = new MaintenanceJournal(root, id, WindowsRefresh.Action, new string('C', 64)))
            {
                var plan = new RefreshPlan(true, true, true);
                void Save(RefreshResult r) => WindowsRefresh.Save(journal, r);
                var core = await WindowsRefreshMaintenance.RunAsync(id, Tool, r => Save(WindowsRefreshPlan.Attach(r, plan)),
                    new Updates(), () => true, Read, false, default, true);
                Assert.IsTrue(core.RestartRequired);
                var current = WindowsRefreshPlan.Attach(core, plan);
                foreach (var helper in new[] { true, false })
                { current = await WindowsRefreshPlan.RunPhaseAsync(current, helper, Tool, Save, new Updates(), () => true, Read, default, true); }
                CollectionAssert.AreEqual(plan.Tasks.Where(t => t != WindowsRepairTask.ResetStoreCache).ToArray(), calls.TakeLast(2).ToArray());
                Assert.IsFalse(current.RepairAttempted);
                Assert.AreEqual("RestartRequired", current.State);
                var result = await RefreshBatch.FinishAsync(current, new(AllTemp: true, Winsock: true, Delivery: true),
                    _ => throw new AssertFailedException(), new Updates(), default);
                Assert.IsTrue(result.Batch!.Results.All(r => r.State == "Skipped"));
            }
            var saved = WindowsRefresh.ReadLatest(root)!;
            Assert.IsTrue(saved.RestartRequired);
            Assert.IsTrue(saved.Followthrough!.Tools is [{ State: "Completed" }, { State: "Skipped" }, { State: "Read" }]);
            Assert.AreEqual(point == "repair" ? "Partial" : "Failed", saved.Steps[point == "after-files" ? 2 : 1].State);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public async Task MissingComponentReportCannotCancelIndependentToolsOrInventAnExitCode()
    {
        var attempts = new List<WindowsRepairTask>();
        Task<RepairResult> Run(WindowsRepairTask task)
        {
            attempts.Add(task);
            if (task == WindowsRepairTask.AnalyzeComponents)
            { throw new WindowsRefresh.CheckUnavailableException(new FileNotFoundException("private")); }
            return Task.FromResult(task switch
            {
                WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles => Healthy(task),
                WindowsRepairTask.FlushDns => WindowsRepair.Interpret(task, 0, "Successfully flushed the DNS Resolver Cache"),
                WindowsRepairTask.UserPolicyReport => WindowsRepair.Interpret(task, 0, "private"),
                _ => throw new AssertFailedException(task.ToString())
            });
        }
        var core = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), Run, _ => { }, new Updates(), () => true, Idle, false, default, true);
        var plan = new RefreshPlan(Network: true, Policies: true);
        var current = WindowsRefreshPlan.Attach(core, plan);
        foreach (var helper in new[] { true, false })
        { current = await WindowsRefreshPlan.RunPhaseAsync(current, helper, Run, _ => { }, new Updates(), () => true, Idle, default, true); }
        Assert.AreEqual(5, attempts.Count);
        Assert.AreEqual("Partial", current.State);
        Assert.AreEqual(WindowsRepairTask.AnalyzeComponents, current.Steps[3].Task);
        Assert.Contains("HRESULT", current.Steps[3].Detail);
        Assert.DoesNotContain("Exit=", current.Steps[3].Detail);
        Assert.DoesNotContain("private", current.Steps[3].Detail);
        Assert.IsFalse(current.Maintenance!.Attempted);
        CollectionAssert.AreEqual(plan.Tasks, attempts.TakeLast(2).ToArray());
    }

    [TestMethod]
    public async Task ResidentCoordinatorAloneDoesNotConsumeTheReadOnlyBusyRetry()
    {
        var attempts = new List<WindowsRepairTask>();
        var waited = TimeSpan.Zero;
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), t =>
        {
            attempts.Add(t);
            return Task.FromResult(attempts.Count == 1 ? WindowsRepair.Interpret(t, 1618, "busy") :
                t == WindowsRepairTask.AnalyzeComponents ? Analyze(false) : Healthy(t));
        }, _ => { }, new Updates(), () => true, () => new(false, true) { Worker = "MoUsoCoreWorker" },
            false, default, true, delay: (time, _) => { waited += time; return Task.CompletedTask; });
        Assert.AreEqual("Completed", result.State);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.ScanHealth,
            WindowsRepairTask.VerifyFiles, WindowsRepairTask.AnalyzeComponents }, attempts);
        Assert.AreEqual(TimeSpan.FromSeconds(2), waited);
        Assert.IsFalse(result.RepairAttempted);
    }

    private static RefreshResult VerifiedCore() => new(Guid.NewGuid(), "Completed", false, false,
        Enumerable.Range(0, 4).Select(i => new RefreshProgress(i, "Completed", "")).ToArray())
        { Maintenance = new("NotNeeded", "No cleanup recommended", false) };

    [TestMethod]
    [DataRow(nameof(WindowsRepairTask.ScanHealth))]
    [DataRow(nameof(WindowsRepairTask.VerifyFiles))]
    [DataRow(nameof(WindowsRepairTask.AnalyzeComponents))]
    public async Task LocalizedReadOnlyOutputRunsSelectedExtrasAndNeverAuthorizesRepair(string name)
    {
        var unknown = Enum.Parse<WindowsRepairTask>(name);
        var root = SafeCleanerTests.CreateFixture();
        var operation = Guid.NewGuid();
        try
        {
            var calls = new List<WindowsRepairTask>();
            var plan = new RefreshPlan(Network: true, Store: true, Policies: true);
            RefreshResult final;
            using (var journal = new MaintenanceJournal(root, operation, WindowsRefresh.Action, new string('C', 64)))
            {
                void Save(RefreshResult value) => WindowsRefresh.Save(journal, value);
                var core = await WindowsRefreshMaintenance.RunAsync(operation, task =>
                {
                    calls.Add(task);
                    Assert.IsTrue(task is WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles or WindowsRepairTask.AnalyzeComponents);
                    return Task.FromResult(task == unknown ? WindowsRepair.Interpret(task, 0, "Localized fixture output") : Healthy(task));
                }, step => Save(WindowsRefreshPlan.Attach(step, plan)), new Updates(), () => true, Idle, false, default, true);
                Assert.AreEqual(unknown, core.UnparsedCheck);
                Assert.Contains(WindowsRepairTask.VerifyFiles, calls);
                var first = await WindowsRefreshPlan.RunPhaseAsync(WindowsRefreshPlan.Attach(core, plan), true,
                    task => Task.FromResult(WindowsRepair.Interpret(task, 0, "Successfully flushed the DNS Resolver Cache")),
                    Save, new Updates(), () => true, Idle, default, true);
                Assert.AreEqual("Running", first.State);
                final = await WindowsRefreshPlan.RunPhaseAsync(first, false,
                    task => Task.FromResult(WindowsRepair.Interpret(task, 0, "owned")),
                    Save, new Updates(), () => true, Idle, default, true);
                Assert.AreEqual(unknown == WindowsRepairTask.AnalyzeComponents ? "Partial" : "Unverified", final.State);
                Assert.IsTrue(final.Followthrough!.Tools is [{ State: "Completed" }, { State: "NeedsCheck" }, { State: "Read" }]);
            }
            var options = new RefreshOptions(Bin: true, Thumbnails: true, Reports: true, AllTemp: true, Volume: true);
            var actions = new List<RefreshAction>();
            var done = await RefreshBatch.FinishAsync(final, options, action =>
            {
                actions.Add(action);
                return Task.FromResult(new RefreshEffect(action, "Completed"));
            }, new Updates(), default, root);
            CollectionAssert.AreEqual(options.Actions().ToArray(), actions);
            var reopened = WindowsRefresh.ReadLatest(root)!;
            Assert.AreEqual(unknown, reopened.UnparsedCheck);
            Assert.AreEqual(final.State, reopened.State);
            Assert.AreEqual(actions.Count, reopened.Batch!.Results.Count);
            Assert.IsFalse(done.RepairAttempted);
            Assert.IsFalse(done.Maintenance!.Attempted);
            foreach (var stopped in new[] { final with { BatchJournalFailed = true }, final with { RestartRequired = true },
                final with { RepairAttempted = true }, final with { RecoverySuggested = true } })
            {
                await RefreshBatch.FinishAsync(stopped, options, _ => throw new AssertFailedException(), new Updates(), default);
            }
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    [DataRow("fr-FR", "La vérification est terminée.")]
    [DataRow("ja-JP", "検証が完了しました。")]
    [DataRow("de-DE", "Die Überprüfung ist abgeschlossen.")]
    public async Task UnknownLocalizedOutputNeverInventsARepairVerdict(string language, string output)
    {
        var original = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(language);
            var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
            {
                Assert.IsTrue(task is WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles);
                return Task.FromResult(WindowsRepair.Interpret(task, 0, output));
            }, _ => { }, new Updates(), () => true, Idle, false, default);
            Assert.AreEqual("Unverified", result.State);
            Assert.IsTrue(result.Steps is [_, { State: "Unverified" }, { State: "Unverified" }, { State: "Skipped" }]);
            Assert.IsTrue(WindowsRefreshPlan.CanRunExtras(result));
            Assert.IsFalse(result.RepairAttempted);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = original; }
    }

    [TestMethod]
    [DataRow("MSI")]
    [DataRow("Unknown")]
    public async Task LocalizedDismFollowedByServicingConflictStillRunsDnsAndPolicyOnly(string busy)
    {
        var root = SafeCleanerTests.CreateFixture();
        var operation = Guid.NewGuid();
        var calls = new List<WindowsRepairTask>();
        var plan = new RefreshPlan(true, true, true);
        WindowsServicingState Read() => calls.Count == 0 ? Idle() :
            new(false, true) { Unreadable = busy == "Unknown", Worker = busy };
        Task<RepairResult> Run(WindowsRepairTask task)
        {
            calls.Add(task);
            return Task.FromResult(task switch
            {
                WindowsRepairTask.ScanHealth => WindowsRepair.Interpret(task, 0, "La vérification est terminée."),
                WindowsRepairTask.FlushDns => WindowsRepair.Interpret(task, 0, "Successfully flushed the DNS Resolver Cache"),
                WindowsRepairTask.UserPolicyReport => WindowsRepair.Interpret(task, 0, "fixture"),
                _ => throw new AssertFailedException(task.ToString())
            });
        }
        try
        {
            using (var journal = new MaintenanceJournal(root, operation, WindowsRefresh.Action, new string('C', 64)))
            {
                void Save(RefreshResult value) => WindowsRefresh.Save(journal, value);
                var core = await WindowsRefreshMaintenance.RunAsync(operation, Run, r => Save(WindowsRefreshPlan.Attach(r, plan)),
                    new Updates(), () => true, Read, false, default, true, delay: (_, _) => Task.CompletedTask);
                var current = WindowsRefreshPlan.Attach(core, plan);
                foreach (var helper in new[] { true, false })
                { current = await WindowsRefreshPlan.RunPhaseAsync(current, helper, Run, Save, new Updates(), () => true, Read, default, true); }
                CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.FlushDns,
                    WindowsRepairTask.UserPolicyReport }, calls);
                Assert.IsFalse(WindowsRefreshPlan.CanRunExtras(current));
                Assert.IsFalse(current.RepairAttempted);
                var done = await RefreshBatch.FinishAsync(current, new(AllTemp: true, GroupPolicy: true, Winsock: true),
                    _ => throw new AssertFailedException(), new Updates(), default, servicing: Read);
                Assert.IsTrue(done.Batch!.Results.All(r => r.State == "Skipped"));
            }
            var stored = WindowsRefresh.ReadLatest(root)!;
            Assert.AreEqual(WindowsRepairTask.ScanHealth, stored.UnparsedCheck);
            Assert.AreEqual("Unverified", stored.Steps[1].State);
            Assert.AreEqual("Skipped", stored.Steps[2].State);
            Assert.AreEqual("Blocked", stored.Maintenance!.State);
            Assert.IsTrue(stored.Followthrough!.Tools is [{ State: "Completed" }, { State: "Skipped" }, { State: "Read" }]);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public async Task AccessDeniedOrMissingIntegrityToolCannotGrantMoreWork()
    {
        foreach (var failure in new Exception[] { new FileNotFoundException("private-path"), new UnauthorizedAccessException("private-path") })
        {
            var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), _ => throw failure, _ => { }, new Updates(),
                () => true, Idle, false, default);
            Assert.AreEqual("Unverified", result.State);
            Assert.IsFalse(WindowsRefreshPlan.CanRunExtras(result));
            Assert.Contains("HRESULT", result.Steps[1].Detail);
            Assert.DoesNotContain("private-path", result.Steps[1].Detail);
            await RefreshBatch.FinishAsync(result, new(AllTemp: true, Bin: true), _ => throw new AssertFailedException(), new Updates(), default);
        }
    }

    [TestMethod]
    [DataRow(1618, true)]
    [DataRow(unchecked((int)0x800F0902), true)]
    [DataRow(5, false)]
    [DataRow(740, false)]
    public async Task ReadOnlyBusyRetryRequiresClearanceAndIsBounded(int code, bool retry)
    {
        foreach (var recover in new[] { true, false })
        {
            var calls = 0;
            var notices = 0;
            var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
            {
                if (task == WindowsRepairTask.ScanHealth && (++calls == 1 || !recover))
                { return Task.FromResult(WindowsRepair.Interpret(task, code, "")); }
                return Task.FromResult(task == WindowsRepairTask.AnalyzeComponents ? Analyze(false) : Healthy(task));
            }, _ => { }, new Updates(), () => true, Idle, false, default, true,
                _ => { notices++; return Task.CompletedTask; }, (_, _) => Task.CompletedTask);
            Assert.AreEqual(retry ? 2 : 1, calls);
            Assert.AreEqual(retry ? 1 : 0, notices);
            Assert.AreEqual(retry && recover ? "Completed" : "Failed", result.State);
        }
    }

    [TestMethod]
    public async Task EachLocalExitFailurePreservesOtherSelectedActionsExactlyOnce()
    {
        var options = new RefreshOptions(AllTemp: true, Recent: true, Bin: true, OtherBins: true, Delivery: true,
            Volume: true, GroupPolicy: true, Winsock: true, Ip: true, Thumbnails: true, DirectX: true, Reports: true, Dumps: true, UpdateRepair: true);
        foreach (var failed in options.Actions())
        {
            var calls = new List<RefreshAction>();
            var result = await RefreshBatch.FinishAsync(VerifiedCore(), options, action =>
            {
                calls.Add(action);
                return Task.FromResult(new RefreshEffect(action, action == failed ? "Failed" : "Completed", ExitCode: action == failed ? 5 : 0));
            }, new Updates(), default);
            var expected = options.Actions().Where(a => !(failed == RefreshAction.Winsock && a == RefreshAction.Ip)).ToArray();
            CollectionAssert.AreEqual(expected, calls, failed.ToString());
            Assert.AreEqual("Partial", result.State);
            Assert.AreEqual(1, result.Batch!.Results.Count(r => r.State == "Failed"));
        }
    }

    [TestMethod]
    public async Task MissingOptionalWindowsToolsBlockOnlyThoseActionsAndTheirDependents()
    {
        var calls = new List<RefreshAction>();
        var result = await RefreshBatch.FinishAsync(VerifiedCore(), new(Temp: false, Delivery: true, Bin: true,
            GroupPolicy: true, Winsock: true, Ip: true, UpdateRepair: true), action =>
        {
            calls.Add(action);
            var task = action switch
            {
                RefreshAction.UpdateRepair => WindowsRepairTask.RecoverUpdate,
                RefreshAction.Delivery => WindowsRepairTask.CleanDelivery,
                RefreshAction.Winsock => WindowsRepairTask.ResetWinsock,
                _ => WindowsRepairTask.ApplyPolicies
            };
            var missing = RefreshBatch.MissingPrerequisite(action, task, path =>
                path != WindowsCleanupTasks.ModulePath && !path.EndsWith("netsh.exe", StringComparison.OrdinalIgnoreCase));
            return Task.FromResult(missing ?? new RefreshEffect(action, "Completed"));
        }, new Updates(), default);
        Assert.Contains(RefreshAction.Bin, calls);
        Assert.Contains(RefreshAction.Policy, calls);
        Assert.DoesNotContain(RefreshAction.Ip, calls);
        Assert.AreEqual(3, result.Batch!.Results.Count(r => r.State == "Blocked"));
        Assert.AreEqual("Skipped", result.Batch.Results[^1].State);
        Assert.Contains("Delivery Optimization", result.Batch.Results[0].Reason);
    }

    [TestMethod]
    public async Task DnsFailureCanContinueButLostJournalAndCancellationStopUserTools()
    {
        foreach (var error in new Exception[] { new IOException("fixture"), new IOException("JournalEntryLimit"), new OperationCanceledException(), new System.Security.SecurityException(), new System.ComponentModel.Win32Exception(1223) })
        {
            var initial = WindowsRefreshPlan.Attach(VerifiedCore(), new(Network: true, Policies: true));
            var helper = await WindowsRefreshPlan.RunPhaseAsync(initial, true, _ => throw error,
                _ => { }, new Updates(), () => true, Idle, default, true);
            if (error.Message == "fixture")
            {
                Assert.AreEqual("Running", helper.State);
                var result = await WindowsRefreshPlan.RunPhaseAsync(helper, false,
                    task => Task.FromResult(WindowsRepair.Interpret(task, 0, "owned")), _ => { }, new Updates(), () => true, Idle, default, true);
                Assert.IsTrue(result.Followthrough!.Tools is [{ State: "Unverified" }, { State: "Read" }]);
                Assert.AreEqual("Partial", result.State);
            }
            else
            {
                Assert.AreEqual("Skipped", helper.Followthrough!.Tools[1].State);
                await RefreshBatch.FinishAsync(helper, new(), _ => throw new AssertFailedException(), new Updates(), default);
            }
        }
    }

    [TestMethod]
    public async Task PersistedScopeRoundTripsWithoutGrantingAnyFutureConsent()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var calls = 0;
            var prompts = 0;
            var allow = false;
            WindowsRefreshViewModel Open()
            {
                var vm = new WindowsRefreshViewModel(() => null, (_, _) => throw new AssertFailedException());
                vm.ConfigureBundle((plan, options, _, _) =>
                {
                    calls++;
                    Assert.AreEqual(new RefreshPlan(false, true, true), plan);
                    Assert.IsTrue(options.AllTemp && options.Temp && options.Ip && options.Schedule && options.OnlineScan && !options.Volume);
                    return Task.FromResult(VerifiedCore());
                }, root, text => { prompts++; Assert.Contains("TCP/IP", text); return allow; });
                return vm;
            }
            using (var first = Open())
            {
                first.Network = false; first.Store = first.Policies = first.Ip = first.AllTemp = true;
                first.Volume = true;
                first.Schedule = true;
                Assert.IsFalse(first.Volume);
            }
            using (var second = Open())
            {
                Assert.IsTrue(second.Store && second.Policies && second.AllTemp && second.Schedule && !second.Network);
                await second.RunAsync();
                Assert.AreEqual(0, calls);
                allow = true;
                await second.RunAsync();
                Assert.IsTrue(second.Store && second.AllTemp);
            }
            allow = false;
            using var third = Open();
            await third.RunAsync();
            Assert.AreEqual(1, calls);
            Assert.AreEqual(3, prompts);
            File.WriteAllText(Path.Combine(root, "refresh-scope-v1.json"), "{broken");
            using var fallback = Open();
            Assert.IsTrue(fallback.Network && fallback.Temp && !fallback.Store && !fallback.AllTemp && !fallback.Ip);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void StoreUsesOnlyProtectedSystemExecutableViaOpenWithoutArgumentsOrForcedElevation()
    {
        var command = WindowsRepair.StoreCommand();
        Assert.AreEqual(Path.Combine(Environment.SystemDirectory, WindowsRepair.Command(WindowsRepairTask.ResetStoreCache).File), command.FileName);
        Assert.AreEqual(Environment.SystemDirectory, command.WorkingDirectory);
        Assert.IsTrue(command.UseShellExecute);
        Assert.AreEqual("open", command.Verb);
        Assert.AreEqual("", command.Arguments);
        Assert.HasCount(0, command.ArgumentList);
        Assert.IsFalse(command.RedirectStandardInput || command.RedirectStandardOutput || command.RedirectStandardError);
        Assert.IsTrue(WindowsOptionalRepairs.StandardUser(WindowsRepairTask.ResetStoreCache));
    }

    [TestMethod]
    public void OptionalArchiveMissingIsNotAnUnreadableEntryAndDoesNotCreateAnything()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var archive = Path.Combine(root, "WER", "ReportArchive");
            Assert.IsFalse(MaintenanceViewModel.OptionalRootPresent(archive));
            Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(archive)));
            Directory.CreateDirectory(archive);
            Assert.IsTrue(MaintenanceViewModel.OptionalRootPresent(archive));
            Assert.ThrowsExactly<IOException>(() => MaintenanceViewModel.OptionalRootPresent("relative"));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    [DataRow(5)]
    [DataRow(740)]
    public async Task LostStoreExitStillAllowsSelectedReadOnlyReportButNeverBypassesStopOrJournal(int errorCode)
    {
        var initial = WindowsRefreshPlan.Attach(VerifiedCore(), new(Store: true, Policies: true));
        var calls = 0;
        Task<RepairResult> Run(WindowsRepairTask task)
        {
            calls++;
            if (task == WindowsRepairTask.ResetStoreCache) { throw new System.ComponentModel.Win32Exception(errorCode, "private-fixture-path"); }
            Assert.AreEqual(WindowsRepairTask.UserPolicyReport, task);
            return Task.FromResult(WindowsRepair.Interpret(task, 0, "owned"));
        }
        var result = await WindowsRefreshPlan.RunPhaseAsync(initial, false, Run, _ => { }, new Updates(), () => true, Idle, default, true);
        Assert.AreEqual(2, calls);
        Assert.IsTrue(result.Followthrough!.Tools is [{ State: "Unverified", ExitCode: null }, { State: "Read" }]);
        WindowsRefreshPlan.Validate(result);
        using var model = new WindowsRefreshViewModel(() => null, (_, _) => throw new AssertFailedException());
        model.AcceptLatest(result);
        Assert.Contains("Store", model.DisplaySteps.Last().Description);
        Assert.Contains($"Win32 {errorCode}", model.Details);
        Assert.DoesNotContain("private-fixture-path", model.Details);
        Assert.DoesNotContain("private-fixture-path", System.Text.Json.JsonSerializer.Serialize(result));
        Assert.IsFalse(model.VerifiedFinish);
        calls = 0;
        var stopped = await WindowsRefreshPlan.RunPhaseAsync(initial, false, Run, _ => { }, new Updates(), () => calls == 0, Idle, default, true);
        Assert.AreEqual(1, calls);
        Assert.AreEqual("Disconnected", stopped.Followthrough!.Reason);
        calls = 0;
        await Assert.ThrowsExactlyAsync<IOException>(() => WindowsRefreshPlan.RunPhaseAsync(initial, false, Run,
            _ => { if (calls > 0) { throw new IOException("journal"); } }, new Updates(), () => true, Idle, default, true));
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void RetainedFilesHaveDistinctOutcomeFromIncompleteScanFailureAndCancellation()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            using var model = new WindowsRefreshViewModel(() => null, (_, _) => throw new AssertFailedException());
            var core = VerifiedCore();
            var kept = new RefreshEffect(RefreshAction.SystemTemp, "Partial", 1, 32, 1) { KeptOnly = true, TempCounts = new(true, 0, 0, 0) { Locked = 1 } };
            RefreshBatch.Record(root, core.Operation, [kept.Action], null);
            RefreshBatch.Record(root, core.Operation, [kept.Action], new([kept]));
            model.AcceptLatest(RefreshBatch.Reopen(root, core));
            Assert.IsFalse(model.VerifiedFinish);
            var headlines = new HashSet<string> { model.Headline };
            foreach (var state in new[] { "Partial", "Failed", "Cancelled", "Completed" })
            {
                model.AcceptLatest(core with { State = state == "Completed" ? state : "Partial", Batch = new([new(kept.Action, state)]) });
                Assert.IsTrue(headlines.Add(model.Headline), model.Headline);
            }
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public async Task PreflightRestartDoesNotConsumeTheNextFullRun()
    {
        var blocked = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), _ => throw new AssertFailedException(),
            _ => { }, new Updates(), () => true, () => new(true, false), false, default);
        var calls = 0;
        using var model = new WindowsRefreshViewModel(() => null, (_, _) => { calls++; return Task.FromResult(VerifiedCore()); },
            (_, _) => throw new AssertFailedException("Must not be verification only"));
        model.AcceptLatest(blocked);
        Assert.IsTrue(model.CanChoosePlan);
        await model.RunAsync();
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task BundleDefaultsHaveNoPrivateHistoryOrNetworkResetAndAreConsumed()
    {
        var runs = new List<RefreshOptions>();
        using var model = new WindowsRefreshViewModel(() => null, (_, _) => throw new AssertFailedException());
        model.ConfigureBundle((plan, options, updates, _) =>
        {
            runs.Add(options);
            Assert.IsTrue(plan.Network);
            updates.Report(new(1, "Running", "", WindowsRepairTask.ScanHealth) { ToolPercent = 53.4 });
            Assert.AreEqual(53.4, model.ToolPercent);
            Assert.AreEqual("DISM /ScanHealth", model.ActiveTool);
            return Task.FromResult(VerifiedCore());
        });
        model.AllTemp = true; model.Bin = true; model.Winsock = true; model.Recent = true;
        await model.RunAsync();
        Assert.IsTrue(runs[0] is { AllTemp: true, Winsock: true, Bin: true, Recent: true });
        Assert.IsNull(model.ToolPercent);
        await model.RunAsync();
        Assert.AreEqual(new RefreshOptions(), runs[1]);
        CollectionAssert.AreEqual(new[] { RefreshAction.Account, RefreshAction.SystemTemp }, runs[1].Actions().ToArray());
        Assert.IsFalse(runs[1].AllTemp);
        Assert.AreEqual(57.2, WindowsRefresh.ReportedPercent("12% ... [=== 57,2% ]"));
        Assert.IsNull(WindowsRefresh.ReportedPercent("101%"));
        Assert.IsNull(WindowsRefresh.ReportedPercent("No progress"));
    }

    [TestMethod]
    public async Task LocalPhaseStopsOnCancellationAndNeverRunsForUnverifiedOrReadOnlyWindows()
    {
        var core = VerifiedCore();
        var options = new RefreshOptions(Bin: true, Ip: true);
        foreach (var blocked in new[] { core with { State = "Failed" }, core with { RestartRequired = true },
            core with { State = "Partial" }, core with { VerificationOnly = true }, core with { Maintenance = null } })
        {
            Assert.AreSame(blocked, await RefreshBatch.FinishAsync(blocked, options, _ => throw new AssertFailedException(), new Updates(), default));
        }
        using var stop = new CancellationTokenSource();
        var calls = 0;
        var result = await RefreshBatch.FinishAsync(core, options, action =>
        {
            calls++; stop.Cancel();
            return Task.FromResult(new RefreshEffect(action, "Completed", 3, 16));
        }, new Updates(), stop.Token);
        Assert.AreEqual(1, calls);
        Assert.AreEqual("Partial", result.State);
        Assert.IsTrue(result.Batch!.Results.Skip(1).All(r => r.State == "Skipped"));
    }

    [TestMethod]
    public async Task OwnedBatchDeletesOnlyOlderEligibleTempUnlessExplicitlyExpandedAndRecentKeepsOriginals()
    {
        var root = SafeCleanerTests.CreateFixture();
        var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            Task<RefreshEffect> Sweep(bool all, bool recent = false)
            {
                var group = new CleanupGroup(CleanupKind.UserTemp, "owned", "", "", () => false);
                group.ScanCursors.Add(new(recent ? CleanupSources.RecentLinks : SafeCleaner.ManualTempGroup, root, true));
                return MaintenanceViewModel.ProcessRefreshFilesAsync(recent ? RefreshAction.Recent : RefreshAction.Account,
                    group, all, false, new Updates(), _ => root, ledger, default);
            }
            var folder = Directory.CreateDirectory(Path.Combine(root, "nested")).FullName;
            var old = Path.Combine(folder, "old.tmp");
            var nested = Directory.CreateDirectory(Path.Combine(folder, "child")).FullName;
            File.WriteAllText(Path.Combine(nested, "temporary.dat"), "owned");
            var original = Path.Combine(root, "source.txt");
            var link = Path.Combine(root, "shortcut.lnk");
            File.WriteAllText(old, "owned"); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-9));
            File.WriteAllText(original, "keep"); File.WriteAllText(link, "fake shortcut");
            File.WriteAllText(Path.Combine(folder, "sub.lnk"), "keep nested");
            var first = await Sweep(false);
            Assert.AreEqual(1L, first.Deleted, first.Describe());
            Assert.IsFalse(File.Exists(old));
            Assert.IsTrue(File.Exists(original) && File.Exists(link));
            var second = await Sweep(false, true);
            Assert.AreEqual(1L, second.Deleted, second.Describe());
            Assert.IsFalse(File.Exists(link));
            Assert.IsTrue(File.Exists(original) && File.Exists(Path.Combine(folder, "sub.lnk")));
            using var held = File.Open(original, FileMode.Open, FileAccess.Read, FileShare.None);
            var expanded = await Sweep(true);
            Assert.IsTrue(File.Exists(original) && !Directory.Exists(folder), expanded.Describe());
            Assert.IsTrue(expanded.Held >= 1);
            Assert.IsTrue(expanded.KeptOnly, expanded.Describe());
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
    }

    [TestMethod]
    public void PairedJournalCannotReportAnInterruptedCleanupAsSuccess()
    {
        var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            var core = VerifiedCore();
            var actions = new[] { RefreshAction.Account };
            Assert.AreSame(core, RefreshBatch.Reopen(ledger, core));
            RefreshBatch.Record(ledger, core.Operation, actions, null);
            Assert.AreEqual("Unverified", RefreshBatch.Reopen(ledger, core).State);
            RefreshBatch.Record(ledger, core.Operation, actions, new([new(RefreshAction.Account, "Partial", 3, 4096, 1, Reason: "private")]));
            var read = RefreshBatch.Reopen(ledger, core);
            Assert.AreEqual("Partial", read.State);
            Assert.AreEqual(3L, read.Batch!.Results.Single().Deleted);
            Assert.AreEqual("", read.Batch.Results.Single().Reason);
            Assert.IsTrue(MaintenanceJournal.Read(ledger).All(entry => entry.State is "Completed" or "Partial"));
        }
        finally { SafeCleanerTests.RemoveFixture(ledger); }
    }

    [TestMethod]
    public void OptionalMaintenanceCommandsAreFixedAndDoNotExposeToolOutput()
    {
        Assert.AreEqual("chkdsk.exe", WindowsRepair.Command(WindowsRepairTask.CheckSystemVolume).File);
        Assert.IsEmpty(WindowsRepair.Command(WindowsRepairTask.CheckSystemVolume).Arguments);
        Assert.IsTrue(WindowsRepair.Command(WindowsRepairTask.ResetIp).Arguments is ["int", "ip", "reset"]);
        Assert.IsTrue(WindowsRepair.Command(WindowsRepairTask.ResetWinsock).Arguments is ["winsock", "reset"]);
        Assert.IsTrue(WindowsRepair.Command(WindowsRepairTask.ApplyPolicies).Arguments is ["/force", "/wait:600"]);
        foreach (var task in Enum.GetValues<WindowsRepairTask>().Where(WindowsRepair.BundleTool))
        {
            Assert.AreEqual("", WindowsRepair.Interpret(task, 0, "private").Output);
            Assert.AreEqual("Failed", WindowsRepair.Interpret(task, 5, "private").State);
        }
    }

    [TestMethod]
    public async Task IndependentScopeHonorsExplicitChoicesAndEndsOnRecoveryOrCancel()
    {
        var core = VerifiedCore();
        var selected = new RefreshOptions(Thumbnails: true, DirectX: true, Dumps: true, Recent: true, Ip: true);
        var calls = new List<RefreshAction>();
        var result = await RefreshBatch.FinishAsync(core, selected, action =>
        {
            calls.Add(action);
            return Task.FromResult(new RefreshEffect(action, action switch
            {
                RefreshAction.Account => "Blocked",
                RefreshAction.SystemTemp => "Failed",
                RefreshAction.DirectX => "RecoveryRequired",
                _ => "Completed"
            }));
        }, new Updates(), default);
        CollectionAssert.AreEqual(new[] { RefreshAction.Account, RefreshAction.SystemTemp, RefreshAction.Thumbnails, RefreshAction.DirectX }, calls);
        Assert.AreEqual("Partial", result.State);
        Assert.IsTrue(result.Batch!.Results.Skip(4).All(r => r.State == "Skipped"));

        var busy = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), _ => throw new AssertFailedException(),
            _ => { }, new Updates(), () => true, () => new(false, true), false, default);
        calls.Clear();
        result = await RefreshBatch.FinishAsync(busy, selected, action =>
        {
            calls.Add(action); return Task.FromResult(new RefreshEffect(action, "Completed"));
        }, new Updates(), default);
        CollectionAssert.AreEqual(new[] { RefreshAction.Account, RefreshAction.Thumbnails, RefreshAction.DirectX, RefreshAction.Recent }, calls);
        Assert.AreEqual("Partial", result.State);
        Assert.IsTrue(result.Batch!.Results.Single(r => r.Action == RefreshAction.Ip).State == "Skipped");
    }

    [TestMethod]
    public async Task AuthenticatedDnsExitCanHandOffButNeverClaimSuccessOrReplay()
    {
        var initial = WindowsRefreshPlan.Attach(VerifiedCore(), new(true, true, true));
        var helper = await WindowsRefreshPlan.RunPhaseAsync(initial, true, task =>
        {
            Assert.AreEqual(WindowsRepairTask.FlushDns, task);
            return Task.FromResult(WindowsRepair.Interpret(task, 0, "Unknown locale"));
        }, _ => { }, new Updates(), () => true, Idle, default, independentUserTools: true);
        Assert.AreEqual("Running", helper.State);
        var user = await WindowsRefreshPlan.RunPhaseAsync(helper, false, task =>
        {
            Assert.IsTrue(WindowsOptionalRepairs.StandardUser(task));
            return Task.FromResult(WindowsRepair.Interpret(task, 0, "local"));
        }, _ => { }, new Updates(), () => true, Idle, default, independentUserTools: true);
        Assert.AreEqual("Partial", user.State);
        Assert.IsTrue(user.Followthrough!.Tools is [{ State: "Unverified" }, { State: "NeedsCheck" }, { State: "Read" }]);
        var done = await RefreshBatch.FinishAsync(user, new(), action => Task.FromResult(new RefreshEffect(action, "Completed")), new Updates(), default);
        Assert.HasCount(2, done.Batch!.Results);
        Assert.AreEqual("Partial", done.State);
    }

    [TestMethod]
    public void DepthScopeIsOneShotAndDoesNotExposeSystemDetails()
    {
        Assert.AreEqual("Completed", WindowsRepair.Interpret(WindowsRepairTask.VerifyFiles, 0,
            "Bảo vệ tài nguyên Windows không tìm thấy bất kỳ vi phạm tính toàn vẹn nào.").State);
        Assert.AreEqual("Unverified", WindowsRepair.Interpret(WindowsRepairTask.VerifyFiles, 0, "unknown").State);
        Assert.AreEqual("Partial", WindowsRepair.Interpret(WindowsRepairTask.FlushDns, 0, "Đã xóa thành công bộ nhớ đệm phân giải DNS.").State);
        Assert.AreEqual("NotNeeded", WindowsRepair.Interpret(WindowsRepairTask.ScheduleCheck, 0, "NX:NOT_NEEDED").State);
        Assert.IsTrue(WindowsRepair.Interpret(WindowsRepairTask.ScheduleCheck, 0, "NX:SCHEDULED").Restart);
        Assert.IsFalse(WindowsRepair.Interpret(WindowsRepairTask.RecoverUpdate, 0, "NX:SCHEDULED").Restart);
        var recovery = WindowsRepair.Command(WindowsRepairTask.RecoverUpdate).Arguments.Last();
        int evidence = recovery.IndexOf("$event.Id -ne 31", StringComparison.Ordinal);
        int agent = recovery.IndexOf("New-Object -ComObject Microsoft.Update.Session", StringComparison.Ordinal);
        Assert.IsTrue(evidence >= 0 && agent > evidence && recovery.IndexOf("$service.Start()", StringComparison.Ordinal) > agent);
        Assert.IsTrue(WindowsRepair.Command(WindowsRepairTask.OnlineScan).Arguments is ["/scan"]);
        Assert.IsFalse(new RefreshOptions(Schedule: true).Actions().Contains(RefreshAction.Schedule));
        var codes = RefreshChecks.LogEvidence(@"[SR] Cannot repair user-private.txt 0x800f081f");
        StringAssert.Contains(codes, "0x800f081f");
        Assert.IsFalse(codes.Contains("private", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task FixedCachesOnlyDeleteEligibleOwnedFilesAndRetainDocuments()
    {
        foreach (var (source, action, relative) in new[]
        {
            (CleanupSources.Thumbnails, RefreshAction.Thumbnails, "thumbcache_16.db"),
            (CleanupSources.DirectX, RefreshAction.DirectX, "16.cache"),
            (CleanupSources.CrashDumps, RefreshAction.Dumps, "app.dmp"),
            (CleanupSources.Reports, RefreshAction.Reports, @"AppCrash_owned\Report.wer")
        })
        {
            var root = SafeCleanerTests.CreateFixture();
            var ledger = SafeCleanerTests.CreateFixture();
            try
            {
                var path = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "owned");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-40));
                var other = Path.Combine(root, "personal.txt");
                File.WriteAllText(other, "keep");
                File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddDays(-40));
                Assert.IsFalse(RefreshBatch.Include(new(source, relative, 5, DateTimeOffset.UtcNow), true, DateTimeOffset.UtcNow));
                var row = new CleanupGroup(CleanupKind.UserTemp, "owned", "", "", () => false);
                row.ScanCursors.Add(new(source, root, true));
                var result = await MaintenanceViewModel.ProcessRefreshFilesAsync(action, row, true, false, new Updates(), _ => root, ledger, default);
                Assert.AreEqual(1L, result.Deleted, result.Describe());
                Assert.IsFalse(File.Exists(path));
                Assert.IsTrue(File.Exists(other));
            }
            finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task OnlyReportCanChainAfterIntegrityWithANewSoleWorker(bool newWorker)
    {
        var waited = 0;
        DateTime? worker = null;
        var analyzed = false;
        WindowsServicingState Read() => worker.HasValue && waited < 122
            ? new(false, true) { TiWorkerPresent = true, SoleWorkerStartUtc = worker } : Idle();
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        {
            if (task == WindowsRepairTask.VerifyFiles) { worker = newWorker ? DateTime.UtcNow : DateTime.UtcNow.AddMinutes(-1); }
            if (task == WindowsRepairTask.AnalyzeComponents)
            {
                Assert.AreEqual(newWorker ? 0 : 122, waited);
                analyzed = true;
                return Task.FromResult(Analyze(false));
            }
            return Task.FromResult(Healthy(task));
        }, _ => { }, new Updates(), () => true, Read, false, default, true, delay:
            (span, _) => { waited += (int)span.TotalSeconds; return Task.CompletedTask; });
        Assert.IsTrue(analyzed);
        Assert.AreEqual(122, waited);
        Assert.AreEqual(0, result.AffectedGroups);
        Assert.AreEqual(0, result.VerifiedRepairs);
        Assert.AreEqual("Completed", result.State);
    }
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task LockedLeafDoesNotPreventSiblingCleanupOrLoseReasonOnReopen(bool temp)
    {
        var root = SafeCleanerTests.CreateFixture();
        var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            var action = temp ? RefreshAction.Account : RefreshAction.DirectX;
            var source = temp ? SafeCleaner.ManualTempGroup : CleanupSources.DirectX;
            var nested = Directory.CreateDirectory(Path.Combine(root, "owned")).FullName;
            var locked = Path.Combine(nested, "private-locked.idx");
            var free = Path.Combine(nested, "private-free.idx");
            foreach (var file in new[] { locked, free })
            {
                File.WriteAllText(file, "owned");
                File.SetAttributes(file, FileAttributes.Archive | FileAttributes.Temporary);
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-20));
            }
            using var lease = File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.Read);
            var row = new CleanupGroup(CleanupKind.UserTemp, "owned", "", "", () => false);
            row.ScanCursors.Add(new(source, root, true));
            var result = await MaintenanceViewModel.ProcessRefreshFilesAsync(action, row, true, false, new Updates(), _ => root, ledger, default);
            Assert.IsFalse(File.Exists(free), result.Describe());
            Assert.IsTrue(File.Exists(locked));
            Assert.AreEqual(1L, result.Deleted);
            Assert.IsTrue(result.KeptOnly, result.Describe());
            var core = VerifiedCore();
            RefreshBatch.Record(ledger, core.Operation, [action], null);
            RefreshBatch.Record(ledger, core.Operation, [action], new([result]));
            var saved = RefreshBatch.Reopen(ledger, core).Batch!.Results.Single();
            Assert.AreEqual(1L, saved.TempCounts?.Locked ?? saved.CacheLocked, saved.Describe());
            if (temp) { Assert.AreEqual(1L, saved.TempCounts!.NonEmpty, saved.Describe()); }
            Assert.IsFalse(saved.Describe().Contains("private-"));
            Assert.IsFalse((saved with { CacheDenied = saved.Held + 1 }).ValidRetention);
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
    }
    [TestMethod]
    public async Task ProtectedOnlyTempCannotBeReportedAsEmpty()
    {
        var root = SafeCleanerTests.CreateFixture();
        var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            var file = Path.Combine(root, "Nexalyt-owned.dat");
            File.WriteAllText(file, "owned");
            var row = new CleanupGroup(CleanupKind.UserTemp, "owned", "", "", () => false);
            row.ScanCursors.Add(new(SafeCleaner.ManualTempGroup, root, true));
            var result = await MaintenanceViewModel.ProcessRefreshFilesAsync(RefreshAction.Account, row, true, false,
                new Updates(), _ => root, ledger, default);
            Assert.AreEqual("Partial", result.State);
            Assert.AreEqual(1L, result.TempCounts!.Protected);
            Assert.AreEqual(0L, result.Deleted);
            Assert.AreEqual("owned", File.ReadAllText(file));
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
    }
    [TestMethod]
    public void ElevatedTempRejectsAccountConfiguredAndMixedSourcesBeforeResolution()
    {
        foreach (var group in new[] { SafeCleaner.ManualTempGroup, CleanupSources.ConfiguredTemp, CleanupSources.RecentLinks })
        {
            MaintenanceFile[] files = [new(SafeCleaner.WindowsTempGroup, "a.tmp", 10, DateTimeOffset.UtcNow),
                new(group, "b.tmp", 10, DateTimeOffset.UtcNow)];
            var error = Assert.ThrowsExactly<IOException>(() => SafeCleaner.PreviewCore(files, false, _ => throw new AssertFailedException(),
                manualTemp: true, administrative: true));
            Assert.AreEqual("SystemTempScopeRequired", error.Message);
        }
    }
    [TestMethod]
    public async Task WorkerAutostopAfter122SecondsResumesAnalysisAndWaitsForHandoff()
    {
        var seconds = 0; var busyUntil = 0; var notices = 0;
        var calls = new List<WindowsRepairTask>();
        WindowsServicingState Read() => seconds < busyUntil ? new(false, true) { TiWorkerPresent = true } : Idle();
        var core = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        {
            Assert.IsFalse(Read().ActiveTask);
            calls.Add(task);
            if (task != WindowsRepairTask.ScanHealth) { busyUntil = seconds + 122; }
            return Task.FromResult(task == WindowsRepairTask.AnalyzeComponents ? Analyze(false) : Healthy(task));
        }, _ => { }, new Updates(), () => true, Read, false, default, true,
            step => { Assert.AreEqual(3, step); notices++; return Task.CompletedTask; },
            (span, _) => { seconds += (int)span.TotalSeconds; return Task.CompletedTask; });
        Assert.AreEqual(244, seconds); Assert.IsTrue(notices >= 24);
        Assert.AreEqual("Completed", core.State);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.VerifyFiles, WindowsRepairTask.AnalyzeComponents }, calls);
        var result = await RefreshBatch.FinishAsync(core, new(), action =>
        {
            Assert.IsFalse(Read().ActiveTask);
            return Task.FromResult(new RefreshEffect(action, "NotNeeded"));
        }, new Updates(), default);
        Assert.AreEqual("Completed", result.State);
        Assert.HasCount(2, result.Batch!.Results);
    }

    [TestMethod]
    [DataRow(false, 60)]
    [DataRow(true, 300)]
    public async Task BusyDeadlineCannotAuthorizeMaintenance(bool worker, int deadline)
    {
        var seconds = 0;
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), _ => throw new AssertFailedException(),
            _ => { }, new Updates(), () => true, () => new(false, true) { TiWorkerPresent = worker },
            false, default, true, delay: (span, _) => { seconds += (int)span.TotalSeconds; return Task.CompletedTask; });
        Assert.AreEqual(deadline, seconds);
        Assert.AreEqual("Blocked", result.Maintenance!.State);
        Assert.AreEqual("Partial", result.State);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CleanupRequiresRecommendationAndWorkerExitBeforeAnyMutation(bool remainsBusy)
    {
        var waited = 0; var analyses = 0; var cleaned = 0;
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        {
            if (task == WindowsRepairTask.AnalyzeComponents) { return Task.FromResult(Analyze(++analyses == 1)); }
            if (task != WindowsRepairTask.CleanComponents) { return Task.FromResult(Healthy(task)); }
            Assert.AreEqual(122, waited);
            cleaned++;
            return Task.FromResult(WindowsRepair.Interpret(task, 0, "The operation completed successfully."));
        }, _ => { }, new Updates(), () => true, () =>
            analyses == 1 && (remainsBusy || waited < 122) ? new(false, true) { TiWorkerPresent = true } : Idle(),
            false, default, true, delay: (interval, _) => { waited += (int)interval.TotalSeconds; return Task.CompletedTask; });
        Assert.AreEqual(remainsBusy ? 0 : 1, cleaned);
        Assert.AreEqual(remainsBusy ? 1 : 2, analyses);
        Assert.AreEqual(remainsBusy ? "Blocked" : "Verified", result.Maintenance!.State);
        Assert.AreEqual(remainsBusy ? "Partial" : "Completed", result.State);
    }

    [TestMethod]
    public async Task RestartDuringWorkerWaitPreventsTheNextTool()
    {
        var ticks = 0;
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), _ => throw new AssertFailedException(),
            _ => { }, new Updates(), () => true, () => new(ticks == 2, true) { TiWorkerPresent = true },
            false, default, true, delay: (_, _) => { ticks++; return Task.CompletedTask; });
        Assert.AreEqual(2, ticks);
        Assert.IsTrue(result.RestartRequired);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FreshTempScopeAccountsFor128FilesThenDeletesOnlyExplicitlySelectedOwnedItems(bool system)
    {
        var root = SafeCleanerTests.CreateFixture();
        var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            var action = system ? RefreshAction.SystemTemp : RefreshAction.Account;
            var source = system ? SafeCleaner.WindowsTempGroup : SafeCleaner.ManualTempGroup;
            Task<RefreshEffect> Sweep(bool all)
            {
                var row = new CleanupGroup(system ? CleanupKind.SystemTemp : CleanupKind.UserTemp, "owned", "", "", () => false);
                row.ScanCursors.Add(new(source, root, true));
                return MaintenanceViewModel.ProcessRefreshFilesAsync(action, row, all, false, new Updates(), _ => root, ledger, default);
            }
            for (var i = 0; i < 128; i++) { File.WriteAllText(Path.Combine(root, $"private-{i}.dat"), "owned"); }
            var first = await Sweep(false);
            Assert.AreEqual("NotNeeded", first.State, first.Describe());
            Assert.AreEqual(0L, first.Deleted); Assert.AreEqual(0L, first.Held);
            Assert.AreEqual(new TempScopeCounts(false, 128, 0, 0) { ObservedBytes = 640, RemainingBytes = 640 }, first.TempCounts);
            Assert.AreEqual(128, Directory.GetFiles(root).Length);
            File.SetLastWriteTimeUtc(Path.Combine(root, "private-1.dat"), DateTime.UtcNow.AddDays(-10));
            var second = await Sweep(false);
            Assert.AreEqual(new TempScopeCounts(false, 127, 1, 0) { ObservedBytes = 640, RemainingBytes = 640 }, second.TempCounts);
            var core = VerifiedCore();
            RefreshBatch.Record(ledger, core.Operation, [action], null);
            RefreshBatch.Record(ledger, core.Operation, [action], new([second]));
            var read = RefreshBatch.Reopen(ledger, core);
            Assert.AreEqual(128L, read.Batch!.Excluded);
            Assert.AreEqual(second.TempCounts, read.Batch.Results.Single().TempCounts);
            using var locked = File.Open(Path.Combine(root, "private-0.dat"), FileMode.Open, FileAccess.Read, FileShare.None);
            var full = await Sweep(true);
            Assert.AreEqual("Partial", full.State, full.Describe());
            Assert.AreEqual(127L, full.Deleted);
            Assert.AreEqual(1L, full.Held);
            Assert.AreEqual(new TempScopeCounts(true, 0, 0, 0) { ObservedBytes = 640, RemainingBytes = 5, Locked = 1 }, full.TempCounts);
            Assert.AreEqual(1, Directory.GetFiles(root).Length);
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
    }

    [TestMethod]
    public async Task WorkerWaitCanBeCancelledBeforeAnyTool()
    {
        using var stop = new CancellationTokenSource();
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), _ => throw new AssertFailedException(), _ => { },
            new Updates(), () => true, () => new(false, true), false, stop.Token, true, step =>
            {
                Assert.AreEqual(0, step);
                stop.Cancel(); return Task.CompletedTask;
            });
        Assert.AreEqual("Cancelled", result.State);
        Assert.IsFalse(result.RepairAttempted);
    }

    [TestMethod]
    public void FullScopeRoundtripRetainsAllTaskStatesWithoutPaths()
    {
        var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            var core = VerifiedCore();
            var actions = Enum.GetValues<RefreshAction>();
            RefreshBatch.Record(ledger, core.Operation, actions, null);
            RefreshBatch.Record(ledger, core.Operation, actions, new(actions.Select(action =>
                new RefreshEffect(action, "Partial", 1, 12345678901, 1000, 123, Reason: "sensitive")
                { CacheLocked = action is RefreshAction.DirectX or RefreshAction.Recent or RefreshAction.Thumbnails or RefreshAction.Reports or RefreshAction.Dumps ? 200 : 0, TempCounts = action is RefreshAction.Account or RefreshAction.SystemTemp ? new(false, 128, 22, 3) { Locked = 20, Denied = 80, NonEmpty = 100, Protected = 800, ObservedBytes = 1234567890123, RemainingBytes = 99999999999 } : null }).ToArray()));
            var saved = RefreshBatch.Reopen(ledger, core);
            Assert.HasCount(actions.Length, saved.Batch!.Results);
            Assert.IsTrue(saved.Batch.Results.All(row => row.Reason.Length == 0));
            Assert.AreEqual("Partial", saved.State);
        }
        finally { SafeCleanerTests.RemoveFixture(ledger); }
    }

    [TestMethod]
    [DataRow("TiWorker")]
    [DataRow("dism")]
    [DataRow("sfc")]
    [DataRow("MoUsoCoreWorker")]
    public async Task WorkerAfterIntegrityKeepsAccountStepsAndWaitsOnceForSystemChanges(string worker)
    {
        var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            WindowsServicingState Busy() => new(false, true) { Worker = worker, TiWorkerPresent = worker == "TiWorker" };
            var selected = new RefreshOptions(AllTemp: true, Recent: true, Bin: true, Thumbnails: true,
                DirectX: true, Reports: true, Dumps: true, UpdateRepair: true);
            var plan = new RefreshPlan(true, true, true);
            var tools = new List<WindowsRepairTask>();
            Task<RepairResult> Run(WindowsRepairTask task)
            {
                tools.Add(task);
                return Task.FromResult(new RepairResult("Completed", "ok", 0, false, ""));
            }
            var core = WindowsRefreshPlan.Attach(VerifiedCore(), plan);
            foreach (var helper in new[] { true, false })
            {
                core = await WindowsRefreshPlan.RunPhaseAsync(core, helper, Run, _ => { }, new Updates(),
                    () => true, Busy, default, independentUserTools: true);
            }
            CollectionAssert.AreEqual(plan.Tasks, tools);
            var waited = TimeSpan.Zero;
            var ready = new RefreshBatch.Readiness(Busy, (time, _) => { waited += time; return Task.CompletedTask; });
            var ran = new List<RefreshAction>();
            var result = await RefreshBatch.FinishAsync(core, selected, async action =>
            {
                if (!RefreshBatch.UserOnly(action, selected.AllTemp) &&
                    await ready.CheckAsync(action, new Updates(), default) is { } hold) { return hold; }
                Assert.AreEqual(TimeSpan.Zero, waited);
                ran.Add(action);
                return new(action, action == RefreshAction.DirectX ? "Failed" : "Completed");
            }, new Updates(), default, ledger, Busy);
            CollectionAssert.AreEqual(new[] { RefreshAction.Account, RefreshAction.Thumbnails, RefreshAction.DirectX,
                RefreshAction.Reports, RefreshAction.Dumps, RefreshAction.Recent, RefreshAction.Bin }, ran);
            Assert.AreEqual(TimeSpan.FromSeconds(30), waited);
            var saved = RefreshBatch.Reopen(ledger, core);
            Assert.AreEqual("Partial", result.State);
            var holds = saved.Batch!.Results.Where(r => r.State == "Blocked").ToArray();
            CollectionAssert.AreEqual(new[] { RefreshAction.SystemTemp, RefreshAction.UpdateRepair }, holds.Select(r => r.Action).ToArray());
            Assert.IsTrue(holds.All(r => r.Hold == worker && r.Describe().Contains(worker, StringComparison.Ordinal)));
        }
        finally { SafeCleanerTests.RemoveFixture(ledger); }
    }

    [TestMethod]
    public async Task IdleGuardRechecksAndStopsOnCancellationDeniedAccessOrRestart()
    {
        var calls = 0;
        var ready = new RefreshBatch.Readiness(() => new(false, ++calls < 3) { Worker = "MSI" }, (_, _) => Task.CompletedTask);
        Assert.IsNull(await ready.CheckAsync(RefreshAction.Account, new Updates(), default));
        Assert.AreEqual(3, calls);
        ready = new(() => throw new UnauthorizedAccessException(), (_, _) => throw new AssertFailedException());
        Assert.AreEqual("Unknown", (await ready.CheckAsync(RefreshAction.SystemTemp, new Updates(), default))!.Hold);
        ready = new(() => new(true, false), (_, _) => throw new AssertFailedException());
        Assert.IsTrue((await ready.CheckAsync(RefreshAction.UpdateRepair, new Updates(), default))!.Restart);
        using var stop = new CancellationTokenSource();
        ready = new(() => new(false, true), (_, _) => { stop.Cancel(); return Task.CompletedTask; });
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => ready.CheckAsync(RefreshAction.SystemTemp, new Updates(), stop.Token));
    }

    [TestMethod]
    public async Task RestartRequiresFreshOutcomeAndUsesOnlyNonForcedLocalCommand()
    {
        var result = VerifiedCore();
        using var model = new WindowsRefreshViewModel(() => null, (_, _) => Task.FromResult(result));
        Assert.IsFalse(model.CanOfferRestart);
        await model.RunAsync();
        Assert.IsTrue(model.CanOfferRestart);
        model.AcceptLatest(result);
        Assert.IsFalse(model.CanOfferRestart);
        result = result with { State = "Cancelled" };
        await model.RunAsync();
        Assert.IsFalse(model.CanOfferRestart);
        var command = WindowsRepair.RestartCommand();
        Assert.AreEqual(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), command.FileName);
        Assert.IsFalse(command.UseShellExecute);
        Assert.HasCount(3, command.ArgumentList);
        Assert.AreEqual("/r", command.ArgumentList[0]);
        Assert.AreEqual("/t", command.ArgumentList[1]);
        Assert.AreEqual("0", command.ArgumentList[2]);
    }

    [TestMethod]
    public async Task ComponentWorkerAtPreflightCannotAuthorizeSystemChangesButDoesNotStopUserSteps()
    {
        static WindowsServicingState Worker() => new(false, true) { TiWorkerPresent = true };
        var progress = new Updates();
        var core = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), _ => throw new AssertFailedException(),
            _ => { }, progress, () => true, Worker, false, default);
        var tools = new List<WindowsRepairTask>();
        var attached = WindowsRefreshPlan.Attach(core, new(false, true, true));
        var phase = await WindowsRefreshPlan.RunPhaseAsync(attached, false, task =>
        {
            tools.Add(task);
            if (task == WindowsRepairTask.ResetStoreCache) { throw new FileNotFoundException(); }
            return Task.FromResult(new RepairResult("Partial", "", 0, false, "policy text"));
        }, _ => { }, progress, () => true, Worker, default, independentUserTools: true);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.ResetStoreCache, WindowsRepairTask.UserPolicyReport }, tools);
        Assert.AreEqual("Unverified", phase.Followthrough!.Tools[0].State);
        Assert.AreEqual("Read", phase.Followthrough.Tools[1].State);
        var ran = new List<RefreshAction>();
        var end = await RefreshBatch.FinishAsync(phase, new(AllTemp: true, Reports: true, Bin: true, UpdateRepair: true),
            action =>
            {
                ran.Add(action);
                return Task.FromResult(new RefreshEffect(action, "Completed"));
            }, progress, default, servicing: Worker);
        CollectionAssert.AreEqual(new[] { RefreshAction.Account, RefreshAction.Reports, RefreshAction.Bin }, ran);
        Assert.AreEqual("Partial", end.State);
        Assert.IsTrue(end.Batch!.Results.Where(r => r.Action is RefreshAction.SystemTemp or RefreshAction.UpdateRepair).All(r => r.State == "Skipped"));
        using var model = new WindowsRefreshViewModel(() => null, (_, _) => Task.FromResult(end));
        await model.RunAsync();
        Assert.IsTrue(model.Details.IndexOf(RefreshEffect.Label(RefreshAction.SystemTemp), StringComparison.Ordinal) <
            model.Details.IndexOf("policy text", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task StoreRechecksBeforeStartingAndCannotConsumeTheNextReport()
    {
        var calls = 0;
        var state = WindowsRefreshPlan.Attach(VerifiedCore(), new(false, true, true));
        var phase = await WindowsRefreshPlan.RunPhaseAsync(state, false, task =>
        {
            Assert.AreEqual(WindowsRepairTask.UserPolicyReport, task);
            return Task.FromResult(new RepairResult("Partial", "", 0, false, "policy text"));
        }, _ => { }, new Updates(), () => true,
            () => ++calls == 1 ? Idle() : new(false, true) { Worker = "MSI" }, default, independentUserTools: true);
        Assert.IsTrue(phase.Followthrough!.Tools is [{ State: "Skipped" }, { State: "Read" }]);
        Assert.AreEqual("Busy", phase.Followthrough.Reason);
    }

    private sealed class Updates : IProgress<RefreshProgress> { public void Report(RefreshProgress value) { } }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ResidentUpdateCoordinatorAllowsChecksButNotWrites(bool corruption)
    {
        var calls = new List<WindowsRepairTask>();
        Task<RepairResult> Run(WindowsRepairTask task)
        {
            calls.Add(task);
            return Task.FromResult(task switch
            {
                WindowsRepairTask.ScanHealth when corruption => WindowsRepair.Interpret(task, 0, "The component store is repairable."),
                WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles => Healthy(task),
                WindowsRepairTask.AnalyzeComponents => Analyze(false),
                _ => throw new AssertFailedException("Unexpected mutation")
            });
        }
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), Run, _ => { }, new Updates(), () => true,
            () => new(false, true) { Worker = "MoUsoCoreWorker" }, false, default, true, delay: (_, _) => Task.CompletedTask);
        Assert.AreEqual(corruption ? "Partial" : "Completed", result.State);
        Assert.IsFalse(result.RepairAttempted);
        Assert.AreEqual(WindowsRepairTask.ScanHealth, calls[0]);
        Assert.AreEqual(WindowsRepairTask.VerifyFiles, calls[1]);
        Assert.AreEqual(corruption ? 2 : 3, calls.Count);
        if (corruption) { Assert.AreEqual("RepairDeferred:MoUsoCoreWorker", result.Steps[1].Detail); }
    }

    [TestMethod]
    [DataRow("MSI")]
    [DataRow("dism")]
    [DataRow("sfc")]
    [DataRow("TiWorker")]
    public async Task ActiveServicingNamesTheBlockerAndNeverStartsConflictingTools(string worker)
    {
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), _ => throw new AssertFailedException(),
            _ => { }, new Updates(), () => true, () => new(false, true) { Worker = worker, TiWorkerPresent = worker == "TiWorker" },
            false, default, true, delay: (_, _) => Task.CompletedTask);
        Assert.AreEqual("ServicingBusy:" + worker, result.Steps[0].Detail);
        Assert.AreEqual("Blocked", result.Maintenance?.State);
    }

    [TestMethod]
    public async Task CoordinatorClearingDuringWaitResumesRepairAndVerifiesExactlyOnce()
    {
        var calls = new List<WindowsRepairTask>();
        var busy = true;
        Task<RepairResult> Run(WindowsRepairTask task)
        {
            calls.Add(task);
            return Task.FromResult(task switch
            {
                WindowsRepairTask.ScanHealth when calls.Count == 1 => WindowsRepair.Interpret(task, 0, "The component store is repairable."),
                WindowsRepairTask.RestoreHealth when !busy => new RepairResult("Completed", "ok", 0, false, ""),
                WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles => Healthy(task),
                WindowsRepairTask.AnalyzeComponents => Analyze(false),
                _ => throw new AssertFailedException("Unexpected tool or write during servicing")
            });
        }
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), Run, _ => { }, new Updates(), () => true,
            () => busy ? new(false, true) { Worker = "MoUsoCoreWorker" } : Idle(), false, default, true,
            delay: (_, _) => { busy = false; return Task.CompletedTask; });
        Assert.AreEqual("Completed", result.State);
        Assert.AreEqual(1, result.VerifiedRepairs);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.RestoreHealth,
            WindowsRepairTask.ScanHealth, WindowsRepairTask.VerifyFiles, WindowsRepairTask.AnalyzeComponents }, calls);
    }

    [TestMethod]
    public async Task InstallerAppearingAfterHealthyPreflightCannotRaceWithRepair()
    {
        var calls = new List<WindowsRepairTask>();
        var result = await WindowsRefreshMaintenance.RunAsync(Guid.NewGuid(), task =>
        {
            calls.Add(task);
            return Task.FromResult(WindowsRepair.Interpret(task, 0, "The component store is repairable."));
        }, _ => { }, new Updates(), () => true, () => calls.Count == 0 ? Idle() : new(false, true) { Worker = "MSI" },
            false, default, true, delay: (_, _) => Task.CompletedTask);
        Assert.AreEqual("Partial", result.State);
        Assert.IsFalse(result.RepairAttempted);
        Assert.AreEqual("RepairDeferred:MSI", result.Steps[1].Detail);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth }, calls);
    }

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
        Assert.IsFalse(WindowsRefreshPlan.Deferred(result));
        Assert.IsFalse(WindowsRefreshPlan.EndedChecks(result));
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

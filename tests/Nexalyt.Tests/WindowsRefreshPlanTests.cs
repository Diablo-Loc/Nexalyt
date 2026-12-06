using System.IO;
using System.Text.Json;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class WindowsRefreshPlanTests
{
    private static readonly string[] ExpectedToolStates = ["Completed", "NeedsCheck", "Read"];
    private sealed class Updates : IProgress<RefreshProgress> { public void Report(RefreshProgress value) { } }
    private static WindowsServicingState Idle() => new(false, false);
    private static RefreshResult Core(string state = "Completed") => new(Guid.NewGuid(), state, false, false,
        Enumerable.Range(0, 4).Select(index => new RefreshProgress(index, "Completed", "Supplied evidence")).ToArray())
        { Maintenance = new(state == "Completed" ? "NotNeeded" : "Skipped", "Supplied maintenance evidence", false) };
    private static RepairResult Tool(WindowsRepairTask task) => WindowsOptionalRepairs.Interpret(task, 0, task switch
    { WindowsRepairTask.FlushDns => "Successfully flushed the DNS Resolver Cache.", WindowsRepairTask.UserPolicyReport => "PRIVATE user/domain report", _ => "" });

    [TestMethod]
    public void PlanHasOnlyThreeExplicitBitsAndLegacyModesGainNoAuthority()
    {
        Assert.ThrowsExactly<IOException>(() => RefreshPlan.Decode(0)); Assert.ThrowsExactly<IOException>(() => RefreshPlan.Decode(8));
        for (byte mask = 1; mask < 8; mask++)
        {
            var plan = RefreshPlan.Decode(mask); Assert.AreEqual(mask, plan.Mask);
            Assert.AreEqual(System.Numerics.BitOperations.PopCount(mask), plan.Tasks.Length);
            foreach (var task in plan.Tasks)
            { Assert.IsTrue(WindowsOptionalRepairs.IsTask(task)); Assert.IsFalse(WindowsRefresh.AllowsTask(false, true, task)); Assert.IsFalse(WindowsRefresh.AllowsTask(true, true, task)); }
        }
    }

    [TestMethod]
    public async Task OnePlanUsesDnsInHelperAndStorePolicyOnlyInOriginalUserPhase()
    {
        var calls = new List<WindowsRepairTask>(); var saved = new List<RefreshResult>();
        var initial = WindowsRefreshPlan.Attach(Core(), new(true, true, true));
        Assert.AreEqual("Running", initial.State);
        Task<RepairResult> Run(WindowsRepairTask task) { calls.Add(task); return Task.FromResult(Tool(task)); }
        var helper = await WindowsRefreshPlan.RunPhaseAsync(initial, true, Run, saved.Add, new Updates(), () => true, Idle, default);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.FlushDns }, calls); Assert.AreEqual("Running", helper.State);
        Assert.IsTrue(saved.All(value => value.State == "Running"));
        var final = await WindowsRefreshPlan.RunPhaseAsync(helper, false, Run, saved.Add, new Updates(), () => true, Idle, default);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.FlushDns, WindowsRepairTask.ResetStoreCache, WindowsRepairTask.UserPolicyReport }, calls);
        Assert.AreEqual("Partial", final.State, "Store process exit cannot certify Store works.");
        CollectionAssert.AreEqual(ExpectedToolStates, final.Followthrough!.Tools.Select(tool => tool.State).ToArray());
        Assert.IsTrue(final.Followthrough.Tools[2].Output.Contains("PRIVATE", StringComparison.Ordinal));
        var json = JsonSerializer.Serialize(final);
        Assert.IsFalse(json.Contains("PRIVATE", StringComparison.Ordinal)); Assert.IsTrue(json.Length < 3000);
    }

    [TestMethod]
    public async Task UnselectedToolsAndFailedWindowsNeverRunExtras()
    {
        foreach (var state in new[] { "Failed", "Partial", "RestartRequired", "Unverified", "Cancelled" })
        {
            var calls = 0;
            var result = await WindowsRefreshPlan.RunPhaseAsync(WindowsRefreshPlan.Attach(Core(state), new(true, true, true)), true,
                task => { calls++; return Task.FromResult(Tool(task)); }, _ => { }, new Updates(), () => true, Idle, default);
            Assert.AreEqual(0, calls); Assert.AreEqual(state, result.State); Assert.IsTrue(result.Followthrough!.Tools.All(tool => tool.State == "Skipped"));
        }
        var onlyPolicy = await WindowsRefreshPlan.RunPhaseAsync(WindowsRefreshPlan.Attach(Core(), new(Policies: true)), false,
            task => { Assert.AreEqual(WindowsRepairTask.UserPolicyReport, task); return Task.FromResult(Tool(task)); }, _ => { }, new Updates(), () => true, Idle, default);
        Assert.AreEqual("Completed", onlyPolicy.State); Assert.AreEqual("Read", onlyPolicy.Followthrough!.Tools[0].State);
    }

    [TestMethod]
    public async Task CancellationDrainsActiveToolAndNeverStartsTheNext()
    {
        using var stop = new CancellationTokenSource(); var calls = 0;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = WindowsRefreshPlan.RunPhaseAsync(WindowsRefreshPlan.Attach(Core(), new(Store: true, Policies: true)), false,
            async task => { calls++; started.SetResult(); await finish.Task; return Tool(task); }, _ => { }, new Updates(), () => true, Idle, stop.Token);
        await started.Task; stop.Cancel(); Assert.IsFalse(pending.IsCompleted); finish.SetResult();
        var result = await pending;
        Assert.AreEqual(1, calls); Assert.AreEqual("Partial", result.State); Assert.AreEqual("Skipped", result.Followthrough!.Tools[1].State);
    }

    [TestMethod]
    public async Task JournalFailureAndFreshBusyOrDisconnectChecksPreventEffects()
    {
        var calls = 0;
        Task<RepairResult> Run(WindowsRepairTask task) { calls++; return Task.FromResult(Tool(task)); }
        var initial = WindowsRefreshPlan.Attach(Core(), new(Network: true));
        await Assert.ThrowsExactlyAsync<IOException>(() => WindowsRefreshPlan.RunPhaseAsync(initial, true, Run, _ => throw new IOException("fixture write failure"), new Updates(), () => true, Idle, default));
        Assert.AreEqual(0, calls);
        foreach (var condition in new[] { new WindowsServicingState(true, false), new WindowsServicingState(false, true) })
        {
            var result = await WindowsRefreshPlan.RunPhaseAsync(initial, true, Run, _ => { }, new Updates(), () => true, () => condition, default);
            Assert.AreEqual(0, calls); Assert.AreNotEqual("Completed", result.State);
        }
        var connected = true;
        await WindowsRefreshPlan.RunPhaseAsync(initial, true, Run, _ => connected = false, new Updates(), () => connected, Idle, default);
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public async Task UnknownDnsOrFailedToolCannotContinueOrClaimSuccess()
    {
        foreach (var output in new[] { Tool(WindowsRepairTask.FlushDns) with { State = "Unverified" }, Tool(WindowsRepairTask.FlushDns) with { ExitCode = 5, State = "Failed" } })
        {
            var result = await WindowsRefreshPlan.RunPhaseAsync(WindowsRefreshPlan.Attach(Core(), new(true, true, true)), true,
                _ => Task.FromResult(output), _ => { }, new Updates(), () => true, Idle, default);
            Assert.AreEqual("Partial", result.State); Assert.IsTrue(result.Followthrough!.Tools.Skip(1).All(tool => tool.State == "Skipped"));
        }
    }

    [TestMethod]
    public async Task PolicyPreviewIsBoundedAndExplicitlyMarkedAsTruncated()
    {
        var result = await WindowsRefreshPlan.RunPhaseAsync(WindowsRefreshPlan.Attach(Core(), new(Policies: true)), false,
            task => Task.FromResult(Tool(task) with { Output = new string('X', 9000) }), _ => { }, new Updates(), () => true, Idle, default);
        Assert.AreEqual(8000, result.Followthrough!.Tools[0].Output.Length); Assert.IsTrue(result.Followthrough.Tools[0].Truncated);
        Assert.IsFalse(JsonSerializer.Serialize(result).Contains("XXXX", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ReopeningPendingFollowthroughNeverShowsIntegritySuccessAsWholePlanSuccess()
    {
        var fixture = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(fixture, "planned-refresh"); var initial = WindowsRefreshPlan.Attach(Core(), new(Store: true));
            using (var journal = new MaintenanceJournal(ledger, initial.Operation, WindowsRefresh.Action, new string('A', 64)))
            { WindowsRefresh.Save(journal, initial); }
            var reopened = WindowsRefresh.ReadLatest(ledger)!;
            Assert.AreEqual("Unverified", reopened.State); Assert.AreEqual("Unverified", reopened.Followthrough!.Tools[0].State);
            Assert.AreEqual("Completed", reopened.Followthrough.WindowsState);
            Assert.ThrowsExactly<IOException>(() => WindowsRefreshPlan.Validate(initial with { State = "Completed" }));
            Assert.ThrowsExactly<IOException>(() => WindowsRefreshPlan.Validate(initial with { Followthrough = initial.Followthrough! with { Tools = [new(WindowsRepairTask.RepairFiles, "Read", 0)] } }));
        }
        finally { SafeCleanerTests.RemoveFixture(fixture); }
    }

    [TestMethod]
    public async Task FollowthroughJournalKeepsItsCoreLogsAndNeverPersistsPolicyContents()
    {
        var fixture = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(fixture, "followthrough-history");
            var core = WindowsRefreshPlan.Attach(Core(), new(Store: true, Policies: true));
            using (var journal = new MaintenanceJournal(ledger, core.Operation, WindowsRefresh.Action, new string('A', 64)))
            {
                WindowsRefresh.SaveToolLog(journal, WindowsRepairTask.ScanHealth, new("Completed", "fixture", 0, false, "SUPPLIED CORE TOOL LOG"));
                WindowsRefresh.Save(journal, core);
            }
            var later = core with { Operation = Guid.NewGuid() };
            using (var journal = new MaintenanceJournal(ledger, later.Operation, WindowsRefresh.Action, new string('B', 64)))
            {
                await WindowsRefreshPlan.RunPhaseAsync(later, false, task => Task.FromResult(Tool(task)), value => WindowsRefresh.Save(journal, value), new Updates(), () => true, Idle, default);
            }
            var reopened = WindowsRefresh.ReadLatest(ledger)!;
            Assert.AreEqual(later.Operation, reopened.Operation); Assert.AreEqual("Partial", reopened.State);
            Assert.IsTrue(reopened.Followthrough!.Tools.All(tool => tool.Output.Length == 0));
            Assert.IsTrue(WindowsRefresh.ReadDetails(later.Operation, ledger).Contains("SUPPLIED CORE TOOL LOG", StringComparison.Ordinal));
            Assert.IsTrue(MaintenanceJournal.ReadOperation(ledger, later.Operation, WindowsRefresh.Action).All(record => !record.Evidence.Contains("PRIVATE", StringComparison.Ordinal)));
        }
        finally { SafeCleanerTests.RemoveFixture(fixture); }
    }

    [TestMethod]
    public async Task ModelFreezesOneRunSelectionAndRestartVerificationDoesNotReplayExtras()
    {
        var started = new TaskCompletionSource<RefreshResult>(TaskCreationOptions.RunContinuationsAsynchronously); RefreshPlan? captured = null; var checks = 0;
        using var model = new WindowsRefreshViewModel(() => null, (_, _) => throw new InvalidOperationException("wrong runner"),
            verificationRunner: (_, _) => { checks++; return Task.FromResult(Core()); },
            plannedRunner: (plan, _, _) => { captured = plan; return started.Task; });
        model.Network = model.Store = model.Policies = true;
        var pending = model.RunAsync(); Assert.IsTrue(model.IsBusy); model.Network = false;
        Assert.AreEqual(new RefreshPlan(true, true, true), captured); Assert.IsFalse(model.CanChoosePlan);
        started.SetResult(Core()); await pending;
        Assert.IsFalse(model.Network || model.Store || model.Policies);
        model.AcceptLatest(Core("RestartRequired") with { RestartRequired = true }); model.Network = true;
        await model.RunAsync(); Assert.AreEqual(1, checks); Assert.IsFalse(model.Network);
    }
}

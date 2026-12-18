using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class WindowsRefreshStabilityTests
{
    private static RefreshResult Clean() => new(Guid.NewGuid(), "Completed", false, false,
        Enumerable.Range(0, 4).Select(n => new RefreshProgress(n, "Completed", "")).ToArray())
        { Maintenance = new("NotNeeded", "", false) };

    [TestMethod]
    [DataRow("No restart is required.", false)]
    [DataRow("No system reboot is required.", false)]
    [DataRow("No repair pending.", false)]
    [DataRow("Không cần khởi động lại.", false)]
    [DataRow("A reboot is required.", true)]
    [DataRow("No restart is required. A reboot is required for a different package.", true)]
    [DataRow("There is a system repair pending.", true)]
    public void RestartVerdictIgnoresNegationButRespectsExitCode(string line, bool restart)
    {
        var output = "No component store corruption detected. " + line;
        Assert.AreEqual(restart, WindowsRepair.Interpret(WindowsRepairTask.ScanHealth, 0, output).Restart);
        Assert.IsTrue(WindowsRepair.Interpret(WindowsRepairTask.ScanHealth, 3010, output).Restart);
        Assert.IsTrue(WindowsRepair.Interpret(WindowsRepairTask.ScanHealth, 1641, output).Restart);
    }

    [TestMethod]
    [DataRow("Der Windows-Ressourcenschutz hat keine Integritätsverletzungen gefunden.", "Healthy")]
    [DataRow("Protección de recursos de Windows no encontró ninguna infracción de integridad.", "Healthy")]
    [DataRow("Windows リソース保護は、整合性違反を検出しませんでした。", "Healthy")]
    [DataRow("Der Windows-Ressourcenschutz hat Integritätsverletzungen gefunden.", "Violations")]
    [DataRow("La protection des ressources Windows n’a trouvé aucune violation d’intégrité.", "Healthy")]
    [DataRow("Windows 资源保护未找到任何完整性冲突。", "Healthy")]
    [DataRow("Unknown language 100%", "Unknown")]
    [DataRow("Windows 资源保护未找到任何完整性冲突。 Der Windows-Ressourcenschutz hat Integritätsverletzungen gefunden.", "Unknown")]
    public void LocalizedSfcUsesSpecificVerdictsOnly(string output, string expected)
    {
        Assert.AreEqual(expected, WindowsRepair.Interpret(WindowsRepairTask.VerifyFiles, 0, output).Evidence.ToString());
        Assert.AreNotEqual("Completed", WindowsRepair.Interpret(WindowsRepairTask.VerifyFiles, 5, output).State);
    }

    [TestMethod]
    public async Task OnlyIndependentToolsExpireWithoutWaitingForServicing()
    {
        var exit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        foreach (var task in new[] { WindowsRepairTask.ResetStoreCache, WindowsRepairTask.FlushDns, WindowsRepairTask.UserPolicyReport })
        {
            Assert.IsFalse(await WindowsRepair.WatchToolAsync(task, exit.Task, () => TimeSpan.Zero, null,
                delay => { Assert.IsTrue(delay.TotalSeconds is >= 30 and <= 120); return Task.CompletedTask; }));
        }
        var samples = new List<bool>();
        var time = 0;
        Assert.IsTrue(await WindowsRepair.WatchToolAsync(WindowsRepairTask.RestoreHealth, exit.Task, () => TimeSpan.FromSeconds(time),
            active => { samples.Add(active); if (samples.Count == 2) { exit.SetResult(); } return Task.CompletedTask; },
            _ => { if (samples.Count == 0) { time++; } return Task.CompletedTask; }));
        Assert.IsTrue(samples is [true, false]);
    }

    [TestMethod]
    public async Task ElevatedSessionKeepsMachineTasksAndSkipsAccountTools()
    {
        var plan = new RefreshPlan(true, true, true);
        var calls = new List<WindowsRepairTask>();
        Task<RepairResult> Run(WindowsRepairTask t)
        {
            calls.Add(t);
            return Task.FromResult(WindowsRepair.Interpret(t, 0, "Successfully flushed the DNS Resolver Cache"));
        }
        var current = WindowsRefreshPlan.Attach(Clean(), plan);
        foreach (var helper in new[] { true, false })
        {
            current = await WindowsRefreshPlan.RunPhaseAsync(current, helper, Run, _ => { }, new Progress<RefreshProgress>(),
                () => true, () => new(false, false), default, true, elevatedUi: true);
        }
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.FlushDns }, calls);
        Assert.AreEqual("StandardAccount", current.Followthrough!.Reason);
        Assert.AreEqual("Partial", current.State);
        Assert.IsTrue(MaintenanceViewModel.RequiresUserProfile(RefreshAction.Account));
        Assert.IsFalse(MaintenanceViewModel.RequiresUserProfile(RefreshAction.SystemTemp));
        Assert.IsTrue(MaintenanceViewModel.RequiresUserProfile(RefreshAction.Bin));
    }

    [TestMethod]
    public async Task RetryConfirmsOnlyFailedItemsAndCannotBeRestoredFromHistory()
    {
        var prior = Clean() with { State = "Partial", Batch = new([
            new(RefreshAction.Account, "Completed", Deleted: 3), new(RefreshAction.SystemTemp, "Blocked")]) };
        var confirmations = new List<string>();
        var runs = 0;
        using var vm = new WindowsRefreshViewModel(() => null, (_, _) => throw new AssertFailedException());
        vm.ConfigureBundle((plan, scope, _, _) =>
        {
            runs++;
            if (runs == 1) { return Task.FromResult(prior); }
            Assert.AreEqual((byte)0, plan.Mask);
            Assert.IsTrue(scope.ExtrasOnly);
            CollectionAssert.AreEqual(new[] { RefreshAction.SystemTemp }, scope.Actions().ToArray());
            return Task.FromResult(Clean() with { ExtrasOnly = true, State = "Partial",
                Maintenance = new("Skipped", "", false), Batch = new([new(RefreshAction.SystemTemp, "Completed")]) });
        }, confirmScope: prompt => { confirmations.Add(prompt); return confirmations.Count > 1; });
        await vm.RunAsync();
        Assert.IsTrue(vm.CanRetry);
        await vm.RetryAsync();
        Assert.AreEqual(1, runs);
        await vm.RetryAsync();
        Assert.AreEqual(2, runs);
        Assert.IsFalse(vm.CanRetry);
        Assert.IsTrue(vm.VerifiedFinish);
        vm.AcceptLatest(prior);
        Assert.IsFalse(vm.CanRetry);
    }

    [TestMethod]
    public void NeverReplayAnUnknownChangeOrItsDependent()
    {
        var prior = Clean() with { State = "Partial", Batch = new([
            new(RefreshAction.Winsock, "Unverified"), new(RefreshAction.Ip, "Skipped"),
            new(RefreshAction.Account, "Partial", Deleted: 3, Held: 4) { KeptOnly = true }]) };
        var scope = new RefreshOptions(Winsock: true, Ip: true);
        Assert.IsNull(RefreshRetry.Create(prior, new(), scope));
        Assert.IsNull(RefreshRetry.Create(prior with { RestartRequired = true }, new(), scope));
        Assert.IsNull(RefreshRetry.Create(prior with { BatchJournalFailed = true }, new(), scope));
    }

    [TestMethod]
    public async Task OptionalReadFailureOrCancellationDoesNotBlockMaintenance()
    {
        var error = await RefreshChecks.ObserveAsync(() => throw new IOException("private-log"), default);
        Assert.DoesNotContain("private-log", error);
        Assert.AreEqual("next", await RefreshChecks.ObserveAsync(() => "next", default));
        Assert.AreEqual(error, await RefreshChecks.ObserveAsync(() => throw new AssertFailedException(), new CancellationToken(true)));
    }

    [TestMethod]
    public void EvidenceExposesHintsWithoutPrivateLogText()
    {
        var hint = RefreshChecks.LogEvidence(@"Error C:\Users\private\untrusted 0x800F081F 0x800f081f 0x80070070");
        Assert.Contains("install.wim", hint);
        Assert.DoesNotContain("private", hint);
        Assert.IsTrue(new RepositoryReport(1358).Inconsistent);
        Assert.IsTrue(new RepositoryReport(unchecked((int)0x8007054E)).Inconsistent);
        Assert.IsFalse(new RepositoryReport(null).Inconsistent);
        Assert.AreEqual(RefreshEvidence.Network(0x40), RefreshEvidence.Network(0x400));
        Assert.AreNotEqual(RefreshEvidence.Network(0), RefreshEvidence.Network(0x40));
        var now = DateTimeOffset.UtcNow;
        Assert.IsTrue(WindowsRefreshViewModel.NewBoot(now.AddHours(-2), now, 90000));
        Assert.IsFalse(WindowsRefreshViewModel.NewBoot(now.AddMinutes(-1), now, 90000));
        Assert.IsFalse(WindowsRefreshViewModel.NewBoot(null, now, 90000));
    }

    [TestMethod]
    public void InstallFailureDoesNotQualifyForBlindCacheDeletion()
    {
        var script = WindowsRepair.Command(WindowsRepairTask.RecoverUpdate).Arguments.Last();
        var branch = script.IndexOf("if($installError)", StringComparison.Ordinal);
        var done = script.IndexOf("exit 0", branch, StringComparison.Ordinal);
        var clear = script.IndexOf("Delete-DeliveryOptimizationCache", StringComparison.Ordinal);
        Assert.IsTrue(branch >= 0 && done > branch && clear > done);
        Assert.DoesNotContain("Download()", script);
        Assert.DoesNotContain("Install()", script);
        Assert.AreEqual("Completed", WindowsCleanupTasks.InterpretFixed(WindowsRepairTask.RecoverUpdate, 0, "NX:INSTALL_CHECKED").State);
        Assert.AreEqual("Failed", WindowsCleanupTasks.InterpretFixed(WindowsRepairTask.RecoverUpdate, 0, "NX:INSTALL_FAILED").State);
    }
}

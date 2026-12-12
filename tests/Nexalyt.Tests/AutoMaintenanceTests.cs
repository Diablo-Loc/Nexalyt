using System.IO;
using System.Security.Cryptography;
using Microsoft.Win32;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class AutoMaintenanceTests
{
    [TestMethod]
    [DataRow("unreadable")]
    [DataRow("empty")]
    [DataRow("tail")]
    public void UnreadableNewerScopeCannotRestoreAnOlderDeletionGrant(string damage)
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "ledger"); var old = AutoMaintenance.Save(ledger, true);
            var revoked = AutoMaintenance.Save(ledger, false);
            var path = Path.Combine(ledger, revoked.Revision.ToString("N") + ".nxmaint");
            if (damage == "tail") { File.AppendAllText(path, "Supplied corrupt tail"); }
            else { File.WriteAllText(path, damage == "empty" ? "" : "Supplied unreadable newest scope"); }
            Assert.ThrowsExactly<IOException>(() => AutoMaintenance.Load(ledger));
            Assert.IsFalse(AutoMaintenance.AuthorityCurrent("AutoTemp/v1/" + old.Revision.ToString("N"), ledger));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void OnlyTheExactOwnedActiveJournalCanBeExcludedFromAuthorityReading()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "ledger"); var saved = AutoMaintenance.Save(ledger, true);
            using var active = new MaintenanceJournal(ledger, Guid.NewGuid(), "Owned active fixture", new string('A', 64));
            Assert.ThrowsExactly<IOException>(() => AutoMaintenance.Load(ledger));
            Assert.AreEqual(saved, AutoMaintenance.Load(ledger, active));
            Assert.ThrowsExactly<IOException>(() => AutoMaintenance.Load(Path.Combine(root, "other"), active));
            File.WriteAllText(Path.Combine(ledger, Guid.NewGuid().ToString("N") + ".nxmaint"), "Unknown fixture alongside the active writer");
            Assert.ThrowsExactly<IOException>(() => AutoMaintenance.Load(ledger, active));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task PreparationFailureClearsBothPriorResultsAndPriorCompletedSteps()
    {
        using var model = new MaintenanceViewModel();
        model.AcceptAutoResult(new("Completed", 1, 0, 0, 10, 4096, true, "old-summary", "old-details", []));
        for (var index = 0; index < model.AutoSteps.Count; index++) { model.AutoSteps[index] = model.AutoSteps[index] with { State = "Completed", Detail = "old-step" }; }
        Assert.IsNull(await model.PrepareRecommendedRunAsync(() => Task.FromException<AutoApproval>(new IOException("Supplied preparation failure"))));
        Assert.IsFalse(model.AutoDetails.Contains("old-details", StringComparison.Ordinal));
        Assert.IsFalse(model.AutoReport.Contains("old-summary", StringComparison.Ordinal));
        Assert.IsTrue(model.AutoSteps.All(step => step.State == "Chờ" && step.Detail.Length == 0));
        StringAssert.Contains(model.AutoStatus, "không dọn hoặc sửa Windows");
    }
    [TestMethod]
    public void ProtectedRecommendedRecordWithNullSavedScopeCannotBecomeAuthority()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "ledger"); var run = Guid.NewGuid();
            var scope = new AutoScope(4, true, run, 1, "Cân bằng", CheckWindows: true, RepairDetected: true, NestedTemp: true);
            var authority = new RecommendedAuthority(1, run, null!, scope, DateTimeOffset.UtcNow, true);
            var data = "RecommendedScope/v1:" + System.Text.Json.JsonSerializer.Serialize(authority);
            using (var journal = new MaintenanceJournal(ledger, AutoMaintenance.RecommendedOperation(run, "authority"), AutoMaintenance.RecommendedAction, AutoMaintenance.Digest(data)))
            { journal.Append("Authorized", data); journal.Append("Completed", data); }
            Assert.ThrowsExactly<IOException>(() => AutoMaintenance.ResolveAuthority("AutoTempRun/v1/" + run.ToString("N"), ledger));
            Assert.IsFalse(AutoMaintenance.RecommendedDescription(data).Contains("null", StringComparison.Ordinal));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task PartialEndMarkerBlocksFurtherEffectsAndCannotBeMistakenForAbsence()
    {
        var root = SafeCleanerTests.CreateFixture();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<AutoResult>? run = null;
        try
        {
            var ledger = Path.Combine(root, "ledger"); var approval = AutoMaintenance.PrepareRecommended(ledger, true); var repairs = 0;
            run = AutoMaintenance.RunCoreAsync(approval.Scope, async _ => { entered.SetResult(); await resume.Task; return new(DateTimeOffset.UtcNow, "owned", 100, 50, [], []); }, _ => root, ledger,
                new InlineProgress(_ => { }), CancellationToken.None, approval: approval, repair: task => { repairs++; return HealthyRecommendedRepair(task); });
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var operation = AutoMaintenance.RecommendedOperation(approval.Recommended!.Run, "end");
            using (var journal = new MaintenanceJournal(ledger, operation, AutoMaintenance.RecommendedAction, new string('A', 64)))
            { journal.Append("Authorized", "Supplied incomplete end marker"); }
            Assert.IsFalse(AutoMaintenance.AuthorityCurrent("AutoTempRun/v1/" + approval.Recommended.Run.ToString("N"), ledger));
            resume.SetResult(); var result = await run;
            Assert.AreEqual(0, result.Deleted); Assert.AreEqual(0, repairs); Assert.AreEqual("RecoveryRequired", result.State);
        }
        finally { resume.TrySetResult(); if (run is not null) { await run; } SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void RestartFollowupPersistsWithoutReplayingAndRejectsAmbiguousBootOrChangedFacts()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "ledger"); var scope = AutoMaintenance.Save(ledger, false);
            var oldBoot = DateTimeOffset.UtcNow.AddDays(-1);
            var prepared = MaintenanceFollowups.Prepare(ledger, Guid.NewGuid(), oldBoot, scope);
            Assert.AreEqual(prepared, MaintenanceFollowups.Load(ledger));
            StringAssert.Contains(MaintenanceFollowups.Describe(prepared), "tác động có thể đã xảy ra");
            var finished = prepared with { Phase = "Final", State = "Partial", Deleted = 1, Bytes = 8192, Restart = true, Pending = "Supplied: integrity recheck still pending; never repair automatically" };
            MaintenanceFollowups.Save(ledger, finished); Assert.AreEqual(finished, MaintenanceFollowups.Load(ledger));
            Assert.IsFalse(MaintenanceFollowups.NewBoot(finished, oldBoot, DateTimeOffset.UtcNow));
            Assert.IsFalse(MaintenanceFollowups.NewBoot(finished, null, DateTimeOffset.UtcNow));
            Assert.IsFalse(MaintenanceFollowups.NewBoot(finished with { Boot = null }, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            Assert.IsFalse(MaintenanceFollowups.NewBoot(finished, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow));
            var boot = DateTimeOffset.UtcNow;
            Assert.IsTrue(MaintenanceFollowups.NewBoot(finished, boot, DateTimeOffset.UtcNow));
            var events = new DiagnosticEventBatch([new(boot.AddDays(-1), "Application", "Application Error", 1000), new(boot, "Application", "Application Error", 1000)], "Supplied limited source") { Truncated = true };
            var since = MaintenanceFollowups.SinceBoot(events, boot, DateTimeOffset.UtcNow);
            Assert.AreEqual(1, since.Events.Count); Assert.IsTrue(since.Truncated);
            Assert.IsTrue(MaintenanceFollowups.SinceBoot(events, boot.AddDays(1), DateTimeOffset.UtcNow).MissingChannel);
            var checkedRecord = finished with { Phase = "Rechecked", CheckedBoot = boot, Report = "Supplied readonly assessment only" };
            MaintenanceFollowups.Save(ledger, checkedRecord); Assert.AreEqual(checkedRecord, MaintenanceFollowups.Load(ledger));
            Assert.IsTrue(MaintenanceFollowups.Load(ledger)!.Restart); StringAssert.Contains(MaintenanceFollowups.Describe(checkedRecord), "still pending");
            Assert.Throws<IOException>(() => MaintenanceFollowups.Save(ledger, checkedRecord with { Deleted = 2 }));
            var interrupted = MaintenanceFollowups.Prepare(ledger, Guid.NewGuid(), oldBoot, scope);
            Assert.AreEqual(prepared.Generation + 1, interrupted.Generation);
            Assert.AreEqual(interrupted, MaintenanceFollowups.Load(ledger));
            StringAssert.Contains(MaintenanceFollowups.Describe(interrupted), "chưa có tổng kết");
            Assert.IsTrue(MaintenanceJournal.Read(ledger).Any(row => row.Action == MaintenanceFollowups.Action && row.Evidence.Contains("không tự chạy lại", StringComparison.Ordinal)));
            Assert.AreEqual("Cần kiểm tra · chưa xác minh", MaintenanceFollowups.HistoryRow(new(DateTimeOffset.UtcNow, MaintenanceFollowups.Action, "Completed", "broken fixture")).State);
            using (var broken = new MaintenanceJournal(ledger, Guid.NewGuid(), MaintenanceFollowups.Action, new string('A', 64))) { broken.Append("Completed", "broken fixture"); }
            Assert.Throws<System.Text.Json.JsonException>(() => MaintenanceFollowups.Load(ledger));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task NestedTempRequiresNewAuthorityAndDiagnosticsCannotGrantSystemChanges()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var folder = Path.Combine(root, "owned", "cache"); Directory.CreateDirectory(folder);
            var old = Path.Combine(folder, "old.tmp"); File.WriteAllBytes(old, new byte[8192]); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-40));
            var recent = Path.Combine(folder, "recent.tmp"); File.WriteAllText(recent, "keep recent");
            var control = Path.Combine(folder, "personal.txt"); File.WriteAllText(control, "keep control");
            var scan = await MaintenanceInspection.NestedAutoCoreAsync(root, CancellationToken.None);
            Assert.AreEqual(3, scan.Groups.Single().Files); Assert.AreEqual(1, scan.Largest.Count); Assert.IsFalse(scan.Largest.Single().Selected);
            var ledger = Path.Combine(root, "ledger"); var legacy = AutoMaintenance.Save(ledger, true);
            Assert.IsFalse(AutoMaintenance.Load(ledger).NestedTemp);
            var preview = SafeCleaner.PreviewCore(scan.Largest, false, _ => root); Assert.AreEqual(1, preview.Targets.Count);
            var denied = new CleanerPlan(preview.Targets, preview.Skipped, false, "AutoTemp/v1/" + legacy.Revision.ToString("N"));
            Assert.Throws<IOException>(() => SafeCleaner.ExecuteCore(denied, ledger, _ => root, CancellationToken.None)); Assert.IsTrue(File.Exists(old));
            var scope = AutoMaintenance.Save(ledger, true, "Cân bằng", nestedTemp: true);
            Assert.AreEqual(4, scope.Version); Assert.AreEqual(scope, AutoMaintenance.Load(ledger));
            Assert.Throws<IOException>(() => AutoMaintenance.ValidateScope(scope with { Version = 3 }));
            Assert.IsFalse(AutoMaintenance.Candidate("Temp tài khoản", "..\\old.tmp", 1, DateTimeOffset.UtcNow.AddDays(-40), DateTimeOffset.UtcNow, true));
            Assert.IsFalse(AutoMaintenance.Candidate("Temp tài khoản", "owned\\Windows\\old.tmp", 1, DateTimeOffset.UtcNow.AddDays(-40), DateTimeOffset.UtcNow, true));
            Assert.IsFalse(AutoMaintenance.Candidate("Temp tài khoản", "a\\b\\c\\d\\e\\old.tmp", 1, DateTimeOffset.UtcNow.AddDays(-40), DateTimeOffset.UtcNow, true));
            var now = DateTimeOffset.UtcNow;
            var findings = DiagnosticsAnalysis.System([], new([new(now, "Application", "Application Error", 1000) { Application = "OwnedTrial.exe", Module = "ntdll.dll" }], "Supplied event only"), now);
            var repairs = 0;
            var result = await AutoMaintenance.RunCoreAsync(scope, _ => Task.FromResult(scan), _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None,
                repair: _ => { repairs++; throw new AssertFailedException("Diagnosis must not grant Repair"); }, findings: findings);
            Assert.AreEqual(1, result.Deleted); Assert.IsTrue(result.JournalVerified); Assert.AreEqual(0, repairs);
            Assert.IsFalse(File.Exists(old)); Assert.IsTrue(Directory.Exists(folder));
            Assert.AreEqual("keep recent", File.ReadAllText(recent)); Assert.AreEqual("keep control", File.ReadAllText(control));
            StringAssert.Contains(result.Details, "OwnedTrial.exe"); StringAssert.Contains(result.Details, "Kiểm chứng:");
            Assert.IsTrue(MaintenanceJournal.Read(ledger).Any(row => row.Action == "Auto Maintenance" && row.Evidence.Contains("Chẩn đoán", StringComparison.Ordinal)));
            await Assert.ThrowsAsync<IOException>(() => MaintenanceInspection.NestedAutoCoreAsync(Path.GetPathRoot(Environment.SystemDirectory)!, CancellationToken.None));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task OneButtonMaintenanceNeedsNoSetupButCannotSaveOrActWithoutRunConsent()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "ledger");
            Assert.Throws<IOException>(() => AutoMaintenance.PrepareRecommended(ledger, false));
            Assert.IsFalse(Directory.Exists(ledger));
            var approval = AutoMaintenance.PrepareRecommended(ledger, true);
            Assert.AreEqual(AutoScope.Default, AutoMaintenance.Load(ledger), "The one-run recommendation must not replace saved preferences.");
            Assert.IsTrue(approval.Confirmed); Assert.IsTrue(approval.Scope.AllowTemp); Assert.IsTrue(approval.Scope.CheckWindows); Assert.IsTrue(approval.Scope.RepairDetected);
            Assert.IsFalse(approval.Scope.GameMode); Assert.IsNull(approval.Scope.PowerPlan); Assert.IsNull(approval.Scope.Services);
            var file = FileRow(root, "owned-one-button.tmp");
            var control = Path.Combine(root, "keep.txt"); File.WriteAllText(control, "preserve");
            var tasks = new List<WindowsRepairTask>();
            var result = await AutoMaintenance.RunCoreAsync(approval.Scope, token => Scan(root, token), _ => root, ledger,
                new InlineProgress(_ => { }), CancellationToken.None, approval: approval, repair: task =>
                {
                    tasks.Add(task); return Task.FromResult(WindowsRepair.Interpret(task, 0, task == WindowsRepairTask.ScanHealth ? "No component store corruption detected." : "Windows Resource Protection did not find any integrity violations."));
                });
            Assert.AreEqual("Completed", result.State, result.Details); Assert.AreEqual(1, result.Deleted); Assert.IsTrue(result.JournalVerified);
            Assert.IsFalse(File.Exists(Path.Combine(root, file.Name))); Assert.AreEqual("preserve", File.ReadAllText(control));
            CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.VerifyFiles }, tasks);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task WindowsRefreshReusesRepairOnlyForConfirmedScopeAndStopsOnFailureOrRestart()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "ledger");
            var scope = AutoMaintenance.Save(ledger, false, "Cân bằng", checkWindows: true, repairDetected: true);
            Assert.AreEqual(3, scope.Version); Assert.AreEqual(scope, AutoMaintenance.Load(ledger));
            Assert.Throws<IOException>(() => AutoMaintenance.Save(ledger, false, "Chỉ kiểm tra", checkWindows: true, repairDetected: true));
            Assert.Throws<IOException>(() => AutoMaintenance.ValidateScope(scope with { CheckWindows = false }));
            var approval = new AutoApproval(scope, null, null, null, "Supplied fixture only", false);
            Assert.IsTrue(approval.NeedsConfirmation); Assert.Throws<IOException>(() => AutoMaintenance.ValidateApproval(scope, approval));
            var calls = new List<WindowsRepairTask>();
            Task<RepairResult> Healthy(WindowsRepairTask task)
            {
                calls.Add(task); return Task.FromResult(WindowsRepair.Interpret(task, 0, task == WindowsRepairTask.ScanHealth ? "No component store corruption detected." : "Windows Resource Protection did not find any integrity violations."));
            }
            var snapshot = new MaintenanceSnapshot(DateTimeOffset.UtcNow, "owned", 1000, 500, [], []);
            var denied = await AutoMaintenance.RunCoreAsync(scope, _ => Task.FromResult(snapshot), _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None, approval: approval, repair: Healthy);
            Assert.AreEqual("Failed", denied.State); Assert.AreEqual(0, calls.Count);
            var result = await AutoMaintenance.RunCoreAsync(scope, _ => Task.FromResult(snapshot), _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None, approval: approval with { Confirmed = true }, repair: Healthy);
            Assert.AreEqual("Completed", result.State, result.Details); Assert.IsTrue(result.JournalVerified); Assert.IsFalse(result.RestartRequired);
            CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.VerifyFiles }, calls);
            calls.Clear();
            var partialSnapshot = snapshot with { Groups = [new("owned partial inventory", 0, 0, 0, 0, 1, true, "Supplied read limit")] };
            var partialResult = await AutoMaintenance.RunCoreAsync(scope, _ => Task.FromResult(partialSnapshot), _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None,
                approval: approval with { Confirmed = true }, repair: Healthy);
            Assert.AreEqual("Partial", partialResult.State); Assert.AreEqual("Completed", partialResult.Steps[4].State); Assert.AreEqual("Bỏ qua", partialResult.Steps[2].State);
            calls.Clear();
            var restarted = await AutoMaintenance.CheckIntegrityAsync(scope, task => { calls.Add(task); return Task.FromResult(new RepairResult("Partial", "Supplied restart", 3010, true, "")); }, () => { }, CancellationToken.None);
            Assert.IsTrue(restarted.Restart); Assert.AreEqual(1, calls.Count); Assert.IsFalse(restarted.RepairAttempted);
            calls.Clear();
            var cancelled = await AutoMaintenance.CheckIntegrityAsync(scope, task => { calls.Add(task); return Task.FromResult(new RepairResult("Cancelled", "Supplied UAC decline", 1223, false, "")); }, () => { }, CancellationToken.None);
            Assert.AreEqual("Cancelled", cancelled.State); Assert.AreEqual(1, calls.Count); Assert.IsFalse(cancelled.RepairAttempted);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task WindowsRefreshRepairsOnlyMeasuredCorruptionAndRechecksWithCancellationBetweenTools()
    {
        var scope = new AutoScope(3, false, Guid.NewGuid(), 1, "Cân bằng", CheckWindows: true, RepairDetected: true);
        var calls = new List<WindowsRepairTask>();
        Task<RepairResult> CorruptThenRepair(WindowsRepairTask task)
        {
            calls.Add(task);
            var output = task switch
            {
                WindowsRepairTask.ScanHealth when calls.Count == 1 => "The component store is repairable.",
                WindowsRepairTask.RestoreHealth => "The restore operation completed successfully.",
                WindowsRepairTask.ScanHealth => "No component store corruption detected.",
                WindowsRepairTask.VerifyFiles when calls.Count == 4 => "Windows Resource Protection found integrity violations.",
                WindowsRepairTask.RepairFiles => "Windows Resource Protection found corrupt files and successfully repaired them.",
                _ => "Windows Resource Protection did not find any integrity violations."
            };
            return Task.FromResult(WindowsRepair.Interpret(task, 0, output));
        }
        var repaired = await AutoMaintenance.CheckIntegrityAsync(scope, CorruptThenRepair, () => { }, CancellationToken.None);
        Assert.AreEqual("Completed", repaired.State); Assert.IsTrue(repaired.RepairAttempted);
        CollectionAssert.AreEqual(new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.RestoreHealth, WindowsRepairTask.ScanHealth, WindowsRepairTask.VerifyFiles, WindowsRepairTask.RepairFiles, WindowsRepairTask.VerifyFiles }, calls);
        calls.Clear();
        var inspect = await AutoMaintenance.CheckIntegrityAsync(scope with { RepairDetected = false }, CorruptThenRepair, () => { }, CancellationToken.None);
        Assert.AreEqual("Partial", inspect.State); Assert.IsFalse(inspect.RepairAttempted); Assert.AreEqual(1, calls.Count);
        calls.Clear();
        using var stop = new CancellationTokenSource();
        var stopped = await AutoMaintenance.CheckIntegrityAsync(scope, task => { var result = CorruptThenRepair(task); stop.Cancel(); return result; }, () => { }, stop.Token);
        Assert.AreEqual("Cancelled", stopped.State); Assert.IsFalse(stopped.RepairAttempted); Assert.AreEqual(1, calls.Count);
    }
    [TestMethod]
    public async Task SmartProfileRoundtripUsesExistingTweakReceiptAndOwnedRecovery()
    {
        var root = SafeCleanerTests.CreateFixture(); var path = @"Software\Nexalyt.Tests\Smart-" + Guid.NewGuid().ToString("N");
        using var registry = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        try
        {
            using var key = registry.CreateSubKey(path, true); key.SetValue("AutoGameModeEnabled", 0, RegistryValueKind.DWord); key.SetValue("Control", "keep");
            var ledger = Path.Combine(root, "ledger"); var scope = AutoMaintenance.Save(ledger, false, "Gaming", true);
            Assert.AreEqual(scope, AutoMaintenance.Load(ledger)); Assert.AreEqual(2, scope.Version);
            var receipt = new TweakReceipt(1, "game-mode", WindowsTweaks.ReadCore(key, "AutoGameModeEnabled"), 1, DateTimeOffset.UtcNow);
            var approval = new AutoApproval(scope, receipt, null, null, "Owned fixture only", false); Assert.IsFalse(approval.NeedsConfirmation);
            var snapshot = new MaintenanceSnapshot(DateTimeOffset.UtcNow, "owned", 1000, 500, [], []);
            var result = await AutoMaintenance.RunCoreAsync(scope, _ => Task.FromResult(snapshot), _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None,
                readSpace: _ => (1000, 490), approval: approval, ownedTweakFixture: key);
            Assert.AreEqual("Completed", result.State, result.Details); Assert.AreEqual(1, result.Adjusted); Assert.AreEqual(0, result.Deleted);
            Assert.AreEqual(500L, result.AvailableBefore); Assert.AreEqual(490L, result.AvailableAfter); StringAssert.Contains(result.Measurements, "không quy toàn bộ");
            Assert.AreEqual(1, key.GetValue("AutoGameModeEnabled")); Assert.AreEqual(receipt, WindowsTweaks.Pending(ledger).Single());
            Assert.AreEqual("Completed", WindowsTweaks.Change(receipt, true, ledger, key).State); Assert.AreEqual(0, key.GetValue("AutoGameModeEnabled")); Assert.AreEqual("keep", key.GetValue("Control"));
            Assert.AreEqual(0, WindowsTweaks.Pending(ledger).Count);
        }
        finally { registry.DeleteSubKeyTree(path, false); SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task SmartMissingConfirmationStopsBeforeCleanerAndUnavailableMeasurementIsNotInvented()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "ledger"); var scope = AutoMaintenance.Save(ledger, true, "Expert", false, Guid.NewGuid()); var scans = 0;
            var blocked = await AutoMaintenance.RunCoreAsync(scope, _ => { scans++; return Scan(root, CancellationToken.None); }, _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None);
            Assert.AreEqual("Failed", blocked.State); Assert.AreEqual(0, scans); Assert.AreEqual(0, blocked.Deleted);
            var receipt = new PowerReceipt(1, "Switch", scope.PowerPlan!.Value, Guid.NewGuid(), new string('A', 64), new string('B', 64), "", null, 0, DateTimeOffset.UtcNow);
            var approval = new AutoApproval(scope, null, receipt, null, "Supplied only", false); Assert.IsTrue(approval.NeedsConfirmation);
            Assert.Throws<IOException>(() => AutoMaintenance.ValidateApproval(scope, approval));
            AutoMaintenance.ValidateApproval(scope, approval with { Confirmed = true });
            Assert.Throws<IOException>(() => AutoMaintenance.Save(ledger, true, "Chỉ kiểm tra"));
            var inspect = AutoMaintenance.Save(ledger, false, "Chỉ kiểm tra");
            var snapshot = new MaintenanceSnapshot(DateTimeOffset.UtcNow, "owned", 1000, 500, [], []);
            var result = await AutoMaintenance.RunCoreAsync(inspect, _ => Task.FromResult(snapshot), _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None,
                readSpace: _ => throw new IOException("Owned unavailable probe"));
            Assert.IsNull(result.AvailableAfter); StringAssert.Contains(result.Measurements, "Chưa đủ số đo"); Assert.AreEqual(0, result.Adjusted); Assert.IsTrue(result.JournalVerified);
            var row = FileRow(root, "owned-smart.tmp");
            var partialScope = AutoMaintenance.Save(ledger, true, "Expert", powerPlan: Guid.NewGuid());
            var unavailable = new AutoApproval(partialScope, null, null, null, "Owned test: selected plan unavailable; skipped", true);
            var partial = await AutoMaintenance.RunCoreAsync(partialScope, token => Scan(root, token), _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None, approval: unavailable);
            Assert.AreEqual("Partial", partial.State, partial.Details); Assert.AreEqual(1, partial.Deleted); Assert.AreEqual(0, partial.Adjusted);
            Assert.IsFalse(System.IO.File.Exists(Path.Combine(root, row.Name))); Assert.IsTrue(partial.JournalVerified);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    private sealed class InlineProgress(Action<AutoStep> action) : IProgress<AutoStep> { public void Report(AutoStep value) => action(value); }
    private static MaintenanceFile FileRow(string root, string name, int bytes = 8192, int days = 40)
    {
        _ = SafeCleanerTests.Row(root, name, bytes); var path = Path.Combine(root, name); System.IO.File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-days));
        var info = new FileInfo(path); return new("Temp tài khoản", name, info.Length, new DateTimeOffset(info.LastWriteTimeUtc));
    }
    private static Task<MaintenanceSnapshot> Scan(string root, CancellationToken token)
    {
        var files = new List<MaintenanceFile>(); var now = DateTimeOffset.UtcNow; var group = MaintenanceInspection.Inspect("Temp tài khoản", root, now, files, token);
        var volume = Path.GetPathRoot(root)!; var space = MaintenanceInspection.Space(volume);
        return Task.FromResult(new MaintenanceSnapshot(now, volume, space.Capacity, space.Available, [group], files.OrderByDescending(file => file.Bytes).Take(40).ToArray()));
    }
    [TestMethod]
    public async Task SavedScopeSurvivesReloadAndDefaultRunNeverDeletes()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var old = FileRow(root, "old.tmp"); var hash = SHA256.HashData(System.IO.File.ReadAllBytes(Path.Combine(root, old.Name))); var ledger = Path.Combine(root, "ledger");
            Assert.AreEqual(AutoScope.Default, AutoMaintenance.Load(ledger));
            var result = await AutoMaintenance.RunCoreAsync(AutoScope.Default, token => Scan(root, token), _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None);
            Assert.AreEqual("Completed", result.State); Assert.AreEqual(0, result.Deleted); Assert.IsTrue(result.JournalVerified);
            CollectionAssert.AreEqual(hash, SHA256.HashData(System.IO.File.ReadAllBytes(Path.Combine(root, old.Name))));
            var saved = AutoMaintenance.Save(ledger, true); Assert.AreEqual(saved, AutoMaintenance.Load(ledger)); Assert.IsTrue(saved.AllowTemp);
            Assert.IsFalse(AutoMaintenance.Save(ledger, false).AllowTemp); Assert.IsFalse(AutoMaintenance.Load(ledger).AllowTemp);
            Assert.AreEqual(2, MaintenanceJournal.ReadAction(ledger, AutoMaintenance.ProfileAction).Count);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ActualSyntheticTempDeletionReusesCleanerAndPreservesOtherData(bool changeOne)
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var first = FileRow(root, "first.tmp", 1048576); var second = FileRow(root, "second.temp");
            var recent = FileRow(root, "recent.tmp", days: 10); var cache = FileRow(root, "keep.cache");
            var keep = SHA256.HashData(System.IO.File.ReadAllBytes(Path.Combine(root, cache.Name))); var ledger = Path.Combine(root, "ledger"); var scope = AutoMaintenance.Save(ledger, true);
            var progress = new InlineProgress(step => { if (changeOne && step.Index == 2 && step.State == "Đang chạy") { System.IO.File.AppendAllText(Path.Combine(root, first.Name), "changed after preview"); } });
            var result = await AutoMaintenance.RunCoreAsync(scope, token => Scan(root, token), _ => root, ledger, progress, CancellationToken.None);
            Assert.AreEqual(changeOne ? "Partial" : "Completed", result.State, result.Details);
            Assert.AreEqual(changeOne ? 1 : 2, result.Deleted); Assert.AreEqual(changeOne ? 8192L : 1056768L, result.LogicalBytes);
            Assert.AreEqual(changeOne, System.IO.File.Exists(Path.Combine(root, first.Name))); Assert.IsFalse(System.IO.File.Exists(Path.Combine(root, second.Name)));
            Assert.IsTrue(System.IO.File.Exists(Path.Combine(root, recent.Name))); CollectionAssert.AreEqual(keep, SHA256.HashData(System.IO.File.ReadAllBytes(Path.Combine(root, cache.Name))));
            Assert.IsTrue(result.JournalVerified); Assert.AreEqual(result.State, MaintenanceJournal.ReadAction(ledger, "Auto Maintenance")[0].State);
            Assert.AreEqual(6, result.Steps.Count); Assert.IsFalse(result.Steps.Any(step => step.State == "Đang chạy"));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task CancellationAndRevokedScopePreventFurtherEffects()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var row = FileRow(root, "owned.tmp"); var ledger = Path.Combine(root, "ledger"); var scope = AutoMaintenance.Save(ledger, true); var scans = 0;
            using var stop = new CancellationTokenSource(); stop.Cancel();
            var cancelled = await AutoMaintenance.RunCoreAsync(scope, token => { scans++; return Scan(root, token); }, _ => root, ledger, new InlineProgress(_ => { }), stop.Token);
            Assert.AreEqual("Cancelled", cancelled.State); Assert.AreEqual(0, scans); Assert.AreEqual(0, cancelled.Deleted);
            var progress = new InlineProgress(step => { if (step.Index == 2 && step.State == "Đang chạy") { AutoMaintenance.Save(ledger, false); } });
            var revoked = await AutoMaintenance.RunCoreAsync(scope, token => Scan(root, token), _ => root, ledger, progress, CancellationToken.None);
            Assert.AreEqual("Cancelled", revoked.State, revoked.Details); Assert.AreEqual(0, revoked.Deleted); Assert.IsTrue(System.IO.File.Exists(Path.Combine(root, row.Name)));
            Assert.IsFalse(AutoMaintenance.Load(ledger).AllowTemp);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task NoCandidateAndJournalFailureRemainTruthful()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var row = FileRow(root, "recent.tmp", days: 1); var ledger = Path.Combine(root, "ledger"); var scope = AutoMaintenance.Save(ledger, true);
            var skipped = await AutoMaintenance.RunCoreAsync(scope, token => Scan(root, token), _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None);
            Assert.AreEqual("Skipped", skipped.State); Assert.AreEqual(0, skipped.Deleted);
            Assert.AreEqual("Skipped", MaintenanceJournal.ReadAction(ledger, "Auto Maintenance")[0].State);
            var blocked = Path.Combine(root, "blocked"); System.IO.File.WriteAllText(blocked, "owned fixture");
            var failure = await AutoMaintenance.RunCoreAsync(AutoScope.Default, token => Scan(root, token), _ => root, blocked, new InlineProgress(_ => { }), CancellationToken.None);
            Assert.AreEqual("RecoveryRequired", failure.State); Assert.IsFalse(failure.JournalVerified); Assert.AreEqual(0, failure.Deleted);
            Assert.IsTrue(System.IO.File.Exists(Path.Combine(root, row.Name)));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void InterruptedScopeNeverRestoresAnOlderGrantAndExplicitSaveRecovers()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "ledger"); var original = AutoMaintenance.Save(ledger, true);
            var interrupted = new AutoScope(1, false, Guid.NewGuid(), original.Sequence + 1);
            var data = System.Text.Json.JsonSerializer.Serialize(interrupted);
            using (var journal = new MaintenanceJournal(ledger, interrupted.Revision, AutoMaintenance.ProfileAction, AutoMaintenance.Digest(data)))
            { journal.Append("Authorized", "AutoScope:" + data); }
            Assert.ThrowsExactly<IOException>(() => AutoMaintenance.Load(ledger));
            var recovered = AutoMaintenance.Save(ledger, false); Assert.AreEqual(interrupted.Sequence + 1, recovered.Sequence);
            Assert.AreEqual(recovered, AutoMaintenance.Load(ledger)); Assert.IsFalse(recovered.AllowTemp);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void SharedInspectionCollectsEligibleAutomaticCandidatesInsteadOfOnlyLargestUnrelatedFiles()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 42; index++) { _ = FileRow(root, $"cache{index}.cache", bytes: 16384); }
            var old = FileRow(root, "small.tmp", bytes: 1024); var rows = new List<MaintenanceFile>(); var now = DateTimeOffset.UtcNow;
            var result = MaintenanceInspection.Inspect("Temp tài khoản", root, now, rows, CancellationToken.None, collect: row => AutoMaintenance.Candidate(row.Group, row.Name, row.Bytes, row.LastWriteUtc, now));
            Assert.AreEqual(43, result.Files); Assert.AreEqual(1, rows.Count); Assert.AreEqual(old.Name, rows[0].Name);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void AutomaticPolicyRejectsOtherScopesAndBudget()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var group in new[] { "NVIDIA DXCache", "NVIDIA GLCache", "Recycle Bin", "C:\\Windows" })
        { Assert.IsFalse(AutoMaintenance.Candidate(group, "old.tmp", 1, now.AddDays(-40), now)); }
        foreach (var name in new[] { @"nested\old.tmp", "..\\old.tmp", "old.cache", "game.sav" })
        { Assert.IsFalse(AutoMaintenance.Candidate("Temp tài khoản", name, 1, now.AddDays(-40), now)); }
        Assert.IsFalse(AutoMaintenance.Candidate("Temp tài khoản", "old.tmp", AutoMaintenance.MaximumBytes + 1, now.AddDays(-40), now));
        Assert.IsFalse(AutoMaintenance.ValidAuthority("AutoTemp/v1/" + Guid.Empty.ToString("N")));
        Assert.IsFalse(AutoMaintenance.ValidAuthority("AutoTemp/v2/" + Guid.NewGuid().ToString("N")));
    }

    private static Task<RepairResult> HealthyRecommendedRepair(WindowsRepairTask task) => Task.FromResult(WindowsRepair.Interpret(task, 0,
        task == WindowsRepairTask.ScanHealth ? "No component store corruption detected." : "Windows Resource Protection did not find any integrity violations."));

    [TestMethod]
    public async Task RecommendedRunPreservesCustomPreferencesAndKeepsEachExecutedStep()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "ledger");
            var saved = AutoMaintenance.Save(ledger, false, "Expert", gameMode: true, powerPlan: Guid.NewGuid(), services: "Gaming");
            _ = FileRow(root, "owned-recommended.tmp");
            var approval = AutoMaintenance.PrepareRecommended(ledger, true);
            Assert.AreEqual(saved, AutoMaintenance.Load(ledger)); Assert.AreEqual(saved, approval.Recommended!.Saved);
            var result = await AutoMaintenance.RunCoreAsync(approval.Scope, token => Scan(root, token), _ => root, ledger,
                new InlineProgress(_ => { }), CancellationToken.None, approval: approval, repair: HealthyRecommendedRepair);
            Assert.AreEqual("Completed", result.State, result.Details); Assert.AreEqual(1, result.Deleted);
            Assert.AreEqual(saved, AutoMaintenance.Load(ledger)); Assert.HasCount(1, MaintenanceJournal.ReadAction(ledger, AutoMaintenance.ProfileAction));
            Assert.HasCount(6, result.Steps);
            Assert.AreEqual("Dọn Temp", result.Steps[2].Title); Assert.AreEqual("Completed", result.Steps[2].State);
            Assert.AreEqual("Cấu hình hiệu năng", result.Steps[3].Title); Assert.AreEqual("Bỏ qua", result.Steps[3].State);
            Assert.AreEqual("Kiểm tra Windows", result.Steps[4].Title); Assert.AreEqual("Completed", result.Steps[4].State);
            Assert.IsFalse(AutoMaintenance.AuthorityCurrent("AutoTempRun/v1/" + approval.Recommended.Run.ToString("N"), ledger));
            Assert.Throws<IOException>(() => AutoMaintenance.ResolveAuthority("AutoTempRun/v1/" + approval.Recommended.Run.ToString("N"), ledger));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public async Task RejectedSecondRunnerCannotReuseOrRetireTheFirstRecommendedClaim()
    {
        var root = SafeCleanerTests.CreateFixture();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<AutoResult>? first = null;
        try
        {
            var ledger = Path.Combine(root, "ledger"); var approval = AutoMaintenance.PrepareRecommended(ledger, true);
            var source = new MaintenanceSnapshot(DateTimeOffset.UtcNow, "owned", 100, 50, [], []);
            first = AutoMaintenance.RunCoreAsync(approval.Scope, async _ => { entered.SetResult(); await resume.Task; return source; }, _ => root, ledger,
                new InlineProgress(_ => { }), CancellationToken.None, approval: approval, repair: HealthyRecommendedRepair);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var authority = "AutoTempRun/v1/" + approval.Recommended!.Run.ToString("N");
            Assert.IsTrue(AutoMaintenance.AuthorityCurrent(authority, ledger));
            var scans = 0;
            var second = await AutoMaintenance.RunCoreAsync(approval.Scope, _ => { scans++; return Task.FromResult(source); }, _ => root, ledger,
                new InlineProgress(_ => { }), CancellationToken.None, approval: approval, repair: HealthyRecommendedRepair);
            Assert.AreEqual("Failed", second.State); Assert.AreEqual(0, scans);
            Assert.IsTrue(AutoMaintenance.AuthorityCurrent(authority, ledger), "A rejected runner must not consume the active runner's claim.");
            resume.SetResult(); Assert.AreEqual("Completed", (await first).State);
            Assert.IsFalse(AutoMaintenance.AuthorityCurrent(authority, ledger));
            var replay = await AutoMaintenance.RunCoreAsync(approval.Scope, _ => { scans++; return Task.FromResult(source); }, _ => root, ledger,
                new InlineProgress(_ => { }), CancellationToken.None, approval: approval, repair: HealthyRecommendedRepair);
            Assert.AreEqual("Failed", replay.State); Assert.AreEqual(0, scans);
        }
        finally { resume.TrySetResult(); if (first is not null) { await first; } SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public async Task RecommendedAuthorityRejectsRevocationExpiryUnconfirmedAndChangedFixedScope()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "ledger"); var row = FileRow(root, "owned-keep.tmp");
            var approval = AutoMaintenance.PrepareRecommended(ledger, true);
            var revoked = await AutoMaintenance.RunCoreAsync(approval.Scope, async token => { var scan = await Scan(root, token); AutoMaintenance.Save(ledger, false); return scan; }, _ => root, ledger,
                new InlineProgress(_ => { }), CancellationToken.None, approval: approval, repair: _ => throw new AssertFailedException("Revoked scope must not reach Windows."));
            Assert.AreEqual(0, revoked.Deleted); Assert.IsTrue(File.Exists(Path.Combine(root, row.Name)));
            Assert.IsTrue(revoked.State is "Failed" or "Cancelled");

            var run = Guid.NewGuid(); var fixedScope = approval.Scope with { Revision = run };
            var expired = new RecommendedAuthority(1, run, AutoMaintenance.Load(ledger), fixedScope, DateTimeOffset.UtcNow.AddMinutes(-6), true);
            var data = "RecommendedScope/v1:" + System.Text.Json.JsonSerializer.Serialize(expired);
            using (var journal = new MaintenanceJournal(ledger, AutoMaintenance.RecommendedOperation(run, "authority"), AutoMaintenance.RecommendedAction, AutoMaintenance.Digest(data)))
            { journal.Append("Authorized", data); journal.Append("Completed", data); }
            var scans = 0;
            var expiredApproval = new AutoApproval(fixedScope, null, null, null, "Owned stale consent fixture", false) { Confirmed = true, Recommended = expired };
            var expiredResult = await AutoMaintenance.RunCoreAsync(fixedScope, token => { scans++; return Scan(root, token); }, _ => root, ledger,
                new InlineProgress(_ => { }), CancellationToken.None, approval: expiredApproval, repair: HealthyRecommendedRepair);
            Assert.AreEqual("Failed", expiredResult.State); Assert.AreEqual(0, scans); Assert.AreEqual(0, expiredResult.Deleted);
            Assert.Throws<IOException>(() => AutoMaintenance.ValidateApproval(fixedScope, expiredApproval with { Confirmed = false }));
            Assert.Throws<IOException>(() => AutoMaintenance.ValidateApproval(fixedScope with { RepairDetected = false }, expiredApproval));
            Assert.IsTrue(File.Exists(Path.Combine(root, row.Name)));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void DraftScopeListsUnsavedChoicesAndCurrentResultCannotReusePreviousDetails()
    {
        using var model = new MaintenanceViewModel();
        model.AutoPreset = 2; model.AutoAllowTemp = true; model.AutoNestedTemp = true; model.AutoRepairDetected = true;
        model.AutoGameMode = true; model.AutoPowerEnabled = true;
        var plan = new PowerPlanRow(Guid.NewGuid(), "Supplied plan label"); model.AutoPowerPlan = plan;
        model.AutoServicesEnabled = true; model.AutoServicesProfile = "Gaming";
        var draft = model.BuildAutoDraftSummary(false);
        StringAssert.Contains(draft, ".tmp/.temp"); StringAssert.Contains(draft, "4 cấp con"); StringAssert.Contains(draft, "chỉ sửa khi xác nhận có hỏng");
        StringAssert.Contains(draft, plan.Label); StringAssert.Contains(draft, "profile Gaming"); StringAssert.Contains(draft, "Bản nháp chưa lưu");
        Assert.IsFalse(model.CanAutoStart); Assert.AreEqual(4, model.AutoPresets.Count); Assert.AreEqual(4, model.AutoPresetLabels.Count);
        Assert.AreEqual("Gaming", model.AutoPresets[model.AutoPreset]); StringAssert.Contains(model.AutoPresetDescription, "Bạn chọn từng tác vụ");
        model.AcceptAutoResult(new("Completed", 1, 0, 0, 10, 4096, true, "previous-summary", "previous-details", []));
        StringAssert.Contains(model.AutoDetails, "previous-details");
        model.BeginAutoResult(); Assert.IsFalse(model.AutoDetails.Contains("previous-details", StringComparison.Ordinal));
        Assert.IsFalse(model.AutoReport.Contains("previous-summary", StringComparison.Ordinal));
        StringAssert.Contains(model.BuildAutoReport(false), "chưa có tổng kết");
        model.AutoResultUnavailable(); Assert.IsFalse(model.AutoDetails.Contains("previous-details", StringComparison.Ordinal));
        StringAssert.Contains(model.AutoDetails, "không dùng chi tiết lượt trước");
        Assert.IsFalse(model.BuildAutoReport(false).Contains("previous-summary", StringComparison.Ordinal));
    }
}

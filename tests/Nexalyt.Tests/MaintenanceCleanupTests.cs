using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MaintenanceCleanupTests
{
    [TestMethod]
    public void ManualTempIncludesNewAndNonTmpFilesButRetainsIdentityLockAndReadonlyGuards()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            foreach (var name in new[] { "recent.bin", "changed.cache", "locked.data", "readonly.tmp", "Nexalyt-protected.tmp" })
            { File.WriteAllBytes(Path.Combine(root, name), [71, 72, 73]); }
            File.SetAttributes(Path.Combine(root, "readonly.tmp"), FileAttributes.ReadOnly);
            var scan = MaintenanceViewModel.InspectManual(SafeCleaner.ManualTempGroup, root, CancellationToken.None);
            Assert.IsTrue(scan.Files.Any(f => f.Name == "recent.bin"));
            Assert.IsFalse(scan.Files.Any(f => f.Name.Contains("Nexalyt", StringComparison.Ordinal)));
            Assert.ThrowsExactly<IOException>(() => SafeCleaner.PreviewCore(scan.Files, false, _ => root));
            var plan = SafeCleaner.PreviewCore(scan.Files, false, _ => root, manualTemp: true);
            Assert.IsTrue(plan.ManualTemp); Assert.AreEqual(3, plan.Targets.Count);
            Assert.IsTrue(File.Exists(Path.Combine(root, "recent.bin"))); // Preview is read-only.
            File.AppendAllText(Path.Combine(root, "changed.cache"), "changed");
            using (var lease = new FileStream(Path.Combine(root, "locked.data"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var result = SafeCleaner.ExecuteCore(plan, Path.Combine(root, "ledger"), _ => root, CancellationToken.None);
                Assert.AreEqual(1, result.Deleted); Assert.IsTrue(result.JournalVerified); Assert.AreEqual("Partial", result.State);
                Assert.IsFalse(File.Exists(Path.Combine(root, "recent.bin")));
                Assert.IsTrue(File.Exists(Path.Combine(root, "changed.cache"))); Assert.IsTrue(File.Exists(Path.Combine(root, "locked.data")));
            }
            Assert.IsTrue(File.Exists(Path.Combine(root, "readonly.tmp"))); Assert.IsTrue(Directory.Exists(root));
            Assert.ThrowsExactly<IOException>(() => SafeCleaner.ExecuteCore(plan, Path.Combine(root, "ledger"), _ => root, CancellationToken.None));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void ManualScanRetainsMoreThanFortyCandidatesAndEachConfirmedJournalStaysBounded()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var i = 0; i < 83; i++) { File.WriteAllBytes(Path.Combine(root, $"owned-{i}.data"), [71]); }
            var scan = MaintenanceViewModel.InspectManual(SafeCleaner.ManualTempGroup, root, CancellationToken.None);
            Assert.HasCount(83, scan.Files); Assert.IsTrue(scan.Files.All(f => !f.Selected));
            Assert.ThrowsExactly<IOException>(() => SafeCleaner.PreviewCore(scan.Files, false, _ => root, manualTemp: true));
            var plans = scan.Files.Chunk(SafeCleaner.MaximumSelected).Select(rows => SafeCleaner.PreviewCore(rows, false, _ => root, manualTemp: true)).ToArray();
            Assert.HasCount(3, plans);
            foreach (var plan in plans)
            {
                var result = SafeCleaner.ExecuteCore(plan, Path.Combine(root, "ledger"), _ => root, CancellationToken.None);
                Assert.AreEqual("Completed", result.State, result.Details); Assert.IsTrue(result.JournalVerified);
            }
            Assert.IsEmpty(Directory.GetFiles(root, "owned-*.data"));
            Assert.HasCount(3, MaintenanceJournal.Read(Path.Combine(root, "ledger")));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void ManualAuthorityCannotBeReusedAsAutomaticOrShaderCleanup()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            File.WriteAllBytes(Path.Combine(root, "new.data"), [71]);
            var rows = MaintenanceViewModel.InspectManual(SafeCleaner.ManualTempGroup, root, CancellationToken.None).Files;
            Assert.ThrowsExactly<IOException>(() => SafeCleaner.PreviewCore(rows, true, _ => root, true));
            var preview = SafeCleaner.PreviewCore(rows, false, _ => root, true);
            var forged = new CleanerPlan(preview.Targets, [], false, authority: "AutoTemp", manualTemp: true);
            Assert.ThrowsExactly<IOException>(() => SafeCleaner.ExecuteCore(forged, Path.Combine(root, "ledger"), _ => root, CancellationToken.None));
            Assert.IsTrue(File.Exists(Path.Combine(root, "new.data")));
            Assert.IsFalse(AutoMaintenance.Candidate(SafeCleaner.ManualTempGroup, "new.data", 1, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, true));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public async Task ClosingDuringMultiBatchPreviewStopsBeforeReturningApprovalAndKeepsOwnedFiles()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var i = 0; i < 83; i++) { File.WriteAllBytes(Path.Combine(root, $"close-{i}.data"), [71]); }
            using var model = new MaintenanceViewModel();
            var group = model.CleanupGroups.Single(g => g.Kind == CleanupKind.UserTemp);
            group.Ready = true; group.At = DateTimeOffset.UtcNow;
            group.Candidates = Directory.EnumerateFiles(root).Select(path =>
            {
                var file = new FileInfo(path);
                return new MaintenanceFile(SafeCleaner.ManualTempGroup, Path.GetRelativePath(SafeCleaner.Root(SafeCleaner.ManualTempGroup), path), file.Length, file.LastWriteTimeUtc);
            }).ToArray();
            group.Selected = true;
            var preview = model.PreviewCleanupAsync();
            await model.StopForCloseAsync();
            Assert.IsNull(await preview); Assert.IsFalse(model.CanScan);
            Assert.HasCount(83, Directory.GetFiles(root, "close-*.data"));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void FixedSystemCleanupNeverAddsResetBasePinnedFilesOrSecurityBypasses()
    {
        var components = WindowsRepair.Command(WindowsRepairTask.CleanComponents);
        Assert.AreEqual("Dism.exe", components.File); CollectionAssert.Contains(components.Arguments, "/StartComponentCleanup");
        foreach (var task in new[] { WindowsRepairTask.AnalyzeComponents, WindowsRepairTask.CleanComponents, WindowsRepairTask.AnalyzeDelivery, WindowsRepairTask.CleanDelivery })
        {
            var command = string.Join(' ', WindowsRepair.Command(task).Arguments);
            foreach (var denied in new[] { "ResetBase", "IncludePinnedFiles", "Remove-Item", "Stop-Service", "ExecutionPolicy", "PeerInfo", "SoftwareDistribution" })
            { Assert.IsFalse(command.Contains(denied, StringComparison.OrdinalIgnoreCase), denied); }
        }
        var analyze = string.Join(' ', WindowsRepair.Command(WindowsRepairTask.AnalyzeDelivery).Arguments);
        Assert.IsFalse(analyze.Contains("Delete-DeliveryOptimizationCache -Force", StringComparison.Ordinal));
        Assert.IsTrue(string.Join(' ', WindowsRepair.Command(WindowsRepairTask.CleanDelivery).Arguments).Contains("Delete-DeliveryOptimizationCache -Force", StringComparison.Ordinal));
        Assert.AreEqual(5, WindowsRepair.Choices.Length);
    }

    [TestMethod]
    public void SystemAnalysisRequiresRecognizedEvidenceAndNeverClaimsVerifiedBytes()
    {
        Assert.AreEqual("Ready", WindowsRepair.Interpret(WindowsRepairTask.AnalyzeComponents, 0, "Component Store Cleanup Recommended : Yes\n").State);
        Assert.AreEqual("NotNeeded", WindowsRepair.Interpret(WindowsRepairTask.AnalyzeComponents, 0, "Component Store Cleanup Recommended : No\n").State);
        Assert.AreEqual("Unverified", WindowsRepair.Interpret(WindowsRepairTask.AnalyzeComponents, 0, "").State);
        Assert.AreEqual("Unverified", WindowsRepair.Interpret(WindowsRepairTask.AnalyzeComponents, 0, "Component Store Cleanup Recommended : Yes\nComponent Store Cleanup Recommended : No").State);
        Assert.AreEqual("Failed", WindowsRepair.Interpret(WindowsRepairTask.AnalyzeComponents, 5, "Component Store Cleanup Recommended : Yes").State);
        Assert.AreEqual("Blocked", WindowsRepair.Interpret(WindowsRepairTask.AnalyzeDelivery, 0, "NEXALYT:BUSY").State);
        Assert.AreEqual("Ready", WindowsRepair.Interpret(WindowsRepairTask.AnalyzeDelivery, 0, "NEXALYT:DELIVERY_READY").State);
        var clean = WindowsRepair.Interpret(WindowsRepairTask.CleanDelivery, 0, "NEXALYT:DELIVERY_COMMAND_COMPLETED");
        Assert.AreEqual("Partial", clean.State); StringAssert.Contains(clean.Summary, "chưa xác minh");
        Assert.AreEqual("Unverified", WindowsRepair.Interpret(WindowsRepairTask.CleanComponents, 0, "").State);
        var restart = WindowsRepair.Interpret(WindowsRepairTask.CleanComponents, 3010, "The operation completed successfully.");
        Assert.IsTrue(restart.Restart); Assert.AreEqual("Partial", restart.State);
        var pending = WindowsRepair.Interpret(WindowsRepairTask.AnalyzeComponents, 3010, "Component Store Cleanup Recommended : Yes\n");
        Assert.IsTrue(pending.Restart); Assert.IsFalse(WindowsCleanupTasks.CanCleanAfter(pending));
        Assert.IsFalse(WindowsCleanupTasks.CanCleanAfter(pending with { State = "Unverified", Restart = false }));
        Assert.IsTrue(WindowsCleanupTasks.CanCleanAfter(pending with { Restart = false }));
    }

    [TestMethod]
    public void UnknownAmountDoesNotMeanZeroOrAutomaticEligibilityAndScopeChangeRevokesPreview()
    {
        using var model = new MaintenanceViewModel();
        Assert.IsTrue(model.CleanupGroups.All(g => !g.Selected)); Assert.IsFalse(model.CanCleanupAction);
        var system = model.CleanupGroups.Single(g => g.Kind == CleanupKind.Components);
        Assert.AreEqual("Chưa rõ dung lượng", system.Size); system.Selected = true;
        Assert.AreEqual("Phân tích trước", model.CleanupAction); Assert.IsTrue(model.CanCleanupAction);
        system.Ready = true; system.State = "Đủ điều kiện dọn · chưa rõ dung lượng";
        Assert.AreEqual("Xem trước", model.CleanupAction); Assert.AreEqual("Chưa rõ dung lượng", system.Size);
        var blocked = model.CleanupGroups.Single(g => g.Kind == CleanupKind.SystemTemp); blocked.State = "Giữ lại";
        blocked.Selected = true; Assert.IsFalse(blocked.Selected);
        Assert.IsNull(model.SuggestedRepair); Assert.IsFalse(model.CanSuggestedRepair);
        Assert.AreEqual(3, model.RepairChecks.Count);
    }
}

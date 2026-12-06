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
            Assert.AreEqual(CleanerPreEffectRejectionReason.AlreadyUsed, Assert.ThrowsExactly<CleanerPreEffectRejectionException>(() => SafeCleaner.ExecuteCore(plan, Path.Combine(root, "ledger"), _ => root, CancellationToken.None)).Reason);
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
            Assert.AreEqual(CleanerPreEffectRejectionReason.InvalidPlan, Assert.ThrowsExactly<CleanerPreEffectRejectionException>(() => SafeCleaner.ExecuteCore(forged, Path.Combine(root, "ledger"), _ => root, CancellationToken.None)).Reason);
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

    [STATestMethod]
    [DoNotParallelize]
    public void CancellingPreviewUsesTheSameStopRequestAndKeepsMaintenanceUsable()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel();
        var group = model.CleanupGroups.Single(g => g.Kind == CleanupKind.Components);
        group.Ready = true; group.At = DateTimeOffset.UtcNow; group.Selected = true;
        var requested = false;
        model.PropertyChanged += (_, _) =>
        {
            if (requested || !model.IsWorking) { return; }
            requested = true; Assert.IsTrue(model.CanCancel); model.CancelScan();
        };
        var preview = model.PreviewCleanupAsync(); ProductExperienceTests.PumpFixtureTask(preview);
        Assert.IsTrue(requested); Assert.IsNull(preview.Result);
        Assert.IsTrue(model.CanScan, "A stop request must not retire the maintenance lifetime.");
        StringAssert.Contains(model.Status, "Đã dừng xem trước");
    }

    [STATestMethod]
    [DoNotParallelize]
    public void ActualPendingCloseCancelsPreviewBeforeReturningAnyApproval()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var main = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        var window = new MainWindow(main); var model = (MaintenanceViewModel)window.MaintenanceState;
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        var group = model.CleanupGroups.Single(g => g.Kind == CleanupKind.Components);
        group.Ready = true; group.At = DateTimeOffset.UtcNow; group.Selected = true;
        Task? closing = null; var requested = false;
        model.PropertyChanged += (_, _) =>
        {
            if (requested || !model.IsWorking) { return; }
            requested = true; closing = window.RequestMaintenanceCloseAsync();
        };
        try
        {
            // Only constructs the prospective fixed task. No helper, Windows command,
            // journal, scan or real file operation is started by this preview fixture.
            var preview = model.PreviewCleanupAsync(); ProductExperienceTests.PumpFixtureTask(preview);
            Assert.IsTrue(requested); Assert.IsNotNull(closing); Assert.IsNull(preview.Result);
            ProductExperienceTests.PumpFixtureTask(closing); ProductExperienceTests.PumpFixtureTask(closed.Task);
            Assert.IsFalse(model.IsWorking);
        }
        finally
        {
            window.CancelMaintenanceClose();
            if (!closed.Task.IsCompleted) { window.Close(); ProductExperienceTests.PumpFixtureTask(closed.Task); }
            ProductExperienceTests.PumpFixtureTask(main.DisposeAsync().AsTask());
        }
    }

    [TestMethod]
    public void ReportCombinesFileBatchesByGroupAndRetainsEveryRawReceipt()
    {
        var report = new CleanupRunReport([
            new(CleanupKind.UserTemp, "Temp tài khoản", 40),
            new(CleanupKind.UserTemp, "Temp tài khoản", 10),
            new(CleanupKind.SystemTemp, "Temp Windows", 4)
        ]);
        report.Start(0); report.FileFinished(0, new(30, 10, 0, 30720, 32768, 10, true, "Partial", "receipt-1"));
        report.Start(1); report.FileFinished(1, new(8, 1, 1, 8192, 8192, 10, true, "RecoveryRequired", "receipt-2"));
        report.Start(2); report.FileFinished(2, new(4, 0, 0, 4096, 4096, 10, true, "Completed", "receipt-3"));
        Assert.IsFalse(report.HasPending);
        StringAssert.Contains(report.Summary, "xóa 42 tệp"); StringAssert.Contains(report.Summary, "giữ lại 11"); StringAssert.Contains(report.Summary, "chưa xác minh 1");
        StringAssert.Contains(report.Details, "Temp tài khoản: đã xác nhận xóa 38 tệp");
        StringAssert.Contains(report.Details, "Temp Windows: đã xác nhận xóa 4 tệp");
        foreach (var receipt in new[] { "receipt-1", "receipt-2", "receipt-3" }) { StringAssert.Contains(report.Details, receipt); }
        StringAssert.Contains(report.Details, "Temp tài khoản · bước 1/3");
    }

    [TestMethod]
    public void ReportKeepsUnknownSystemBytesSeparateFromVerifiedFileBytes()
    {
        var report = new CleanupRunReport([
            new(CleanupKind.UserTemp, "Temp tài khoản", 2),
            new(CleanupKind.Components, "Windows Update · thành phần cũ")
        ]);
        report.Start(0); report.FileFinished(0, new(2, 0, 0, 2048, 4096, 999999, true, "Completed", "owned-file-receipt"));
        report.Start(1); report.ExternalFinished(1, "Partial", "Windows command completed; bytes not measured.");
        StringAssert.Contains(report.Summary, "xóa 2 tệp · 2 KiB");
        StringAssert.Contains(report.Summary, "1 nhóm qua Windows");
        StringAssert.Contains(report.Summary, "chưa xác minh dung lượng thu hồi");
        StringAssert.Contains(report.Details, "Windows Update · thành phần cũ: Kết quả một phần");
        StringAssert.Contains(report.Details, "owned-file-receipt");
        Assert.IsFalse(report.Summary.Contains("999999", StringComparison.Ordinal), "Whole-volume free-space deltas must not become confirmed cleanup bytes.");
    }

    [TestMethod]
    public void StoppedReportNamesRemainingGroupsAndUnstartedFileBatches()
    {
        var report = new CleanupRunReport([
            new(CleanupKind.UserTemp, "Temp tài khoản", 40),
            new(CleanupKind.UserTemp, "Temp tài khoản", 17),
            new(CleanupKind.Components, "Windows Update · thành phần cũ")
        ]);
        report.Start(0); report.FileFinished(0, new(35, 5, 0, 35840, 36864, null, true, "Partial", "first completed batch"));
        Assert.IsTrue(report.HasPending); StringAssert.Contains(report.Summary, "Còn 2 nhóm chưa thực hiện hết");
        StringAssert.Contains(report.Details, "Temp tài khoản · 1 bước còn chờ · 17 tệp trong xem trước");
        StringAssert.Contains(report.Details, "Windows Update · thành phần cũ · 1 bước còn chờ · dung lượng chưa rõ");
        StringAssert.Contains(report.Details, "Chưa thực hiện"); StringAssert.Contains(report.Details, "first completed batch");
    }

    [TestMethod]
    public void InterruptedReportRetainsCompletedEvidenceAndDoesNotTreatUncertainWorkAsPendingOrSuccess()
    {
        var report = new CleanupRunReport([
            new(CleanupKind.UserTemp, "Temp tài khoản", 40),
            new(CleanupKind.UserTemp, "Temp tài khoản", 20, 3),
            new(CleanupKind.Delivery, "Cache phân phối cập nhật")
        ]);
        report.Start(0); report.FileFinished(0, new(38, 2, 0, 38912, 40960, null, true, "Partial", "completed-before-error"));
        report.Start(1); report.Interrupted("journal-or-executor-error");
        Assert.IsTrue(report.HasPending);
        StringAssert.Contains(report.Summary, "xóa 38 tệp"); StringAssert.Contains(report.Summary, "giữ lại 5");
        StringAssert.Contains(report.Summary, "chưa xác minh 20"); StringAssert.Contains(report.Summary, "Còn 1 nhóm");
        StringAssert.Contains(report.Details, "Nhật ký/tác động chưa xác minh");
        StringAssert.Contains(report.Details, "completed-before-error"); StringAssert.Contains(report.Details, "journal-or-executor-error");
        Assert.IsFalse(report.Details.Contains("Temp tài khoản · 1 bước còn chờ", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AllRejectedFilesDoNotClaimADeletionJournalAndSystemFailureIsVisibleInSummary()
    {
        var report = new CleanupRunReport([
            new(CleanupKind.SystemTemp, "Temp Windows", 0, 3),
            new(CleanupKind.Delivery, "Cache phân phối cập nhật")
        ]);
        report.Start(0); report.NoEligibleFiles(0, "kept-a\nkept-b\nkept-c");
        report.Start(1); report.ExternalFinished(1, "Failed", "Windows error details");
        Assert.IsFalse(report.HasPending); StringAssert.Contains(report.Summary, "xóa 0 tệp");
        StringAssert.Contains(report.Summary, "giữ lại 3"); StringAssert.Contains(report.Summary, "1 nhóm có lỗi/chưa xác minh");
        StringAssert.Contains(report.Details, "Temp Windows: đã xác nhận xóa 0 tệp");
        StringAssert.Contains(report.Details, "Chưa có tác động được yêu cầu"); StringAssert.Contains(report.Details, "Windows error details");
        Assert.IsFalse(report.Details.Contains("Nhật ký các lô đã thực hiện được xác nhận", StringComparison.Ordinal));
    }

    [TestMethod]
    public void CancelledLastBatchStillReportsCancellationEvenWithoutUnstartedSteps()
    {
        var report = new CleanupRunReport([new(CleanupKind.UserTemp, "Temp tài khoản", 40)]);
        report.Start(0); report.FileFinished(0, new(0, 40, 0, 0, 0, null, true, "Cancelled", ""));
        Assert.IsFalse(report.HasPending);
        StringAssert.Contains(report.Summary, "Đã hủy"); StringAssert.Contains(report.Summary, "giữ lại 40");
        StringAssert.Contains(report.Details, "Temp tài khoản: đã xác nhận xóa 0 tệp"); StringAssert.Contains(report.Details, "Cancelled");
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
        Assert.AreEqual(4, model.RepairChecks.Count);
        Assert.IsTrue(model.RepairChecks.All(choice => !choice.Changes));
        Assert.IsTrue(model.RepairChecks.Any(choice => choice.Task == WindowsRepairTask.UserPolicyReport));
    }

    [TestMethod]
    public void PartEffectsCountWithheldAndPreviewRejectedFilesExactlyOnceAndKeepPendingSeparate()
    {
        var report = new CleanupRunReport([
            new(CleanupKind.UserTemp, "Temp tài khoản", 0, 4),
            new(CleanupKind.UserTemp, "Temp tài khoản", 3, 2),
            new(CleanupKind.UserTemp, "Temp tài khoản", 2, 1),
            new(CleanupKind.BrowserCache, "Cache Chrome và Edge", 2),
            new(CleanupKind.Components, "Windows Update · thành phần cũ")
        ]);
        report.NoEligibleFiles(0, "Withheld whole batch by user choice.");
        // Skipped already includes two preview rejections plus one target retained at execution.
        report.Start(1); report.FileFinished(1, new(1, 3, 1, 100, 4096, 999999, true, "Partial", "owned receipt"));
        report.Start(3); report.FileFinished(3, new(2, 0, 0, 200, 8192, 999999, true, "Completed", "other group"));
        report.Start(4); report.ExternalFinished(4, "Partial", "Windows effects and reclaimed bytes remain unknown.");
        Assert.AreEqual(new CleanupPartEffects(1, 100, 7, 1, 3), report.Effects(CleanupKind.UserTemp));
        Assert.AreEqual(new CleanupPartEffects(2, 200, 0, 0, 0), report.Effects(CleanupKind.BrowserCache));
        Assert.AreEqual(new CleanupPartEffects(0, 0, 0, 0, 0), report.Effects(CleanupKind.Components));
        var effects = report.Effects(CleanupKind.UserTemp);
        Assert.AreEqual(12L, effects.Deleted + effects.Retained + effects.Failed + effects.ApprovedNotRun,
            "Each metadata candidate must enter only one coverage outcome.");
    }

    [TestMethod]
    public void PartEffectsKeepInterruptedTargetsUnverifiedAndUnstartedTargetsPending()
    {
        var report = new CleanupRunReport([
            new(CleanupKind.CrashDumps, "Bản kết xuất lỗi cũ", 2, 1),
            new(CleanupKind.CrashDumps, "Bản kết xuất lỗi cũ", 4, 2),
            new(CleanupKind.CrashDumps, "Bản kết xuất lỗi cũ", 3, 1)
        ]);
        report.Start(0); report.FileFinished(0, new(1, 2, 0, 100, 4096, null, true, "Partial", "owned completed batch"));
        report.Start(1); report.Interrupted("Owned fixture: outcome of the current targets is unknown.");
        Assert.AreEqual(new CleanupPartEffects(1, 100, 4, 4, 4), report.Effects(CleanupKind.CrashDumps));
        Assert.IsTrue(report.HasPending);
    }

    [TestMethod]
    [DoNotParallelize]
    public void EveryCleanupGroupHasEnglishNameScopeAndWarningCopy()
    {
        var language = UiText.Instance.Language;
        try
        {
            UiText.SetLanguage("en"); using var model = new MaintenanceViewModel();
            Assert.IsTrue(model.CleanupGroups.Any(group => group.Kind == CleanupKind.BrowserCache));
            Assert.IsTrue(model.CleanupGroups.Any(group => group.Kind == CleanupKind.CrashDumps));
            Assert.IsTrue(model.CleanupGroups.All(group => !group.Selected), "New sources must never start selected.");
            foreach (var group in model.CleanupGroups)
            {
                foreach (var copy in new[] { group.Name, group.Description, group.Warning })
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(copy));
                    Assert.AreNotEqual(copy, UiText.Translate(copy), $"Missing English cleanup copy for {group.Kind}: {copy}");
                }
            }
        }
        finally { UiText.SetLanguage(language); }
    }
}

using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class CleanupWorkflowTests
{
    [TestMethod]
    public async Task OwnedTempOnlyRemovesReviewedEmptyDescendantsAndProtectsTheRoot()
    {
        var root = SafeCleanerTests.CreateFixture();
        var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            var nested = Directory.CreateDirectory(Path.Combine(root, "outer", "inner"));
            var kept = Directory.CreateDirectory(Path.Combine(root, "kept"));
            var replacement = Directory.CreateDirectory(Path.Combine(root, "replacement"));
            using var model = new MaintenanceViewModel();
            var group = model.CleanupGroups.Single(g => g.Kind == CleanupKind.UserTemp);
            group.ScanCursors.Add(new(SafeCleaner.ManualTempGroup, root, true));
            await model.ScanCleanupAsync(true);
            Assert.IsTrue(group.Ready);
            Assert.HasCount(4, group.TempFolders);
            var preview = SafeCleaner.PreviewCore(group.TempFolders, false, _ => root, true);
            Assert.HasCount(4, preview.Targets);
            File.WriteAllText(Path.Combine(kept.FullName, "new.dat"), "keep");
            Directory.Move(replacement.FullName, Path.Combine(root, "moved"));
            Directory.CreateDirectory(replacement.FullName);
            using var log = new SafeCleaner.TempLog(ledger);
            var result = SafeCleaner.ExecuteCore(preview, ledger, _ => root, CancellationToken.None, tempLog: log);
            Assert.AreEqual(2, result.Deleted, result.Details);
            Assert.AreEqual(2, result.Skipped);
            Assert.AreEqual(0L, result.LogicalBytes);
            Assert.IsTrue(Directory.Exists(root) && Directory.Exists(replacement.FullName));
            Assert.IsTrue(File.Exists(Path.Combine(kept.FullName, "new.dat")));
            Assert.IsFalse(Directory.Exists(nested.FullName) || Directory.Exists(Path.Combine(root, "outer")));
            foreach (var invalid in new[] { "", ".", "..", @"..\escape", root })
            {
                var row = new MaintenanceFile(SafeCleaner.ManualTempGroup, invalid, 0, DateTimeOffset.UtcNow) { TempFolder = true };
                Assert.IsEmpty(SafeCleaner.PreviewCore([row], false, _ => root, true).Targets);
            }
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
    }

    [TestMethod]
    public async Task OwnedTempSweepReviewsEveryPageAndSkipsLockedOrChangedTargets()
    {
        const int count = 681;
        var root = SafeCleanerTests.CreateFixture();
        var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            // Force the directory limit well before the candidate limit.
            var paths = Enumerable.Range(0, count).Select(i =>
            {
                var folder = Directory.CreateDirectory(Path.Combine(root, $"dir{i % 280}"));
                var path = Path.Combine(folder.FullName, $"owned-{i}.data");
                File.WriteAllBytes(path, [42]);
                return path;
            }).ToArray();
            using var model = new MaintenanceViewModel();
            var group = model.CleanupGroups.Single(g => g.Kind == CleanupKind.UserTemp);
            group.ScanCursors.Add(new(SafeCleaner.ManualTempGroup, root, true));
            await model.ScanCleanupAsync(true);
            Assert.IsFalse(group.HasMore);
            Assert.HasCount(count, group.Candidates);
            Assert.AreEqual((long)count, group.Bytes);
            Assert.AreEqual((long)count, group.ObservedBytes);
            Assert.HasCount(280, group.TempFolders);
            var plans = group.Candidates.Concat(group.TempFolders).Chunk(SafeCleaner.MaximumSelected).Select(batch =>
                SafeCleaner.PreviewCore(batch, false, _ => root, true)).ToArray();
            Assert.AreEqual(count, plans.Sum(p => p.Targets.Count(t => !t.Facts.Directory)));
            Assert.AreEqual(280, plans.Sum(p => p.Targets.Count(t => t.Facts.Directory)));
            var preview = new CleanupPreview(1, DateTimeOffset.UtcNow, plans, null, [], "")
            { FileGroups = plans.ToDictionary(p => p.Id, _ => CleanupKind.UserTemp) };
            var approved = new CleanupReviewDraft(preview).Approve();
            File.AppendAllText(paths[1], "changed");
            File.WriteAllText(Path.Combine(root, "created-after-review.dat"), "keep");
            var removed = 0; var skipped = 0;
            using (var locked = File.Open(paths[0], FileMode.Open, FileAccess.Read, FileShare.None))
            using (var log = new SafeCleaner.TempLog(ledger))
            {
                foreach (var plan in approved.Files)
                {
                    var result = SafeCleaner.ExecuteCore(plan, ledger, _ => root, CancellationToken.None, tempLog: log);
                    Assert.IsTrue(result.JournalVerified);
                    Assert.AreEqual(0, result.Failed);
                    removed += result.Deleted; skipped += result.Skipped;
                }
            }
            Assert.AreEqual(4, skipped); // locked + changed files, and their two non-empty parents
            Assert.AreEqual(count - 2 + 278, removed);
            Assert.HasCount(2, Directory.GetDirectories(root));
            Assert.IsTrue(File.Exists(paths[0]) && File.Exists(paths[1]));
            Assert.IsTrue(File.Exists(Path.Combine(root, "created-after-review.dat")));
            Assert.AreEqual((plans.Length + 15) / 16, Directory.GetFiles(ledger, "*.nxmaint").Length);
            var entries = MaintenanceJournal.ReadRecords(ledger, "Dọn tệp thủ công đã chọn");
            Assert.AreEqual(plans.Length, entries.Count(r => r.State == "FileIntent"));
            Assert.AreEqual(plans.Length, entries.Count(r => r.State is "Completed" or "Partial"));
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
    }

    [TestMethod]
    public void ChangingTheChosenScopeClearsAnEarlierNoTargetsMessageWithoutClaimingDeletion()
    {
        using var model = new MaintenanceViewModel();
        model.CleanupNoTargets(); StringAssert.Contains(model.CleanupFooter, "Không có tệp");
        var row = model.CleanupGroups.Single(group => group.Kind == CleanupKind.Shader);
        row.Ready = true; row.Bytes = 4096; row.Selected = true;
        Assert.AreEqual(model.CleanupSelectionSummary, model.CleanupFooter);
        Assert.IsFalse(model.CleanupFooter.Contains("Không có tệp", StringComparison.Ordinal));
        Assert.AreEqual("Chưa có tác động trước khi bạn xem trước và xác nhận.", model.CleanupFeedback);
        Assert.IsFalse(model.HasCleanupResult);
    }
    internal static CleanupPreview SuppliedPreview(int files = 83)
    {
        var plans = Enumerable.Range(0, files).Chunk(40).Select(batch => new CleanerPlan(batch.Select(index =>
            new CleanerTarget(SafeCleaner.ManualTempGroup, $"supplied-{index:D3}.data", "supplied-root",
                new CleanerFileAccess.Facts(1, (ulong)index + 1, 0, index + 1, 4096, 100, 101, 0x20, 1, false, false))).ToArray(), [], false, manualTemp: true)).ToArray();
        return new(1, DateTimeOffset.UtcNow, plans, null, [], "supplied preview")
        { FileGroups = plans.ToDictionary(plan => plan.Id, _ => CleanupKind.UserTemp) };
    }

    [TestMethod]
    public async Task ExpiredScanShowsTheNextActionInTheVisibleFooter()
    {
        using var model = new MaintenanceViewModel(); var group = model.CleanupGroups[0];
        group.Ready = true; group.At = DateTimeOffset.UtcNow.AddMinutes(-6); group.Selected = true;
        Assert.IsNull(await model.PreviewCleanupAsync());
        StringAssert.Contains(model.CleanupFooter, "hết hạn"); StringAssert.Contains(model.CleanupFooter, "Quét lại");
        Assert.AreEqual("Cần quét lại", model.CleanupCaption); Assert.IsTrue(model.CanScan);
    }

    [TestMethod]
    public async Task ContinuingReadsOnlyTheRemainingOwnedSourceAndPreservesEarlierResults()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 300; index++)
            { var directory = Directory.CreateDirectory(Path.Combine(root, "dir-" + index)); File.WriteAllBytes(Path.Combine(directory.FullName, "owned.data"), [71]); }
            using var model = new MaintenanceViewModel();
            var group = model.CleanupGroups.Single(row => row.Kind == CleanupKind.UserTemp);
            group.ScanCursors.Add(new(SafeCleaner.ManualTempGroup, root, true));
            // The UI now drains multiple cursor pages per Temp review. Start from an
            // interrupted page boundary to exercise explicit continuation as well.
            var first = group.ScanCursors.Single().ReadNext(CancellationToken.None, maximumDirectories: 128);
            model.ApplyCleanupPart(group, first);
            Assert.IsTrue(group.HasMore && model.CanContinueCleanup);
            var names = group.Candidates.Select(row => row.Name).ToHashSet(StringComparer.Ordinal);
            Assert.IsTrue(names.Count is > 0 and < 300);
            Assert.AreEqual(group.Candidates.Length, names.Count);
            StringAssert.StartsWith(group.Size, "≥ ");
            var parts = 1;
            while (model.CanContinueCleanup)
            {
                await model.ScanCleanupAsync(true); parts++;
                foreach (var row in group.Candidates) { Assert.IsTrue(names.Add(row.Name), "Continuation repeated an earlier candidate."); }
                Assert.IsTrue(parts < 10); Assert.IsFalse(model.CleanupCaption.Contains("kết thúc", StringComparison.Ordinal));
            }
            Assert.IsTrue(parts > 1); Assert.AreEqual(300, names.Count);
            Assert.AreEqual(300L, group.ObservedBytes);
            Assert.AreEqual(MaintenanceInspection.Size(300), group.Size);
            Assert.AreEqual(300, Directory.GetFiles(root, "owned.data", SearchOption.AllDirectories).Length);
            Assert.IsTrue(model.CleanupGroups.Where(row => row.Kind != group.Kind).All(row => row.At == default), "Continuation must not query Recycle Bin or other real sources.");
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public async Task ShaderInventoryCanApproveMoreThanOneJournalWithoutRepeatingTheWholeWorkflow()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 83; index++)
            {
                var path = Path.Combine(root, $"{index:x16}.bin"); File.WriteAllBytes(path, [71]);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2));
            }
            using var model = new MaintenanceViewModel();
            var group = model.CleanupGroups.Single(row => row.Kind == CleanupKind.Shader);
            group.ScanCursors.Add(new("NVIDIA DXCache", root, manual: false));
            // Continuation uses only this supplied owned cursor; it must never
            // discover vendor folders or query unrelated real cleanup sources.
            await model.ScanCleanupAsync(true);
            Assert.AreEqual(1L, group.CurrentPart); Assert.HasCount(83, group.Candidates); Assert.IsFalse(group.HasMore);
            Assert.IsTrue(model.CleanupGroups.Where(row => row.Kind != group.Kind).All(row => row.At == default));
            var plans = group.Candidates.Chunk(SafeCleaner.MaximumSelected).Select(batch => SafeCleaner.PreviewCore(batch, true, _ => root)).ToArray();
            Assert.HasCount(3, plans); Assert.IsTrue(plans.All(plan => plan.Shader && plan.Targets.Count <= SafeCleaner.MaximumSelected));
            Assert.AreEqual(83, plans.Sum(plan => plan.Targets.Count));
            var deleted = 0;
            foreach (var plan in plans)
            {
                var result = SafeCleaner.ExecuteCore(plan, Path.Combine(root, "Nexalyt-owned-ledger"), _ => root, CancellationToken.None);
                Assert.IsTrue(result.JournalVerified); Assert.AreEqual(0, result.Failed); deleted += result.Deleted;
            }
            Assert.AreEqual(83, deleted); Assert.IsEmpty(Directory.GetFiles(root, "*.bin"));
            Assert.HasCount(3, MaintenanceJournal.Read(Path.Combine(root, "Nexalyt-owned-ledger")));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void QueueAdmissionPreservesTheFiveMinuteAndSingleUseGuardsWithSuppliedTimes()
    {
        var at = new DateTimeOffset(2026, 12, 5, 1, 0, 0, TimeSpan.Zero);
        Assert.AreEqual(CleanupQueueAdmission.Ready, MaintenanceViewModel.QueueAdmission(at, 0, at));
        Assert.AreEqual(CleanupQueueAdmission.Ready, MaintenanceViewModel.QueueAdmission(at, 0, at.AddMinutes(5)));
        Assert.AreEqual(CleanupQueueAdmission.Expired, MaintenanceViewModel.QueueAdmission(at, 0, at.AddMinutes(5).AddTicks(1)));
        Assert.AreEqual(CleanupQueueAdmission.Expired, MaintenanceViewModel.QueueAdmission(at, 0, at.AddTicks(-1)));
        Assert.AreEqual(CleanupQueueAdmission.AlreadyUsed, MaintenanceViewModel.QueueAdmission(at, 1, at));
        Assert.AreEqual(CleanupQueueAdmission.AlreadyUsed, MaintenanceViewModel.QueueAdmission(at, 1, at.AddMinutes(6)));
    }

    [TestMethod]
    public void DeadlineAfterAnEarlierBatchKeepsUnstartedApprovedWorkPendingAndRequiresAFreshScan()
    {
        var at = new DateTimeOffset(2026, 12, 5, 1, 0, 0, TimeSpan.Zero);
        var report = new CleanupRunReport([
            new(CleanupKind.Shader, "NVIDIA Shader Cache", 40),
            new(CleanupKind.Shader, "NVIDIA Shader Cache", 40, 2),
            new(CleanupKind.Shader, "NVIDIA Shader Cache", 3)
        ]);
        Assert.AreEqual(CleanupQueueAdmission.Ready, MaintenanceViewModel.QueueAdmission(at, 0, at.AddMinutes(4)));
        report.Start(0); report.FileFinished(0, new(40, 0, 0, 40, 163840, null, true, "Completed", "owned first-batch receipt"));
        var next = MaintenanceViewModel.QueueAdmission(at, 0, at.AddMinutes(6));
        report.AdmissionStopped(1, next); report.Interrupted("must not turn an unstarted batch into uncertain effects");
        Assert.IsTrue(report.NeedsFreshScan); Assert.IsTrue(report.HasPending);
        Assert.AreEqual(new CleanupPartEffects(40, 40, 0, 0, 45), report.Effects(CleanupKind.Shader));
        StringAssert.Contains(report.Summary, "hết hạn"); StringAssert.Contains(report.Summary, "Quét lại toàn bộ");
        StringAssert.Contains(report.Summary, "lỗi/chưa xác minh 0");
        StringAssert.Contains(report.Details, "2 lô chưa thực hiện (43 tệp trong xem trước)");
        StringAssert.Contains(report.Details, "owned first-batch receipt");
        Assert.IsFalse(report.Details.Contains("Nhật ký/tác động chưa xác minh", StringComparison.Ordinal));
        Assert.IsFalse(report.Details.Contains("must not turn", StringComparison.Ordinal));
    }

    [TestMethod]
    public void RejectionImmediatelyBeforeExecutionDoesNotClaimUnknownEffectsOrADeletionJournal()
    {
        foreach (var reason in new[] { CleanupQueueAdmission.Expired, CleanupQueueAdmission.AlreadyUsed, CleanupQueueAdmission.InvalidPlan })
        {
            var report = new CleanupRunReport([new(CleanupKind.UserTemp, "Temp tài khoản", 2, 1)]);
            report.Start(0); report.AdmissionStopped(0, reason);
            Assert.AreEqual(new CleanupPartEffects(0, 0, 0, 0, 3), report.Effects(CleanupKind.UserTemp));
            StringAssert.Contains(report.Brief, "Chưa hoàn tất"); StringAssert.Contains(report.Summary, "Quét lại toàn bộ");
            StringAssert.Contains(report.Details, "Chưa có tác động được yêu cầu");
            Assert.IsFalse(report.Details.Contains("Nhật ký các lô đã thực hiện được xác nhận", StringComparison.Ordinal));
            Assert.IsFalse(report.Details.Contains("Nhật ký/tác động chưa xác minh", StringComparison.Ordinal));
        }
    }

    [TestMethod]
    public void RetainedOnlyBatchesCannotExpireAStillCurrentDeletionReview()
    {
        var live = SuppliedPreview(1);
        var empty = new CleanerPlan([], ["supplied-retained.data: giữ lại"], false, manualTemp: true);
        var timestamp = typeof(CleanerPlan).GetProperty(nameof(CleanerPlan.At), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        timestamp.SetValue(empty, DateTimeOffset.UtcNow.AddMinutes(-6));
        var preview = live with { Files = [empty, .. live.Files], FileGroups = new Dictionary<Guid, CleanupKind>(live.FileGroups) { [empty.Id] = CleanupKind.UserTemp } };
        Assert.IsTrue(preview.HasCurrentAuthority(DateTimeOffset.UtcNow));
        var approved = new CleanupReviewDraft(preview).Approve();
        Assert.AreEqual(1, approved.Files.Sum(plan => plan.Targets.Count));
        Assert.AreSame(empty, approved.Files[0]);
        var expiredOverall = preview with { At = DateTimeOffset.UtcNow.AddMinutes(-6) };
        Assert.IsFalse(expiredOverall.HasCurrentAuthority(DateTimeOffset.UtcNow));
        timestamp.SetValue(live.Files[0], DateTimeOffset.UtcNow.AddMinutes(-6));
        Assert.IsFalse(preview.HasCurrentAuthority(DateTimeOffset.UtcNow));
        Assert.ThrowsExactly<IOException>(() => new CleanupReviewDraft(preview).Approve());
        Assert.AreEqual(0, live.Files[0].Used);
    }

    [TestMethod]
    public void FileReviewExcludesExactTargetsAcrossBatchesAndPreservesOriginalAge()
    {
        var source = SuppliedPreview(); var draft = new CleanupReviewDraft(source);
        foreach (var row in draft.Rows.Where(row => row.Plan == 1 || row.Name == "supplied-000.data")) { row.Selected = false; }
        var approved = draft.Approve();
        Assert.AreEqual(source.At, approved.At); Assert.AreEqual(source.Generation, approved.Generation);
        Assert.AreEqual(42, approved.Files.Sum(plan => plan.Targets.Count));
        Assert.IsFalse(approved.Files.SelectMany(plan => plan.Targets).Any(target => target.Name == "supplied-000.data" || int.Parse(target.Name.AsSpan(9, 3), System.Globalization.CultureInfo.InvariantCulture) is >= 40 and < 80));
        Assert.HasCount(1, approved.Withheld); Assert.HasCount(40, approved.Withheld[0].Names);
        Assert.AreEqual(source.Files[0].At, approved.Files[0].At);
        draft.Rows[0].Selected = true; Assert.AreEqual(42, approved.Files.Sum(plan => plan.Targets.Count));
        Assert.ThrowsExactly<IOException>(() => draft.Approve());
        StringAssert.Contains(CleanupText.Preview(approved, false), "supplied-001.data");
        StringAssert.Contains(CleanupText.Preview(approved, false), "supplied-000.data: giữ lại theo lựa chọn");
        Assert.IsFalse(CleanupText.Preview(approved, false).Contains("• " + SafeCleaner.ManualTempGroup + " · supplied-000.data", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ContinuationReachesRemainingOwnedFilesAfterEarlierPartsAreActuallyRemoved()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 31; index++) { File.WriteAllBytes(Path.Combine(root, $"owned-resume-{index:D2}.data"), [71]); }
            using var cursor = new MaintenanceScanCursor(SafeCleaner.ManualTempGroup, root, true);
            var deleted = 0; var seen = new HashSet<string>(StringComparer.Ordinal); var turns = 0;
            while (cursor.HasMore)
            {
                var part = cursor.ReadNext(CancellationToken.None, maximumCandidates: 10);
                foreach (var file in part.Files) { Assert.IsTrue(seen.Add(file.Name), "A previously handled file reappeared."); }
                if (part.Files.Count > 0)
                {
                    var plan = SafeCleaner.PreviewCore(part.Files, false, _ => root, true);
                    var result = SafeCleaner.ExecuteCore(plan, Path.Combine(root, "Nexalyt-owned-ledger"), _ => root, CancellationToken.None);
                    Assert.IsTrue(result.JournalVerified); Assert.AreEqual(0, result.Failed); deleted += result.Deleted;
                }
                Assert.IsTrue(++turns < 20);
            }
            Assert.AreEqual(31, seen.Count); Assert.AreEqual(31, deleted);
            Assert.IsEmpty(Directory.GetFiles(root, "owned-resume-*.data"));
            Assert.HasCount(4, MaintenanceJournal.Read(Path.Combine(root, "Nexalyt-owned-ledger")));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void DeliveryCapabilityDoesNotClaimVerifiedCacheCandidatesOrBytes()
    {
        using var model = new MaintenanceViewModel(); var row = model.CleanupGroups.Single(group => group.Kind == CleanupKind.Delivery);
        var analysis = WindowsRepair.Interpret(WindowsRepairTask.AnalyzeDelivery, 0, "NEXALYT:DELIVERY_READY");
        MaintenanceViewModel.ApplyCleanupAnalysis(row, analysis);
        Assert.IsTrue(row.Ready); Assert.IsNull(row.Bytes); StringAssert.Contains(row.State, "Hỗ trợ tác vụ");
        Assert.IsFalse(row.State.Contains("Đủ điều kiện", StringComparison.Ordinal));
        MaintenanceViewModel.ApplyCleanupAnalysis(row, analysis with { Restart = true }); Assert.IsFalse(row.Ready);
    }

    [TestMethod]
    public void EmptyFileReviewCannotAuthorizeDeletionAndCopyNeverRewritesNames()
    {
        var draft = new CleanupReviewDraft(SuppliedPreview(2)); foreach (var row in draft.Rows) { row.Selected = false; }
        Assert.IsFalse(draft.CanApprove); Assert.ThrowsExactly<IOException>(() => draft.Approve());
        var source = SuppliedPreview(2); var raw = CleanupText.Preview(source, false);
        try
        {
            UiText.SetLanguage("en"); var display = CleanupText.Preview(source, true);
            StringAssert.Contains(display, "supplied-000.data"); Assert.AreEqual(raw, CleanupText.Preview(source, false));
            Assert.IsFalse(display.Contains("Xóa vĩnh viễn", StringComparison.Ordinal));
        }
        finally { UiText.SetLanguage("vi"); }
    }

    [TestMethod]
    public void FinalConsentNamesTheExactSystemTaskAndRejectsOtherActions()
    {
        var preview = SuppliedPreview(0) with { SystemTasks = [WindowsRepairTask.CleanDelivery] };
        var copy = CleanupText.Preview(preview, false);
        StringAssert.Contains(copy, "Cache phân phối cập nhật: chỉ cache không ghim.");
        Assert.IsFalse(copy.Contains("StartComponentCleanup", StringComparison.Ordinal));
        Assert.ThrowsExactly<IOException>(() => CleanupText.Preview(preview with { SystemTasks = [WindowsRepairTask.RestoreHealth] }, false));
    }
}

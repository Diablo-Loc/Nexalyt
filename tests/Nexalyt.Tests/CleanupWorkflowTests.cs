using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class CleanupWorkflowTests
{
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
            var names = new HashSet<string>(StringComparer.Ordinal); var parts = 0;
            while (model.CanContinueCleanup)
            {
                await model.ScanCleanupAsync(true); parts++;
                foreach (var row in group.Candidates) { Assert.IsTrue(names.Add(row.Name), "Continuation repeated an earlier candidate."); }
                Assert.IsTrue(parts < 10); Assert.IsFalse(model.CleanupCaption.Contains("kết thúc", StringComparison.Ordinal));
            }
            Assert.IsTrue(parts > 1); Assert.AreEqual(300, names.Count);
            Assert.AreEqual(300, Directory.GetFiles(root, "owned.data", SearchOption.AllDirectories).Length);
            Assert.IsTrue(model.CleanupGroups.Where(row => row.Kind != group.Kind).All(row => row.At == default), "Continuation must not query Recycle Bin or other real sources.");
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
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

using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MaintenanceCoverageIntegrationTests
{
    [TestMethod]
    public void AnAllRetainedPreviewDoesNotDescribeADeletionRequest()
    {
        var plan = new CleanerPlan([], ["owned.data: giữ lại"], false, manualTemp: true);
        var preview = new CleanupPreview(1, DateTimeOffset.UtcNow, [plan], null, [], "")
        { FileGroups = new Dictionary<Guid, CleanupKind> { [plan.Id] = CleanupKind.UserTemp } };
        var text = CleanupText.Preview(preview, false);
        StringAssert.Contains(text, "Không có tệp được yêu cầu xóa");
        Assert.IsFalse(text.Contains("Xóa vĩnh viễn", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("Dọn thủ công:", StringComparison.Ordinal));
    }
    [TestMethod]
    public void FinalConsentShowsTheCapturedSourceLocationWithoutTranslatingThePath()
    {
        var preview = CleanupWorkflowTests.SuppliedPreview(1) with
        { Locations = new Dictionary<string, string> { [CleanupSources.ConfiguredTemp] = @"D:\Supplied data\Temp" } };
        StringAssert.Contains(CleanupText.Preview(preview, false), "Vị trí đã xem trước:");
        StringAssert.Contains(CleanupText.Preview(preview, true), @"D:\Supplied data\Temp");
        var draft = new CleanupReviewDraft(preview); var approved = draft.Approve();
        Assert.AreSame(preview.Locations, approved.Locations);
    }
    [TestMethod]
    public void ScanningFilesDoesNotHideAWindowsFailureOrAnInterruptedBatchInTheResultFooter()
    {
        using var model = new MaintenanceViewModel();
        var row = model.CleanupGroups.Single(group => group.Kind == CleanupKind.UserTemp);
        model.ApplyCleanupPart(row, new(new(row.Name, 1, 10, 1, 10, 0, false, ""),
            [new(SafeCleaner.ManualTempGroup, "owned.tmp", 10, DateTimeOffset.UtcNow)]));
        var system = new CleanupRunReport([new(CleanupKind.Components, "Windows Update · thành phần cũ")]);
        system.ExternalFinished(0, "Failed", "supplied failure"); model.RecordCleanupResult(system);
        Assert.AreEqual(system.DisplayBrief, model.CleanupFooter);
        StringAssert.Contains(system.Brief, "Xem kết quả");
        var blocked = new CleanupRunReport([new(CleanupKind.BrowserCache, "Cache Chrome và Edge", 1), new(CleanupKind.BrowserCache, "Cache Chrome và Edge", 1)]);
        blocked.FileFinished(0, new(0, 1, 0, 0, 0, null, true, "Blocked", "supplied browser busy"));
        model.RecordCleanupResult(blocked);
        Assert.AreEqual(blocked.DisplayBrief, model.CleanupFooter);
        StringAssert.Contains(blocked.Brief, "Chưa hoàn tất");
        Assert.AreEqual(0L, model.CleanupTotals.Deleted);
    }
    [TestMethod]
    public void NextPartKeepsConfirmedEffectsAndUnrequestedCandidatesWithoutDoubleCounting()
    {
        using var model = new MaintenanceViewModel();
        var row = model.CleanupGroups.Single(group => group.Kind == CleanupKind.UserTemp);
        var at = DateTimeOffset.UtcNow;
        MaintenanceScanPart Part(int files) => new(new(row.Name, files, files * 10, 0, 0, 0, false, ""),
            Enumerable.Range(0, files).Select(index => new MaintenanceFile(SafeCleaner.ManualTempGroup, $"{index}.tmp", 10, at)).ToArray());
        model.ApplyCleanupPart(row, Part(4));
        Assert.AreEqual("Còn ứng viên chưa yêu cầu xử lý", model.CleanupCoverageBrief);
        var report = new CleanupRunReport([new(row.Kind, row.Name, 2, 1)]);
        report.FileFinished(0, new(1, 2, 0, 10, 10, null, true, "Partial", "owned synthetic report"));
        model.CompleteCleanupCoverage(report, [row.Kind, row.Kind]);
        Assert.AreEqual(1L, model.CleanupTotals.Deleted);
        Assert.AreEqual(2L, model.CleanupTotals.Retained);
        Assert.AreEqual(1L, model.CleanupTotals.CandidateNotRequested);
        Assert.IsFalse(row.Ready); Assert.IsEmpty(row.Candidates);
        StringAssert.StartsWith(row.Size, "Đã xóa ");
        model.ApplyCleanupPart(row, Part(2));
        var next = new CleanupRunReport([new(row.Kind, row.Name, 2)]);
        next.FileFinished(0, new(2, 0, 0, 20, 20, null, true, "Completed", "owned second report"));
        model.CompleteCleanupCoverage(next, [row.Kind]);
        Assert.AreEqual(6L, model.CleanupTotals.CursorObservedFiles);
        Assert.AreEqual(3L, model.CleanupTotals.Deleted);
        Assert.AreEqual(30L, model.CleanupTotals.DeletedBytes);
        Assert.AreEqual(1L, model.CleanupTotals.CandidateNotRequested);
        Assert.AreEqual("Còn ứng viên chưa yêu cầu xử lý", model.CleanupCoverageBrief);
    }

    [TestMethod]
    public void UnreadSourcesAndPendingApprovedWorkCannotBeReportedAsClean()
    {
        using var model = new MaintenanceViewModel();
        var row = model.CleanupGroups.Single(group => group.Kind == CleanupKind.BrowserCache);
        row.SourceIssues.Add("owned unavailable source");
        model.ApplyCleanupPart(row, new(new(row.Name, 1, 10, 1, 10, 0, true, ""),
            [new("BrowserCache|Chrome|Default|Http", "index", 10, DateTimeOffset.UtcNow.AddDays(-8))]));
        var report = new CleanupRunReport([new(row.Kind, row.Name, 1)]);
        model.CompleteCleanupCoverage(report, [row.Kind]);
        Assert.AreEqual(1L, model.CleanupTotals.ApprovedNotRun);
        Assert.IsTrue(model.CleanupTotals.HasScanGaps);
        Assert.AreEqual("Có nguồn chưa đọc đủ", model.CleanupCoverageBrief);
        StringAssert.Contains(model.CleanupCoverageDetails(false), "không phải số tệp rác còn lại");
        StringAssert.Contains(model.CleanupCoverageDetails(false), "owned unavailable source");
    }

    [TestMethod]
    public void ContinuingAnUnprocessedPartKeepsItsCandidatesExplicitlyUnrequested()
    {
        using var model = new MaintenanceViewModel();
        var row = model.CleanupGroups.Single(group => group.Kind == CleanupKind.CrashDumps);
        model.ApplyCleanupPart(row, new(new(row.Name, 1, 3, 1, 3, 0, false, ""),
            [new(CleanupSources.CrashDumps, "owned.dmp", 3, DateTimeOffset.UtcNow.AddDays(-31))]));
        model.ApplyCleanupPart(row, new(new(row.Name, 0, 0, 0, 0, 0, false, ""), []));
        Assert.AreEqual(1L, model.CleanupTotals.Candidates);
        Assert.AreEqual(1L, model.CleanupTotals.CandidateNotRequested);
        Assert.AreEqual(0L, model.CleanupTotals.Deleted);
        Assert.AreEqual("Còn ứng viên chưa yêu cầu xử lý", model.CleanupCoverageBrief);
    }

    [TestMethod]
    public void ExpiredCurrentPartRequiresFreshScanEvenWhenItsCursorHasUnreadEntries()
    {
        using var model = new MaintenanceViewModel();
        var row = model.CleanupGroups.Single(group => group.Kind == CleanupKind.UserTemp);
        // A not-yet-read cursor needs no filesystem access; HasMore is its held
        // traversal state, independent of the supplied current-part counters.
        row.ScanCursors.Add(new(SafeCleaner.ManualTempGroup, @"Q:\SuppliedFixture\Temp", true));
        Assert.IsTrue(row.HasMore);
        model.ApplyCleanupPart(row, new(new(row.Name, 3, 30, 3, 30, 0, true, ""),
            Enumerable.Range(0, 3).Select(index => new MaintenanceFile(SafeCleaner.ManualTempGroup, $"{index}.tmp", 10, DateTimeOffset.UtcNow)).ToArray()));
        var report = new CleanupRunReport([new(row.Kind, row.Name, 2, 1)]);
        report.Start(0);
        report.AdmissionStopped(0, CleanupQueueAdmission.Expired);
        model.CompleteCleanupCoverage(report, [row.Kind]);
        Assert.AreEqual("Cần quét lại", row.State);
        Assert.IsTrue(row.HasMore);
        Assert.AreEqual(3L, model.CleanupTotals.ApprovedNotRun);
        Assert.AreEqual(0L, model.CleanupTotals.Failed);
        Assert.AreEqual(0L, model.CleanupTotals.Deleted);
        StringAssert.Contains(row.Details, "Ứng viên còn cần xem lại: 3");
        StringAssert.Contains(row.Details, "Quét lại toàn bộ");
        StringAssert.Contains(row.Details, "Quét tiếp chỉ đọc phần chưa quét");
        Assert.IsFalse(row.Ready);
        Assert.IsEmpty(row.Candidates);
    }
}

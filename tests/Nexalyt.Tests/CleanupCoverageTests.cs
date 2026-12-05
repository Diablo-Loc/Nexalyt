using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class CleanupCoverageTests
{
    [TestMethod]
    public void SuccessivePartsAccumulateEffectsWithoutTreatingUnreadWorkAsKnownFiles()
    {
        var coverage = new CleanupCoverage();
        coverage.StartPart(CleanupKind.UserTemp, 1, 7, 700, 5, 2, true, false);
        coverage.CompletePart(CleanupKind.UserTemp, 1, 2, 200, 1, 1, 1);
        coverage.StartPart(CleanupKind.UserTemp, 2, 4, 400, 3, 1, false, false);
        coverage.CompletePart(CleanupKind.UserTemp, 2, 1, 100, 1, 0, 0);
        Assert.AreEqual(new CleanupCoverageTotals(11, 1100, 8, 1, 3, 300, 2, 1, 1, 3, 0, false), coverage.Totals);
    }

    [TestMethod]
    public void AdvancingWithoutCleanupKeepsUnrequestedCandidatesDistinctFromRetainedOrDeletedFiles()
    {
        var coverage = new CleanupCoverage();
        coverage.StartPart(CleanupKind.UserTemp, 1, 9, 900, 7, 4, true, false);
        coverage.StartPart(CleanupKind.UserTemp, 2, 2, 200, 2, 0, false, false);
        Assert.AreEqual(7L, coverage.Totals.CandidateNotRequested);
        Assert.AreEqual(0L, coverage.Totals.Retained); Assert.AreEqual(0L, coverage.Totals.Deleted);
        coverage.CompletePart(CleanupKind.UserTemp, 2, 0, 0, 1, 0, 0);
        Assert.AreEqual(8L, coverage.Totals.CandidateNotRequested);
        Assert.AreEqual(1L, coverage.Totals.Retained);
    }

    [TestMethod]
    public void DuplicateAndOutOfOrderPartsNeverDoubleCountOrReplaceCurrentCoverage()
    {
        var coverage = new CleanupCoverage(); coverage.StartPart(CleanupKind.UserTemp, 2, 5, 50, 4, 0, true, false);
        var started = coverage.Totals;
        Assert.ThrowsExactly<InvalidOperationException>(() => coverage.StartPart(CleanupKind.UserTemp, 2, 5, 50, 4, 0, true, false));
        Assert.ThrowsExactly<InvalidOperationException>(() => coverage.StartPart(CleanupKind.UserTemp, 1, 5, 50, 4, 0, true, false));
        Assert.ThrowsExactly<InvalidOperationException>(() => coverage.CompletePart(CleanupKind.UserTemp, 1, 1, 10, 0, 0, 0));
        Assert.AreEqual(started, coverage.Totals);
        coverage.CompletePart(CleanupKind.UserTemp, 2, 1, 10, 1, 1, 1); var completed = coverage.Totals;
        Assert.ThrowsExactly<InvalidOperationException>(() => coverage.CompletePart(CleanupKind.UserTemp, 2, 1, 10, 1, 1, 1));
        Assert.AreEqual(completed, coverage.Totals);
    }

    [TestMethod]
    public void InvalidCountsUnknownGroupsAndUnmatchedCompletionLeaveStateUnchanged()
    {
        var coverage = new CleanupCoverage(); var empty = coverage.Totals;
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => coverage.StartPart((CleanupKind)999, 1, 1, 1, 1, 0, false, false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => coverage.StartPart(CleanupKind.UserTemp, 0, 1, 1, 1, 0, false, false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => coverage.StartPart(CleanupKind.UserTemp, 1, 0, 1, 1, 0, false, false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => coverage.StartPart(CleanupKind.UserTemp, 1, 1, -1, 1, 0, false, false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => coverage.ResetKind((CleanupKind)(-1)));
        Assert.ThrowsExactly<InvalidOperationException>(() => coverage.CompletePart(CleanupKind.UserTemp, 1, 0, 0, 0, 0, 0));
        Assert.AreEqual(empty, coverage.Totals);
        coverage.StartPart(CleanupKind.UserTemp, 1, 2, 20, 2, 0, false, false); var current = coverage.Totals;
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => coverage.CompletePart(CleanupKind.UserTemp, 1, 1, 10, 2, 0, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => coverage.CompletePart(CleanupKind.UserTemp, 1, 0, 1, 0, 0, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => coverage.CompletePart(CleanupKind.UserTemp, 1, 1, 21, 0, 0, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => coverage.CompletePart(CleanupKind.UserTemp, 1, 0, 0, -1, 0, 0));
        Assert.AreEqual(current, coverage.Totals);
        coverage.CompletePart(CleanupKind.UserTemp, 1, 1, 10, 0, 0, 0);
        Assert.AreEqual(1L, coverage.Totals.CandidateNotRequested);
    }

    [TestMethod]
    public void OverflowDoesNotAdvanceOrdinalsOrPartiallyApplyAnyCounters()
    {
        var coverage = new CleanupCoverage(); coverage.StartPart(CleanupKind.UserTemp, 1, long.MaxValue, long.MaxValue, long.MaxValue, 0, true, false);
        var current = coverage.Totals;
        Assert.ThrowsExactly<OverflowException>(() => coverage.StartPart(CleanupKind.SystemTemp, 1, 1, 0, 0, 0, false, false));
        Assert.ThrowsExactly<OverflowException>(() => coverage.StartPart(CleanupKind.UserTemp, 2, 1, 0, 0, 0, false, false));
        Assert.ThrowsExactly<OverflowException>(() => coverage.CompletePart(CleanupKind.UserTemp, 1, long.MaxValue, long.MaxValue, 1, 0, 0));
        Assert.AreEqual(current, coverage.Totals);
        coverage.CompletePart(CleanupKind.UserTemp, 1, long.MaxValue, long.MaxValue, 0, 0, 0);
        Assert.AreEqual(long.MaxValue, coverage.Totals.Deleted);
        coverage.ResetKind(CleanupKind.UserTemp);
        coverage.StartPart(CleanupKind.SystemTemp, 1, 1, 1, 1, 0, false, false);
        Assert.AreEqual(1L, coverage.Totals.Candidates);
    }

    [TestMethod]
    public void ResetKindRevokesOnlyThatScopeAndScanGapsRemainIndependentOfHasMore()
    {
        var coverage = new CleanupCoverage(); coverage.StartPart(CleanupKind.UserTemp, 1, 3, 30, 2, 4, true, true);
        coverage.StartPart(CleanupKind.SystemTemp, 1, 2, 20, 1, 0, false, false);
        Assert.AreEqual(1, coverage.Totals.HasMoreGroups); Assert.IsTrue(coverage.Totals.HasScanGaps);
        coverage.StartPart(CleanupKind.UserTemp, 2, 0, 0, 0, 0, false, false);
        Assert.AreEqual(0, coverage.Totals.HasMoreGroups); Assert.IsTrue(coverage.Totals.HasScanGaps);
        Assert.AreEqual(2L, coverage.Totals.CandidateNotRequested);
        coverage.ResetKind(CleanupKind.UserTemp);
        Assert.AreEqual(new CleanupCoverageTotals(2, 20, 1, 0, 0, 0, 0, 0, 0, 0, 0, false), coverage.Totals);
        coverage.ResetKind(CleanupKind.UserTemp); coverage.Reset();
        Assert.AreEqual(new CleanupCoverageTotals(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, false), coverage.Totals);
    }

    [TestMethod]
    public void PendingAndUnverifiedEffectsNeverBecomeDeletedOrKeptAndSkippedEntriesAreNotFiles()
    {
        var coverage = new CleanupCoverage(); coverage.StartPart(CleanupKind.UserTemp, 1, 8, 800, 6, 19, true, true);
        coverage.CompletePart(CleanupKind.UserTemp, 1, 1, 100, 1, 2, 2);
        var totals = coverage.Totals;
        Assert.AreEqual(1L, totals.Deleted); Assert.AreEqual(1L, totals.Retained);
        Assert.AreEqual(2L, totals.Failed); Assert.AreEqual(2L, totals.ApprovedNotRun);
        Assert.AreEqual(19L, totals.ScanSkippedEntries); Assert.AreEqual(8L, totals.CursorObservedFiles);
        Assert.AreEqual(0L, totals.CandidateNotRequested); Assert.AreEqual(1, totals.HasMoreGroups);
    }

    [TestMethod]
    public void WindowsTasksAndRecycleCannotInventDirectFileCoverageButMayHaveTheirScopeReset()
    {
        var coverage = new CleanupCoverage(); var empty = coverage.Totals;
        foreach (var kind in new[] { CleanupKind.Recycle, CleanupKind.Components, CleanupKind.Delivery })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => coverage.StartPart(kind, 1, 1, 100, 1, 0, false, false));
            coverage.ResetKind(kind);
            Assert.AreEqual(empty, coverage.Totals);
        }
    }
}

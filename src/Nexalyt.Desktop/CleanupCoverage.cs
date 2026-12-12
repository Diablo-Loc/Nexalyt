namespace Nexalyt.Desktop;

// Scalar coverage for one explicitly started scan scope. No paths, targets,
// receipts, filesystem operations or deletion authority are retained here.
internal sealed record CleanupCoverageTotals(
    long CursorObservedFiles,
    long CursorObservedBytes,
    long Candidates,
    long CandidateNotRequested,
    long Deleted,
    long DeletedBytes,
    long Retained,
    long Failed,
    long ApprovedNotRun,
    long ScanSkippedEntries,
    int HasMoreGroups,
    bool HasScanGaps);

// Single-consumer tracker. Only one current part and cumulative scalars are
// retained for each fixed group; advancing does not imply that a part was cleaned.
internal sealed class CleanupCoverage
{
    private sealed record Group(
        long Ordinal,
        long PartCandidates,
        long PartObservedBytes,
        bool Completed,
        long ObservedFiles,
        long ObservedBytes,
        long Candidates,
        long CandidateNotRequested,
        long Deleted,
        long DeletedBytes,
        long Retained,
        long Failed,
        long ApprovedNotRun,
        long SkippedEntries,
        bool HasMore,
        bool ScanGaps);

    private readonly Dictionary<CleanupKind, Group> _groups = [];
    internal CleanupCoverageTotals Totals { get; private set; } = Empty;
    private static CleanupCoverageTotals Empty => new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, false);

    internal void StartPart(CleanupKind kind, long ordinal, long observedFiles, long observedBytes,
        long candidates, long skippedEntries, bool hasMore, bool scanGaps)
    {
        RequireFileKind(kind);
        ArgumentOutOfRangeException.ThrowIfLessThan(ordinal, 1);
        Nonnegative(observedFiles, nameof(observedFiles)); Nonnegative(observedBytes, nameof(observedBytes));
        Nonnegative(candidates, nameof(candidates)); Nonnegative(skippedEntries, nameof(skippedEntries));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(candidates, observedFiles);
        _groups.TryGetValue(kind, out var previous);
        if (previous is not null && ordinal <= previous.Ordinal) { throw new InvalidOperationException("CleanupPartOrdinalMustIncrease"); }

        Group next;
        checked
        {
            next = new(ordinal, candidates, observedBytes, false,
                (previous?.ObservedFiles ?? 0) + observedFiles,
                (previous?.ObservedBytes ?? 0) + observedBytes,
                (previous?.Candidates ?? 0) + candidates,
                (previous?.CandidateNotRequested ?? 0) + (previous is { Completed: false } ? previous.PartCandidates : 0),
                previous?.Deleted ?? 0, previous?.DeletedBytes ?? 0,
                previous?.Retained ?? 0, previous?.Failed ?? 0, previous?.ApprovedNotRun ?? 0,
                (previous?.SkippedEntries ?? 0) + skippedEntries,
                hasMore, (previous?.ScanGaps ?? false) || scanGaps);
        }
        Replace(kind, next);
    }

    internal void CompletePart(CleanupKind kind, long ordinal, long deleted, long deletedBytes,
        long retained, long failedOrUnverified, long approvedNotRun)
    {
        RequireKind(kind);
        Nonnegative(deleted, nameof(deleted)); Nonnegative(deletedBytes, nameof(deletedBytes));
        Nonnegative(retained, nameof(retained)); Nonnegative(failedOrUnverified, nameof(failedOrUnverified));
        Nonnegative(approvedNotRun, nameof(approvedNotRun));
        if (!_groups.TryGetValue(kind, out var previous) || previous.Ordinal != ordinal || previous.Completed)
        { throw new InvalidOperationException("CleanupCurrentPartRequired"); }
        if (deletedBytes > previous.PartObservedBytes || deleted == 0 && deletedBytes != 0)
        { throw new ArgumentOutOfRangeException(nameof(deletedBytes)); }

        Group next;
        checked
        {
            var accounted = deleted + retained + failedOrUnverified + approvedNotRun;
            if (accounted > previous.PartCandidates) { throw new ArgumentOutOfRangeException(nameof(deleted)); }
            next = previous with
            {
                Completed = true,
                CandidateNotRequested = previous.CandidateNotRequested + previous.PartCandidates - accounted,
                Deleted = previous.Deleted + deleted,
                DeletedBytes = previous.DeletedBytes + deletedBytes,
                Retained = previous.Retained + retained,
                Failed = previous.Failed + failedOrUnverified,
                ApprovedNotRun = previous.ApprovedNotRun + approvedNotRun,
            };
        }
        Replace(kind, next);
    }

    internal void Reset() { _groups.Clear(); Totals = Empty; }
    internal void ResetKind(CleanupKind kind)
    {
        RequireKind(kind);
        if (!_groups.ContainsKey(kind)) { return; }
        var totals = Aggregate(kind, null); // Validate before changing the scope.
        _groups.Remove(kind); Totals = totals;
    }

    private void Replace(CleanupKind kind, Group next)
    {
        // Overflow in either a group or the combined totals leaves all state intact.
        var totals = Aggregate(kind, next);
        _groups[kind] = next; Totals = totals;
    }
    private CleanupCoverageTotals Aggregate(CleanupKind replacement, Group? next)
    {
        var result = Empty;
        void Add(Group group)
        {
            checked
            {
                result = new(result.CursorObservedFiles + group.ObservedFiles,
                    result.CursorObservedBytes + group.ObservedBytes,
                    result.Candidates + group.Candidates,
                    result.CandidateNotRequested + group.CandidateNotRequested,
                    result.Deleted + group.Deleted, result.DeletedBytes + group.DeletedBytes,
                    result.Retained + group.Retained, result.Failed + group.Failed,
                    result.ApprovedNotRun + group.ApprovedNotRun,
                    result.ScanSkippedEntries + group.SkippedEntries,
                    result.HasMoreGroups + (group.HasMore ? 1 : 0), result.HasScanGaps || group.ScanGaps);
            }
        }
        foreach (var (kind, group) in _groups) { if (kind != replacement) { Add(group); } }
        if (next is not null) { Add(next); }
        return result;
    }
    private static void RequireKind(CleanupKind kind)
    { if (!Enum.IsDefined(kind)) { throw new ArgumentOutOfRangeException(nameof(kind)); } }
    private static void RequireFileKind(CleanupKind kind)
    {
        RequireKind(kind);
        if (kind is CleanupKind.Recycle or CleanupKind.Components or CleanupKind.Delivery)
        { throw new ArgumentOutOfRangeException(nameof(kind), "FileScanCoverageRequired"); }
    }
    private static void Nonnegative(long value, string name)
    { if (value < 0) { throw new ArgumentOutOfRangeException(name); } }
}

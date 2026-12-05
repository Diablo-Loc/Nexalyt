using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MaintenanceContinuationTests
{
    private static readonly (string Group, bool Manual)[] OptionalSources = [
        ("NVIDIA DXCache", false), ("NVIDIA GLCache", false),
        ("BrowserCache|Chrome|Default|Http", true), ("BrowserCache|Edge|Profile 1|Wasm", true),
        (CleanupSources.CrashDumps, true)];
    private static MaintenanceScanCursor Cursor(string root) => new(SafeCleaner.ManualTempGroup, root, manual: true);

    [TestMethod]
    public void MoreThanThreeHundredRetainedDirectoriesAreReachedAcrossBoundedParts()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 310; index++)
            { var directory = Directory.CreateDirectory(Path.Combine(root, $"retained-{index:D3}")); File.WriteAllBytes(Path.Combine(directory.FullName, "owned.data"), [71]); }
            using var cursor = Cursor(root); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var parts = 0;
            while (cursor.HasMore)
            {
                var part = cursor.ReadNext(CancellationToken.None, maximumDirectories: 17);
                Assert.IsTrue(++parts < 100);
                foreach (var file in part.Files) { Assert.IsTrue(seen.Add(file.Name), "A resumed scan repeated a file."); }
            }
            Assert.HasCount(310, seen); Assert.IsTrue(parts > 1);
            Assert.IsTrue(cursor.Coverage.DirectoryLimitReached); Assert.AreEqual(310L, cursor.Coverage.ObservedFiles);
            Assert.HasCount(310, Directory.GetDirectories(root)); Assert.HasCount(310, Directory.GetFiles(root, "owned.data", SearchOption.AllDirectories));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void ThousandsOfRetainedEntriesDoNotStarveTheTailOrAccumulateBetweenParts()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 5007; index++) { File.WriteAllBytes(Path.Combine(root, $"owned-{index:D4}.data"), [71]); }
            using var cursor = Cursor(root); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var parts = 0;
            while (cursor.HasMore)
            {
                var part = cursor.ReadNext(CancellationToken.None, maximumEntries: 211);
                Assert.IsTrue(++parts < 30); Assert.IsTrue(part.Files.Count <= 211); Assert.IsTrue(part.Footprint.Files <= 211);
                foreach (var file in part.Files) { Assert.IsTrue(seen.Add(file.Name)); }
            }
            Assert.HasCount(5007, seen); Assert.HasCount(5007, Directory.GetFiles(root));
            Assert.IsTrue(cursor.Coverage.EntryLimitReached); Assert.AreEqual(5007L, cursor.Coverage.EligibleFiles);
            Assert.IsEmpty(cursor.ReadNext(CancellationToken.None).Files);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void EmptyDirectoryPartsStillAdvanceToRemainingFiles()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 310; index++) { Directory.CreateDirectory(Path.Combine(root, $"empty-{index:D3}")); }
            var tail = Directory.CreateDirectory(Path.Combine(root, "with-files")).FullName; File.WriteAllBytes(Path.Combine(tail, "owned.data"), [71]);
            using var cursor = Cursor(root); var count = 0; var emptyParts = 0; var parts = 0;
            while (cursor.HasMore)
            {
                var part = cursor.ReadNext(CancellationToken.None, maximumDirectories: 9);
                count += part.Files.Count; if (part.Files.Count == 0) { emptyParts++; }
                Assert.IsTrue(++parts < 50);
            }
            Assert.AreEqual(1, count); Assert.IsTrue(emptyParts > 0); Assert.IsTrue(File.Exists(Path.Combine(tail, "owned.data")));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void ShaderCandidatePagesAdvanceEvenWhenAllEarlierCandidatesRemainOnDisk()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 85; index++)
            { var path = Path.Combine(root, $"{index:x16}.bin"); File.WriteAllBytes(path, [71]); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2)); }
            using var retained = new FileStream(Path.Combine(root, "0000000000000000.bin"), FileMode.Open, FileAccess.Read, FileShare.None);
            using var cursor = new MaintenanceScanCursor("NVIDIA DXCache", root, manual: false); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var parts = 0;
            while (cursor.HasMore)
            {
                var part = cursor.ReadNext(CancellationToken.None, maximumCandidates: 40);
                Assert.IsTrue(++parts <= 4); Assert.IsTrue(part.Files.Count <= 40);
                foreach (var file in part.Files) { Assert.IsTrue(seen.Add(file.Name)); }
            }
            Assert.IsTrue(seen.Count >= 84, "Keeping earlier files must not hide later shader candidates.");
            Assert.IsTrue(cursor.Coverage.CandidateLimitReached); Assert.AreEqual((long)seen.Count, cursor.Coverage.EligibleFiles);
            Assert.HasCount(85, Directory.GetFiles(root));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void ShaderDefaultInventoryOffersEightyThreeOwnedFilesInThreeBoundedExecutablePlans()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 83; index++)
            { var path = Path.Combine(root, $"{index:x16}.bin"); File.WriteAllBytes(path, [71]); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2)); }
            using var cursor = new MaintenanceScanCursor("NVIDIA DXCache", root, manual: false);
            var part = cursor.ReadNext(CancellationToken.None);
            Assert.HasCount(83, part.Files); Assert.IsFalse(cursor.HasMore); Assert.IsFalse(part.Footprint.Partial);
            Assert.IsFalse(cursor.Coverage.CandidateLimitReached); Assert.AreEqual(83L, cursor.Coverage.EligibleFiles);
            var plans = part.Files.Chunk(SafeCleaner.MaximumSelected).Select(batch => SafeCleaner.PreviewCore(batch, true, _ => root)).ToArray();
            Assert.HasCount(3, plans); Assert.IsTrue(plans.All(plan => plan.Targets.Count is > 0 and <= SafeCleaner.MaximumSelected));
            Assert.AreEqual(83, plans.Sum(plan => plan.Targets.Count));
            var ledger = Path.Combine(root, "Nexalyt-owned-ledger"); var deleted = 0;
            foreach (var plan in plans)
            {
                var result = SafeCleaner.ExecuteCore(plan, ledger, _ => root, CancellationToken.None);
                Assert.AreEqual("Completed", result.State, result.Details); Assert.IsTrue(result.JournalVerified); deleted += result.Deleted;
            }
            Assert.AreEqual(83, deleted); Assert.IsEmpty(Directory.GetFiles(root, "*.bin"));
            Assert.HasCount(3, MaintenanceJournal.Read(ledger));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void LegacyTempDefaultCandidatePageStillStopsAtForty()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 83; index++)
            { var path = Path.Combine(root, $"owned-{index:D3}.tmp"); File.WriteAllBytes(path, [71]); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-10)); }
            using var cursor = new MaintenanceScanCursor("Temp tài khoản", root, manual: false);
            var part = cursor.ReadNext(CancellationToken.None);
            Assert.HasCount(SafeCleaner.MaximumSelected, part.Files); Assert.IsTrue(cursor.HasMore);
            Assert.IsTrue(cursor.Coverage.CandidateLimitReached); Assert.HasCount(83, Directory.GetFiles(root, "*.tmp"));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void ExactCandidateBoundaryCompletesAndCancellationDisposesTheSession()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 4; index++) { File.WriteAllBytes(Path.Combine(root, $"owned-{index}.data"), [71]); }
            using (var complete = Cursor(root))
            {
                Assert.HasCount(4, complete.ReadNext(CancellationToken.None, maximumCandidates: 4).Files);
                Assert.IsFalse(complete.HasMore, "An exhausted enumerator must not advertise another data page.");
            }
            using var cursor = Cursor(root); var first = cursor.ReadNext(CancellationToken.None, maximumCandidates: 1); Assert.HasCount(1, first.Files);
            var coverage = new CleanupCoverage();
            coverage.StartPart(CleanupKind.UserTemp, 1, first.Footprint.Files, first.Footprint.Bytes, first.Files.Count, first.Footprint.Skipped, cursor.HasMore, false);
            using var stop = new CancellationTokenSource(); stop.Cancel();
            var cancelled = cursor.ReadNext(stop.Token);
            Assert.IsEmpty(cancelled.Files); Assert.AreEqual(0, cancelled.Footprint.Files); Assert.IsTrue(cancelled.Footprint.Partial);
            Assert.IsTrue(cursor.Coverage.Interrupted); Assert.AreEqual(1L, cursor.Coverage.ObservedFiles);
            coverage.StartPart(CleanupKind.UserTemp, 2, cancelled.Footprint.Files, cancelled.Footprint.Bytes, cancelled.Files.Count, cancelled.Footprint.Skipped, cursor.HasMore, cursor.Coverage.Interrupted);
            Assert.AreEqual(1L, coverage.Totals.CursorObservedFiles); Assert.AreEqual(1L, coverage.Totals.CandidateNotRequested);
            Assert.AreEqual(0, coverage.Totals.HasMoreGroups); Assert.IsTrue(coverage.Totals.HasScanGaps);
            Assert.IsFalse(cursor.HasMore); Assert.ThrowsExactly<ObjectDisposedException>(() => cursor.ReadNext(CancellationToken.None));
            var moved = root + "-moved"; Directory.Move(root, moved); Directory.Move(moved, root); // No retained directory enumeration lease.
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void CancellingDuringEnumerationReturnsObservedPrefixAndMarksTheUnreadTailUnverified()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 4; index++) { File.WriteAllBytes(Path.Combine(root, $"cancel-prefix-{index}.data"), [71, 72]); }
            using var cursor = Cursor(root); using var stop = new CancellationTokenSource();
            var part = cursor.ReadNext(stop.Token, () =>
            {
                if (cursor.Coverage.ObservedFiles >= 2) { stop.Cancel(); }
                return false;
            });
            Assert.IsTrue(stop.IsCancellationRequested); Assert.HasCount(2, part.Files);
            Assert.AreEqual(2, part.Footprint.Files); Assert.AreEqual(4L, part.Footprint.Bytes);
            Assert.IsTrue(part.Footprint.Partial); StringAssert.Contains(part.Footprint.State, "Đã dừng quét");
            Assert.AreEqual(2L, cursor.Coverage.ObservedFiles); Assert.AreEqual(4L, cursor.Coverage.ObservedBytes);
            Assert.IsTrue(cursor.Coverage.Interrupted); Assert.IsFalse(cursor.HasMore);
            Assert.ThrowsExactly<ObjectDisposedException>(() => cursor.ReadNext(CancellationToken.None));
            using var model = new MaintenanceViewModel();
            var group = model.CleanupGroups.Single(row => row.Kind == CleanupKind.UserTemp); group.ScanCursors.Add(cursor);
            model.ApplyCleanupPart(group, part);
            Assert.AreEqual(2L, model.CleanupTotals.CursorObservedFiles); Assert.AreEqual(2L, model.CleanupTotals.Candidates);
            Assert.AreEqual(0, model.CleanupTotals.HasMoreGroups); Assert.IsTrue(model.CleanupTotals.HasScanGaps);
            StringAssert.Contains(model.CleanupCoverageBrief, "chưa đọc đủ");
            Assert.HasCount(4, Directory.GetFiles(root, "cancel-prefix-*.data"));
            var moved = root + "-moved"; Directory.Move(root, moved); Directory.Move(moved, root);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void ExpiredPartRetainsItsPositionAndUnexpectedFailureDisposesEnumerators()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 3; index++) { File.WriteAllBytes(Path.Combine(root, $"owned-{index}.data"), [71]); }
            using var cursor = Cursor(root);
            Assert.IsEmpty(cursor.ReadNext(CancellationToken.None, () => true).Files); Assert.IsTrue(cursor.HasMore); Assert.IsTrue(cursor.Coverage.TimeLimitReached);
            Assert.HasCount(1, cursor.ReadNext(CancellationToken.None, maximumCandidates: 1).Files);
            Assert.ThrowsExactly<InvalidOperationException>(() => cursor.ReadNext(CancellationToken.None, () => throw new InvalidOperationException("Owned fixture failure")));
            Assert.IsFalse(cursor.HasMore);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void LegacyInspectionAndNonManualCursorKeepTheFourLevelBoundary()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var path = root;
            for (var level = 1; level <= 6; level++)
            { path = Directory.CreateDirectory(Path.Combine(path, "level-" + level)).FullName; File.WriteAllBytes(Path.Combine(path, "owned.tmp"), [71]); File.SetLastWriteTimeUtc(Path.Combine(path, "owned.tmp"), DateTime.UtcNow.AddDays(-10)); }
            using var cursor = new MaintenanceScanCursor("Temp tài khoản", root, manual: false); var seen = new List<MaintenanceFile>(); var skipped = 0;
            while (cursor.HasMore)
            { var part = cursor.ReadNext(CancellationToken.None, maximumDirectories: 2); seen.AddRange(part.Files); skipped += part.Footprint.Skipped; }
            Assert.HasCount(4, seen); Assert.IsTrue(seen.All(file => file.Name.Split(Path.DirectorySeparatorChar).Length <= 5));
            Assert.IsTrue(skipped > 0); Assert.AreEqual(1L, cursor.Coverage.DepthLimited); Assert.HasCount(6, Directory.GetFiles(root, "owned.tmp", SearchOption.AllDirectories));
            var legacy = new List<MaintenanceFile>(); var footprint = MaintenanceInspection.Inspect("Temp tài khoản", root, DateTimeOffset.UtcNow, legacy, CancellationToken.None);
            Assert.HasCount(4, legacy); Assert.IsTrue(footprint.Partial);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void ExplicitManualDepthReachesTwelveTwentyAndHeldMaximumWithoutAuthorizingTheTail()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var maximum = CleanerFileAccess.MaximumManualComponents - 1; Assert.IsTrue(maximum >= 20 && maximum <= 64);
            var path = root;
            for (var depth = 1; depth <= maximum + 2; depth++)
            {
                path = Directory.CreateDirectory(Path.Combine(path, "d")).FullName;
                if (depth is 12 or 20 || depth >= maximum) { File.WriteAllBytes(Path.Combine(path, $"at-{depth}.data"), [71]); }
            }
            using var cursor = Cursor(root); var rows = new List<MaintenanceFile>(); var parts = 0; MaintenanceScanPart? last = null;
            while (cursor.HasMore)
            { last = cursor.ReadNext(CancellationToken.None, maximumDirectories: 7); rows.AddRange(last.Files); Assert.IsTrue(++parts < 20); }
            Assert.HasCount(3, rows);
            foreach (var depth in new[] { 12, 20, maximum }) { Assert.IsTrue(rows.Any(row => Path.GetFileName(row.Name) == $"at-{depth}.data")); }
            Assert.IsTrue(rows.All(row => row.Name.Split(Path.DirectorySeparatorChar).Length <= CleanerFileAccess.MaximumManualComponents));
            Assert.IsNotNull(last); Assert.IsTrue(last.Footprint.Partial); Assert.AreEqual(1L, cursor.Coverage.DepthLimited);
            Assert.AreEqual(3L, cursor.Coverage.ObservedFiles); Assert.AreEqual(3L, cursor.Coverage.EligibleFiles);
            Assert.AreEqual(3L, cursor.Coverage.ObservedBytes); Assert.IsTrue(cursor.Coverage.DirectoryLimitReached); Assert.IsFalse(cursor.Coverage.HasMore);
            var preview = SafeCleaner.PreviewCore(rows, false, _ => root, manualTemp: true);
            Assert.HasCount(3, preview.Targets, "Every offered deep target must also be accepted by the held-file preview.");
            Assert.ThrowsExactly<IOException>(() => SafeCleaner.PreviewCore(rows, false, _ => root));
            Assert.HasCount(5, Directory.GetFiles(root, "at-*.data", SearchOption.AllDirectories));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void CoverageKeepsObservedBytesWhenAReadableFilenameExceedsTheHeldNameBound()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            File.WriteAllBytes(Path.Combine(root, "visible.data"), new byte[7]);
            var path = root;
            for (var depth = 0; depth < 5; depth++) { path = Directory.CreateDirectory(Path.Combine(path, new string('d', 250))).FullName; }
            var beyondName = Path.Combine(path, new string('f', 247)); File.WriteAllBytes(beyondName, new byte[3]);
            using var cursor = Cursor(root); var rows = new List<MaintenanceFile>(); var parts = 0;
            while (cursor.HasMore) { rows.AddRange(cursor.ReadNext(CancellationToken.None, maximumEntries: 2).Files); Assert.IsTrue(++parts < 10); }
            Assert.HasCount(1, rows); Assert.AreEqual("visible.data", rows[0].Name);
            Assert.AreEqual(2L, cursor.Coverage.ObservedFiles); Assert.AreEqual(10L, cursor.Coverage.ObservedBytes);
            Assert.AreEqual(1L, cursor.Coverage.EligibleFiles); Assert.AreEqual(1L, cursor.Coverage.IgnoredFiles); Assert.AreEqual(1L, cursor.Coverage.PathLimited);
            Assert.IsTrue(cursor.Coverage.EntryLimitReached); Assert.IsTrue(File.Exists(beyondName));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void CoverageDoesNotTurnAnUnreadableOwnedBranchIntoZeroSourceBytesOrACompleteScan()
    {
        var root = SafeCleanerTests.CreateFixture();
        DirectoryInfo? restricted = null; byte[]? original = null;
        try
        {
            File.WriteAllBytes(Path.Combine(root, "visible.data"), [71, 72]);
            restricted = Directory.CreateDirectory(Path.Combine(root, "restricted-owned")); File.WriteAllBytes(Path.Combine(restricted.FullName, "unread.data"), [73]);
            original = restricted.GetAccessControl(AccessControlSections.Access).GetSecurityDescriptorBinaryForm();
            var denied = new DirectorySecurity(); denied.SetSecurityDescriptorBinaryForm(original, AccessControlSections.Access);
            using var account = WindowsIdentity.GetCurrent(); denied.AddAccessRule(new(account.User!, FileSystemRights.ListDirectory, AccessControlType.Deny)); restricted.SetAccessControl(denied);
            using var cursor = Cursor(root); var rows = new List<MaintenanceFile>(); MaintenanceScanPart? last = null;
            while (cursor.HasMore) { last = cursor.ReadNext(CancellationToken.None, maximumDirectories: 1); rows.AddRange(last.Files); }
            Assert.HasCount(1, rows); Assert.IsNotNull(last); Assert.IsTrue(last.Footprint.Partial);
            Assert.AreEqual(1L, cursor.Coverage.ObservedFiles); Assert.AreEqual(2L, cursor.Coverage.ObservedBytes);
            Assert.AreEqual(1L, cursor.Coverage.Inaccessible); Assert.AreEqual(0L, cursor.Coverage.Linked);
            using var optional = new MaintenanceScanCursor("BrowserCache|Chrome|Default|Http", restricted.FullName, manual: true);
            var deniedOptional = optional.ReadNext(CancellationToken.None);
            Assert.IsTrue(deniedOptional.Footprint.Partial); Assert.AreEqual(1L, optional.Coverage.Inaccessible);
            Assert.IsFalse(optional.Coverage.OptionalAbsent, "An access denial must never become optional absence.");
        }
        finally
        {
            if (restricted is not null && original is not null)
            { var restored = new DirectorySecurity(); restored.SetSecurityDescriptorBinaryForm(original, AccessControlSections.Access); restricted.SetAccessControl(restored); }
            SafeCleanerTests.RemoveFixture(root);
        }
    }

    [TestMethod]
    public void ObservedMetadataAndEligibilityAreCountedSeparatelyAcrossParts()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            File.WriteAllBytes(Path.Combine(root, "eligible.data"), new byte[2]);
            File.WriteAllBytes(Path.Combine(root, "Nexalyt-protected.data"), new byte[4]);
            File.WriteAllBytes(Path.Combine(root, "another.data"), new byte[5]);
            using var cursor = Cursor(root); var rows = new List<MaintenanceFile>();
            while (cursor.HasMore) { rows.AddRange(cursor.ReadNext(CancellationToken.None, maximumEntries: 1).Files); }
            Assert.HasCount(2, rows); Assert.AreEqual(3L, cursor.Coverage.ObservedFiles); Assert.AreEqual(11L, cursor.Coverage.ObservedBytes);
            Assert.AreEqual(2L, cursor.Coverage.EligibleFiles); Assert.AreEqual(1L, cursor.Coverage.IgnoredFiles);
            Assert.AreEqual(0L, cursor.Coverage.Inaccessible); Assert.HasCount(3, Directory.GetFiles(root));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void LinkedOfflineAndDeviceEntriesRemainExcludedAndMissingSourcesArePartial()
    {
        Assert.IsFalse(MaintenanceInspection.PlainEntry(FileAttributes.Directory | FileAttributes.ReparsePoint));
        Assert.IsFalse(MaintenanceInspection.PlainEntry(FileAttributes.Normal | FileAttributes.ReparsePoint));
        Assert.IsFalse(MaintenanceInspection.PlainEntry(FileAttributes.Offline));
        Assert.IsFalse(MaintenanceInspection.PlainEntry(FileAttributes.Device));
        Assert.IsTrue(MaintenanceInspection.PlainEntry(FileAttributes.Directory));
        Assert.IsTrue(MaintenanceInspection.PlainEntry(FileAttributes.Normal));
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            // Supplied attributes check the shared guard without requiring Windows
            // developer mode or privileges to create an actual symbolic link.
            using var cursor = Cursor(Path.Combine(root, "missing-source"));
            var part = cursor.ReadNext(CancellationToken.None);
            Assert.IsFalse(cursor.HasMore); Assert.IsTrue(part.Footprint.Partial); Assert.IsEmpty(part.Files);
            Assert.IsFalse(cursor.Coverage.OptionalAbsent);
            Assert.ThrowsExactly<ArgumentException>(() => new MaintenanceScanCursor("Unknown source", root, manual: true));
            Assert.ThrowsExactly<ArgumentException>(() => new MaintenanceScanCursor(SafeCleaner.ManualTempGroup, "relative", manual: true));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void OnlyInitiallyMissingFixedOptionalSourcesAreRecognizedAbsentWithoutAGap()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            foreach (var source in OptionalSources)
            {
                using var cursor = new MaintenanceScanCursor(source.Group, Path.Combine(root, "missing-optional-source"), source.Manual);
                var part = cursor.ReadNext(CancellationToken.None);
                Assert.IsTrue(cursor.Coverage.OptionalAbsent, source.Group); Assert.IsFalse(cursor.HasMore);
                Assert.IsFalse(part.Footprint.Partial); Assert.AreEqual(0, part.Footprint.Skipped); Assert.IsEmpty(part.Files);
                Assert.AreEqual(0L, cursor.Coverage.Inaccessible); Assert.AreEqual(0L, cursor.Coverage.ObservedFiles);
                StringAssert.Contains(part.Footprint.State, "Nguồn tùy chọn chưa tồn tại");
            }
            using var windowsTemp = new MaintenanceScanCursor(SafeCleaner.WindowsTempGroup, Path.Combine(root, "missing-windows-temp"), manual: true);
            var missing = windowsTemp.ReadNext(CancellationToken.None);
            Assert.IsTrue(missing.Footprint.Partial); Assert.IsFalse(windowsTemp.Coverage.OptionalAbsent);
            Assert.AreEqual(1L, windowsTemp.Coverage.Inaccessible);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void OptionalSourceThatDisappearsAfterReadingRemainsIncomplete()
    {
        var root = SafeCleanerTests.CreateFixture(); var cache = Path.Combine(root, "owned-cache"); var moved = Path.Combine(root, "owned-cache-moved"); var renamed = false;
        try
        {
            Directory.CreateDirectory(cache);
            foreach (var name in new[] { "index", "data_0" })
            { var path = Path.Combine(cache, name); File.WriteAllBytes(path, [71]); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-8)); }
            using var cursor = new MaintenanceScanCursor("BrowserCache|Chrome|Default|Http", cache, manual: true);
            Assert.HasCount(1, cursor.ReadNext(CancellationToken.None, maximumCandidates: 1).Files); Assert.IsTrue(cursor.HasMore);
            Directory.Move(cache, moved); renamed = true;
            var part = cursor.ReadNext(CancellationToken.None);
            Assert.IsTrue(part.Footprint.Partial); Assert.IsFalse(cursor.Coverage.OptionalAbsent);
            Assert.AreEqual(1L, cursor.Coverage.Inaccessible); Assert.AreEqual(1L, cursor.Coverage.ObservedFiles);
            Assert.IsEmpty(part.Files); Assert.IsFalse(cursor.HasMore); Assert.HasCount(2, Directory.GetFiles(moved));
        }
        finally { if (renamed) { Directory.Move(moved, cache); } SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void OptionalChildThatDisappearsDuringTraversalRemainsIncomplete()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var child = Directory.CreateDirectory(Path.Combine(root, "index-dir")).FullName;
            var file = Path.Combine(child, "the-real-index"); File.WriteAllBytes(file, [71]); File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-8));
            using var cursor = new MaintenanceScanCursor("BrowserCache|Chrome|Default|Http", root, manual: true);
            Assert.IsEmpty(cursor.ReadNext(CancellationToken.None, maximumEntries: 1, maximumDirectories: 1).Files);
            Assert.IsTrue(cursor.HasMore);
            File.Delete(file); Directory.Delete(child);
            var part = cursor.ReadNext(CancellationToken.None);
            Assert.IsTrue(part.Footprint.Partial); Assert.IsFalse(cursor.Coverage.OptionalAbsent);
            Assert.AreEqual(1L, cursor.Coverage.Inaccessible); Assert.IsEmpty(part.Files); Assert.IsFalse(cursor.HasMore);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
}

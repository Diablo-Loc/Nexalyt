using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MaintenanceContinuationTests
{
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
            Assert.HasCount(85, Directory.GetFiles(root));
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
            using var cursor = Cursor(root); Assert.HasCount(1, cursor.ReadNext(CancellationToken.None, maximumCandidates: 1).Files);
            using var stop = new CancellationTokenSource(); stop.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() => cursor.ReadNext(stop.Token));
            Assert.IsFalse(cursor.HasMore); Assert.ThrowsExactly<ObjectDisposedException>(() => cursor.ReadNext(CancellationToken.None));
            var moved = root + "-moved"; Directory.Move(root, moved); Directory.Move(moved, root); // No retained directory enumeration lease.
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
            Assert.IsEmpty(cursor.ReadNext(CancellationToken.None, () => true).Files); Assert.IsTrue(cursor.HasMore);
            Assert.HasCount(1, cursor.ReadNext(CancellationToken.None, maximumCandidates: 1).Files);
            Assert.ThrowsExactly<InvalidOperationException>(() => cursor.ReadNext(CancellationToken.None, () => throw new InvalidOperationException("Owned fixture failure")));
            Assert.IsFalse(cursor.HasMore);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void DepthBoundaryKeepsFilesBeyondFourSubdirectoryLevels()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var path = root;
            for (var level = 1; level <= 6; level++)
            { path = Directory.CreateDirectory(Path.Combine(path, "level-" + level)).FullName; File.WriteAllBytes(Path.Combine(path, "owned.data"), [71]); }
            using var cursor = Cursor(root); var seen = new List<MaintenanceFile>(); var skipped = 0;
            while (cursor.HasMore)
            { var part = cursor.ReadNext(CancellationToken.None, maximumDirectories: 2); seen.AddRange(part.Files); skipped += part.Footprint.Skipped; }
            Assert.HasCount(4, seen); Assert.IsTrue(seen.All(file => file.Name.Split(Path.DirectorySeparatorChar).Length <= 5));
            Assert.IsTrue(skipped > 0); Assert.HasCount(6, Directory.GetFiles(root, "owned.data", SearchOption.AllDirectories));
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
            Assert.ThrowsExactly<ArgumentException>(() => new MaintenanceScanCursor("Unknown source", root, manual: true));
            Assert.ThrowsExactly<ArgumentException>(() => new MaintenanceScanCursor(SafeCleaner.ManualTempGroup, "relative", manual: true));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
}

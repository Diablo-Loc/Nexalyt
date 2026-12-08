using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass, DoNotParallelize]
public sealed class StorageDeleteTests
{
    private static StorageEntry Entry(string path, bool directory = false) => new(path, directory, directory ? 0 : new FileInfo(path).Length,
        File.GetLastWriteTimeUtc(path), StorageDeletionPolicy.Assess(path, directory, File.GetAttributes(path), File.GetLastWriteTimeUtc(path), DateTimeOffset.UtcNow));

    [TestMethod]
    public void FullFolderPreviewIncludesEmptyDirectoriesAndNormalExecutablesWithoutCallingThemTrash()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "Selected")).FullName;
            Directory.CreateDirectory(Path.Combine(folder, "Empty")); File.WriteAllBytes(Path.Combine(folder, "owned.exe"), [1, 2]);
            var plan = StorageDelete.Preview([Entry(folder, true), Entry(Path.Combine(folder, "owned.exe"))], StorageDeleteMode.Recycle, CancellationToken.None);
            Assert.AreEqual(1, plan.Targets.Count, string.Join('\n', plan.Skipped));
            Assert.AreEqual(3, plan.Targets[0].Entries.Count); Assert.AreEqual(2L, plan.Targets[0].Bytes);
            Assert.AreEqual("Review", Entry(Path.Combine(folder, "owned.exe")).Category);
            Assert.AreEqual(StorageDeleteMode.Recycle, plan.Mode); Assert.IsTrue(File.Exists(Path.Combine(folder, "owned.exe")));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void ChangedFolderIsKeptWholeAndPreviewIsSingleUse()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "Selected")).FullName;
            var file = Path.Combine(folder, "first.dat"); File.WriteAllBytes(file, [1]);
            var plan = StorageDelete.Preview([Entry(folder, true)], StorageDeleteMode.Permanent, CancellationToken.None);
            Assert.AreEqual(1, plan.Targets.Count, string.Join('\n', plan.Skipped));
            File.WriteAllBytes(Path.Combine(folder, "new.dat"), [2]);
            var result = StorageDelete.Execute(plan, 0, Path.Combine(root, "Ledger"), CancellationToken.None);
            Assert.AreEqual(0, result.Completed); Assert.AreEqual(1, result.Kept); Assert.AreEqual(2, Directory.GetFiles(folder).Length);
            Assert.Throws<IOException>(() => StorageDelete.Execute(plan, 0, Path.Combine(root, "Ledger"), CancellationToken.None));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void ExplicitPermanentFolderDeletionRemovesOnlyTheOwnedSelection()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "Selected")).FullName;
            var nested = Directory.CreateDirectory(Path.Combine(folder, "Nested")).FullName;
            File.WriteAllBytes(Path.Combine(nested, "owned.dat"), [1, 2]);
            var keep = Path.Combine(root, "keep.dat"); File.WriteAllBytes(keep, [7]);
            var plan = StorageDelete.Preview([Entry(folder, true)], StorageDeleteMode.Permanent, CancellationToken.None);
            Assert.AreEqual(1, plan.Targets.Count, string.Join('\n', plan.Skipped));
            var result = StorageDelete.Execute(plan, 0, Path.Combine(root, "Ledger"), CancellationToken.None);
            Assert.AreEqual(1, result.Completed, result.Details); Assert.IsFalse(Directory.Exists(folder)); CollectionAssert.AreEqual(new byte[] { 7 }, File.ReadAllBytes(keep));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task RecycleOwnedFolderVerifiesShellReceiptWithoutPermanentFallback()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "Selected")).FullName;
            File.WriteAllBytes(Path.Combine(folder, "owned.dat"), [1, 2]);
            var plan = StorageDelete.Preview([Entry(folder, true)], StorageDeleteMode.Recycle, CancellationToken.None);
            Assert.AreEqual(1, plan.Targets.Count, string.Join('\n', plan.Skipped));
            var result = await StorageDelete.ExecuteAsync(plan, 0, CancellationToken.None, Path.Combine(root, "Ledger"));
            Assert.AreEqual(1, result.Completed, result.Details); Assert.IsFalse(Directory.Exists(folder));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void SystemDescendantRejectsEntireFolderBeforeAnyEffect()
    {
        var root = SafeCleanerTests.CreateFixture();
        var protectedFile = Path.Combine(root, "system.dat");
        try
        {
            File.WriteAllBytes(protectedFile, [1]); File.SetAttributes(protectedFile, FileAttributes.System);
            var plan = StorageDelete.Preview([Entry(root, true)], StorageDeleteMode.Permanent, CancellationToken.None);
            Assert.AreEqual(0, plan.Targets.Count); Assert.AreEqual(1, plan.Skipped.Count); Assert.IsTrue(File.Exists(protectedFile));
        }
        finally { File.SetAttributes(protectedFile, FileAttributes.Normal); SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void RecyclingCallbackNeverAdmitsPermanentDeleteAndMapAreasMatchSizes()
    {
        Assert.IsFalse(StorageShellRecycle.RecyclingAllowed(0)); Assert.IsFalse(StorageShellRecycle.RecyclingAllowed(1)); Assert.IsTrue(StorageShellRecycle.RecyclingAllowed(0x80));
        var a = new StorageEntry(@"C:\Owned\a.dat", false, 10, DateTimeOffset.UtcNow, new("Review", "", true));
        var b = new StorageEntry(@"C:\Owned\b.dat", false, 20, DateTimeOffset.UtcNow, new("Review", "", true));
        var tiles = StorageTreemap.Layout([a, b], 40, 800, 200);
        Assert.AreEqual(3, tiles.Count); Assert.AreEqual(160000d, tiles.Sum(tile => tile.Bounds.Width * tile.Bounds.Height), .001);
        foreach (var tile in tiles) { Assert.AreEqual(tile.Bytes / 40d, tile.Bounds.Width * tile.Bounds.Height / 160000, .000001); }
    }
}

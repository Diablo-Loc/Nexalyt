using System.Collections;
using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class UninstallEvidenceIndexTests
{
    [TestMethod]
    public void ResidueQueriesCoverTheWholeIndexAndNeverChangeSelection()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            UninstallEvidenceIndex index;
            using (var builder = new UninstallEvidenceIndex.Builder(root))
            {
                for (var i = 0; i < 5002; i++) { builder.Append(@"C:\Owned\Data\owned-" + i + ".dat", i, DateTimeOffset.UnixEpoch, new(i % 2 == 0 ? "Review" : "Protected", "Owned", i % 2 == 0)); }
                index = builder.Seal(CancellationToken.None);
            }
            index.EnableBulkSelection(); index.SelectScope(null, true, CancellationToken.None);
            var chosen = index.SelectionCount;
            Assert.AreEqual(2501, index.QueryOrdinals("", "Có thể dọn", CancellationToken.None).Length);
            Assert.AreEqual(2501, index.QueryOrdinals("", "Giữ lại", CancellationToken.None).Length);
            Assert.AreEqual(chosen, index.QueryOrdinals("", "Đã chọn", CancellationToken.None).Length);
            var found = index.QueryOrdinals("owned-5000.dat", "Tất cả", CancellationToken.None);
            Assert.AreEqual(1, found.Length); Assert.AreEqual(5000, found[0]);
            var page = index.ReadQueryPage(found, 0, 100, CancellationToken.None);
            Assert.AreEqual(@"C:\Owned\Data\owned-5000.dat", page.Single().Path); Assert.IsTrue(page[0].Selected);
            Assert.AreEqual(0, index.QueryOrdinals("missing", "Tất cả", CancellationToken.None).Length);
            Assert.AreEqual(chosen, index.SelectionCount);
            index.SelectScope(null, false, CancellationToken.None);
            var narrowed = index.QueryOrdinals("owned-5000.dat", "All", CancellationToken.None);
            index.SelectQuery(narrowed, @"C:\Owned\Data", true, CancellationToken.None);
            Assert.AreEqual(1, index.SelectionCount); Assert.AreEqual(@"C:\Owned\Data\owned-5000.dat", index.Selected.Single().Path);
            Assert.IsFalse(index[0].Selected, "Selecting a filtered branch must not admit a hidden eligible file.");
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() => index.SelectQuery(narrowed, null, false, cancel.Token));
            Assert.AreEqual(1, index.SelectionCount);
            Assert.ThrowsExactly<OperationCanceledException>(() => index.QueryOrdinals("", "Đã chọn", cancel.Token));
            Assert.AreEqual(1, index.SelectionCount);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void BulkSelectionSpansAllPagesAndBranchSelectionCannotAdmitProtectedRows()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            UninstallEvidenceIndex index;
            using (var builder = new UninstallEvidenceIndex.Builder(root))
            {
                for (var i = 0; i < 5002; i++) { builder.Append(@"C:\Owned\Data\" + i + ".dat", i, DateTimeOffset.UnixEpoch, new("Review", "Owned", true)); }
                builder.Append(@"C:\Owned\Database\keep.dat", 9, DateTimeOffset.UnixEpoch, new("Protected", "Unverified", false));
                index = builder.Seal(CancellationToken.None);
            }
            index.SelectScope(null, true, CancellationToken.None);
            Assert.AreEqual(5002, index.SelectionCount);
            Assert.AreEqual(Enumerable.Range(0, 5002).Sum(i => (long)i), index.SelectionBytes);
            var snapshot = index.Selected;
            index.SelectScope(@"C:\Owned\Data", false, CancellationToken.None);
            Assert.AreEqual(0, index.SelectionCount); Assert.AreEqual(5002, snapshot.Count);
            Assert.AreEqual(@"C:\Owned\Data\5001.dat", snapshot[^1].Path);
            index.SelectScope(@"C:\Owned\Data", true, CancellationToken.None);
            Assert.IsTrue(index.ReadPage(5000, 3, CancellationToken.None).Take(2).All(row => row.Selected));
            Assert.IsFalse(index[5002].Selected);
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() => index.SelectScope(null, false, cancel.Token));
            Assert.AreEqual(5002, index.SelectionCount, "Cancelled changes cannot silently replace the whole selection.");
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    private static InstalledApplication App(string root) => new("Owned full-index fixture", "1", "Fixture", "Supplied") { EntryId = "CurrentUser|Registry64|OwnedFullIndex", InstallLocation = root };

    [TestMethod]
    public async Task MoreThan4096FilesAndSmallestResidueSurviveCheckpointAndCompleteReview()
    {
        var root = SafeCleanerTests.CreateFixture(); var evidence = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            for (var i = 0; i < 5001; i++) { File.WriteAllBytes(Path.Combine(root, $"owned-{i:D5}.dat"), [71]); }
            var smallest = Path.Combine(root, "smallest-đối-chiếu-😀.dat"); File.WriteAllBytes(smallest, []);
            var app = App(root);
            var baseline = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            Assert.AreEqual(5002, baseline.Before!.FileCount); Assert.AreEqual(5002, baseline.Before.Files.Count);
            Assert.IsInstanceOfType<UninstallEvidenceIndex>(baseline.Before.Files);
            UninstallCheckpoints.Save(baseline, ledger);
            var loaded = UninstallCheckpoints.Load(ledger)!;
            Assert.AreEqual(5002, loaded.Before!.Files.Count); Assert.IsFalse(loaded.Before.Partial);
            Assert.IsTrue(UninstallAnalysis.ResidueMatches(loaded, smallest, 0, new DateTimeOffset(File.GetLastWriteTimeUtc(smallest))));
            File.WriteAllText(Path.Combine(root, "new-after-baseline.dat"), "new");
            File.WriteAllText(Path.Combine(root, "owned-00000.dat"), "changed");
            var review = await UninstallAnalysis.ReviewCoreAsync(true, loaded, [], CancellationToken.None);
            Assert.AreEqual(5003, review.Files.Count); Assert.IsFalse(review.After!.Partial);
            var rows = review.Files.ToDictionary(row => Path.GetFileName(row.Path), StringComparer.OrdinalIgnoreCase);
            Assert.IsTrue(rows[Path.GetFileName(smallest)].CanSelect, "Small files outside the old largest-file sample must remain actionable.");
            Assert.IsFalse(rows["new-after-baseline.dat"].CanSelect); Assert.IsFalse(rows["owned-00000.dat"].CanSelect);
            Assert.AreEqual(5001, rows.Values.Count(row => row.CanSelect));
            rows[Path.GetFileName(smallest)].Selected = true;
            var resultIndex = (UninstallEvidenceIndex)review.Files;
            Assert.AreEqual(1, resultIndex.Selected.Count); Assert.AreEqual(smallest, resultIndex.Selected[0].Path);
            var page = resultIndex.ReadPage(4900, 100, CancellationToken.None);
            Assert.AreEqual(100, page.Length);
            CollectionAssert.AreEqual(Enumerable.Range(4900, 100).Select(i => resultIndex[i].Path).ToArray(), page.Select(row => row.Path).ToArray());
            Assert.AreSame(rows[Path.GetFileName(smallest)], resultIndex.ReadPage(Array.FindIndex(review.Files.Select(row => row.Path).ToArray(), path => path == smallest), 1, CancellationToken.None).Single(), "Selected identity survives page/cache retirement.");
            Assert.Throws<ArgumentOutOfRangeException>(() => resultIndex.ReadPage(0, 201, CancellationToken.None));
            Assert.IsTrue(File.Exists(smallest)); Assert.AreEqual(5003, Directory.GetFiles(root).Length, "Review/checkpoint never deletes application files.");
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(evidence); SafeCleanerTests.RemoveFixture(ledger); }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public async Task MissingOrCorruptNewestFullIndexNeverFallsBackToAnOlderCheckpoint(bool missing, bool order)
    {
        var root = SafeCleanerTests.CreateFixture(); var evidence = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            File.WriteAllText(Path.Combine(root, "owned.dat"), "owned"); var app = App(root);
            var first = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            UninstallCheckpoints.Save(first, ledger);
            var next = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            UninstallCheckpoints.Save(next, ledger);
            var receipt = ((UninstallEvidenceIndex)next.Before!.Files).Receipt;
            var path = Path.Combine(receipt.Root, (order ? receipt.Order : receipt.Data).ToString("N") + ".nxmaint");
            if (missing) { File.Delete(path); }
            else { using var file = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); file.Position = file.Length - 1; var value = file.ReadByte(); file.Position--; file.WriteByte((byte)(value ^ 1)); }
            Assert.Throws<IOException>(() => UninstallCheckpoints.Load(ledger));
            await Assert.ThrowsAsync<IOException>(() => UninstallAnalysis.ReviewCoreAsync(true, next, [], CancellationToken.None));
            Assert.IsTrue(File.Exists(Path.Combine(root, "owned.dat")));
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(evidence); SafeCleanerTests.RemoveFixture(ledger); }
    }

    [TestMethod]
    public async Task CancelledBaselineCannotAuthorizeResidueEvenWhenIndexedFactsMatch()
    {
        var root = SafeCleanerTests.CreateFixture(); var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            File.WriteAllText(Path.Combine(root, "owned.dat"), "owned"); var app = App(root);
            var baseline = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            var cancelled = baseline with { Before = baseline.Before! with { Cancelled = true } };
            var review = await UninstallAnalysis.ReviewCoreAsync(true, cancelled, [], CancellationToken.None);
            Assert.AreEqual(1, review.Files.Count); Assert.IsFalse(review.Files.Single().CanSelect);
            Assert.IsFalse(UninstallAnalysis.ResidueMatches(cancelled, Path.Combine(root, "owned.dat"), 5, new DateTimeOffset(File.GetLastWriteTimeUtc(Path.Combine(root, "owned.dat")))));
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(evidence); }
    }

    [STATestMethod]
    public void DiskBackedRowsKeepSelectionAcrossCacheEvictionAndPreserveExistingWpfCapabilities()
    {
        var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            UninstallEvidenceIndex index;
            using (var builder = new UninstallEvidenceIndex.Builder(evidence))
            {
                for (var i = 0; i < 5000; i++) { builder.Append(@"C:\Owned\" + i + ".dat", i, DateTimeOffset.UnixEpoch, new("Review", "Supplied actionable evidence", true)); }
                index = builder.Seal(CancellationToken.None);
            }
            var selected = index[0]; selected.Selected = true;
            for (var i = 1; i < 5000; i++) { _ = index[i]; }
            Assert.AreSame(selected, index[0]); Assert.AreEqual(1, index.Selected.Count);
            for (var i = 1; i <= 45; i++) { index[i].Selected = true; }
            Assert.AreEqual(40, index.Selected.Count, "Scan depth does not widen consent/backup batch scope.");
            var list = (IList)index; Assert.IsTrue(list.IsReadOnly); Assert.IsTrue(list.IsFixedSize);
            var view = System.Windows.Data.CollectionViewSource.GetDefaultView(index); Assert.IsTrue(view.CanSort); Assert.IsTrue(view.CanFilter); Assert.IsTrue(view.CanGroup);
            Assert.IsTrue(view.MoveCurrentToPosition(4999)); Assert.AreEqual(@"C:\Owned\4999.dat", ((StorageEntry)view.CurrentItem).Path);
            Assert.AreEqual(5000, UninstallEvidenceIndex.Open(index.Receipt).Count);
        }
        finally { SafeCleanerTests.RemoveFixture(evidence); }
    }

    [TestMethod]
    public void QuotaAndCancellationRejectUncommittedEvidenceWithoutDroppingRows()
    {
        var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            using var builder = new UninstallEvidenceIndex.Builder(evidence, 65536L * 8 + 1500);
            var count = 0;
            Assert.ThrowsExactly<StorageIndexLimitException>(() =>
            {
                for (var i = 0; i < 100; i++) { builder.Append(@"C:\Owned\" + i + ".dat", 1, DateTimeOffset.UnixEpoch); count++; }
            });
            Assert.IsTrue(count > 0 && count < 100);
            using var stop = new CancellationTokenSource(); stop.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() => builder.Seal(stop.Token));
            Assert.ThrowsExactly<IOException>(() => builder.Seal(CancellationToken.None));
            Assert.IsTrue(Directory.EnumerateFiles(evidence, "*.nxmaint").Any(), "Incomplete metadata evidence is preserved, never silently used as a complete index.");
        }
        finally { SafeCleanerTests.RemoveFixture(evidence); }
    }

    [TestMethod]
    public void AuthenticatedRowsPreserveAllUtf16NameUnitsAndRejectChangedFacts()
    {
        var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            var path = @"C:\Owned\raw-" + '\ud800' + ".dat"; UninstallEvidenceIndex index;
            using (var builder = new UninstallEvidenceIndex.Builder(evidence)) { builder.Append(path, 17, DateTimeOffset.UnixEpoch); index = builder.Seal(CancellationToken.None); }
            Assert.AreEqual(path, index[0].Path); Assert.IsTrue(index.Matches(path, 17, DateTimeOffset.UnixEpoch));
            Assert.IsFalse(index.Matches(path, 18, DateTimeOffset.UnixEpoch));
            Assert.IsFalse(index.Matches(path, 17, DateTimeOffset.UnixEpoch.AddSeconds(1)));
            Assert.IsFalse(index.Matches(@"C:\Owned\unknown.dat", 17, DateTimeOffset.UnixEpoch));
        }
        finally { SafeCleanerTests.RemoveFixture(evidence); }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OnlyVerifiedCurrentTransientMetadataIsRetiredOnModelClose(bool corrupt)
    {
        var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            UninstallEvidenceIndex baseline, result;
            using (var builder = new UninstallEvidenceIndex.Builder(evidence)) { builder.Append(@"C:\Owned\before.dat", 1, DateTimeOffset.UnixEpoch); baseline = builder.Seal(CancellationToken.None); }
            using (var builder = new UninstallEvidenceIndex.Builder(evidence)) { builder.Append(@"C:\Owned\after.dat", 1, DateTimeOffset.UnixEpoch); result = builder.Seal(CancellationToken.None); }
            var control = Path.Combine(evidence, "owned-control.txt"); File.WriteAllText(control, "keep");
            var original = Path.Combine(evidence, baseline.Receipt.Data.ToString("N") + ".nxmaint");
            var transient = Path.Combine(evidence, result.Receipt.Data.ToString("N") + ".nxmaint");
            UninstallEvidenceIndex.Open(baseline.Receipt).ReleaseTransient(); Assert.IsTrue(File.Exists(original), "Loaded historical metadata is never a transient deletion authority.");
            result.MakeTransient();
            if (corrupt) { File.AppendAllText(transient, "owned corruption"); }
            var model = new MaintenanceViewModel();
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(MaintenanceViewModel).GetField("_uninstallReview", flags)!.SetValue(model, new UninstallReview(true, true, true, null, result, [], "Supplied"));
            typeof(MaintenanceViewModel).GetMethod("UninstallNotify", flags)!.Invoke(model, null);
            model.Dispose();
            Assert.AreEqual(corrupt, File.Exists(transient));
            Assert.IsTrue(File.Exists(original)); Assert.AreEqual("keep", File.ReadAllText(control));
        }
        finally { SafeCleanerTests.RemoveFixture(evidence); }
    }
}

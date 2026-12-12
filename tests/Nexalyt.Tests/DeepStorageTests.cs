using System.IO;
using System.Security.Cryptography;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class DeepStorageTests
{
    private static readonly string[] BadgeCategories = ["Recommended", "Safe", "Review", "Protected"];
    [STATestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FilterChangeMustNotStealAnActiveDeletePreviewCancellation(bool cancel)
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            using var model = new MaintenanceViewModel();
            var folder = Directory.CreateDirectory(Path.Combine(root, "Selected")).FullName;
            var index = new StorageScanIndex(); var now = DateTimeOffset.UtcNow; index.SetRoots([root]);
            for (var i = 0; i < 1000; i++)
            {
                var path = Path.Combine(folder, "owned-" + i + ".dat"); File.WriteAllText(path, "owned");
                index.Append(path, 5, File.GetLastWriteTimeUtc(path), 0);
            }
            var selected = new StorageEntry(folder, true, 5000, now, new("Review", "Owned preview-only fixture", true)) { Selected = true };
            var snapshot = new StorageScanResult(now, [root], [], [selected], 1001, 1000, 5000, 0, false, false, "", TimeSpan.Zero, []);
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            foreach (var name in new[] { "_deepResult", "_deepInventory" }) { typeof(MaintenanceViewModel).GetField(name, flags)!.SetValue(model, snapshot); }
            typeof(MaintenanceViewModel).GetField("_deepIndex", flags)!.SetValue(model, index);
            // Supplied journal readiness admits metadata preview only; no execution/journal write.
            typeof(MaintenanceViewModel).GetField("_journalAvailable", flags)!.SetValue(model, true);
            model.SelectStorage(selected);
            var preview = model.PreviewStorageDeleteAsync();
            var cancelField = typeof(MaintenanceViewModel).GetField("_scan", flags)!;
            var previewCancellation = cancelField.GetValue(model);
            Assert.IsFalse(preview.IsCompleted, "The owned folder must keep preview active for the overlap check.");
            Assert.IsFalse(model.CanDeepEditQuery); Assert.IsTrue(model.CanDeepCancel);
            model.DeepSearch = "owned";
            model.DeepCategory = "Review"; model.DeepOrder = 2;
            ProductExperienceTests.PumpFixtureTask(model.RefreshDeepQueryAsync());
            var cancellationWasReplaced = !ReferenceEquals(previewCancellation, cancelField.GetValue(model));
            Assert.AreEqual("", model.DeepSearch); Assert.AreEqual("Tất cả", model.DeepCategory); Assert.AreEqual(0, model.DeepOrder);
            if (cancel)
            {
                model.CancelDeep();
                Assert.IsTrue(((CancellationTokenSource)previewCancellation!).IsCancellationRequested);
            }
            var query = (Task?)typeof(MaintenanceViewModel).GetField("_deepQueryTask", flags)!.GetValue(model);
            ProductExperienceTests.PumpFixtureTask(preview);
            if (query is not null) { ProductExperienceTests.PumpFixtureTask(query); }
            if (cancel) { Assert.IsNull(preview.Result); }
            else { Assert.HasCount(1, preview.Result!.Targets, "Owned preview must succeed for the race to be relevant."); }
            Assert.AreEqual(1000, Directory.GetFiles(folder).Length, "Preview/filter must never delete fixture content.");
            Assert.IsFalse(cancellationWasReplaced, "A filter query replaced the cancellation source of an active deletion preview.");
            Assert.IsTrue(model.CanDeepEditQuery); Assert.IsTrue(model.CanDeepStart); Assert.IsFalse(model.CanDeepCancel);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public async Task MapLocateKeepsGlobalPageOrderAndCanReturnToPreviousPage(int order)
    {
        using var index = new StorageScanIndex(); var now = DateTimeOffset.UtcNow;
        const string root = @"C:\Owned"; index.SetRoots([root]);
        var entries = Enumerable.Range(0, 1000).Select(i => new StorageEntry(root + "\\" + i.ToString("D4", System.Globalization.CultureInfo.InvariantCulture) + ".dat", false, i % 17, now.AddMinutes(i % 13), new("Review", "Supplied", true))).ToArray();
        foreach (var row in entries.Reverse()) { index.Append(row.Path, row.Bytes, row.Modified, 0); }
        var sorted = (order switch { 1 => entries.OrderBy(row => row.Bytes), 2 => entries.OrderBy(_ => 0L), 3 => entries.OrderByDescending(row => row.Modified.UtcTicks), _ => entries.OrderByDescending(row => row.Bytes) }).ThenBy(row => row.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var rank in new[] { 0, 199, 200, 450, 999 })
        {
            var page = await index.QueryAsync("*.dat", "Review", "files", order, null, CancellationToken.None, root, locate: sorted[rank]);
            Assert.AreEqual(rank / 200, page.LocatedPage);
            CollectionAssert.AreEqual(sorted.Skip(rank / 200 * 200).Take(200).Select(row => row.Path).ToArray(), page.Files.Select(row => row.Path).ToArray());
            Assert.AreEqual(rank / 200 < 4, page.HasMore); Assert.AreEqual(1000L, page.Matches);
            if (page.HasMore)
            {
                var next = await index.QueryAsync("*.dat", "Review", "files", order, page.Files[^1], CancellationToken.None, root);
                Assert.AreEqual(sorted[(rank / 200 + 1) * 200].Path, next.Files[0].Path);
            }
            if (rank >= 200)
            {
                var previous = await index.QueryAsync("*.dat", "Review", "files", order, null, CancellationToken.None, root, locate: page.Files[0], locateOffset: -1);
                CollectionAssert.AreEqual(sorted.Skip((rank / 200 - 1) * 200).Take(200).Select(row => row.Path).ToArray(), previous.Files.Select(row => row.Path).ToArray());
            }
        }
        var missing = await index.QueryAsync("no-match", "Review", "files", order, null, CancellationToken.None, root, locate: sorted[450]);
        Assert.IsNull(missing.LocatedPage); Assert.AreEqual(0, missing.Files.Count);
    }

    [STATestMethod]
    public void MapFocusMovesActualListAcrossPagesWithoutChangingFiltersOrCheckingDelete()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var index = new StorageScanIndex(); var now = DateTimeOffset.UtcNow;
        const string root = @"C:\Owned"; index.SetRoots([root]);
        var entries = Enumerable.Range(0, 650).Select(i => new StorageEntry(root + "\\owned-" + i + ".dat", false, i + 1, now, new("Review", "Supplied", true))).ToArray();
        foreach (var row in entries) { index.Append(row.Path, row.Bytes, row.Modified, 0); }
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var snapshot = new StorageScanResult(now, [root], [], [], 650, 650, entries.Sum(row => row.Bytes), 0, false, false, "", TimeSpan.Zero, []);
        foreach (var name in new[] { "_deepResult", "_deepInventory" }) { typeof(MaintenanceViewModel).GetField(name, flags)!.SetValue(model, snapshot); }
        typeof(MaintenanceViewModel).GetField("_deepIndex", flags)!.SetValue(model, index);
        var view = new DeepStorageView(model, () => []);
        ((System.Windows.Controls.RadioButton)view.FindName("StorageFilesMode")).IsChecked = true;
        model.DeepSearch = "*.dat";
        ProductExperienceTests.PumpFixtureTask(model.RefreshDeepQueryAsync());
        var target = entries[149]; // rank500 in descending size, page3.
        ProductExperienceTests.PumpFixtureTask(view.FocusStorageMapEntryAsync(target));
        var table = (System.Windows.Controls.DataGrid)view.FindName("DeepStorageViewTable1");
        Assert.AreEqual(target.Path, ((StorageDisplayRow)table.SelectedItem).Path);
        Assert.AreEqual("*.dat", model.DeepSearch); Assert.StartsWith("3 / 4", model.DeepPageLabel);
        Assert.AreEqual(0, model.DeepSelection.Count); Assert.IsTrue(model.CanDeepPrevious); Assert.IsTrue(model.CanDeepNext);
        ProductExperienceTests.PumpFixtureTask(model.PreviousDeepPageAsync());
        Assert.StartsWith("2 / 4", model.DeepPageLabel); Assert.AreEqual(entries[449].Path, model.DeepBrowseRows[0].Path);
        ProductExperienceTests.PumpFixtureTask(model.PreviousDeepPageAsync());
        Assert.StartsWith("1 / 4", model.DeepPageLabel); Assert.IsFalse(model.CanDeepPrevious);
    }

    [STATestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeleteOutcomeDiscardsOldMapRowsAndVisibleChecksUntilRescan(bool changeAfterPreview)
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "Selected")).FullName;
            var file = Path.Combine(folder, "owned.dat"); File.WriteAllText(file, "owned");
            var keep = Path.Combine(root, "keep.dat"); File.WriteAllText(keep, "untouched");
            using var model = new MaintenanceViewModel { DeepTreeMode = true };
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(MaintenanceViewModel).GetField("_journalAvailable", flags)!.SetValue(model, true);
            ProductExperienceTests.PumpFixtureTask(model.StartDeepRootsAsync([root]));
            var view = new DeepStorageView(model, () => []);
            model.PropertyChanged += (_, args) => typeof(DeepStorageView).GetMethod("StorageModelChanged", flags)!.Invoke(view, [model, args]);
            var tree = (System.Windows.Controls.TreeView)view.FindName("StorageTree");
            var top = (StorageTreeRow)tree.Items[0];
            ProductExperienceTests.PumpFixtureTask((Task)typeof(DeepStorageView).GetMethod("LoadStorageTreeAsync", flags)!.Invoke(view, [top, false])!);
            var selected = top.Children.Single(row => row.Path == folder); selected.Selected = true;
            var preview = model.PreviewStorageDeleteAsync(StorageDeleteMode.Permanent); ProductExperienceTests.PumpFixtureTask(preview);
            Assert.HasCount(1, preview.Result!.Targets);
            if (changeAfterPreview) { File.WriteAllText(Path.Combine(folder, "new.dat"), "changed"); }
            ProductExperienceTests.PumpFixtureTask(model.ExecuteStorageDeleteAsync(preview.Result, 0, Path.Combine(root, "Ledger")));
            Assert.AreEqual(changeAfterPreview, Directory.Exists(folder)); Assert.AreEqual("untouched", File.ReadAllText(keep));
            Assert.IsTrue(model.DeepNeedsRescan); Assert.IsFalse(model.CanDeepPreview); Assert.IsTrue(model.CanDeepStart);
            Assert.AreEqual(0, model.DeepSelection.Count); Assert.IsFalse(selected.Selected);
            Assert.AreEqual(0, model.DeepBrowseRows.Count); Assert.AreEqual(0, model.DeepMapNodes.Count); Assert.AreEqual(0, tree.Items.Count);
            Assert.Contains("Quét lại", model.DeepStatus);
            Assert.Contains("Quét lại", ((System.Windows.Controls.TextBlock)view.FindName("StorageSelected")).Text);
            Assert.Contains("Kết quả cũ", ((System.Windows.Controls.TextBlock)view.FindName("StorageEmpty")).Text);
            Assert.IsFalse(((System.Windows.Controls.Button)view.FindName("StorageDeleteButton")).IsEnabled);
            ProductExperienceTests.PumpFixtureTask(model.StartDeepRootsAsync([root]));
            Assert.IsFalse(model.DeepNeedsRescan); Assert.IsTrue(model.CanDeepEditQuery);
            Assert.IsTrue(model.DeepBrowseRows.Any(row => row.Path == folder) == changeAfterPreview);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [STATestMethod]
    public void FileAssessmentBadgesRenderGeometryAndReadableVietnameseSeparately()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var now = DateTimeOffset.UtcNow;
        var entries = BadgeCategories.Select((category, i) => new StorageEntry(@"C:\Supplied\file" + i + ".tmp", false, 100, now, new(category, "Supplied badge reason", category != "Protected"))).ToArray();
        var snapshot = new StorageScanResult(now, [@"C:\Supplied"], entries, [], 4, 4, 400, 0, false, false, "", TimeSpan.Zero, []);
        typeof(MaintenanceViewModel).GetField("_deepResult", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(model, snapshot);
        var view = new DeepStorageView(model, () => []);
        ((System.Windows.Controls.RadioButton)view.FindName("StorageFilesMode")).IsChecked = true;
        var window = new System.Windows.Window { Content = view, Width = 1200, Height = 800 };
        static IEnumerable<System.Windows.DependencyObject> Visuals(System.Windows.DependencyObject root)
        {
            for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            { var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i); yield return child; foreach (var descendant in Visuals(child)) { yield return descendant; } }
        }
        try
        {
            window.Show(); window.UpdateLayout();
            var table = (System.Windows.Controls.DataGrid)view.FindName("DeepStorageViewTable1");
            foreach (var item in table.Items.Cast<StorageDisplayRow>())
            {
                var cell = table.Columns[4].GetCellContent(item)!;
                Assert.IsNotNull(cell);
                var visuals = Visuals(cell).ToArray();
                Assert.AreEqual(1, visuals.OfType<System.Windows.Shapes.Path>().Count(path => path.Data is not null), "Icons must be vector paths, never geometry converted into icon-font text.");
                var label = visuals.OfType<System.Windows.Controls.TextBlock>().Single();
                Assert.AreEqual(StorageCategoryConverter.Label(item.Category), label.Text);
                Assert.AreEqual("Segoe UI", label.FontFamily.Source);
                Assert.AreEqual("Supplied badge reason", label.ToolTip);
                Assert.IsTrue(label.ActualWidth > 30); Assert.IsTrue(label.ActualWidth < cell.ActualWidth);
            }
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); bitmap.Render(view);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            var picture = Path.Combine(Path.GetTempPath(), "Nexalyt-AssessmentBadges-" + Guid.NewGuid().ToString("N") + ".png");
            using var output = new FileStream(picture, FileMode.CreateNew, FileAccess.Write); encoder.Save(output); Console.WriteLine("Supplied-data badge capture: " + picture);
        }
        finally { window.Content = null; window.Close(); }
    }
    [TestMethod]
    public void PolicyContainmentOptimizationPreservesExactBoundarySemantics()
    {
        string[] paths = ["", @"C:", @"C:\", @"c:\Users", @"C:\Users\", @"C:\Users\A", @"C:\UsersElse", @"C:\Users\..\Other", @"\\server\share", "\\", @"D:\Ảnh\Tệp", @"D:\ảnh", @"C:\Users\\A"];
        foreach (var path in paths)
        {
            foreach (var root in paths)
            {
                var same = path.TrimEnd(Path.DirectorySeparatorChar).Equals(root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
                var within = same || path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                Assert.AreEqual(same, StorageDeletionPolicy.Same(path, root)); Assert.AreEqual(within, StorageDeletionPolicy.Within(path, root));
            }
        }
    }
    [TestMethod]
    public void QueryParentMemoMatchesFullAssessmentForValidAmbiguousAndProtectedPaths()
    {
        var now = DateTimeOffset.UtcNow; var context = new StorageDeletionPolicy.QueryContext();
        var parents = new[] { @"C:\Owned", @"C:\", @"C:\pagefile.sys", @"C:\UsersElse", @"C:\Owned\..\Other", @"C:\Owned\\More", @"C:\BAD~1", @"\\server\share\folder", Environment.SystemDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh"), SafeCleaner.Root("Temp tài khoản") };
        foreach (var parent in parents)
        {
            foreach (var name in new[] { "data.pak", "old.tmp", "bad~1.tmp", ".ssh", "Windows", "file.dll", "Änh.cache", "bad.", "pagefile.sys" })
            {
                var path = parent.TrimEnd('\\') + "\\" + name;
                foreach (var attributes in new[] { (FileAttributes)0, FileAttributes.System, FileAttributes.ReparsePoint, FileAttributes.ReadOnly, FileAttributes.Encrypted, FileAttributes.Offline })
                {
                    foreach (var age in new[] { 0, 8, 31 })
                    { Assert.AreEqual(StorageDeletionPolicy.Assess(path, false, attributes, now.AddDays(-age), now).Category, context.Category(path, attributes, now.AddDays(-age), now), path); }
                }
            }
        }
        for (var i = 0; i < 5000; i++)
        { var path = @"C:\Owned\branch" + i + @"\file.dat"; Assert.AreEqual("Review", context.Category(path, 0, now, now)); }
        Assert.AreEqual("Review", context.Category(@"C:\Owned\file.dat", 0, now, now), "Eviction must preserve results.");
    }
    [TestMethod]
    public async Task EveryAssessmentFilterAndMapUseOnlyMatchingFilesAcrossPages()
    {
        using var index = new StorageScanIndex(); var now = DateTimeOffset.UtcNow;
        var temp = SafeCleaner.Root("Temp tài khoản");
        var review = @"C:\Owned\game.pak";
        index.Append(review, 1000, now, 0);
        index.Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "owned.dll"), 2000, now, 0);
        index.Append(Path.Combine(temp, "OwnedFilter", "old.tmp"), 30, now.AddDays(-35), 0);
        index.Append(Path.Combine(temp, "OwnedFilter", "week.cache"), 8, now.AddDays(-9), 0);
        foreach (var sample in new[] { ("Review", 1000L), ("Protected", 2000L), ("Recommended", 30L), ("Safe", 8L) })
        {
            var page = await index.QueryAsync("", sample.Item1, "files", 0, null, CancellationToken.None);
            Assert.AreEqual(1L, page.Matches, sample.Item1);
            Assert.IsTrue(page.Files.All(file => file.Category == sample.Item1));
            Assert.AreEqual(sample.Item2, page.ObservedBytes);
            Assert.AreEqual(sample.Item2, page.MapNodes.Sum(node => node.Bytes), "Map must be filtered too.");
            Assert.AreEqual(sample.Item1 == "Review" ? 4L : 0L, index.LastAssessmentEvaluations, "Changing category must reuse immutable metadata labels.");
        }
        var missing = await index.QueryAsync("no-such-file", "Recommended", "files", 0, null, CancellationToken.None);
        Assert.AreEqual(0, missing.Files.Count); Assert.AreEqual(0, missing.MapNodes.Count);
        var wildcard = await index.QueryAsync("*.pak", "Tất cả", "files", 0, null, CancellationToken.None);
        Assert.AreEqual(review, wildcard.Files.Single().Path); Assert.AreEqual(1000L, wildcard.MapNodes.Sum(node => node.Bytes));
        index.Append(@"C:\Owned\later.zip", 3, now, 0);
        await index.QueryAsync("", "Review", "files", 0, null, CancellationToken.None);
        Assert.AreEqual(1L, index.LastAssessmentEvaluations, "Only appended metadata needs a new label.");
        typeof(StorageScanIndex).GetField("_assessmentExpires", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(index, now.AddSeconds(-1));
        await index.QueryAsync("", "Review", "files", 0, null, CancellationToken.None);
        Assert.AreEqual(5L, index.LastAssessmentEvaluations, "Expired labels must be recomputed.");
        var context = new StorageDeletionPolicy.QueryContext();
        foreach (var path in new[] { review, Path.Combine(temp, "OwnedFilter", "old.tmp"), Environment.SystemDirectory })
        {
        foreach (var flags in new[] { (FileAttributes)0, FileAttributes.System, FileAttributes.ReadOnly, FileAttributes.ReparsePoint })
        { Assert.AreEqual(StorageDeletionPolicy.Assess(path, false, flags, now.AddDays(-35), now), StorageDeletionPolicy.Assess(path, false, flags, now.AddDays(-35), now, context)); }
        }
    }
    [STATestMethod]
    public void FilterSwitchImmediatelyClearsOldRowsAndReturnsToTreeWithoutStaleFilters()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel();
        var index = new StorageScanIndex(); var now = DateTimeOffset.UtcNow;
        const string root = @"C:\Owned";
        index.SetRoots([root]); index.Append(root, 0, now, FileAttributes.Directory); index.Append(root + @"\game.pak", 77, now, 0);
        var snapshot = new StorageScanResult(now, [root], [], [], 2, 1, 77, 0, false, false, "", TimeSpan.Zero, []);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (var name in new[] { "_deepResult", "_deepInventory" }) { typeof(MaintenanceViewModel).GetField(name, flags)!.SetValue(model, snapshot); }
        typeof(MaintenanceViewModel).GetField("_deepIndex", flags)!.SetValue(model, index);
        var view = new DeepStorageView(model);
        var category = (System.Windows.Controls.ComboBox)view.FindName("StorageCategory");
        foreach (var item in category.Items.OfType<System.Windows.Controls.ComboBoxItem>().Where(item => item.Tag is string tag && tag != "Tất cả"))
        { Assert.AreEqual(StorageCategoryConverter.Label((string)item.Tag), item.Content, "Filter and assessment badge names must agree."); }
        var pendingBranch = model.ReadDeepBranchAsync(root);
        category.SelectedIndex = 1;
        Assert.IsTrue(model.DeepQueryRunning); Assert.IsFalse(model.CanDeepPreview);
        ProductExperienceTests.PumpFixtureTask(pendingBranch);
        Assert.AreEqual(!model.DeepQueryRunning && model.CanManage, model.CanDeepStart, "An earlier branch read must not re-enable scanning while the filter query is pending.");
        typeof(DeepStorageView).GetMethod("RefreshStoragePresentation", flags)!.Invoke(view, null);
        var table = (System.Windows.Controls.DataGrid)view.FindName("DeepStorageViewTable1");
        Assert.AreEqual(0, table.Items.Count, "Never display the prior unfiltered rows while querying.");
        ProductExperienceTests.PumpFixtureTask(model.RefreshDeepQueryAsync());
        typeof(DeepStorageView).GetMethod("RefreshStoragePresentation", flags)!.Invoke(view, null);
        Assert.AreEqual(0, table.Items.Count, "An empty filtered result must not fall back to the scan sample.");
        Assert.IsTrue(((System.Windows.Controls.RadioButton)view.FindName("StorageFilesMode")).IsChecked);
        ((System.Windows.Controls.RadioButton)view.FindName("StorageTreeMode")).IsChecked = true;
        ProductExperienceTests.PumpFixtureTask(model.RefreshDeepQueryAsync());
        Assert.AreEqual("Tất cả", model.DeepCategory); Assert.AreEqual("", model.DeepSearch); Assert.IsTrue(model.DeepTreeMode);
        typeof(DeepStorageView).GetMethod("RefreshStoragePresentation", flags)!.Invoke(view, null);
        Assert.AreEqual(System.Windows.Visibility.Visible, ((System.Windows.FrameworkElement)view.FindName("StorageTree")).Visibility);
    }
    [TestMethod]
    public async Task BranchCheckpointsAvoidUnrelatedReadsAndRemainExactAfterAppend()
    {
        using var index = new StorageScanIndex(); var now = DateTimeOffset.UtcNow; const string root = @"C:\Owned";
        index.SetRoots([root]); index.Append(root, 0, now, FileAttributes.Directory);
        index.Append(root + @"\A", 0, now, FileAttributes.Directory);
        for (var i = 0; i < 3000; i++) { index.Append(root + @"\A\f" + i + ".zip", 1, now, 0); }
        index.Append(root + @"\B", 0, now, FileAttributes.Directory); index.Append(root + @"\B\one.tiff", 7, now, 0);
        var page = await index.BrowseAsync([root], root + @"\B", 0, null, CancellationToken.None);
        Assert.AreEqual(7L, page.ObservedBytes); Assert.AreEqual(2L, index.LastReadRecords);
        var cached = await index.BrowseAsync([root], root + @"\B", 0, null, CancellationToken.None, includeMap: false);
        Assert.AreEqual(7L, cached.ObservedBytes); Assert.AreEqual(0L, index.LastReadRecords);
        index.Append(root + @"\A\later.dat", 11, now, 0);
        var appended = await index.BrowseAsync([root], root + @"\A", 0, null, CancellationToken.None);
        Assert.AreEqual(3011L, appended.ObservedBytes); Assert.AreEqual(3001L, appended.ObservedFiles);
        var found = await index.QueryAsync("later.dat", "Tất cả", "files", 0, null, CancellationToken.None, root + @"\A");
        Assert.AreEqual(11L, found.Files.Single().Bytes);
    }
    [TestMethod]
    public async Task HierarchicalMapReachesFilesInsideFoldersAndAccountsForEveryObservedByte()
    {
        using var index = new StorageScanIndex(); var now = DateTimeOffset.UtcNow; const string root = @"C:\Owned";
        index.SetRoots([root]); index.Append(root, 0, now, FileAttributes.Directory);
        foreach (var group in new[] { "Images", "Archives", "Videos" })
        {
            var directory = root + "\\" + group; index.Append(directory, 0, now, FileAttributes.Directory);
            for (var i = 0; i < 2000; i++) { index.Append(directory + "\\f" + i + (group == "Images" ? ".tiff" : group == "Archives" ? ".zip" : ".mp4"), i + 1, now, 0); }
        }
        var page = await index.BrowseAsync([root], root, 0, null, CancellationToken.None);
        Assert.AreEqual(3, page.Files.Count); Assert.AreEqual(page.ObservedBytes, page.MapNodes.Sum(node => node.Bytes));
        var cells = StorageTreemap.Hierarchy(page.MapNodes, 1200, 320);
        Assert.IsTrue(cells.Count > 200, "The map must show descendant files, not only the three top-level folder rectangles.");
        Assert.AreEqual(1200d * 320, cells.Sum(cell => cell.Bounds.Width * cell.Bounds.Height), .01);
        Assert.IsTrue(cells.Any(cell => cell.Node.Entry is { Directory: false }));
        Assert.IsTrue(cells.Any(cell => cell.Node.Aggregate && cell.Node.Entry is null), "Unshown small files must be explicit non-deletable groups.");
        Assert.IsTrue(cells.All(cell => cell.Bounds.X >= 0 && cell.Bounds.Right <= 1200.001 && cell.Bounds.Bottom <= 320.001));
    }
    [STATestMethod]
    public void MapAboveSingleTreeStaysInsideCompactAndScaledWorkspaces()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel();
        var sampleEntry = new StorageEntry(@"C:\Owned\sample.zip", false, 100, DateTimeOffset.UtcNow, new("Review", "Supplied", true));
        var supplied = new StorageScanResult(DateTimeOffset.UtcNow, [@"C:\Owned"], [sampleEntry], [], 1, 1, 100, 0, false, false, "", TimeSpan.Zero, []);
        typeof(MaintenanceViewModel).GetField("_deepResult", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(model, supplied);
        foreach (var sample in new[] { (1280d, 800d, 1d), (960d, 650d, 1d), (720d, 600d, 1d), (560d, 420d, 1d), (440d, 320d, 1d), (1280d, 800d, 1.5d), (960d, 800d, 1.25d) })
        {
            var view = new DeepStorageView(model) { LayoutTransform = new System.Windows.Media.ScaleTransform(sample.Item3, sample.Item3) };
            var size = new System.Windows.Size(sample.Item1, sample.Item2); view.Measure(size); view.Arrange(new System.Windows.Rect(size)); view.UpdateLayout(); view.ArrangeStorageWorkspace(); view.UpdateLayout();
            var map = (System.Windows.Controls.Canvas)view.FindName("StorageMapCanvas");
            var treeArea = (System.Windows.FrameworkElement)view.FindName("StorageDataArea");
            var delete = (System.Windows.FrameworkElement)view.FindName("StorageDeleteButton");
            var mp = map.TranslatePoint(new(), view); var tp = treeArea.TranslatePoint(new(), view); var dp = delete.TranslatePoint(new(), view);
            var mapArea = (System.Windows.FrameworkElement)view.FindName("StorageMapArea");
            if (mapArea.Visibility == System.Windows.Visibility.Visible)
            {
                Assert.IsTrue(map.ActualHeight > 0 && map.ActualWidth > 0);
                Assert.IsTrue(mp.Y + map.ActualHeight <= tp.Y, "Map must stay above the single tree/list workspace.");
            }
            Assert.IsTrue(treeArea.ActualHeight >= 40, $"Tree height {treeArea.ActualHeight}, sample {sample}.");
            Assert.IsTrue(dp.X >= 0 && dp.X + delete.ActualWidth <= view.ActualWidth + 1, $"Delete action clipped in {sample}.");
            Assert.IsTrue(dp.Y + delete.ActualHeight <= view.ActualHeight + 1, $"Delete action below viewport in {sample}.");
        }
    }
    [STATestMethod]
    public void EveryExpandedLevelKeepsSelectionAndWholeFolderPreview()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var leaf = root;
            for (var i = 0; i < 24; i++) { leaf = Directory.CreateDirectory(Path.Combine(leaf, "d" + i)).FullName; }
            var file = Path.Combine(leaf, "owned-image.tiff"); File.WriteAllBytes(file, [7, 8, 9]);
            using var model = new MaintenanceViewModel { DeepTreeMode = true };
            typeof(MaintenanceViewModel).GetField("_journalAvailable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(model, true);
            ProductExperienceTests.PumpFixtureTask(model.StartDeepRootsAsync([root]));
            StorageDeletePlan? preview = null;
            var view = new DeepStorageView(model, confirmStorage: plan => { preview = plan; return false; });
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(DeepStorageView).GetMethod("RefreshStoragePresentation", flags)!.Invoke(view, null);
            var tree = (System.Windows.Controls.TreeView)view.FindName("StorageTree"); var row = (StorageTreeRow)tree.Items[0];
            for (var i = 0; i < 25; i++)
            {
                ProductExperienceTests.PumpFixtureTask((Task)typeof(DeepStorageView).GetMethod("LoadStorageTreeAsync", flags)!.Invoke(view, [row, false])!);
                Assert.AreEqual(1, row.Children.Count); row = row.Children[0];
            }
            Assert.AreEqual(file, row.Path); row.Selected = true;
            Assert.AreEqual(file, model.DeepSelection.Single().Path);
            ProductExperienceTests.PumpFixtureTask(view.DeleteStorageSelectionAsync());
            Assert.IsNotNull(preview); Assert.AreEqual(file, preview.Targets.Single().Path); Assert.IsTrue(File.Exists(file));
            row.Selected = false; var top = (StorageTreeRow)tree.Items[0]; top.Children[0].Selected = true;
            ProductExperienceTests.PumpFixtureTask(view.DeleteStorageSelectionAsync());
            Assert.AreEqual(25, preview.Targets.Single().Entries.Count); Assert.AreEqual(3L, preview.Targets.Single().Bytes);
            Assert.IsTrue(File.Exists(file)); Assert.AreEqual(0d, row.ChildrenIndent.Left, "Deep indentation must not consume the entire row.");
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void MapColorMeaningStaysSeparateFromDeletionEligibility()
    {
        var image = new StorageEntry(@"C:\Owned\image.tiff", false, 25, DateTimeOffset.UtcNow, new("Review", "Personal image", true));
        var archive = new StorageEntry(@"C:\Owned\backup.zip", false, 75, DateTimeOffset.UtcNow, new("Review", "Personal archive", true));
        Assert.AreNotEqual(StorageAppearance.MapColor(image, 0, 100), StorageAppearance.MapColor(archive, 0, 100));
        Assert.AreEqual(StorageAppearance.MapColor(image, 2, 100), StorageAppearance.MapColor(archive, 2, 100));
        Assert.AreNotEqual(StorageAppearance.MapColor(image, 1, 100), StorageAppearance.MapColor(new(@"C:\Owned\tiny.bin", false, 1, DateTimeOffset.UtcNow, new("Review", "", true)), 1, 100));
        Assert.AreEqual("Review", image.Category); Assert.IsTrue(image.CanSelect);
    }
    [STATestMethod]
    public void ExternalClearUpdatesTheActualTreeCheckboxAndTinySizesStayExact()
    {
        var entry = new StorageEntry(@"C:\Owned\one.dat", false, 1, DateTimeOffset.UtcNow, new("Review", "Owned", true));
        using var row = new StorageTreeRow(entry);
        var check = new System.Windows.Controls.CheckBox();
        check.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding(nameof(StorageTreeRow.Selected)) { Source = row, Mode = System.Windows.Data.BindingMode.TwoWay });
        row.Selected = true; Assert.IsTrue(check.IsChecked);
        entry.Selected = false; Assert.IsFalse(check.IsChecked);
        Assert.AreEqual("one.dat", row.ToString()); Assert.AreEqual("1 B", entry.Size);
        Assert.AreEqual("0 B", StorageEntry.FormatSize(0));
    }
    [STATestMethod]
    public void ExpandedTreeCanSelectAnEntireNestedFolderAndPreviewWithoutDeleting()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "Folder")).FullName;
            var nested = Directory.CreateDirectory(Path.Combine(folder, "Nested")).FullName;
            File.WriteAllBytes(Path.Combine(nested, "owned.dat"), [1, 2]);
            using var model = new MaintenanceViewModel { DeepTreeMode = true };
            typeof(MaintenanceViewModel).GetField("_journalAvailable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(model, true);
            ProductExperienceTests.PumpFixtureTask(model.StartDeepRootsAsync([root]));
            StorageDeletePlan? observed = null;
            var view = new DeepStorageView(model, confirmStorage: plan => { observed = plan; return false; });
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(DeepStorageView).GetMethod("RefreshStoragePresentation", flags)!.Invoke(view, null);
            var tree = (System.Windows.Controls.TreeView)view.FindName("StorageTree");
            var top = (StorageTreeRow)tree.Items[0];
            ProductExperienceTests.PumpFixtureTask((Task)typeof(DeepStorageView).GetMethod("LoadStorageTreeAsync", flags)!.Invoke(view, [top, false])!);
            var selected = top.Children.Single(row => row.Path == folder); selected.Selected = true;
            Assert.AreEqual(folder, model.DeepSelection.Single().Path);
            ProductExperienceTests.PumpFixtureTask(view.DeleteStorageSelectionAsync());
            Assert.IsNotNull(observed); Assert.AreEqual(1, observed.Targets.Count); Assert.AreEqual(3, observed.Targets[0].Entries.Count);
            Assert.IsTrue(File.Exists(Path.Combine(nested, "owned.dat")));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task CompactIndexKeepsUnicodeAndMapIndependentOfPagination()
    {
        using var index = new StorageScanIndex();
        var root = @"C:\Owned\" + string.Join("\\", Enumerable.Repeat("thư-mục-dài-🗂", 12));
        index.SetRoots([root]); var now = DateTimeOffset.UtcNow;
        for (var i = 0; i < 20000; i++) { index.Append(root + "\\" + i.ToString("D6", System.Globalization.CultureInfo.InvariantCulture) + ".bin", i + 1, now, 0); }
        Assert.IsLessThan(1_500_000L, index.WrittenBytes);
        var live = index.LiveSummary(); Assert.IsTrue(live.Count > 0); Assert.IsTrue(live.All(row => !row.CanSelect));
        var first = await index.BrowseAsync([root], root, 0, null, CancellationToken.None);
        var second = await index.BrowseAsync([root], root, 0, first.Files[^1], CancellationToken.None);
        CollectionAssert.AreEqual(first.MapRows.Select(row => row.Path).ToArray(), second.MapRows.Select(row => row.Path).ToArray());
        Assert.AreEqual(20000L, second.Matches); Assert.AreEqual(200010000L, second.ObservedBytes);
        var query = await index.QueryAsync("019999.bin", "Tất cả", "files", 0, null, CancellationToken.None);
        Assert.AreEqual(root + "\\019999.bin", query.Files.Single().Path);
        index.Append(root + "\\after-query.dat", 3, now, 0);
        var appended = await index.QueryAsync("after-query.dat", "Tất cả", "files", 0, null, CancellationToken.None);
        Assert.AreEqual(3L, appended.Files.Single().Bytes);
        var unusual = root + "\\exact-" + '\uD800' + ".dat";
        index.Append(unusual, 7, now, 0);
        var exact = await index.QueryAsync("exact-", "Tất cả", "files", 0, null, CancellationToken.None);
        Assert.AreEqual(unusual, exact.Files.Single().Path);
    }

    [TestMethod]
    public async Task IndexQueriesAllObservedRowsAndPagesInGlobalOrderWithoutReopeningSources()
    {
        using var index = new StorageScanIndex();
        var now = DateTimeOffset.UtcNow;
        for (var i = 0; i < 4501; i++) { index.Append(@"C:\Owned\record-" + i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture) + ".bin", i, now.AddDays(-45), 0); }
        index.Append(@"C:\Owned\tiny-needle.dat", 1, now, 0);
        var found = await index.QueryAsync("tiny-needle", "Tất cả", "files", 0, null, CancellationToken.None);
        Assert.AreEqual(1L, found.Matches); Assert.AreEqual(1L, found.Files.Single().Bytes);
        var paths = new HashSet<string>(); StorageEntry? after = null;
        do
        {
            var page = await index.QueryAsync("", "Tất cả", "files", 0, after, CancellationToken.None);
            Assert.AreEqual(4502L, page.Matches);
            foreach (var row in page.Files) { Assert.IsTrue(paths.Add(row.Path)); }
            if (!page.HasMore) { break; }
            after = page.Files[^1];
        } while (paths.Count < 5000);
        Assert.AreEqual(4502, paths.Count);
        var oldest = await index.QueryAsync("", "Tất cả", "old", 2, null, CancellationToken.None);
        Assert.AreEqual(4501L, oldest.Matches);
        using var stop = new CancellationTokenSource(); stop.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => index.QueryAsync("", "Tất cả", "files", 0, null, stop.Token));
        var fresh = await index.QueryAsync("tiny-needle", "Tất cả", "files", 0, null, CancellationToken.None);
        Assert.AreEqual(1L, fresh.Matches);
    }
    [TestMethod]
    public async Task IndexWriteFailureStopsScanRatherThanSilentlyLosingObservedFiles()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            File.WriteAllText(Path.Combine(root, "owned.dat"), "owned");
            await Assert.ThrowsAsync<StorageIndexWriteException>(() => DeepStorage.ScanAsync([root], TimeSpan.FromSeconds(2), null, CancellationToken.None, observeFile: (_, _, _, _) => throw new IOException("owned disk failure")));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }


    [STATestMethod]
    public void OneDeleteActionPreviewsTheExactSelectionAndCancellationKeepsTheFile()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var file = Path.Combine(root, "owned.dat"); File.WriteAllBytes(file, [4, 5]);
            using var model = new MaintenanceViewModel();
            typeof(MaintenanceViewModel).GetField("_journalAvailable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(model, true);
            ProductExperienceTests.PumpFixtureTask(model.StartDeepRootsAsync([root]));
            model.ChooseDeepFolder(root); Assert.AreEqual(Path.GetFullPath(root), model.DeepDrive!.Root);
            var entry = model.DeepVisualSnapshot!.Files.Single(); entry.Selected = true;
            StorageDeletePlan? observed = null;
            var view = new DeepStorageView(model, confirmStorage: plan => { observed = plan; return false; });
            ProductExperienceTests.PumpFixtureTask(view.DeleteStorageSelectionAsync());
            Assert.IsNotNull(observed); Assert.AreEqual(1, observed.Targets.Count);
            Assert.AreEqual("owned.dat", Path.GetFileName(observed.Targets[0].Path)); Assert.IsTrue(File.Exists(file)); Assert.IsTrue(model.CanDeepPreview);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [STATestMethod]
    public void FolderBrowserAggregatesAllFilesAndReachesEmptyAndNestedDirectories()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var data = Directory.CreateDirectory(Path.Combine(root, "Data")).FullName;
            var empty = Directory.CreateDirectory(Path.Combine(root, "Empty")).FullName;
            var nested = Directory.CreateDirectory(Path.Combine(data, "Nested")).FullName;
            for (var i = 0; i < 450; i++) { File.WriteAllBytes(Path.Combine(data, i + ".dat"), new byte[10]); }
            File.WriteAllBytes(Path.Combine(nested, "tiny.dat"), [1]);
            using var model = new MaintenanceViewModel { DeepTreeMode = true };
            ProductExperienceTests.PumpFixtureTask(model.StartDeepRootsAsync([root]));
            ProductExperienceTests.PumpFixtureTask(model.OpenDeepFolderAsync(null));
            Assert.AreEqual(1, model.DeepBrowseRows.Count); Assert.AreEqual(4501L, model.DeepBrowseRows[0].Bytes);
            Assert.AreEqual(451L, model.DeepBrowseRows[0].FileCount);
            ProductExperienceTests.PumpFixtureTask(model.OpenDeepFolderAsync(root));
            Assert.AreEqual(2, model.DeepBrowseRows.Count);
            Assert.AreEqual(4501L, model.DeepBrowseRows.Single(row => row.Path == data).Bytes);
            Assert.AreEqual(0L, model.DeepBrowseRows.Single(row => row.Path == empty).Bytes);
            ProductExperienceTests.PumpFixtureTask(model.OpenDeepFolderAsync(data));
            Assert.IsTrue(model.DeepBrowseRows.Any(row => row.Path == nested)); Assert.IsTrue(model.CanDeepNext);
            ProductExperienceTests.PumpFixtureTask(model.OpenDeepFolderAsync(nested));
            Assert.AreEqual("tiny.dat", Path.GetFileName(model.DeepVisualSnapshot!.Files.Single().Path));
            Assert.IsTrue(model.DeepVisualSnapshot.Files.Single().CanSelect);
            ProductExperienceTests.PumpFixtureTask(model.UpDeepFolderAsync()); Assert.AreEqual(data, model.DeepFolder);
            ProductExperienceTests.PumpFixtureTask(model.OpenDeepFolderAsync(empty)); Assert.AreEqual(0, model.DeepBrowseRows.Count);
            ProductExperienceTests.PumpFixtureTask(model.OpenDeepFolderAsync(Path.GetPathRoot(root))); Assert.AreEqual(empty, model.DeepFolder, "Navigation cannot leave the scanned scope.");
            Assert.AreEqual(451, Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [STATestMethod]
    public void SourceChooserLeavesRoomForResultsInACompactWorkspace()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel();
        ProductExperienceTests.PumpFixtureTask(model.LoadDeepDrivesAsync(() => [new("C:\\", "Owned C", 100, 50), new("D:\\", "Owned D", 100, 50), new("E:\\", "Owned E", 100, 50)]));
        var view = new DeepStorageView(model);
        var size = new System.Windows.Size(850, 600);
        view.Measure(size); view.Arrange(new System.Windows.Rect(size)); view.UpdateLayout();
        var landing = (System.Windows.FrameworkElement)view.FindName("StorageLanding");
        var results = (System.Windows.FrameworkElement)view.FindName("StorageResultsSplit");
        var chooser = (System.Windows.Controls.ComboBox)view.FindName("StorageLandingDrive");
        Assert.AreEqual(System.Windows.Visibility.Visible, landing.Visibility);
        Assert.AreEqual(System.Windows.Visibility.Collapsed, results.Visibility, "Do not show an empty result workspace before scanning.");
        Assert.AreEqual(3, chooser.Items.Count); Assert.AreSame(model.DeepDrive, chooser.SelectedItem);
    }
    [STATestMethod]
    public void AdditionalPagesReachFilesBeyondTheFirstSampleWithoutDuplicates()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var i = 0; i < 450; i++) { File.WriteAllBytes(Path.Combine(root, i + ".bin"), new byte[i + 1]); }
            using var model = new MaintenanceViewModel();
            ProductExperienceTests.PumpFixtureTask(model.StartDeepRootsAsync([root]));
            var first = model.DeepVisualSnapshot!.Files.Select(f => f.Path).ToArray();
            Assert.AreEqual(200, first.Length); Assert.IsTrue(model.CanDeepNext);
            ProductExperienceTests.PumpFixtureTask(model.NextDeepPageAsync());
            var second = model.DeepVisualSnapshot!.Files.Select(f => f.Path).ToArray();
            Assert.AreEqual(200, second.Length); Assert.AreEqual(0, first.Intersect(second).Count());
            ProductExperienceTests.PumpFixtureTask(model.NextDeepPageAsync());
            Assert.AreEqual(50, model.DeepVisualSnapshot!.Files.Count);
            Assert.IsFalse(model.CanDeepNext); Assert.IsTrue(model.CanDeepPrevious);
            ProductExperienceTests.PumpFixtureTask(model.PreviousDeepPageAsync()); Assert.AreEqual(200, model.DeepVisualSnapshot!.Files.Count);
            typeof(MaintenanceViewModel).GetField("_deepConsumed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(model, true);
            Assert.IsFalse(model.CanDeepPrevious); Assert.IsFalse(model.CanDeepNext, "Cached page navigation cannot revive a consumed cleanup snapshot.");
            ProductExperienceTests.PumpFixtureTask(model.StartDeepRootsAsync([root, Path.Combine(root, "nested")]));
            StringAssert.Contains(model.DeepStatus, "Không đọc được phạm vi", "A rejected new scan must not be described as success using the old result.");
            Assert.IsFalse(model.CanDeepPreview); Assert.IsFalse(model.CanDeepNext);
            Assert.AreEqual(450, Directory.GetFiles(root).Length);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public async Task ContinuationMovesPastEntryBudgetAndCancellationClosesCursor()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var i = 0; i < 12; i++) { File.WriteAllBytes(Path.Combine(root, i + ".dat"), [1]); }
            using var cursor = new DeepStorage.Traversal();
            var paths = new HashSet<string>();
            for (var page = 0; cursor.HasMore && page < 10; page++)
            {
                var result = await DeepStorage.ScanAsync([root], TimeSpan.FromSeconds(2), null, CancellationToken.None, entryLimit: 3, traversal: cursor);
                foreach (var row in result.Files) { Assert.IsTrue(paths.Add(row.Path), "Continuation reread a previous item."); }
            }
            Assert.AreEqual(12, paths.Count); Assert.IsFalse(cursor.HasMore);
            using var cancelled = new DeepStorage.Traversal();
            using var stop = new CancellationTokenSource(); stop.Cancel();
            var partial = await DeepStorage.ScanAsync([root], TimeSpan.FromSeconds(2), null, stop.Token, traversal: cancelled);
            Assert.IsTrue(partial.Cancelled); Assert.IsFalse(cancelled.HasMore); Assert.AreEqual(0, cancelled.Frames.Count);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void FreshJournalPreservesOldStoreAndDoesNotImportOldAuthority()
    {
        var root = SafeCleanerTests.CreateFixture();
        var oldRoot = Path.Combine(root, "old"); var newRoot = Path.Combine(root, "fresh");
        try
        {
            using (var old = new MaintenanceJournal(oldRoot, Guid.NewGuid(), "OldAuthority", new string('A', 64)))
            { old.Append("Started", "owned fixture"); old.Append("Completed", "old grant"); }
            var file = Directory.GetFiles(oldRoot, "*.nxmaint").Single();
            var hash = SHA256.HashData(File.ReadAllBytes(file));
            MaintenanceJournal.StartFresh(oldRoot, newRoot);
            Assert.AreEqual(1, MaintenanceJournal.Read(newRoot).Count);
            Assert.AreEqual(0, MaintenanceJournal.ReadAuthorityAction(newRoot, "OldAuthority").Count);
            CollectionAssert.AreEqual(hash, SHA256.HashData(File.ReadAllBytes(file)));
            Assert.Throws<IOException>(() => MaintenanceJournal.StartFresh(oldRoot, newRoot));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [STATestMethod]
    public void ShellWorkspaceExposesSelectedControlsToAccessibility()
    {
        using var model = new MaintenanceViewModel();
        var view = new DeepStorageView(model);
        var size = new System.Windows.Size(1200, 760);
        view.Measure(size); view.Arrange(new System.Windows.Rect(size)); view.UpdateLayout();
        var tabs = (ExpertWorkspaceTabs)view.FindName("ExpertTools");
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(tabs)!;
        static IEnumerable<System.Windows.Automation.Peers.AutomationPeer> Descendants(System.Windows.Automation.Peers.AutomationPeer parent)
        {
            foreach (var child in parent.GetChildren() ?? [])
            {
                yield return child;
                foreach (var descendant in Descendants(child)) { yield return descendant; }
            }
        }
        var peers = Descendants(peer).ToArray();
        Assert.IsTrue(peers.Any(p => p.GetAutomationId() == "StorageLandingDrive"), "Expose the source chooser before scanning.");
        Assert.IsTrue(peers.Any(p => p.GetAutomationId() == "StorageLandingScan"));
        Assert.IsTrue(peers.Where(p => p.GetName() == "Xóa…").All(p => p.IsOffscreen()), "Deletion must not be offered in the pre-scan landing state.");
        Assert.IsFalse(peers.Any(p => p.GetAutomationId() == "ServiceSections"), "Inactive tool controls must not be exposed.");
    }

    [STATestMethod]
    public void FileViewPreservesEvidenceSelectionWithoutRebuildingASampleTree()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel();
        var files = Enumerable.Range(0, 100).Select(index => new StorageEntry(
            @"C:\Fixture\" + string.Join("\\", Enumerable.Range(0, 60).Select(level => $"branch{index}_{level}")) + "\\data.bin",
            false, 2048, DateTimeOffset.UtcNow, new("Review", "Supplied personal file", true))).ToArray();
        files[^1].Selected = true;
        var snapshot = new StorageScanResult(DateTimeOffset.UtcNow, [@"C:\Fixture"], files, [],
            100, 100, 204800, 0, false, false, "", TimeSpan.Zero, []);
        typeof(MaintenanceViewModel).GetField("_deepResult", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(model, snapshot);
        var view = new DeepStorageView(model);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(DeepStorageView).GetField("_storageFilter", flags)!.SetValue(view, "files");
        typeof(DeepStorageView).GetMethod("RefreshStoragePresentation", flags)!.Invoke(view, null);
        var table = (System.Windows.Controls.DataGrid)view.FindName("DeepStorageViewTable1");
        Assert.AreEqual(100, table.Items.Count);
        Assert.IsTrue(table.Items.Cast<StorageDisplayRow>().Single(row => row.Path == files[^1].Path).Selected);
        Assert.IsNull(view.FindName("StorageRing"), "The old decorative analysis chart must not consume workspace.");
        model.DeepSearch = "data.bin";
        typeof(DeepStorageView).GetMethod("RefreshStoragePresentation", flags)!.Invoke(view, null);
        Assert.AreEqual(100, table.Items.Count);
        Assert.IsTrue(files[^1].Selected);
    }
    [TestMethod]
    public void FolderNavigationRejectsNetworkMissingAndAmbiguousSourcesWithoutLaunchingAnything()
    {
        var fixture = SafeCleanerTests.CreateFixture();
        try
        {
            Assert.AreEqual(Path.GetFullPath(fixture), WindowsMaintenanceTools.LocalFolder(fixture));
            Assert.Throws<IOException>(() => WindowsMaintenanceTools.LocalFolder(@"\\server\share\folder"));
            Assert.Throws<IOException>(() => WindowsMaintenanceTools.LocalFolder(Path.Combine(fixture, "missing")));
            Assert.Throws<IOException>(() => WindowsMaintenanceTools.LocalFolder(Path.Combine(fixture, "SOME~1")));
        }
        finally { SafeCleanerTests.RemoveFixture(fixture); }
    }
    [STATestMethod]
    public void DeepPageInitializesWithoutWindowResourcesOrStartingAScan()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var view = new DeepStorageView(model);
        var size = new System.Windows.Size(1200, 760); view.Measure(size); view.Arrange(new System.Windows.Rect(size)); view.UpdateLayout();
        Assert.IsFalse(model.DeepRunning); Assert.AreEqual(0, model.DeepRows.Count); Assert.IsNull(model.Snapshot);
    }
    [TestMethod]
    public async Task StreamingRanksAndDirectoryTotalsAreBoundedAndDoNotChangeFiles()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var child = Directory.CreateDirectory(Path.Combine(root, "data")).FullName; long total = 0;
            for (var i = 1; i <= 250; i++) { File.WriteAllBytes(Path.Combine(child, i + ".dat"), new byte[i]); total += i; }
            var keep = Path.Combine(child, "250.dat"); var digest = SHA256.HashData(File.ReadAllBytes(keep));
            var result = await DeepStorage.ScanAsync([root], TimeSpan.FromSeconds(3), null, CancellationToken.None);
            Assert.IsFalse(result.Partial); Assert.AreEqual(250L, result.FileCount); Assert.AreEqual(total, result.Bytes);
            Assert.AreEqual(200, result.Files.Count); Assert.AreEqual(250L, result.Files[0].Bytes); Assert.AreEqual(51L, result.Files[^1].Bytes);
            Assert.AreEqual(total, result.Directories.Single(d => d.Path == child).Bytes);
            CollectionAssert.AreEqual(digest, SHA256.HashData(File.ReadAllBytes(keep)));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task CancellationLimitsMissingAndOverlappingRootsRemainExplicit()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            File.WriteAllBytes(Path.Combine(root, "one.dat"), [1]); File.WriteAllBytes(Path.Combine(root, "two.dat"), [2]);
            using var stop = new CancellationTokenSource(); stop.Cancel();
            var cancelled = await DeepStorage.ScanAsync([root], TimeSpan.FromSeconds(2), null, stop.Token);
            Assert.IsTrue(cancelled.Cancelled); Assert.IsTrue(cancelled.Partial); Assert.AreEqual(0L, cancelled.FileCount);
            var bounded = await DeepStorage.ScanAsync([root], TimeSpan.FromSeconds(2), null, CancellationToken.None, 1);
            Assert.IsTrue(bounded.Partial); Assert.AreEqual(1L, bounded.Entries); StringAssert.Contains(bounded.Limit, "giới hạn");
            var missing = await DeepStorage.ScanAsync([Path.Combine(root, "missing")], TimeSpan.FromSeconds(2), null, CancellationToken.None);
            Assert.IsTrue(missing.Partial); Assert.AreEqual(1L, missing.Skipped);
            await Assert.ThrowsExactlyAsync<IOException>(() => DeepStorage.ScanAsync([root, Path.Combine(root, "nested")], TimeSpan.FromSeconds(2), null, CancellationToken.None));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void ClassificationDoesNotEquateSizeWithTrashOrAllowProtectedTargets()
    {
        var now = DateTimeOffset.UtcNow; var drive = Path.GetPathRoot(Environment.SystemDirectory)!;
        Assert.AreEqual("Protected", DeepStorage.Classify(Path.Combine(drive, "Windows", "data.bin"), false, 0, now, now).Category);
        Assert.IsFalse(DeepStorage.Classify(Path.Combine(drive, "data.bin"), false, FileAttributes.ReparsePoint, now, now).CanRemove);
        Assert.IsFalse(DeepStorage.Classify(Path.Combine(drive, "data"), true, 0, now, now).CanRemove);
        Assert.AreEqual("Review", DeepStorage.Classify(Path.Combine(drive, "personal", "photo.jpg"), false, 0, now, now).Category);
        var old = Path.Combine(SafeCleaner.Root("Temp tài khoản"), "selected.tmp");
        Assert.AreEqual("Recommended", DeepStorage.Classify(old, false, 0, now.AddDays(-31), now).Category);
        Assert.AreEqual("Safe", DeepStorage.Classify(old, false, 0, now.AddDays(-8), now).Category);
    }
    [TestMethod]
    public void DeepSelectedFilesReuseHeldHandleCleanerAndProtectedHistory()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var selected = Path.Combine(root, "known.dat"); var keep = Path.Combine(root, "keep.dat");
            File.WriteAllBytes(selected, new byte[32768]); File.WriteAllBytes(keep, [3, 5, 7]); var digest = SHA256.HashData(File.ReadAllBytes(keep));
            var info = new FileInfo(selected); var row = new MaintenanceFile(DeepStorage.Group(root), info.Name, info.Length, new DateTimeOffset(info.LastWriteTimeUtc));
            var plan = SafeCleaner.Preview([row], false); Assert.IsTrue(plan.Deep); Assert.AreEqual(1, plan.Targets.Count); Assert.IsTrue(File.Exists(selected));
            Assert.IsFalse(plan.Preview.Contains("Chỉ nhận .tmp/.temp/.cache", StringComparison.Ordinal));
            var ledger = Path.Combine(root, "ledger"); var result = SafeCleaner.Execute(plan, ledger, CancellationToken.None);
            Assert.AreEqual(1, result.Deleted); Assert.AreEqual(32768L, result.LogicalBytes); Assert.IsTrue(result.JournalVerified);
            Assert.IsFalse(File.Exists(selected)); CollectionAssert.AreEqual(digest, SHA256.HashData(File.ReadAllBytes(keep)));
            StringAssert.Contains(MaintenanceJournal.Read(ledger).Single().Action, "Deep Storage");
            Assert.AreEqual(CleanerPreEffectRejectionReason.AlreadyUsed, Assert.ThrowsExactly<CleanerPreEffectRejectionException>(() => SafeCleaner.Execute(plan, ledger, CancellationToken.None)).Reason);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void ChangedAndProtectedDeepFilesAreNeverDeleted()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var selected = Path.Combine(root, "known.dat"); File.WriteAllBytes(selected, [1, 2]); var info = new FileInfo(selected);
            var row = new MaintenanceFile(DeepStorage.Group(root), info.Name, info.Length, new DateTimeOffset(info.LastWriteTimeUtc));
            var plan = SafeCleaner.Preview([row], false); Assert.AreEqual(1, plan.Targets.Count); File.AppendAllText(selected, "changed");
            var result = SafeCleaner.Execute(plan, Path.Combine(root, "ledger"), CancellationToken.None); Assert.AreEqual(0, result.Deleted); Assert.IsTrue(File.Exists(selected));
            var protectedRoot = Directory.CreateDirectory(Path.Combine(root, "Windows")).FullName; var protectedFile = Path.Combine(protectedRoot, "important.dat"); File.WriteAllBytes(protectedFile, [4]);
            var protectedInfo = new FileInfo(protectedFile);
            var rejected = SafeCleaner.Preview([new(DeepStorage.Group(protectedRoot), protectedInfo.Name, protectedInfo.Length, new DateTimeOffset(protectedInfo.LastWriteTimeUtc))], false);
            Assert.AreEqual(0, rejected.Targets.Count); Assert.IsTrue(File.Exists(protectedFile));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
}

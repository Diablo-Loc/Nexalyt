using System.IO;
using System.Security.Cryptography;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MaintenanceTests
{
    [TestMethod]
    public void SmallEligibleTempSurvivesCandidateLimitAndOnlyConfirmedOwnedFileIsRemoved()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var i = 0; i < 90; i++) { File.WriteAllBytes(Path.Combine(root, $"keep-{i}.bin"), new byte[1024]); }
            var old = Path.Combine(root, "old.tmp"); File.WriteAllBytes(old, [71]); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-10));
            var rows = new List<MaintenanceFile>();
            var footprint = MaintenanceInspection.Inspect("Temp tài khoản", root, DateTimeOffset.UtcNow, rows, CancellationToken.None);
            var retained = MaintenanceInspection.CleanupCandidates(rows);
            Assert.AreEqual(91, footprint.Files); Assert.HasCount(40, retained);
            Assert.AreEqual("old.tmp", retained[0].Name); Assert.IsTrue(retained[0].CanSelect);
            Assert.IsTrue(retained.All(row => !row.Selected));
            var plan = SafeCleaner.PreviewCore([retained[0]], false, _ => root);
            var result = SafeCleaner.ExecuteCore(plan, Path.Combine(root, "ledger"), _ => root, CancellationToken.None);
            Assert.AreEqual(1, result.Deleted); Assert.IsFalse(File.Exists(old));
            Assert.AreEqual(90, Directory.GetFiles(root, "keep-*.bin").Length); Assert.IsTrue(result.JournalVerified);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void CleanerSelectionControlsFollowTheCurrentSnapshotAndSeparateShaderConsent()
    {
        using var model = new MaintenanceViewModel();
        var file = new MaintenanceFile("Temp tài khoản", "owned.tmp", 2048, DateTimeOffset.UtcNow.AddDays(-10));
        var protectedFile = file with { Name = "keep.bin" };
        model.AcceptCleanupSnapshot(new(DateTimeOffset.UtcNow, "Z:\\", 10000, 5000, [], [file, protectedFile]));
        Assert.IsFalse(model.CanCleanTempSelected); Assert.IsFalse(model.CanCleanShaderSelected);
        model.SelectEligible();
        Assert.IsTrue(file.Selected); Assert.IsFalse(protectedFile.Selected); Assert.IsTrue(model.CanCleanTempSelected);
        file.Selected = false; Assert.IsFalse(model.CanCleanTempSelected);
        model.AcceptCleanupSnapshot(new(DateTimeOffset.UtcNow, "Z:\\", 10000, 5000, [], []));
        file.Selected = true; Assert.IsFalse(model.CanCleanTempSelected);
    }

    [TestMethod]
    public async Task ExpandedTempRetainsEligibleSmallFileDespiteMoreThanTwoHundredUnrelatedFiles()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var old = Path.Combine(root, "small.cache"); File.WriteAllBytes(old, []); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-10));
            for (var index = 0; index < 201; index++) { File.WriteAllBytes(Path.Combine(root, $"control-{index}.bin"), [42]); }
            var snapshot = await MaintenanceInspection.ExpandedTempCoreAsync(root, CancellationToken.None);
            Assert.AreEqual(202, snapshot.Groups.Single().Files); Assert.AreEqual(201L, snapshot.Groups.Single().Bytes);
            Assert.AreEqual(1, snapshot.Largest.Count); Assert.AreEqual("small.cache", snapshot.Largest.Single().Name);
            Assert.IsFalse(snapshot.Largest.Single().Selected); Assert.AreEqual(202, Directory.GetFiles(root).Length);
            Assert.IsTrue(File.Exists(old));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task ExpandedTempReusesDeepScannerAndHeldCleanerOnlyForSelectedOldNestedTemp()
    {
        var root = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            var nested = root; for (var i = 0; i < 7; i++) { nested = Directory.CreateDirectory(Path.Combine(nested, "level" + i)).FullName; }
            var selected = Path.Combine(nested, "old.cache"); var recent = Path.Combine(nested, "recent.tmp"); var control = Path.Combine(nested, "keep.txt");
            File.WriteAllBytes(selected, new byte[32768]); File.SetLastWriteTimeUtc(selected, DateTime.UtcNow.AddDays(-10));
            File.WriteAllBytes(recent, [1, 2]); File.WriteAllBytes(control, [3, 4]); File.SetLastWriteTimeUtc(control, DateTime.UtcNow.AddDays(-10));
            var digest = SHA256.HashData(File.ReadAllBytes(control));
            var snapshot = await MaintenanceInspection.ExpandedTempCoreAsync(root, CancellationToken.None);
            Assert.AreEqual(3, snapshot.Groups.Single().Files); Assert.AreEqual(1, snapshot.Largest.Count);
            Assert.IsFalse(snapshot.Largest[0].Selected); Assert.IsTrue(File.Exists(selected));
            Assert.AreEqual("old.cache", snapshot.Largest[0].Name); Assert.IsTrue(DeepStorage.IsGroup(snapshot.Largest[0].Group));
            var plan = SafeCleaner.Preview(snapshot.Largest, false); Assert.AreEqual(1, plan.Targets.Count);
            var result = SafeCleaner.Execute(plan, ledger, CancellationToken.None);
            Assert.AreEqual(1, result.Deleted); Assert.AreEqual(32768L, result.LogicalBytes); Assert.IsTrue(result.JournalVerified);
            Assert.IsFalse(File.Exists(selected)); Assert.IsTrue(File.Exists(recent)); CollectionAssert.AreEqual(digest, SHA256.HashData(File.ReadAllBytes(control)));
            Assert.AreEqual("Completed", MaintenanceJournal.Read(ledger).Single().State);
            await Assert.ThrowsAsync<IOException>(() => MaintenanceInspection.ExpandedTempCoreAsync(Path.GetPathRoot(Environment.SystemDirectory)!, CancellationToken.None));
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
    }
    [TestMethod]
    public void CleanupSuggestionsPreferLargerTempAndKeepShaderConsentSeparate()
    {
        using var model = new MaintenanceViewModel();
        var modified = DateTimeOffset.UtcNow.AddDays(-10);
        var temp = Enumerable.Range(0, 43)
            .Select(i => new MaintenanceFile("Temp tài khoản", $"file-{i}.tmp", i + 1, modified)).ToArray();
        var shader = new MaintenanceFile("NVIDIA DXCache", "abcdef0123456789.bin", 4096, modified);
        model.AcceptCleanupSnapshot(new(modified, "Z:\\", 10000, 5000, [], [.. temp, shader]));
        model.SelectEligible();
        Assert.IsFalse(shader.Selected);
        var listed = MaintenanceInspection.CleanupCandidates([.. temp, shader]);
        Assert.HasCount(SafeCleaner.MaximumSelected + 1, listed);
        Assert.IsTrue(listed.Contains(shader));
        Assert.IsFalse(listed.Contains(temp[0]));
        Assert.HasCount(SafeCleaner.MaximumSelected, model.PreviewSelection(false));
        Assert.IsFalse(temp[0].Selected);
        Assert.IsTrue(temp[^1].Selected);
        Assert.IsTrue(model.CanCleanTempSelected);
        shader.Selected = true;
        Assert.HasCount(43, model.TempFiles);
        Assert.AreSame(shader, model.ShaderFiles.Single());
        StringAssert.Contains(model.TempSelection, "40 tệp");
        StringAssert.Contains(model.ShaderSelection, "1 tệp");
        Assert.AreSame(shader, model.PreviewSelection(true).Single());
        Assert.IsTrue(model.CanCleanShaderSelected);
        temp[0].Selected = true;
        Assert.IsFalse(model.CanCleanTempSelected);
        Assert.IsTrue(model.CanCleanShaderSelected);
    }

    private static readonly string[] ToolUris = ["ms-settings:storagesense", "ms-settings:appsfeatures", "ms-settings:startupapps", "ms-settings:troubleshoot", "ms-settings:display-advancedgraphics"];
    [TestMethod]
    public void InspectionReadsRealMetadataWithoutChangingFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), "Nexalyt-MaintenanceTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var old = Path.Combine(root, "old.tmp"); var recent = Path.Combine(root, "recent.tmp");
            File.WriteAllBytes(old, [1, 2, 3]); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-10));
            File.WriteAllBytes(recent, [4, 5]); var digest = SHA256.HashData(File.ReadAllBytes(old));
            var result = MaintenanceInspection.Inspect("fixture", root, DateTimeOffset.UtcNow, [], CancellationToken.None);
            Assert.AreEqual(2, result.Files); Assert.AreEqual(5L, result.Bytes); Assert.AreEqual(1, result.OlderFiles);
            Assert.IsFalse(result.Partial); Assert.IsTrue(File.Exists(recent));
            CollectionAssert.AreEqual(digest, SHA256.HashData(File.ReadAllBytes(old)));
            StringAssert.Contains(result.State, "không chứng nhận");
            var partial = MaintenanceInspection.Inspect("fixture", root, DateTimeOffset.UtcNow, [], CancellationToken.None, () => true);
            Assert.IsTrue(partial.Partial); Assert.AreEqual(0, partial.Files);
            using var canceled = new CancellationTokenSource(); canceled.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() => MaintenanceInspection.Inspect("fixture", root, DateTimeOffset.UtcNow, [], canceled.Token));
        }
        finally { Assert.IsTrue(Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)); Directory.Delete(root, true); }
    }
    [TestMethod]
    public void MissingRootsAreNotReportedAsSuccessfulCleanupAndToolsHaveNoArbitraryTarget()
    {
        var result = MaintenanceInspection.Inspect("fixture", Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), DateTimeOffset.UtcNow, [], CancellationToken.None);
        Assert.AreEqual(0, result.Files); StringAssert.Contains(result.State, "Không tìm thấy");
        CollectionAssert.AreEquivalent(ToolUris,
            Enum.GetValues<MaintenanceTool>().Select(WindowsMaintenanceTools.Uri).ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WindowsMaintenanceTools.Uri((MaintenanceTool)99));
        using var model = new MaintenanceViewModel();
        Assert.IsFalse(model.CanVerify); Assert.IsFalse(model.CanOpenStorage);
        model.VerifyStorage(); Assert.AreEqual(0, model.History.Count);
        model.OpenTool(MaintenanceTool.Storage); Assert.AreEqual(0, model.History.Count);
    }
    [TestMethod]
    public void MaintenancePageRealizesWithoutScanningOrLaunchingTools()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var model = new MaintenanceViewModel(); var view = new MaintenanceView(model);
                var sections = (System.Windows.Controls.TabControl)view.FindName("Sections");
                Assert.AreEqual(4, sections.Items.Count);
                Assert.AreEqual(1, sections.SelectedIndex);
                var tempGrid = (System.Windows.Controls.DataGrid)view.FindName("CleanerFileGrid");
                var shaderGrid = (System.Windows.Controls.DataGrid)view.FindName("ShaderFileGrid");
                var now = DateTimeOffset.UtcNow;
                var temp = new MaintenanceFile("Temp tài khoản", "sample.tmp", 2048, now.AddDays(-10));
                var shader = new MaintenanceFile("NVIDIA DXCache", "abcdef0123456789.bin", 4096, now.AddDays(-10));
                model.AcceptCleanupSnapshot(new(now, "Z:\\", 10000, 5000, [], [temp, shader]));
                var initialSize = new System.Windows.Size(1200, 760);
                view.Measure(initialSize); view.Arrange(new System.Windows.Rect(initialSize)); view.UpdateLayout();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                Assert.AreSame(temp, tempGrid.Items[0]); Assert.AreEqual(1, tempGrid.Items.Count);
                Assert.AreSame(shader, shaderGrid.Items[0]); Assert.AreEqual(1, shaderGrid.Items.Count);
                model.SelectEligible(); Assert.IsTrue(temp.Selected); Assert.IsFalse(shader.Selected);
                Assert.IsTrue(model.CanCleanTempSelected); Assert.IsFalse(model.CanCleanShaderSelected);
                model.AcceptCleanupSnapshot(new(now, "Z:\\", 10000, 5000, [], []));
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                Assert.AreEqual(0, tempGrid.Items.Count); Assert.AreEqual(0, shaderGrid.Items.Count);
                Assert.IsFalse(sections.Items.Cast<System.Windows.Controls.TabItem>().Any(tab => tab.Header.ToString()!.Contains("Phase 05", StringComparison.Ordinal)));
                var autoruns = new ServicesAutorunsView(model); autoruns.ShowAutoruns();
                Assert.AreEqual(1, ((System.Windows.Controls.TabControl)autoruns.FindName("ServiceSections")).SelectedIndex);
                var size = new System.Windows.Size(1200, 760); view.Measure(size); view.Arrange(new System.Windows.Rect(size)); view.UpdateLayout();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                Assert.AreEqual(0, model.History.Count); Assert.IsNotNull(model.Snapshot);
            }
            catch (Exception failure) { error = failure; }
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(5))); Assert.IsNull(error, error?.ToString());
    }
}

using System.IO;
using System.Security.Cryptography;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MaintenanceTests
{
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
                Assert.IsFalse(sections.Items.Cast<System.Windows.Controls.TabItem>().Any(tab => tab.Header.ToString()!.Contains("Phase 05", StringComparison.Ordinal)));
                var autoruns = new ServicesAutorunsView(model); autoruns.ShowAutoruns();
                Assert.AreEqual(1, ((System.Windows.Controls.TabControl)autoruns.FindName("ServiceSections")).SelectedIndex);
                var size = new System.Windows.Size(1200, 760); view.Measure(size); view.Arrange(new System.Windows.Rect(size)); view.UpdateLayout();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                Assert.AreEqual(0, model.History.Count); Assert.IsNull(model.Snapshot);
            }
            catch (Exception failure) { error = failure; }
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(5))); Assert.IsNull(error, error?.ToString());
    }
}

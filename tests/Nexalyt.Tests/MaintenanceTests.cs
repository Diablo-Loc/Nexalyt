using System.IO;
using System.Security.Cryptography;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MaintenanceTests
{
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

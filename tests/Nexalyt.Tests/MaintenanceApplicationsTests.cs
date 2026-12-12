using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class MaintenanceApplicationsTests
{
    private static InstalledApplication App(string source) => new("Same app", "1.0", "Supplied publisher", source) { EntryId = source + "|fixture" };
    private static StartupItem Startup(string name) => new(name, "CurrentUser · Run · 64-bit", @"D:\fixture\app.exe", "Supplied publisher", "Đang bật", null, false);

    [TestMethod]
    public async Task SnapshotKeepsSameNameInstallationsAndSeparatesUnavailableSourcesFromAppCounts()
    {
        using var model = new MaintenanceViewModel();
        var first = App("CurrentUser"); var second = App("LocalMachine");
        var issue = new StartupItem("Không đọc được nguồn", "LocalMachine · Registry32", "", "—", "Thiếu quyền / nguồn không khả dụng", null, false);
        await model.ReadAppsCoreAsync(() => ([Startup("First"), issue], [first, second, new("Nguồn ứng dụng chưa đọc được", "—", "—", "fixture-source")]));
        Assert.HasCount(3, model.InstalledApplications); Assert.AreNotEqual(first.EntryId, second.EntryId);
        StringAssert.StartsWith(model.AppsStatusLine, "1 mục khởi động · 2 mục ứng dụng desktop · 2 cảnh báo nguồn.");
        Assert.IsTrue(MaintenanceViewModel.IsStartupSourceIssue(issue)); Assert.IsFalse(MaintenanceViewModel.IsStartupSourceIssue(Startup("Không đọc được nguồn")));
        model.SelectedInstalledApplication = first; Assert.IsTrue(model.CanOpenSelectedApp);
        model.SelectedInstalledApplication = second; Assert.IsTrue(model.CanOpenSelectedApp);
        model.SelectedInstalledApplication = App("OutsideSnapshot"); Assert.IsFalse(model.CanOpenSelectedApp);
        model.SelectedInstalledApplication = model.InstalledApplications[2]; Assert.IsFalse(model.CanOpenSelectedApp);
    }

    [TestMethod]
    public async Task FailedReloadRetainsEvidenceButRevokesSelectionAndChangeActionsUntilFreshSnapshot()
    {
        using var model = new MaintenanceViewModel(); var item = App("Supplied"); var startup = Startup("Supplied");
        Assert.AreEqual("Tải danh sách", model.AppsReadLabel);
        await model.ReadAppsCoreAsync(() => ([startup], [item])); model.SelectedInstalledApplication = item;
        Assert.IsTrue(model.CanOpenSelectedApp); Assert.AreEqual("Tải lại", model.AppsReadLabel);
        await model.ReadAppsCoreAsync(() => throw new UnauthorizedAccessException("Supplied unavailable source"));
        Assert.HasCount(1, model.InstalledApplications); Assert.HasCount(1, model.StartupItems);
        Assert.IsNull(model.SelectedInstalledApplication); Assert.IsNull(model.SelectedStartup);
        model.SelectedInstalledApplication = item; model.SelectedStartup = startup;
        Assert.IsFalse(model.CanOpenSelectedApp); Assert.IsFalse(model.CanChangeStartup);
        StringAssert.Contains(model.AppsStatusLine, "chỉ để xem"); StringAssert.Contains(model.StartupHint, "Tải lại");
        await model.ReadAppsCoreAsync(() => ([startup], [item])); model.SelectedInstalledApplication = item;
        Assert.IsTrue(model.CanOpenSelectedApp);
    }

    [TestMethod]
    public async Task LoadingRevokesActionsAndDoesNotAcceptAnotherConcurrentRead()
    {
        using var model = new MaintenanceViewModel(); var item = App("Supplied");
        await model.ReadAppsCoreAsync(() => ([], [item])); model.SelectedInstalledApplication = item;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var finish = new ManualResetEventSlim();
        var changes = new List<string>(); model.PropertyChanged += (_, args) => changes.Add(args.PropertyName ?? "");
        var active = model.ReadAppsCoreAsync(() => { entered.SetResult(); finish.Wait(); return ([], [item]); });
        try
        {
            await entered.Task; Assert.IsFalse(model.CanManage); Assert.IsFalse(model.CanOpenSelectedApp);
            var otherReads = 0; await model.ReadAppsCoreAsync(() => { otherReads++; return ([], []); }); Assert.AreEqual(0, otherReads);
            Assert.IsTrue(changes.Contains(nameof(model.CanOpenSelectedApp), StringComparer.Ordinal));
        }
        finally { finish.Set(); await active; }
        Assert.IsTrue(model.CanManage); Assert.IsNull(model.SelectedInstalledApplication);
    }

    [TestMethod]
    public async Task ChangedReviewedTargetNeverCallsTheRealStartupExecutor()
    {
        using var model = new MaintenanceViewModel();
        model.SelectedStartup = Startup("Now selected");
        await model.ChangeStartupAsync(false, Startup("Previously reviewed"));
        StringAssert.Contains(model.AppsStatusLine, "xác nhận lại");
        Assert.IsTrue(model.CanManage);
    }

    [TestMethod]
    public void InventoryStatusAndGroupNameHaveAuthoredEnglishCopy()
    {
        var language = UiText.Instance.Language;
        try
        {
            UiText.SetLanguage("en");
            Assert.AreEqual("System maintenance", UiText.Translate("Bảo trì hệ thống"));
            Assert.AreEqual("System maintenance", UiText.Translate("_Bảo trì hệ thống"));
            Assert.AreEqual("Startup: 1 · Desktop apps: 2 · Source warnings: 1", UiText.Translate("1 mục khởi động · 2 mục ứng dụng desktop · 1 cảnh báo nguồn."));
            Assert.AreEqual("Desktop apps", UiText.Translate("Ứng dụng desktop"));
        }
        finally { UiText.SetLanguage(language); }
    }
}

using System.IO;
using System.Xml;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class ScheduledTasksTests
{
    [TestMethod]
    public void QuotedTaskExecutableIsNormalizedOnceWithoutAcceptingArgumentsOrBrokenQuotes()
    {
        var path = @"C:\Program Files\Owned\Owned.exe";
        Assert.AreEqual("\"" + path + "\"", ScheduledTasks.ExecutableCommand(path));
        Assert.AreEqual("\"" + path + "\"", ScheduledTasks.ExecutableCommand("\"" + path + "\""));
        var quoted = Xml.Replace(@"C:\OwnedFixture\owned.exe", "&quot;" + path + "&quot;", StringComparison.Ordinal);
        string? resolved = null;
        Assert.IsTrue(ScheduledTasks.InspectXml(quoted, @"\Owned\Quoted", "S-1-5-21-owned", "Owned\\User", c => { resolved = StartupManager.Executable(c); return "Owned validation"; }).Supported);
        Assert.AreEqual(path, resolved);
        foreach (var bad in new[] { "\"" + path, "\"\"" + path + "\"\"", path + " --arg", @"\\server\Owned.exe", "owned.exe", path + "\n" })
        { Assert.AreEqual("", ScheduledTasks.ExecutableCommand(bad)); }
        Assert.IsFalse(ScheduledTasks.InspectXml(quoted.Replace("&quot;", "&quot;&quot;", StringComparison.Ordinal), @"\Owned\Quoted", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation").Supported);
    }
    [TestMethod]
    public void MalformedTaskReceiptAndCursorFailClosedBeforeOpeningScheduler()
    {
        var receipt = new TaskReceipt(1, @"\Owned\Task", true, new('A', 64), DateTimeOffset.UtcNow);
        Assert.Throws<IOException>(() => ScheduledTasks.Validate(receipt with { Path = null! }));
        Assert.Throws<IOException>(() => ScheduledTasks.Validate(receipt with { Definition = null! }));
        foreach (var cursor in new[] { "[]", "null", "[null]", "[{}]", """[{"Path":"\\Owned","Offset":-1}]""" })
        {
            Assert.Throws<IOException>(() => ScheduledTasks.ReadPageCore(cursor, () => throw new InvalidOperationException("Must not open Scheduler"), _ => throw new InvalidOperationException(), 2, () => false, CancellationToken.None));
        }
        using var stop = new CancellationTokenSource(); stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => ScheduledTasks.ReadPageCore(null, () => throw new InvalidOperationException("Must not open Scheduler"), _ => throw new InvalidOperationException(), 2, () => false, stop.Token));
    }
    [TestMethod]
    public void JournaledTaskExecutorRoundtripsAndDoesNotOfferRecoveryForRejectedPreview()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var item = new ScheduledItem(@"\Owned\Journal", "Owned", true, 3, "Owned", "owned.exe", new('A', 64), true, "", "—", "—", 0);
            var receipt = new TaskReceipt(1, item.Path, true, item.Definition, DateTimeOffset.UtcNow);
            var writes = 0;
            var result = ScheduledTasks.ChangeCore(() => item, value => { writes++; item = item with { Enabled = value }; }, receipt, false, root);
            Assert.AreEqual("Completed", result.State); Assert.AreEqual(1, writes);
            Assert.AreEqual(receipt, ScheduledTasks.Pending(root).Single()); Assert.IsTrue(ScheduledTasks.CanRestore(item, receipt));
            Assert.IsFalse(ScheduledTasks.CanRestore(item with { RequiresAdministrator = true }, receipt));
            Assert.IsFalse(ScheduledTasks.CanRestore(item with { Enabled = true }, receipt));
            ScheduledTasks.ChangeCore(() => item, value => { writes++; item = item with { Enabled = value }; }, receipt, true, root);
            Assert.AreEqual(2, writes); Assert.IsTrue(item.Enabled); Assert.AreEqual(0, ScheduledTasks.Pending(root).Count);
            var rejected = receipt with { At = DateTimeOffset.UtcNow.AddMinutes(-6) };
            Assert.Throws<IOException>(() => ScheduledTasks.ChangeCore(() => item, _ => writes++, rejected, false, root));
            Assert.AreEqual(2, writes); Assert.AreEqual(0, ScheduledTasks.Pending(root).Count);
            Assert.IsTrue(MaintenanceJournal.ReadRecords(root, ScheduledTasks.Action).Any(r => r.State == "Failed" && r.Evidence == ScheduledTasks.Evidence(rejected)));
            var uncertain = receipt with { At = DateTimeOffset.UtcNow.AddSeconds(-1) };
            Assert.Throws<IOException>(() => ScheduledTasks.ChangeCore(() => item, value => { item = item with { Enabled = value }; throw new IOException("Owned write reply lost"); }, uncertain, false, root));
            Assert.IsFalse(item.Enabled); Assert.AreEqual(uncertain, ScheduledTasks.Pending(root).Single());
            ScheduledTasks.ChangeCore(() => item, value => item = item with { Enabled = value }, uncertain, true, root);
            Assert.IsTrue(item.Enabled); Assert.AreEqual(0, ScheduledTasks.Pending(root).Count);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [STATestMethod]
    public void ExactTaskRefreshKeepsLoadedPagesAndRefusesWrongIdentityOrStaleActions()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var first = new ScheduledItem(@"\Owned\First", "First", true, 3, "Owned", "owned.exe", new('A', 64), true, "", "—", "—", 0);
        var later = first with { Path = @"\Owned\Later" }; var changed = later with { Enabled = false };
        ProductExperienceTests.PumpFixtureTask(model.ReadTaskPageCoreAsync((_, _) => new([first, later], "continue-owned", false), true));
        model.ScheduledSelected = later;
        ProductExperienceTests.PumpFixtureTask(model.ReadTaskAfterOperationCoreAsync(later.Path, _ => changed));
        Assert.AreEqual(2, model.ScheduledRows.Count); Assert.AreEqual(changed, model.ScheduledSelected); Assert.IsTrue(model.CanContinueTasks);
        Assert.IsTrue(model.CanTaskChange); Assert.AreEqual("Bật tác vụ…", model.TaskToggleLabel);
        ProductExperienceTests.PumpFixtureTask(model.ReadTaskPageCoreAsync((cursor, _) => { Assert.AreEqual("continue-owned", cursor); return new([], "next-owned", false); }, false));
        ProductExperienceTests.PumpFixtureTask(model.ReadTaskAfterOperationCoreAsync(later.Path, _ => first));
        Assert.IsFalse(model.TasksFresh); Assert.IsFalse(model.CanTaskChange); Assert.IsFalse(model.CanContinueTasks);
        Assert.AreEqual(2, model.ScheduledRows.Count);
    }
    [STATestMethod]
    public void CancelledTaskReadCannotPublishLateRowsAsFresh()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        using var gate = new ManualResetEventSlim();
        var item = new ScheduledItem(@"\Owned\Cancelled", "Owned", true, 3, "Owned", "owned.exe", new('A', 64), true, "", "—", "—", 0);
        var pending = model.ReadTaskPageCoreAsync((_, _) => { gate.Wait(CancellationToken.None); return new([item], null, true); }, true);
        model.CancelScan(); gate.Set(); ProductExperienceTests.PumpFixtureTask(pending);
        Assert.IsFalse(model.TasksFresh); Assert.AreEqual(0, model.ScheduledRows.Count); Assert.IsFalse(model.CanTaskChange);
    }
    [STATestMethod]
    public void TaskModelKeepsSelectionFiltersContinuationAndRefusesStaleOperations()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var item = new ScheduledItem(@"\Owned\A", "A", true, 3, "Owned", "Owned.exe", new('A', 64), true, "", "—", "—", 0) { RequiresAdministrator = true };
        ProductExperienceTests.PumpFixtureTask(model.ReadTaskPageCoreAsync((_, _) => new([item], "Owned cursor", false), true));
        model.ScheduledSelected = item; Assert.IsTrue(model.CanContinueTasks); Assert.IsTrue(model.PreviewTask()!.RequiresAdministrator);
        ProductExperienceTests.PumpFixtureTask(model.ReadTaskPageCoreAsync((cursor, _) => { Assert.AreEqual("Owned cursor", cursor); return new([item, item with { Path = @"\Owned\B", Enabled = false }], null, true); }, false));
        Assert.AreEqual(2, model.ScheduledRows.Count); Assert.AreEqual(item, model.ScheduledSelected); Assert.IsFalse(model.CanContinueTasks);
        model.TaskFilter = "Đã dừng / tắt"; Assert.AreEqual(1, model.ScheduledRows.Count); model.TaskFilter = "Tất cả";
        ProductExperienceTests.PumpFixtureTask(model.ReadTaskPageCoreAsync((_, _) => throw new IOException("Owned read failure"), true));
        Assert.AreEqual(2, model.ScheduledRows.Count); Assert.IsFalse(model.CanTaskChange); Assert.IsFalse(model.TasksFresh);
    }
    [TestMethod]
    public void AdministrativeEligibilityPreservesProtectedAccountsPathsActionsAndExactDefinition()
    {
        var high = Xml.Replace("LeastPrivilege", "HighestAvailable", StringComparison.Ordinal);
        Assert.IsTrue(ScheduledTasks.InspectXml(high, @"\OwnedTrial\High", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true).Supported);
        var system = high.Replace("S-1-5-21-owned", "S-1-5-18", StringComparison.Ordinal).Replace("InteractiveToken", "ServiceAccount", StringComparison.Ordinal);
        Assert.IsTrue(ScheduledTasks.InspectXml(system, @"\OwnedTrial\System", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true).Supported);
        Assert.IsFalse(ScheduledTasks.InspectXml(system, @"\Microsoft\System", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true).Supported);
        Assert.IsFalse(ScheduledTasks.InspectXml(system, @"\OwnedTrial\System", "S-1-5-21-owned", "Owned\\User", _ => "Microsoft Corporation", true).Supported);
        Assert.IsFalse(ScheduledTasks.InspectXml(system.Replace("<Exec>", "<ComHandler>", StringComparison.Ordinal).Replace("</Exec>", "</ComHandler>", StringComparison.Ordinal), @"\OwnedTrial\System", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true).Supported);
        Assert.IsFalse(ScheduledTasks.InspectXml(system.Replace("S-1-5-18", "S-1-5-21-other", StringComparison.Ordinal), @"\OwnedTrial\Other", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true).Supported);
    }
    [TestMethod]
    public void ThirdPartyUsersGroupRequiresAdministrativeRouteAndNeverUnlocksSystemOrSecurity()
    {
        var group = Xml.Replace("<UserId>S-1-5-21-owned</UserId><LogonType>InteractiveToken</LogonType>", "<GroupId>S-1-5-32-545</GroupId>", StringComparison.Ordinal);
        Assert.IsFalse(ScheduledTasks.InspectXml(group, @"\OwnedTrial\Group", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation").Supported);
        var inspected = ScheduledTasks.InspectXml(group, @"\OwnedTrial\Group", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true);
        Assert.IsTrue(inspected.Supported); Assert.AreEqual("Nhóm: S-1-5-32-545", inspected.Principal);
        Assert.IsTrue(ScheduledTasks.InspectXml(group.Replace("LeastPrivilege", "HighestAvailable", StringComparison.Ordinal), @"\OwnedTrial\Group", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true).Supported);
        foreach (var sid in new[] { "S-1-1-0", "S-1-5-11", "S-1-5-32-544", "S-1-5-21-other" })
        { Assert.IsFalse(ScheduledTasks.InspectXml(group.Replace("S-1-5-32-545", sid, StringComparison.Ordinal), @"\OwnedTrial\Group", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true).Supported); }
        Assert.IsFalse(ScheduledTasks.InspectXml(group, @"\Microsoft\Group", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true).Supported);
        Assert.IsFalse(ScheduledTasks.InspectXml(group, @"\OwnedTrial\Group", "S-1-5-21-owned", "Owned\\User", _ => "Microsoft Corporation", true).Supported);
        Assert.IsFalse(ScheduledTasks.InspectXml(group, @"\OwnedTrial\Security", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true).Supported);
        Assert.Throws<IOException>(() => ScheduledTasks.InspectXml(group.Replace("<GroupId>", "<UserId>S-1-5-21-owned</UserId><GroupId>", StringComparison.Ordinal), @"\OwnedTrial\Group", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true));
        Assert.AreNotEqual(inspected.Hash, ScheduledTasks.InspectXml(group.Replace("S-1-5-32-545", "S-1-1-0", StringComparison.Ordinal), @"\OwnedTrial\Group", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation", true).Hash);
    }
    [TestMethod]
    public void TaskAclRejectsUntrustedWritersWithoutChangingAnyPermissions()
    {
        const string user = "S-1-5-21-1-2-3-1001";
        ScheduledTasks.ValidateTaskSecurity("O:SYD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FR;;;BU)", user);
        Assert.Throws<IOException>(() => ScheduledTasks.ValidateTaskSecurity("O:SYD:P(A;;FA;;;SY)(A;;FA;;;WD)", user));
        Assert.Throws<IOException>(() => ScheduledTasks.ValidateTaskSecurity("O:BUD:P(A;;FA;;;SY)", user));
        Assert.Throws<IOException>(() => ScheduledTasks.ValidateTaskSecurity("O:SY", user));
    }
    [TestMethod]
    public void ActualToggleCoreVerifiesBothSidesRejectsRacesAndNeverRunsATask()
    {
        var item = new ScheduledItem(@"\Owned\Task", "Owned", true, 3, "Owned", "Owned.exe", new('A', 64), true, "", "—", "—", 0) { RequiresAdministrator = true };
        var receipt = new TaskReceipt(1, item.Path, true, item.Definition, DateTimeOffset.UtcNow) { RequiresAdministrator = true };
        var writes = 0;
        ScheduledTasks.ApplyCore(() => item, value => { writes++; item = item with { Enabled = value }; }, receipt, false, () => { });
        Assert.AreEqual(1, writes); Assert.IsFalse(item.Enabled);
        ScheduledTasks.ApplyCore(() => item, value => { writes++; item = item with { Enabled = value }; }, receipt, true, () => { });
        Assert.AreEqual(2, writes); Assert.IsTrue(item.Enabled);
        Assert.Throws<IOException>(() => ScheduledTasks.ApplyCore(() => item, _ => writes++, receipt, false, () => item = item with { Definition = new('B', 64) }));
        Assert.AreEqual(2, writes);
        item = item with { Definition = receipt.Definition };
        Assert.Throws<IOException>(() => ScheduledTasks.ApplyCore(() => item, _ => { }, receipt, false, () => { }));
        Assert.Throws<IOException>(() => ScheduledTasks.Match(item, receipt with { RequiresAdministrator = false }, false));
    }
    public sealed class FakeItems(object[] items)
    {
        public int Count => items.Length;
        public object Item(int index) => items[index - 1];
    }
    public sealed class FakeFolder(string path, object[] items, FakeFolder[] children)
    {
        public string Path => path;
        public object GetTasks(int flags) { Assert.AreEqual(1, flags); return new FakeItems(items); }
        public object GetFolders(int flags) { Assert.AreEqual(0, flags); return new FakeItems(children.Cast<object>().ToArray()); }
    }
    public sealed class FakeScheduler(Dictionary<string, FakeFolder> folders)
    {
        public object GetFolder(string path) => folders[path];
    }
    [TestMethod]
    public void InventoryContinuationReadsAllPagesAndDeepFoldersWithoutInvokingWindows()
    {
        var expected = new List<ScheduledItem>(); var folders = new Dictionary<string, FakeFolder>(); FakeFolder? child = null;
        for (var depth = 12; depth >= 0; depth--)
        {
            var path = depth == 0 ? "\\" : "\\" + string.Join('\\', Enumerable.Range(1, depth).Select(n => "D" + n));
            var rows = Enumerable.Range(0, 3).Select(n => new ScheduledItem(path.TrimEnd('\\') + "\\T" + n, "Owned", true, 3, "Owned", "Owned.exe", new('A', 64), true, "", "—", "—", 0)).ToArray();
            expected.AddRange(rows); child = new(path, rows.Cast<object>().ToArray(), child is null ? [] : [child]); folders.Add(path, child);
        }
        var scheduler = new FakeScheduler(folders); var seen = new List<ScheduledItem>(); string? cursor = null; var pages = 0;
        do
        {
            var page = ScheduledTasks.ReadPageCore(cursor, () => scheduler, row => (ScheduledItem)row, 2, () => false, CancellationToken.None);
            seen.AddRange(page.Items); cursor = page.Cursor; pages++; Assert.IsTrue(pages < 30);
            Assert.AreEqual(cursor is null, page.Complete);
        } while (cursor is not null);
        Assert.AreEqual(expected.Count, seen.Count); Assert.AreEqual(expected.Count, seen.Select(s => s.Path).Distinct().Count());
        CollectionAssert.AreEquivalent(expected.Select(s => s.Path).ToArray(), seen.Select(s => s.Path).ToArray());
        Assert.Throws<IOException>(() => ScheduledTasks.ReadPageCore(new('x', 131073), () => throw new InvalidOperationException("Must not connect"), _ => throw new InvalidOperationException(), 2, () => false, CancellationToken.None));
    }
    [TestMethod]
    public void WideTaskFolderEnumerationResumesChildrenInsteadOfDroppingThemOrStalling()
    {
        var folders = new Dictionary<string, FakeFolder>();
        var children = Enumerable.Range(0, 45).Select(n =>
        {
            var path = "\\Owned" + n;
            var row = new ScheduledItem(path + "\\Task", "Owned", true, 3, "Owned", "owned.exe", new('A', 64), true, "", "—", "—", 0);
            var folder = new FakeFolder(path, [row], []); folders.Add(path, folder); return folder;
        }).ToArray();
        folders.Add("\\", new("\\", [], children)); var scheduler = new FakeScheduler(folders);
        string? cursor = null; var paths = new List<string>(); var pages = 0;
        do
        {
            var page = ScheduledTasks.ReadPageCore(cursor, () => scheduler, row => (ScheduledItem)row, 2, () => false, CancellationToken.None);
            cursor = page.Cursor; paths.AddRange(page.Items.Select(t => t.Path)); pages++; Assert.IsTrue(pages < 40);
            if (cursor is not null) { Assert.IsTrue(cursor.Length < 131072); }
        } while (cursor is not null);
        Assert.AreEqual(45, paths.Count); Assert.AreEqual(45, paths.Distinct().Count());
    }
    private const string Xml = "<Task xmlns='http://schemas.microsoft.com/windows/2004/02/mit/task'><Principals><Principal><UserId>S-1-5-21-owned</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals><Settings><Enabled>true</Enabled></Settings><Actions><Exec><Command>C:\\OwnedFixture\\owned.exe</Command><Arguments>--owned</Arguments></Exec></Actions></Task>";
    private static (string Hash, string Principal, string Actions, bool Supported, string Note, string Triggers) Inspect(string xml) => ScheduledTasks.InspectXml(xml, @"\OwnedTrial\Task", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation");
    [TestMethod]
    public void DefinitionHashIgnoresOnlyEnabledAndProtectsPrincipalActionsAndTriggerChanges()
    {
        var a = Inspect(Xml); Assert.IsTrue(a.Supported); Assert.AreEqual(a.Hash, Inspect(Xml.Replace("<Enabled>true</Enabled>", "", StringComparison.Ordinal)).Hash); Assert.AreEqual(a.Hash, Inspect(Xml.Replace("true", "false", StringComparison.Ordinal)).Hash);
        Assert.AreNotEqual(a.Hash, Inspect(Xml.Replace("--owned", "--other", StringComparison.Ordinal)).Hash);
        var formatted = Xml.Replace("><", ">\r\n  <", StringComparison.Ordinal); Assert.AreEqual(a.Hash, Inspect(formatted.Replace("<Enabled>true</Enabled>", "", StringComparison.Ordinal)).Hash);
        Assert.AreNotEqual(a.Hash, Inspect(Xml.Replace("--owned", " --owned ", StringComparison.Ordinal)).Hash);
        Assert.IsFalse(Inspect(Xml.Replace("LeastPrivilege", "HighestAvailable", StringComparison.Ordinal)).Supported);
        Assert.IsFalse(Inspect(Xml.Replace("S-1-5-21-owned", "S-1-5-18", StringComparison.Ordinal)).Supported);
        Assert.IsFalse(ScheduledTasks.InspectXml(Xml, @"\Microsoft\Owned", "S-1-5-21-owned", "Owned\\User", _ => "Owned validation").Supported);
        Assert.IsFalse(ScheduledTasks.InspectXml(Xml, @"\OwnedTrial\Task", "S-1-5-21-owned", "Owned\\User", _ => "Microsoft Corporation").Supported);
        Assert.Throws<XmlException>(() => Inspect("<!DOCTYPE Task [<!ENTITY x SYSTEM 'file:///owned'>]>" + Xml));
    }
    [TestMethod]
    public void TaskRestoreRejectsDefinitionChangesNewStateAndRunningTasks()
    {
        var definition = Inspect(Xml).Hash; var item = new ScheduledItem(@"\OwnedTrial\Task", "Task", true, 3, "S-1-5-21-owned", "owned.exe", definition, true, "", "—", "—", 0);
        var r = new TaskReceipt(1, item.Path, true, definition, DateTimeOffset.UtcNow);
        ScheduledTasks.Match(item, r, false); ScheduledTasks.Match(item with { Enabled = false }, r, true);
        Assert.Throws<IOException>(() => ScheduledTasks.Match(item, r, true));
        Assert.Throws<IOException>(() => ScheduledTasks.Match(item with { Definition = new string('A', 64) }, r, false));
        Assert.Throws<IOException>(() => ScheduledTasks.Match(item with { CanToggle = false }, r, false));
        Assert.Throws<IOException>(() => ScheduledTasks.Validate(r with { Path = @"\Owned\..\Other" }));
    }
}

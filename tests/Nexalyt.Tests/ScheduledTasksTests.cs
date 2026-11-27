using System.IO;
using System.Xml;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class ScheduledTasksTests
{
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

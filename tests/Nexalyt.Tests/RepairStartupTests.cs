using System.IO;
using Microsoft.Win32;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class RepairStartupTests
{
    [TestMethod]
    public void RepairFailuresOverrideGenericSuccessAndAppHandoffRequiresExactRegistration()
    {
        foreach (var code in new[] { "0x80070005", "0x800f0902", "0x800f0906", "0x800f0954", "0x800f0831" })
        {
            var result = WindowsRepair.Interpret(WindowsRepairTask.CheckHealth, 0, "No component store corruption detected. " + code);
            Assert.AreEqual("Failed", result.State); Assert.IsTrue(result.NextStep.Length > 30);
        }
        var a = new InstalledApplication("Same name", "1", "Vendor", "HKCU") { EntryId = "CurrentUser|Registry64|A" };
        var b = a with { Source = "HKLM", EntryId = "LocalMachine|Registry64|A" };
        Assert.AreSame(b, MaintenanceViewModel.MatchUninstallEntry([a, b], b.EntryId));
        Assert.IsNull(MaintenanceViewModel.MatchUninstallEntry([a, b], "gone"));
        Assert.IsNull(MaintenanceViewModel.MatchUninstallEntry([new("Not an app", "", "", "")], ""));
    }
    [TestMethod]
    public async Task RepairUsesTaskSpecificEvidenceAndActionableNextStepWithoutExecutingWindowsTools()
    {
        var source = WindowsRepair.Interpret(WindowsRepairTask.RestoreHealth, unchecked((int)0x800f081f), "The source files could not be found. 0x800f081f");
        Assert.AreEqual("Failed", source.State); StringAssert.Contains(source.NextStep, "nguồn Windows");
        var check = WindowsRepair.Interpret(WindowsRepairTask.CheckHealth, 0, "No component store corruption detected.");
        StringAssert.Contains(check.NextStep, "ScanHealth");
        Assert.AreEqual("Unverified", WindowsRepair.Interpret(WindowsRepairTask.CheckHealth, 0, "Windows Resource Protection did not find any integrity violations.").State);
        Assert.AreEqual("Unverified", WindowsRepair.Interpret(WindowsRepairTask.VerifyFiles, 0, "No component store corruption detected.").State);
        var blocked = WindowsRepair.Interpret(WindowsRepairTask.VerifyFiles, 0, "Windows Resource Protection could not perform the requested operation.");
        Assert.AreEqual("Failed", blocked.State); StringAssert.Contains(blocked.NextStep, "CBS.log");
        var repaired = WindowsRepair.Interpret(WindowsRepairTask.RepairFiles, 0, "Windows Resource Protection found corrupt files and successfully repaired them.");
        Assert.AreEqual("Partial", repaired.State); StringAssert.Contains(repaired.NextStep, "kiểm tra");
        Assert.AreEqual(2, await WindowsRepair.HelperAsync(["--windows-repair-helper", Guid.NewGuid().ToString("N")]));
    }
    [TestMethod]
    public void FixedRepairCommandsAndConservativeResults()
    {
        Assert.AreEqual(5, WindowsRepair.Choices.Length);
        foreach (var choice in WindowsRepair.Choices)
        {
            var command = WindowsRepair.Command(choice.Task); Assert.IsTrue(command.File is "Dism.exe" or "sfc.exe");
            Assert.IsFalse(command.Arguments.Any(arg => arg.Contains("Source", StringComparison.OrdinalIgnoreCase)));
            Assert.AreEqual("Unverified", WindowsRepair.Interpret(choice.Task, 0, "The operation completed successfully.").State);
            Assert.AreEqual("Failed", WindowsRepair.Interpret(choice.Task, 5, "No component store corruption detected.").State);
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WindowsRepair.Command((WindowsRepairTask)999));
        Assert.AreEqual("Completed", WindowsRepair.Interpret(WindowsRepairTask.CheckHealth, 0, "No component store corruption detected.").State);
        Assert.AreEqual("Partial", WindowsRepair.Interpret(WindowsRepairTask.ScanHealth, 0, "The component store is repairable.").State);
        Assert.AreEqual("Partial", WindowsRepair.Interpret(WindowsRepairTask.RestoreHealth, 0, "The restore operation completed successfully.").State);
        Assert.AreEqual("Completed", WindowsRepair.Interpret(WindowsRepairTask.VerifyFiles, 0, "Windows Resource Protection did not find any integrity violations.").State);
        Assert.AreEqual("Unverified", WindowsRepair.Interpret(WindowsRepairTask.VerifyFiles, 0, "Kết quả khác ngôn ngữ / chưa biết").State);
        Assert.IsTrue(WindowsRepair.Interpret(WindowsRepairTask.RepairFiles, 3010, "Restart is required").Restart);
        Assert.ThrowsExactly<IOException>(() => WindowsRepair.AssertInstalled(Path.Combine(Path.GetTempPath(), "Nexalyt.exe")));
    }
    [TestMethod]
    public void StartupPolicyRejectsUnknownStateSecurityAndNonlocalCommands()
    {
        Assert.IsFalse(StartupManager.Recognized([2])); Assert.IsFalse(StartupManager.Recognized(new byte[12]));
        Assert.IsTrue(StartupManager.Recognized([2,0,0,0,0,0,0,0,0,0,0,0]));
        Assert.IsTrue(StartupManager.Protected("Defender", @"C:\Vendor\Security.exe", "Vendor"));
        Assert.IsTrue(StartupManager.Protected("App", @"C:\Vendor\App.exe", "Chưa xác định"));
        Assert.IsNull(StartupManager.Executable(@"\\server\App.exe"));
        Assert.IsNull(StartupManager.Executable("cmd /c something"));
        Assert.AreEqual(@"C:\Program Files\Vendor\App.exe", StartupManager.Executable("\"C:\\Program Files\\Vendor\\App.exe\" --arg"));
    }
    [TestMethod]
    public void IsolatedRegistryDisableRestorePreservesOriginalRunCommandAndBytes()
    {
        var files = SafeCleanerTests.CreateFixture(); var keyPath = @"Software\Nexalyt.Tests\Startup-" + Guid.NewGuid().ToString("N");
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        try
        {
            using var scope = root.CreateSubKey(keyPath); using var run = scope.CreateSubKey("Run"); using var approved = scope.CreateSubKey("Approval");
            const string command = @"C:\NexalytSynthetic\HarmlessFixture.exe --never-executed";
            byte[] original = [2,0,0,0,1,2,3,4,5,6,7,8]; run.SetValue("Owned fixture", command, RegistryValueKind.String); approved.SetValue("Owned fixture", original, RegistryValueKind.Binary);
            var row = new StartupItem("Owned fixture", "Isolated synthetic registry", command, "Nexalyt Fixture", "Đang bật", Convert.ToBase64String(original), true);
            var ledger = Path.Combine(files, "ledger");
            var changed = StartupManager.ChangeCore(scope, "Run", "Approval", row, false, ledger); Assert.AreEqual("Completed", changed.State);
            var disabled = (byte[])approved.GetValue(row.Name)!; Assert.AreEqual(3, disabled[0]); Assert.AreEqual(command, run.GetValue(row.Name));
            var disabledRow = row with { Approval = Convert.ToBase64String(disabled), State = "Đang tắt" };
            Assert.IsNotNull(StartupManager.FindRestore(disabledRow, MaintenanceJournal.Read(ledger)));
            var restored = StartupManager.ChangeCore(scope, "Run", "Approval", disabledRow, true, ledger); Assert.AreEqual("Completed", restored.State);
            CollectionAssert.AreEqual(original, (byte[])approved.GetValue(row.Name)!); Assert.AreEqual(command, run.GetValue(row.Name));
            run.SetValue(row.Name, "changed command");
            Assert.ThrowsExactly<IOException>(() => StartupManager.ChangeCore(scope, "Run", "Approval", row, false, ledger));
            CollectionAssert.AreEqual(original, (byte[])approved.GetValue(row.Name)!);
            run.SetValue(row.Name, command);
            approved.SetValue(row.Name, original, RegistryValueKind.None);
            Assert.ThrowsExactly<IOException>(() => StartupManager.ChangeCore(scope, "Run", "Approval", row, false, ledger));
            Assert.AreEqual(RegistryValueKind.None, approved.GetValueKind(row.Name));
            approved.SetValue(row.Name, original, RegistryValueKind.Binary);
            var blocked = Path.Combine(files, "blocked"); File.WriteAllText(blocked, "fixture");
            Assert.Throws<IOException>(() => StartupManager.ChangeCore(scope, "Run", "Approval", row, false, blocked));
            CollectionAssert.AreEqual(original, (byte[])approved.GetValue(row.Name)!);
        }
        finally
        {
            Assert.IsTrue(keyPath.StartsWith(@"Software\Nexalyt.Tests\Startup-", StringComparison.Ordinal)); root.DeleteSubKeyTree(keyPath);
            SafeCleanerTests.RemoveFixture(files);
        }
    }
}

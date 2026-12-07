using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class RepairStartupTests
{
    [TestMethod]
    public void RestoringAnIdentifiedOperationDoesNotDependOnWallClockOrdering()
    {
        var apply = SuppliedReceipt(Guid.NewGuid());
        var history = new[] {
            SuppliedRecord(StartupManager.DisableAction, "Completed", apply, 20),
            SuppliedRecord(StartupManager.RestoreAction, "Completed", apply with { OriginalReceipt = true }, 10)
        };
        Assert.IsNull(StartupManager.FindRestore(SuppliedStartup(apply.After), history), "A completed restore consumes its exact operation even if Windows wall time moved backwards.");
    }
    private const string SuppliedCommand = @"C:\SuppliedFixture\Harmless.exe --not-executed";
    private static string Approval(byte state, byte stamp) => Convert.ToBase64String([state, 0, 0, 0, stamp, 0, 0, 0, 0, 0, 0, 0]);
    private static StartupItem SuppliedStartup(string approval) => new("Supplied fixture", "Supplied HKCU Run", SuppliedCommand, "Fixture Publisher", "Supplied state", approval, true);
    private static StartupReceipt SuppliedReceipt(Guid operation) => new("Supplied fixture", StartupManager.Hash(SuppliedCommand), Approval(2, 1), Approval(3, 2)) { Operation = operation };
    private static MaintenanceHistoryEntry SuppliedRecord(string action, string state, StartupReceipt receipt, int second) =>
        new(new DateTimeOffset(2026, 12, 5, 10, 0, second, TimeSpan.Zero), action, state, "Supplied evidence\nNXSTARTUP1:" + JsonSerializer.Serialize(receipt));

    [TestMethod]
    public async Task CompletedStartupRestoreRetiresTheOriginalApplyAndCannotUndoItself()
    {
        var apply = SuppliedReceipt(Guid.NewGuid());
        var history = new[] {
            SuppliedRecord(StartupManager.DisableAction, "Started", apply, 0),
            SuppliedRecord(StartupManager.DisableAction, "Completed", apply, 1),
            SuppliedRecord(StartupManager.RestoreAction, "Completed", apply with { OriginalReceipt = true }, 2)
        };
        Assert.IsNull(StartupManager.FindRestore(SuppliedStartup(apply.Before), history), "A restore is never a new apply receipt.");
        Assert.IsNull(StartupManager.FindRestore(SuppliedStartup(apply.After), history), "Completed restoration consumes that specific apply even if bytes later coincide.");
        using var model = new MaintenanceViewModel(); var selected = SuppliedStartup(apply.After);
        await model.ReadAppsCoreAsync(() => ([selected], [])); model.SelectedStartup = selected;
        model.SetStartupRecoveryRecords(history[..2]); Assert.IsTrue(model.CanRestoreStartup);
        model.SetStartupRecoveryRecords(history); Assert.IsFalse(model.CanRestoreStartup);
    }

    [TestMethod]
    public void ANewIdenticalStartupApplyHasItsOwnRestoreAuthority()
    {
        var first = SuppliedReceipt(Guid.NewGuid()); var next = first with { Operation = Guid.NewGuid() };
        var history = new[] {
            SuppliedRecord(StartupManager.DisableAction, "Completed", first, 0),
            SuppliedRecord(StartupManager.RestoreAction, "Completed", first with { OriginalReceipt = true }, 1),
            SuppliedRecord(StartupManager.DisableAction, "Started", next, 2),
            SuppliedRecord(StartupManager.DisableAction, "Completed", next, 3)
        };
        Assert.AreEqual(next, StartupManager.FindRestore(SuppliedStartup(next.After), history));
    }

    [TestMethod]
    public void InterruptedStartupApplyRequiresExactCurrentCommandAndStateBeforeRestore()
    {
        var apply = SuppliedReceipt(Guid.NewGuid()); var selected = SuppliedStartup(apply.After);
        foreach (var state in new[] { "Started", "Completed", "RecoveryRequired" })
        {
            var records = new[] { SuppliedRecord(StartupManager.DisableAction, state, apply, 0) };
            Assert.AreEqual(apply, StartupManager.FindRestore(selected, records));
            Assert.IsNull(StartupManager.FindRestore(selected with { Command = "different command" }, records));
            Assert.IsNull(StartupManager.FindRestore(selected with { Approval = Approval(3, 3) }, records));
            Assert.IsNull(StartupManager.FindRestore(selected with { CanToggle = false }, records));
            Assert.IsNull(StartupManager.FindRestore(selected with { Approval = "not-base64" }, records));
        }
        foreach (var state in new[] { "Authorized", "Cancelled", "Failed", "Cần kiểm tra · chưa xác nhận hoàn tất" })
        { Assert.IsNull(StartupManager.FindRestore(selected, [SuppliedRecord(StartupManager.DisableAction, state, apply, 0)])); }
        Assert.IsNull(StartupManager.FindRestore(selected, [SuppliedRecord("Other action", "Completed", apply, 0)]));
    }

    [TestMethod]
    public void AnInterruptedRestoreAtOriginalBytesDoesNotCreateAnotherApply()
    {
        var apply = SuppliedReceipt(Guid.NewGuid());
        var records = new[] {
            SuppliedRecord(StartupManager.DisableAction, "Completed", apply, 0),
            SuppliedRecord(StartupManager.RestoreAction, "Started", apply with { OriginalReceipt = true }, 1)
        };
        Assert.IsNull(StartupManager.FindRestore(SuppliedStartup(apply.Before), records));
    }

    [TestMethod]
    public void LegacyStartupRestoreIsMatchedOnlyAsAnInverseAndNeverAsANewApply()
    {
        var apply = SuppliedReceipt(Guid.Empty); var inverse = apply with { Before = apply.After, After = apply.Before };
        var applied = SuppliedRecord(StartupManager.DisableAction, "Completed", apply, 0);
        Assert.AreEqual(apply, StartupManager.FindRestore(SuppliedStartup(apply.After), [applied]));
        var restored = SuppliedRecord(StartupManager.RestoreAction, "Completed", inverse, 1);
        Assert.IsNull(StartupManager.FindRestore(SuppliedStartup(apply.Before), [applied, restored]));
        Assert.IsNull(StartupManager.FindRestore(SuppliedStartup(apply.After), [applied, restored]));
        var modernRestore = SuppliedRecord(StartupManager.RestoreAction, "Completed", apply with { OriginalReceipt = true }, 1);
        Assert.IsNull(StartupManager.FindRestore(SuppliedStartup(apply.After), [applied, modernRestore]));
        var later = SuppliedRecord(StartupManager.DisableAction, "Completed", apply, 2);
        Assert.AreEqual(apply, StartupManager.FindRestore(SuppliedStartup(apply.After), [applied, restored, later]));
    }

    [TestMethod]
    public void AnAmbiguousLegacyInverseCannotLeaveAnArbitraryApplyAvailable()
    {
        var first = SuppliedReceipt(Guid.NewGuid()); var second = first with { Operation = Guid.NewGuid() };
        var oldRestore = first with { Operation = Guid.Empty, Before = first.After, After = first.Before };
        var records = new[] {
            SuppliedRecord(StartupManager.DisableAction, "Completed", first, 0),
            SuppliedRecord(StartupManager.DisableAction, "Completed", second, 1),
            SuppliedRecord(StartupManager.RestoreAction, "Completed", oldRestore, 2)
        };
        Assert.IsNull(StartupManager.FindRestore(SuppliedStartup(first.After), records), "A legacy entry cannot choose between identical logical applies; fail closed.");
    }

    [TestMethod]
    public void StartupRecoveryUsesSpecificRecordsBeyondTheGeneralHistoryPage()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "startup-history-fixture"); var apply = SuppliedReceipt(Guid.NewGuid());
            using (var journal = new MaintenanceJournal(ledger, apply.Operation, StartupManager.DisableAction, new string('A', 64)))
            { journal.Append("Started", "NXSTARTUP1:" + JsonSerializer.Serialize(apply)); journal.Append("Completed", "NXSTARTUP1:" + JsonSerializer.Serialize(apply)); }
            for (var index = 0; index < 101; index++)
            {
                using var journal = new MaintenanceJournal(ledger, Guid.NewGuid(), "Supplied unrelated operation", new string('B', 64));
                journal.Append("Completed", "Supplied unrelated evidence; no action was executed.");
            }
            var general = MaintenanceJournal.Read(ledger); Assert.HasCount(100, general);
            Assert.IsFalse(general.Any(entry => entry.Action == StartupManager.DisableAction));
            var specific = StartupManager.RecoveryRecords(ledger);
            Assert.HasCount(2, specific); Assert.AreEqual(apply, StartupManager.FindRestore(SuppliedStartup(apply.After), specific));
            using var model = new MaintenanceViewModel(); foreach (var item in general) { model.History.Add(item); }
            var selected = SuppliedStartup(apply.After);
            model.ReadAppsCoreAsync(() => ([selected], [])).GetAwaiter().GetResult(); model.SelectedStartup = selected; model.SetStartupRecoveryRecords(specific);
            Assert.IsTrue(model.CanRestoreStartup);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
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
            Assert.IsNull(StartupManager.FindRestore(row, StartupManager.RecoveryRecords(ledger)), "A successful restore must not become a second apply.");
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

using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class AdministrationSessionTests
{
    [TestMethod]
    public async Task MissingOrCancelledMonitoringConsentNeverStartsAnElevationFallback()
    {
        Assert.IsFalse(AdministrationSession.Ready);
        foreach (var board in new[] { false, true })
        {
            var error = await Assert.ThrowsExactlyAsync<IOException>(() =>
                AdministrationSession.StartMonitorAsync(board, Guid.NewGuid(), CancellationToken.None));
            Assert.AreEqual("AdminSessionClosed", error.Message);
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                AdministrationSession.StartMonitorAsync(board, Guid.NewGuid(), new CancellationToken(true)));
        }
    }

    [TestMethod]
    public void SensorRequestsCannotBecomeGeneralAdminCommands()
    {
        foreach (var mode in new[] { AdministrationSession.Sensors, AdministrationSession.Acer })
        {
            var request = new AdministrationSession.Launch(mode, Guid.NewGuid());
            Assert.IsTrue(AdministrationSession.Allowed(request));
            Assert.IsFalse(AdministrationSession.Allowed(request with { Nonce = Guid.Empty }));
            Assert.IsFalse(AdministrationSession.Allowed(request with { Mode = mode + " extra" }));
            Assert.ThrowsExactly<IOException>(() => AdministrationSession.ChildStart("ignored", request, 123, 456));
            var admission = new AdministrationSession.Admission();
            Assert.IsTrue(admission.Accept(request, 0, TimeSpan.Zero));
            Assert.IsFalse(admission.Accept(request, 0, TimeSpan.Zero));
        }
    }

    [TestMethod]
    public void AdminLauncherOnlyAcceptsFixedModesAndBoundedNonReplayedRequests()
    {
        var admission = new AdministrationSession.Admission(); var id = Guid.NewGuid();
        var launch = new AdministrationSession.Launch("--startup-machine-helper", id);
        Assert.IsTrue(admission.Accept(launch, 0, TimeSpan.Zero)); Assert.IsFalse(admission.Accept(launch, 0, TimeSpan.Zero));
        foreach (var mode in new[] { "cmd.exe", "--wait-for-child", "--administration-session", "--service-maintenance-trial", "powershell -Command anything", "--install-sensor-component" })
        { Assert.IsFalse(AdministrationSession.Allowed(new(mode, Guid.NewGuid())), mode); }
        Assert.IsFalse(AdministrationSession.Allowed(new("--windows-repair-helper", Guid.Empty)));
        Assert.IsFalse(admission.Accept(launch with { Nonce = Guid.NewGuid() }, 4, TimeSpan.Zero));
        Assert.IsFalse(admission.Accept(launch with { Nonce = Guid.NewGuid() }, 0, TimeSpan.FromHours(8)));
        for (var index = 1; index < 128; index++) { Assert.IsTrue(admission.Accept(launch with { Nonce = Guid.NewGuid() }, 0, TimeSpan.Zero)); }
        Assert.IsFalse(admission.Accept(launch with { Nonce = Guid.NewGuid() }, 0, TimeSpan.Zero));
        var start = AdministrationSession.ChildStart(@"C:\Supplied\Nexalyt.exe", launch, 123, 456);
        Assert.AreEqual(@"C:\Supplied\Nexalyt.exe", start.FileName); Assert.IsFalse(start.UseShellExecute); Assert.IsTrue(start.CreateNoWindow);
        CollectionAssert.AreEqual(new[] { launch.Mode, id.ToString("N"), "123", "456" }, start.ArgumentList.ToArray());
        Assert.AreEqual("", start.Arguments); Assert.AreEqual("", start.Verb);
        Assert.ThrowsExactly<IOException>(() => AdministrationSession.ChildStart("ignored", launch with { Mode = "cmd.exe" }, 1, 1));
    }
    [TestMethod]
    public async Task AdminAndStartupRejectMalformedHelperArgumentsBeforeAnyNativeProbe()
    {
        await Assert.ThrowsExactlyAsync<IOException>(() => AdvancedFilesTrial.RunAsync(Guid.NewGuid().ToString("N")));
        Assert.AreEqual(2, await AdministrationSession.HelperAsync(["invalid"]));
        Assert.AreEqual(2, await StartupMachineHelper.HelperAsync(["invalid"]));
        using var buffer = new MemoryStream(BitConverter.GetBytes(16385));
        await Assert.ThrowsExactlyAsync<IOException>(() => RegistryMaintenanceHelper.ReadAsync(buffer, CancellationToken.None));
    }
    [TestMethod]
    public async Task OwnedPipeTransportChecksBothPeerIdsAndRoundTripsBoundedLaunchWithoutElevation()
    {
        var name = "Nexalyt-Tests-Admin-" + Guid.NewGuid().ToString("N");
        using var server = new System.IO.Pipes.NamedPipeServerStream(name, System.IO.Pipes.PipeDirection.InOut, 1,
            System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);
        using var client = new System.IO.Pipes.NamedPipeClientStream(".", name, System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await Task.WhenAll(server.WaitForConnectionAsync(stop.Token), client.ConnectAsync(stop.Token));
        Assert.IsTrue(IntelCpuLiveSession.IsOwnedPipePeer(server, Environment.ProcessId));
        Assert.IsFalse(IntelCpuLiveSession.IsOwnedPipePeer(server, -1));
        Assert.IsTrue(RegistryMaintenanceHelper.GetNamedPipeServerProcessId(client.SafePipeHandle, out var peer)); Assert.AreEqual((uint)Environment.ProcessId, peer);
        using var live = System.Diagnostics.Process.GetCurrentProcess();
        Assert.IsTrue(AdministrationSession.ConnectionReady(server, live));
        var disposed = System.Diagnostics.Process.GetCurrentProcess(); disposed.Dispose();
        Assert.IsFalse(AdministrationSession.ConnectionReady(server, disposed), "An already-disposed broker handle must not crash the management UI.");
        var request = new AdministrationSession.Launch("--service-maintenance-helper", Guid.NewGuid());
        var receive = RegistryMaintenanceHelper.ReadAsync(client, stop.Token);
        await RegistryMaintenanceHelper.WriteAsync(server, JsonSerializer.Serialize(request), stop.Token);
        var observed = JsonSerializer.Deserialize<AdministrationSession.Launch>(await receive);
        Assert.AreEqual(request, observed); Assert.IsTrue(AdministrationSession.Allowed(observed!));
        var reply = RegistryMaintenanceHelper.ReadAsync(server, stop.Token);
        await RegistryMaintenanceHelper.WriteAsync(client, "Fixture acknowledged; no process launched", stop.Token);
        Assert.AreEqual("Fixture acknowledged; no process launched", await reply);
    }
    private static string State(byte value, byte stamp) => Convert.ToBase64String([value, 0, 0, 0, stamp, 0, 0, 0, 0, 0, 0, 0]);
    private static StartupItem Item(string scope = "LocalMachine · Run · 64-bit") => new("Owned fixture", scope, @"C:\Supplied\App.exe --not-executed", "Supplied publisher", "Đang bật", State(2, 9), true);
    private static StartupReceipt Receipt(StartupItem row) => new(row.Name, StartupManager.Hash(row.Command), row.Approval!, State(3, 4)) { Operation = Guid.NewGuid(), Scope = row.Source };
    [TestMethod]
    public void MachineStartupCannotBorrowUserOrOtherViewRecoveryAndProtectsUnknownTargets()
    {
        var row = Item(); var receipt = Receipt(row); StartupMachineHelper.Validate(row, receipt);
        Assert.ThrowsExactly<IOException>(() => StartupMachineHelper.Validate(row with { Source = "CurrentUser · Run · 64-bit" }, receipt));
        Assert.ThrowsExactly<IOException>(() => StartupMachineHelper.Validate(row with { Publisher = "Chưa xác định" }, receipt));
        Assert.ThrowsExactly<IOException>(() => StartupMachineHelper.Validate(row with { Name = "Windows Security" }, receipt));
        Assert.ThrowsExactly<IOException>(() => StartupMachineHelper.Validate(row, receipt with { Scope = "LocalMachine · Run · 32-bit" }));
        Assert.ThrowsExactly<IOException>(() => StartupMachineHelper.Validate(row, receipt with { After = receipt.Before }));
        var disabled = row with { Approval = receipt.After, State = "Đang tắt" };
        MaintenanceHistoryEntry History(StartupReceipt value) => new(DateTimeOffset.UtcNow, StartupManager.DisableAction, "Completed", "NXSTARTUP1:" + JsonSerializer.Serialize(value));
        Assert.IsNotNull(StartupManager.FindRestore(disabled, [History(receipt)]));
        Assert.IsNull(StartupManager.FindRestore(disabled with { Source = "LocalMachine · Run · 32-bit" }, [History(receipt)]));
        Assert.IsNull(StartupManager.FindRestore(disabled, [History(receipt with { Scope = "" })]));
        Assert.AreEqual("Có thể bật/tắt", StartupCatalog.AccessLabel(row));
        Assert.AreEqual("Chưa xác minh", StartupCatalog.AccessLabel(row with { CanToggle = false, Approval = null }));
        Assert.AreEqual("Chưa hỗ trợ bật/tắt", StartupCatalog.AccessLabel(row with { CanToggle = false, Source = "Startup" }));
    }
    [TestMethod]
    public async Task StartupOutcomeAndRereadFailureRemainVisibleAndGateFurtherOperations()
    {
        using var model = new MaintenanceViewModel();
        typeof(MaintenanceViewModel).GetField("_journalAvailable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(model, true);
        var row = Item(); await model.ReadAppsCoreAsync(() => ([row], []), startupOnly: true); model.SelectedStartup = row;
        var calls = 0;
        Task<MaintenanceHistoryEntry> Apply(StartupItem selected, bool restore)
        { Assert.AreEqual(row, selected); Assert.IsFalse(restore); calls++; return Task.FromResult(new MaintenanceHistoryEntry(DateTimeOffset.UtcNow, "Startup", "Completed", "Supplied readback verified")); }
        await model.ChangeStartupCoreAsync(false, row, Apply, () => [row with { State = "Đang tắt" }], () => Task.CompletedTask);
        Assert.AreEqual(1, calls); StringAssert.Contains(model.StartupOutcome, "xác minh");
        model.SelectedStartup = model.StartupItems[0]; var reviewed = model.SelectedStartup;
        await model.ChangeStartupCoreAsync(false, reviewed, (_, _) => Task.FromResult(new MaintenanceHistoryEntry(DateTimeOffset.UtcNow, "Startup", "Completed", "Supplied apply")),
            () => throw new IOException("Supplied reread failure"), () => Task.CompletedTask);
        Assert.IsNull(model.SelectedStartup); Assert.IsTrue(model.StartupInventoryStale); Assert.IsFalse(model.CanChangeStartup);
        StringAssert.Contains(model.StartupOutcome, "Chưa xác minh");
        model.SelectedStartup = row;
        await model.ChangeStartupCoreAsync(false, row, Apply, () => [row], () => Task.CompletedTask);
        Assert.AreEqual(1, calls, "A stale inventory cannot invoke the executor a second time.");
    }
    [TestMethod]
    public void MachineApprovalCoreChangesOnlyOwnedFixtureBytesAndRestoresExactOriginal()
    {
        // Fresh isolated HKCU namespace only: never HKLM or actual startup keys.
        var keyPath = @"Software\Nexalyt.Tests\Startup-Admin-" + Guid.NewGuid().ToString("N");
        using var owner = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        try
        {
            using var scope = owner.CreateSubKey(keyPath); using var run = scope.CreateSubKey("Run"); using var approval = scope.CreateSubKey("Approval");
            var row = Item(); var receipt = Receipt(row);
            run.SetValue(row.Name, row.Command, RegistryValueKind.String); approval.SetValue(row.Name, Convert.FromBase64String(row.Approval!), RegistryValueKind.Binary);
            approval.SetValue("Control", "keep", RegistryValueKind.String);
            StartupMachineHelper.ApplyCore(run, approval, row, receipt);
            CollectionAssert.AreEqual(Convert.FromBase64String(receipt.After), (byte[])approval.GetValue(row.Name)!);
            Assert.AreEqual(row.Command, run.GetValue(row.Name)); Assert.AreEqual("keep", approval.GetValue("Control"));
            var disabled = row with { Approval = receipt.After };
            StartupMachineHelper.ApplyCore(run, approval, disabled, receipt with { OriginalReceipt = true });
            CollectionAssert.AreEqual(Convert.FromBase64String(receipt.Before), (byte[])approval.GetValue(row.Name)!);
            run.SetValue(row.Name, "changed"); Assert.ThrowsExactly<IOException>(() => StartupMachineHelper.ApplyCore(run, approval, row, receipt));
            CollectionAssert.AreEqual(Convert.FromBase64String(receipt.Before), (byte[])approval.GetValue(row.Name)!);
            run.SetValue(row.Name, row.Command); approval.DeleteValue(row.Name);
            Assert.Throws<IOException>(() => StartupMachineHelper.ApplyCore(run, approval, row, receipt));
            Assert.IsNull(approval.GetValue(row.Name)); Assert.AreEqual("keep", approval.GetValue("Control"));
        }
        finally { Assert.IsTrue(keyPath.StartsWith(@"Software\Nexalyt.Tests\Startup-Admin-", StringComparison.Ordinal)); owner.DeleteSubKeyTree(keyPath); }
    }
}

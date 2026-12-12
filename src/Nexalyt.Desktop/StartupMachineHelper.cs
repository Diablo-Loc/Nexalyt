using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

// Only the selected existing HKLM Run/Run32 approval value; never creates/deletes
// a value/key, changes a Run command, or manages drivers/security registrations.
internal static class StartupMachineHelper
{
    private sealed record Request(StartupItem Item, StartupReceipt Receipt, string User);
    private sealed record Reply(string Kind, string Digest);
    internal static void Validate(StartupItem row, StartupReceipt receipt)
    {
        if (!StartupManager.MachineSource(row.Source) || !row.CanToggle || row.Name is not { Length: > 0 and <= 255 } || row.Command is not { Length: > 0 and <= 4096 } ||
            row.Publisher is not { Length: > 0 } || row.Approval is null || receipt.Before is not { Length: 16 } || receipt.After is not { Length: 16 } ||
            StartupManager.Protected(row.Name, row.Command, row.Publisher) || receipt.Scope != row.Source || receipt.Name != row.Name ||
            receipt.CommandHash != StartupManager.Hash(row.Command) || receipt.Operation == Guid.Empty) { throw new IOException("MachineStartupRejected"); }
        byte[] before, after;
        try { before = Convert.FromBase64String(receipt.Before); after = Convert.FromBase64String(receipt.After); }
        catch (FormatException error) { throw new IOException("MachineStartupStateInvalid", error); }
        if (!StartupManager.Recognized(before) || !StartupManager.Recognized(after) || before[0] == after[0] ||
            row.Approval != (receipt.OriginalReceipt ? receipt.After : receipt.Before)) { throw new IOException("MachineStartupStateInvalid"); }
    }
    internal static async Task<MaintenanceHistoryEntry> RunAsync(StartupItem row, bool restore)
    {
        var original = restore ? StartupManager.FindRestore(row, StartupManager.RecoveryRecords(MaintenanceJournal.DefaultRoot)) ?? throw new IOException("MachineStartupRestoreMissing") : null;
        var before = row.Approval is { } approval ? Convert.FromBase64String(approval) : throw new IOException("MachineStartupStateMissing");
        var after = (byte[])before.Clone();
        if (!restore) { after[0] = before[0] == 2 ? (byte)3 : (byte)2; Array.Clear(after, 4, 8); if (after[0] == 3) { BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(after, 4); } }
        var receipt = restore ? original! with { OriginalReceipt = true } : new StartupReceipt(row.Name, StartupManager.Hash(row.Command), Convert.ToBase64String(before), Convert.ToBase64String(after)) { Operation = Guid.NewGuid(), Scope = row.Source };
        Validate(row, receipt);
        var evidence = "NXSTARTUP1:" + JsonSerializer.Serialize(receipt); var digest = StartupManager.Hash(evidence);
        using var journal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, Guid.NewGuid(), restore ? StartupManager.RestoreAction : after[0] == 2 ? StartupManager.EnableAction : StartupManager.DisableAction, digest);
        journal.Append("Authorized", evidence);
        using var user = WindowsIdentity.GetCurrent(); using var parent = Process.GetCurrentProcess(); var id = Guid.NewGuid();
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(exe);
        using var pipe = new NamedPipeServerStream("Nexalyt-Startup-" + id.ToString("N"), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        foreach (var arg in new[] { "--startup-machine-helper", id.ToString("N"), parent.Id.ToString(CultureInfo.InvariantCulture), parent.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture) }) { start.ArgumentList.Add(arg); }
        Process? child = null; var committed = false;
        try
        {
            child = await AdministrationSession.StartHelperAsync(start);
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30)); await pipe.WaitForConnectionAsync(stop.Token);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("MachineStartupPeerMismatch"); }
            await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Request(row, receipt, user.User!.Value)), stop.Token);
            var prepared = JsonSerializer.Deserialize<Reply>(await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token));
            if (prepared is not { Kind: "Prepared" } || prepared.Digest != digest) { throw new IOException("MachineStartupPrepareFailed"); }
            journal.Append("Started", evidence); committed = true;
            await RegistryMaintenanceHelper.WriteAsync(pipe, "COMMIT", stop.Token);
            var completed = JsonSerializer.Deserialize<Reply>(await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token)); await AdministrationSession.WaitForHelperExitAsync(child, stop.Token);
            if (completed is not { Kind: "Completed" } || completed.Digest != digest || AdministrationSession.HelperExitCode(child) != 0) { throw new IOException("MachineStartupUnverified"); }
            journal.Append("Completed", evidence);
            return new(DateTimeOffset.UtcNow, "Startup", "Completed", "Đã đọc lại trạng thái khởi động khớp; giữ nguyên Run command.\n" + evidence);
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
        { journal.Append("Cancelled", evidence); return new(DateTimeOffset.UtcNow, "Startup", "Cancelled", "Đã hủy UAC; chưa đổi khởi động."); }
        catch (Exception error) when (error is JsonException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { journal.Append(committed ? "RecoveryRequired" : "Rejected", evidence); throw new IOException("MachineStartupUnverified", error); }
        catch { journal.Append(committed ? "RecoveryRequired" : "Rejected", evidence); throw; }
        finally { pipe.Dispose(); if (child is not null) { await AdministrationSession.WaitForHelperExitAsync(child); child.Dispose(); } }
    }
    // Supplied owned RegistryKey handles exercise the exact compare/write/readback
    // boundary in tests. Product callers only open the fixed HKLM sources below.
    internal static void ApplyCore(RegistryKey run, RegistryKey approval, StartupItem row, StartupReceipt receipt)
    {
        Validate(row, receipt);
        var expected = receipt.OriginalReceipt ? receipt.After : receipt.Before;
        var target = Convert.FromBase64String(receipt.OriginalReceipt ? receipt.Before : receipt.After);
        void Match()
        {
            if (run.GetValue(row.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string != row.Command ||
                approval.GetValueKind(row.Name) != RegistryValueKind.Binary || approval.GetValue(row.Name) is not byte[] observed || Convert.ToBase64String(observed) != expected) { throw new IOException("MachineStartupChanged"); }
        }
        Match(); approval.SetValue(row.Name, target, RegistryValueKind.Binary); approval.Flush();
        if (run.GetValue(row.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string != row.Command ||
            approval.GetValueKind(row.Name) != RegistryValueKind.Binary || approval.GetValue(row.Name) is not byte[] result || !result.SequenceEqual(target)) { throw new IOException("MachineStartupPostcheckFailed"); }
    }
    internal static async Task<int> HelperAsync(string[] args)
    {
        if (args is not ["--startup-machine-helper", var nonce, var pidText, var ticksText] || !Guid.TryParseExact(nonce, "N", out var id) ||
            !int.TryParse(pidText, CultureInfo.InvariantCulture, out var pid) || !long.TryParse(ticksText, CultureInfo.InvariantCulture, out var ticks)) { return 2; }
        using var identity = WindowsIdentity.GetCurrent(); if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { return 3; }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!); using var parent = Process.GetProcessById(pid); using var self = Process.GetCurrentProcess();
        if (parent.StartTime.ToUniversalTime().Ticks != ticks || parent.SessionId != self.SessionId || !string.Equals(parent.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) { return 4; }
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var pipe = new NamedPipeClientStream(".", "Nexalyt-Startup-" + id.ToString("N"), PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10000, stop.Token);
        if (!RegistryMaintenanceHelper.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || server != (uint)pid) { return 5; }
        var request = JsonSerializer.Deserialize<Request>(await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token)) ?? throw new IOException("MachineStartupRequestMissing");
        if (request.User != identity.User?.Value) { return 6; } Validate(request.Item, request.Receipt);
        var view = request.Item.Source.EndsWith("32-bit", StringComparison.Ordinal) ? RegistryView.Registry32 : RegistryView.Registry64;
        using var sourceRoot = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view); using var stateRoot = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        var approvalPath = view == RegistryView.Registry32 ? StartupManager.Approval32Key : StartupManager.ApprovalKey;
        var securityPath = view == RegistryView.Registry32 ? @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run" : StartupManager.RunKey;
        RegistryMaintenanceHelper.ProtectedMachinePath(securityPath); RegistryMaintenanceHelper.ProtectedMachinePath(approvalPath);
        using var run = sourceRoot.OpenSubKey(StartupManager.RunKey, false) ?? throw new IOException("MachineStartupSourceMissing");
        using var approval = stateRoot.OpenSubKey(approvalPath, true) ?? throw new IOException("MachineStartupStateMissing");
        if (StartupManager.Publisher(request.Item.Command) != request.Item.Publisher) { return 7; }
        var digest = StartupManager.Hash("NXSTARTUP1:" + JsonSerializer.Serialize(request.Receipt));
        await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Prepared", digest)), stop.Token);
        if (await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token) != "COMMIT") { return 8; }
        parent.Refresh(); if (parent.HasExited || StartupManager.Publisher(request.Item.Command) != request.Item.Publisher) { return 8; }
        RegistryMaintenanceHelper.ProtectedMachinePath(securityPath); RegistryMaintenanceHelper.ProtectedMachinePath(approvalPath);
        ApplyCore(run, approval, request.Item, request.Receipt);
        await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Completed", digest)), stop.Token); return 0;
    }
}

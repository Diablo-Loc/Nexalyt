using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Nexalyt.Desktop;

// One selected value per UAC. No command execution, key deletion, ACL writes, system configuration or service control.
internal static class RegistryMaintenanceHelper
{
    internal sealed record Request(DeepRegistryReceipt Receipt, bool Restore, string User, bool Trial = false);
    internal sealed record Reply(string Kind, string Text);
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    internal static string Evidence(DeepRegistryReceipt receipt) => DeepRegistry.Marker + JsonSerializer.Serialize(receipt);
    internal static void ProtectedMachinePath(string path)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        var prefix = "";
        foreach (var segment in path.Split('\\'))
        {
            prefix = prefix.Length == 0 ? segment : prefix + "\\" + segment;
            using var key = root.OpenSubKey(prefix, RegistryKeyPermissionCheck.Default, RegistryRights.ReadPermissions) ?? throw new IOException("RegistryAncestorMissing");
            var descriptor = new RawSecurityDescriptor(key.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access).GetSecurityDescriptorBinaryForm(), 0);
            AssertProtectedDescriptor(descriptor);
        }
    }
    internal static void AssertProtectedDescriptor(RawSecurityDescriptor descriptor)
    {
        static bool Trusted(SecurityIdentifier? sid) => sid?.Value is "S-1-5-18" or "S-1-5-32-544" or "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
        if (!Trusted(descriptor.Owner) || descriptor.DiscretionaryAcl is null) { throw new IOException("RegistryAncestorOwnerRejected"); }
        foreach (var entry in descriptor.DiscretionaryAcl)
        {
            if (entry is not CommonAce ace || ace.IsCallback) { throw new IOException("RegistryAclUnsupported"); }
            if ((ace.AceFlags & AceFlags.InheritOnly) != 0) { continue; }
            // CREATOR OWNER is an inheritance placeholder, not Everyone. The actual owner was required trusted above.
            var effective = ace.SecurityIdentifier.Value is "S-1-3-0" or "S-1-3-4" ? descriptor.Owner : ace.SecurityIdentifier;
            var writes = RegistryRights.SetValue | RegistryRights.CreateSubKey | RegistryRights.Delete | RegistryRights.ChangePermissions | RegistryRights.TakeOwnership;
            if (ace.AceQualifier == AceQualifier.AccessAllowed && (ace.AccessMask & (int)writes) != 0 && !Trusted(effective)) { throw new IOException("RegistryAncestorWritableByUntrustedAccount"); }
        }
    }
    internal static async Task<MaintenanceHistoryEntry> RunAsync(DeepRegistryReceipt receipt, bool restore, bool trial = false)
    {
        DeepRegistry.ValidateReceipt(receipt);
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("NormalUiRequired"); }
        using var journal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, Guid.NewGuid(), trial ? "Registry helper · thử riêng" : restore ? "Ứng dụng · khôi phục Registry nâng cao" : "Ứng dụng · Registry nâng cao", StartupManager.Hash(Evidence(receipt)));
        journal.Append("Authorized", Evidence(receipt));
        if (receipt.Hive == RegistryHive.CurrentUser)
        {
            try
            {
                if (!restore) { DeepRegistry.ValidateDelete(receipt); }
                using var key = DeepRegistry.Open(receipt.Hive, receipt.View, receipt.KeyPath, true);
                journal.Append("Started", Evidence(receipt)); DeepRegistry.ChangeCore(key, receipt, restore);
                journal.Append("Completed", Evidence(receipt)); return trial ? new(DateTimeOffset.UtcNow, "Registry helper trial", "Completed", "Owned HKLM value deleted, restored with control unchanged, own leaf removed; helper exit 0.") : Result(receipt, restore);
            }
            catch { journal.Append("RecoveryRequired", Evidence(receipt)); throw; }
        }
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(exe);
        using var parent = Process.GetCurrentProcess(); var id = trial ? Guid.ParseExact(receipt.KeyPath.Split('\\')[^1], "N") : Guid.NewGuid();
        using var pipe = new NamedPipeServerStream("Nexalyt-Registry-" + id.ToString("N"), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        start.ArgumentList.Add("--registry-maintenance-helper"); start.ArgumentList.Add(id.ToString("N"));
        start.ArgumentList.Add(parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)); start.ArgumentList.Add(parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Process? child = null;
        try
        {
            child = await AdministrationSession.StartHelperAsync(start);
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await pipe.WaitForConnectionAsync(stop.Token);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("RegistryHelperPeerMismatch"); }
            await WriteAsync(pipe, JsonSerializer.Serialize(new Request(receipt, restore, identity.User!.Value, trial)), stop.Token);
            var prepared = JsonSerializer.Deserialize<Reply>(await ReadAsync(pipe, stop.Token));
            if (prepared?.Kind != "Prepared" || prepared.Text != StartupManager.Hash(Evidence(receipt))) { throw new IOException("RegistryHelperNotPrepared:" + prepared?.Kind + ":" + prepared?.Text); }
            // Durable exact backup precedes commit. Disconnect before commit cannot mutate.
            journal.Append("Started", Evidence(receipt)); await WriteAsync(pipe, "COMMIT", stop.Token);
            var reply = JsonSerializer.Deserialize<Reply>(await ReadAsync(pipe, stop.Token));
            if (trial)
            {
                if (reply?.Kind != "Deleted") { throw new IOException("RegistryTrialDeleteNotVerified:" + reply?.Kind + ":" + reply?.Text); }
                using (var observed = DeepRegistry.Open(receipt.Hive, receipt.View, receipt.KeyPath, false))
                { if (DeepRegistry.FingerprintWithout(observed) != receipt.After) { throw new IOException("RegistryTrialDeleteReadback"); } }
                journal.Append("Partial", Evidence(receipt)); await WriteAsync(pipe, "RESTORE", stop.Token);
                reply = JsonSerializer.Deserialize<Reply>(await ReadAsync(pipe, stop.Token));
                if (reply?.Kind != "Restored") { throw new IOException("RegistryTrialRestoreNotVerified:" + reply?.Kind + ":" + reply?.Text); }
                using (var observed = DeepRegistry.Open(receipt.Hive, receipt.View, receipt.KeyPath, false))
                { if (DeepRegistry.FingerprintWithout(observed) != receipt.Before) { throw new IOException("RegistryTrialRestoreReadback"); } }
                await WriteAsync(pipe, "FINISH", stop.Token); reply = JsonSerializer.Deserialize<Reply>(await ReadAsync(pipe, stop.Token));
            }
            await AdministrationSession.WaitForHelperExitAsync(child, stop.Token);
            if (reply?.Kind != "Completed" || AdministrationSession.HelperExitCode(child) != 0) { throw new IOException("RegistryHelperNotVerified:" + (reply?.Text ?? "missing reply")); }
            if (trial)
            {
                using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64); using var remaining = root.OpenSubKey(receipt.KeyPath, false);
                if (remaining is not null) { throw new IOException("RegistryTrialCleanupPending"); }
            }
            else
            {
                using var key = DeepRegistry.Open(receipt.Hive, receipt.View, receipt.KeyPath, false);
                if (DeepRegistry.FingerprintWithout(key) != (restore ? receipt.Before : receipt.After)) { throw new IOException("RegistryUiPostCheckFailed"); }
            }
            journal.Append("Completed", Evidence(receipt)); return trial ? new(DateTimeOffset.UtcNow, "Registry helper trial", "Completed", "Owned HKLM value deleted, restored with control unchanged, own leaf removed; helper exit 0.") : Result(receipt, restore);
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
        { journal.Append("Cancelled", "Người dùng từ chối UAC; helper chưa chạy. " + Evidence(receipt)); return new(DateTimeOffset.UtcNow, "Registry HKLM", "Cancelled", "Đã hủy UAC; không có thay đổi Registry."); }
        catch (Exception error) when (error is IOException or TimeoutException or OperationCanceledException or System.ComponentModel.Win32Exception)
        { journal.Append("RecoveryRequired", Evidence(receipt)); throw new IOException("Registry chưa xác minh: " + error.Message + "; HelperExit=" + (child is { HasExited: true } ? AdministrationSession.HelperExitCode(child).ToString(System.Globalization.CultureInfo.InvariantCulture) : "pending"), error); }
        finally
        {
            pipe.Dispose();
            if (child is not null)
            {
                await AdministrationSession.WaitForHelperExitAsync(child); // Retain busy/close guard until kernel exit; never report cleanup from a timeout.
                child.Dispose();
            }
        }
    }
    internal static async Task RunTrialAsync()
    {
        var id = Guid.NewGuid(); var install = Path.Combine(Path.GetTempPath(), "NXRegistryTrial-" + id.ToString("N"));
        var app = new InstalledApplication("Owned fixture · not an installed product", "1", "Fixture", "Isolated trial") { EntryId = "LocalMachine|Registry64|NXRegistryTrial-" + id.ToString("N"), InstallLocation = install };
        var after = StartupManager.Hash("Keep|String|\"owned-control\"");
        var before = StartupManager.Hash("InstallDir|String|" + JsonSerializer.Serialize(install) + "\nKeep|String|\"owned-control\"");
        var receipt = new DeepRegistryReceipt(2, RegistryHive.LocalMachine, RegistryView.Registry64, @"Software\NXRegistryTrial\" + id.ToString("N"), "InstallDir", install, RegistryValueKind.String, before, after, app, install, DateTimeOffset.UtcNow);
        var watch = Stopwatch.StartNew(); string state, details;
        try { var result = await RunAsync(receipt, false, true); state = result.State; details = result.Evidence; }
        catch (Exception error) when (error is not OutOfMemoryException) { state = "Unverified"; details = error.GetType().Name + ": " + error.Message + " | " + error.InnerException?.GetType().Name + ": " + error.InnerException?.Message; }
        // Normal-token diagnostic output, unique CreateNew file only; no privileged arbitrary output path.
        var report = Path.Combine(Path.GetTempPath(), "Nexalyt-RegistryTrial-" + id.ToString("N") + ".json");
        using var file = new FileStream(report, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        JsonSerializer.Serialize(file, new { State = state, Details = details, Operation = id, Source = "owned HKLM fixture only", RealApplicationMutations = 0, ElapsedMs = watch.ElapsedMilliseconds });
    }
    private static void SetupTrial(DeepRegistryReceipt receipt, Guid id)
    {
        var path = @"Software\NXRegistryTrial\" + id.ToString("N");
        var install = Path.Combine(Path.GetTempPath(), "NXRegistryTrial-" + id.ToString("N"));
        if (receipt.KeyPath != path || receipt.View != RegistryView.Registry64 || receipt.Hive != RegistryHive.LocalMachine || receipt.ValueName != "InstallDir" || receipt.Value != install || receipt.InstallRoot != install || receipt.App.EntryId != "LocalMachine|Registry64|NXRegistryTrial-" + id.ToString("N")) { throw new IOException("RegistryTrialScopeRejected"); }
        ProtectedMachinePath("Software");
        using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        {
            using (var existingParent = machine.OpenSubKey(@"Software\NXRegistryTrial", false))
            { if (existingParent is not null) { ProtectedMachinePath(@"Software\NXRegistryTrial"); } }
            using var createdParent = machine.CreateSubKey(@"Software\NXRegistryTrial");
        }
        ProtectedMachinePath(@"Software\NXRegistryTrial");
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using (var existing = root.OpenSubKey(path, false)) { if (existing is not null) { throw new IOException("RegistryTrialAlreadyExists"); } }
        using var key = root.CreateSubKey(path); key.SetValue("InstallDir", install, RegistryValueKind.String); key.SetValue("Keep", "owned-control", RegistryValueKind.String); key.Flush();
        if (DeepRegistry.FingerprintWithout(key) != receipt.Before) { throw new IOException("RegistryTrialSetupMismatch"); }
    }
    private static void CleanupTrial(DeepRegistryReceipt receipt, Guid id)
    {
        var path = @"Software\NXRegistryTrial\" + id.ToString("N"); if (receipt.KeyPath != path) { throw new IOException("RegistryTrialCleanupScope"); }
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using (var key = root.OpenSubKey(path, true))
        {
            if (key is null) { return; }
            var fingerprint = DeepRegistry.FingerprintWithout(key);
            if (fingerprint == receipt.After) { DeepRegistry.ChangeCore(key, receipt, true); }
            if (DeepRegistry.FingerprintWithout(key) != receipt.Before) { throw new IOException("RegistryTrialChangedPreserve"); }
        }
        // Exact generated leaf, no recursion; leave the fixed parent container intact.
        root.DeleteSubKey(path, true);
    }
    private static MaintenanceHistoryEntry Result(DeepRegistryReceipt receipt, bool restore) => new(DateTimeOffset.UtcNow, "Registry nâng cao", "Completed", (restore ? "Đã khôi phục" : "Đã xóa") + " đúng giá trị " + receipt.Hive + " · " + receipt.KeyPath + " · " + receipt.ValueName + "; đọc lại khớp. Giữ nguyên khóa và giá trị khác.");
    internal static async Task WriteAsync(Stream pipe, string text, CancellationToken token)
    {
        var data = Utf8.GetBytes(text); if (data.Length > 16384) { throw new IOException("RegistryWireLimit"); }
        await pipe.WriteAsync(BitConverter.GetBytes(data.Length), token); await pipe.WriteAsync(data, token); await pipe.FlushAsync(token);
    }
    internal static async Task<string> ReadAsync(Stream pipe, CancellationToken token)
    {
        var size = new byte[4]; await pipe.ReadExactlyAsync(size, token); var count = BitConverter.ToInt32(size);
        if (count is < 1 or > 16384) { throw new IOException("RegistryWireLimit"); }
        var data = new byte[count]; await pipe.ReadExactlyAsync(data, token); return Utf8.GetString(data);
    }
    internal static async Task<int> HelperAsync(string[] args)
    {
        if (args is not ["--registry-maintenance-helper", var nonce, var pidText, var ticksText] || !Guid.TryParseExact(nonce, "N", out var id) || !int.TryParse(pidText, out var pid) || !long.TryParse(ticksText, out var ticks)) { return 2; }
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { return 3; }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        using var parent = Process.GetProcessById(pid);
        using var self = Process.GetCurrentProcess();
        if (parent.StartTime.ToUniversalTime().Ticks != ticks || parent.SessionId != self.SessionId || !string.Equals(parent.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) { return 4; }
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var pipe = new NamedPipeClientStream(".", "Nexalyt-Registry-" + id.ToString("N"), PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10000, stop.Token);
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || server != (uint)pid) { return 5; }
        DeepRegistryReceipt? trialReceipt = null;
        try
        {
            var request = JsonSerializer.Deserialize<Request>(await ReadAsync(pipe, stop.Token)) ?? throw new IOException("RegistryRequestMissing");
            var receipt = request.Receipt; DeepRegistry.ValidateReceipt(receipt);
            if (request.User != identity.User?.Value || receipt.Hive != RegistryHive.LocalMachine) { throw new IOException("RegistryHelperAccountOrHiveMismatch"); }
            if (request.Trial) { SetupTrial(receipt, id); trialReceipt = receipt; }
            if (!request.Restore) { DeepRegistry.ValidateDelete(receipt); }
            // Both physical registry views require secure ancestors; include redirected branch for 32-bit.
            var physicalPath = receipt.View == RegistryView.Registry32 ? "Software\\Wow6432Node\\" + receipt.KeyPath[9..] : receipt.KeyPath;
            ProtectedMachinePath(physicalPath);
            using var key = DeepRegistry.Open(receipt.Hive, receipt.View, receipt.KeyPath, true);
            if (DeepRegistry.FingerprintWithout(key) != (request.Restore ? receipt.After : receipt.Before)) { throw new IOException("RegistryHelperStateChanged"); }
            await WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Prepared", StartupManager.Hash(Evidence(receipt)))), stop.Token);
            if (await ReadAsync(pipe, stop.Token) != "COMMIT") { return 6; }
            parent.Refresh(); if (parent.HasExited) { return 6; }
            if (!request.Restore) { DeepRegistry.ValidateDelete(receipt); }
            ProtectedMachinePath(physicalPath); DeepRegistry.ChangeCore(key, receipt, request.Restore);
            if (request.Trial)
            {
                await WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Deleted", "Readback matched")), stop.Token);
                if (await ReadAsync(pipe, stop.Token) != "RESTORE") { throw new IOException("RegistryTrialRestoreNotAcknowledged"); }
                DeepRegistry.ChangeCore(key, receipt, true);
                await WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Restored", "Readback matched")), stop.Token);
                if (await ReadAsync(pipe, stop.Token) != "FINISH") { throw new IOException("RegistryTrialFinishNotAcknowledged"); }
                key.Dispose(); CleanupTrial(receipt, id); trialReceipt = null;
            }
            await WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Completed", "Readback matched")), stop.Token); return 0;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            try { await WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Error", error.GetType().Name + ":" + (error is IOException && error.Message.All(c => char.IsAsciiLetterOrDigit(c)) ? error.Message : "OperationFailed"))), stop.Token); }
            catch (Exception sendError) when (sendError is IOException or OperationCanceledException) { }
            return 7;
        }
        finally { if (trialReceipt is not null) { CleanupTrial(trialReceipt, id); } }
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);
}

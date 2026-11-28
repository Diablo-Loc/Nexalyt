using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

// Explicit owner-consented installed-EXE trial, no real tweak target, no arbitrary elevated path.
internal static class OwnedMachineGpuTrial
{
    private const string ValueName = "LongPathsEnabled";
    private static readonly JsonSerializerOptions ReportOptions = new() { WriteIndented = true };
    internal static string KeyPath(Guid id) => @"Software\NexalytOwnedTweakTrial-" + id.ToString("N");
    private static RegistryKey Open(Guid id)
    {
        var path = KeyPath(id); RegistryMaintenanceHelper.ProtectedMachinePath(path);
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        return root.OpenSubKey(path, false) ?? throw new IOException("OwnedKeyMissing");
    }
    private static void Verify(Guid id, TweakReceipt receipt, bool applied)
    {
        using var key = Open(id); var state = WindowsTweaks.ReadCore(key, ValueName);
        if (state.Identity != receipt.Before.Identity || !state.Exists || state.Value != (applied ? 1 : 0) || key.ValueCount != 2 || key.SubKeyCount != 0 || key.GetValue("Keep") is not string control || control != id.ToString("N")) { throw new IOException("OwnedMachineReadbackMismatch"); }
    }
    internal static async Task RunAsync(string text)
    {
        WindowsTweaks.NormalAccount();
        if (!Guid.TryParseExact(text, "N", out var id)) { throw new IOException("OwnedTrialIdRequired"); }
        if (MessageBox.Show("Chỉ thử trên mục tự tạo:\n\n• Một khóa HKLM Software\\NexalytOwnedTweakTrial-" + text + ". Ghi 0 → 1 → 0, giữ giá trị đối chứng, sau đó xóa đúng khóa thử. Cần một UAC.\n• Một bản sao Nexalyt.exe không chạy; ghi rồi khôi phục lựa chọn GPU cho đúng bản sao này, không thay lựa chọn của ứng dụng khác.\n\nKhông đổi Long Paths/Fast Startup thật, không chạy game, sửa ACL hoặc driver. Lưu lịch sử trước thay đổi. Bạn đồng ý chạy?", "Nexalyt · kiểm chứng HKLM/GPU", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) { return; }
        var folder = Path.Combine(Path.GetTempPath(), "NexalytOwnedMachineGpu-" + text);
        if (Directory.Exists(folder)) { throw new IOException("OwnedFolderAlreadyExists"); }
        Directory.CreateDirectory(folder);
        var events = new List<string>(); var state = "Unverified";
        try
        {
            await MachineAsync(id, events);
            await Task.Run(() => Gpu(folder, events)); state = "Completed";
        }
        catch (IOException error) when (error.Message == "OwnedUacCancelled")
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = root.OpenSubKey(KeyPath(id));
            var cancelled = MaintenanceJournal.ReadRecords(MaintenanceJournal.DefaultRoot, "HKLM helper · mục thử riêng").Any(row => row.State == "Cancelled" && row.Evidence == "UAC refused before helper start");
            state = key is null && cancelled ? "Cancelled" : "Unverified";
            events.Add("UAC declined: helper was not started; owned HKLM key absent=" + (key is null) + "; durable Cancelled history reopened=" + cancelled + ". GPU step not run.");
        }
        catch (Exception error) when (error is not OutOfMemoryException) { events.Add(error.GetType().Name + ": " + error.Message); }
        finally
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "result.json"), JsonSerializer.Serialize(new { State = state, Trial = id, Events = events }, ReportOptions));
        }
        MessageBox.Show(state + "\n" + string.Join("\n", events) + "\n\nBằng chứng: " + folder, "Nexalyt · kết quả mục thử");
    }
    private static async Task MachineAsync(Guid id, List<string> events)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(exe);
        using var journal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, id, "HKLM helper · mục thử riêng", StartupManager.Hash(id.ToString("N")));
        using var parent = Process.GetCurrentProcess(); using var user = WindowsIdentity.GetCurrent();
        using var pipe = new NamedPipeServerStream("Nexalyt-Tweak-" + id.ToString("N"), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        foreach (var arg in new[] { "--machine-tweak-helper", id.ToString("N"), parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) }) { start.ArgumentList.Add(arg); }
        journal.Append("Authorized", KeyPath(id));
        Process? child = null;
        try
        {
            child = Process.Start(start) ?? throw new IOException("OwnedHelperStartFailed");
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30)); var token = stop.Token;
            await pipe.WaitForConnectionAsync(token);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("OwnedHelperPeerMismatch"); }
            var placeholder = new TweakReceipt(1, "machine-long-paths", new(true, 0, new string('0', 64), "Owned placeholder"), 1, DateTimeOffset.UtcNow);
            await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new MachineTweakHelper.Request(placeholder, false, user.User!.Value, true)), token);
            var receipt = JsonSerializer.Deserialize<TweakReceipt>(await RegistryMaintenanceHelper.ReadAsync(pipe, token)) ?? throw new IOException("OwnedReceiptMissing");
            WindowsTweaks.Validate(receipt);
            if (receipt.Id != "machine-long-paths" || receipt.Before.Value != 0 || !receipt.Before.Exists || receipt.After != 1) { throw new IOException("OwnedReceiptRejected"); }
            Verify(id, receipt, false); var evidence = JsonSerializer.Serialize(receipt); journal.Append("Started", evidence);
            await RegistryMaintenanceHelper.WriteAsync(pipe, "COMMIT", token);
            if (await RegistryMaintenanceHelper.ReadAsync(pipe, token) != "APPLIED") { throw new IOException("OwnedApplyMissing"); }
            Verify(id, receipt, true); journal.Append("Partial", "Applied and independently read back; " + evidence);
            await RegistryMaintenanceHelper.WriteAsync(pipe, "RESTORE", token);
            if (await RegistryMaintenanceHelper.ReadAsync(pipe, token) != "RESTORED") { throw new IOException("OwnedRestoreMissing"); }
            Verify(id, receipt, false); journal.Append("Partial", "Exact original restored; " + evidence);
            await RegistryMaintenanceHelper.WriteAsync(pipe, "FINISH", token);
            if (await RegistryMaintenanceHelper.ReadAsync(pipe, token) != "CLEAN") { throw new IOException("OwnedCleanupMissing"); }
            await child.WaitForExitAsync(token);
            if (child.ExitCode != 0) { throw new IOException("OwnedHelperExitUnverified"); }
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64); using var remains = root.OpenSubKey(KeyPath(id));
            if (remains is not null) { throw new IOException("OwnedMachineCleanupPending"); }
            journal.Append("Completed", evidence); events.Add("HKLM: authenticated UAC helper; 0→1→0 independently verified, control preserved, own key removed, helper exit 0.");
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223) { journal.Append("Cancelled", "UAC refused before helper start"); throw new IOException("OwnedUacCancelled", error); }
        catch { journal.Append("RecoveryRequired", KeyPath(id)); throw; }
        finally
        {
            pipe.Dispose();
            if (child is not null) { await child.WaitForExitAsync(); events.Add("Held helper kernel exit: " + child.ExitCode); child.Dispose(); }
        }
    }
    internal static async Task<int> HelperAsync(NamedPipeClientStream pipe, MachineTweakHelper.Request request, Guid id, Process parent, CancellationToken token)
    {
        if (request.Restore || request.Receipt.Id != "machine-long-paths") { throw new IOException("OwnedTrialRequestRejected"); }
        RegistryMaintenanceHelper.ProtectedMachinePath("Software");
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using (var existing = root.OpenSubKey(KeyPath(id))) { if (existing is not null) { throw new IOException("OwnedMachineAlreadyExists"); } }
        TweakReceipt? receipt = null; var restored = false;
        using (var key = root.CreateSubKey(KeyPath(id), true))
        {
            key.SetValue("Keep", id.ToString("N"), RegistryValueKind.String); key.SetValue(ValueName, 0, RegistryValueKind.DWord); key.Flush();
            RegistryMaintenanceHelper.ProtectedMachinePath(KeyPath(id));
            receipt = new(1, "machine-long-paths", WindowsTweaks.ReadCore(key, ValueName), 1, DateTimeOffset.UtcNow);
            try
            {
                await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(receipt), token);
                if (await RegistryMaintenanceHelper.ReadAsync(pipe, token) != "COMMIT" || parent.HasExited) { throw new IOException("OwnedCommitMissing"); }
                WindowsTweaks.ChangeCore(key, ValueName, receipt, false);
                await RegistryMaintenanceHelper.WriteAsync(pipe, "APPLIED", token);
                if (await RegistryMaintenanceHelper.ReadAsync(pipe, token) != "RESTORE") { throw new IOException("OwnedRestoreNotRequested"); }
                WindowsTweaks.ChangeCore(key, ValueName, receipt, true); restored = true;
                await RegistryMaintenanceHelper.WriteAsync(pipe, "RESTORED", token);
                if (await RegistryMaintenanceHelper.ReadAsync(pipe, token) != "FINISH") { throw new IOException("OwnedFinishMissing"); }
                Verify(id, receipt, false);
            }
            finally
            {
                // Restore only if the exact self-applied state still matches; never overwrite an external edit.
                if (!restored && WindowsTweaks.ReadCore(key, ValueName).Value == 1) { WindowsTweaks.ChangeCore(key, ValueName, receipt, true); }
            }
        }
        Verify(id, receipt, false); root.DeleteSubKey(KeyPath(id), true);
        await RegistryMaintenanceHelper.WriteAsync(pipe, "CLEAN", token); return 0;
    }
    private static string OtherGpuFingerprint(RegistryKey key, string app) => StartupManager.Hash(string.Join("\n", key.GetValueNames().Where(name => !name.Equals(app, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).Select(name => name + "|" + key.GetValueKind(name) + "|" + JsonSerializer.Serialize(key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)))));
    private static void Gpu(string folder, List<string> events)
    {
        var app = Path.Combine(folder, "NexalytOwnedGpu.exe"); var source = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(source);
        File.Copy(source, app, false);
        using var fileGuard = File.Open(app, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var key = Registry.CurrentUser.OpenSubKey(AppGpuPreferences.KeyPath, false) ?? throw new IOException("GpuSourceMissing_NoKeyCreated");
        if (key.ValueCount > 1024 || key.GetValueNames().Contains(app, StringComparer.OrdinalIgnoreCase)) { throw new IOException("OwnedGpuScopeRejected"); }
        var others = OtherGpuFingerprint(key, app);
        foreach (var mode in new[] { 1, 2 })
        {
            var receipt = AppGpuPreferences.Preview(app, mode);
            try
            {
                if (receipt.Before is not null) { throw new IOException("OwnedGpuOriginalNotAbsent"); }
                if (AppGpuPreferences.Change(receipt, false).State != "Completed" || !AppGpuPreferences.Pending(MaintenanceJournal.DefaultRoot).Contains(receipt)) { throw new IOException("OwnedGpuApplyUnverified"); }
                if (AppGpuPreferences.Change(receipt, true).State != "Completed") { throw new IOException("OwnedGpuRestoreUnverified"); }
            }
            finally
            {
                if (key.GetValue(app) is string raw && raw == receipt.After) { AppGpuPreferences.Change(receipt, true); }
            }
            if (key.GetValueNames().Contains(app, StringComparer.OrdinalIgnoreCase) || AppGpuPreferences.Pending(MaintenanceJournal.DefaultRoot).Contains(receipt) || others != OtherGpuFingerprint(key, app)) { throw new IOException("OwnedGpuControlOrRestoreMismatch"); }
            events.Add("GPU mode " + mode + ": production preference key, owned EXE only; durable receipt reopened, absent original restored, other preferences unchanged.");
        }
        events.Add("Owned EXE was not executed. This proves preference write/recovery, not Windows GPU selection or FPS effect.");
    }
}

using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

// Owner-approved finite effect experiment, not a product collector or optimization preset.
internal static class RealGpuHklmEffectTrial
{
    internal const string ProbeHash = "E9822B55285BE393B0B805322B7AC64BB2D66437229D3FD2C00CF98E15F059A1";
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private sealed record Observation(string Step, int ExitCode, string Output);
    internal static bool ApprovedProbe(string path) => Path.IsPathFullyQualified(path) && path.EndsWith("NexalytEffectProbe.exe", StringComparison.Ordinal) && File.Exists(path) && new FileInfo(path).Length < 2 * 1024 * 1024 && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) == ProbeHash;
    internal static async Task RunAsync(string text, string source)
    {
        WindowsTweaks.NormalAccount();
        if (!Guid.TryParseExact(text, "N", out var id) || !ApprovedProbe(source)) { throw new IOException("EffectTrialScopeRejected"); }
        if (MessageBox.Show("Đúng hai lượt đã duyệt:\n\n1. GPU: chỉ ứng dụng thử, Windows mặc định → tiết kiệm điện → hiệu năng cao → khôi phục. Mở thiết bị Direct3D để đọc GPU thật, có thể đánh thức GPU rời.\n2. LongPathsEnabled thật: lưu gốc 1, thử 0 trong khoảng ngắn rồi khôi phục 1 ngay (hai UAC). Dùng tiến trình mới đọc tệp tự tạo >260 ký tự. Có ảnh hưởng toàn máy đến tiến trình mở mới trong khoảng thử.\n\nKhông chạy game, sửa Fast Startup/driver/ACL hoặc restart máy. Nếu có xung đột thì giữ bằng chứng, không ghi đè. Không mở ứng dụng khác trong lượt này; hãy xác nhận cả UAC áp dụng và khôi phục. Chạy hai lượt?", "Nexalyt · kiểm chứng hiệu lực đã duyệt", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) { return; }
        var folder = Path.Combine(Path.GetTempPath(), "NexalytRealEffect-" + id.ToString("N"));
        if (Directory.Exists(folder)) { throw new IOException("EffectFolderExists"); }
        using var user = WindowsIdentity.GetCurrent(); var security = new DirectorySecurity(); security.SetAccessRuleProtection(true, false); security.SetOwner(user.User!);
        foreach (var sid in new[] { user.User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
        { security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); }
        new DirectoryInfo(folder).Create(security);
        var exe = Path.Combine(folder, "NexalytEffectProbe.exe"); File.Copy(source, exe, false);
        if (!ApprovedProbe(exe)) { throw new IOException("EffectCopyHashRejected"); }
        // Keep exact executable bytes stable throughout every observation and recovery.
        using var held = File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
        var observations = new List<Observation>(); var events = new List<string>(); var state = "Unverified";
        try
        {
            await GpuAsync(exe, observations, events);
            await LongPathsAsync(exe, folder, observations, events);
            state = "Completed";
        }
        catch (Exception error) when (error is not OutOfMemoryException) { events.Add(error.GetType().Name + ": " + error.Message); }
        finally
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "result.json"), JsonSerializer.Serialize(new { State = state, Trial = id, ProbeHash, Observations = observations, Events = events }, Options));
        }
        MessageBox.Show(state + "\n" + string.Join("\n", events) + "\n\nBằng chứng: " + folder, "Nexalyt · hiệu lực và khôi phục");
    }
    private static async Task Observe(string exe, string mode, string step, List<Observation> observations)
    {
        if (mode is not ("--gpu" or "--longpath") || !ApprovedProbe(exe)) { throw new IOException("EffectProbeChanged"); }
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe)!, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(mode);
        using var process = Process.Start(start) ?? throw new IOException("EffectProbeStartFailed");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token); var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token); var text = await output + await errors;
            if (text.Length > 4096) { throw new IOException("EffectOutputLimit"); }
            observations.Add(new(step, process.ExitCode, text));
            if (mode == "--gpu" && process.ExitCode != 0 || mode == "--longpath" && process.ExitCode is not (0 or 10 or 11)) { throw new IOException("EffectProbeUnexpectedExit"); }
        }
        finally
        {
            // Only this held, hash-verified owned read-only probe; no servicing/game/UI process.
            if (!process.HasExited) { process.Kill(); await process.WaitForExitAsync(); }
        }
    }
    private static string GpuOthers(RegistryKey key, string exe) => StartupManager.Hash(string.Join("\n", key.GetValueNames().Where(name => !name.Equals(exe, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).Select(name => name + "|" + key.GetValueKind(name) + "|" + JsonSerializer.Serialize(key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)))));
    private static async Task GpuAsync(string exe, List<Observation> observations, List<string> events)
    {
        using var key = Registry.CurrentUser.OpenSubKey(AppGpuPreferences.KeyPath, false) ?? throw new IOException("GpuSourceMissing");
        if (key.ValueCount > 1024 || key.GetValueNames().Contains(exe, StringComparer.OrdinalIgnoreCase)) { throw new IOException("EffectGpuTargetNotFresh"); }
        var others = GpuOthers(key, exe);
        await Observe(exe, "--gpu", "GPU original Windows default", observations);
        foreach (var mode in new[] { 1, 2 })
        {
            var receipt = AppGpuPreferences.Preview(exe, mode);
            if (receipt.Before is not null) { throw new IOException("EffectGpuBaselineChanged"); }
            Exception? failure = null;
            try
            {
                if (AppGpuPreferences.Change(receipt, false).State != "Completed") { throw new IOException("EffectGpuApplyUnverified"); }
                await Observe(exe, "--gpu", "GPU preference " + mode, observations);
            }
            catch (Exception error) when (error is not OutOfMemoryException) { failure = error; }
            finally
            {
                try { RestoreGpu(key, receipt); }
                catch (Exception error) when (error is not OutOfMemoryException) { failure = failure is null ? error : new AggregateException(failure, error); }
            }
            if (failure is not null) { throw new IOException("EffectGpuFailedOrRecoveryRequired", failure); }
            if (AppGpuPreferences.Pending(MaintenanceJournal.DefaultRoot).Contains(receipt) || GpuOthers(key, exe) != others) { throw new IOException("EffectGpuHistoryOrOtherStateChanged"); }
            events.Add("GPU preference " + mode + " exact absent original restored; other preferences unchanged.");
        }
        await Observe(exe, "--gpu", "GPU restored Windows default", observations);
        events.Add("GPU physical adapter evidence recorded; no FPS/performance claim.");
    }
    private static void RestoreGpu(RegistryKey key, GpuPreferenceReceipt receipt)
    {
        if (key.GetValue(receipt.Path) is string current && current == receipt.After) { AppGpuPreferences.Change(receipt, true); }
        if (key.GetValueNames().Contains(receipt.Path, StringComparer.OrdinalIgnoreCase)) { throw new IOException("EffectGpuRecoveryRequired"); }
    }
    private static TweakState MachineState()
    {
        using var key = WindowsTweaks.Open("machine-long-paths", false); return WindowsTweaks.ReadCore(key, "LongPathsEnabled");
    }
    private static bool Matches(TweakState left, TweakState right) => left.Identity == right.Identity && left.Exists == right.Exists && left.Value == right.Value && left.StringValue == right.StringValue && left.RawValue == right.RawValue;
    internal static bool ExpectedLongPathRead(int exit, string output, bool enabled)
    {
        var lines = output.Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
        // Error 3 is accepted only in the disabled middle observation, bracketed by
        // successful reads of the same held probe/owned marker before and after.
        return enabled ? exit == 0 && lines.Contains("Win32Error=0") && lines.Contains("OwnedMarkerRead=true") :
            exit == 10 && lines.Contains("Win32Error=206") || exit == 11 && lines.Contains("Win32Error=3");
    }
    private static async Task LongPathsAsync(string exe, string folder, List<Observation> observations, List<string> events)
    {
        var before = MachineState();
        if (!before.Supported || !before.Exists || before.Value != 1) { throw new IOException("EffectLongPathsOriginalMustBeOne"); }
        var path = Path.Combine(folder, "probe-fixture"); for (var index = 0; index < 4; index++) { path = Path.Combine(path, new string('a', 64)); }
        Directory.CreateDirectory(path); await File.WriteAllBytesAsync(Path.Combine(path, "marker.bin"), [78]);
        await Observe(exe, "--longpath", "LongPaths original 1", observations);
        if (!ExpectedLongPathRead(observations[^1].ExitCode, observations[^1].Output, true)) { throw new IOException("EffectLongPathsBaselineNotReadable"); }
        var receipt = new TweakReceipt(1, "machine-long-paths", before, 0, DateTimeOffset.UtcNow);
        Exception? failure = null;
        try
        {
            if ((await WindowsTweaks.ChangeAsync(receipt, false)).State != "Completed") { throw new IOException("EffectMachineApplyNotCompleted"); }
            await Observe(exe, "--longpath", "LongPaths temporary 0", observations);
            if (!ExpectedLongPathRead(observations[^1].ExitCode, observations[^1].Output, false)) { throw new IOException("EffectLongPathsDifferenceUnproven"); }
        }
        catch (Exception error) when (error is not OutOfMemoryException) { failure = error; }
        finally
        {
            try { await RestoreMachine(receipt); }
            catch (Exception error) when (error is not OutOfMemoryException) { failure = failure is null ? error : new AggregateException(failure, error); }
        }
        if (failure is not null) { throw new IOException("EffectMachineFailedOrRecoveryRequired", failure); }
        if (WindowsTweaks.Pending(MaintenanceJournal.DefaultRoot).Contains(receipt)) { throw new IOException("EffectMachineHistoryNotRestored"); }
        await Observe(exe, "--longpath", "LongPaths restored 1", observations);
        if (!ExpectedLongPathRead(observations[^1].ExitCode, observations[^1].Output, true)) { throw new IOException("EffectLongPathsRestoredBehaviorUnverified"); }
        events.Add("LongPathsEnabled 1→0→1 via production helper; exact original restored, both held helper success exits verified. Fresh-process behavior recorded.");
    }
    private static async Task RestoreMachine(TweakReceipt receipt)
    {
        var before = receipt.Before; var now = MachineState();
        if (now.Identity == before.Identity && now.Exists && now.Value == 0)
        {
            if ((await WindowsTweaks.ChangeAsync(receipt, true)).State != "Completed") { throw new IOException("EffectMachineRecoveryRequired"); }
        }
        if (!Matches(MachineState(), before)) { throw new IOException("EffectMachineOriginalNotRestored"); }
    }
}

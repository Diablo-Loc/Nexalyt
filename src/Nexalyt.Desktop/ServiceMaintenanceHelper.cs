using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace Nexalyt.Desktop;

// One authenticated selected start-type change. Existing framing, installed-file and pipe-peer trust are reused.
internal static class ServiceMaintenanceHelper
{
    private sealed record Request(ServiceReceipt Receipt, bool Restore, string User);
    private sealed record Reply(string Kind, string Digest);
    internal static string Evidence(ServiceReceipt r) => ServiceCatalog.Marker + JsonSerializer.Serialize(r);
    internal static async Task<MaintenanceHistoryEntry> RunAsync(ServiceReceipt receipt, bool restore)
    {
        ServiceCatalog.Validate(receipt);
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("NormalUiRequired"); }
        var evidence = Evidence(receipt); var digest = StartupManager.Hash(evidence);
        using var journal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, Guid.NewGuid(), restore ? ServiceCatalog.RestoreAction : ServiceCatalog.ApplyAction, digest);
        journal.Append("Authorized", evidence);
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(exe);
        using var parent = Process.GetCurrentProcess(); var id = Guid.NewGuid();
        using var pipe = new NamedPipeServerStream("Nexalyt-Service-" + id.ToString("N"), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        start.ArgumentList.Add("--service-maintenance-helper"); start.ArgumentList.Add(id.ToString("N")); start.ArgumentList.Add(parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)); start.ArgumentList.Add(parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Process? child = null;
        try
        {
            child = Process.Start(start) ?? throw new IOException("ServiceHelperStartFailed");
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30)); await pipe.WaitForConnectionAsync(stop.Token);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("ServiceHelperPeerMismatch"); }
            await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Request(receipt, restore, identity.User!.Value)), stop.Token);
            var prepared = JsonSerializer.Deserialize<Reply>(await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token));
            if (prepared is not { Kind: "Prepared" } || prepared.Digest != digest) { throw new IOException("ServiceHelperRejectedPreview"); }
            journal.Append("Started", evidence); await RegistryMaintenanceHelper.WriteAsync(pipe, "COMMIT", stop.Token);
            var reply = JsonSerializer.Deserialize<Reply>(await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token));
            await child.WaitForExitAsync(stop.Token);
            if (reply is not { Kind: "Completed" } || reply.Digest != digest || child.ExitCode != 0) { throw new IOException("ServiceHelperNotVerified"); }
            using var scm = ServiceCatalog.OpenManager(); using var service = ServiceCatalog.Open(scm, receipt.Before.Name, false);
            var after = ServiceCatalog.Query(service, receipt.Before.Name);
            if (after.Fingerprint != receipt.Before.Fingerprint || after.Start != (restore ? receipt.Before.Start : receipt.After) || after.State != 1) { throw new IOException("ServiceUiReadbackMismatch"); }
            journal.Append("Completed", evidence);
            return new(DateTimeOffset.UtcNow, restore ? ServiceCatalog.RestoreAction : ServiceCatalog.ApplyAction, "Completed", "Đã " + (restore ? "khôi phục" : "đổi") + " kiểu khởi động và đọc lại khớp; helper đã thoát. Không chạy/dừng dịch vụ. " + receipt.Label);
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)
        { journal.Append("Cancelled", evidence); return new(DateTimeOffset.UtcNow, "Services", "Cancelled", "Bạn đã hủy UAC; chưa đổi cấu hình dịch vụ."); }
        catch (Exception e) when (e is IOException or OperationCanceledException or System.ComponentModel.Win32Exception)
        { journal.Append("RecoveryRequired", evidence); throw new IOException("ServiceChangeUnverified", e); }
        finally { pipe.Dispose(); if (child is not null) { await child.WaitForExitAsync(); child.Dispose(); } }
    }
    // Explicit development invocation on an already-created unique owned service; creates/starts/deletes no service.
    internal static async Task TrialAsync(string id)
    {
        if (!Guid.TryParseExact(id, "N", out var guid)) { throw new IOException("ServiceTrialIdRejected"); }
        using var scm = ServiceCatalog.OpenManager(); using var handle = ServiceCatalog.Open(scm, "NXSCTrial_" + guid.ToString("N"), false);
        var before = ServiceCatalog.Query(handle, "NXSCTrial_" + guid.ToString("N"));
        if (before.Start != 3 || before.Display != "Nexalyt owned service trial" || before.Publisher != "Nexalyt Owned Validation") { throw new IOException("ServiceTrialNotOwned"); }
        var receipt = new ServiceReceipt(1, before, 4, DateTimeOffset.UtcNow); ServiceCatalog.Validate(receipt);
        var watch = Stopwatch.StartNew(); string state = "Unverified"; string result = ""; uint? changed = null; uint? restored = null;
        try
        {
            var applied = await RunAsync(receipt, false); result = applied.Evidence;
            if (applied.State != "Completed") { state = applied.State; return; }
            changed = ServiceCatalog.Query(handle, before.Name).Start;
            var recovered = await RunAsync(receipt, true); result += "\n" + recovered.Evidence;
            restored = ServiceCatalog.Query(handle, before.Name).Start;
            state = recovered.State == "Completed" && changed == 4 && restored == 3 ? "Completed" : "RecoveryRequired";
        }
        finally
        {
            var after = ServiceCatalog.Query(handle, before.Name);
            var report = Path.Combine(Path.GetTempPath(), "Nexalyt-ServiceTrial-" + guid.ToString("N") + "-" + Guid.NewGuid().ToString("N") + ".json");
            using var output = new FileStream(report, FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(output, new { State = state, Service = before.Name, BeforeStart = before.Start, DisabledStart = changed, RestoredStart = restored, Status = after.State, SameConfiguration = before.Fingerprint == after.Fingerprint, HelperExitRequiredForCompleted = true, ElapsedMs = watch.ElapsedMilliseconds, Details = result });
        }
    }
    internal static async Task<int> HelperAsync(string[] args)
    {
        if (args is not ["--service-maintenance-helper", var nonce, var pidText, var ticksText] || !Guid.TryParseExact(nonce, "N", out var id) || !int.TryParse(pidText, out var pid) || !long.TryParse(ticksText, out var ticks)) { return 2; }
        using var identity = WindowsIdentity.GetCurrent(); if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { return 3; }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!); using var parent = Process.GetProcessById(pid); using var self = Process.GetCurrentProcess();
        if (parent.StartTime.ToUniversalTime().Ticks != ticks || parent.SessionId != self.SessionId || !string.Equals(parent.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) { return 4; }
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var pipe = new NamedPipeClientStream(".", "Nexalyt-Service-" + id.ToString("N"), PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10000, stop.Token);
        if (!RegistryMaintenanceHelper.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || server != (uint)pid) { return 5; }
        try
        {
            var request = JsonSerializer.Deserialize<Request>(await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token)) ?? throw new IOException("ServiceRequestMissing");
            if (request.User != identity.User?.Value) { throw new IOException("ServiceAccountMismatch"); }
            var receipt = request.Receipt; ServiceCatalog.Validate(receipt);
            RegistryMaintenanceHelper.ProtectedMachinePath(@"SYSTEM\CurrentControlSet\Services\" + receipt.Before.Name);
            using var scm = ServiceCatalog.OpenManager(); using var service = ServiceCatalog.Open(scm, receipt.Before.Name, true);
            ServiceCatalog.Match(ServiceCatalog.Query(service, receipt.Before.Name), receipt, request.Restore);
            var digest = StartupManager.Hash(Evidence(receipt)); await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Prepared", digest)), stop.Token);
            if (await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token) != "COMMIT") { return 6; }
            parent.Refresh(); if (parent.HasExited) { return 6; }
            RegistryMaintenanceHelper.ProtectedMachinePath(@"SYSTEM\CurrentControlSet\Services\" + receipt.Before.Name);
            ServiceCatalog.Apply(service, receipt, request.Restore);
            await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Completed", digest)), stop.Token); return 0;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        { try { await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Error", "ServiceOperationRejected")), stop.Token); } catch (Exception send) when (send is IOException or OperationCanceledException) { } return 7; }
    }
}

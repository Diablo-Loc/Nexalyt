using System.IO;

namespace Nexalyt.Desktop;

internal sealed record RefreshMaintenance(string State, string Detail, bool Attempted);

// Fixed follow-through after verified integrity. No services, policy, network or direct file deletion.
internal static class WindowsRefreshMaintenance
{
    internal const byte Request = 243;
    internal const byte VerificationRequest = 244;
    internal static async Task<RefreshResult> RunAsync(Guid operation, Func<WindowsRepairTask, Task<RepairResult>> run,
        Action<RefreshResult> persist, IProgress<RefreshProgress> progress, Func<bool> canContinue,
        Func<WindowsServicingState> servicing, bool verifyOnly, CancellationToken token, bool waitForWorkers = false, Func<int, Task>? onWaiting = null)
    {
        RefreshResult? current = null;
        var attempted = false;
        RefreshResult Finish(string overall, string state, string detail, bool restart = false)
        {
            current ??= new(operation, overall, restart, false, Enumerable.Range(0, 4).Select(index =>
                new RefreshProgress(index, index == 0 ? restart ? "RestartRequired" : "Partial" : "Skipped", index == 0 ? detail : "")).ToArray()) { VerificationOnly = verifyOnly };
            var steps = current.Steps.ToArray();
            if (steps[1].State == "Completed" && steps[2].State == "Completed")
            { steps[3] = new(3, state == "Verified" || state == "NotNeeded" ? "Completed" : restart ? "RestartRequired" : "Partial", detail); }
            var final = current with { State = overall, RestartRequired = restart, Steps = steps, Maintenance = new(state, detail, attempted) };
            persist(final); foreach (var step in final.Steps) { progress.Report(step); } return final;
        }
        void Snapshot(RefreshResult result)
        {
            current = result;
            // Core integrity success is not a terminal success for the full authorized run.
            persist(result with { State = result.State == "Completed" ? "Running" : result.State,
                Maintenance = new(result.State is "Running" or "Completed" ? "Pending" : "Skipped", "Component maintenance pending; no cleanup performed.", false) });
        }
        async Task<RepairResult> Invoke(WindowsRepairTask task, string detail)
        {
            token.ThrowIfCancellationRequested();
            if (!canContinue()) { throw new OperationCanceledException(); }
            if (verifyOnly && task != WindowsRepairTask.AnalyzeComponents) { throw new IOException("MaintenanceVerificationMutationRejected"); }
            if (task == WindowsRepairTask.CleanComponents) { attempted = true; }
            var step = new RefreshProgress(3, "Running", detail, task);
            current = current! with { State = "Running", Steps = current!.Steps.Take(3).Append(step).ToArray(), Maintenance = new("Running", detail, attempted) };
            persist(current); progress.Report(step); return await run(task);
        }
        async Task<WindowsServicingState> Readiness()
        {
            var status = servicing();
            // Give a worker started by the preceding tool time to close. Never
            // infer inactivity from low CPU or bypass an unresolved busy signal.
            for (var i = 0; i < 30 && status.ActiveTask && !status.RestartRequired && waitForWorkers; i++)
            {
                if (!canContinue()) { throw new OperationCanceledException(); }
                if (onWaiting is not null && i % 5 == 0) { await onWaiting(current is null ? 0 : 3); }
                await Task.Delay(TimeSpan.FromSeconds(2), token);
                status = servicing();
            }
            return status;
        }
        try
        {
            token.ThrowIfCancellationRequested();
            if (!canContinue()) { throw new OperationCanceledException(); }
            var preflight = await Readiness();
            if (preflight.RestartRequired) { return Finish("RestartRequired", "Skipped", "Windows requires a restart before maintenance.", true); }
            if (preflight.ActiveTask) { return Finish("Partial", "Blocked", "Another Windows servicing or installation task is active."); }
            var core = await WindowsRefresh.RunCoreAsync(operation, run, Snapshot, progress, canContinue, verifyOnly, token);
            current = core;
            if (core.State != "Completed")
            { var skipped = core with { Maintenance = new("Skipped", "Windows integrity was not verified; component cleanup was not started.", false) }; persist(skipped); return skipped; }
            preflight = await Readiness();
            if (preflight.RestartRequired) { return Finish("RestartRequired", "Skipped", "Windows requires a restart before component maintenance.", true); }
            if (preflight.ActiveTask) { return Finish("Partial", "Blocked", "Windows integrity passed; another servicing task prevents component maintenance."); }
            var analysis = await Invoke(WindowsRepairTask.AnalyzeComponents, "Analyzing replaced Windows components.");
            if (analysis.Restart) { return Finish("RestartRequired", "RestartRequired", "Windows requires a restart before component verification.", true); }
            if (analysis.ExitCode == 0 && analysis.State == "NotNeeded")
            { return Finish("Completed", "NotNeeded", "Windows integrity passed; component cleanup is not recommended."); }
            if (analysis.ExitCode != 0 || analysis.State != "Ready")
            { return Finish("Partial", "Unverified", "Windows integrity passed; component cleanup eligibility could not be verified."); }
            if (verifyOnly) { return Finish("Partial", "Partial", "Windows integrity passed; component cleanup is still recommended. No cleanup performed in verification mode."); }
            preflight = await Readiness();
            if (preflight.RestartRequired) { return Finish("RestartRequired", "Skipped", "Windows requires a restart before component cleanup.", true); }
            if (preflight.ActiveTask) { return Finish("Partial", "Blocked", "Windows became busy; component cleanup was not started."); }
            var clean = await Invoke(WindowsRepairTask.CleanComponents, "Cleaning replaced Windows components.");
            if (clean.Restart) { return Finish("RestartRequired", "RestartRequired", "Windows requires a restart to verify component cleanup.", true); }
            if (clean.ExitCode != 0 || clean.State != "Partial")
            { return Finish("Partial", clean.State == "Failed" ? "Failed" : "Unverified", "Component cleanup did not produce a verified result; keep the tool log."); }
            var after = await Invoke(WindowsRepairTask.AnalyzeComponents, "Verifying component maintenance.");
            if (after.Restart) { return Finish("RestartRequired", "RestartRequired", "Windows requires a restart to verify component cleanup.", true); }
            if (after.ExitCode != 0 || after.State != "NotNeeded")
            { return Finish("Partial", "Unverified", "Component cleanup was attempted; the recheck did not confirm completion."); }
            foreach (var task in new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.VerifyFiles })
            {
                var verified = await Invoke(task, "Verifying Windows integrity after component maintenance.");
                if (verified.Restart) { return Finish("RestartRequired", "RestartRequired", "Windows requires a restart to verify maintenance.", true); }
                if (verified.ExitCode != 0 || verified.State != "Completed" || verified.Evidence != RepairEvidence.Healthy)
                { return Finish("Partial", "Unverified", "Windows integrity was not verified after component maintenance."); }
            }
            return Finish("Completed", "Verified", "Component cleanup and subsequent Windows integrity checks passed.");
        }
        catch (OperationCanceledException)
        { return Finish(attempted || current?.RepairAttempted == true ? "Partial" : "Cancelled", "Unverified", "Run stopped between tools; completion was not verified."); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Security.SecurityException or System.Security.Cryptography.CryptographicException)
        { return Finish("Unverified", "Unverified", "Maintenance result could not be verified; no automatic retry."); }
    }
}

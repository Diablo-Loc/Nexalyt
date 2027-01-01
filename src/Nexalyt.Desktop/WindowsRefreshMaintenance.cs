using System.IO;

namespace Nexalyt.Desktop;

internal sealed record RefreshMaintenance(string State, string Detail, bool Attempted);

// Fixed follow-through after verified integrity. No services, policy, network or direct file deletion.
internal static class WindowsRefreshMaintenance
{
    internal const byte Request = 243;
    internal const int WorkerWaitSeconds = 300;
    internal const int BusyWaitSeconds = 60;

    // DISM and SFC can outlive their CLI in the servicing worker. Wait for
    // positive clearance, even if the process is quiet or its PID changes.
    internal static async Task<WindowsServicingState> WaitForIdleAsync(
        Func<WindowsServicingState> servicing, Func<bool> connected, CancellationToken token,
        Func<Task>? notify = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        delay ??= Task.Delay;
        const int interval = 2;
        var otherBusySeconds = 0;
        for (var elapsed = 0; ; elapsed += interval)
        {
            token.ThrowIfCancellationRequested();
            if (!connected()) { throw new OperationCanceledException(); }
            var status = WindowsServicingState.Observe(servicing);
            if (status.Unreadable || !status.ActiveTask || status.RestartRequired || elapsed >= WorkerWaitSeconds ||
                !status.TiWorkerPresent && otherBusySeconds >= BusyWaitSeconds) { return status; }
            if (!status.TiWorkerPresent) { otherBusySeconds += interval; }
            if (notify is not null && elapsed % 10 == 0) { await notify(); }
            token.ThrowIfCancellationRequested();
            await delay(TimeSpan.FromSeconds(interval), token);
        }
    }
    internal const byte VerificationRequest = 244;
    internal static async Task<RefreshResult> RunAsync(Guid operation, Func<WindowsRepairTask, Task<RepairResult>> run,
        Action<RefreshResult> persist, IProgress<RefreshProgress> progress, Func<bool> canContinue,
        Func<WindowsServicingState> servicing, bool verifyOnly, CancellationToken token, bool waitForWorkers = false, Func<int, Task>? onWaiting = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        RefreshResult? current = null;
        var attempted = false;
        RefreshResult Finish(string overall, string state, string detail, bool restart = false, int? exit = null, WindowsRepairTask? unavailable = null)
        {
            current ??= new(operation, overall, restart, false, Enumerable.Range(0, 4).Select(index =>
                new RefreshProgress(index, index == 0 ? restart ? "RestartRequired" : "Partial" : "Skipped", index == 0 ? detail : "")).ToArray()) { VerificationOnly = verifyOnly };
            var steps = current.Steps.ToArray();
            if (exit.HasValue) { detail += FormattableString.Invariant($" Exit={exit}."); }
            if (steps[1].State == "Completed" && steps[2].State == "Completed")
            { steps[3] = new(3, state == "Verified" || state == "NotNeeded" ? "Completed" : restart ? "RestartRequired" : "Partial", detail,
                exit.HasValue ? steps[3].Task : unavailable); }
            else if (restart && steps[3].State == "Skipped" && !steps.Any(s => s.State == "RestartRequired"))
            { steps[3] = new(3, "RestartRequired", "Windows requires a restart before maintenance."); }
            var final = current with { State = overall, RestartRequired = restart, RecoverySuggested = !restart && overall is "Partial" or "Failed" && current.RecoverySuggested,
                Steps = steps, Maintenance = new(state, detail, attempted) };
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
            persist(current); progress.Report(step);
            var result = await run(task);
            if (result.ExitCode == 1223 || result.State == "Cancelled") { throw new OperationCanceledException(); }
            return result;
        }
        // An expired wait must not start a second full wait for the same busy period.
        var waitExpired = false;
        // MoUsoCoreWorker can remain resident. Only the non-mutating checks may
        // proceed on this signal alone. The probe checks MSI and other workers first.
        bool coordinatorObserved = false;
        WindowsServicingState ForChecks()
        {
            var state = servicing();
            if (!state.CoordinatorOnly) { return state; }
            coordinatorObserved = true;
            return new(false, false);
        }
        Task<WindowsServicingState> CheckReadiness() => AwaitReady(ForChecks);
        Task<WindowsServicingState> Readiness() => AwaitReady(servicing);
        async Task<WindowsServicingState> AwaitReady(Func<WindowsServicingState> probe)
        {
            var status = waitForWorkers && !waitExpired
                ? await WaitForIdleAsync(probe, canContinue, token, onWaiting is null ? null : () => onWaiting(current is null ? 0 : 3), delay)
                : WindowsServicingState.Observe(probe);
            waitExpired = status.ActiveTask;
            return status;
        }

        // One extra read-only invocation at most. The maximum remains eleven tool records.
        // Never retry writes, access denials, missing sources or a broken hand-off.
        var retried = false;
        async Task<RepairResult> CheckWithBusyRetry(WindowsRepairTask task)
        {
            var first = await run(task);
            if (!waitForWorkers || verifyOnly || retried || task is not (WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles) ||
                first is not { State: "Failed", Restart: false, ExitCode: 1618 or unchecked((int)0x800F0902) } ||
                current is not { RepairAttempted: false } || token.IsCancellationRequested || !canContinue()) { return first; }
            var index = task == WindowsRepairTask.ScanHealth ? 1 : 2;
            if (onWaiting is not null) { await onWaiting(index); }
            await (delay ?? Task.Delay)(TimeSpan.FromSeconds(2), token);
            var status = await WaitForIdleAsync(ForChecks, canContinue, token,
                onWaiting is null ? null : () => onWaiting(index), delay);
            if (status.RestartRequired) { return first with { Restart = true }; }
            if (status.ActiveTask) { waitExpired = true; return first; }
            retried = true;
            var retry = new RefreshProgress(index, "Running", "Retrying read-only check after Windows became idle.", task);
            current = current with { Steps = current.Steps.Select(s => s.Step == index ? retry : s).ToArray() };
            Snapshot(current);
            progress.Report(retry);
            token.ThrowIfCancellationRequested();
            if (!canContinue()) { throw new OperationCanceledException(); }
            status = WindowsServicingState.Observe(ForChecks);
            if (status.RestartRequired) { return first with { Restart = true }; }
            if (status.ActiveTask) { return first; }
            return await run(task);
        }

        async Task<RefreshResult> CompleteAsync(string state, string detail)
        {
            // The final analysis or integrity recheck can leave TiWorker running
            // again. Drain it before DNS and the independently gated cleanup.
            if (waitForWorkers && !verifyOnly)
            {
                var handoff = await CheckReadiness();
                if (handoff.RestartRequired) { return Finish("RestartRequired", "RestartRequired", "Windows requires a restart before further maintenance.", true); }
                // A busy timeout cannot erase verified integrity or grant follow-up
                // actions. Each later phase rechecks its own guard before acting.
            }
            return Finish("Completed", state, detail);
        }
        try
        {
            token.ThrowIfCancellationRequested();
            if (!canContinue()) { throw new OperationCanceledException(); }
            var preflight = await CheckReadiness();
            if (preflight.RestartRequired) { return Finish("RestartRequired", "Skipped", "Windows requires a restart before maintenance.", true); }
            if (preflight.Unreadable) { return Finish("Partial", "Blocked", "Servicing status unavailable."); }
            if (preflight.ActiveTask) { return Finish("Partial", "Blocked", $"ServicingBusy:{preflight.HoldCode}"); }
            var scanStarted = DateTime.UtcNow;
            var core = await WindowsRefresh.RunCoreAsync(operation, CheckWithBusyRetry, Snapshot, progress, canContinue, verifyOnly, token, continueReadOnlyChecks: !verifyOnly, beforeFallback: CheckReadiness, beforeRepair: waitForWorkers || coordinatorObserved ? Readiness : null);
            current = core;
            if (core.State != "Completed")
            {
                if (core is { UnparsedCheck: WindowsRepairTask.ScanHealth, Steps: [_, _, { State: "Skipped" }, _] })
                {
                    // The fallback already exhausted its wait. A blocked check
                    // permits only the existing independently guarded hand-off.
                    return Finish("Partial", "Blocked", core.Steps[2].Detail);
                }
                if (!verifyOnly && !core.RestartRequired && waitForWorkers &&
                    (core.UnparsedCheck is not null || core.State is "Failed" or "Partial" && core.Steps.Any(s => s.State is "Partial" or "Failed")))
                {
                    // A read-only scan can leave TiWorker active even when no repair was attempted.
                    var handoff = await CheckReadiness();
                    if (handoff.RestartRequired)
                    { return Finish("RestartRequired", "Skipped", "Windows requires a restart before further maintenance.", true); }
                }
                var skipped = core with { Maintenance = new("Skipped", "Windows integrity was not verified; component cleanup was not started.", false) };
                persist(skipped);
                return skipped;
            }
            // Only chain DISM's report-only analysis after a clean core. A worker
            // that appeared during these checks is still busy for every mutation.
            var scanFinished = DateTime.UtcNow;
            preflight = WindowsServicingState.Observe(servicing);
            var chainAnalysis = waitForWorkers && !core.RepairAttempted &&
                preflight is { RestartRequired: false, ActiveTask: true, TiWorkerPresent: true, SoleWorkerStartUtc: DateTime appeared } &&
                appeared >= scanStarted && appeared <= scanFinished;
            if (!chainAnalysis && waitForWorkers && preflight.ActiveTask && !preflight.RestartRequired) { preflight = await CheckReadiness(); }
            if (preflight.RestartRequired) { return Finish("RestartRequired", "Skipped", "Windows requires a restart before component maintenance.", true); }
            if (preflight.ActiveTask && !chainAnalysis) { return Finish("Partial", "Blocked", "Windows integrity passed; another servicing task prevents component maintenance."); }
            RepairResult analysis;
            try { analysis = await Invoke(WindowsRepairTask.AnalyzeComponents, "Analyzing replaced Windows components."); }
            catch (WindowsRefresh.CheckUnavailableException error) when (!verifyOnly)
            {
                // The report executable was unavailable, not a failed journal or an
                // unconfirmed cleanup. Do not invent an exit or run a cleanup.
                return Finish("Partial", "Unverified", error.Detail, unavailable: WindowsRepairTask.AnalyzeComponents);
            }
            if (analysis.Restart) { return Finish("RestartRequired", "RestartRequired", "Windows requires a restart before component verification.", true); }
            if (analysis.ExitCode == 0 && analysis.State == "NotNeeded")
            { return await CompleteAsync("NotNeeded", "Windows integrity passed; component cleanup is not recommended."); }
            if (analysis.ExitCode != 0 || analysis.State != "Ready")
            {
                if (!verifyOnly && !core.RepairAttempted && analysis is { State: "Unverified", ExitCode: 0 } && !string.IsNullOrWhiteSpace(analysis.Output))
                {
                    if (waitForWorkers && (await Readiness()).RestartRequired)
                    { return Finish("RestartRequired", "RestartRequired", "Windows requires a restart before further maintenance.", true); }
                    current = core with { UnparsedCheck = WindowsRepairTask.AnalyzeComponents };
                }
                return Finish("Partial", "Unverified", "Component cleanup eligibility could not be verified.", exit: analysis.ExitCode);
            }
            if (verifyOnly) { return Finish("Partial", "Partial", "Windows integrity passed; component cleanup is still recommended. No cleanup performed in verification mode."); }
            preflight = await Readiness();
            if (preflight.RestartRequired) { return Finish("RestartRequired", "Skipped", "Windows requires a restart before component cleanup.", true); }
            if (preflight.ActiveTask) { return Finish("Partial", "Blocked", "Windows became busy; component cleanup was not started."); }
            var clean = await Invoke(WindowsRepairTask.CleanComponents, "Cleaning replaced Windows components.");
            if (clean.Restart) { return Finish("RestartRequired", "RestartRequired", "Windows requires a restart to verify component cleanup.", true); }
            if (clean.ExitCode != 0 || clean.State != "Partial")
            { return Finish("Partial", clean.State == "Failed" ? "Failed" : "Unverified", "Component cleanup did not produce a verified result; keep the tool log.", exit: clean.ExitCode); }
            var after = await Invoke(WindowsRepairTask.AnalyzeComponents, "Verifying component maintenance.");
            if (after.Restart) { return Finish("RestartRequired", "RestartRequired", "Windows requires a restart to verify component cleanup.", true); }
            if (after.ExitCode != 0 || after.State != "NotNeeded")
            { return Finish("Partial", "Unverified", "Component cleanup was attempted; the recheck did not confirm completion.", exit: after.ExitCode); }
            foreach (var task in new[] { WindowsRepairTask.ScanHealth, WindowsRepairTask.VerifyFiles })
            {
                var verified = await Invoke(task, "Verifying Windows integrity after component maintenance.");
                if (verified.Restart) { return Finish("RestartRequired", "RestartRequired", "Windows requires a restart to verify maintenance.", true); }
                if (verified.ExitCode != 0 || verified.State != "Completed" || verified.Evidence != RepairEvidence.Healthy)
                { return Finish("Partial", "Unverified", "Windows integrity was not verified after component maintenance.", exit: verified.ExitCode); }
            }
            return await CompleteAsync("Verified", "Component cleanup and subsequent Windows integrity checks passed.");
        }
        catch (OperationCanceledException)
        { return Finish(attempted || current?.RepairAttempted == true ? "Partial" : "Cancelled", "Unverified", "Run stopped between tools; completion was not verified."); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Security.SecurityException or System.Security.Cryptography.CryptographicException)
        { return Finish("Unverified", "Unverified", "Maintenance result could not be verified; no automatic retry."); }
    }
}

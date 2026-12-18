namespace Nexalyt.Desktop;

// Constructed only from this window's just-finished run. Never deserialize permission to
// perform work from preferences, history, command line or an imported report.
internal sealed record RefreshRetry(RefreshPlan Plan, RefreshOptions Options)
{
    internal static RefreshRetry? Create(RefreshResult result, RefreshPlan selected, RefreshOptions scope)
    {
        if (result.Operation == Guid.Empty || result.VerificationOnly || result.BatchJournalFailed ||
            result.RestartRequired || result.RecoverySuggested || result.State is "Running" or "Cancelled" ||
            result.Followthrough?.Reason is "Cancelled" or "Disconnected" ||
            result.Batch?.Results.Any(r => r.State is "Cancelled" or "RecoveryRequired") == true ||
            result.Maintenance is null) { return null; }
        var windows = !result.ExtrasOnly && (result.Maintenance.State is not ("Verified" or "NotNeeded") ||
            result.Followthrough is { WindowsState: not "Completed" });
        // Never automatically repeat a write with an unknown outcome. Running Windows
        // again starts with new read-only checks and re-evaluates repairs from scratch.
        if (windows && (result.State == "Unverified" && result.UnparsedCheck is null ||
            result.Maintenance is { Attempted: true, State: "Unverified" })) { return null; }
        bool Retry(WindowsRepairTask task) => result.Followthrough?.Tools.Any(t => t.Task == task &&
            (t.State is "Failed" or "Skipped" || t.State == "Unverified" && t.Win32Error is 2 or 3 or 5 or 740)) == true;
        var plan = new RefreshPlan(selected.Network && Retry(WindowsRepairTask.FlushDns),
            selected.Store && Retry(WindowsRepairTask.ResetStoreCache), selected.Policies && Retry(WindowsRepairTask.UserPolicyReport));
        var only = (result.Batch?.Results ?? []).Where(r => r.State is "Failed" or "Skipped" or "Blocked" &&
            r.Deleted == 0 && !r.KeptOnly).Select(r => r.Action).Intersect(scope.Actions()).ToHashSet();
        // Never silently repeat a successful prerequisite or run its dependent alone.
        if (!only.Contains(RefreshAction.OnlineScan)) { only.Remove(RefreshAction.Schedule); }
        if (scope.Winsock && !only.Contains(RefreshAction.Winsock)) { only.Remove(RefreshAction.Ip); }
        if (!windows && plan.Mask == 0 && only.Count == 0) { return null; }
        return new(plan, scope with
        {
            RetryActions = only, ExtrasOnly = !windows,
            AllTemp = scope.AllTemp && (only.Contains(RefreshAction.Account) || only.Contains(RefreshAction.SystemTemp))
        });
    }

    internal string Summary()
    {
        var names = new List<string>();
        if (!Options.ExtrasOnly) { names.Add("DISM + SFC"); }
        if (Plan.Network) { names.Add("DNS"); }
        if (Plan.Store) { names.Add("Store"); }
        if (Plan.Policies) { names.Add("GPResult"); }
        names.AddRange(Options.Actions().Select(RefreshEffect.Label));
        if (Options.AllTemp) { names.Add(WindowsRefreshViewModel.Text("Gồm tệp Temp mới", "Includes recent Temp files")); }
        return string.Join(" · ", names);
    }
}

using System.IO;
using System.Text.Json.Serialization;

namespace Nexalyt.Desktop;

internal sealed record RefreshPlan(bool Network = false, bool Store = false, bool Policies = false)
{
    internal byte Mask => (byte)((Network ? 1 : 0) | (Store ? 2 : 0) | (Policies ? 4 : 0));
    internal static RefreshPlan Decode(byte mask) => mask is > 0 and < 8 ? new((mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0) : throw new IOException("RefreshPlanInvalid");
    internal WindowsRepairTask[] Tasks => new[] { Network ? WindowsRepairTask.FlushDns : (WindowsRepairTask?)null,
        Store ? WindowsRepairTask.ResetStoreCache : null, Policies ? WindowsRepairTask.UserPolicyReport : null }.OfType<WindowsRepairTask>().ToArray();
}

internal sealed record RefreshExtra(WindowsRepairTask Task, string State, int? ExitCode = null)
{
    // Policy output can identify the user/organization. Never serialize it into receipts or logs.
    [JsonIgnore] public string Output { get; init; } = "";
    [JsonIgnore] public bool Truncated { get; init; }
    // Preserve the OS failure separately from a real process exit code. No paths or exception text.
    [JsonPropertyName("hr"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FailureHResult { get; init; }
    [JsonPropertyName("os"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Win32Error { get; init; }
}
internal sealed record RefreshFollowthrough(RefreshPlan Plan, Guid CoreOperation, string WindowsState, IReadOnlyList<RefreshExtra> Tools, string Reason = "");

// One reviewed plan, not a list of arbitrary commands. Legacy modes never gain these effects.
internal static class WindowsRefreshPlan
{
    internal const byte Request = 245;
    // Only called with a fresh result, never a saved selection or history entry.
    internal static bool CanRunExtras(RefreshResult core) =>
        core is { State: "Partial" or "Unverified" or "Running", VerificationOnly: false, RepairAttempted: false, RecoverySuggested: false, RestartRequired: false,
            BatchJournalFailed: false, Maintenance.Attempted: false } && core.Operation != Guid.Empty &&
        (core.Followthrough?.WindowsState ?? core.State, core.UnparsedCheck, core.Maintenance.State) is
            ("Unverified", WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles, "Skipped") or
            ("Partial", WindowsRepairTask.AnalyzeComponents, "Unverified");

    internal static RefreshResult Attach(RefreshResult core, RefreshPlan plan) => core with
    {
        State = core.State == "Completed" || CanRunExtras(core) ? "Running" : core.State,
        Followthrough = new(plan, core.Operation, core.State, plan.Tasks.Select(task =>
            new RefreshExtra(task, core.State is "Running" or "Completed" || CanRunExtras(core) ? "Pending" : "Skipped")).ToArray())
    };

    internal static void Validate(RefreshResult result)
    {
        if (result.Followthrough is not { } follow) { return; }
        var expected = follow.Plan?.Tasks;
        if (expected is null || expected.Length == 0 || follow.CoreOperation == Guid.Empty || result.Maintenance is null ||
            follow.WindowsState is not ("Running" or "Completed" or "Partial" or "Cancelled" or "Failed" or "Unverified" or "RestartRequired") ||
            follow.Reason is not ("" or "Busy" or "RestartRequired" or "Cancelled" or "Disconnected" or "ToolFailed" or "ToolUnverified") ||
            result.VerificationOnly || follow.Tools is null || follow.Tools.Count != expected.Length ||
            follow.Tools.Where((tool, index) => tool is null || tool.Task != expected[index] ||
                tool.State is not ("Pending" or "Running" or "Completed" or "NeedsCheck" or "Read" or "Failed" or "Unverified" or "Skipped") ||
                (tool.FailureHResult is not null || tool.Win32Error is not null) &&
                    (tool.State != "Unverified" || tool.ExitCode is not null || tool.FailureHResult is null) ||
                tool.State is "Pending" or "Running" or "Skipped" && tool.ExitCode is not null ||
                tool.State is "Completed" or "NeedsCheck" or "Read" && tool.ExitCode != 0 ||
                tool.State == "Completed" && tool.Task != WindowsRepairTask.FlushDns ||
                tool.State == "NeedsCheck" && tool.Task != WindowsRepairTask.ResetStoreCache ||
                tool.State == "Read" && tool.Task != WindowsRepairTask.UserPolicyReport).Any() ||
            result.State == "Completed" && (follow.WindowsState != "Completed" || follow.Tools.Any(tool => tool.State is not ("Completed" or "Read"))))
        { throw new IOException("RefreshFollowthroughInvalid"); }
    }

    internal static RefreshResult Interrupted(RefreshResult result) => result.Followthrough is not { } follow ? result : result with
    { Followthrough = follow with { WindowsState = follow.WindowsState == "Running" ? "Unverified" : follow.WindowsState,
        Tools = follow.Tools.Select(tool => tool.State is "Pending" or "Running" ? tool with { State = "Unverified" } : tool).ToArray() } };

    // The helper performs DNS only. Store and policy tools must run under the original standard-user token.
    // Save pending before each effect and final before returning. A running tool always drains normally.
    internal static async Task<RefreshResult> RunPhaseAsync(RefreshResult initial, bool helper,
        Func<WindowsRepairTask, Task<RepairResult>> run, Action<RefreshResult> save, IProgress<RefreshProgress> progress,
        Func<bool> canContinue, Func<WindowsServicingState> servicing, CancellationToken token, bool independentUserTools = false)
    {
        Validate(initial);
        var current = initial;
        var follow = current.Followthrough ?? throw new IOException("RefreshPlanMissing");
        var eligible = follow.WindowsState == "Completed" || independentUserTools && CanRunExtras(initial);
        var tools = follow.Tools.ToArray();
        void Persist(string state)
        { current = current with { State = state, Followthrough = follow with { Tools = tools.ToArray() } }; save(current); }
        RefreshResult Finish(bool interrupted = false)
        {
            for (var index = 0; index < tools.Length; index++)
            {
                if (tools[index].State == "Running") { tools[index] = tools[index] with { State = "Unverified" }; }
                if (tools[index].State == "Pending" && (interrupted || !eligible))
                { tools[index] = tools[index] with { State = "Skipped" }; }
            }
            var pending = tools.Any(tool => tool.State == "Pending");
            var state = current.RestartRequired ? "RestartRequired" : pending ? "Running" :
                follow.WindowsState != "Completed" ? follow.WindowsState : tools.All(tool => tool.State is "Completed" or "Read") ? "Completed" : "Partial";
            Persist(state); return current;
        }
        if (!eligible) { return Finish(); }
        bool StopForConditions()
        {
            var conditions = servicing();
            var reason = token.IsCancellationRequested ? "Cancelled" : !canContinue() ? "Disconnected" : conditions.RestartRequired ? "RestartRequired" : conditions.ActiveTask ? "Busy" : "";
            if (reason.Length == 0) { return false; }
            follow = follow with { Reason = reason };
            if (conditions.RestartRequired) { current = current with { RestartRequired = true }; }
            return true;
        }
        for (var index = 0; index < tools.Length; index++)
        {
            var tool = tools[index];
            if (tool.State != "Pending" || helper != (tool.Task == WindowsRepairTask.FlushDns)) { continue; }
            if (!independentUserTools && tools.Take(index).Any(previous => previous.State is not ("Completed" or "Read" or "NeedsCheck"))) { return Finish(true); }
            if (StopForConditions()) { return Finish(true); }
            tools[index] = tool with { State = "Running" }; Persist("Running");
            progress.Report(new(3, "Running", "Running selected troubleshooting tool.", tool.Task));
            // Journal and guard failures must never be mistaken for an isolated tool error.
            if (StopForConditions())
            { tools[index] = tool with { State = "Skipped" }; return Finish(true); }
            RepairResult result;
            try { result = await run(tool.Task); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or
                OperationCanceledException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException or TimeoutException or InvalidDataException)
            {
                tools[index] = new(tool.Task, "Unverified")
                {
                    FailureHResult = error.HResult,
                    Win32Error = (error as System.ComponentModel.Win32Exception)?.NativeErrorCode
                };
                if (error is OperationCanceledException or System.ComponentModel.Win32Exception { NativeErrorCode: 1223 })
                {
                    follow = follow with { Reason = "Cancelled" };
                    return Finish(true);
                }
                follow = follow with { Reason = "ToolUnverified" };
                // DNS can hand off to the selected user tools. Only GPResult can follow Store. Recheck
                // the installed app, standard token, tool identity and servicing state before starting.
                if (independentUserTools && !error.Message.Contains("Journal", StringComparison.OrdinalIgnoreCase) && (helper && tool.Task == WindowsRepairTask.FlushDns ||
                    !helper && tool.Task == WindowsRepairTask.ResetStoreCache) &&
                    error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or TimeoutException or InvalidDataException &&
                    !StopForConditions())
                {
                    Persist("Running");
                    continue;
                }
                if (error is System.Security.SecurityException or System.Security.Cryptography.CryptographicException || error.Message.Contains("Journal", StringComparison.OrdinalIgnoreCase))
                { follow = follow with { Reason = "Disconnected" }; }
                return Finish(true);
            }
            var state = result.ExitCode != 0 || result.State == "Failed" ? "Failed" : result.State == "Unverified" ? "Unverified" : tool.Task switch
            {
                WindowsRepairTask.FlushDns when result.State == "Partial" => "Completed",
                WindowsRepairTask.ResetStoreCache when result.State == "Partial" => "NeedsCheck",
                WindowsRepairTask.UserPolicyReport when result.State == "Partial" && result.Output.Length > 0 => "Read",
                _ => "Unverified"
            };
            tools[index] = new(tool.Task, state, result.ExitCode) { Output = tool.Task == WindowsRepairTask.UserPolicyReport ? result.Output[..Math.Min(result.Output.Length, 8000)] : "",
                Truncated = tool.Task == WindowsRepairTask.UserPolicyReport && result.Output.Length > 8000 };
            Persist("Running");
            progress.Report(new(3, state is "Completed" or "Read" ? "Completed" : "Partial", "Selected tool finished; functional results are separate.", tool.Task));
            if (state is "Failed" or "Unverified" || result.Restart)
            {
                follow = follow with { Reason = result.Restart ? "RestartRequired" : state == "Failed" ? "ToolFailed" : "ToolUnverified" };
                if (result.Restart) { current = current with { RestartRequired = true }; }
                // Only the explicitly selected, standard-account Store/report phase
                // may continue after a conclusive tool exit. Never replay a failed task.
                if (!independentUserTools || result.Restart || StopForConditions()) { return Finish(true); }
            }
        }
        return Finish();
    }
}

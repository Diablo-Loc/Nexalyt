using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace Nexalyt.Desktop;

internal sealed record RefreshProgress(int Step, string State, string Detail, WindowsRepairTask? Task = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? ToolPercent { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] internal bool LocalPhase { get; init; }
}
internal sealed record RefreshResult(Guid Operation, string State, bool RestartRequired, bool RepairAttempted, IReadOnlyList<RefreshProgress> Steps)
{
    [System.Text.Json.Serialization.JsonIgnore] internal RefreshBatchReport? Batch { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] internal bool BatchJournalFailed { get; init; }
    // A read-only tool finished, but its localized output was not conclusive.
    // Never use this as evidence of integrity or as a reason to repair Windows.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WindowsRepairTask? UnparsedCheck { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RepositoryReport? Repository { get; init; }
    [JsonIgnore] internal DateTimeOffset? RecordedAt { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ExtrasOnly { get; init; }
    public bool VerificationOnly { get; init; }
    public bool RecoverySuggested { get; init; }
    // Number of distinct DISM/SFC groups, never an estimate of individual corrupt files.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? AffectedGroups { get; init; }
    public int VerifiedRepairs { get; init; }
    public RefreshMaintenance? Maintenance { get; init; }
    public RefreshFollowthrough? Followthrough { get; init; }
}

// A single user-authorized sequence. The UI cannot submit commands or additional tasks.
internal static class WindowsRefresh
{
    // RC-only connection test. A distinct request cannot select servicing or submit task parameters.
    internal const byte ProbeRequest = 246;
    private const string ProbeAction = "Windows Refresh · Kiểm tra kết nối";
    private const string ProbeReceipt = "Đã kết nối quản trị. Chưa chạy công cụ Windows.";
    internal static bool ProbeAllowed => DevelopmentLab.IsProductBuild && ReleaseDistribution.ParseVersion(ReleaseDistribution.CurrentVersion) is { Rc: not null };
    internal static async Task<int> CheckInstalledHandoffAsync()
    {
        if (!ProbeAllowed) { return 2; }
        await AdministrationSession.ConnectAsync();
        if (!AdministrationSession.Ready) { return 3; }
        var result = await RunTransportAsync(new InlineRefreshProgress(_ => { }), false, CancellationToken.None, probe: true);
        if (result.State != "Partial" || result.RepairAttempted || result.Steps.Any(s => s.Task is not null)) { return 4; }
        var records = ReadJournalOperation(MaintenanceJournal.DefaultRoot, result.Operation, ProbeAction);
        return records is [{ State: "Completed", Evidence: ProbeReceipt }] ? 0 : 5;
    }

    internal const byte Request = 240;
    internal const byte VerificationRequest = 241;
    internal const string Action = "Windows Refresh";
    private const string ReceiptPrefix = "NXREFRESH1:";
    private const string ToolLogPrefix = "NXREFRESHLOG1:";
    private sealed record ToolLog(WindowsRepairTask Task, int ExitCode, bool Restart, string Summary, string NextStep, string OutputTail, bool Truncated);
    private static readonly JsonSerializerOptions ReceiptJson = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };
    private static int _running;
    internal static bool IsRunning => Volatile.Read(ref _running) != 0;
    internal static bool AllowsTask(bool verificationOnly, bool maintenance, WindowsRepairTask task) =>
        task is WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles ||
        !verificationOnly && task is WindowsRepairTask.RestoreHealth or WindowsRepairTask.RepairFiles ||
        maintenance && task == WindowsRepairTask.AnalyzeComponents ||
        maintenance && !verificationOnly && task == WindowsRepairTask.CleanComponents;

    internal static Task<RefreshResult> RunAsync(IProgress<RefreshProgress> progress, CancellationToken token) => RunModeAsync(progress, false, token, true);
    internal static Task<RefreshResult> RunPlannedAsync(RefreshPlan plan, IProgress<RefreshProgress> progress, CancellationToken token) =>
        RunModeAsync(progress, false, token, true, plan.Mask == 0 ? null : RefreshPlan.Decode(plan.Mask));
    internal static async Task<RefreshResult> RetryExtrasAsync(RefreshPlan plan, IProgress<RefreshProgress> progress, CancellationToken token)
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0) { throw new IOException("WindowsRefreshAlreadyRunning"); }
        try { return await RetryExtrasCoreAsync(plan, progress, token); }
        finally { Volatile.Write(ref _running, 0); }
    }

    private static async Task<RefreshResult> RetryExtrasCoreAsync(RefreshPlan plan, IProgress<RefreshProgress> progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var elevated = WindowsRepair.ElevatedUi();
        WindowsRepair.AssertInstalled(Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"));
        var id = Guid.NewGuid();
        var initial = new RefreshResult(id, "Partial", false, false, Enumerable.Range(0, 4)
            .Select(i => new RefreshProgress(i, "Skipped", "IndependentRetry")).ToArray())
            { ExtrasOnly = true, Maintenance = new("Skipped", "IndependentRetry", false) };
        using var journal = CreateJournal(id, administrative: elevated);
        void Persist(RefreshResult r) => Save(journal, r);
        if (plan.Mask == 0) { Persist(initial); return initial; }
        Task<RepairResult> Run(WindowsRepairTask task)
        {
            token.ThrowIfCancellationRequested();
            if (task == WindowsRepairTask.FlushDns) { return WindowsRepair.RetryDnsAsync(journal, token); }
            CheckToolContext(Environment.ProcessPath!, task);
            return WindowsRepair.RunFixedToolAsync(task, _ => Task.CompletedTask);
        }
        var helper = await WindowsRefreshPlan.RunPhaseAsync(WindowsRefreshPlan.Attach(initial, plan), true, Run, Persist,
            progress, () => !token.IsCancellationRequested, WindowsCleanupTasks.ReadServicingState, token, independentUserTools: true);
        if (helper.State != "Running") { return helper; }
        return await WindowsRefreshPlan.RunPhaseAsync(helper, false, Run, Persist, progress, () => !token.IsCancellationRequested,
            WindowsCleanupTasks.ReadServicingState, token, independentUserTools: true, elevatedUi: elevated);
    }

    internal static Task<RefreshResult> RunVerificationAsync(IProgress<RefreshProgress> progress, CancellationToken token) => RunModeAsync(progress, true, token, true);
    internal static async Task<RefreshResult> RunWithSourceAsync(RepairSourceChoice source, IProgress<RefreshProgress> progress, CancellationToken token)
    {
        WindowsRepairSource.ValidateChoice(source);
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0) { throw new IOException("WindowsRefreshAlreadyRunning"); }
        try { return await RunTransportAsync(progress, false, token, source); }
        finally { Volatile.Write(ref _running, 0); }
    }
    private static async Task<RefreshResult> RunModeAsync(IProgress<RefreshProgress> progress, bool verifyOnly, CancellationToken token, bool maintenance = false, RefreshPlan? plan = null)
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0) { throw new IOException("WindowsRefreshAlreadyRunning"); }
        try { return await RunTransportAsync(progress, verifyOnly, token, maintenance: maintenance, plan: plan); }
        finally { Volatile.Write(ref _running, 0); }
    }

    internal static IReadOnlyList<MaintenanceHistoryEntry> ReadJournalOperation(string root, Guid operation, string action) =>
        MaintenanceJournal.ReadOperation(root, operation, action, administrative: WindowsRepair.ElevatedUi());

    internal static RefreshResult? ReadLatest(string? directory = null)
    {
        var records = MaintenanceJournal.ReadAuthorityAction(directory ?? MaintenanceJournal.DefaultRoot, Action, administrative: WindowsRepair.ElevatedUi());
        if (records.Count == 0) { return null; }
        var latest = records[0];
        var evidence = latest.Evidence;
        var interrupted = latest.State == "Cần kiểm tra · chưa xác nhận hoàn tất";
        const string interruptedPrefix = "Nhật ký bị gián đoạn/không xác minh được; tác động có thể đã xảy ra. Không tự chạy lại và không có Undo. ";
        // ReadAuthorityAction has already verified this whole journal. Only its exact
        // known presentation wrapper can be removed; unknown content never selects an older run.
        if (interrupted && evidence.StartsWith(interruptedPrefix + ReceiptPrefix, StringComparison.Ordinal))
        { evidence = evidence[interruptedPrefix.Length..]; }
        if (!evidence.StartsWith(ReceiptPrefix, StringComparison.Ordinal)) { throw new IOException("WindowsRefreshReceiptUnverified"); }
        var result = JsonSerializer.Deserialize<RefreshResult>(evidence[ReceiptPrefix.Length..]) ?? throw new IOException("WindowsRefreshReceiptInvalid");
        Validate(result);
        return interrupted || result.State == "Running" ? WindowsRefreshPlan.Interrupted(result with { State = "Unverified", RecoverySuggested = false,
            Maintenance = result.Maintenance is null || result.Followthrough?.WindowsState == "Completed" ? result.Maintenance : result.Maintenance with { State = "Unverified", Detail = "Previous maintenance was interrupted; completion not verified." } }) : RefreshBatch.Reopen(directory ?? MaintenanceJournal.DefaultRoot, result) with { RecordedAt = latest.At };
    }

    internal static void Save(MaintenanceJournal journal, RefreshResult result)
    {
        Validate(result);
        journal.Append(result.State is "Completed" or "Partial" or "Cancelled" or "Failed" ? result.State :
            result.State == "Running" ? "Started" : "Partial", ReceiptPrefix + JsonSerializer.Serialize(result, ReceiptJson));
    }

    internal static void SaveToolLog(MaintenanceJournal journal, WindowsRepairTask task, RepairResult result)
    {
        if (task is not (WindowsRepairTask.ScanHealth or WindowsRepairTask.RestoreHealth or WindowsRepairTask.VerifyFiles or WindowsRepairTask.RepairFiles or WindowsRepairTask.AnalyzeComponents or WindowsRepairTask.CleanComponents))
        { throw new IOException("WindowsRefreshLogTaskRejected"); }
        var tail = result.Output[^Math.Min(result.Output.Length, 1800)..];
        string Serialize() => ToolLogPrefix + JsonSerializer.Serialize(new ToolLog(task, result.ExitCode, result.Restart,
            result.Summary[..Math.Min(result.Summary.Length, 240)], result.NextStep[..Math.Min(result.NextStep.Length, 400)], tail, tail.Length != result.Output.Length), ReceiptJson);
        var evidence = Serialize();
        while (evidence.Length > 2800 && tail.Length > 0) { tail = tail[((tail.Length + 1) / 2)..]; evidence = Serialize(); }
        if (evidence.Length > 2800) { throw new IOException("WindowsRefreshLogLimit"); }
        journal.Append("ToolEvidence", evidence);
    }

    internal static string ReadDetails(Guid operation, string? directory = null)
    {
        var records = ReadJournalOperation(directory ?? MaintenanceJournal.DefaultRoot, operation, Action);
        var receipt = records.FirstOrDefault(record => record.Evidence.StartsWith(ReceiptPrefix, StringComparison.Ordinal));
        if (receipt is not null)
        {
            var saved = JsonSerializer.Deserialize<RefreshResult>(receipt.Evidence[ReceiptPrefix.Length..]) ?? throw new IOException("WindowsRefreshReceiptInvalid");
            Validate(saved);
            if (saved.Followthrough is { CoreOperation: var core } && core != operation)
            {
                // Exactly one follow-through journal can reference the helper journal. Never follow a chain.
                var coreRecords = ReadJournalOperation(directory ?? MaintenanceJournal.DefaultRoot, core, Action);
                var coreReceipt = coreRecords.FirstOrDefault(record => record.Evidence.StartsWith(ReceiptPrefix, StringComparison.Ordinal));
                var coreSaved = coreReceipt is null ? null : JsonSerializer.Deserialize<RefreshResult>(coreReceipt.Evidence[ReceiptPrefix.Length..]);
                if (coreSaved?.Operation != core || coreSaved.Followthrough?.CoreOperation != core || coreSaved.Followthrough.Plan != saved.Followthrough.Plan ||
                    coreSaved.Followthrough.WindowsState != saved.Followthrough.WindowsState) { throw new IOException("RefreshCoreReceiptMismatch"); }
                Validate(coreSaved);
                return ReadDetails(core, directory);
            }
        }
        var details = new StringBuilder(); var count = 0;
        var sources = records.Where(record => record.State == "SourceValidated").ToArray();
        if (sources.Length > 1 || sources.Any(record => record.Evidence.Length > 600)) { throw new IOException("WindowsRefreshSourceLogInvalid"); }
        foreach (var source in sources) { details.AppendLine(source.Evidence); details.AppendLine(); }
        var toolRecords = records.Where(record => record.State == "ToolEvidence").ToArray();
        var tailBudget = Math.Clamp(15000 / Math.Max(toolRecords.Length, 1) - 800, 320, 1800);
        foreach (var record in toolRecords)
        {
            if (++count > 11 || !record.Evidence.StartsWith(ToolLogPrefix, StringComparison.Ordinal)) { throw new IOException("WindowsRefreshLogInvalid"); }
            var log = JsonSerializer.Deserialize<ToolLog>(record.Evidence[ToolLogPrefix.Length..]) ?? throw new IOException("WindowsRefreshLogInvalid");
            if (log.Task is not (WindowsRepairTask.ScanHealth or WindowsRepairTask.RestoreHealth or WindowsRepairTask.VerifyFiles or WindowsRepairTask.RepairFiles or WindowsRepairTask.AnalyzeComponents or WindowsRepairTask.CleanComponents) ||
                log.Summary is null || log.Summary.Length > 240 || log.NextStep is null || log.NextStep.Length > 400 || log.OutputTail is null || log.OutputTail.Length > 1800)
            { throw new IOException("WindowsRefreshLogInvalid"); }
            details.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"{record.At:O} · {log.Task} · Exit={log.ExitCode} · Restart={log.Restart}");
            details.AppendLine(log.Summary); details.AppendLine(log.NextStep); details.AppendLine(log.OutputTail[^Math.Min(log.OutputTail.Length, tailBudget)..]);
            if (log.Truncated || log.OutputTail.Length > tailBudget) { details.AppendLine("[Bounded tail of Windows tool output]"); }
            details.AppendLine();
            if (details.Length > 16000) { throw new IOException("WindowsRefreshLogLimit"); }
        }
        return details.ToString();
    }

    private static void Validate(RefreshResult result)
    {
        WindowsRefreshPlan.Validate(result);
        if (result.Repository is { } repo && (!Enum.IsDefined(repo.Issue) || repo.Issue != RepositoryIssue.None && repo.ExitCode is not null))
        { throw new IOException("InvalidRepositoryReport"); }
        if (result.ExtrasOnly && (result.VerificationOnly || result.RepairAttempted || result.RecoverySuggested ||
            result.Repository is not null || result.UnparsedCheck is not null || result.Maintenance is not { State: "Skipped", Attempted: false } ||
            result.Steps is not [{ State: "Skipped" }, { State: "Skipped" }, { State: "Skipped" }, { State: "Skipped" }] ||
            result.State == "Completed"))
        { throw new IOException("InvalidIndependentReceipt"); }
        if (result.UnparsedCheck is { } check && (check is not (WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles or WindowsRepairTask.AnalyzeComponents) ||
            result.VerificationOnly || result.RepairAttempted || result.RecoverySuggested || result.State == "Completed" ||
            result.Maintenance?.Attempted == true || result.Steps is not { Count: 4 } ||
            check != WindowsRepairTask.AnalyzeComponents && !result.Steps.Any(s => s is { State: "Unverified" } && s.Task == check) ||
            check == WindowsRepairTask.AnalyzeComponents && result.Maintenance?.State != "Unverified"))
        { throw new IOException("InvalidReadOnlyCheck"); }
        if (result.AffectedGroups is < 0 or > 2 || result.VerifiedRepairs < 0 || result.VerifiedRepairs > (result.AffectedGroups ?? 0) ||
            result.VerifiedRepairs > 0 && !result.RepairAttempted || result.Operation == Guid.Empty || result.Steps is null || result.Steps.Count != 4 ||
            result.Maintenance is { } maintenance && (maintenance.Detail is null || maintenance.Detail.Length > 240 ||
                maintenance.State is not ("Pending" or "Running" or "NotNeeded" or "Verified" or "Partial" or "Failed" or "Unverified" or "Blocked" or "Skipped" or "RestartRequired") ||
                maintenance.State == "Verified" && !maintenance.Attempted || maintenance.Attempted && maintenance.State is "Pending" or "Skipped" or "NotNeeded" ||
                result.VerificationOnly && maintenance.Attempted || result.State == "Completed" && maintenance.State is not ("Verified" or "NotNeeded")) ||
            result.State is not ("Running" or "Completed" or "Partial" or "Cancelled" or "Failed" or "Unverified" or "RestartRequired") ||
            result.VerificationOnly && (result.RepairAttempted || result.Steps.Any(step => step?.Task is WindowsRepairTask.RestoreHealth or WindowsRepairTask.RepairFiles or WindowsRepairTask.CleanComponents)) ||
            result.RecoverySuggested && (result.RestartRequired || result.State is not ("Partial" or "Failed") &&
                !(result.State == "Running" && result.Followthrough is not null && WindowsRefreshPlan.EndedChecks(result))) ||
            result.State == "RestartRequired" && !result.RestartRequired ||
            result.State == "Completed" && (result.RestartRequired || result.Steps.Take(3).Any(step => step is null || step.State != "Completed") || result.Steps[3] is not { State: "Completed" or "Skipped" }) ||
            result.Steps.Where((step, index) => step is null || step.Step != index || step.Detail is null || step.Detail.Length > 240 ||
                step.State is not ("Running" or "Completed" or "Skipped" or "Partial" or "Failed" or "Cancelled" or "Unverified" or "RestartRequired" or "Pending") ||
                step.Task is { } task && task is not (WindowsRepairTask.ScanHealth or WindowsRepairTask.RestoreHealth or WindowsRepairTask.VerifyFiles or WindowsRepairTask.RepairFiles) &&
                    !(result.Maintenance is not null && task is WindowsRepairTask.AnalyzeComponents or WindowsRepairTask.CleanComponents)).Any())
        { throw new IOException("WindowsRefreshReceiptInvalid"); }
    }

    // Distinguish failure to open a fixed read-only tool from loss of the journal,
    // transport or installed identity. Never invent an exit code for a process that did not start.
    internal sealed class CheckUnavailableException(Exception cause) : IOException("RefreshCheckUnavailable", cause)
    {
        internal string Detail => InnerException is System.ComponentModel.Win32Exception e
            ? FormattableString.Invariant($"Win32 {e.NativeErrorCode}") : FormattableString.Invariant($"HRESULT 0x{InnerException!.HResult:X8}");
    }

    // The delegate is the only test seam. Production supplies the held, fixed System32 tools.
    // An already-started servicing process always drains before another task is considered.
    internal static Task<RefreshResult> RunCoreAsync(Guid operation,
        Func<WindowsRepairTask, Task<RepairResult>> run, Action<RefreshResult> persist,
        IProgress<RefreshProgress> progress, Func<bool> canContinue, CancellationToken token) =>
        RunCoreAsync(operation, run, persist, progress, canContinue, false, token);

    internal static async Task<RefreshResult> RunCoreAsync(Guid operation,
        Func<WindowsRepairTask, Task<RepairResult>> run, Action<RefreshResult> persist,
        IProgress<RefreshProgress> progress, Func<bool> canContinue, bool verifyOnly, CancellationToken token,
        bool continueReadOnlyChecks = false, Func<Task<WindowsServicingState>>? beforeFallback = null, Func<Task<WindowsServicingState>>? beforeRepair = null)
    {
        var steps = Enumerable.Range(0, 4).Select(index => new RefreshProgress(index, "Pending", "")).ToArray();
        var attempted = false;
        var recoverySuggested = false;
        var detected = new HashSet<WindowsRepairTask>();
        var repairedGroups = 0;
        void Update(int index, string state, string detail, WindowsRepairTask? task = null)
        {
            steps[index] = new(index, state, detail[..Math.Min(detail.Length, 240)], task);
            // Durable state precedes starting the next tool. Progress delivery is best effort.
            persist(new(operation, "Running", steps.Any(step => step.State == "RestartRequired"), attempted, steps.ToArray()) { VerificationOnly = verifyOnly });
            progress.Report(steps[index]);
        }
        RefreshResult Finish(string state, bool restart = false, WindowsRepairTask? unparsed = null)
        {
            // A restart discovered by a readiness check has no tool exit of its own.
            // Preserve the original failed/partial step and record the actual hold.
            if (restart && steps[3].State == "Pending" && !steps.Any(step => step.State == "RestartRequired"))
            { steps[3] = new(3, "RestartRequired", "Windows requires a restart before maintenance."); }
            for (var index = 0; index < steps.Length; index++)
            {
                if (steps[index].State == "Pending") { steps[index] = steps[index] with { State = "Skipped" }; progress.Report(steps[index]); }
            }
            var final = new RefreshResult(operation, state, restart, attempted, steps.ToArray())
            { VerificationOnly = verifyOnly, UnparsedCheck = unparsed, AffectedGroups = detected.Count, VerifiedRepairs = repairedGroups, RecoverySuggested = recoverySuggested && state is "Partial" or "Failed" };
            persist(final); return final;
        }
        async Task<RepairResult> Invoke(int step, WindowsRepairTask task)
        {
            token.ThrowIfCancellationRequested();
            if (!canContinue()) { throw new OperationCanceledException("WindowsRefreshParentUnavailable"); }
            if (verifyOnly && task is not (WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles)) { throw new IOException("WindowsVerificationTaskRejected"); }
            if (task is WindowsRepairTask.RestoreHealth or WindowsRepairTask.RepairFiles) { attempted = true; }
            Update(step, "Running", task.ToString(), task);
            var result = await run(task);
            if (result.ExitCode == 1223 || result.State == "Cancelled") { throw new OperationCanceledException(); }
            if (!result.Restart && result.State == "Partial" && result.ExitCode == 0 &&
                (task == WindowsRepairTask.ScanHealth && result.Evidence is RepairEvidence.Repairable or RepairEvidence.NonRepairable ||
                 task == WindowsRepairTask.VerifyFiles && result.Evidence == RepairEvidence.Violations))
            { detected.Add(task); }
            return result;
        }
        static bool UnknownOutput(RepairResult value) => value is
            { State: "Unverified", ExitCode: 0, Restart: false, Evidence: RepairEvidence.Unknown } && !string.IsNullOrWhiteSpace(value.Output);
        string Evidence(RepairResult value) => $"{value.Summary} Exit={value.ExitCode}.";
        RefreshResult Stop(int index, RepairResult result, WindowsRepairTask task)
        {
            var state = result.Restart ? "RestartRequired" : result.State is "Failed" or "Cancelled" or "Partial" ? result.State : "Unverified";
            recoverySuggested = !result.Restart && (result.Evidence is RepairEvidence.SourceUnavailable or RepairEvidence.NonRepairable ||
                attempted && result.Evidence is RepairEvidence.Violations or RepairEvidence.Repairable);
            Update(index, state, Evidence(result), task);
            return Finish(attempted && state is "Failed" or "Cancelled" ? "Partial" : state, result.Restart);
        }
        // A failed DISM check is not an SFC verdict. Only a separate, read-only
        // verification may follow a drained failure, never repair against an unknown store.
        async Task<RefreshResult> AfterStoreFailure(RepairResult? failure, WindowsRepairTask task, string? unavailable = null)
        {
            if (failure is not null && (!continueReadOnlyChecks || failure.Restart || failure.State is not ("Failed" or "Partial" or "Unverified")))
            { return Stop(1, failure, task); }
            var state = failure?.State ?? "Failed";
            Update(1, state, failure is null ? unavailable! : Evidence(failure), task);
            recoverySuggested = failure?.Evidence is RepairEvidence.NonRepairable or RepairEvidence.SourceUnavailable ||
                attempted && failure?.Evidence == RepairEvidence.Repairable;
            if (beforeFallback is not null)
            {
                var availability = await beforeFallback();
                if (availability.RestartRequired) { return Finish("RestartRequired", true); }
                if (availability.ActiveTask || availability.Unreadable)
                {
                    Update(2, "Skipped", availability.Unreadable ? "Servicing status unavailable." : $"ServicingBusy:{availability.HoldCode}");
                    // DISM has exited. Retain its inconclusive receipt even when
                    // servicing prevents the independent SFC verification.
                    return Finish(attempted ? "Partial" : state,
                        unparsed: !attempted && failure is not null && UnknownOutput(failure) ? WindowsRepairTask.ScanHealth : null);
                }
            }
            var check = await Invoke(2, WindowsRepairTask.VerifyFiles);
            if (check.Restart || check.State == "Cancelled") { return Stop(2, check, WindowsRepairTask.VerifyFiles); }
            if (check is { State: "Completed", Evidence: RepairEvidence.Healthy, ExitCode: 0 })
            { Update(2, "Completed", "Protected files passed initial verification.", WindowsRepairTask.VerifyFiles); }
            else
            {
                Update(2, check.State is "Failed" or "Partial" ? check.State : "Unverified", Evidence(check), WindowsRepairTask.VerifyFiles);
            }
            return Finish(attempted ? "Partial" : state,
                unparsed: !attempted && failure is not null && UnknownOutput(failure) ? WindowsRepairTask.ScanHealth : null);
        }
        try
        {
            Update(0, "Completed", verifyOnly ? "Authorized verification only; no repair tasks." : "Authorized fixed Windows integrity check and conditional repair.");
            RepairResult store;
            try { store = await Invoke(1, WindowsRepairTask.ScanHealth); }
            catch (CheckUnavailableException e) when (continueReadOnlyChecks && !verifyOnly)
            { return await AfterStoreFailure(null, WindowsRepairTask.ScanHealth, e.Detail); }
            if (store.Restart) { return Stop(1, store, WindowsRepairTask.ScanHealth); }
            if (verifyOnly)
            {
                var storeHealthy = store.State == "Completed" && store.ExitCode == 0 && store.Evidence == RepairEvidence.Healthy;
                var storeCorrupt = store.State == "Partial" && store.ExitCode == 0 && store.Evidence is RepairEvidence.Repairable or RepairEvidence.NonRepairable;
                if (!storeHealthy && !storeCorrupt)
                { return Stop(1, store, WindowsRepairTask.ScanHealth); }
                Update(1, storeHealthy ? "Completed" : "Partial", storeHealthy ? "Component store passed initial scan." : Evidence(store), WindowsRepairTask.ScanHealth);
                var verifiedFiles = await Invoke(2, WindowsRepairTask.VerifyFiles);
                if (verifiedFiles.Restart) { return Stop(2, verifiedFiles, WindowsRepairTask.VerifyFiles); }
                var filesHealthy = verifiedFiles.State == "Completed" && verifiedFiles.ExitCode == 0 && verifiedFiles.Evidence == RepairEvidence.Healthy;
                var filesCorrupt = verifiedFiles.State == "Partial" && verifiedFiles.ExitCode == 0 && verifiedFiles.Evidence == RepairEvidence.Violations;
                if (!filesHealthy && !filesCorrupt)
                { return Stop(2, verifiedFiles, WindowsRepairTask.VerifyFiles); }
                Update(2, filesHealthy ? "Completed" : "Partial", filesHealthy ? "Protected files passed initial verification." : Evidence(verifiedFiles), WindowsRepairTask.VerifyFiles);
                var remaining = !storeHealthy || !filesHealthy;
                recoverySuggested = store.Evidence == RepairEvidence.NonRepairable;
                Update(3, remaining ? "Partial" : "Completed", remaining ? "Verification found remaining Windows corruption." : "Windows integrity verification passed; no repair performed.");
                return Finish(remaining ? "Partial" : "Completed");
            }
            async Task<RefreshResult?> DeferredRepair(int index, WindowsRepairTask check)
            {
                if (beforeRepair is null) { return null; }
                var state = await beforeRepair();
                if (!state.ActiveTask && !state.RestartRequired && !state.Unreadable) { return null; }
                Update(index, "Partial", $"RepairDeferred:{state.HoldCode}", check);
                if (state.RestartRequired) { return Finish("RestartRequired", true); }
                if (index == 1 && state.CoordinatorOnly)
                {
                    var other = await Invoke(2, WindowsRepairTask.VerifyFiles);
                    if (other.Restart || other.State == "Cancelled") { return Stop(2, other, WindowsRepairTask.VerifyFiles); }
                    Update(2, other is { State: "Completed", ExitCode: 0, Evidence: RepairEvidence.Healthy } ? "Completed" : "Partial",
                        Evidence(other), WindowsRepairTask.VerifyFiles);
                }
                return Finish("Partial");
            }
            var repairedStore = false;
            if (store.State == "Partial" && store.ExitCode == 0 && store.Evidence == RepairEvidence.Repairable)
            {
                if (await DeferredRepair(1, WindowsRepairTask.ScanHealth) is { } deferred) { return deferred; }
                var repaired = await Invoke(1, WindowsRepairTask.RestoreHealth);
                if (repaired.Restart || repaired.State is not ("Completed" or "Partial")) { return await AfterStoreFailure(repaired, WindowsRepairTask.RestoreHealth); }
                var verifiedStore = await Invoke(1, WindowsRepairTask.ScanHealth);
                if (verifiedStore.Restart || verifiedStore.State != "Completed" || verifiedStore.Evidence != RepairEvidence.Healthy) { return await AfterStoreFailure(verifiedStore, WindowsRepairTask.ScanHealth); }
                store = verifiedStore; repairedStore = true;
            }
            if (store.State != "Completed" || store.Evidence != RepairEvidence.Healthy) { return await AfterStoreFailure(store, WindowsRepairTask.ScanHealth); }
            if (repairedStore) { repairedGroups++; }
            Update(1, "Completed", repairedStore ? "Corrupt component store repaired and verified." : "Component store passed initial scan.", WindowsRepairTask.ScanHealth);
            var files = await Invoke(2, WindowsRepairTask.VerifyFiles);
            if (files.Restart) { return Stop(2, files, WindowsRepairTask.VerifyFiles); }
            if (continueReadOnlyChecks && !attempted && UnknownOutput(files))
            {
                Update(2, "Unverified", Evidence(files), WindowsRepairTask.VerifyFiles);
                return Finish("Unverified", unparsed: WindowsRepairTask.VerifyFiles);
            }
            if (files.State == "Partial" && files.ExitCode == 0 && files.Evidence == RepairEvidence.Violations)
            {
                if (await DeferredRepair(2, WindowsRepairTask.VerifyFiles) is { } deferred) { return deferred; }
                var repaired = await Invoke(2, WindowsRepairTask.RepairFiles);
                if (repaired.Restart)
                {
                    Update(2, "Partial", Evidence(repaired), WindowsRepairTask.RepairFiles);
                    Update(3, "RestartRequired", "Windows requires a restart before verification.", WindowsRepairTask.VerifyFiles);
                    return Finish("RestartRequired", true);
                }
                if (repaired.State is not ("Completed" or "Partial")) { return Stop(2, repaired, WindowsRepairTask.RepairFiles); }
                Update(2, "Partial", "Windows completed the repair attempt; verification pending.", WindowsRepairTask.RepairFiles);
                files = await Invoke(3, WindowsRepairTask.VerifyFiles);
                if (files.Restart || files.State != "Completed" || files.Evidence != RepairEvidence.Healthy) { return Stop(3, files, WindowsRepairTask.VerifyFiles); }
                repairedGroups++;
                Update(2, "Completed", "Corrupt protected files repaired and verified.", WindowsRepairTask.RepairFiles);
                Update(3, "Completed", "Protected files passed verification after repair.", WindowsRepairTask.VerifyFiles);
            }
            else
            {
                if (files.State != "Completed" || files.Evidence != RepairEvidence.Healthy) { return Stop(2, files, WindowsRepairTask.VerifyFiles); }
                Update(2, "Completed", "Protected files passed initial verification.", WindowsRepairTask.VerifyFiles);
                Update(3, repairedStore ? "Completed" : "Skipped", repairedStore ? "Component store passed verification after repair." : "Both integrity checks passed without repair.");
            }
            return Finish("Completed");
        }
        catch (CheckUnavailableException e) when (continueReadOnlyChecks && !verifyOnly)
        {
            var active = steps.First(s => s.State == "Running");
            Update(active.Step, "Failed", e.Detail, active.Task);
            return Finish(attempted ? "Partial" : "Failed");
        }
        catch (OperationCanceledException)
        {
            for (var index = 0; index < steps.Length; index++)
            { if (steps[index].State == "Running") { steps[index] = steps[index] with { State = "Unverified" }; } }
            return Finish(attempted ? "Partial" : "Cancelled");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or CryptographicException)
        {
            for (var index = 0; index < steps.Length; index++)
            {
                if (steps[index].State != "Running") { continue; }
                var code = error is System.ComponentModel.Win32Exception native
                    ? FormattableString.Invariant($"Win32 {native.NativeErrorCode}") : FormattableString.Invariant($"HRESULT 0x{error.HResult:X8}");
                steps[index] = steps[index] with { State = "Unverified", Detail = error.GetType().Name + " · " + code };
            }
            return Finish("Unverified");
        }
    }

    internal static Task<RefreshResult> RunTransportAsync(IProgress<RefreshProgress> progress, CancellationToken token) => RunTransportAsync(progress, false, token);
    private static async Task<RefreshResult> RunTransportAsync(IProgress<RefreshProgress> progress, bool verifyOnly, CancellationToken token, RepairSourceChoice? source = null, bool maintenance = false, RefreshPlan? plan = null, bool probe = false)
    {
        if (probe && (!ProbeAllowed || verifyOnly || maintenance || plan is not null || source is not null)) { throw new IOException("InvalidRefreshProbe"); }
        token.ThrowIfCancellationRequested();
        var elevated = WindowsRepair.ElevatedUi();
        if (elevated && (source is not null || probe)) { throw new IOException("WindowsRefreshRequiresStandardUI"); }
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(exe);
        using var parent = Process.GetCurrentProcess();
        var operation = Guid.NewGuid();
        using var pipe = new NamedPipeServerStream("Nexalyt-Repair-" + operation.ToString("N"), PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = HelperStart(exe, operation, parent);
        Process? child = null;
        using var watcher = new CancellationTokenSource();
        Task stop = Task.CompletedTask;
        try
        {
            progress.Report(new(0, "Running", elevated || AdministrationSession.Ready
                ? "Connecting to the administrator session." : "Waiting for Windows administrator confirmation."));
            if (!elevated && !AdministrationSession.Ready)
            {
                await AdministrationSession.ConnectAsync();
                if (!AdministrationSession.Ready)
                {
                    if (AdministrationSession.LastFailure is null) { throw new System.ComponentModel.Win32Exception(1223); }
                    throw new IOException(WindowsRefreshViewModel.Text("Không kết nối được phiên quản trị cùng tài khoản. Chưa chạy bảo trì.",
                        "Could not connect an administrator session for this account. Maintenance did not start."));
                }
            }
            token.ThrowIfCancellationRequested();
            child = await AdministrationSession.StartHelperAsync(start, requireSession: !elevated);
            progress.Report(new(0, "Running", "Verifying the maintenance helper."));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            try { await pipe.WaitForConnectionAsync(timeout.Token); }
            catch (OperationCanceledException error) when (!token.IsCancellationRequested)
            { throw new IOException("WindowsRefreshConnectionTimeout", error); }
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("WindowsRefreshPeerUnverified"); }
            token.ThrowIfCancellationRequested();
            if (source is not null) { WindowsRepairSource.ValidateChoice(source); }
            await pipe.WriteAsync(new byte[] { probe ? ProbeRequest : plan is not null ? WindowsRefreshPlan.Request : source is not null ? WindowsRepairSource.Request : maintenance ? verifyOnly ? WindowsRefreshMaintenance.VerificationRequest : WindowsRefreshMaintenance.Request : verifyOnly ? VerificationRequest : Request }, CancellationToken.None);
            if (plan is not null) { await pipe.WriteAsync(new[] { plan.Mask }, CancellationToken.None); }
            if (source is not null)
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(source); if (payload.Length > 512) { throw new IOException("RepairSourceRequestLimit"); }
                var length = new byte[2]; System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(length, checked((ushort)payload.Length));
                await pipe.WriteAsync(length, CancellationToken.None); await pipe.WriteAsync(payload, CancellationToken.None);
            }
            await pipe.FlushAsync(CancellationToken.None);
            stop = SendStopAsync(pipe, token, watcher.Token);
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true);
            RefreshResult? result = null;
            while (await reader.ReadLineAsync(CancellationToken.None) is { } line)
            {
                if (line.Length > 16000) { throw new IOException("WindowsRefreshReplyLimit"); }
                var message = JsonSerializer.Deserialize<WindowsRepair.Wire>(line) ?? throw new IOException("WindowsRefreshReplyInvalid");
                if (message.Kind == "RefreshProgress" && message.Progress is { Step: >= 0 and < 4 } update) { progress.Report(update); }
                else if (message.Kind == "RefreshResult" && message.Refresh is { } final)
                { Validate(final); if (final.Operation != operation || final.VerificationOnly != verifyOnly || (final.Maintenance is not null) != maintenance ||
                    final.Followthrough?.Plan != plan || plan is not null && final.Followthrough?.CoreOperation != operation) { throw new IOException("WindowsRefreshOperationMismatch"); } result = final; }
                else if (message.Kind == "Error") { throw new IOException("WindowsRefreshHelperFailure: " + message.Text); }
                else { throw new IOException("WindowsRefreshMessageInvalid"); }
            }
            await AdministrationSession.WaitForHelperExitAsync(child, CancellationToken.None);
            if (AdministrationSession.HelperExitCode(child) != 0 || result is null) { throw new IOException("WindowsRefreshResultUnverified"); }
            if (plan is not null && result.State == "Running")
            {
                // The helper has closed its journal and drained. Continue under the original standard user,
                // with a fresh protected journal; the helper receipt remains nonterminal until this point.
                var followOperation = Guid.NewGuid();
                using var journal = CreateJournal(followOperation, administrative: elevated);
                var planned = result with { Operation = followOperation };
                Save(journal, planned);
                return await WindowsRefreshPlan.RunPhaseAsync(planned, false, task =>
                {
                    CheckToolContext(exe, task);
                    return WindowsRepair.RunFixedToolAsync(task, _ => Task.CompletedTask);
                }, value => Save(journal, value), progress, () => !token.IsCancellationRequested,
                    WindowsCleanupTasks.ReadServicingState, token, independentUserTools: true, elevatedUi: elevated);
            }
            return result;
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
        {
            var cancelled = new RefreshResult(operation, "Cancelled", false, false,
                Enumerable.Range(0, 4).Select(index => new RefreshProgress(index, index == 0 ? "Cancelled" : "Skipped", "")).ToArray()) { VerificationOnly = verifyOnly,
                    Maintenance = maintenance ? new("Skipped", "Windows confirmation was declined; no maintenance performed.", false) : null };
            if (plan is not null) { cancelled = WindowsRefreshPlan.Attach(cancelled, plan); }
            using var journal = CreateJournal(operation, administrative: elevated); Save(journal, cancelled); return cancelled;
        }
        finally
        {
            // The exact active servicing tool finishes even after UI cancellation or a broken pipe.
            // Disconnect first so the helper refuses every subsequent tool.
            try
            {
                pipe.Dispose();
                if (child is not null) { await AdministrationSession.WaitForHelperExitAsync(child, CancellationToken.None); }
            }
            finally { watcher.Cancel(); await stop; child?.Dispose(); }
        }
    }

    private static ProcessStartInfo HelperStart(string exe, Guid operation, Process parent)
    {
        var start = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        start.ArgumentList.Add("--windows-repair-helper"); start.ArgumentList.Add(operation.ToString("N"));
        start.ArgumentList.Add(parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return start;
    }

    internal const byte OldSystemTemp = 247;
    internal const byte AllSystemTemp = 248;
    private sealed record TempReceipt(Guid Operation, RefreshEffect Result);

    // A package or token failure is shared by all tools, never a missing optional capability.
    private static void CheckToolContext(string exe, WindowsRepairTask? standardTask = null)
    {
        try
        {
            if (standardTask is { } task) { WindowsOptionalRepairs.AssertStandardContext(task); }
            WindowsRepair.AssertInstalled(exe);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { throw new System.Security.SecurityException("RefreshContextRejected", error); }
    }

    // No caller-selected path, command or journal. Only the same-account broker
    // or the already elevated installed UI may start this operation. No fallback on a lost session.
    internal static async Task<RefreshEffect> RunSystemTempAsync(bool all, IProgress<RefreshProgress> progress, CancellationToken token)
    {
        var elevated = WindowsRepair.ElevatedUi();
        if (!elevated && !AdministrationSession.Ready)
        {
            return new(RefreshAction.SystemTemp, "Blocked", Reason: WindowsRefreshViewModel.Text(
                "Phiên quản trị đã đóng. Hãy chạy lại Làm mới Windows.", "Administrator session closed. Run Windows Refresh again."));
        }
        token.ThrowIfCancellationRequested();
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe");
        WindowsRepair.AssertInstalled(exe);
        using var parent = Process.GetCurrentProcess();
        var operation = Guid.NewGuid();
        using var pipe = new NamedPipeServerStream("Nexalyt-Repair-" + operation.ToString("N"), PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var submitted = false;
        using var child = await AdministrationSession.StartHelperAsync(HelperStart(exe, operation, parent), requireSession: !elevated);
        using var watcher = new CancellationTokenSource();
        Task stop = Task.CompletedTask;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            await pipe.WaitForConnectionAsync(timeout.Token);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("WindowsRefreshPeerUnverified"); }
            token.ThrowIfCancellationRequested();
            submitted = true;
            await pipe.WriteAsync(new[] { all ? AllSystemTemp : OldSystemTemp }, CancellationToken.None);
            stop = SendStopAsync(pipe, token, watcher.Token);
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true);
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(11));
            while (await reader.ReadLineAsync(deadline.Token) is { Length: < 4096 } line)
            {
                if (line.StartsWith('+'))
                {
                    progress.Report(new(3, "Running", line[1..]) { LocalPhase = true });
                    continue;
                }
                var receipt = JsonSerializer.Deserialize<TempReceipt>(line);
                if (receipt?.Operation != operation || receipt.Result is not { Action: RefreshAction.SystemTemp, TempCounts: { Valid: true } counts } ||
                    !receipt.Result.ValidRetention || counts.All != all || receipt.Result.Bytes < 0 || receipt.Result.Deleted < 0 || receipt.Result.Held < 0)
                { break; }
                await AdministrationSession.WaitForHelperExitAsync(child, CancellationToken.None);
                if (AdministrationSession.HelperExitCode(child) == 0) { return receipt.Result; }
                break;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested && !submitted) { throw; }
        catch (Exception error) when (error is IOException or JsonException or OperationCanceledException or TimeoutException) { }
        finally
        {
            try { pipe.Dispose(); await AdministrationSession.WaitForHelperExitAsync(child, CancellationToken.None); }
            finally { watcher.Cancel(); await stop; }
        }
        return new(RefreshAction.SystemTemp, "RecoveryRequired", Reason: WindowsRefreshViewModel.Text(
            "Chưa xác minh kết quả dọn Temp Windows.", "Windows Temp cleanup could not be verified."));
    }

    private static async Task SendStopAsync(NamedPipeServerStream pipe, CancellationToken request, CancellationToken finished)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(request, finished);
        try { await Task.Delay(Timeout.InfiniteTimeSpan, linked.Token); }
        catch (OperationCanceledException) { }
        if (finished.IsCancellationRequested) { return; }
        try { await pipe.WriteAsync(new byte[] { 1 }).AsTask().WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (Exception error) when (error is IOException or TimeoutException or ObjectDisposedException) { }
    }

    private static MaintenanceJournal CreateJournal(Guid operation, bool administrative = false, bool probe = false) => new(MaintenanceJournal.DefaultRoot, operation, probe ? ProbeAction : Action,
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("WindowsRefresh/v1|" + operation.ToString("N")))), administrative: administrative);

    internal static async Task<int> RunHelperAsync(Guid operation, Process parent, NamedPipeClientStream pipe, StreamWriter writer, bool verifyOnly = false, RepairSourceChoice? source = null, bool maintenance = false, RefreshPlan? plan = null, bool probe = false, bool? systemTemp = null)
    {
        if (probe && (!ProbeAllowed || verifyOnly || maintenance || plan is not null || source is not null)) { return 4; }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        using var interrupted = new CancellationTokenSource();
        using var monitorDone = new CancellationTokenSource();
        async Task Watch()
        {
            try
            {
                var message = new byte[1];
                await pipe.ReadExactlyAsync(message, monitorDone.Token);
                if (!monitorDone.IsCancellationRequested) { interrupted.Cancel(); }
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is IOException or ObjectDisposedException) { interrupted.Cancel(); }
        }
        var monitor = Watch();
        var connected = true;
        try
        {
            if (systemTemp is bool all)
            {
                if (verifyOnly || maintenance || plan is not null || source is not null || probe || parent.HasExited) { return 4; }
                interrupted.CancelAfter(TimeSpan.FromMinutes(10));
                var updatesTemp = new InlineRefreshProgress(update =>
                {
                    if (parent.HasExited) { interrupted.Cancel(); return; }
                    writer.WriteLine("+" + update.Detail);
                });
                var effect = await MaintenanceViewModel.RefreshFilesAsync(RefreshAction.SystemTemp, all, true, updatesTemp, interrupted.Token, administrative: true);
                await writer.WriteLineAsync(JsonSerializer.Serialize(new TempReceipt(operation, effect))).WaitAsync(TimeSpan.FromSeconds(2));
                return 0;
            }
            // The journal's held global lock also excludes the existing cleanup/repair writers.
            using var journal = CreateJournal(operation, administrative: true, probe: probe);
            if (probe)
            {
                if (interrupted.IsCancellationRequested || parent.HasExited) { return 6; }
                journal.Append("Completed", ProbeReceipt);
                var handoff = new RefreshResult(operation, "Partial", false, false,
                    Enumerable.Range(0, 4).Select(index => new RefreshProgress(index, index == 0 ? "Completed" : "Skipped", "")).ToArray());
                await writer.WriteLineAsync(JsonSerializer.Serialize(new WindowsRepair.Wire("RefreshResult", "", Refresh: handoff))).WaitAsync(TimeSpan.FromSeconds(2));
                return 0;
            }
            async Task Send(WindowsRepair.Wire message)
            {
                if (!connected) { return; }
                try { await writer.WriteLineAsync(JsonSerializer.Serialize(message)).WaitAsync(TimeSpan.FromSeconds(2)); }
                catch (Exception error) when (error is IOException or TimeoutException or ObjectDisposedException)
                { connected = false; interrupted.Cancel(); }
            }
            var updates = new List<RefreshProgress>();
            var progress = new InlineRefreshProgress(update => updates.Add(update));
            WindowsRepairSource.Lease? sourceLease = null;
            try
            {
                if (source is not null)
                {
                    if (verifyOnly) { throw new IOException("RepairSourceAdmissionRejected"); }
                    if (parent.HasExited || interrupted.IsCancellationRequested) { throw new OperationCanceledException(); }
                    journal.Append("Started", "Explicit one-run source repair consent. Checking selected read-only installation medium before any online check or repair.");
                    await Send(new("RefreshProgress", "", Progress: new(0, "Running", "Checking selected Windows repair source.")));
                    sourceLease = new(source);
                    var host = WindowsRepairSource.ReadHost();
                    var indices = new[] { source.Index };
                    if (source.Index == 0)
                    {
                        if (parent.HasExited || interrupted.IsCancellationRequested || !connected) { throw new OperationCanceledException(); }
                        var inventory = await WindowsRepair.ReadSourceImageAsync(sourceLease);
                        indices = WindowsRepairSource.Indices(inventory.Output, inventory.ExitCode);
                    }
                    var selected = await WindowsRepairSource.FindCompatibleAsync(host, indices, index => WindowsRepair.ReadSourceImageAsync(sourceLease, index),
                        () => !parent.HasExited && !interrupted.IsCancellationRequested && connected);
                    sourceLease.Confirm(host, selected.Image, selected.Index);
                    journal.Append("SourceValidated", FormattableString.Invariant($"Compatibility verified: WIM index {selected.Index}; {selected.Image.Version}; {selected.Image.Architecture}; {selected.Image.Edition}. Publisher provenance is user-confirmed, not authenticated by metadata."));
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException or OperationCanceledException)
            {
                sourceLease?.Dispose();
                var state = error is OperationCanceledException ? "Cancelled" : "Failed";
                var rejected = new RefreshResult(operation, state, false, false,
                    Enumerable.Range(0, 4).Select(index => new RefreshProgress(index, index == 0 ? state : "Skipped", index == 0 ? error.Message[..Math.Min(error.Message.Length, 240)] : "")).ToArray());
                Save(journal, rejected); await Send(new("RefreshResult", "", Refresh: rejected)); return connected ? 0 : 6;
            }
            using var heldSource = sourceLease;
            async Task<RepairResult> Tool(WindowsRepairTask task)
            {
                if (!AllowsTask(verifyOnly, maintenance, task))
                { throw new IOException("WindowsMaintenanceTaskRejected"); }
                var active = updates.LastOrDefault(item => item.State == "Running" && item.Task == task);
                foreach (var update in updates) { await Send(new("RefreshProgress", "", Progress: update)); } updates.Clear();
                // Every transition checks the installed package and parent after journaling.
                WindowsRepair.AssertInstalled(Environment.ProcessPath!);
                if (!connected || interrupted.IsCancellationRequested || parent.HasExited) { throw new OperationCanceledException(); }
                RepairResult result;
                try
                {
                    result = task == WindowsRepairTask.RestoreHealth && heldSource is not null ? await WindowsRepair.RepairFromSourceAsync(heldSource) :
                        await WindowsRepair.RunFixedToolAsync(task, text =>
                            active is not null && ReportedPercent(text) is double percent
                                ? Send(new("RefreshProgress", "", Progress: active with { ToolPercent = percent }))
                                : Task.CompletedTask,
                            moving => active is null ? Task.CompletedTask : Send(new("RefreshProgress", "",
                                Progress: active with { Detail = moving ? "WorkerActive" : "WorkerWaiting" })));
                }
                catch (Exception error) when (task is WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles or WindowsRepairTask.AnalyzeComponents &&
                    error is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException or
                    System.ComponentModel.Win32Exception { NativeErrorCode: 2 or 3 or 5 or 740 })
                { throw new CheckUnavailableException(error); }
                SaveToolLog(journal, task, result);
                return result;
            }
            RefreshExtra? earlyDns = null;
            bool Connected() => connected && !interrupted.IsCancellationRequested && !parent.HasExited;
            async Task<RepairResult> Dns(WindowsRepairTask task)
            {
                if (task != WindowsRepairTask.FlushDns || plan?.Network != true) { throw new IOException("RefreshPlanTaskRejected"); }
                foreach (var update in updates) { await Send(new("RefreshProgress", "", Progress: update)); }
                updates.Clear();
                CheckToolContext(Environment.ProcessPath!);
                if (!Connected()) { throw new OperationCanceledException(); }
                return await WindowsRepair.RunFixedToolAsync(task, _ => Task.CompletedTask);
            }
            void SaveCore(RefreshResult value) => Save(journal, plan is null ? value : WindowsRefreshPlan.Attach(value, plan, earlyDns));
            var result = maintenance ? await WindowsRefreshMaintenance.RunAsync(operation, Tool, SaveCore, progress,
                () => connected && !interrupted.IsCancellationRequested && !parent.HasExited, WindowsCleanupTasks.ReadServicingState, verifyOnly, interrupted.Token, waitForWorkers: true,
                onWaiting: async step =>
                {
                    foreach (var update in updates) { await Send(new("RefreshProgress", "", Progress: update)); }
                    updates.Clear();
                    if (step == 0 && plan?.Network == true && earlyDns is null && Connected())
                    {
                        earlyDns = await WindowsRefreshPlan.DuringWaitAsync(operation, plan, Dns, value => Save(journal, value),
                            progress, Connected, WindowsCleanupTasks.ReadServicingState, interrupted.Token);
                        foreach (var update in updates) { await Send(new("RefreshProgress", "", Progress: update)); }
                        updates.Clear();
                    }
                    await Send(new("RefreshProgress", "", Progress: new(step, "Running", "WaitingForServicing")));
                }) :
                await RunCoreAsync(operation, Tool, SaveCore, progress,
                () => connected && !interrupted.IsCancellationRequested && !parent.HasExited, verifyOnly, interrupted.Token);
            if (maintenance && !verifyOnly && source is null && Connected() && result.State == "Completed" &&
                !result.RestartRequired)
            {
                foreach (var update in updates) { await Send(new("RefreshProgress", "", Progress: update)); }
                updates.Clear();
                await Send(new("RefreshProgress", "", Progress: new(3, "Running", "VerifyRepository")));
                CheckToolContext(Environment.ProcessPath!);
                result = result with { Repository = await WindowsRepair.VerifyRepositoryAsync(Connected, interrupted.Token) };
                SaveCore(result);
            }
            if (plan is not null)
            {
                result = WindowsRefreshPlan.Attach(result, plan, earlyDns);
                result = await WindowsRefreshPlan.RunPhaseAsync(result, true, Dns, value => Save(journal, value), progress, Connected,
                    WindowsCleanupTasks.ReadServicingState, interrupted.Token, independentUserTools: true);
            }
            foreach (var update in updates) { await Send(new("RefreshProgress", "", Progress: update)); }
            await Send(new("RefreshResult", "", Refresh: result));
            return connected ? 0 : 6;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            try { await writer.WriteLineAsync(JsonSerializer.Serialize(new WindowsRepair.Wire("Error", error.GetType().Name))).WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (Exception sendError) when (sendError is IOException or TimeoutException or ObjectDisposedException) { }
            return 7;
        }
        finally { monitorDone.Cancel(); await monitor; }
    }

    internal static double? ReportedPercent(string output)
    {
        var tail = output[^Math.Min(output.Length, 512)..].Replace("\0", "", StringComparison.Ordinal);
        var end = tail.LastIndexOf('%');
        if (end < 1) { return null; }
        var start = end;
        while (start > 0 && (char.IsAsciiDigit(tail[start - 1]) || tail[start - 1] is ',' or '.')) { start--; }
        if (start == end || start == 0 && output.Length > 512 || start > 0 && tail[start - 1] is '-' or '+') { return null; }
        return double.TryParse(tail[start..end].Replace(',', '.'), System.Globalization.NumberStyles.AllowDecimalPoint,
            System.Globalization.CultureInfo.InvariantCulture, out var value) && value is >= 0 and <= 100 ? value : null;
    }

    private sealed class InlineRefreshProgress(Action<RefreshProgress> report) : IProgress<RefreshProgress>
    {
        public void Report(RefreshProgress value) => report(value);
    }
}

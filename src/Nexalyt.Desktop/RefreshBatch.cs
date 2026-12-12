using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nexalyt.Desktop;

// These choices stay in the standard UI process. No serialized receipt grants cleanup authority.
internal sealed record RefreshOptions(bool Temp = true, bool AllTemp = false, bool Recent = false, bool Bin = false,
    bool Delivery = false, bool Volume = false, bool GroupPolicy = false, bool Winsock = false, bool Ip = false)
{
    internal IEnumerable<RefreshAction> Actions()
    {
        if (Volume) { yield return RefreshAction.Volume; }
        if (Temp) { yield return RefreshAction.Account; yield return RefreshAction.SystemTemp; }
        if (Recent) { yield return RefreshAction.Recent; }
        if (Delivery) { yield return RefreshAction.Delivery; }
        if (Bin) { yield return RefreshAction.Bin; }
        if (GroupPolicy) { yield return RefreshAction.Policy; }
        if (Winsock) { yield return RefreshAction.Winsock; }
        if (Ip) { yield return RefreshAction.Ip; }
    }
}
internal enum RefreshAction { Account, SystemTemp, Recent, Delivery, Bin, Volume, Policy, Winsock, Ip }
internal sealed record RefreshEffect(RefreshAction Action, string State, long Deleted = 0, long Bytes = 0, long Held = 0,
    int? ExitCode = null, bool Restart = false, string Reason = "")
{
    internal static string Label(RefreshAction action) => action switch
    {
        RefreshAction.Account => WindowsRefreshViewModel.Text("Temp tài khoản", "Account Temp"),
        RefreshAction.SystemTemp => WindowsRefreshViewModel.Text("Temp Windows", "Windows Temp"),
        RefreshAction.Recent => WindowsRefreshViewModel.Text("Lối tắt gần đây", "Recent shortcuts"),
        RefreshAction.Bin => WindowsRefreshViewModel.Text("Thùng rác ổ Windows", "Windows volume Recycle Bin"),
        RefreshAction.Delivery => WindowsRefreshViewModel.Text("Cache phân phối cập nhật", "Delivery Optimization cache"),
        RefreshAction.Volume => "CHKDSK",
        RefreshAction.Policy => "GPUpdate",
        RefreshAction.Winsock => "Winsock",
        RefreshAction.Ip => "TCP/IP",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };
    private string StateText => State switch
    {
        "Completed" => WindowsRefreshViewModel.Text("Hoàn tất", "Completed"),
        "Partial" => WindowsRefreshViewModel.Text("Một phần", "Partial"),
        "Blocked" => WindowsRefreshViewModel.Text("Bị chặn", "Blocked"),
        "Cancelled" => WindowsRefreshViewModel.Text("Đã dừng", "Stopped"),
        "Skipped" => WindowsRefreshViewModel.Text("Bỏ qua", "Skipped"),
        "Failed" => WindowsRefreshViewModel.Text("Lỗi", "Failed"),
        _ => WindowsRefreshViewModel.Text("Cần kiểm tra", "Review required")
    };
    internal string Describe() => $"{Label(Action)} · {StateText}" +
        (ExitCode.HasValue ? $" · Exit={ExitCode}" : "") +
        (Action is RefreshAction.Account or RefreshAction.SystemTemp or RefreshAction.Recent
            ? WindowsRefreshViewModel.Text($" · Đã xóa {Deleted:N0} ({MaintenanceInspection.Size(Bytes)}) · Giữ {Held:N0}",
                $" · Removed {Deleted:N0} ({MaintenanceInspection.Size(Bytes)}) · Kept {Held:N0}") : "") +
        (Reason.Length == 0 ? "" : " · " + Reason);
}
internal sealed record RefreshBatchReport(IReadOnlyList<RefreshEffect> Results)
{
    internal string Summary => !Results.Any(r => r.Action is RefreshAction.Account or RefreshAction.SystemTemp or RefreshAction.Recent)
        ? WindowsRefreshViewModel.Text($"Hoàn tất {Results.Count(r => r.State == "Completed")}/{Results.Count} mục", $"Completed {Results.Count(r => r.State == "Completed")}/{Results.Count} tasks")
        : WindowsRefreshViewModel.Text(
        $"Đã xóa {Results.Sum(r => r.Deleted):N0} mục · {MaintenanceInspection.Size(Results.Sum(r => r.Bytes))} · Giữ {Results.Sum(r => r.Held):N0}",
        $"Removed {Results.Sum(r => r.Deleted):N0} items · {MaintenanceInspection.Size(Results.Sum(r => r.Bytes))} · Kept {Results.Sum(r => r.Held):N0}");
}

internal static class RefreshBatch
{
    // A separate, deterministic pair links the standard-user phase to the validated core.
    // Never reopen a writable journal or hold its global lock across another helper.
    private const string ScopeAction = "Windows Refresh · Saved scope";
    private const string BatchAction = "Windows Refresh · Cleanup";
    private static byte[] Key(Guid core, bool complete) => SHA256.HashData(System.Text.Encoding.ASCII.GetBytes($"RefreshBatch/v1/{core:N}/{complete}"));
    internal static void Record(string root, Guid core, RefreshAction[] actions, RefreshBatchReport? report)
    {
        var key = Key(core, report is not null);
        using var journal = new MaintenanceJournal(root, new Guid(key.AsSpan(0, 16)), report is null ? ScopeAction : BatchAction, Convert.ToHexString(key));
        // This file only records the saved selection. It never claims a cleanup effect.
        if (report is null) { journal.Append("Completed", JsonSerializer.Serialize(actions)); return; }
        // Only fixed codes and counters. In particular no gpresult text, paths, IPs or drive labels.
        var saved = report.Results.Select(r => r with { Reason = "" }).ToArray();
        journal.Append(saved.All(r => r.State == "Completed") ? "Completed" : "Partial", JsonSerializer.Serialize(saved));
    }
    internal static RefreshResult Reopen(string root, RefreshResult core)
    {
        if (core.VerificationOnly || core.Maintenance?.State is not ("Verified" or "NotNeeded") || core.State is not ("Completed" or "Partial")) { return core; }
        string Read(bool complete)
        {
            var records = MaintenanceJournal.ReadOperation(root, new Guid(Key(core.Operation, complete).AsSpan(0, 16)), complete ? BatchAction : ScopeAction);
            if (records is not [{ State: "Completed" or "Partial" }]) { throw new IOException("InvalidRefreshBatchRecord"); }
            return records[0].Evidence;
        }
        RefreshAction[]? expected;
        try { expected = JsonSerializer.Deserialize<RefreshAction[]>(Read(false)); }
        catch (FileNotFoundException) { return core; } // older or Windows-only run
        RefreshEffect[]? saved;
        try { saved = JsonSerializer.Deserialize<RefreshEffect[]>(Read(true)); }
        catch (FileNotFoundException) { return core with { State = "Unverified" }; }
        if (expected is not { Length: > 0 and <= 9 } || expected.Distinct().Count() != expected.Length ||
            saved is null || saved.Length != expected.Length || saved.Where((r, i) => r is null || !Enum.IsDefined(r.Action) || r.Action != expected[i] ||
            r.State is not ("Completed" or "Partial" or "Skipped" or "Failed" or "RecoveryRequired" or "Blocked" or "Cancelled" or "Unverified" or "NotNeeded") ||
            r.Deleted is < 0 or > 1000000000 || r.Bytes is < 0 or > (1L << 58) || r.Held is < 0 or > 1000000000 || r.Reason != "").Any())
        { throw new IOException("InvalidRefreshBatch"); }
        return Combine(core, saved);
    }
    private static RefreshResult Combine(RefreshResult core, IReadOnlyList<RefreshEffect> results)
    {
        var restart = results.Any(r => r.Restart);
        return core with { Batch = new(results), RestartRequired = restart,
            State = restart ? "RestartRequired" : results.All(r => r.State == "Completed") ? core.State : "Partial" };
    }

    internal static bool Include(MaintenanceFile file, bool all, DateTimeOffset now) =>
        file.CanSelect && (file.Group == CleanupSources.RecentLinks ||
            SafeCleaner.TempSource(file.Group) && (all || !file.TempFolder &&
                SafeCleaner.Eligibility("Temp tài khoản", file.Name, file.LastWriteUtc, now).StartsWith("Có thể", StringComparison.Ordinal)));

    internal static async Task<RefreshResult> FinishAsync(RefreshResult core, RefreshOptions options,
        Func<RefreshAction, Task<RefreshEffect>> execute, IProgress<RefreshProgress> progress, CancellationToken token, string? journalRoot = null)
    {
        if (core.VerificationOnly || core.RestartRequired || core.RecoverySuggested ||
            !(core.State == "Completed" || core.State == "Partial" && core.Followthrough is { WindowsState: "Completed", Reason: "" } follow &&
                follow.Tools.All(t => t.State is "Completed" or "Read" or "NeedsCheck")) ||
            core.Maintenance?.State is not ("NotNeeded" or "Verified")) { return core; }

        var results = new List<RefreshEffect>();
        var stopped = false;
        var actions = options.Actions().ToArray();
        if (actions.Length == 0) { return core; }
        if (journalRoot is not null) { Record(journalRoot, core.Operation, actions, null); }
        foreach (var action in actions)
        {
            if (stopped || token.IsCancellationRequested)
            { results.Add(new(action, "Skipped")); continue; }
            progress.Report(new(3, "Running", $"{results.Count + 1}/{actions.Length} · {RefreshEffect.Label(action)}") { LocalPhase = true });
            try
            {
                token.ThrowIfCancellationRequested();
                var result = await execute(action);
                if (result.Action != action) { throw new IOException("BatchActionMismatch"); }
                results.Add(result);
                stopped = result.State is "Cancelled" or "RecoveryRequired" or "Blocked" or "Failed" or "Unverified" ||
                    result.Restart && !(action == RefreshAction.Winsock && result.ExitCode == 0);
            }
            catch (OperationCanceledException) { results.Add(new(action, "Cancelled")); stopped = true; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                System.Security.SecurityException or System.ComponentModel.Win32Exception or InvalidOperationException or
                System.Security.Cryptography.CryptographicException or TimeoutException)
            { results.Add(new(action, "Unverified", Reason: error.GetType().Name)); stopped = true; }
        }
        var final = Combine(core, results);
        if (journalRoot is not null)
        {
            try { Record(journalRoot, core.Operation, actions, final.Batch); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
            { return final with { State = "Unverified" }; }
        }
        return final;
    }
}

internal sealed partial class MaintenanceViewModel
{
    private string? _storageReading;
    internal Func<string>? StorageReading { get; set; }
    internal Task<RefreshResult> RunBundleAsync(RefreshPlan plan, RefreshOptions options, nint owner,
        IProgress<RefreshProgress> progress, CancellationToken token)
    {
        if (!CanManage) { throw new InvalidOperationException("MaintenanceBusy"); }
        if (!_journalAvailable) { throw new IOException("MaintenanceJournalUnavailable"); }
        // Do not leave a pre-refresh preview usable after a separate maintenance pass.
        _cleanupGeneration++; _cleanupConsumed = true; _cleanupCoverage.Reset();
        if (_cleanupGroups is not null) { foreach (var group in _cleanupGroups) { group.Reset(); } }
        Recycle = null; CleanupNotify();
        var pacing = LiveActive?.Invoke() == true;
        _storageReading = StorageReading?.Invoke();
        return RunWindowsRefreshCoreAsync(progress, async (updates, stop) =>
        {
            var core = await WindowsRefresh.RunPlannedAsync(plan, updates, stop);
            return await RefreshBatch.FinishAsync(core, options, Run, updates, stop, MaintenanceJournal.DefaultRoot);

            async Task<RefreshEffect> Run(RefreshAction action)
            {
                stop.ThrowIfCancellationRequested();
                var conditions = WindowsCleanupTasks.ReadServicingState();
                if (conditions.RestartRequired || conditions.ActiveTask) { return new(action, "Blocked", Restart: conditions.RestartRequired, Reason: WindowsRefreshViewModel.Text("Windows đang bảo trì hoặc chờ khởi động lại", "Servicing or restart pending")); }
                if (action is RefreshAction.Account or RefreshAction.SystemTemp or RefreshAction.Recent)
                { return await RefreshFilesAsync(action, options.AllTemp, pacing, updates, stop); }
                if (action == RefreshAction.Bin)
                {
                    if (owner == 0) { return new(action, "Blocked"); }
                    var snapshot = RecycleBinAccess.Query(Path.GetPathRoot(Environment.SystemDirectory)!);
                    if (snapshot.Items == 0) { return new(action, "Completed"); }
                    var entry = await RecycleBinAccess.EmptyAsync(snapshot, owner, stop);
                    return new(action, entry.State, Reason: entry.Evidence);
                }
                var task = action switch
                {
                    RefreshAction.Delivery => WindowsRepairTask.CleanDelivery,
                    RefreshAction.Volume => WindowsRepairTask.CheckSystemVolume,
                    RefreshAction.Policy => WindowsRepairTask.ApplyPolicies,
                    RefreshAction.Winsock => WindowsRepairTask.ResetWinsock,
                    RefreshAction.Ip => WindowsRepairTask.ResetIp,
                    _ => throw new IOException("UnexpectedRefreshAction")
                };
                var result = await WindowsRepair.RunAsync(task, new Progress<string>(_ => { }), stop);
                return new(action, result.State, ExitCode: result.ExitCode, Restart: result.Restart, Reason: result.Summary);
            }
        }, LoadHistoryAsync, token);
    }

    private static async Task<RefreshEffect> RefreshFilesAsync(RefreshAction action, bool all, bool pace,
        IProgress<RefreshProgress> progress, CancellationToken token)
    {
        var recent = action == RefreshAction.Recent;
        var row = new CleanupGroup(action == RefreshAction.SystemTemp ? CleanupKind.SystemTemp : CleanupKind.UserTemp,
            RefreshEffect.Label(action), "", "", () => false);
        if (recent) { row.ScanCursors.Add(new(CleanupSources.RecentLinks, SafeCleaner.Root(CleanupSources.RecentLinks), true)); }
        else { InitializeCleanupCursors(row); }
        return await ProcessRefreshFilesAsync(action, row, all, pace, progress, SafeCleaner.Root, MaintenanceJournal.DefaultRoot, token);
    }

    internal static async Task<RefreshEffect> ProcessRefreshFilesAsync(RefreshAction action, CleanupGroup row, bool all, bool pace,
        IProgress<RefreshProgress> progress, Func<string, string> resolve, string ledger, CancellationToken token)
    {
        var recent = action == RefreshAction.Recent;
        long deleted = 0, bytes = 0, held = 0, excluded = 0;
        var elapsed = Stopwatch.StartNew();
        var pulse = Stopwatch.StartNew();
        RefreshEffect End(string state, string reason = "") => new(action, state, deleted, bytes, held + excluded, Reason: reason);
        try
        {
            using var log = new SafeCleaner.TempLog(ledger);
            do
            {
                token.ThrowIfCancellationRequested();
                var page = ReadCleanupPart(row, pace, token);
                var now = DateTimeOffset.UtcNow;
                held += page.Footprint.Skipped;
                if (!all && !recent) { excluded += page.Files.Count(f => !RefreshBatch.Include(f, false, now)); }
                if (page.Files.Any(f => recent ? f.Group != CleanupSources.RecentLinks : !SafeCleaner.TempSource(f.Group)))
                { return End("Blocked"); }
                // Finish child files first. Preview each batch immediately before its single-use execution.
                foreach (var batch in page.Files.Concat(page.TempFolders).Where(file => RefreshBatch.Include(file, all, now)).Chunk(SafeCleaner.MaximumSelected))
                {
                    token.ThrowIfCancellationRequested();
                    if (elapsed.Elapsed > TimeSpan.FromMinutes(10)) { return End("Partial", WindowsRefreshViewModel.Text("Hết thời gian dọn", "Cleanup time limit")); }
                    if (pulse.ElapsedMilliseconds >= 400)
                    {
                        progress.Report(new(3, "Running", $"{row.Name} · {deleted:N0} · {MaintenanceInspection.Size(bytes)}") { LocalPhase = true });
                        pulse.Restart();
                    }
                    var started = Stopwatch.GetTimestamp();
                    var plan = SafeCleaner.PreviewCore(batch, false, resolve, manualTemp: true);
                    if (plan.Targets.Count == 0) { held += plan.Skipped.Count; }
                    else
                    {
                        token.ThrowIfCancellationRequested();
                        var result = SafeCleaner.ExecuteCore(plan, ledger, resolve, token, tempLog: recent ? null : log);
                        deleted += result.Deleted; bytes += result.LogicalBytes; held += result.Skipped;
                        if (!result.JournalVerified || result.Failed != 0 || result.State is "RecoveryRequired" or "Blocked")
                        { return End("RecoveryRequired"); }
                        if (result.State == "Cancelled") { return End("Cancelled"); }
                    }
                    if (pace)
                    {
                        var pause = (int)Math.Clamp(Stopwatch.GetElapsedTime(started).TotalMilliseconds * (90d / Environment.ProcessorCount - 1), 0, 150);
                        if (pause > 0) { await Task.Delay(pause, token); }
                    }
                }
            } while (row.HasMore && elapsed.Elapsed < TimeSpan.FromMinutes(10));
            return row.PartialInventory ? End("Partial", WindowsRefreshViewModel.Text("Có vị trí chưa đọc hết", "Incomplete scan")) : End(held > 0 ? "Partial" : "Completed");
        }
        catch (OperationCanceledException) { return End("Cancelled"); }
        catch (Exception error) when (error is IOException or System.Security.SecurityException or UnauthorizedAccessException or ArgumentException)
        { return End("Unverified", error.GetType().Name); }
        finally { row.Reset(); }
    }
}

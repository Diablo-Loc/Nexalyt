using System.IO;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexalyt.Desktop;

// These choices stay in the standard UI process. No serialized receipt grants cleanup authority.
internal sealed record RefreshOptions(bool Temp = true, bool AllTemp = false, bool Recent = false, bool Bin = false,
    bool Delivery = false, bool Volume = false, bool GroupPolicy = false, bool Winsock = false, bool Ip = false,
    bool Thumbnails = false,
    bool DirectX = false,
    bool Reports = false,
    bool Dumps = false,
    bool OtherBins = false,
    bool UpdateRepair = false,
    bool OnlineScan = false,
    bool Schedule = false)
{
    [JsonIgnore] internal IReadOnlySet<RefreshAction>? RetryActions { get; init; }
    [JsonIgnore] internal bool ExtrasOnly { get; init; }
    internal IEnumerable<RefreshAction> Actions() => Selected().Where(a => RetryActions is null || RetryActions.Contains(a));
    private IEnumerable<RefreshAction> Selected()
    {
        if (OnlineScan) { yield return RefreshAction.OnlineScan; }
        else if (Volume) { yield return RefreshAction.Volume; }
        if (Schedule && OnlineScan) { yield return RefreshAction.Schedule; }
        if (Temp) { yield return RefreshAction.Account; yield return RefreshAction.SystemTemp; }
        if (Thumbnails) { yield return RefreshAction.Thumbnails; }
        if (DirectX) { yield return RefreshAction.DirectX; }
        if (Reports) { yield return RefreshAction.Reports; }
        if (Dumps) { yield return RefreshAction.Dumps; }
        if (Recent) { yield return RefreshAction.Recent; }
        if (UpdateRepair) { yield return RefreshAction.UpdateRepair; }
        if (Delivery) { yield return RefreshAction.Delivery; }
        if (Bin) { yield return RefreshAction.Bin; }
        if (OtherBins) { yield return RefreshAction.OtherBins; }
        if (GroupPolicy) { yield return RefreshAction.Policy; }
        if (Winsock) { yield return RefreshAction.Winsock; }
        if (Ip) { yield return RefreshAction.Ip; }
    }
}
internal enum RefreshAction { Account, SystemTemp, Recent, Delivery, Bin, Volume, Policy, Winsock, Ip, Thumbnails, DirectX, Reports, Dumps, OtherBins, UpdateRepair, OnlineScan, Schedule }
// Aggregate counters only. Earlier receipts included policy exclusions in Held.
internal sealed record TempScopeCounts(bool All, long Recent, long Other, long ScanSkipped)
{
    [JsonPropertyName("b"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? ObservedBytes { get; init; }
    [JsonPropertyName("a"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? RemainingBytes { get; init; }
    [JsonPropertyName("l"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long Locked { get; init; }
    [JsonPropertyName("d"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long Denied { get; init; }
    [JsonPropertyName("p"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long Protected { get; init; }
    [JsonPropertyName("n"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long NonEmpty { get; init; }
    internal bool Valid => ObservedBytes is null or (>= 0 and <= (1L << 58)) && RemainingBytes is null or (>= 0 and <= (1L << 58)) &&
        NonEmpty is >= 0 and <= 1000000000 && Locked is >= 0 and <= 1000000000 && Denied is >= 0 and <= 1000000000 && Protected is >= 0 and <= 1000000000 &&
        Recent is >= 0 and <= 1000000000 && Other is >= 0 and <= 1000000000 &&
        ScanSkipped is >= 0 and <= 1000000000 && (!All || Recent == 0 && Other == 0);
    internal string Describe() => (All
        ? WindowsRefreshViewModel.Text(" · Toàn bộ Temp", " · All Temp")
        : WindowsRefreshViewModel.Text($" · Ngoài phạm vi: {Recent:N0} tệp dưới 7 ngày, {Other:N0} tệp cũ khác loại",
            $" · Excluded: {Recent:N0} files under 7 days old, {Other:N0} older files of other types")) +
        (ObservedBytes is long before ? WindowsRefreshViewModel.Text(
            $" · Đọc được trước → sau: {MaintenanceInspection.Size(before)} → {(RemainingBytes is long after ? MaintenanceInspection.Size(after) : "chưa đo lại")}",
            $" · Observed before → after: {MaintenanceInspection.Size(before)} → {(RemainingBytes is long end ? MaintenanceInspection.Size(end) : "not remeasured")}") : "") +
        (Locked > 0 ? WindowsRefreshViewModel.Text($" · Đang dùng: {Locked:N0}", $" · In use: {Locked:N0}") : "") +
        (Denied > 0 ? WindowsRefreshViewModel.Text($" · Thiếu quyền: {Denied:N0}", $" · Access denied: {Denied:N0}") : "") +
        (NonEmpty > 0 ? WindowsRefreshViewModel.Text($" · Thư mục còn nội dung: {NonEmpty:N0}", $" · Nonempty folders: {NonEmpty:N0}") : "") +
        (Protected > 0 ? WindowsRefreshViewModel.Text($" · Được bảo vệ, đã đổi hoặc còn nội dung: {Protected:N0}", $" · Protected, changed or nonempty: {Protected:N0}") : "") +
        (ScanSkipped > 0 ? WindowsRefreshViewModel.Text($" · Bỏ qua khi quét: {ScanSkipped:N0} mục/nhánh", $" · Skipped during scan: {ScanSkipped:N0} entries/branches") : "");
}
internal sealed record RefreshEffect(RefreshAction Action, string State, long Deleted = 0, long Bytes = 0, long Held = 0,
    int? ExitCode = null, bool Restart = false, string Reason = "")
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TempScopeCounts? TempCounts { get; init; }
    [JsonPropertyName("l"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long CacheLocked { get; init; }
    [JsonPropertyName("d"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long CacheDenied { get; init; }
    internal bool ValidRetention => CacheLocked >= 0 && CacheDenied >= 0 && CacheLocked <= Held && CacheDenied <= Held - CacheLocked &&
        (CacheLocked == 0 && CacheDenied == 0 || IsFileGroup && Action is not (RefreshAction.Account or RefreshAction.SystemTemp) && !Passed) &&
        (TempCounts?.NonEmpty ?? 0) <= Held;
    // Only these fixed codes may reach the journal. Never persist exception text or paths.
    [JsonPropertyName("h"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hold { get; init; }
    internal bool ValidHold => Hold is null || State == "Blocked" &&
        Hold is "Unknown" or "Reboot" or "Busy" or "MSI" or "TiWorker" or "MoUsoCoreWorker" or "sfc" or "dism";
    internal string HoldText => Hold switch
    {
        "Unknown" => WindowsRefreshViewModel.Text("Không đọc được trạng thái bảo trì", "Servicing status unavailable"),
        "Reboot" => WindowsRefreshViewModel.Text("Windows yêu cầu khởi động lại", "Windows restart pending"),
        "MSI" => WindowsRefreshViewModel.Text("Windows Installer đang bận", "Windows Installer is busy"),
        "Busy" => WindowsRefreshViewModel.Text("Windows đang bảo trì", "Windows servicing is active"),
        _ => WindowsRefreshViewModel.Text($"Đang có {Hold}. Thử lại sau khi tiến trình này kết thúc.", $"{Hold} is active. Retry after it exits.")
    };
    // Only a completed traversal can report ordinary retention. Earlier receipts remain conservative.
    [JsonPropertyName("k"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool KeptOnly { get; init; }
    internal bool IsFileGroup => Action is RefreshAction.Account or RefreshAction.SystemTemp or RefreshAction.Recent or
        RefreshAction.Thumbnails or RefreshAction.DirectX or RefreshAction.Reports or RefreshAction.Dumps;
    internal bool Passed => State is "Completed" or "NotNeeded";
    internal static string Label(RefreshAction action) => action switch
    {
        RefreshAction.Thumbnails => WindowsRefreshViewModel.Text("Bộ nhớ đệm ảnh thu nhỏ", "Thumbnail cache"),
        RefreshAction.DirectX => WindowsRefreshViewModel.Text("Cache DirectX", "DirectX cache"),
        RefreshAction.Reports => WindowsRefreshViewModel.Text("Báo cáo lỗi", "Error reports"),
        RefreshAction.Dumps => WindowsRefreshViewModel.Text("Bản kết xuất lỗi", "Crash dumps"),
        RefreshAction.OtherBins => WindowsRefreshViewModel.Text("Thùng rác ổ khác", "Other Recycle Bins"),
        RefreshAction.UpdateRepair => WindowsRefreshViewModel.Text("Phục hồi Windows Update", "Windows Update recovery"),
        RefreshAction.OnlineScan => WindowsRefreshViewModel.Text("CHKDSK /scan", "CHKDSK /scan"),
        RefreshAction.Schedule => WindowsRefreshViewModel.Text("Kiểm tra khi khởi động", "Boot-time disk check"),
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
        "NotNeeded" when TempCounts is not null => WindowsRefreshViewModel.Text("Không có tệp thuộc phạm vi đã chọn", "No files in the selected scope"),
        "NotNeeded" => WindowsRefreshViewModel.Text("Không cần chạy", "Not needed"),
        "Completed" => WindowsRefreshViewModel.Text("Hoàn tất", "Completed"),
        "Partial" when KeptOnly => WindowsRefreshViewModel.Text("Hoàn tất, có mục giữ lại", "Finished with retained items"),
        "Partial" when ExitCode == 0 => WindowsRefreshViewModel.Text("Đã chạy, cần kiểm tra hiệu lực", "Ran, verify the effect"),
        "Partial" => WindowsRefreshViewModel.Text("Một phần", "Partial"),
        "Blocked" => WindowsRefreshViewModel.Text("Bị chặn", "Blocked"),
        "Cancelled" => WindowsRefreshViewModel.Text("Đã dừng", "Stopped"),
        "Skipped" => WindowsRefreshViewModel.Text("Bỏ qua", "Skipped"),
        "Failed" => WindowsRefreshViewModel.Text("Lỗi", "Failed"),
        _ => WindowsRefreshViewModel.Text("Cần kiểm tra", "Review required")
    };
    private string Explanation => (State, Action) switch
    {
        ("Failed", _) when ExitCode is not null => WindowsRefreshViewModel.Text("Công cụ trả lỗi", "Tool returned an error"),
        ("Partial", RefreshAction.Policy) when ExitCode == 0 => WindowsRefreshViewModel.Text("GPUpdate trả mã 0. Kiểm tra chính sách sau khi đăng nhập lại.", "GPUpdate returned 0. Verify policies after signing in again."),
        ("Partial", _) when KeptOnly && TempCounts is null && (Held == 0 || Held > CacheLocked + CacheDenied) => WindowsRefreshViewModel.Text("Giữ mục bị khóa, được bảo vệ hoặc đã thay đổi", "Locked, protected or changed items retained"),
        ("RecoveryRequired", _) => WindowsRefreshViewModel.Text("Dừng để kiểm tra nhật ký trước khi chạy lại", "Stopped. Check the journal before retrying"),
        ("Unverified", _) when ExitCode is null => WindowsRefreshViewModel.Text("Không nhận được kết quả xác nhận", "No confirmed result received"),
        ("Blocked", _) when Hold is not null => HoldText,
        ("Blocked", _) when Reason.Length == 0 => WindowsRefreshViewModel.Text("Chưa đạt điều kiện an toàn", "Safety prerequisites not met"),
        ("Skipped", _) when Reason.Length == 0 => WindowsRefreshViewModel.Text("Đã dừng hoặc thiếu điều kiện chạy", "Stopped or prerequisite missing"),
        _ => ""
    };
    internal string Describe() => $"{Label(Action)} · {StateText}" +
        (ExitCode.HasValue ? $" · Exit={ExitCode}" : "") +
        (Action is RefreshAction.Account or RefreshAction.SystemTemp or RefreshAction.Recent or RefreshAction.Thumbnails or RefreshAction.DirectX or RefreshAction.Reports or RefreshAction.Dumps
            ? WindowsRefreshViewModel.Text($" · Đã xóa {Deleted:N0} ({MaintenanceInspection.Size(Bytes)})",
                $" · Removed {Deleted:N0} ({MaintenanceInspection.Size(Bytes)})") +
                (Held > 0 ? WindowsRefreshViewModel.Text($" · Giữ {Held:N0}", $" · Kept {Held:N0}") : "") : "") +
        (CacheLocked > 0 ? WindowsRefreshViewModel.Text($" · Đang dùng: {CacheLocked:N0}", $" · In use: {CacheLocked:N0}") : "") +
        (CacheDenied > 0 ? WindowsRefreshViewModel.Text($" · Thiếu quyền: {CacheDenied:N0}", $" · Access denied: {CacheDenied:N0}") : "") +
        (TempCounts?.Describe() ?? "") + (Explanation.Length == 0 ? "" : " · " + Explanation) + (Reason.Length == 0 ? "" : " · " + Reason);
}
internal sealed record RefreshBatchReport(IReadOnlyList<RefreshEffect> Results)
{
    internal long Excluded => Results.Sum(r => (r.TempCounts?.Recent ?? 0) + (r.TempCounts?.Other ?? 0));
    internal string Summary => Counts + (Results.Any(r => r.IsFileGroup) ? " · " + FilesSummary : "") + (Excluded > 0 && !ShowExcludedInCaption
        ? WindowsRefreshViewModel.Text($" · Ngoài phạm vi {Excluded:N0}", $" · Out of scope {Excluded:N0}") : "");
    private string Counts
    {
        get
        {
            var passed = Results.Count(r => r.Passed);
            var kept = Results.Count(r => r.KeptOnly && r.Held > 0);
            var skipped = Results.Count(r => r.State is "Skipped" or "Blocked" || r.KeptOnly && r.Held == 0);
            var review = Results.Count - passed - kept - skipped;
            return WindowsRefreshViewModel.Text($"Nhóm bổ sung · Đạt {passed}/{Results.Count}", $"Extra groups · OK {passed}/{Results.Count}") +
                (kept > 0 ? WindowsRefreshViewModel.Text($" · Có giữ lại {kept}", $" · Retained items in {kept}") : "") +
                (skipped > 0 ? WindowsRefreshViewModel.Text($" · Bỏ qua {skipped}", $" · Skipped {skipped}") : "") +
                (review > 0 ? WindowsRefreshViewModel.Text($" · Cần xem {review}", $" · Review {review}") : "");
        }
    }
    private bool ShowExcludedInCaption => Excluded > 0 && Results.All(r => r.Deleted == 0);
    internal string FilesSummary
    {
        get
        {
            // Scan exclusions and refused access can describe the same branch.
            // Never add them to the count of files retained during deletion.
            var held = Results.Sum(r => r.Held);
            var skipped = Results.Sum(r => r.TempCounts?.ScanSkipped ?? 0);
            var deleted = Results.Sum(r => r.Deleted);
            var summary = deleted > 0 ? WindowsRefreshViewModel.Text(
                $"Đã xóa {deleted:N0} mục · {MaintenanceInspection.Size(Results.Sum(r => r.Bytes))}",
                $"Removed {deleted:N0} items · {MaintenanceInspection.Size(Results.Sum(r => r.Bytes))}") :
                WindowsRefreshViewModel.Text("Không xóa mục nào", "Nothing removed");
            if (held > 0) { summary += WindowsRefreshViewModel.Text($" · Giữ {held:N0}", $" · Kept {held:N0}"); }
            if (skipped > 0) { summary += WindowsRefreshViewModel.Text($" · Bỏ qua khi quét {skipped:N0}", $" · Skipped during scan {skipped:N0}"); }
            if (ShowExcludedInCaption) { summary += WindowsRefreshViewModel.Text($" · Ngoài phạm vi {Excluded:N0}", $" · Out of scope {Excluded:N0}"); }
            return summary;
        }
    }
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
        using var journal = new MaintenanceJournal(root, new Guid(key.AsSpan(0, 16)), report is null ? ScopeAction : BatchAction, Convert.ToHexString(key), administrative: WindowsRepair.ElevatedUi());
        // This file only records the saved selection. It never claims a cleanup effect.
        if (report is null) { journal.Append("Completed", JsonSerializer.Serialize(actions)); return; }
        // Only fixed codes and counters. In particular no gpresult text, paths, IPs or drive labels.
        var saved = report.Results.Select(r => r with { Reason = "" }).ToArray();
        journal.Append(saved.All(r => r.State is "Completed" or "NotNeeded") ? "Completed" : "Partial", JsonSerializer.Serialize(saved));
    }
    internal static RefreshResult Reopen(string root, RefreshResult core)
    {
        if (core.VerificationOnly || core.State is "Running" or "Cancelled") { return core; }
        string Read(bool complete)
        {
            var records = WindowsRefresh.ReadJournalOperation(root, new Guid(Key(core.Operation, complete).AsSpan(0, 16)), complete ? BatchAction : ScopeAction);
            if (records is not [{ State: "Completed" or "Partial" }]) { throw new IOException("InvalidRefreshBatchRecord"); }
            return records[0].Evidence;
        }
        RefreshAction[]? expected;
        try { expected = JsonSerializer.Deserialize<RefreshAction[]>(Read(false)); }
        catch (FileNotFoundException) { return core; } // older or Windows-only run
        RefreshEffect[]? saved;
        try { saved = JsonSerializer.Deserialize<RefreshEffect[]>(Read(true)); }
        catch (FileNotFoundException) { return core with { State = "Unverified" }; }
        if (expected is not { Length: > 0 and <= 17 } || expected.Distinct().Count() != expected.Length ||
            saved is null || saved.Length != expected.Length || saved.Where((r, i) => r is null || !Enum.IsDefined(r.Action) || r.Action != expected[i] || !r.ValidHold || !r.ValidRetention ||
            r.State is not ("Completed" or "Partial" or "Skipped" or "Failed" or "RecoveryRequired" or "Blocked" or "Cancelled" or "Unverified" or "NotNeeded") ||
            r.KeptOnly && (!r.IsFileGroup || r.State != "Partial" || r.Restart || r.ExitCode is not null ||
                r.Held == 0 && r.TempCounts is not ({ ScanSkipped: > 0 } or { Protected: > 0 } or { Denied: > 0 })) ||
            r.TempCounts is { } counts && (!counts.Valid || r.Action is not (RefreshAction.Account or RefreshAction.SystemTemp)) ||
            r.Deleted is < 0 or > 1000000000 || r.Bytes is < 0 or > (1L << 58) || r.Held is < 0 or > 1000000000 || r.Reason != "").Any())
        { throw new IOException("InvalidRefreshBatch"); }
        return Combine(core, saved);
    }
    // Timing hints only. Never use a previous duration to authorize work or mark it complete.
    internal static TimeSpan? PreviousDuration(string root, RefreshResult? result)
    {
        if (result is not { State: "Completed", VerificationOnly: false, RepairAttempted: false,
            Maintenance.Attempted: false, RestartRequired: false, BatchJournalFailed: false }) { return null; }
        try
        {
            var core = result.Followthrough?.CoreOperation ?? result.Operation;
            var records = WindowsRefresh.ReadJournalOperation(root, core, WindowsRefresh.Action);
            var last = result.Batch is not null
                ? WindowsRefresh.ReadJournalOperation(root, new Guid(Key(result.Operation, true).AsSpan(0, 16)), BatchAction)
                : result.Operation == core ? records : WindowsRefresh.ReadJournalOperation(root, result.Operation, WindowsRefresh.Action);
            if (records.Count < 2 || last.Count == 0 || last[^1].State != "Completed") { return null; }
            var age = DateTimeOffset.UtcNow - last[^1].At;
            var duration = last[^1].At - records[0].At;
            return age.TotalDays is >= 0 and <= 30 && duration.TotalSeconds is >= 15 and <= 5400 ? duration : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
            System.Security.SecurityException or CryptographicException or JsonException or InvalidDataException)
        { return null; }
    }

    private static RefreshResult Combine(RefreshResult core, IReadOnlyList<RefreshEffect> results)
    {
        var restart = core.RestartRequired || results.Any(r => r.Restart);
        return core with { Batch = new(results), RestartRequired = restart, RecoverySuggested = !restart && core.RecoverySuggested,
            State = restart ? "RestartRequired" : core.State != "Completed" || results.All(r => r.State is "Completed" or "NotNeeded") ? core.State : "Partial" };
    }

    internal static bool Include(MaintenanceFile file, bool all, DateTimeOffset now) =>
        file.CanSelect && (file.Group is CleanupSources.RecentLinks or CleanupSources.Thumbnails or CleanupSources.DirectX or CleanupSources.CrashDumps or CleanupSources.Reports ||
            SafeCleaner.TempSource(file.Group) && (all || !file.TempFolder &&
                SafeCleaner.Eligibility("Temp tài khoản", file.Name, file.LastWriteUtc, now).StartsWith("Có thể", StringComparison.Ordinal)));

    // Availability is a preflight only. The helper still validates each fixed binary,
    // module and path before use. Never fall back to another executable.
    internal static RefreshEffect? MissingPrerequisite(RefreshAction action, WindowsRepairTask task, Func<string, bool> exists)
    {
        var file = WindowsRepair.Command(task).File;
        if (!exists(Path.Combine(Environment.SystemDirectory, file)))
        {
            return new(action, "Blocked", Reason: WindowsRefreshViewModel.Text(
                $"Không truy cập được {Path.GetFileName(file)}", $"Cannot access {Path.GetFileName(file)}"));
        }
        if (task is WindowsRepairTask.CleanDelivery or WindowsRepairTask.RecoverUpdate && !exists(WindowsCleanupTasks.ModulePath))
        {
            return new(action, "Blocked", Reason: WindowsRefreshViewModel.Text(
                "Không truy cập được mô-đun Delivery Optimization", "Delivery Optimization module unavailable"));
        }
        if (task == WindowsRepairTask.ScheduleCheck && !exists(Path.Combine(Environment.SystemDirectory, "chkntfs.exe")))
        {
            return new(action, "Blocked", Reason: WindowsRefreshViewModel.Text("Không truy cập được chkntfs.exe", "Cannot access chkntfs.exe"));
        }
        return null;
    }

    // A running component worker has no ownership of the user's Recycle Bin,
    // old app reports or caches. Keep the stricter guard for live installer Temp.
    internal static bool UserOnly(RefreshAction action, bool allTemp) =>
        action is RefreshAction.Thumbnails or RefreshAction.DirectX or RefreshAction.Recent or
            RefreshAction.Reports or RefreshAction.Dumps or RefreshAction.Bin or RefreshAction.OtherBins ||
        action == RefreshAction.Account && !allTemp;

    internal static bool NeedsIdle(RefreshAction action, WindowsServicingState state) =>
        !state.ComponentWorkerOnly || action != RefreshAction.Account;

    // One shared grace period per batch, only for work that has not started.
    // A timeout never clears a guard or replays a command.
    internal sealed class Readiness(Func<WindowsServicingState> read, Func<TimeSpan, CancellationToken, Task> delay)
    {
        private int _remaining = 30;
        internal async Task<RefreshEffect?> CheckAsync(RefreshAction action, IProgress<RefreshProgress> progress, CancellationToken token)
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var status = WindowsServicingState.Observe(read);
                if (!status.Unreadable && !status.RestartRequired && (!status.ActiveTask || !NeedsIdle(action, status))) { return null; }
                if (status.Unreadable || status.RestartRequired || _remaining <= 0)
                { return new(action, "Blocked", Restart: status.RestartRequired) { Hold = status.HoldCode }; }
                progress.Report(new(3, "Running", WindowsRefreshViewModel.Text(
                    $"Chờ {status.HoldCode} · {RefreshEffect.Label(action)} · tối đa {_remaining} giây",
                    $"Waiting for {status.HoldCode} · {RefreshEffect.Label(action)} · up to {_remaining}s")) { LocalPhase = true });
                _remaining -= 2;
                await delay(TimeSpan.FromSeconds(2), token);
            }
        }
    }

    internal static async Task<RefreshResult> FinishAsync(RefreshResult core, RefreshOptions options,
        Func<RefreshAction, Task<RefreshEffect>> execute, IProgress<RefreshProgress> progress, CancellationToken token, string? journalRoot = null, Func<WindowsServicingState>? servicing = null)
    {
        // A rejected hand-off, an interrupted repair and a user cancellation never grant a fallback run.
        var checksEnded = core.State is "Failed" or "Partial" && WindowsRefreshPlan.EndedChecks(core);
        var deferred = core.State is "RestartRequired" or "Partial" && WindowsRefreshPlan.Deferred(core);
        var canRunSelected = core.ExtrasOnly && core.State == "Partial" && options is { ExtrasOnly: true, RetryActions: not null } ||
            checksEnded || core.State is "Unverified" or "Partial" && WindowsRefreshPlan.CanRunExtras(core) ||
            core.Maintenance?.State is "NotNeeded" or "Verified" &&
            (core.State == "Completed" || core.State == "Partial" && core.Followthrough?.WindowsState == "Completed");
        var independentOnly = deferred || !canRunSelected && !core.RepairAttempted && core.Maintenance is { Attempted: false } &&
            (core is { State: "Partial", Maintenance.State: "Blocked" } ||
             core is { State: "Failed", Maintenance.State: "Skipped" } && core.Steps.Any(s =>
                s is { State: "Failed", Task: WindowsRepairTask.VerifyFiles or WindowsRepairTask.ScanHealth } && s.Detail.Contains(" Exit=", StringComparison.Ordinal)) ||
             core is { State: "Unverified", Maintenance.State: "Skipped" } && core.Steps.Any(s =>
                s is { State: "Unverified", Task: WindowsRepairTask.VerifyFiles or WindowsRepairTask.ScanHealth } && s.Detail.EndsWith(" Exit=0.", StringComparison.Ordinal)));
        if (core.VerificationOnly || core.RestartRequired && !deferred || core.RecoverySuggested && !checksEnded || core.BatchJournalFailed || core.Operation == Guid.Empty ||
            core.Followthrough?.Reason is "Cancelled" or "Disconnected" || !canRunSelected && !independentOnly) { return core; }

        var results = new List<RefreshEffect>();
        var stopped = false;
        var networkFailed = false;
        var actions = options.Actions().ToArray();
        if (actions.Length == 0) { return core; }
        var initial = servicing is not null && !token.IsCancellationRequested ? WindowsServicingState.Observe(servicing) : null;
        // A positive component-worker observation after a blocked preflight permits
        // only scoped user tasks. Unknown state and incomplete repairs stay restricted.
        var userPhase = independentOnly && initial?.ComponentWorkerOnly == true && !core.RestartRequired &&
            !core.RepairAttempted && core.Maintenance is { State: "Blocked", Attempted: false };
        if (initial is { ActiveTask: true } status && (!independentOnly || userPhase))
        {
            // Stable partition, keeping scan/schedule, update/delivery and Winsock/IP in order.
            actions = actions.OrderBy(a => UserOnly(a, options.AllTemp) || !NeedsIdle(a, status) ? 0 : 1).ToArray();
        }
        if (journalRoot is not null) { Record(journalRoot, core.Operation, actions, null); }
        foreach (var action in actions)
        {
            if (stopped || token.IsCancellationRequested || independentOnly && !(action == RefreshAction.Account && !options.AllTemp ||
                action is RefreshAction.Thumbnails or RefreshAction.DirectX or RefreshAction.Recent ||
                userPhase && (action == RefreshAction.Account || UserOnly(action, options.AllTemp))))
            {
                var reason = token.IsCancellationRequested || results.Any(r => r.State == "Cancelled")
                    ? WindowsRefreshViewModel.Text("Đã yêu cầu dừng", "Stop requested")
                    : stopped ? WindowsRefreshViewModel.Text("Bước trước yêu cầu dừng an toàn", "Previous step required a safe stop")
                    : core.RestartRequired ? WindowsRefreshViewModel.Text("Chờ khởi động lại Windows", "Waiting for Windows restart")
                    : WindowsRefreshViewModel.Text("Windows đang bận hoặc bước kiểm tra trước bị lỗi", "Windows is busy or a previous check failed");
                results.Add(new(action, "Skipped", Reason: reason));
                continue;
            }
            if (networkFailed && action == RefreshAction.Ip) { results.Add(new(action, "Skipped", Reason: WindowsRefreshViewModel.Text("Winsock chưa thành công", "Winsock did not succeed"))); continue; }
            if (action == RefreshAction.Schedule && results.LastOrDefault() is not
                { Action: RefreshAction.OnlineScan, ExitCode: 0 or 1 or 2 or 3, State: "Completed" or "Partial" })
            { results.Add(new(action, "Skipped", Reason: WindowsRefreshViewModel.Text("Chưa có kết quả quét ổ phù hợp", "No qualifying scan result"))); continue; }
            if (action == RefreshAction.Delivery && results.Any(r => r.Action == RefreshAction.UpdateRepair && r.State == "Partial"))
            { results.Add(new(action, "NotNeeded", Reason: "Delivery Optimization · Windows Update")); continue; }
            progress.Report(new(3, "Running", $"{results.Count + 1}/{actions.Length} · {RefreshEffect.Label(action)}") { LocalPhase = true });
            try
            {
                token.ThrowIfCancellationRequested();
                var result = await execute(action);
                if (result.Action != action) { throw new IOException("BatchActionMismatch"); }
                results.Add(result);
                networkFailed = action == RefreshAction.Winsock && (result.ExitCode != 0 || result.State is not ("Partial" or "Completed"));
                stopped = result.State is "Cancelled" or "RecoveryRequired";
                if (result.Restart || stopped) { userPhase = false; }
                if (result.Restart && !(action == RefreshAction.Winsock && result.ExitCode == 0)) { independentOnly = true; }
            }
            catch (OperationCanceledException) { results.Add(new(action, "Cancelled")); stopped = true; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                System.Security.SecurityException or System.ComponentModel.Win32Exception or InvalidOperationException or
                System.Security.Cryptography.CryptographicException or TimeoutException or InvalidDataException or
                NotSupportedException or JsonException or System.Runtime.InteropServices.COMException)
            {
                var native = error as System.ComponentModel.Win32Exception;
                var cancelled = native?.NativeErrorCode == 1223;
                var code = native is null ? $"HRESULT 0x{error.HResult:X8}" : $"Win32 {native.NativeErrorCode}";
                results.Add(new(action, cancelled ? "Cancelled" : "Unverified", Reason: error.GetType().Name + " · " + code));
                networkFailed |= action == RefreshAction.Winsock;
                stopped = cancelled || error is CryptographicException or System.Security.SecurityException ||
                    error.Message.Contains("Journal", StringComparison.OrdinalIgnoreCase) || error.Message == "BatchActionMismatch";
                // An uncertain change must not authorize another system write. Continue only local work.
                if (action is RefreshAction.Winsock or RefreshAction.Policy or RefreshAction.UpdateRepair or RefreshAction.Schedule or RefreshAction.OnlineScan or RefreshAction.Delivery)
                { independentOnly = true; userPhase = false; }
            }
        }
        var final = Combine(core, results);
        if (journalRoot is not null)
        {
            try { Record(journalRoot, core.Operation, actions, final.Batch); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
            { return final with { State = "Unverified", BatchJournalFailed = true }; }
        }
        return final;
    }
}

// Session-only context. No endpoints, service command lines, raw log lines or account names.
internal static class RefreshChecks
{
    private static bool Unavailable(Exception e) => e is IOException or UnauthorizedAccessException or
        System.Security.SecurityException or InvalidOperationException or ArgumentException or
        System.ComponentModel.Win32Exception or EventLogException or NotSupportedException;
    // A stalled COM or event-log provider must neither gate maintenance nor accumulate workers.
    private static int _reading;
    internal static async Task<string> ObserveAsync(Func<string> read, CancellationToken stop, TimeSpan? budget = null)
    {
        var unavailable = WindowsRefreshViewModel.Text("Bỏ qua thông tin phụ chưa đọc được.", "Optional information unavailable.");
        if (stop.IsCancellationRequested || Interlocked.Exchange(ref _reading, 1) != 0) { return unavailable; }
        var pending = Task.Run(() =>
        {
            try { return read(); }
            catch (Exception e) when (e is not OutOfMemoryException) { return unavailable; }
            finally { Volatile.Write(ref _reading, 0); }
        });
        try { return await pending.WaitAsync(budget ?? TimeSpan.FromSeconds(3), stop); }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException) { return unavailable; }
    }

    internal static string Snapshot()
    {
        var rows = new List<string>();
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            var free = drive.AvailableFreeSpace;
            rows.Add(WindowsRefreshViewModel.Text("Ổ Windows còn trống ", "Windows volume free ") + MaintenanceInspection.Size(free) +
                (free < 5L * 1024 * 1024 * 1024 ? WindowsRefreshViewModel.Text(" · ít dung lượng, nên dọn trước khi tải gói sửa", " · low space, consider cleanup before downloading repair files") : ""));
        }
        catch (Exception e) when (Unavailable(e)) { rows.Add("Windows · ?"); }
        try
        {
            var active = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up &&
                n.NetworkInterfaceType != NetworkInterfaceType.Loopback).Select(n => n.GetIPProperties()).ToArray();
            rows.Add(WindowsRefreshViewModel.Text("Mạng cục bộ", "Local adapters") +
                $" · {active.Length} · Gateway {active.Count(p => p.GatewayAddresses.Count != 0)} · DNS {active.Count(p => p.DnsAddresses.Count != 0)}");
        }
        catch (Exception e) when (Unavailable(e)) { rows.Add("DNS · ?"); }
        rows.Add(RefreshEvidence.Connection());
        foreach (var name in new[] { "wuauserv", "BITS", "CryptSvc", "msiserver", "TrustedInstaller", "Winmgmt", "AppXSvc", "ClipSVC", "InstallService", "DoSvc" })
        {
            try
            {
                var item = ServiceCatalog.ReadExact(name);
                var state = item.State switch { 4 => WindowsRefreshViewModel.Text("Đang chạy", "Running"),
                    1 => WindowsRefreshViewModel.Text("Đã dừng", "Stopped"), _ => WindowsRefreshViewModel.Text("Đang chuyển trạng thái", "Transition") };
                rows.Add(name + " · " + state + (item.Start == 4 ? WindowsRefreshViewModel.Text(" · bị tắt, kiểm tra chính sách nếu gặp lỗi", " · disabled, review policy if affected") :
                    item.Start == 3 ? WindowsRefreshViewModel.Text(" · theo yêu cầu", " · on demand") : ""));
            }
            catch (Exception e) when (Unavailable(e)) { rows.Add(name + " · ?"); }
        }
        try
        {
            using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and (EventID=19 or EventID=20 or EventID=31 or EventID=41) and TimeCreated[timediff(@SystemTime) <= 604800000]]]")
                { ReverseDirection = true });
            using var entry = reader.ReadEvent(TimeSpan.FromMilliseconds(500));
            rows.Add("Windows Update · " + (entry?.Id switch
            {
                31 => WindowsRefreshViewModel.Text("Lỗi tải (31) · xem Phạm vi", "Download failure (31) · see Scope"),
                20 => WindowsRefreshViewModel.Text("Cài đặt lỗi (20) · xem Chẩn đoán", "Installation failure (20) · see Diagnostics"),
                19 => WindowsRefreshViewModel.Text("Ghi nhận cài đặt thành công (19)", "Installation success (19)"),
                41 => "Event 41",
                _ => WindowsRefreshViewModel.Text("Không thấy sự kiện phù hợp trong 7 ngày", "No matching event seen in 7 days")
            }) + (entry?.TimeCreated is { } at ? $" · {at:g}" : ""));
        }
        catch (Exception e) when (Unavailable(e)) { rows.Add("Windows Update · ?"); }
        return string.Join("\n", rows);
    }

    private static string LogPath(string name) => Path.Combine(Path.GetDirectoryName(Environment.SystemDirectory)!, "Logs", name, name + ".log");
    internal static Dictionary<string, long> BeginLogs()
    {
        var offsets = new Dictionary<string, long>();
        foreach (var name in new[] { "CBS", "DISM" })
        {
            try
            {
                var path = LogPath(name);
                MaintenanceInspection.RequirePlainPath(path);
                offsets[name] = new FileInfo(path).Length;
            }
            catch (Exception e) when (Unavailable(e)) { }
        }
        return offsets;
    }
    internal static string LogEvidence(string text)
    {
        var lines = text.Split('\n');
        var failed = lines.Count(line => line.Contains("[SR] Cannot repair", StringComparison.OrdinalIgnoreCase));
        var repaired = lines.Count(line => line.Contains("[SR] Repairing", StringComparison.OrdinalIgnoreCase));
        return $"[SR] Cannot repair × {failed} · Repairing × {repaired} · " + RefreshEvidence.Codes(text);
    }
    internal static string ReadLogs(Dictionary<string, long> offsets)
    {
        var evidence = new List<string>();
        foreach (var name in new[] { "CBS", "DISM" })
        {
            try
            {
                if (!offsets.TryGetValue(name, out var offset)) { continue; }
                var path = LogPath(name);
                MaintenanceInspection.RequirePlainPath(path);
                using var log = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var length = log.Length;
                if (length <= offset) { continue; }
                var tail = new byte[(int)Math.Min(length - offset, 131072)];
                log.Position = length - tail.Length;
                log.ReadExactly(tail);
                evidence.Add(name + " · " + LogEvidence(System.Text.Encoding.UTF8.GetString(tail)));
            }
            catch (Exception e) when (Unavailable(e) || e is TimeoutException) { }
        }
        return evidence.Count == 0 ? WindowsRefreshViewModel.Text("Chưa đọc được dòng mới từ CBS/DISM.", "No fresh CBS/DISM lines read.") :
            WindowsRefreshViewModel.Text("Cuối nhật ký trong lượt này · có thể gồm tác vụ khác", "Log tails during this run · may include other jobs") + "\n" + string.Join("\n", evidence);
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
        if (!RefreshJournalAvailable) { throw new IOException("MaintenanceJournalUnavailable"); }
        // Do not leave a pre-refresh preview usable after a separate maintenance pass.
        _cleanupGeneration++; _cleanupConsumed = true; _cleanupCoverage.Reset();
        if (_cleanupGroups is not null) { foreach (var group in _cleanupGroups) { group.Reset(); } }
        Recycle = null; CleanupNotify();
        var pacing = LiveActive?.Invoke() == true;
        _storageReading = StorageReading?.Invoke();
        return RunWindowsRefreshCoreAsync(progress, async (updates, stop) =>
        {
            stop.ThrowIfCancellationRequested();
            updates.Report(new(0, "Running", "Windows Update · SSD/HDD · DNS"));
            var before = await RefreshChecks.ObserveAsync(RefreshChecks.Snapshot, stop);
            stop.ThrowIfCancellationRequested();
            var logs = RefreshChecks.BeginLogs();
            stop.ThrowIfCancellationRequested();
            var elevatedUi = WindowsRepair.ElevatedUi();
            RefreshResult core;
            if (options is { ExtrasOnly: true, RetryActions: not null })
            {
                if (!elevatedUi && !AdministrationSession.Ready &&
                    (plan.Network || options.Actions().Any(a => a is RefreshAction.SystemTemp or RefreshAction.UpdateRepair or
                        RefreshAction.Delivery or RefreshAction.OnlineScan or RefreshAction.Volume or RefreshAction.Schedule or
                        RefreshAction.Winsock or RefreshAction.Ip or RefreshAction.Policy)))
                {
                    await AdministrationSession.ConnectAsync();
                    if (!AdministrationSession.Ready) { throw new IOException("AdminSessionClosed"); }
                }
                core = await WindowsRefresh.RetryExtrasAsync(plan, updates, stop);
            }
            else { core = await WindowsRefresh.RunPlannedAsync(plan, updates, stop); }
            var ready = new RefreshBatch.Readiness(WindowsCleanupTasks.ReadServicingState, Task.Delay);
            var result = await RefreshBatch.FinishAsync(core, options, Run, updates, stop, MaintenanceJournal.DefaultRoot,
                WindowsCleanupTasks.ReadServicingState);
            if (!stop.IsCancellationRequested)
            {
                updates.Report(new(3, "Running", WindowsRefreshViewModel.Text("Đối chiếu trước và sau", "Comparing before and after")) { LocalPhase = true });
                _refreshEvidence = WindowsRefreshViewModel.Text("Trước", "Before") + "\n" + before + "\n\n" +
                    WindowsRefreshViewModel.Text("Sau", "After") + "\n" + await RefreshChecks.ObserveAsync(() =>
                        RefreshChecks.Snapshot() + "\n" + RefreshChecks.ReadLogs(logs) + "\n" + RefreshEvidence.Events(), stop) + "\n\n";
            }
            return result;

            async Task<RefreshEffect> Run(RefreshAction action)
            {
                stop.ThrowIfCancellationRequested();
                if (elevatedUi && RequiresUserProfile(action))
                { return new(action, "Blocked", Reason: WindowsRefreshViewModel.Text("Mở Nexalyt bình thường để dọn dữ liệu tài khoản", "Open Nexalyt normally for account cleanup")); }
                if (!RefreshBatch.UserOnly(action, options.AllTemp) && await ready.CheckAsync(action, updates, stop) is { } hold)
                { return hold; }
                stop.ThrowIfCancellationRequested();
                if (action == RefreshAction.SystemTemp) { return await WindowsRefresh.RunSystemTempAsync(options.AllTemp, updates, stop); }
                if (action is RefreshAction.Account or RefreshAction.Reports or RefreshAction.Dumps or
                    RefreshAction.Thumbnails or RefreshAction.DirectX or RefreshAction.Recent)
                { return await RefreshFilesAsync(action, options.AllTemp, pacing, updates, stop); }
                if (action == RefreshAction.OtherBins)
                {
                    if (owner == 0) { return new(action, "Blocked"); }
                    var system = Path.GetPathRoot(Environment.SystemDirectory);
                    var evidence = new List<string>();
                    var state = "Completed";
                    foreach (var drive in DriveInfo.GetDrives().Where(d => !string.Equals(d.Name, system, StringComparison.OrdinalIgnoreCase) && d.DriveType == DriveType.Fixed))
                    {
                        stop.ThrowIfCancellationRequested();
                        try
                        {
                            var bin = RecycleBinAccess.Query(drive.Name);
                            if (bin.Items == 0) { continue; }
                            var item = await RecycleBinAccess.EmptyAsync(bin, owner, stop);
                            evidence.Add(item.Evidence);
                            if (item.State is "Cancelled" or "RecoveryRequired") { return new(action, item.State, Reason: string.Join("\n", evidence)); }
                            if (item.State != "Completed") { state = "Partial"; }
                        }
                        catch (IOException) { state = "Partial"; evidence.Add(drive.Name + " · ?"); }
                    }
                    return new(action, state, Reason: string.Join("\n", evidence));
                }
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
                    RefreshAction.OnlineScan => WindowsRepairTask.OnlineScan,
                    RefreshAction.Schedule => WindowsRepairTask.ScheduleCheck,
                    RefreshAction.UpdateRepair => WindowsRepairTask.RecoverUpdate,
                    RefreshAction.Volume => WindowsRepairTask.CheckSystemVolume,
                    RefreshAction.Policy => WindowsRepairTask.ApplyPolicies,
                    RefreshAction.Winsock => WindowsRepairTask.ResetWinsock,
                    RefreshAction.Ip => WindowsRepairTask.ResetIp,
                    _ => throw new IOException("UnexpectedRefreshAction")
                };
                if (RefreshBatch.MissingPrerequisite(action, task, File.Exists) is { } missing) { return missing; }
                var result = await WindowsRepair.RunAsync(task, new Progress<string>(_ => { }), stop);
                return new(action, result.State, ExitCode: result.ExitCode, Restart: result.Restart, Reason: result.Summary);
            }
        }, LoadHistoryAsync, token);
    }

    internal static bool RequiresUserProfile(RefreshAction action) => action is RefreshAction.Account or RefreshAction.Recent or
        RefreshAction.Thumbnails or RefreshAction.DirectX or RefreshAction.Dumps or RefreshAction.Reports or RefreshAction.Bin or RefreshAction.OtherBins;

    private static string? OptionalSource(RefreshAction action) => action switch
    {
        RefreshAction.Recent => CleanupSources.RecentLinks,
        RefreshAction.Thumbnails => CleanupSources.Thumbnails,
        RefreshAction.DirectX => CleanupSources.DirectX,
        RefreshAction.Reports => CleanupSources.Reports,
        RefreshAction.Dumps => CleanupSources.CrashDumps,
        RefreshAction.Account or RefreshAction.SystemTemp => null,
        _ => throw new IOException("UnexpectedFileSource")
    };
    internal static bool OptionalRootPresent(string root)
    {
        // RequirePlainPath tolerates missing components but still checks each
        // ancestor for redirects. Access errors must not look like an empty scan.
        var present = false;
        MaintenanceInspection.RequirePlainPath(root, sourcePresent: () => present = true);
        return present;
    }

    internal static async Task<RefreshEffect> RefreshFilesAsync(RefreshAction action, bool all, bool pace,
        IProgress<RefreshProgress> progress, CancellationToken token, bool administrative = false)
    {
        if (administrative && action != RefreshAction.SystemTemp) { throw new IOException("SystemTempScopeRequired"); }
        var source = OptionalSource(action);
        var row = new CleanupGroup(action == RefreshAction.SystemTemp ? CleanupKind.SystemTemp : CleanupKind.UserTemp,
            RefreshEffect.Label(action), "", "", () => false);
        if (source is not null)
        {
            var root = SafeCleaner.Root(source);
            if (!OptionalRootPresent(root)) { return new(action, "NotNeeded"); }
            row.ScanCursors.Add(new(source, root, true));
        }
        else { InitializeCleanupCursors(row); }
        return await ProcessRefreshFilesAsync(action, row, all, pace, progress, SafeCleaner.Root, MaintenanceJournal.DefaultRoot, token, administrative);
    }

    internal static async Task<RefreshEffect> ProcessRefreshFilesAsync(RefreshAction action, CleanupGroup row, bool all, bool pace,
        IProgress<RefreshProgress> progress, Func<string, string> resolve, string ledger, CancellationToken token, bool administrative = false)
    {
        if (administrative && (action != RefreshAction.SystemTemp || row.Kind != CleanupKind.SystemTemp || ledger != MaintenanceJournal.DefaultRoot))
        { throw new IOException("SystemTempScopeRequired"); }
        var source = OptionalSource(action);
        long locked = 0, denied = 0, nonEmpty = 0;
        long? remaining = null;
        void Retained(Exception error)
        {
            if (CleanerFileAccess.IsSharingConflict(error)) { locked++; }
            else if (CleanerFileAccess.IsAccessDenied(error) || error is System.Security.SecurityException) { denied++; }
        }
        long deleted = 0, bytes = 0, held = 0, recent = 0, other = 0, scanSkipped = 0;
        var elapsed = Stopwatch.StartNew();
        var pulse = Stopwatch.StartNew();
        RefreshEffect End(string state, string reason = "") => new(action, state, deleted, bytes, held, Reason: reason)
        {
            CacheLocked = source is null ? 0 : locked,
            CacheDenied = source is null ? 0 : denied + row.ScanCursors.Sum(c => c.AccessDenied),
            TempCounts = source is null ? new(all, recent, other, scanSkipped)
            {
                Locked = locked, Denied = denied + row.ScanCursors.Sum(c => c.AccessDenied),
                NonEmpty = nonEmpty, Protected = Math.Max(0, held - denied - locked - nonEmpty) + row.ScanCursors.Sum(c => c.ProtectedFiles + c.Coverage.Linked),
                ObservedBytes = row.ScanCursors.Any(c => c.Coverage.ObservedFiles > 0) || scanSkipped == 0 && row.ScanCursors.Count > 0 && !row.HasMore
                    ? row.ScanCursors.Sum(c => c.Coverage.ObservedBytes) : null,
                RemainingBytes = remaining
            } : null
        };
        try
        {
            using var log = new SafeCleaner.TempLog(ledger);
            do
            {
                token.ThrowIfCancellationRequested();
                if (administrative && WindowsCleanupTasks.ServicingPending()) { return End("Blocked"); }
                var page = ReadCleanupPart(row, pace, token);
                var now = DateTimeOffset.UtcNow;
                if (source is null) { scanSkipped += page.Footprint.Skipped; }
                else { held += page.Footprint.Skipped; }
                if (page.Files.Any(f => source is not null ? f.Group != source : action == RefreshAction.SystemTemp ? f.Group != SafeCleaner.WindowsTempGroup : f.Group is not (SafeCleaner.ManualTempGroup or CleanupSources.ConfiguredTemp)))
                { return End("Blocked"); }
                // Finish child files first. Preview each batch immediately before its single-use execution.
                // Recheck emptiness after file batches commit. Mixing a child and its parent in
                // one preview otherwise retains the parent even after its last file has gone.
                bool InScope(MaintenanceFile file)
                {
                    if (RefreshBatch.Include(file, all, now)) { return true; }
                    if (source is null && !all)
                    {
                        if (file.LastWriteUtc > now.AddDays(-7)) { recent++; }
                        else { other++; }
                    }
                    return false;
                }
                foreach (var batch in page.Files.Where(InScope).Chunk(SafeCleaner.MaximumSelected)
                    .Concat(page.TempFolders.Where(file => RefreshBatch.Include(file, all, now))
                        .GroupBy(f => f.Name.Count(c => c == '\\')).OrderByDescending(g => g.Key)
                        .SelectMany(g => g.Chunk(SafeCleaner.MaximumSelected))))
                {
                    token.ThrowIfCancellationRequested();
                    if (elapsed.Elapsed > TimeSpan.FromMinutes(10)) { return End("Partial", WindowsRefreshViewModel.Text("Hết thời gian dọn", "Cleanup time limit")); }
                    if (pulse.ElapsedMilliseconds >= 400)
                    {
                        progress.Report(new(3, "Running", $"{row.Name} · {deleted:N0} · {MaintenanceInspection.Size(bytes)}") { LocalPhase = true });
                        pulse.Restart();
                    }
                    var started = Stopwatch.GetTimestamp();
                    var plan = SafeCleaner.PreviewCore(batch, false, resolve, manualTemp: true, administrative: administrative, retained: Retained);
                    if (plan.Targets.Count == 0) { held += plan.Skipped.Count; }
                    else
                    {
                        token.ThrowIfCancellationRequested();
                        if (administrative && WindowsCleanupTasks.ServicingPending()) { return End(deleted == 0 ? "Blocked" : "Partial"); }
                        var result = SafeCleaner.ExecuteCore(plan, ledger, resolve, token, administrative: administrative, tempLog: source is not null ? null : log, retained: Retained, nonEmpty: () => nonEmpty++);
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
            log.Dispose();
            if (source is null && !row.HasMore && row.ScanCursors.Count > 0 && elapsed.Elapsed < TimeSpan.FromMinutes(10))
            {
                // Measure again, never infer free space from deleted file lengths.
                long total = 0;
                var recheck = Stopwatch.StartNew();
                foreach (var original in row.ScanCursors)
                {
                    using var cursor = original.Reopen();
                    while (cursor.HasMore && recheck.Elapsed < TimeSpan.FromSeconds(15))
                    {
                        token.ThrowIfCancellationRequested();
                        var part = cursor.ReadNext(token, () => recheck.Elapsed >= TimeSpan.FromSeconds(15));
                        total = checked(total + part.Footprint.Bytes);
                        if (pace && cursor.HasMore) { await Task.Delay(40, token); }
                    }
                    if (cursor.HasMore || cursor.Coverage.ObservedFiles == 0 && cursor.Coverage.Inaccessible > 0)
                    { total = -1; break; }
                }
                if (total >= 0) { remaining = total; }
            }
            if (row.HasMore || row.SourceIssues.Count != 0 || row.ScanCursors.Any(c =>
                c.Coverage.Interrupted || c.Coverage.Inaccessible > c.AccessDenied || c.Coverage.Offline > 0 ||
                c.Coverage.PathLimited > 0 || c.Coverage.DepthLimited > 0 || c.Coverage.Unsupported > 0))
            { return End("Partial", WindowsRefreshViewModel.Text("Có vị trí chưa đọc hết", "Incomplete scan")); }
            if (held > 0 || scanSkipped > 0 || row.ScanCursors.Any(c => c.AccessDenied > 0 || c.Coverage.Linked > 0 || source is null && all && c.ProtectedFiles > 0))
            { return End("Partial") with { KeptOnly = true }; }
            return End(deleted == 0 && source is null ? "NotNeeded" : "Completed");
        }
        catch (OperationCanceledException) { return End("Cancelled"); }
        catch (Exception error) when (error is IOException or System.Security.SecurityException or UnauthorizedAccessException or ArgumentException)
        { return End("Unverified", error.GetType().Name); }
        finally { row.Reset(); }
    }
}

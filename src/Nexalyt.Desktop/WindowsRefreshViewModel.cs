using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Nexalyt.Desktop;

// Presentation state only. The fixed repair coordinator owns effects and authority.
internal sealed class WindowsRefreshViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly Func<string?> _blockReason;
    private readonly Func<IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>> _run;
    private readonly Func<IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? _verify;
    private readonly Func<string>? _contextDetails;
    private readonly Func<RepairSourceChoice, IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? _sourceRun;
    private readonly Func<RefreshPlan, IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? _plannedRun;
    private RefreshPlan _plan = new();
    private RefreshOptions _options = new();
    private Func<RefreshPlan, RefreshOptions, IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? _bundle;
    private string? _scopeDirectory;
    private Func<string, bool>? _confirmScope;
    private bool _scopeError;
    private bool _confirming;
    private RefreshRetry? _retry;
    internal bool CanRetry => !IsBusy && !_restored && _retry is not null && !VerifyAfterRestart && !RecoverySuggested;
    private bool RetryPassed => _result is { State: "Partial", ExtrasOnly: true, BatchJournalFailed: false, RestartRequired: false } &&
        (_result.Batch?.Results.Count > 0 || _result.Followthrough?.Tools.Count > 0) &&
        (_result.Batch?.Results.All(r => r.Passed || r.KeptOnly) ?? true) &&
        (_result.Followthrough?.Tools.All(t => t.State is "Read" or "Completed") ?? true);
    private sealed record SavedScope(int Schema, RefreshPlan Plan, RefreshOptions Options);
    private static readonly JsonSerializerOptions ScopeJson = new()
    {
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };
    internal void ConfigureBundle(Func<RefreshPlan, RefreshOptions, IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>> runner,
        string? scopeDirectory = null, Func<string, bool>? confirmScope = null)
    {
        _bundle = runner;
        _scopeDirectory = scopeDirectory;
        _confirmScope = confirmScope;
        _plan = new(Network: true);
        _options = new();
        SyncScope(save: false);
        PlanChanged(save: false);
    }

    // Preferences contain only selections. No tool output, receipts or authorization.
    private void SyncScope(bool save)
    {
        if (_scopeDirectory is not { } directory) { return; }
        try
        {
            var path = Path.Combine(directory, "refresh-scope-v1.json");
            LiveChartPreferences.RejectRedirectedPath(path);
            _scopeError = false;
            if (!save)
            {
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (input.Length is <= 0 or > 4096) { throw new InvalidDataException(); }
                var saved = JsonSerializer.Deserialize<SavedScope>(input, ScopeJson);
                if (saved is not { Schema: 1, Plan: { } plan, Options: { } options } ||
                    options.AllTemp && !options.Temp || options.Volume && options.OnlineScan ||
                    options.Schedule && !options.OnlineScan) { throw new InvalidDataException(); }
                (_plan, _options) = (plan, options);
                return;
            }
            Directory.CreateDirectory(directory);
            var pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            var owned = false;
            try
            {
                using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    owned = true;
                    JsonSerializer.Serialize(output, new SavedScope(1, _plan, _options), ScopeJson);
                }
                LiveChartPreferences.RejectRedirectedPath(path);
                File.Move(pending, path, true);
                owned = false;
            }
            finally
            {
                if (owned) { LiveChartPreferences.RejectRedirectedPath(pending); File.Delete(pending); }
            }
        }
        catch (Exception e) when (!save && e is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or System.Security.SecurityException)
        { _scopeError = true; }
    }

    private bool ConfirmScope()
    {
        if (_scopeDirectory is null) { return true; }
        var plan = _plan;
        var options = _options;
        var generation = Generation;
        var choices = options.Actions().Where(a => a is not (RefreshAction.Account or RefreshAction.SystemTemp or RefreshAction.Volume))
            .Select(RefreshEffect.Label).ToList();
        if (options.UpdateRepair) { choices.Add(Text("Lỗi tải hoặc cài đặt · có thể khởi chạy dịch vụ và quét qua mạng", "Download or install errors · may start services and rescan online")); }
        if (options.AllTemp) { choices.Insert(0, Text("Toàn bộ Temp tài khoản và Windows, kể cả tệp mới", "All account and Windows Temp, including new files")); }
        if (plan.Store) { choices.Add(Text("Đặt lại cache Store · Windows có thể yêu cầu xác nhận quyền", "Reset Store cache · Windows may request permission")); }
        if (choices.Count == 0) { return true; }
        var warning = Text("Xác nhận các mục tùy chọn cho lượt này", "Confirm optional actions for this run") +
            "\n\n• " + string.Join("\n• ", choices) + "\n\n" +
            Text("Có thể xóa vĩnh viễn dữ liệu hoặc thay đổi hệ thống. Đóng ứng dụng khác trước khi chạy.",
                "May permanently remove data or change the system. Close other apps before running.");
        if (options.Ip || options.Winsock)
        {
            warning += Text("\nCó thể mất cấu hình IP, ngắt VPN hoặc cần khởi động lại.", "\nIP settings may be lost, VPN disconnected or a restart required.");
        }
        _confirming = true;
        try
        {
            return _confirmScope?.Invoke(warning) == true && generation == Generation && CanChoosePlan &&
                plan == _plan && options == _options;
        }
        finally { _confirming = false; }
    }
    public bool HasBundle => _bundle is not null;
    private string? _local;
    // A presentation row only. The authenticated integrity protocol still has four steps.
    private readonly WindowsRefreshStep _extra = new(4);
    private bool _showExtra;
    internal IEnumerable<WindowsRefreshStep> DisplaySteps => _showExtra ? Steps.Append(_extra) : Steps;
    internal WindowsRefreshStep? ActiveStep => DisplaySteps.LastOrDefault(row => row.IsRunning);
    internal bool Repairing => IsBusy && ActiveStep?.Task is WindowsRepairTask.RestoreHealth or WindowsRepairTask.RepairFiles;
    internal bool StopPending => _stop?.IsCancellationRequested == true;
    internal bool VerifiedFinish => !IsBusy && !_timedOut && _blocked is null && _failure is null &&
        (_result is { State: "Completed", RestartRequired: false, BatchJournalFailed: false, Repository: null or { ExitCode: 0 } } || RetryPassed) &&
        (!_showExtra || _extra.State == "Completed");
    public string RestartLabel => Local("Khởi động lại…", "Restart…");
    public bool CanOfferRestart => !IsBusy && !_restored && !_timedOut && !Stopped && _failure is null && _blocked is null &&
        _result is { State: "Completed" or "Partial" or "RestartRequired" or "Failed", BatchJournalFailed: false } result &&
        result.Operation != Guid.Empty && result.Followthrough?.Reason != "Disconnected" &&
        result.Batch?.Results.Any(r => r.State == "RecoveryRequired") != true;
    internal bool HasOutcome => _result is not null || _blocked is not null || _failure is not null;

    private void PrepareExtras(bool enabled)
    {
        _showExtra = enabled;
        _extra.Update("Waiting", "", null);
    }
    private bool Stopped => _result?.State == "Cancelled" || _result?.Followthrough?.Reason == "Cancelled" ||
        _result?.Batch?.Results.Any(r => r.State == "Cancelled") == true;

    private string IndependentOutcome
    {
        get
        {
            var done = (_result?.Batch?.Results.Count(r => r.Passed || r.KeptOnly) ?? 0) +
                (_result?.Followthrough?.Tools.Count(t => t.State is "Completed" or "Read") ?? 0);
            return done > 0 ? Text($"Đã xong {done} mục khác · ", $"{done} other tasks finished · ") : "";
        }
    }
    private string PartialHeadline()
    {
        if (_result is not { Maintenance.State: "Verified" or "NotNeeded", BatchJournalFailed: false } result ||
            result.Steps.Count(s => s.Step is 1 or 2 && s.State == "Completed") != 2 ||
            result.Followthrough is { WindowsState: not "Completed" })
        { return Text("Hoàn tất một phần", "Partially completed"); }
        var effects = result.Batch?.Results ?? [];
        var tools = result.Followthrough?.Tools ?? [];
        if (effects.Any(r => r.State is "Failed" or "RecoveryRequired") || tools.Any(t => t.State == "Failed"))
        { return Text("Windows đạt · công cụ lỗi", "Windows passed · tool failed"); }
        // WSReset exiting successfully does not prove Store downloads work. A retained
        // Temp item must stay visible even when the Store also needs a user check.
        if (result.Followthrough is { WindowsState: "Completed", Reason: "" } &&
            result.Steps.Any(s => s.Step == 3 && s.State == "Completed") &&
            tools.Any(t => t is { Task: WindowsRepairTask.ResetStoreCache, State: "NeedsCheck", ExitCode: 0 }) &&
            tools.All(t => t.State is "Read" or "Completed" || t is { Task: WindowsRepairTask.ResetStoreCache, State: "NeedsCheck", ExitCode: 0 }) &&
            effects.All(r => r.Passed || r.KeptOnly))
        { return Text("DISM và SFC đạt · thử lại Store", "DISM and SFC passed · check Store"); }
        if (effects.Any(r => r.KeptOnly || r.State == "Skipped") && effects.All(r => r.Passed || r.KeptOnly || r.State == "Skipped") &&
            tools.All(t => t.State is "Read" or "Completed"))
        { return Text("Hoàn tất, có mục bỏ qua", "Finished with skips"); }
        return Text("Windows đạt · cần xem thêm", "Windows passed · review extras");
    }

    private string ExtraIssues()
    {
        var issues = new List<string>();
        foreach (var t in _result?.Followthrough?.Tools ?? [])
        {
            if (t.State is "Read" or "Completed") { continue; }
            var name = t.Task switch { WindowsRepairTask.FlushDns => "DNS", WindowsRepairTask.ResetStoreCache => "Store", _ => "GPResult" };
            issues.Add(name + " " + (t.State switch
            {
                "Failed" => Text("lỗi", "failed"),
                "Skipped" => Text("bỏ qua", "skipped"),
                "NeedsCheck" => Text("đã chạy WSReset", "ran WSReset"),
                _ => Text("chưa xác minh", "unverified")
            }));
        }
        var results = _result?.Batch?.Results ?? [];
        foreach (var r in results.Where(r => !r.Passed && !r.KeptOnly).OrderByDescending(r => r.State is "Failed" or "RecoveryRequired"))
        {
            issues.Add(RefreshEffect.Label(r.Action) + " " + (r.State switch
            {
                "Failed" => Text("lỗi", "failed"),
                "Blocked" => Text("chưa chạy", "blocked"),
                "Skipped" => Text("bỏ qua", "skipped"),
                "Cancelled" => Text("đã dừng", "stopped"),
                _ => Text("cần xem", "review")
            }));
        }
        if (issues.Count == 1 && results.FirstOrDefault(r => r.Hold is not null) is { } held)
        { return RefreshEffect.Label(held.Action) + " · " + held.HoldText; }
        if (issues.Count == 1 && results.FirstOrDefault(r => r.State == "Blocked") is { Reason.Length: > 0 and <= 65 } blocked)
        { return blocked.Reason; }
        if (results.Any(r => r.KeptOnly))
        {
            var kept = results.Where(r => r.KeptOnly).ToArray();
            var denied = kept.Sum(r => r.TempCounts?.Denied ?? r.CacheDenied);
            var locked = kept.Sum(r => r.TempCounts?.Locked ?? r.CacheLocked);
            if (denied > 0)
            {
                var name = kept.Length == 1 ? RefreshEffect.Label(kept[0].Action) + " · " : "";
                issues.Add(name + Text($"Windows từ chối truy cập {denied:N0} mục/nhánh", $"Windows denied access to {denied:N0} entries/branches"));
            }
            if (locked > 0) { issues.Add(Text($"Đang dùng · giữ {locked:N0} mục", $"In use · kept {locked:N0} items")); }
            if (denied == 0 && locked == 0) { issues.Add(Text("Có mục được bảo vệ hoặc bị bỏ qua", "Protected or skipped items")); }
        }
        return string.Join(" · ", issues.Take(2)) + (issues.Count > 2 ? $" (+{issues.Count - 2})" : "");
    }
    private void CompleteExtras()
    {
        var batch = _result?.Batch;
        var follow = _result?.Followthrough;
        if (batch is null && follow is null)
        {
            if (_showExtra) { _extra.Update(_extra.IsRunning ? "Unverified" : "Skipped", "", null); }
            return;
        }
        _showExtra = true;
        var verified = _result?.BatchJournalFailed == false &&
            (batch is null || batch.Results.All(r => r.State is "Completed" or "NotNeeded")) &&
            (follow is null || follow.Tools.All(r => r.State is "Completed" or "Read"));
        var state = Stopped ? "Cancelled" : verified ? "Completed" : "Partial";
        var issues = ExtraIssues();
        _extra.Update(state, issues.Length > 0 ? "Extras: " + issues : batch is not null ? "BatchFinished" : "ToolsFinished", null);
    }
    public double? ToolPercent { get; private set; }
    public string ProgressLabel => ToolPercent is double value ? $"{value:0.#}%" : "";
    public string ActiveTool => _local ?? ActiveStep?.Task switch
    {
        WindowsRepairTask.ScanHealth => "DISM /ScanHealth",
        WindowsRepairTask.RestoreHealth => "DISM /RestoreHealth",
        WindowsRepairTask.VerifyFiles => "SFC /verifyonly",
        WindowsRepairTask.RepairFiles => "SFC /scannow",
        WindowsRepairTask.AnalyzeComponents => "DISM /AnalyzeComponentStore",
        WindowsRepairTask.CleanComponents => "DISM /StartComponentCleanup",
        WindowsRepairTask.FlushDns => "ipconfig /flushdns",
        WindowsRepairTask.ResetStoreCache => "WSReset",
        WindowsRepairTask.UserPolicyReport => "GPResult",
        _ => ""
    };
    public bool Temp { get => _options.Temp; set { if (!CanChoosePlan) { return; } _options = _options with { Temp = value, AllTemp = value && AllTemp }; PlanChanged(); } }
    public bool AllTemp { get => _options.AllTemp; set { if (!CanChoosePlan) { return; } _options = _options with { AllTemp = value, Temp = value || Temp }; PlanChanged(); } }
    public bool Recent { get => _options.Recent; set { if (!CanChoosePlan) { return; } _options = _options with { Recent = value }; PlanChanged(); } }
    public bool Bin { get => _options.Bin; set { if (!CanChoosePlan) { return; } _options = _options with { Bin = value }; PlanChanged(); } }
    public bool Delivery { get => _options.Delivery; set { if (!CanChoosePlan) { return; } _options = _options with { Delivery = value }; PlanChanged(); } }
    public bool Volume { get => _options.Volume; set { if (!CanChoosePlan) { return; } _options = _options with { Volume = value, OnlineScan = !value && OnlineScan, Schedule = !value && Schedule }; PlanChanged(); } }
    public bool Thumbnails { get => _options.Thumbnails; set { if (!CanChoosePlan) { return; } _options = _options with { Thumbnails = value }; PlanChanged(); } }
    public bool DirectX { get => _options.DirectX; set { if (!CanChoosePlan) { return; } _options = _options with { DirectX = value }; PlanChanged(); } }
    public bool Reports { get => _options.Reports; set { if (!CanChoosePlan) { return; } _options = _options with { Reports = value }; PlanChanged(); } }
    public bool Dumps { get => _options.Dumps; set { if (!CanChoosePlan) { return; } _options = _options with { Dumps = value }; PlanChanged(); } }
    public bool OtherBins { get => _options.OtherBins; set { if (!CanChoosePlan) { return; } _options = _options with { OtherBins = value }; PlanChanged(); } }
    public bool UpdateRepair { get => _options.UpdateRepair; set { if (!CanChoosePlan) { return; } _options = _options with { UpdateRepair = value }; PlanChanged(); } }
    public bool OnlineScan { get => _options.OnlineScan; set { if (!CanChoosePlan) { return; } _options = _options with { OnlineScan = value, Schedule = value && Schedule, Volume = !value && Volume }; PlanChanged(); } }
    public bool Schedule { get => _options.Schedule; set { if (!CanChoosePlan) { return; } _options = _options with { Schedule = value, OnlineScan = value || OnlineScan, Volume = !value && Volume }; PlanChanged(); } }
    public bool GroupPolicy { get => _options.GroupPolicy; set { if (!CanChoosePlan) { return; } _options = _options with { GroupPolicy = value }; PlanChanged(); } }
    public bool Winsock { get => _options.Winsock; set { if (!CanChoosePlan) { return; } _options = _options with { Winsock = value }; PlanChanged(); } }
    public bool Ip { get => _options.Ip; set { if (!CanChoosePlan) { return; } _options = _options with { Ip = value }; PlanChanged(); } }
    public bool Network { get => _plan.Network; set { if (!CanChoosePlan) { return; } _plan = _plan with { Network = value }; PlanChanged(); } }
    public bool Store { get => _plan.Store; set { if (!CanChoosePlan) { return; } _plan = _plan with { Store = value }; PlanChanged(); } }
    public bool Policies { get => _plan.Policies; set { if (!CanChoosePlan) { return; } _plan = _plan with { Policies = value }; PlanChanged(); } }
    // Only a run blocked before any servicing can retry the full plan.
    private bool BlockedBeforeStart => _result is { RestartRequired: true, RepairAttempted: false, VerificationOnly: false,
        Maintenance: { Attempted: false, State: "Skipped" }, Steps: [{ State: "RestartRequired" }, { State: "Skipped" }, { State: "Skipped" }, { State: "Skipped" }] };
    internal static bool NewBoot(DateTimeOffset? saved, DateTimeOffset now, long uptimeMs) =>
        saved is { } at && at > DateTimeOffset.UnixEpoch && now > at && uptimeMs >= 0 &&
        (now - at).TotalMilliseconds > uptimeMs + 60000;
    private bool BootObserved => _result is { RestartRequired: true } &&
        NewBoot(_result.RecordedAt, DateTimeOffset.UtcNow, Environment.TickCount64);
    private bool VerifyAfterRestart => _result?.RestartRequired == true && !BlockedBeforeStart;
    public bool ShowTempShortcut => HasBundle && CanChoosePlan;
    public string TempShortcutLabel => Local("Dọn toàn bộ Temp, kể cả tệp mới", "All Temp, including recent files");
    public string TempShortcutWarning => Local("Xóa vĩnh viễn Temp tài khoản và Windows đủ điều kiện. Hãy đóng ứng dụng khác trước.",
        "Permanently delete eligible Temp files of all types and empty subfolders. Close other apps first.");
    public bool CanChoosePlan => !IsBusy && !VerifyAfterRestart && !RecoverySuggested;
    public string PlanLabel => HasBundle ? Local("Phạm vi", "Scope") + $" · {1 + _plan.Tasks.Length + _options.Actions().Count()}" : _plan.Mask == 0 ? Local("Phạm vi · Windows", "Scope · Windows") : Local("Phạm vi · Windows + ", "Scope · Windows + ") + _plan.Tasks.Length.ToString(System.Globalization.CultureInfo.CurrentCulture);
    private void PlanChanged(bool save = true)
    {
        if (save) { _retry = null; }
        if (save) { SyncScope(save: true); }
        if (!IsBusy && _result is null)
        {
            PrepareExtras(HasBundle && (_plan.Mask != 0 || _options.Actions().Any()));
            Changed(nameof(Activity));
        }
        foreach (var property in new[] { nameof(ShowTempShortcut), nameof(HasBundle), nameof(Thumbnails), nameof(DirectX), nameof(Reports), nameof(Dumps), nameof(OtherBins), nameof(UpdateRepair), nameof(OnlineScan), nameof(Schedule), nameof(Scope), nameof(ButtonLabel), nameof(Temp), nameof(AllTemp), nameof(Recent), nameof(Bin), nameof(Delivery), nameof(Volume), nameof(GroupPolicy), nameof(Winsock), nameof(Ip) }) { Changed(property); }
        Changed(nameof(Network)); Changed(nameof(Store)); Changed(nameof(Policies)); Changed(nameof(PlanLabel)); Changed(nameof(Caption)); }
    private readonly Stopwatch _elapsed = new();
    private readonly RefreshForecast _forecast = new();
    private RefreshResult? _previous;
    private TimeSpan? _duration;
    public string Estimate => !IsBusy || StopPending || _elapsed.Elapsed - _lastSignal >= TimeSpan.FromMinutes(2) ? "" : _forecast.Label(_elapsed.Elapsed, DateTimeOffset.Now, _compact);

    private CancellationTokenSource? _stop;
    private RefreshResult? _result;
    private string? _blocked, _failure;
    private bool _restored;
    private bool _verificationMode;
    private bool _hasContext;
    private string _language = UiText.Instance.Language;
    private bool _compact;
    internal bool Compact { set { if (_compact == value) { return; } _compact = value; Changed(nameof(Scope)); Changed(nameof(Caption)); Changed(nameof(Estimate)); Changed(nameof(StopLabel)); } }
    private readonly List<RefreshProgress> _latest = [];
    internal WindowsRefreshViewModel(Func<string?> blockReason, Func<IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>> run,
        Func<IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? verificationRunner = null, Func<string>? contextDetails = null,
        Func<RepairSourceChoice, IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? sourceRunner = null,
        Func<RefreshPlan, IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? plannedRunner = null)
    {
        _blockReason = blockReason; _run = run; _verify = verificationRunner; _contextDetails = contextDetails;
        _sourceRun = sourceRunner;
        _plannedRun = plannedRunner;
        Steps = new(Enumerable.Range(0, 4).Select(index => new WindowsRefreshStep(index)));
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<WindowsRefreshStep> Steps { get; }
    internal Task? ActiveTask { get; private set; }
    internal long Generation { get; private set; }
    public bool IsBusy { get; private set; }
    public bool CanRun => !IsBusy;
    internal bool CanChooseSource => !IsBusy && _sourceRun is not null && _result is { RestartRequired: false, State: "Failed" or "Partial" } && (_result.Batch is null || _result.Maintenance?.State == "Skipped");
    internal bool CanFollowup => !IsBusy && _result?.State == "Completed";
    internal bool RecoverySuggested => !IsBusy && _result is { RecoverySuggested: true, RestartRequired: false };
    internal Guid? Operation => _result?.Operation;
    public bool HasDetails => _latest.Count > 0 || _failure is not null || _blocked is not null;
    public string Title => Local("Làm mới Windows", "Refresh Windows");
    public string Scope => VerifyAfterRestart || IsBusy && _verificationMode ?
        Local("Kiểm tra lại Windows và trạng thái bảo trì.", "Recheck Windows and maintenance status.") :
        HasBundle && !RecoverySuggested ? (IsBusy ? Local("Đang bảo trì Windows", "Windows maintenance") :
            _options.Actions().Count() + _plan.Tasks.Length > 5 ?
                Local($"Windows và {_options.Actions().Count() + _plan.Tasks.Length} mục · xem Phạm vi", $"Windows and {_options.Actions().Count() + _plan.Tasks.Length} tasks · see Scope") :
            Local("DISM + SFC", "DISM + SFC") + (Network ? " · DNS" : "") +
            (Temp ? AllTemp ? Local(" · Xóa toàn bộ Temp", " · Delete all Temp") : Local(" · Xóa Temp cũ", " · Delete old Temp") : "") +
            (Store ? " · Store" : "") + (Policies ? " · GPResult" : "") + (Recent ? " · Recent" : "") +
            (Bin ? Local(" · Thùng rác", " · Recycle Bin") : "") + (Delivery ? " · Delivery" : "") +
            (Thumbnails ? Local(" · Ảnh nhỏ", " · Thumbnail cache") : "") +
            (DirectX ? Local(" · Cache DirectX", " · DirectX cache") : "") +
            (Reports ? Local(" · Báo cáo lỗi", " · Error reports") : "") +
            (Dumps ? Local(" · Bản kết xuất lỗi", " · Crash dumps") : "") +
            (OtherBins ? Local(" · Thùng rác ổ khác", " · Other Recycle Bins") : "") +
            (UpdateRepair ? Local(" · Phục hồi Windows Update", " · Windows Update recovery") : "") +
            (OnlineScan ? Local(" · CHKDSK /scan", " · CHKDSK /scan") : "") +
            (Schedule ? Local(" · Kiểm tra khi khởi động", " · Boot-time disk check") : "") +
            (Volume ? " · CHKDSK" : "") + (GroupPolicy ? " · GPUpdate" : "") + (Winsock ? " · Winsock" : "") + (Ip ? " · TCP/IP" : "")) :
        _compact ? Local("Sửa Windows, dọn thành phần thay thế.", "Repair Windows. Clean replaced components.") : Local("Kiểm tra, tự sửa Windows và dọn thành phần thay thế khi đủ điều kiện. Giữ ứng dụng và tệp cá nhân.", "Check and repair Windows, then clean replaced components when eligible. Keep your apps and personal files.");
    public string Activity => IsBusy && ActiveStep is { } current
        ? $"{Local("Bước", "Step")} {current.Index + 1}/{Steps.Count + (_showExtra ? 1 : 0)}"
        : IsBusy ? Local("Tiến trình", "Progress") : HasOutcome ? Local("Kết quả", "Results") : Local("Các bước", "Steps");
    public string DetailsLabel => Local("Chi tiết", "Details");
    public string CloseLabel => Local("Quay lại", "Back");
    public string ButtonLabel => IsBusy ? Text("Đang thực hiện…", "Working…") :
        BlockedBeforeStart && BootObserved ? Text("Chạy làm mới", "Run refresh") :
        BlockedBeforeStart ? Text("Chạy lại sau khi khởi động", "Retry after restart") :
        VerifyAfterRestart ? Text("Kiểm tra sau khởi động lại", "Check after restart") :
        RecoverySuggested ? Text("Xem phục hồi sâu", "Review deep recovery") : HasBundle ? Text("Chạy làm mới", "Run refresh") : Text("Kiểm tra và bảo trì", "Check and maintain");
    public string Elapsed => _elapsed.Elapsed.TotalSeconds > 0 ? _elapsed.Elapsed.ToString(_elapsed.Elapsed.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss", System.Globalization.CultureInfo.InvariantCulture) : "—";
    public string Symbol => IsBusy ? "···" : VerifiedFinish ? "✓" : _result is not null || _failure is not null || _blocked is not null ? "!" : "↻";
    private string? FailureHint => _failure switch
    {
        null => null,
        var value when value.Contains("WindowsRefreshRequiresStandardUI", StringComparison.Ordinal) =>
            Text("Mở Nexalyt bằng lối tắt thường. App sẽ xin quyền quản trị khi chạy.", "Open Nexalyt normally. It requests elevation when needed."),
        var value when value.Contains("AdminSessionClosed", StringComparison.Ordinal) =>
            Text("Phiên quản trị đã đóng. Bấm Chạy làm mới để kết nối lại.", "Administrator session closed. Run refresh to reconnect."),
        var value when value.Contains("WindowsRefreshConnectionTimeout", StringComparison.Ordinal) =>
            Text("Quá hạn kết nối quản trị. Chưa gửi lệnh. Kiểm tra hộp thoại Windows rồi thử lại.", "Administrator connection timed out before submission. Check the Windows prompt and retry."),
        var value when value.Contains("Journal", StringComparison.OrdinalIgnoreCase) =>
            Text("Không xác minh được nhật ký. Xem Lịch sử trước khi chạy lại.", "Journal unavailable. Review history before retrying."),
        var value when value.Contains("Program Files", StringComparison.Ordinal) =>
            Text("Mở bản Nexalyt đã cài trong Program Files để chạy bảo trì.", "Open the installed Nexalyt in Program Files for maintenance."),
        _ => Text("Mở Chi tiết để xem nguyên nhân. Không tự chạy lại.", "Open Details for the failure reason. No automatic retry.")
    };

    public string Headline => _blocked is not null ? UiText.Translate(_blocked) : (_failure is not null ? Text("Chưa xác minh được kết quả", "Result could not be verified") :
        IsBusy ? _stop?.IsCancellationRequested == true ? CurrentHeadline() : _local is not null ? Text("Đang xử lý", "Working") : CurrentHeadline() : BootObserved ? Text("Đã khởi động lại · cần kiểm tra", "Restart detected · check again") :
        BlockedBeforeStart ? Text("Windows đang chờ khởi động lại", "Windows restart pending") : _result is { RestartRequired: true } ? Text("Cần khởi động lại để xác minh", "Restart needed to verify") :
        Stopped ? Text("Đã dừng lượt này", "This run was stopped") :
        _result is { ExtrasOnly: true } ? RetryPassed ? Text("Đã xong các mục thử lại", "Retried tasks completed") :
            Text("Đã thử lại · xem chi tiết", "Retry finished · review details") :
        _result?.Repository?.Inconsistent == true ? Text("Cần kiểm tra kho WMI", "Review the WMI repository") :
        _result is { State: "Completed", Repository.ExitCode: not 0 } ? Text("DISM và SFC đạt · xem WMI", "DISM and SFC passed · review WMI") :
        _result is { UnparsedCheck: not null } ? Text("Cần xem kết quả Windows", "Review Windows results") :
        _result is { Maintenance.Detail: "Servicing status unavailable." } ? Text("Chưa đọc được trạng thái bảo trì", "Servicing status unavailable") :
        _result is { Maintenance.State: "Blocked" } ? Text("Windows đang bận", "Windows is busy") :
        _result is { Maintenance: not null, State: "Completed" } ? Text("Hoàn tất bảo trì Windows", "Windows maintenance completed") : _result?.State switch
        {
            "Completed" => _result.VerificationOnly ? Text("Kiểm tra lại đã đạt", "Verification passed") : _result.RepairAttempted ? Text("Đã sửa và xác minh", "Repaired and verified") : Text("Chưa phát hiện lỗi hệ thống", "No system corruption detected"),
            "Cancelled" => Text("Đã dừng lượt này", "This run was stopped"),
            "Partial" => Stopped ? Text("Đã dừng lượt này", "This run was stopped") : PartialHeadline(),
            "Failed" => Text("Chưa hoàn tất sửa chữa", "Repair did not complete"),
            "Pending" => Text("Lượt trước chưa có kết quả cuối", "Previous run has no final result"),
            "Running" => Text("Lượt trước chưa có kết quả cuối", "Previous run has no final result"),
            "Unverified" => Text("Chưa xác minh được kết quả", "Result could not be verified"),
            _ => Text("Sẵn sàng kiểm tra", "Ready to check")
        });
    public string Caption => IsBusy && _stop?.IsCancellationRequested == true ? Text("Sẽ dừng trước bước tiếp theo.", "Stopping before the next step.") :
        IsBusy && _elapsed.Elapsed - _lastSignal >= TimeSpan.FromMinutes(2) ? Text("Chưa có tiến độ mới. Có thể dừng sau bước đang chạy.", "No recent progress. You can stop after this step.") :
        !IsBusy && _timedOut ? Text("Đã hết 90 phút. Xem kết quả từng bước.", "90-minute limit reached. Review each step.") :
        IsBusy && ActiveTool.Length > 0 ? ActiveTool : IsBusy ? Text("Tiến trình được cập nhật ở mục Hoạt động.", "Follow the current step in Activity.") :
        FailureHint is { } hint ? hint :
        _result is { Repository.ExitCode: not 0 } ? _result.Repository.Summary :
        _result is { ExtrasOnly: true, RestartRequired: false } ? Text("Chỉ thử lại mục đã chọn. Xem Chi tiết.", "Selected retry only. See Details.") :
        BootObserved ? Text("Bấm để kiểm tra trạng thái Windows hiện tại.", "Check the current Windows state.") :
        BlockedBeforeStart ? IndependentOutcome + Text("Khởi động lại để chạy DISM và SFC.", "Restart to run DISM and SFC.") :
        _result is { RestartRequired: true } ? Text("Lưu công việc rồi khởi động lại. Lượt sau chỉ kiểm tra Windows, không chạy lại mạng/Store.", "Save work and restart. The next run only verifies Windows; it does not repeat network/Store tools.") :
        _result?.BatchJournalFailed == true ? Text("Chưa xác minh được nhật ký dọn dẹp. Xem Chi tiết.", "Cleanup journal unverified. See Details.") :
        !IsBusy && _scopeError ? Text("Không thể đọc hoặc lưu Phạm vi. Kiểm tra các ô trước khi chạy.", "Scope could not be loaded or saved. Check selections before running.") :
        _result?.UnparsedCheck is { } check && !_restored ? UnknownCheckHint(check) :
        _result is { Maintenance.Detail: "Servicing status unavailable." } && !_restored ? IndependentOutcome + Text("Kiểm tra quyền truy cập rồi thử lại.", "Check access and retry.") :
        _result is { Maintenance.State: "Blocked" } && !_restored ? IndependentOutcome + Text("Chạy lại khi Windows cài đặt xong. Xem Chi tiết.", "Retry when Windows finishes installing. See Details.") :
        _result is null && !IsBusy && HasBundle && CanChoosePlan && AllTemp ? TempShortcutWarning :
        !_restored && !Stopped && ActionHint() is { } next ? next :
        _result?.Batch is { } batch && !_restored ? (batch.Results.Any(r => r.IsFileGroup) ? batch.FilesSummary : batch.Summary) + Text(" · Xem Chi tiết", " · See Details") :
        HasBundle && !RecoverySuggested && !_restored && _result is null ? Text("Bấm để sửa và dọn theo phạm vi trên. Không hoàn tác.", "Run repair and cleanup for this scope. No undo.") :
        _result?.Followthrough is { } follow && !_restored ? FollowthroughSummary(follow) :
        _result?.Maintenance is { } maintenance && !_restored ? MaintenanceSummary(maintenance) :
        RecoverySuggested ? Text("Sửa thông thường chưa hoàn tất. Xem phương án phục hồi của Windows.", "Standard repair is incomplete. Review the Windows recovery option.") :
        !_restored && _result?.State == "Completed" && _hasContext ? Text("Nếu vẫn chậm, xem bối cảnh trong Chi tiết.", "If the PC is still slow, review the context in Details.") :
        _compact && _restored ? Text("Xem kết quả và chi tiết lượt trước.", "Review the previous result and details.") : _restored ? _result?.State is "Running" or "Pending" or "Unverified" ?
            Text("Lượt trước chưa xác minh. Xem chi tiết trước khi chạy lại.", "The previous run is unverified. Review its details before running again.") :
            Text("Kết quả lượt trước đã lưu. Bấm để kiểm tra mới.", "Saved result from the previous run. Press to check again.") :
        _plan.Mask != 0 ? Text("Cho phép bảo trì Windows và các mục đã chọn. Xem Phạm vi trước khi chạy. Không có hoàn tác.", "Allow Windows maintenance and selected tools. Review Scope before running. No undo.") :
        _compact ? Text("Có thể tải tệp, bỏ thành phần cũ. Không hoàn tác.", "May download files and remove old components. No undo.") : Text("Bấm để cho phép sửa và dọn thành phần cũ đủ điều kiện. Có thể tải tệp từ Windows; Nexalyt không có hoàn tác.", "Press to allow repair and eligible old-component cleanup. Windows may download files; Nexalyt has no undo.");
    private string? ActionHint()
    {
        if (_result is not { } result) { return null; }
        var step = result.Steps.FirstOrDefault(s => s.State is "Failed" or "Unverified" && s.Task is not null ||
            s is { Step: 3, State: "Partial", Task: not null } && s.Detail.Contains(" Exit=", StringComparison.Ordinal));
        if (step is not null)
        {
            var name = step.Task is WindowsRepairTask.VerifyFiles or WindowsRepairTask.RepairFiles ? "SFC" : "DISM";
            var message = Steps[step.Step].Description;
            var exit = step.Detail.LastIndexOf(" Exit=", StringComparison.Ordinal);
            var code = exit >= 0 ? step.Detail[exit..] :
                step.Detail.StartsWith("HRESULT ", StringComparison.Ordinal) || step.Detail.StartsWith("Win32 ", StringComparison.Ordinal)
                    ? " · " + step.Detail : "";
            return IndependentOutcome + name + " · " + message + code;
        }
        var tool = result.Followthrough?.Tools.FirstOrDefault(t => t.State is "Failed" or "Unverified");
        if (tool is not null)
        {
            var name = tool.Task switch { WindowsRepairTask.FlushDns => "DNS", WindowsRepairTask.ResetStoreCache => "Store", _ => "GPResult" };
            var code = FailureCode(tool);
            return name + (code.Length > 0 ? code : tool.ExitCode is int exit ? $" · Exit={exit}" : Text(" · Thiếu mã kết thúc", " · No exit code")) +
                Text(" · Xem Chi tiết", " · See Details");
        }
        var failed = result.Batch?.Results.FirstOrDefault(r => r.State is "Failed" or "Unverified" or "RecoveryRequired");
        if (failed is not null)
        {
            return RefreshEffect.Label(failed.Action) + (failed.ExitCode is int exit ? $" · Exit={exit}" : "") +
                Text(" · Xem Chi tiết trước khi thử lại", " · See Details before retrying");
        }
        return null;
    }

    private static string UnknownCheckHint(WindowsRepairTask check)
    {
        var name = check switch
        {
            WindowsRepairTask.VerifyFiles => "SFC",
            WindowsRepairTask.ScanHealth => "DISM /ScanHealth",
            _ => "DISM /AnalyzeComponentStore"
        };
        return Text($"{name} trả mã 0, chưa đọc được kết luận. Xem Chi tiết.", $"{name} exited with code 0. Review its output in Details.");
    }

    private static string FollowthroughSummary(RefreshFollowthrough value) => value.Tools.Any(tool => tool.State == "NeedsCheck") ?
        Text("Đã chạy công cụ Store. Mở Store để kiểm tra.", "Store tool finished. Open Store to check.") :
        value.Tools.All(tool => tool.State is "Completed" or "Read") ? Text("Các bước đã chọn đã kết thúc. DNS cần thử lại website; chính sách chưa được đánh giá là đúng hay lỗi.", "Selected steps finished. Retest the website for DNS; policies have not been judged healthy or faulty.") :
        Text("Có mục đã bỏ qua hoặc chưa xác minh. Xem Chi tiết; không tự chạy lại.", "Some items were skipped or remain unverified. See Details; no automatic retry.");
    private static string MaintenanceSummary(RefreshMaintenance value) => value.State switch
    {
        "Verified" => Text("Đã dọn thành phần và kiểm tra lại Windows.", "Components cleaned; Windows rechecked."),
        "NotNeeded" => Text("Windows đạt kiểm tra. Không cần dọn thành phần.", "Windows checks passed. No component cleanup needed."),
        "Blocked" => Text("Windows đang bận. Xem các mục đã xử lý riêng.", "Windows is busy. See individual tasks."),
        "Skipped" => Text("Chưa đủ điều kiện chạy phần bảo trì. Xem Chi tiết.", "Maintenance requirements were not met. See Details."),
        _ => Text("Bảo trì chưa được xác minh đầy đủ. Xem Chi tiết.", "Maintenance is not fully verified. See Details.")
    };
    internal static string Text(string vietnamese, string english) => UiText.Instance.Language == "en" ? english : vietnamese;
    private string Local(string vietnamese, string english) => _language == "en" ? english : vietnamese;
    private TimeSpan _lastSignal;
    private bool _timedOut;
    internal void UpdateElapsed()
    {
        Changed(nameof(Elapsed)); Changed(nameof(Estimate));
        if (IsBusy && _elapsed.Elapsed - _lastSignal >= TimeSpan.FromMinutes(2)) { Changed(nameof(Caption)); Changed(nameof(Headline)); }
    }
    internal void RefreshLanguage()
    {
        _language = UiText.Instance.Language;
        if (!IsBusy && _result is not null) { CompleteExtras(); }
        foreach (var row in DisplaySteps) { row.RefreshLanguage(); }
        Notify();
    }
    public string StopLabel => _compact ? Local("Dừng", "Stop") : Local("Dừng sau bước này", "Stop after this step");
    internal void RequestStop()
    {
        _stop?.Cancel(); Changed(nameof(Estimate));
        Changed(nameof(Headline)); Changed(nameof(Caption));
    }
    internal bool CheckRecoveryAdmission(long generation)
    {
        if (generation != Generation || !RecoverySuggested) { return false; }
        _blocked = _blockReason(); Changed(nameof(Headline));
        return _blocked is null;
    }
    internal bool PrepareRecoveryRetry(long generation)
    {
        if (generation != Generation || !RecoverySuggested) { return false; }
        Generation++; _result = null; _restored = false; _hasContext = false; _verificationMode = false;
        _blocked = _failure = null; _latest.Clear(); _elapsed.Reset();
        PrepareExtras(HasBundle && (_plan.Mask != 0 || _options.Actions().Any()));
        foreach (var step in Steps) { step.Update("Waiting", "", null); }
        Notify(); return true;
    }
    public void Dispose()
    {
        RequestStop();
        if (!IsBusy) { _stop?.Dispose(); _stop = null; }
    }
    internal void AcceptLatest(RefreshResult? result, long? generation = null, TimeSpan? duration = null)
    {
        if (IsBusy || result is null || generation is { } expected && expected != Generation) { return; }
        _previous = result; _duration = duration;
        _result = result; _restored = true; _hasContext = false; _latest.Clear();
        PrepareExtras(false); CompleteExtras();
        foreach (var progress in result.Steps) { Apply(progress.State == "Running" ? progress with { State = "Unverified" } : progress); }
        Notify();
    }
    internal void LatestUnavailable(long? generation = null)
    {
        if (IsBusy || _result is not null || generation is { } expected && expected != Generation) { return; }
        _failure = Text("Nhật ký lượt trước chưa đọc được. Xem Lịch sử trước khi chạy lại.", "Previous history could not be read. Review History before running again."); Notify();
    }
    internal Task RunAsync() => RunSelectedAsync(null);
    internal Task RunSourceAsync(RepairSourceChoice source) { WindowsRepairSource.ValidateChoice(source); return RunSelectedAsync(source); }
    internal async Task RetryAsync()
    {
        if (!CanRetry || _confirming || _retry is not { } retry || _confirmScope is null) { return; }
        var generation = Generation;
        var prompt = Text("Chạy lại các mục sau?", "Retry these tasks?") + "\n\n" + retry.Summary() +
            Text("\n\nChỉ thực hiện phạm vi trên. Có thể xóa vĩnh viễn hoặc thay đổi hệ thống.", "\n\nOnly these tasks run. Changes or deletion can be permanent.");
        if (retry.Options.Actions().Any(a => a is RefreshAction.Winsock or RefreshAction.Ip))
        { prompt += Text("\nCó thể mất IP tĩnh, ngắt VPN hoặc cần khởi động lại.", "\nMay lose static IP, disconnect VPN or require a restart."); }
        _confirming = true;
        try { if (!_confirmScope(prompt)) { return; } }
        finally { _confirming = false; }
        if (CanRetry && ReferenceEquals(_retry, retry) && Generation == generation) { await RunSelectedAsync(null, retry); }
    }
    private async Task RunSelectedAsync(RepairSourceChoice? source, RefreshRetry? retry = null)
    {
        if (_confirming || IsBusy || source is null && RecoverySuggested || source is not null && !CanChooseSource) { return; }
        var verification = source is null && VerifyAfterRestart;
        if (retry is null && source is null && !verification && HasBundle && !ConfirmScope()) { return; }
        Generation++;
        _blocked = _blockReason(); _failure = null;
        if (_blocked is not null) { Notify(); return; }
        if (verification && _verify is null) { _failure = "WindowsRefreshVerificationUnavailable"; Notify(); return; }
        _verificationMode = verification;
        var options = retry?.Options ?? _options;
        var selected = retry?.Plan ?? _plan;
        _retry = null;
        PrepareExtras(HasBundle && !verification && source is null && (selected.Mask != 0 || options.Actions().Any()));
        _result = null; _restored = false; _hasContext = false; _latest.Clear();
        foreach (var step in Steps) { step.Update("Waiting", "", null); }
        bool optionsExpanded = options.AllTemp || source is not null || retry is not null;
        _forecast.Begin(_previous, _duration, selected, options, HasBundle && !verification && source is null && retry is null);
        IsBusy = true; _elapsed.Restart(); _lastSignal = TimeSpan.Zero; _timedOut = false;
        _stop = new();
        // The deadline applies even while minimized. Never kill a running Windows tool.
        _stop.CancelAfter(TimeSpan.FromMinutes(90));
        Notify();
        var generation = Generation;
        try
        {
            // A synchronous UI-context progress object also keeps fake runners deterministic.
            var context = SynchronizationContext.Current;
            var progress = new RefreshDisplayProgress(item =>
            {
                if (context is null || ReferenceEquals(context, SynchronizationContext.Current)) { if (IsBusy && Generation == generation) { Apply(item); } }
                else { context.Post(_ => { if (IsBusy && Generation == generation) { Apply(item); } }, null); }
            });
            if (_scopeDirectory is null && retry is null)
            {
                _options = new();
                _plan = new(Network: HasBundle);
                PlanChanged(save: false);
            }
            var work = source is not null ? _sourceRun!(source, progress, _stop.Token) : verification ? _verify!(progress, _stop.Token) :
                _bundle is not null ? _bundle(selected, options, progress, _stop.Token) :
                _plannedRun is not null ? _plannedRun(selected, progress, _stop.Token) : selected.Mask == 0 ? _run(progress, _stop.Token) :
                throw new InvalidOperationException("RefreshPlanRunnerUnavailable"); ActiveTask = work;
            var result = await work;
            _result = result;
            if (source is null && !verification && HasBundle && !_stop.IsCancellationRequested)
            { _retry = RefreshRetry.Create(result, selected, options); }
            _latest.Clear();
            foreach (var item in result.Steps) { Apply(item); }
            _hasContext = !string.IsNullOrWhiteSpace(ReadContext());
        }
        catch (OperationCanceledException) { _result = new(Guid.Empty, "Cancelled", false, false, _latest.ToArray()); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException or InvalidOperationException or ArgumentException or Win32Exception or TimeoutException)
        { _failure = error.GetType().Name + ": " + error.Message; }
        finally
        {
            _timedOut = _stop.IsCancellationRequested && _elapsed.Elapsed >= TimeSpan.FromMinutes(90);
            _local = null; ToolPercent = null;
            CompleteExtras();
            _elapsed.Stop();
            if (_result is { State: "Completed", RepairAttempted: false } && !_stop.IsCancellationRequested && !optionsExpanded)
            {
                _previous = _result; _duration = _elapsed.Elapsed;
            }
            IsBusy = false; ActiveTask = null; _stop.Dispose(); _stop = null;
            foreach (var row in Steps.Where(row => row.State == "Running")) { row.Update(_result?.State == "Cancelled" ? "Cancelled" : "Unverified", "", row.Task); }
            Notify();
        }
    }
    private void Apply(RefreshProgress progress)
    {
        if (progress.Step is < 0 or > 3) { return; }
        if (progress.State == "Running" && progress.Detail is "WorkerActive" or "WorkerWaiting")
        {
            if (progress.Detail == "WorkerActive") { _lastSignal = _elapsed.Elapsed; }
            Steps[progress.Step].Update(progress.State, progress.Detail, progress.Task, ToolPercent);
            Changed(nameof(Headline)); Changed(nameof(Caption)); Changed(nameof(Activity));
            return;
        }
        _lastSignal = _elapsed.Elapsed;
        _local = progress.LocalPhase ? progress.Detail : null;
        ToolPercent = progress.State == "Running" && progress.ToolPercent is >= 0 and <= 100 ? progress.ToolPercent : null;
        _forecast.Observe(progress, _lastSignal);
        Changed(nameof(Estimate));
        if (progress.LocalPhase && !_showExtra)
        {
            Changed(nameof(ActiveTool)); Changed(nameof(Headline)); Changed(nameof(Caption)); return;
        }
        if (progress.LocalPhase || HasBundle && progress.Task is (WindowsRepairTask.FlushDns or WindowsRepairTask.ResetStoreCache or WindowsRepairTask.UserPolicyReport))
        {
            _showExtra = true;
            _extra.Update(progress.State, progress.LocalPhase ? "Progress: " + progress.Detail : progress.Detail, progress.Task, ToolPercent);
            Changed(nameof(ActiveTool)); Changed(nameof(Activity)); Changed(nameof(Headline)); Changed(nameof(Caption));
            Changed(nameof(ToolPercent)); Changed(nameof(ProgressLabel)); return;
        }
        Steps[progress.Step].Update(progress.State, progress.Detail, progress.Task, ToolPercent);
        _latest.RemoveAll(item => item.Step == progress.Step && item.Task == progress.Task);
        _latest.Add(progress with { Detail = progress.Detail[..Math.Min(progress.Detail.Length, 48000)] });
        Changed(nameof(ToolPercent)); Changed(nameof(ProgressLabel)); Changed(nameof(ActiveTool)); Changed(nameof(Caption));
        Changed(nameof(Activity)); Changed(nameof(Headline)); Changed(nameof(HasDetails));
    }
    private string IntegritySummary
    {
        get
        {
            if (_result?.AffectedGroups is not int affected) { return ""; }
            var repaired = _result.VerifiedRepairs;
            var passed = _result.Steps.Count(step => step.Step is 1 or 2 && step.State == "Completed");
            return Text($"DISM/SFC · Đạt {passed}/2 nhóm · Phát hiện lỗi ở {affected} nhóm · Đã sửa và xác minh {repaired} · Còn cần kiểm tra {2 - passed}",
                $"DISM/SFC · Passed {passed}/2 groups · Affected {affected} · Repaired and verified {repaired} · Outstanding {2 - passed}") + "\n\n";
        }
    }
    internal string Details => (CanRetry ? Text("Thử lại · ", "Retry · ") + _retry!.Summary() + "\n" : "") +
        (_result?.Repository is { } repo ? repo.Summary + "\n" : "") +
        (_result?.ExtrasOnly == true ? Text("Chỉ chạy lại các mục đã chọn. Không quét lại Windows.", "Selected tasks only. Windows checks did not repeat.") + "\n" : "") +
        (_result?.UnparsedCheck is { } check ? UnknownCheckHint(check) + "\n" : "") + IntegritySummary + FollowthroughDetails + (_result?.Batch is { } batch ? batch.Summary + "\n" +
        string.Join("\n", batch.Results.OrderBy(r => r.Passed).Select(r => r.Describe())) + "\n\n" : "") + (_result?.Maintenance is { } maintenance ? MaintenanceSummary(maintenance) + "\n" + maintenance.State + "\n" + maintenance.Detail + "\n\n" : "") + (_result?.State == "Completed" ? Text("Thành phần và tệp Windows đã qua kiểm tra trong phạm vi lượt này. Độ mượt của máy cần đối chiếu thao tác thực tế.",
        "Windows components and protected files passed this run's checks. Responsiveness still needs to be assessed with the actual task.") + "\n\n" : "") + string.Join("\n\n", _latest.Select(item => $"{Steps[item.Step].Title}\n{item.State}\n{item.Detail}")) +
        (_blocked is null ? "" : "\n" + _blocked) + (_failure is null ? "" : "\n" + _failure) + ToolReport + ContextDetails;
    // Show all outcomes before long policy output. Never store it in the journal.
    private string ToolReport => _result?.Followthrough is not { } follow ? "" :
        string.Concat(follow.Tools.Where(t => t.Output.Length != 0).Select(t =>
            "\n\n" + UiText.Translate(WindowsOptionalRepairs.Choices.Single(c => c.Task == t.Task).Name) + "\n" + t.Output +
            (t.Truncated ? "\n" + Text("Báo cáo đã rút gọn: chỉ hiện 8.000 ký tự đầu.", "Report truncated: only the first 8,000 characters are shown.") : "")));
    private string FollowthroughDetails => _result?.Followthrough is not { } follow ? "" :
        (follow.Reason is "Cancelled" or "Disconnected" or "RestartRequired" or "StandardAccount" ? FollowthroughReason(follow.Reason) + "\n" : "") +
        string.Join("\n", follow.Tools.Select(tool =>
            UiText.Translate(WindowsOptionalRepairs.Choices.Single(choice => choice.Task == tool.Task).Name) + " · " + ExtraState(tool.State) +
            (tool is { State: "Unverified", ExitCode: null, FailureHResult: null } ? Text(" · Không có mã kết thúc được xác nhận", " · No confirmed exit code") : "") +
            FailureCode(tool) +
            (tool.ExitCode is { } exit ? " · Exit=" + exit.ToString(System.Globalization.CultureInfo.InvariantCulture) : "") +
            (tool.State == "Skipped" && follow.Reason is "Busy" or "StatusUnavailable" or "ToolUnverified" ?
                " · " + FollowthroughReason(follow.Reason) : ""))) + "\n\n";
    private static string FailureCode(RefreshExtra tool)
    {
        if (tool.FailureHResult is not int hr) { return ""; }
        if (hr == new TimeoutException().HResult) { return Text(" · Hết thời gian chờ, kiểm tra trước khi chạy lại", " · Timed out, check before retrying"); }
        var reason = (tool.Win32Error ?? hr) switch
        {
            2 or 3 or unchecked((int)0x80070002) or unchecked((int)0x80070003) => Text("Không tìm thấy tệp hoặc đường dẫn", "File or path not found"),
            5 or unchecked((int)0x80070005) => Text("Windows từ chối truy cập", "Access denied"),
            32 or unchecked((int)0x80070020) => Text("Tệp đang được sử dụng", "File in use"),
            740 => Text("Công cụ yêu cầu quyền cao hơn", "Elevation required"),
            1223 => Text("Thao tác đã bị hủy", "Operation cancelled"),
            _ => ""
        };
        return (reason.Length == 0 ? "" : " · " + reason) +
            (tool.Win32Error is int code ? $" · Win32 {code}" : $" · HRESULT 0x{hr:X8}");
    }
    private static string ExtraState(string state) => state switch
    { "Completed" => Text("Đã làm mới cache; cần thử lại website", "Cache refreshed; retest the website"), "Read" => Text("Đã đọc; chưa đánh giá chính sách", "Read; policies not assessed"),
        "NeedsCheck" => Text("Đã chạy; cần thử lại Store", "Tool finished; retest Store"), "Skipped" => Text("Đã bỏ qua", "Skipped"), "Pending" => Text("Đang chờ", "Pending"),
        "Running" => Text("Đang chạy", "Running"), "Failed" => Text("Công cụ báo lỗi", "Tool reported an error"), _ => Text("Chưa xác minh", "Unverified") };
    private static string FollowthroughReason(string reason) => reason switch
    { "StandardAccount" => Text("Mở Nexalyt bằng lối tắt thường để thử lại Store hoặc báo cáo chính sách.", "Open Nexalyt normally to retry Store or the user policy report."),
        "StatusUnavailable" => Text("Không đọc được trạng thái bảo trì. Đã bỏ qua Store.", "Servicing status unavailable. Store skipped."),
        "Busy" => Text("Windows đang cài đặt hoặc bảo trì. Thử lại mục này sau.", "Installation or servicing in progress. Retry this item later."),
        "RestartRequired" => Text("Windows cần khởi động lại. Xem từng mục bên dưới.", "Windows needs a restart. Review individual results below."),
        "Cancelled" => Text("Đã dừng giữa các bước.", "Stopped between tools."), "Disconnected" => Text("Không còn đủ điều kiện tiếp tục.", "Continuation requirements were no longer met."),
        "ToolFailed" => Text("Một công cụ báo lỗi. Xem kết quả từng mục.", "One tool failed. Review individual results."), "ToolUnverified" => Text("Có kết quả chưa xác minh. Xem từng mục.", "A result is unverified. Review individual results."), _ => "" };
    private string ContextDetails
    {
        get
        {
            if (!_hasContext || _restored || _result is null) { return ""; }
            var text = ReadContext();
            return text.Length == 0 ? "" : "\n\n" + text[..Math.Min(text.Length, 16000)];
        }
    }
    private string ReadContext()
    {
        try { return _contextDetails?.Invoke() ?? ""; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        { return Text("Bối cảnh hiệu năng chưa đọc được.", "Performance context could not be read."); }
    }
    private string CurrentHeadline()
    {
        if (_stop?.IsCancellationRequested == true) { return Text("Đang chờ bước hiện tại kết thúc", "Waiting for the current step to finish"); }
        var running = ActiveStep;
        if (running?.Detail == "WaitingForServicing") { return Text("Đang chờ Windows", "Waiting for Windows"); }
        return running?.Task switch
        {
            WindowsRepairTask.RestoreHealth => Text("Đang sửa kho thành phần", "Repairing the component store"),
            WindowsRepairTask.RepairFiles => Text("Đang sửa tệp hệ thống", "Repairing system files"),
            WindowsRepairTask.AnalyzeComponents => Text("Đang phân tích thành phần", "Analyzing component cleanup"),
            WindowsRepairTask.CleanComponents => Text("Đang dọn thành phần cũ", "Cleaning replaced components"),
            WindowsRepairTask.FlushDns => Text("Đang làm mới cache DNS", "Refreshing DNS cache"),
            WindowsRepairTask.ResetStoreCache => Text("Đang xử lý cache Store", "Processing Store cache"),
            WindowsRepairTask.UserPolicyReport => Text("Đang đọc chính sách áp dụng", "Reading applied policies"),
            _ => running?.Index switch
            {
                1 => Text("Đang quét kho thành phần", "Scanning the component store"),
                2 => Text("Đang kiểm tra tệp hệ thống", "Checking system files"),
                3 => Text("Đang xác minh kết quả", "Verifying the result"),
                _ => Text("Đang kiểm tra điều kiện chạy", "Checking run conditions")
            }
        };
    }
    private void Notify()
    {
        foreach (var name in new[] { nameof(CanOfferRestart), nameof(RestartLabel), nameof(Estimate), nameof(StopLabel), nameof(ToolPercent), nameof(ProgressLabel), nameof(ActiveTool), nameof(Title), nameof(Scope), nameof(Activity), nameof(DetailsLabel), nameof(CloseLabel), nameof(ButtonLabel), nameof(IsBusy), nameof(CanRun), nameof(ShowTempShortcut), nameof(TempShortcutLabel), nameof(TempShortcutWarning), nameof(CanChoosePlan), nameof(PlanLabel), nameof(Network), nameof(Store), nameof(Policies), nameof(Headline), nameof(Caption), nameof(Symbol), nameof(Elapsed), nameof(HasDetails) }) { Changed(name); }
    }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    private sealed class RefreshDisplayProgress(Action<RefreshProgress> apply) : IProgress<RefreshProgress>
    { public void Report(RefreshProgress value) => apply(value); }
}

// Presentation only. Durations never advance a row, change a timeout or grant permission.
internal sealed class RefreshForecast
{
    private TimeSpan? _total, _finish;
    private (int Index, WindowsRepairTask? Task)? _tool;
    private TimeSpan _first, _last;
    private double _initial, _percent;
    private int _samples;

    internal void Begin(RefreshResult? previous, TimeSpan? duration, RefreshPlan plan, RefreshOptions options, bool bundled)
    {
        _tool = null; _total = _finish = null; _samples = 0;
        if (!bundled || options.AllTemp || previous is not { State: "Completed", VerificationOnly: false, RepairAttempted: false,
            RestartRequired: false, BatchJournalFailed: false, Maintenance.Attempted: false } ||
            duration?.TotalSeconds is not (>= 15 and <= 5400) || plan.Mask != (previous.Followthrough?.Plan.Mask ?? 0) ||
            !(previous.Batch?.Results.Select(item => item.Action) ?? []).SequenceEqual(options.Actions())) { return; }
        _total = duration;
    }

    internal void Observe(RefreshProgress item, TimeSpan now)
    {
        if (item.Task is WindowsRepairTask.RestoreHealth or WindowsRepairTask.RepairFiles or WindowsRepairTask.CleanComponents ||
            item.State is "Failed" or "Cancelled" or "RestartRequired" or "Unverified" or "Partial" || item.Detail == "WaitingForServicing")
        { _total = null; }
        if (item.State != "Running" || item.LocalPhase || item.Task is null)
        { _tool = null; _finish = null; _samples = 0; return; }
        if (_tool != (item.Step, item.Task))
        { _tool = (item.Step, item.Task); _finish = null; _samples = 0; }
        if (item.ToolPercent is not double p || !double.IsFinite(p) || p is < 0 or >= 100)
        { _finish = null; _samples = 0; return; }
        if (_samples == 0 || p < _percent || (now - _last).TotalSeconds > 25)
        {
            _initial = _percent = p; _first = _last = now; _finish = null; _samples = 1; return;
        }
        if (p <= _percent || now <= _last) { return; }
        _samples++; _last = now; _percent = p;
        if (_samples < 3 || (now - _first).TotalSeconds < 5 || p - _initial < 2) { return; }
        double seconds = (now - _first).TotalSeconds * (100 - p) / (p - _initial);
        _finish = seconds is > 0 and <= 5400 ? now + TimeSpan.FromSeconds(seconds) : null;
        if (_finish > _total) { _total = null; }
    }

    internal string Label(TimeSpan now, DateTimeOffset clock, bool compact)
    {
        if (_samples > 0 && (now - _last).TotalSeconds > 25) { return ""; }
        var overall = _total > now;
        var left = (overall ? _total : _finish) - now;
        if (left is not { TotalSeconds: > 0 } remaining || _tool is null && !overall) { return ""; }
        var ends = clock.Add(remaining);
        var at = ends.ToString(ends.Date == clock.Date ? "HH:mm" : "HH:mm dd/MM", System.Globalization.CultureInfo.InvariantCulture);
        var scope = overall ? WindowsRefreshViewModel.Text("Cả lượt", "Full run") : WindowsRefreshViewModel.Text("Bước này", "This step");
        if (compact) { return $"{scope} ≈ {at}"; }
        var span = remaining.TotalSeconds < 60 ? WindowsRefreshViewModel.Text("dưới 1 phút", "under 1 min") :
            WindowsRefreshViewModel.Text($"khoảng {Math.Ceiling(remaining.TotalMinutes)} phút", $"about {Math.Ceiling(remaining.TotalMinutes)} min");
        var basis = overall ? WindowsRefreshViewModel.Text(" · theo lịch sử", " · from history") : "";
        return WindowsRefreshViewModel.Text($"{scope} còn {span} · dự kiến {at}", $"{scope} · {span} left · ETA {at}") + basis;
    }
}

internal sealed class WindowsRefreshStep(int index) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    internal int Index { get; } = index;
    internal string State { get; private set; } = "Waiting";
    internal string Detail { get; private set; } = "";
    internal WindowsRepairTask? Task { get; private set; }
    public string Title => Index == 4 ? WindowsRefreshViewModel.Text("Dọn dẹp và công cụ", "Cleanup and tools") : Index switch
    {
        0 => WindowsRefreshViewModel.Text("Điều kiện chạy", "Run conditions"),
        1 => WindowsRefreshViewModel.Text("Kho thành phần Windows", "Windows component store"),
        2 => WindowsRefreshViewModel.Text("Tệp hệ thống", "System files"),
        _ => WindowsRefreshViewModel.Text("Kiểm tra lại", "Verification")
    };
    public bool IsRunning => State == "Running";
    public bool Above { get; private set; }
    public bool Below { get; private set; }
    internal void Connect(bool above, bool below)
    {
        if (Above != above) { Above = above; PropertyChanged?.Invoke(this, new(nameof(Above))); }
        if (Below != below) { Below = below; PropertyChanged?.Invoke(this, new(nameof(Below))); }
    }
    public string Number => (Index + 1).ToString(System.Globalization.CultureInfo.CurrentCulture);
    public double? Percent { get; private set; }
    public double Fraction => (Percent ?? 0) / 100;
    public string PercentLabel => Percent is double p ? $"{p:0.#}%" : "";
    public string Glyph => State switch { "Running" => "•", "Completed" => "✓", "Waiting" or "Pending" => "", "Skipped" => "–", _ => "!" };
    public string Color => State switch { "Running" => "#67E6DA", "Completed" => "#70D6B3", "Waiting" or "Pending" or "Skipped" => "#9AADC6", _ => "#E8B97A" };
    public string Description => Detail switch
    {
        "Retrying read-only check after Windows became idle." => WindowsRefreshViewModel.Text("Windows đã rảnh · đang kiểm tra lại", "Windows is idle · checking again"),
        "WorkerActive" => WindowsRefreshViewModel.Text("Tiến trình đang hoạt động", "Process activity detected"),
        "WorkerWaiting" => WindowsRefreshViewModel.Text("Đang chờ phản hồi của Windows", "Waiting for Windows to respond"),
        "VerifyRepository" => WindowsRefreshViewModel.Text("Kiểm tra kho WMI", "Checking the WMI repository"),
        "IndependentRetry" => WindowsRefreshViewModel.Text("Ngoài phạm vi thử lại", "Outside retry scope"),
        "WaitingForServicing" => WindowsRefreshViewModel.Text("Chờ Windows · tự kiểm tra lại mỗi 2 giây", "Waiting for Windows · rechecking every 2s"),
        "Windows Update · SSD/HDD · DNS" => WindowsRefreshViewModel.Text("Kiểm tra dịch vụ, ổ đĩa và mạng", "Checking services, storage and network"),
        _ when Index == 4 && Detail.StartsWith("Extras: ", StringComparison.Ordinal) => Detail[8..],
        "BatchFinished" or "ToolsFinished" => State == "Completed" ? WindowsRefreshViewModel.Text("Đã hoàn tất các tác vụ", "Selected tasks completed") :
            WindowsRefreshViewModel.Text("Xem kết quả từng mục", "Review individual results"),
        _ when Index == 4 && Detail.StartsWith("Progress: ", StringComparison.Ordinal) => Detail[10..],
        "LocalMaintenance" => WindowsRefreshViewModel.Text("Đang chạy theo phạm vi đã chọn", "Running selected tasks"),
        "Running selected troubleshooting tool." => WindowsRefreshViewModel.Text("Đang xử lý mục đã chọn", "Processing the selected item"),
        "Selected tool finished; functional results are separate." => WindowsRefreshViewModel.Text("Công cụ đã kết thúc · xem kết quả riêng", "Tool finished · review its result"),
        "Windows requires a restart before maintenance." => WindowsRefreshViewModel.Text("Windows còn công việc cần khởi động lại", "Windows has pending restart work"),
        "Servicing status unavailable." => WindowsRefreshViewModel.Text("Không đọc được trạng thái bảo trì", "Servicing status unavailable"),
        var reason when reason.StartsWith("ServicingBusy:", StringComparison.Ordinal) =>
            WindowsRefreshViewModel.Text($"Đang bận · {reason[14..]} · tiếp tục các mục độc lập", $"Busy · {reason[14..]} · continuing independent tasks"),
        var reason when reason.StartsWith("RepairDeferred:", StringComparison.Ordinal) =>
            WindowsRefreshViewModel.Text($"Phát hiện lỗi · chưa sửa do {reason[15..]}", $"Issue detected · repair deferred ({reason[15..]})"),
        "Another Windows servicing or installation task is active." => WindowsRefreshViewModel.Text("Có cập nhật hoặc cài đặt khác đang chạy", "Another update or installation is running"),
        "Component cleanup and subsequent Windows integrity checks passed." => WindowsRefreshViewModel.Text("Đã dọn và kiểm tra lại Windows", "Cleanup and Windows rechecks passed"),
        "Windows integrity passed; component cleanup is not recommended." => WindowsRefreshViewModel.Text("Không cần dọn thành phần", "Component cleanup is not needed"),
        "Windows integrity passed; another servicing task prevents component maintenance." => WindowsRefreshViewModel.Text("Windows đạt · đã bỏ qua vì Windows còn bận", "Checks passed · skipped while Windows was busy"),
        "Windows became busy; component cleanup was not started." => WindowsRefreshViewModel.Text("Windows đang bận · chưa dọn", "Windows is busy · no cleanup started"),
        "Windows integrity passed; component cleanup eligibility could not be verified." => WindowsRefreshViewModel.Text("Chưa xác định được có cần dọn", "Cleanup eligibility is unknown"),
        "Windows integrity passed; component cleanup is still recommended. No cleanup performed in verification mode." => WindowsRefreshViewModel.Text("Chỉ kiểm tra · vẫn có thành phần cần dọn", "Checked only · cleanup still recommended"),
        "Component cleanup did not produce a verified result; keep the tool log." => WindowsRefreshViewModel.Text("Dọn thành phần chưa có kết quả xác minh", "Component cleanup has no verified result"),
        "Component cleanup was attempted; the recheck did not confirm completion." => WindowsRefreshViewModel.Text("Đã thử dọn · kết quả chưa rõ", "Cleanup attempted · result unclear"),
        "Windows integrity was not verified after component maintenance." => WindowsRefreshViewModel.Text("Windows chưa qua kiểm tra cuối", "Windows did not pass the final checks"),
        "Run stopped between tools; completion was not verified." => WindowsRefreshViewModel.Text("Đã dừng · giữ kết quả chưa xác minh", "Stopped · completion remains unverified"),
        "Authorized fixed Windows integrity check and conditional repair." => WindowsRefreshViewModel.Text("Đủ điều kiện", "Ready"),
        "Authorized verification only; no repair tasks." => WindowsRefreshViewModel.Text("Đã cho phép kiểm tra lại", "Verification authorized"),
        "Verification found remaining Windows corruption." => WindowsRefreshViewModel.Text("Kiểm tra lại vẫn còn lỗi Windows", "Windows corruption remains after verification"),
        "Windows integrity verification passed; no repair performed." => WindowsRefreshViewModel.Text("Đã qua kiểm tra toàn vẹn", "Integrity verification passed"),
        "Connecting to the administrator session." => WindowsRefreshViewModel.Text("Đang kết nối phiên quản trị", "Connecting to the administrator session"),
        "Verifying the maintenance helper." => WindowsRefreshViewModel.Text("Đang xác minh tiến trình bảo trì", "Verifying the maintenance helper"),
        "Waiting for Windows administrator confirmation." => WindowsRefreshViewModel.Text("Chờ xác nhận quyền quản trị của Windows", "Waiting for Windows administrator confirmation"),
        "Corrupt component store repaired and verified." => WindowsRefreshViewModel.Text("Có lỗi → Đã sửa và xác minh", "Corrupted → Repaired and verified"),
        "Component store passed initial scan." => WindowsRefreshViewModel.Text("Toàn vẹn ngay từ lần quét đầu", "Passed the initial scan"),
        "Corrupt protected files repaired and verified." => WindowsRefreshViewModel.Text("Có tệp hỏng → Đã sửa và xác minh", "Damaged files → Repaired and verified"),
        "Protected files passed initial verification." => WindowsRefreshViewModel.Text("Toàn vẹn ngay từ lần kiểm tra đầu", "Passed the initial check"),
        "Protected files passed verification after repair." => WindowsRefreshViewModel.Text("Quét lại hoàn tất · Đã hết lỗi tệp", "Recheck complete · File corruption resolved"),
        "Component store passed verification after repair." => WindowsRefreshViewModel.Text("Kho thành phần đã qua lần quét lại", "Component store passed its recheck"),
        "Both integrity checks passed without repair." => WindowsRefreshViewModel.Text("Hai hạng mục đều đạt ngay lần đầu", "Both initial integrity checks passed"),
        "Windows completed the repair attempt; verification pending." => WindowsRefreshViewModel.Text("Đã sửa · Chờ kiểm tra lại", "Repair attempted · Verification pending"),
        _ => KnownFailure ?? StateDescription
    };
    private string? KnownFailure => Detail switch
    {
        "Win32 2" or "Win32 3" or "HRESULT 0x80070002" or "HRESULT 0x80070003" =>
            WindowsRefreshViewModel.Text("Thiếu công cụ Windows", "Missing Windows tool"),
        "Win32 5" or "HRESULT 0x80070005" => WindowsRefreshViewModel.Text("Windows từ chối truy cập", "Windows denied access"),
        "Win32 740" => WindowsRefreshViewModel.Text("Công cụ cần quyền quản trị", "Tool needs elevation"),
        var text when State == "Unverified" && text.Contains(" · HRESULT 0x80070002", StringComparison.Ordinal) =>
            WindowsRefreshViewModel.Text("Thiếu công cụ Windows · xem Chi tiết", "Missing Windows tool · see Details"),
        var text when State == "Unverified" && text.Contains(" · HRESULT 0x80070005", StringComparison.Ordinal) =>
            WindowsRefreshViewModel.Text("Windows từ chối truy cập", "Access denied by Windows"),
        var text when State == "Unverified" && text.EndsWith(" Exit=0.", StringComparison.Ordinal) =>
            WindowsRefreshViewModel.Text("Mã 0 · cần đọc kết luận gốc", "Exit 0 · check original output"),
        "RepairSourceBuildMismatch" => WindowsRefreshViewModel.Text("Nguồn khác bản dựng Windows · chưa sửa", "Source Windows build differs · no repair started"),
        "RepairSourceOlderThanWindows" => WindowsRefreshViewModel.Text("Nguồn cũ hơn bản Windows đang dùng · chưa sửa", "Source is older than installed Windows · no repair started"),
        "RepairSourceEditionMismatch" => WindowsRefreshViewModel.Text("Index nguồn không khớp edition Windows", "Source index does not match the Windows edition"),
        "RepairSourceArchitectureMismatch" => WindowsRefreshViewModel.Text("Nguồn khác kiến trúc Windows", "Source architecture differs from Windows"),
        "RepairSourceLanguagesMismatch" => WindowsRefreshViewModel.Text("Nguồn thiếu ngôn ngữ Windows đang cài", "Source lacks an installed Windows language"),
        var text when text.StartsWith("RepairSource", StringComparison.Ordinal) || text.StartsWith("RepairHost", StringComparison.Ordinal) => WindowsRefreshViewModel.Text("Chưa xác minh được nguồn sửa · xem Chi tiết", "Repair source could not be verified · see Details"),
        var text when text.StartsWith("Windows chưa tìm được nguồn tệp để sửa", StringComparison.Ordinal) || text.StartsWith("Windows chưa lấy được nguồn sửa chữa cần thiết", StringComparison.Ordinal) => WindowsRefreshViewModel.Text("Thiếu nguồn sửa Windows", "Windows repair source unavailable"),
        var text when text.StartsWith("Windows đang bận một tác vụ cài đặt hoặc bảo trì khác", StringComparison.Ordinal) => WindowsRefreshViewModel.Text("Windows đang cài đặt hoặc bảo trì tác vụ khác", "Another Windows installation or service operation is running"),
        var text when text.StartsWith("Windows từ chối quyền truy cập", StringComparison.Ordinal) => WindowsRefreshViewModel.Text("Windows từ chối quyền truy cập", "Windows denied access"),
        var text when text.StartsWith("Windows báo thiếu hoặc hỏng gói thành phần liên quan", StringComparison.Ordinal) => WindowsRefreshViewModel.Text("Gói thành phần Windows bị thiếu hoặc hỏng", "A Windows component package is missing or damaged"),
        var text when text.StartsWith("Windows báo kho thành phần không thể sửa", StringComparison.Ordinal) => WindowsRefreshViewModel.Text("Windows chưa sửa được kho thành phần", "Windows could not repair the component store"),
        _ => null
    };
    private string StateDescription => State switch
    {
        "Running" => Task switch
        {
            WindowsRepairTask.RestoreHealth => WindowsRefreshViewModel.Text("Đã phát hiện hỏng · đang sửa", "Corruption detected · repairing"),
            WindowsRepairTask.RepairFiles => WindowsRefreshViewModel.Text("Phát hiện tệp hỏng · đang thay thế", "Damaged files found · replacing"),
            WindowsRepairTask.AnalyzeComponents => WindowsRefreshViewModel.Text("Đang phân tích thành phần thay thế", "Analyzing replaced components"),
            WindowsRepairTask.CleanComponents => WindowsRefreshViewModel.Text("Đang dọn thành phần thay thế", "Cleaning replaced components"),
            _ => WindowsRefreshViewModel.Text("Đang kiểm tra…", "Checking…")
        },
        "Completed" => WindowsRefreshViewModel.Text("Đã qua kiểm tra", "Check passed"),
        "Skipped" => WindowsRefreshViewModel.Text("Bỏ qua trong lượt này", "Skipped in this run"),
        "RestartRequired" => WindowsRefreshViewModel.Text("Chờ khởi động lại để xác minh", "Restart needed to verify"),
        "Partial" => WindowsRefreshViewModel.Text("Còn lỗi cần xử lý", "Some issues remain"),
        "Failed" => WindowsRefreshViewModel.Text("Chưa hoàn tất · xem chi tiết", "Not completed · see details"),
        "Cancelled" => WindowsRefreshViewModel.Text("Đã dừng trước bước tiếp theo", "Stopped before the next step"),
        "Unverified" => WindowsRefreshViewModel.Text("Chưa xác minh được kết quả", "Result not verified"),
        _ => WindowsRefreshViewModel.Text("Đang chờ", "Waiting")
    };
    internal void Update(string state, string detail, WindowsRepairTask? task, double? percent = null)
    {
        var changed = State != state || Detail != detail || Task != task;
        State = state; Detail = detail; Task = task;
        var value = IsRunning && percent is >= 0 and <= 100 ? percent : null;
        if (Percent != value)
        {
            Percent = value;
            PropertyChanged?.Invoke(this, new(nameof(Percent)));
            PropertyChanged?.Invoke(this, new(nameof(Fraction)));
            PropertyChanged?.Invoke(this, new(nameof(PercentLabel)));
        }
        if (changed) { RefreshLanguage(); }
    }
    internal void RefreshLanguage()
    { foreach (var name in new[] { nameof(Title), nameof(IsRunning), nameof(Glyph), nameof(Color), nameof(Description), nameof(PercentLabel) }) { PropertyChanged?.Invoke(this, new(name)); } }
}

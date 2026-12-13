using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;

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
    internal void ConfigureBundle(Func<RefreshPlan, RefreshOptions, IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>> runner)
    {
        _bundle = runner;
        _plan = new(Network: true);
        PlanChanged();
    }
    public bool HasBundle => _bundle is not null;
    private string? _local;
    public double? ToolPercent { get; private set; }
    public string ProgressLabel => ToolPercent is double value ? $"{value:0.#}%" : "";
    public string ActiveTool => _local ?? Steps.LastOrDefault(step => step.IsRunning)?.Task switch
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
    private bool VerifyAfterRestart => _result?.RestartRequired == true && !BlockedBeforeStart;
    public bool CanChoosePlan => !IsBusy && !VerifyAfterRestart && !RecoverySuggested;
    public string PlanLabel => HasBundle ? Local("Phạm vi", "Scope") + $" · {1 + _plan.Tasks.Length + _options.Actions().Count()}" : _plan.Mask == 0 ? Local("Phạm vi · Windows", "Scope · Windows") : Local("Phạm vi · Windows + ", "Scope · Windows + ") + _plan.Tasks.Length.ToString(System.Globalization.CultureInfo.CurrentCulture);
    private void PlanChanged()
    {
        foreach (var property in new[] { nameof(HasBundle), nameof(Thumbnails), nameof(DirectX), nameof(Reports), nameof(Dumps), nameof(OtherBins), nameof(UpdateRepair), nameof(OnlineScan), nameof(Schedule), nameof(Scope), nameof(ButtonLabel), nameof(Temp), nameof(AllTemp), nameof(Recent), nameof(Bin), nameof(Delivery), nameof(Volume), nameof(GroupPolicy), nameof(Winsock), nameof(Ip) }) { Changed(property); }
        Changed(nameof(Network)); Changed(nameof(Store)); Changed(nameof(Policies)); Changed(nameof(PlanLabel)); Changed(nameof(Caption)); }
    private readonly Stopwatch _elapsed = new();
    private CancellationTokenSource? _stop;
    private RefreshResult? _result;
    private string? _blocked, _failure;
    private bool _restored;
    private bool _verificationMode;
    private bool _hasContext;
    private string _language = UiText.Instance.Language;
    private bool _compact;
    internal bool Compact { set { if (_compact == value) { return; } _compact = value; Changed(nameof(Scope)); Changed(nameof(Caption)); } }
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
    public string Activity => IsBusy && _local is not null ? Local("Tác vụ đã chọn", "Selected tasks") : IsBusy && Steps.LastOrDefault(step => step.IsRunning) is { } current
        ? $"{Local("Bước", "Step")} {current.Index + 1}/{Steps.Count}"
        : Local("Hoạt động", "Activity");
    public string DetailsLabel => Local("Chi tiết", "Details");
    public string CloseLabel => Local("Quay lại", "Back");
    public string ButtonLabel => IsBusy ? Text("Đang thực hiện…", "Working…") :
        BlockedBeforeStart ? Text("Chạy lại sau khi khởi động", "Retry after restart") :
        VerifyAfterRestart ? Text("Kiểm tra sau khởi động lại", "Check after restart") :
        RecoverySuggested ? Text("Xem phục hồi sâu", "Review deep recovery") : HasBundle ? Text("Chạy làm mới", "Run refresh") : Text("Kiểm tra và bảo trì", "Check and maintain");
    public string Elapsed => _elapsed.Elapsed.TotalSeconds > 0 ? _elapsed.Elapsed.ToString(_elapsed.Elapsed.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss", System.Globalization.CultureInfo.InvariantCulture) : "—";
    public string Symbol => IsBusy ? "···" : _result?.State == "Completed" ? "✓" : _result is not null || _failure is not null || _blocked is not null ? "!" : "↻";
    public string Headline => _blocked is not null ? UiText.Translate(_blocked) : (_failure is not null ? Text("Chưa xác minh được kết quả", "Result could not be verified") :
        IsBusy ? _stop?.IsCancellationRequested == true ? CurrentHeadline() : _local is not null ? Text("Đang xử lý", "Working") : CurrentHeadline() : BlockedBeforeStart ? Text("Windows đang chờ khởi động lại", "Windows restart pending") : _result is { RestartRequired: true } ? Text("Cần khởi động lại để xác minh", "Restart needed to verify") : _result is { Maintenance: not null, State: "Completed" } ? Text("Hoàn tất bảo trì Windows", "Windows maintenance completed") : _result?.State switch
        {
            "Completed" => _result.VerificationOnly ? Text("Kiểm tra lại đã đạt", "Verification passed") : _result.RepairAttempted ? Text("Đã sửa và xác minh", "Repaired and verified") : Text("Chưa phát hiện lỗi hệ thống", "No system corruption detected"),
            "Cancelled" => Text("Đã dừng lượt này", "This run was stopped"),
            "Partial" => Text("Hoàn tất một phần", "Partially completed"),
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
        _failure is not null ? Text("Mở Chi tiết để xem nguyên nhân. Không tự chạy lại.", "Open Details for the failure reason. No automatic retry.") :
        BlockedBeforeStart ? Text("Chưa chạy sửa chữa. Khởi động lại rồi bấm để chạy đầy đủ.", "Repair has not started. Restart, then press to run maintenance.") :
        _result is { RestartRequired: true } ? Text("Lưu công việc rồi khởi động lại. Lượt sau chỉ kiểm tra Windows, không chạy lại mạng/Store.", "Save work and restart. The next run only verifies Windows; it does not repeat network/Store tools.") :
        _result?.BatchJournalFailed == true ? Text("Chưa xác minh được nhật ký dọn dẹp. Xem Chi tiết.", "Cleanup journal unverified. See Details.") :
        _result?.Batch is { } batch && !_restored ? batch.Summary + Text(" · Xem Chi tiết", " · See Details") :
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
    private static string FollowthroughSummary(RefreshFollowthrough value) => value.Tools.Any(tool => tool.State == "NeedsCheck") ?
        Text("Windows đã kiểm tra; cần thử lại Store để xác minh. Xem Chi tiết.", "Windows checked; retest Store to verify. See Details.") :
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
        Changed(nameof(Elapsed));
        if (IsBusy && _elapsed.Elapsed - _lastSignal >= TimeSpan.FromMinutes(2)) { Changed(nameof(Caption)); Changed(nameof(Headline)); }
    }
    internal void RefreshLanguage()
    {
        _language = UiText.Instance.Language;
        foreach (var row in Steps) { row.RefreshLanguage(); }
        Notify();
    }
    public string StopLabel => Local("Dừng", "Stop");
    internal void RequestStop()
    {
        _stop?.Cancel();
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
        foreach (var step in Steps) { step.Update("Waiting", "", null); }
        Notify(); return true;
    }
    public void Dispose()
    {
        RequestStop();
        if (!IsBusy) { _stop?.Dispose(); _stop = null; }
    }
    internal void AcceptLatest(RefreshResult? result, long? generation = null)
    {
        if (IsBusy || result is null || generation is { } expected && expected != Generation) { return; }
        _result = result; _restored = true; _hasContext = false; _latest.Clear();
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
    private async Task RunSelectedAsync(RepairSourceChoice? source)
    {
        if (IsBusy || source is null && RecoverySuggested || source is not null && !CanChooseSource) { return; }
        var verification = source is null && VerifyAfterRestart;
        Generation++;
        _blocked = _blockReason(); _failure = null;
        if (_blocked is not null) { Notify(); return; }
        if (verification && _verify is null) { _failure = "WindowsRefreshVerificationUnavailable"; Notify(); return; }
        _verificationMode = verification;
        _result = null; _restored = false; _hasContext = false; _latest.Clear();
        foreach (var step in Steps) { step.Update("Waiting", "", null); }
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
            var options = _options;
            _options = new();
            var selected = _plan; // Immutable for this run; edits are blocked until the complete sequence drains.
            _plan = new(Network: HasBundle); PlanChanged(); // Consume even when a runner throws synchronously before returning a Task.
            var work = source is not null ? _sourceRun!(source, progress, _stop.Token) : verification ? _verify!(progress, _stop.Token) :
                _bundle is not null ? _bundle(selected, options, progress, _stop.Token) :
                _plannedRun is not null ? _plannedRun(selected, progress, _stop.Token) : selected.Mask == 0 ? _run(progress, _stop.Token) :
                throw new InvalidOperationException("RefreshPlanRunnerUnavailable"); ActiveTask = work;
            var result = await work;
            _result = result;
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
            _elapsed.Stop(); IsBusy = false; ActiveTask = null; _stop.Dispose(); _stop = null;
            foreach (var row in Steps.Where(row => row.State == "Running")) { row.Update(_result?.State == "Cancelled" ? "Cancelled" : "Unverified", "", row.Task); }
            Notify();
        }
    }
    private void Apply(RefreshProgress progress)
    {
        if (progress.Step is < 0 or > 3) { return; }
        _lastSignal = _elapsed.Elapsed;
        _local = progress.LocalPhase ? progress.Detail : null;
        ToolPercent = progress.State == "Running" && progress.ToolPercent is >= 0 and <= 100 ? progress.ToolPercent : null;
        if (progress.LocalPhase)
        {
            Steps[3].Update("Running", "LocalMaintenance", null);
            Changed(nameof(ActiveTool)); Changed(nameof(Activity)); Changed(nameof(Headline)); Changed(nameof(Caption));
            Changed(nameof(ToolPercent)); Changed(nameof(ProgressLabel)); return;
        }
        Steps[progress.Step].Update(progress.State, progress.Detail, progress.Task);
        _latest.RemoveAll(item => item.Step == progress.Step && item.Task == progress.Task);
        _latest.Add(progress with { Detail = progress.Detail[..Math.Min(progress.Detail.Length, 48000)] });
        Changed(nameof(ToolPercent)); Changed(nameof(ProgressLabel)); Changed(nameof(ActiveTool)); Changed(nameof(Caption));
        Changed(nameof(Activity)); Changed(nameof(Headline)); Changed(nameof(HasDetails));
    }
    internal string Details => (_result?.Batch is { } batch ? batch.Summary + "\n" +
        string.Join("\n", batch.Results.Select(r => r.Describe())) + "\n\n" : "") + FollowthroughDetails + (_result?.Maintenance is { } maintenance ? MaintenanceSummary(maintenance) + "\n" + maintenance.State + "\n" + maintenance.Detail + "\n\n" : "") + (_result?.State == "Completed" ? Text("Thành phần và tệp Windows đã qua kiểm tra trong phạm vi lượt này. Độ mượt của máy cần đối chiếu thao tác thực tế.",
        "Windows components and protected files passed this run's checks. Responsiveness still needs to be assessed with the actual task.") + "\n\n" : "") + string.Join("\n\n", _latest.Select(item => $"{Steps[item.Step].Title}\n{item.State}\n{item.Detail}")) +
        (_blocked is null ? "" : "\n" + _blocked) + (_failure is null ? "" : "\n" + _failure) + ContextDetails;
    private string FollowthroughDetails => _result?.Followthrough is not { } follow ? "" :
        Text("Windows · ", "Windows · ") + follow.WindowsState + "\n" + FollowthroughReason(follow.Reason) + "\n" + string.Join("\n\n", follow.Tools.Select(tool =>
            UiText.Translate(WindowsOptionalRepairs.Choices.Single(choice => choice.Task == tool.Task).Name) + " · " + ExtraState(tool.State) +
            (tool.ExitCode is { } exit ? " · Exit=" + exit.ToString(System.Globalization.CultureInfo.InvariantCulture) : "") +
            "\n" + UiText.Translate(WindowsOptionalRepairs.Choices.Single(choice => choice.Task == tool.Task).Description) +
            (tool.Output.Length == 0 ? "" : "\n" + tool.Output) +
            (tool.Truncated ? "\n" + Text("Báo cáo đã rút gọn: chỉ hiện 8.000 ký tự đầu.", "Report truncated: only the first 8,000 characters are shown.") : ""))) + "\n\n";
    private static string ExtraState(string state) => state switch
    { "Completed" => Text("Đã làm mới cache; cần thử lại website", "Cache refreshed; retest the website"), "Read" => Text("Đã đọc; chưa đánh giá chính sách", "Read; policies not assessed"),
        "NeedsCheck" => Text("Đã chạy; cần thử lại Store", "Tool finished; retest Store"), "Skipped" => Text("Đã bỏ qua", "Skipped"), "Pending" => Text("Đang chờ", "Pending"),
        "Running" => Text("Đang chạy", "Running"), "Failed" => Text("Công cụ báo lỗi", "Tool reported an error"), _ => Text("Chưa xác minh", "Unverified") };
    private static string FollowthroughReason(string reason) => reason switch
    { "Busy" => Text("Windows đang bận; đã bỏ qua các bước còn lại.", "Windows became busy; remaining steps were skipped."),
        "RestartRequired" => Text("Windows yêu cầu khởi động lại; chưa chạy các mục còn lại.", "Windows requires a restart; remaining items were not started."),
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
        var running = Steps.LastOrDefault(row => row.State == "Running");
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
        foreach (var name in new[] { nameof(StopLabel), nameof(ToolPercent), nameof(ProgressLabel), nameof(ActiveTool), nameof(Title), nameof(Scope), nameof(Activity), nameof(DetailsLabel), nameof(CloseLabel), nameof(ButtonLabel), nameof(IsBusy), nameof(CanRun), nameof(CanChoosePlan), nameof(PlanLabel), nameof(Network), nameof(Store), nameof(Policies), nameof(Headline), nameof(Caption), nameof(Symbol), nameof(Elapsed), nameof(HasDetails) }) { Changed(name); }
    }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    private sealed class RefreshDisplayProgress(Action<RefreshProgress> apply) : IProgress<RefreshProgress>
    { public void Report(RefreshProgress value) => apply(value); }
}

internal sealed class WindowsRefreshStep(int index) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    internal int Index { get; } = index;
    internal string State { get; private set; } = "Waiting";
    internal string Detail { get; private set; } = "";
    internal WindowsRepairTask? Task { get; private set; }
    public string Title => Detail == "LocalMaintenance" ? WindowsRefreshViewModel.Text("Dọn dẹp và công cụ", "Cleanup and tools") : Index switch
    {
        0 => WindowsRefreshViewModel.Text("Điều kiện chạy", "Run conditions"),
        1 => WindowsRefreshViewModel.Text("Kho thành phần Windows", "Windows component store"),
        2 => WindowsRefreshViewModel.Text("Tệp hệ thống", "System files"),
        _ => WindowsRefreshViewModel.Text("Kiểm tra lại", "Verification")
    };
    public bool IsRunning => State == "Running";
    public string Glyph => State switch { "Running" => "•", "Completed" => "✓", "Waiting" or "Pending" => "", "Skipped" => "–", _ => "!" };
    public string Color => State switch { "Running" => "#BA91FF", "Completed" => "#70D6B3", "Waiting" or "Pending" or "Skipped" => "#9AADC6", _ => "#E8B97A" };
    public string Description => Detail switch
    {
        "WaitingForServicing" => WindowsRefreshViewModel.Text("Chờ Windows kết thúc tác vụ · tối đa 60 giây", "Waiting for Windows · up to 60 seconds"),
        "Windows Update · SSD/HDD · DNS" => WindowsRefreshViewModel.Text("Kiểm tra dịch vụ, ổ đĩa và mạng", "Checking services, storage and network"),
        "LocalMaintenance" => WindowsRefreshViewModel.Text("Đang chạy theo phạm vi đã chọn", "Running selected tasks"),
        "Running selected troubleshooting tool." => WindowsRefreshViewModel.Text("Đang xử lý mục đã chọn", "Processing the selected item"),
        "Selected tool finished; functional results are separate." => WindowsRefreshViewModel.Text("Công cụ đã kết thúc · xem kết quả riêng", "Tool finished · review its result"),
        "Windows requires a restart before maintenance." => WindowsRefreshViewModel.Text("Windows còn công việc cần khởi động lại", "Windows has pending restart work"),
        "Another Windows servicing or installation task is active." => WindowsRefreshViewModel.Text("Có cập nhật hoặc cài đặt khác đang chạy", "Another update or installation is running"),
        "Component cleanup and subsequent Windows integrity checks passed." => WindowsRefreshViewModel.Text("Đã dọn và kiểm tra lại Windows", "Cleanup and Windows rechecks passed"),
        "Windows integrity passed; component cleanup is not recommended." => WindowsRefreshViewModel.Text("Không cần dọn thành phần", "Component cleanup is not needed"),
        "Windows integrity passed; another servicing task prevents component maintenance." => WindowsRefreshViewModel.Text("Windows đạt · bảo trì đang chờ", "Windows passed · maintenance is waiting"),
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
    internal void Update(string state, string detail, WindowsRepairTask? task)
    { State = state; Detail = detail; Task = task; RefreshLanguage(); }
    internal void RefreshLanguage()
    { foreach (var name in new[] { nameof(Title), nameof(IsRunning), nameof(Glyph), nameof(Color), nameof(Description) }) { PropertyChanged?.Invoke(this, new(name)); } }
}

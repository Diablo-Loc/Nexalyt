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
        Func<RepairSourceChoice, IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? sourceRunner = null)
    {
        _blockReason = blockReason; _run = run; _verify = verificationRunner; _contextDetails = contextDetails;
        _sourceRun = sourceRunner;
        Steps = new(Enumerable.Range(0, 4).Select(index => new WindowsRefreshStep(index)));
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<WindowsRefreshStep> Steps { get; }
    internal Task? ActiveTask { get; private set; }
    internal long Generation { get; private set; }
    public bool IsBusy { get; private set; }
    public bool CanRun => !IsBusy;
    internal bool CanChooseSource => !IsBusy && _sourceRun is not null && _result is { RestartRequired: false, State: "Failed" or "Partial" };
    internal bool CanFollowup => !IsBusy && _result?.State == "Completed";
    internal bool RecoverySuggested => !IsBusy && _result is { RecoverySuggested: true, RestartRequired: false };
    internal Guid? Operation => _result?.Operation;
    public bool HasDetails => _latest.Count > 0 || _failure is not null || _blocked is not null;
    public string Title => Local("Làm mới Windows", "Refresh Windows");
    public string Scope => _result?.RestartRequired == true || IsBusy && _verificationMode ?
        Local("Kiểm tra lại thành phần và tệp Windows sau khởi động lại.", "Check Windows components and system files after restarting.") :
        _compact ? Local("Sửa lỗi Windows, giữ tệp và ứng dụng.", "Repair Windows. Keep files and apps.") : Local("Tự sửa thành phần và tệp Windows bị hỏng. Giữ ứng dụng và tệp cá nhân.", "Repair damaged Windows components and system files. Keep your apps and personal files.");
    public string Activity => Local("Hoạt động", "Activity");
    public string DetailsLabel => Local("Chi tiết", "Details");
    public string CloseLabel => Local("Quay lại", "Back");
    public string ButtonLabel => IsBusy ? Text("Đang thực hiện…", "Working…") :
        _result?.RestartRequired == true ? Text("Kiểm tra sau khởi động lại", "Check after restart") :
        RecoverySuggested ? Text("Xem phục hồi sâu", "Review deep recovery") : Text("Kiểm tra và tự sửa", "Check and repair");
    public string Elapsed => _elapsed.Elapsed.TotalSeconds > 0 ? _elapsed.Elapsed.ToString(@"mm\:ss", System.Globalization.CultureInfo.InvariantCulture) : "—";
    public string Symbol => IsBusy ? "···" : _result?.State == "Completed" ? "✓" : _result is not null || _failure is not null || _blocked is not null ? "!" : "↻";
    public string Headline => _blocked is not null ? UiText.Translate(_blocked) : (_failure is not null ? Text("Chưa xác minh được kết quả", "Result could not be verified") :
        IsBusy ? CurrentHeadline() : _result is { RestartRequired: true } ? Text("Cần khởi động lại để xác minh", "Restart needed to verify") : _result?.State switch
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
    public string Caption => IsBusy ? Text("Tiến trình được cập nhật ở mục Hoạt động.", "Follow the current step in Activity.") :
        _result is { RestartRequired: true } ? Text("Lưu công việc, khởi động lại rồi kiểm tra lại tại đây.", "Save your work, restart, then check again here.") :
        RecoverySuggested ? Text("Sửa thông thường chưa hoàn tất. Xem phương án phục hồi của Windows.", "Standard repair is incomplete. Review the Windows recovery option.") :
        !_restored && _result?.State == "Completed" && _hasContext ? Text("Nếu vẫn chậm, xem bối cảnh trong Chi tiết.", "If the PC is still slow, review the context in Details.") :
        _compact && _restored ? Text("Xem kết quả và chi tiết lượt trước.", "Review the previous result and details.") : _restored ? _result?.State is "Running" or "Pending" or "Unverified" ?
            Text("Lượt trước chưa xác minh. Xem chi tiết trước khi chạy lại.", "The previous run is unverified. Review its details before running again.") :
            Text("Kết quả lượt trước đã lưu. Bấm để kiểm tra mới.", "Saved result from the previous run. Press to check again.") :
        _compact ? Text("Có thể tải tệp. Sửa chữa không có hoàn tác.", "May download files. Repairs cannot be undone.") : Text("Bấm để cho phép sửa. Có thể tải tệp từ Windows; không có hoàn tác trong Nexalyt.", "Press to allow repair. Windows may download files; Nexalyt cannot undo these repairs.");
    internal static string Text(string vietnamese, string english) => UiText.Instance.Language == "en" ? english : vietnamese;
    private string Local(string vietnamese, string english) => _language == "en" ? english : vietnamese;
    internal void UpdateElapsed() => Changed(nameof(Elapsed));
    internal void RefreshLanguage()
    {
        _language = UiText.Instance.Language;
        foreach (var row in Steps) { row.RefreshLanguage(); }
        Notify();
    }
    internal void RequestStop() => _stop?.Cancel();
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
        var verification = source is null && _result?.RestartRequired == true;
        Generation++;
        _blocked = _blockReason(); _failure = null;
        if (_blocked is not null) { Notify(); return; }
        if (verification && _verify is null) { _failure = "WindowsRefreshVerificationUnavailable"; Notify(); return; }
        _verificationMode = verification;
        _result = null; _restored = false; _hasContext = false; _latest.Clear();
        foreach (var step in Steps) { step.Update("Waiting", "", null); }
        IsBusy = true; _elapsed.Restart(); _stop = new(); Notify();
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
            var work = source is not null ? _sourceRun!(source, progress, _stop.Token) : (verification ? _verify! : _run)(progress, _stop.Token); ActiveTask = work;
            var result = await work;
            _result = result;
            foreach (var item in result.Steps) { Apply(item); }
            _hasContext = !string.IsNullOrWhiteSpace(ReadContext());
        }
        catch (OperationCanceledException) { _result = new(Guid.Empty, "Cancelled", false, false, _latest.ToArray()); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException or InvalidOperationException)
        { _failure = error.GetType().Name + ": " + error.Message; }
        finally
        {
            _elapsed.Stop(); IsBusy = false; ActiveTask = null; _stop.Dispose(); _stop = null;
            foreach (var row in Steps.Where(row => row.State == "Running")) { row.Update("Unverified", row.Detail, row.Task); }
            Notify();
        }
    }
    private void Apply(RefreshProgress progress)
    {
        if (progress.Step is < 0 or > 3) { return; }
        Steps[progress.Step].Update(progress.State, progress.Detail, progress.Task);
        _latest.RemoveAll(item => item.Step == progress.Step && item.Task == progress.Task);
        _latest.Add(progress with { Detail = progress.Detail[..Math.Min(progress.Detail.Length, 48000)] });
        Changed(nameof(Headline)); Changed(nameof(HasDetails));
    }
    internal string Details => (_result?.State == "Completed" ? Text("Thành phần và tệp Windows đã qua kiểm tra trong phạm vi lượt này. Độ mượt của máy cần đối chiếu thao tác thực tế.",
        "Windows components and protected files passed this run's checks. Responsiveness still needs to be assessed with the actual task.") + "\n\n" : "") + string.Join("\n\n", _latest.Select(item => $"{Steps[item.Step].Title}\n{item.State}\n{item.Detail}")) +
        (_blocked is null ? "" : "\n" + _blocked) + (_failure is null ? "" : "\n" + _failure) + ContextDetails;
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
        return running?.Task switch
        {
            WindowsRepairTask.RestoreHealth => Text("Đang sửa kho thành phần", "Repairing the component store"),
            WindowsRepairTask.RepairFiles => Text("Đang sửa tệp hệ thống", "Repairing system files"),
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
        foreach (var name in new[] { nameof(Title), nameof(Scope), nameof(Activity), nameof(DetailsLabel), nameof(CloseLabel), nameof(ButtonLabel), nameof(IsBusy), nameof(CanRun), nameof(Headline), nameof(Caption), nameof(Symbol), nameof(Elapsed), nameof(HasDetails) }) { Changed(name); }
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
    public string Title => Index switch
    {
        0 => WindowsRefreshViewModel.Text("Điều kiện chạy", "Run conditions"),
        1 => WindowsRefreshViewModel.Text("Kho thành phần Windows", "Windows component store"),
        2 => WindowsRefreshViewModel.Text("Tệp hệ thống", "System files"),
        _ => WindowsRefreshViewModel.Text("Kiểm tra lại", "Verification")
    };
    public string Glyph => State switch { "Running" => "•", "Completed" => "✓", "Waiting" or "Pending" => "", "Skipped" => "–", _ => "!" };
    public string Color => State switch { "Running" => "#BA91FF", "Completed" => "#70D6B3", "Waiting" or "Pending" or "Skipped" => "#9AADC6", _ => "#E8B97A" };
    public string Description => Detail switch
    {
        "Authorized fixed Windows integrity check and conditional repair." => WindowsRefreshViewModel.Text("Đủ điều kiện", "Ready"),
        "Authorized verification only; no repair tasks." => WindowsRefreshViewModel.Text("Đã cho phép kiểm tra lại", "Verification authorized"),
        "Verification found remaining Windows corruption." => WindowsRefreshViewModel.Text("Kiểm tra lại vẫn còn lỗi Windows", "Windows corruption remains after verification"),
        "Windows integrity verification passed; no repair performed." => WindowsRefreshViewModel.Text("Đã qua kiểm tra toàn vẹn", "Integrity verification passed"),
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
    { foreach (var name in new[] { nameof(Title), nameof(Glyph), nameof(Color), nameof(Description) }) { PropertyChanged?.Invoke(this, new(name)); } }
}

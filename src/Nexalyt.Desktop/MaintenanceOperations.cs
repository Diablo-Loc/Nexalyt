using System.ComponentModel;
using System.IO;

namespace Nexalyt.Desktop;

internal sealed partial class MaintenanceViewModel
{
    internal bool WindowsRefreshRunning { get; private set; }
    internal Func<WindowsRefreshContext>? ReadRefreshContext { get; set; }
    private WindowsRefreshContext? _refreshBefore, _refreshAfter;
    private bool _refreshContextUnavailable;
    internal bool RefreshSuggestsCleanup => _refreshAfter?.Findings.Any(finding => finding.Rule == "SYS-SPACE-01") == true;
    private string _refreshEvidence = "";
    internal string RefreshContextReport => _refreshEvidence + (string.IsNullOrWhiteSpace(_storageReading) ? "" :
        WindowsRefreshViewModel.Text("Ổ đĩa · mẫu Hardware Monitor đã có · ", "Disk · existing Hardware Monitor sample · ") + _storageReading + "\n") + WindowsRefreshContext.Describe(_refreshBefore, _refreshAfter, UiText.Instance.Language == "en") +
        (_refreshContextUnavailable ? UiText.Instance.Language == "en" ? "\nPerformance context could not be read. The Windows repair result is separate." :
            "\nChưa đọc được bối cảnh hiệu năng. Kết quả sửa Windows được ghi riêng." : "");
    internal Task<RefreshResult> RunWindowsRefreshAsync(IProgress<RefreshProgress> progress, CancellationToken token) =>
        RunWindowsRefreshCoreAsync(progress, WindowsRefresh.RunAsync, LoadHistoryAsync, token);
    internal Task<RefreshResult> RunWindowsRefreshPlanAsync(RefreshPlan plan, IProgress<RefreshProgress> progress, CancellationToken token) =>
        RunWindowsRefreshCoreAsync(progress, (updates, stop) => WindowsRefresh.RunPlannedAsync(plan, updates, stop), LoadHistoryAsync, token);
    internal Task<RefreshResult> VerifyWindowsRefreshAsync(IProgress<RefreshProgress> progress, CancellationToken token) =>
        RunWindowsRefreshCoreAsync(progress, async (updates, stop) =>
        {
            var result = await WindowsRefresh.RunVerificationAsync(updates, stop);
            if (!stop.IsCancellationRequested)
            {
                _refreshEvidence = await RefreshChecks.ObserveAsync(RefreshChecks.Snapshot, stop) + "\n" +
                    await RefreshChecks.ObserveAsync(RefreshEvidence.AfterBoot, stop) + "\n\n";
            }
            return result;
        }, LoadHistoryAsync, token);
    internal Task<RefreshResult> RepairWindowsFromSourceAsync(RepairSourceChoice source, IProgress<RefreshProgress> progress, CancellationToken token) =>
        RunWindowsRefreshCoreAsync(progress, (updates, stop) => WindowsRefresh.RunWithSourceAsync(source, updates, stop), LoadHistoryAsync, token);
    private WindowsRefreshContext? TryReadRefreshContext()
    {
        try { return ReadRefreshContext?.Invoke(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or
            System.Security.SecurityException or System.Security.Cryptography.CryptographicException)
        { _refreshContextUnavailable = true; return null; }
    }
    internal Task OpenWindowsRecoveryAsync()
    {
        if (!CanManage) { throw new InvalidOperationException("MaintenanceBusy"); }
        WindowsMaintenanceTools.Open(MaintenanceTool.Recovery);
        Add("Phục hồi Windows", "Đã yêu cầu mở", "Mở trang Recovery. Việc cài lại cần được người dùng xác nhận trong Windows; chưa có kết quả phục hồi.");
        return Task.CompletedTask;
    }
    internal async Task<RefreshResult> RunWindowsRefreshCoreAsync(IProgress<RefreshProgress> progress,
        Func<IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>> run, Func<Task> reloadHistory, CancellationToken token)
    {
        if (!CanManage) { throw new InvalidOperationException("MaintenanceBusy"); }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, token);
        _scan = stop; WindowsRefreshRunning = true; SetBusy(true);
        Changed(nameof(ActiveMaintenanceSummary));
        try
        {
            _refreshEvidence = ""; _refreshContextUnavailable = false; _refreshBefore = TryReadRefreshContext(); _refreshAfter = null;
            var work = Task.Run(() => run(progress, stop.Token));
            _active = work;
            var result = await work;
            await reloadHistory();
            return result;
        }
        finally
        {
            _refreshAfter = TryReadRefreshContext();
            _active = null; _scan = null; WindowsRefreshRunning = false; SetBusy(false);
            Changed(nameof(ActiveMaintenanceSummary));
        }
    }
    public IReadOnlyList<RepairChoice> RepairChoices { get; } = WindowsRepair.Choices.Concat(WindowsOptionalRepairs.Choices).ToArray();
    public IReadOnlyList<RepairChoice> RepairChecks => RepairChoices.Where(c => !c.Changes).ToArray();
    private WindowsRepairTask? _lastRepairTask;
    private RepairResult? _lastRepairResult;
    public bool CanSuggestedRepair => CanManage && SuggestedRepairTask is not null;
    private WindowsRepairTask? SuggestedRepairTask => _lastRepairResult is { State: "Partial", ExitCode: 0, Restart: false } result
        ? _lastRepairTask is WindowsRepairTask.CheckHealth or WindowsRepairTask.ScanHealth && result.Output.Contains("component store is repairable", StringComparison.OrdinalIgnoreCase)
            ? WindowsRepairTask.RestoreHealth : null : null;
    internal RepairChoice? SuggestedRepair => SuggestedRepairTask is { } task ? RepairChoices.Single(c => c.Task == task) : null;
    private RepairChoice _selectedRepair = WindowsRepair.Choices[0];
    public RepairChoice SelectedRepair { get => _selectedRepair; set { if (value is null || RepairActive || !RepairChoices.Contains(value)) { return; } _selectedRepair = value; Changed(); Changed(nameof(CanRunCheck)); } }
    public bool CanRunCheck => CanManage && !SelectedRepair.Changes;
    public bool RepairActive { get; private set; }
    public bool CanManage => CanScan;
    public string RepairStatus { get; private set; } = "Chọn kiểm tra trước. Mọi thao tác đều cần xác nhận; Windows có thể yêu cầu UAC.";
    public string RepairOutput { get; private set; } = "Chưa chạy công cụ Windows.";
    public string RepairNextStep { get; private set; } = "Bắt đầu bằng CheckHealth; đây chỉ là trạng thái hỏng đã được Windows ghi nhận.";
    public IReadOnlyList<StartupItem> StartupItems { get; private set; } = [];
    public IReadOnlyList<InstalledApplication> InstalledApplications { get; private set; } = [];
    private InstalledApplication? _selectedInstalledApplication;
    public InstalledApplication? SelectedInstalledApplication
    { get => _selectedInstalledApplication; set { if (Equals(_selectedInstalledApplication, value)) { return; } _selectedInstalledApplication = value; Changed(); Changed(nameof(CanOpenSelectedApp)); } }
    private StartupItem? _selectedStartup;
    public StartupItem? SelectedStartup { get => _selectedStartup; set { _selectedStartup = value; Changed(); Changed(nameof(CanChangeStartup)); Changed(nameof(CanRestoreStartup)); Changed(nameof(StartupAction)); Changed(nameof(StartupDetails)); Changed(nameof(StartupHint)); } }
    public string StartupAction => SelectedStartup is null ? "Chọn một mục" : !SelectedStartup.CanToggle ? "Chỉ xem" : SelectedStartup.State == "Đang bật" ? "Xem trước tắt" : "Xem trước bật";
    public string StartupHint => _appsReadFailed ? "Dữ liệu cũ chỉ để xem. Tải lại trước khi thay đổi." : !_journalAvailable ? "Nhật ký chưa xác minh; chưa cho phép thay đổi." : SelectedStartup is null ?
        "Chọn ứng dụng để xem trạng thái và thao tác phù hợp." : StartupCatalog.AccessReason(SelectedStartup);
    public string StartupDetails => SelectedStartup is { } row ? $"{StartupCatalog.Describe(row).Trigger}\n{row.Source}\n{row.Command}\nNhà phát hành theo thông tin tệp: {row.Publisher}. Không phải xác minh chữ ký số.\nĐăng ký không chứng minh đang chạy; không đo tác động khởi động từ danh sách này." : "Chọn một mục để xem nguồn và lệnh khởi động. Không chạy lệnh này khi kiểm kê.";
    public bool CanChangeStartup => CanManage && !_appsReadFailed && _journalAvailable && SelectedStartup is { CanToggle: true } startup && StartupItems.Contains(startup);
    public bool CanOpenSelectedApp => CanManage && !_appsReadFailed && SelectedInstalledApplication is { RealEntry: true } app && InstalledApplications.Contains(app);
    private bool _appsReadFailed, _appsAttempted;
    public string AppsReadLabel => _appsAttempted ? "Tải lại" : "Tải danh sách";
    public string AppsStatusLine => AppsStatus.Split('\n')[0];
    internal bool StartupInventoryStale => _appsReadFailed;
    internal string StartupAvailabilityReport()
    {
        string T(string value) => UiText.Translate(value);
        var rows = StartupItems.Where(row => !IsStartupSourceIssue(row)).ToArray();
        return T("Nhật ký thay đổi") + ": " + T(_journalAvailable ? "Sẵn sàng" : "Chưa xác minh") + "\n" +
            T("Quản trị") + ": " + T(AdministrationSession.Status) + "\n" +
            T("Bản quét") + ": " + T(_appsReadFailed ? "Dữ liệu cũ · chỉ xem" : _appsAttempted ? "Đã đọc" : "Chưa đọc") + "\n\n" +
            string.Join("\n", rows.GroupBy(StartupCatalog.AccessLabel).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => T(group.Key) + ": " + group.Count().ToString(System.Globalization.CultureInfo.CurrentCulture))) +
            "\n\n" + T("Bật/tắt chỉ áp dụng nguồn có bộ thực thi. Quản trị không tự mở quyền sửa nguồn chưa được hỗ trợ.");
    }
    public string StartupOutcome { get; private set; } = "";
    internal static bool IsStartupSourceIssue(StartupItem row) => row.Command.Length == 0 && !row.CanToggle && row.Publisher == "—" && row.Name is "Không đọc được nguồn" or "Không đọc được thư mục Startup" or "Nguồn chưa đọc đủ" or "Nguồn chưa đọc được" or "Nguồn vượt giới hạn" or "Giới hạn kiểm kê";
    private IReadOnlyList<MaintenanceHistoryEntry> _startupRecoveryRecords = [];
    public bool CanRestoreStartup => CanChangeStartup && StartupManager.FindRestore(SelectedStartup!, _startupRecoveryRecords) is not null;
    internal void SetStartupRecoveryRecords(IReadOnlyList<MaintenanceHistoryEntry> records)
    { _startupRecoveryRecords = records.ToArray(); Changed(nameof(CanRestoreStartup)); }
    internal async Task RefreshStartupRecoveryAsync()
    {
        try { SetStartupRecoveryRecords(await Task.Run(() => StartupManager.RecoveryRecords(MaintenanceJournal.DefaultRoot))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException or ArgumentException)
        { SetStartupRecoveryRecords([]); }
    }
    public string AppsStatus { get; private set; } = "Chưa đọc danh sách. Không tự gỡ ứng dụng hoặc đổi mục khởi động.";
    internal Task ReadAppsAsync() => ReadAppsCoreAsync(() => (StartupManager.Read(), StartupManager.Applications(preserveSources: true)));
    internal Task ReadStartupAsync() => ReadAppsCoreAsync(() => (StartupCatalog.Read(_lifetime.Token), Array.Empty<InstalledApplication>()), startupOnly: true);
    // Supplied snapshots exercise partial/stale inventory without reading real apps or changing Windows.
    internal async Task ReadAppsCoreAsync(Func<(IReadOnlyList<StartupItem> Startup, IReadOnlyList<InstalledApplication> Installed)> read, bool startupOnly = false)
    {
        if (!CanManage) { return; } SetBusy(true);
        StartupOutcome = ""; Changed(nameof(StartupOutcome));
        _appsAttempted = true; Changed(nameof(AppsReadLabel));
        AppsStatus = "Đang đọc danh sách…"; Changed(nameof(AppsStatus)); Changed(nameof(AppsStatusLine));
        try
        {
            var work = Task.Run(read); _active = work;
            var result = await work; StartupItems = result.Item1; InstalledApplications = result.Item2; SelectedStartup = null; SelectedInstalledApplication = null; Changed(nameof(SelectedInstalledApplication));
            _appsReadFailed = false;
            var issues = StartupItems.Count(IsStartupSourceIssue) + InstalledApplications.Count(row => !row.RealEntry);
            AppsStatus = $"{StartupItems.Count(row => !IsStartupSourceIssue(row))} mục khởi động · {InstalledApplications.Count(row => row.RealEntry)} mục ứng dụng desktop · {issues} cảnh báo nguồn.\n" +
                "Danh sách có giới hạn, không gồm mọi tác vụ, dịch vụ hoặc ứng dụng Store. Bản cài cùng tên được giữ riêng theo nguồn. Không tự gỡ hoặc tắt mục khởi động.";
            if (startupOnly)
            {
                InstalledApplications = [];
                AppsStatus = $"{StartupItems.Count(row => !IsStartupSourceIssue(row))} mục khởi động · {issues} cảnh báo nguồn.\n" +
                    "Run/RunOnce/Startup, Explorer Policies, Winlogon, AppInit, IFEO, Active Setup, BootExecute, AppCertDlls, LSA, Print Monitors và đăng ký driver trong phạm vi hỗ trợ. Đăng ký không chứng minh đang chạy. Nguồn hệ thống chỉ xem; đăng ký 32/64-bit có thể là alias. Dịch vụ và tác vụ ở Nâng cao. Giới hạn 2.048 mục; không phải mọi nguồn của Autoruns.";
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or OperationCanceledException or Win32Exception or NotSupportedException or TimeoutException or InvalidOperationException)
        { _appsReadFailed = true; SelectedStartup = null; SelectedInstalledApplication = null; AppsStatus = "Tải chưa hoàn tất · dữ liệu cũ chỉ để xem.\nKhông coi nguồn bị chặn là danh sách rỗng. Tải lại trước khi thay đổi."; }
        finally { _active = null; SetBusy(false); Changed(nameof(StartupItems)); Changed(nameof(InstalledApplications)); Changed(nameof(AppsStatus)); Changed(nameof(AppsStatusLine)); Changed(nameof(StartupHint)); Changed(nameof(CanOpenSelectedApp)); }
    }
    internal Task ChangeStartupAsync(bool restore, StartupItem? reviewed = null) => ChangeStartupCoreAsync(restore, reviewed,
        (row, restoring) => StartupManager.MachineSource(row.Source) ? StartupMachineHelper.RunAsync(row, restoring) : Task.Run(() => StartupManager.Change(row, restoring)),
        () => StartupCatalog.Read(_lifetime.Token), LoadHistoryAsync);
    internal async Task ChangeStartupCoreAsync(bool restore, StartupItem? reviewed,
        Func<StartupItem, bool, Task<MaintenanceHistoryEntry>> apply, Func<IReadOnlyList<StartupItem>> read, Func<Task> history)
    {
        if (reviewed is not null && SelectedStartup != reviewed)
        { AppsStatus = "Mục đã thay đổi sau khi xem trước. Chọn lại và xác nhận lại."; Changed(nameof(AppsStatus)); Changed(nameof(AppsStatusLine)); return; }
        if (!CanChangeStartup || SelectedStartup is not { } row) { return; }
        SetBusy(true);
        StartupOutcome = "";
        try
        {
            var work = apply(row, restore); _active = work; var result = await work; AppsStatus = result.Evidence.Split('\n')[0];
            StartupOutcome = result.State == "Completed" ? "Đã thay đổi và xác minh trạng thái khởi động." : result.State == "Cancelled" ? "Đã hủy · chưa thay đổi khởi động." : "Chưa xác nhận hoàn tất · xem chi tiết.";
            StartupItems = await Task.Run(read); SelectedStartup = StartupItems.FirstOrDefault(item => item.Name == row.Name && item.Source == row.Source);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException or ArgumentException or OperationCanceledException or Win32Exception or NotSupportedException or TimeoutException or InvalidOperationException)
        { _appsReadFailed = true; SelectedStartup = null; StartupOutcome = "Chưa xác minh thay đổi · tải lại trước khi thao tác tiếp."; AppsStatus = "Chưa xác minh thay đổi startup. Đã dừng; xem lịch sử và tải lại trước khi thử tiếp.\n" + error.Message; }
        finally { _active = null; SetBusy(false); Changed(nameof(StartupItems)); Changed(nameof(AppsStatus)); Changed(nameof(AppsStatusLine)); Changed(nameof(StartupHint)); Changed(nameof(StartupOutcome)); }
        await history(); Changed(nameof(CanRestoreStartup));
    }
    internal Task RepairAsync(RepairChoice choice) => RepairCoreAsync(choice, WindowsRepair.RunAsync, LoadHistoryAsync);
    internal async Task RepairCoreAsync(RepairChoice choice, Func<WindowsRepairTask, IProgress<string>, Task<RepairResult>> run, Func<Task> history)
    {
        if (!CanManage || !RepairChoices.Contains(choice)) { return; }
        _lastRepairResult = null; _lastRepairTask = null;
        RepairActive = true; SetBusy(true); RepairStatus = "Đang chuẩn bị " + choice.Name;
        RepairNextStep = "Chờ tác vụ hiện tại kết thúc; không tự chạy công cụ tiếp theo."; Changed(nameof(RepairNextStep));
        RepairOutput = "Không cưỡng bức dừng DISM/SFC khi đã bắt đầu. Giữ Nexalyt mở và nguồn điện ổn định."; Changed(nameof(RepairStatus)); Changed(nameof(RepairOutput));
        var accepting = true;
        var progress = new MaintenanceOperationProgress(text => { RepairOutput = text; RepairStatus = "Đang chạy " + choice.Name + " · chờ công cụ Windows kết thúc an toàn"; Changed(nameof(RepairOutput)); Changed(nameof(RepairStatus)); }, () => accepting);
        try
        {
            var work = Task.Run(() => run(choice.Task, progress)); _active = work; var result = await work;
            accepting = false;
            _lastRepairTask = choice.Task; _lastRepairResult = result;
            RepairOutput = result.Output; RepairStatus = result.State + " · " + result.Summary + (result.Restart ? " Windows yêu cầu khởi động lại; hãy lưu công việc rồi tự khởi động lại." : " Không tự khởi động lại máy.");
            RepairNextStep = result.NextStep; Changed(nameof(RepairNextStep));
        }
        catch (TimeoutException)
        {
            RepairStatus = WindowsRefreshViewModel.Text("Hết thời gian chờ · ", "Timed out · ") + choice.Name;
            RepairOutput = WindowsRefreshViewModel.Text("Windows có thể vẫn đang chạy công cụ này.", "Windows may still be running this tool.");
            RepairNextStep = WindowsRefreshViewModel.Text("Kiểm tra kết quả trước khi thử lại. Nexalyt không tự chạy lại.", "Check the result before retrying. Nexalyt will not retry automatically.");
            Changed(nameof(RepairNextStep));
        }
        catch (Exception error) when (error is IOException or InvalidDataException or Win32Exception or InvalidOperationException or OperationCanceledException or UnauthorizedAccessException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException or NotSupportedException)
        { RepairStatus = "Chưa hoàn tất/xác minh Repair. Không tự thử lại. " + error.Message; RepairNextStep = "Giữ output và xem Lịch sử; chưa xác minh thì không chạy lại hoặc xếp thêm sửa chữa."; Changed(nameof(RepairNextStep)); }
        finally { accepting = false; _active = null; RepairActive = false; SetBusy(false); Changed(nameof(RepairStatus)); Changed(nameof(RepairOutput)); Changed(nameof(CanSuggestedRepair)); }
        await history();
    }
}

// Progress queued on a UI context is optional presentation, never new authority.
// Recheck its operation lifetime on delivery so late posts cannot replace a final
// result or leak output from one selected task into the following task.
internal sealed class MaintenanceOperationProgress(Action<string> apply, Func<bool> active) : IProgress<string>
{
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    public void Report(string value)
    {
        if (!active()) { return; }
        if (_context is null || ReferenceEquals(_context, SynchronizationContext.Current)) { if (active()) { apply(value); } }
        else { _context.Post(_ => { if (active()) { apply(value); } }, null); }
    }
}

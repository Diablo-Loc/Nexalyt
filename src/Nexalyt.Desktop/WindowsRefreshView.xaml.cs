using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Nexalyt.Desktop;

public partial class WindowsRefreshView : UserControl
{
    internal WindowsRefreshViewModel Model { get; }
    internal bool IsBusy => Model.IsBusy;
    private static readonly DependencyPropertyKey MotionEnabledKey = DependencyProperty.RegisterReadOnly(
        nameof(MotionEnabled), typeof(bool), typeof(WindowsRefreshView), new PropertyMetadata(false));
    public static readonly DependencyProperty MotionEnabledProperty = MotionEnabledKey.DependencyProperty;
    public bool MotionEnabled => (bool)GetValue(MotionEnabledProperty);
    private readonly DispatcherTimer _clock;
    private readonly MaintenanceTextPages _reader = new();
    private bool _historyRead;
    private Window? _hostWindow;
    private int _stepPage;
    private readonly bool _loadHistory;
    private readonly Func<Task>? _openRecovery;
    private bool _recoveryReview, _recoveryReviewed, _openingRecovery;
    private long _reviewGeneration;
    private string _toolDetails = "";
    private readonly Action? _followup;
    private readonly Action? _toolsOpen;
    private readonly Func<string?> _admission;
    private string? _selectedSource;
    internal WindowsRefreshView(Func<string?> admissionBlocker, Func<IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? runner = null, bool loadHistory = false,
        Func<IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? verificationRunner = null, Func<Task>? recoveryOpen = null, Func<string>? contextDetails = null,
        Func<RepairSourceChoice, IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? sourceRunner = null, Action? followup = null, Action? toolsOpen = null,
        Func<RefreshPlan, IProgress<RefreshProgress>, CancellationToken, Task<RefreshResult>>? plannedRunner = null)
    {
        InitializeComponent();
        _loadHistory = loadHistory;
        Model = new(admissionBlocker, runner ?? WindowsRefresh.RunAsync, verificationRunner ?? (runner is null ? WindowsRefresh.RunVerificationAsync : null), contextDetails, sourceRunner,
            plannedRunner ?? (runner is null ? WindowsRefresh.RunPlannedAsync : null)); DataContext = Model;
        _followup = followup; _admission = admissionBlocker; SourceIndex.ItemsSource = Enumerable.Range(0, 65).ToArray();
        _toolsOpen = toolsOpen;
        _openRecovery = recoveryOpen;
        _clock = new(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Model.UpdateElapsed(), Dispatcher);
        _clock.Stop();
        PreviousPage.SetCurrentValue(AutomationProperties.NameProperty, "Trang chi tiết trước");
        NextPage.SetCurrentValue(AutomationProperties.NameProperty, "Trang chi tiết tiếp");
    }
    private async void OnLoaded(object sender, RoutedEventArgs args)
    {
        Model.PropertyChanged -= ModelChanged; Model.PropertyChanged += ModelChanged;
        UiText.Instance.PropertyChanged -= LanguageChanged; UiText.Instance.PropertyChanged += LanguageChanged;
        AppPreferences.Changed -= PreferencesChanged; AppPreferences.Changed += PreferencesChanged;
        if (_hostWindow is not null) { _hostWindow.StateChanged -= HostStateChanged; }
        _hostWindow = Window.GetWindow(this);
        if (_hostWindow is not null) { _hostWindow.StateChanged += HostStateChanged; }
        Model.RefreshLanguage(); UpdatePlanLabels();
        SystemParameters.StaticPropertyChanged -= SystemMotionChanged;
        SystemParameters.StaticPropertyChanged += SystemMotionChanged;
        RefreshLayout(); UpdateMotion();
        // Offscreen controls and supplied-runner fixtures never inspect account history.
        if (_historyRead || !_loadHistory || Window.GetWindow(this) is null) { return; }
        _historyRead = true;
        var generation = Model.Generation;
        try { Model.AcceptLatest(await Task.Run(() => WindowsRefresh.ReadLatest()), generation); }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
        { Model.LatestUnavailable(generation); }
    }
    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        SourceOverlay.Visibility = Visibility.Collapsed; _selectedSource = null; PlanOverlay.Visibility = Visibility.Collapsed;
        Model.PropertyChanged -= ModelChanged;
        UiText.Instance.PropertyChanged -= LanguageChanged; AppPreferences.Changed -= PreferencesChanged;
        if (_hostWindow is not null) { _hostWindow.StateChanged -= HostStateChanged; _hostWindow = null; }
        SystemParameters.StaticPropertyChanged -= SystemMotionChanged;
        StopMotion(); _clock.Stop();
        if (_recoveryReview) { _recoveryReview = false; DetailsOverlay.Visibility = Visibility.Collapsed; }
        Workspace.IsEnabled = DetailsOverlay.Visibility != Visibility.Visible;
    }
    private async void Run(object sender, RoutedEventArgs args)
    {
        if (Model.RecoverySuggested) { ReviewRecovery(); return; }
        await Model.RunAsync();
    }
    private void StopRunClick(object sender, RoutedEventArgs args)
    {
        Model.RequestStop();
        StopRun.IsEnabled = false;
    }
    private void UpdateBar()
    {
        var value = Model.ToolPercent;
        ToolScale.ScaleX = (value ?? 0) / 100;
        ProgressBeam.Visibility = value.HasValue || !MotionEnabled ? Visibility.Collapsed : Visibility.Visible;
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(WindowsRefreshViewModel.IsBusy)) { if (Model.IsBusy) { _toolDetails = ""; StopRun.IsEnabled = true; } UpdateMotion(); RefreshLayout(); }
        if (args.PropertyName == nameof(WindowsRefreshViewModel.ToolPercent)) { UpdateBar(); }
        if (args.PropertyName == nameof(WindowsRefreshViewModel.Headline))
        {
            var active = Model.Steps.LastOrDefault(row => row.State == "Running");
            if (active is not null) { _stepPage = active.Index / 2; }
            RefreshStepPage();
        }
        if (args.PropertyName == nameof(WindowsRefreshViewModel.HasDetails) && DetailsOverlay.Visibility == Visibility.Visible && !_recoveryReview)
        { _reader.SetText(Model.Details + _toolDetails); RefreshDetails(); }
    }
    private void LanguageChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(UiText.Language)) { return; }
        Model.RefreshLanguage(); UpdatePlanLabels();
        AutomationProperties.SetName(PreviousPage, WindowsRefreshViewModel.Text("Trang chi tiết trước", "Previous details page"));
        AutomationProperties.SetName(NextPage, WindowsRefreshViewModel.Text("Trang chi tiết tiếp", "Next details page"));
        if (DetailsOverlay.Visibility == Visibility.Visible)
        {
            _reader.SetText(_recoveryReview ? RecoveryReviewText : Model.Details + _toolDetails); _recoveryReviewed = false;
            UpdateOverlayLabels(); RefreshDetails();
        }
    }
    private void SystemMotionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) { UpdateMotion(); }
    }
    private void PreferencesChanged() => UpdateMotion();
    private void HostStateChanged(object? sender, EventArgs args) => UpdateMotion();
    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs args) => UpdateMotion();
    private void UpdateMotion()
    {
        if (_clock is null) { return; }
        if (!IsVisible || !Workspace.IsEnabled || _hostWindow?.WindowState == WindowState.Minimized || !Model.IsBusy)
        {
            StopMotion();
            _clock.Stop();
            return;
        }
        _clock.Start();
        SetRunningMotion(SystemParameters.ClientAreaAnimation && AppPreferences.Current.Performance != "economy");
    }
    internal void SetRunningMotion(bool animate)
    {
        StopMotion();
        ScanArt.Visibility = Visibility.Visible;
        UpdateBar();
        if (!animate)
        {
            SweepPosition.Y = SweepLinePosition.Y = 34;
            return;
        }
        SetValue(MotionEnabledKey, true);
        UpdateBar();
        ProgressOffset.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-48, Math.Max(120, ActivityPanel.ActualWidth),
            TimeSpan.FromSeconds(1.8)) { RepeatBehavior = RepeatBehavior.Forever });
        var animation = new DoubleAnimation(0, 62, TimeSpan.FromSeconds(1.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        SweepPosition.BeginAnimation(TranslateTransform.YProperty, animation);
        SweepLinePosition.BeginAnimation(TranslateTransform.YProperty, animation);
    }
    private void StopMotion()
    {
        SetValue(MotionEnabledKey, false);
        ProgressOffset.BeginAnimation(TranslateTransform.XProperty, null);
        SweepPosition.BeginAnimation(TranslateTransform.YProperty, null);
        SweepLinePosition.BeginAnimation(TranslateTransform.YProperty, null);
        ScanArt.Visibility = Visibility.Collapsed;
    }
    private void FrameChanged(object sender, SizeChangedEventArgs args) => RefreshLayout();
    private void RefreshLayout()
    {
        if (Station is null || Model is null) { return; }
        var compact = ActualHeight < 420 || ActualWidth < 760 && ActualHeight < 560;
        var tight = ActualHeight < 300;
        Surface.Padding = new Thickness(tight ? 4 : compact ? 10 : 24);
        Model.Compact = tight;
        Resources["RefreshStepMargin"] = new Thickness(0, 0, 0, compact ? 6 : 16);
        Resources["RefreshStepTitleSize"] = tight ? 12d : 14d; Resources["RefreshStepDetailSize"] = tight ? 11d : 12d;
        SymbolArt.Height = tight ? 16 : compact ? 66 : 120; SymbolArt.Margin = new(0, 0, 0, tight ? 2 : compact ? 7 : 16);
        TitleText.FontSize = tight ? 18 : compact || ActualWidth < 650 ? 22 : 28; TitleText.Margin = new(0, 0, 0, tight ? 5 : 10);
        HeadlineText.FontSize = tight ? 16 : compact ? 18 : 23;
        ScopeText.FontSize = tight ? 12 : 13; ScopeText.LineHeight = tight ? 18 : 20;
        ScopeText.Margin = new(0, 0, 0, tight ? 7 : compact ? 10 : 22);
        CaptionText.FontSize = tight ? 11 : 12; CaptionText.LineHeight = tight ? 16 : 18; CaptionText.Margin = new(0, tight ? 6 : 10, 0, 0);
        HeadlineText.Margin = new(0, tight ? 6 : compact ? 10 : 20, 0, tight ? 8 : compact ? 10 : 18);
        Station.Padding = new(ActualWidth < 650 ? 12 : 24, tight ? 6 : compact ? 8 : 12, ActualWidth < 650 ? 12 : 24, tight ? 6 : compact ? 8 : 12);
        ActivityPanel.Margin = new(ActualWidth < 650 ? 12 : 28, tight ? 8 : compact ? 10 : 18, 12, tight ? 6 : compact ? 8 : 16);
        DetailsButton.MinHeight = compact ? 28 : 34; DetailsButton.Padding = new(12, compact ? 4 : 8, 12, compact ? 4 : 8);
        PlanButton.Visibility = Model.IsBusy || ActualWidth < 760 ? Visibility.Collapsed : Visibility.Visible;
        PlanButton.MinHeight = compact ? 28 : 34; PlanButton.Padding = DetailsButton.Padding;
        RefreshStepPage();
        RefreshDetails();
    }
    private void TurnStepPage(object sender, RoutedEventArgs args)
    {
        _stepPage = (sender as FrameworkElement)?.Tag as string == "-1" ? 0 : 1; RefreshStepPage();
    }
    private void RefreshStepPage()
    {
        if (StepList is null || Model is null) { return; }
        var paged = ActualHeight < 330 || Model.IsBusy && ActualHeight < 390;
        StepPager.Visibility = paged ? Visibility.Visible : Visibility.Collapsed;
        var visible = paged ? Model.Steps.Skip(_stepPage * 2).Take(2).ToArray() : Model.Steps.ToArray();
        if (!StepList.Items.Cast<WindowsRefreshStep>().SequenceEqual(visible)) { StepList.ItemsSource = paged ? visible : Model.Steps; }
        StepPageLabel.Text = (_stepPage + 1).ToString(System.Globalization.CultureInfo.CurrentCulture) + "/2";
        PreviousSteps.IsEnabled = _stepPage > 0; NextSteps.IsEnabled = _stepPage < 1;
        AutomationProperties.SetName(PreviousSteps, WindowsRefreshViewModel.Text("Hai bước trước", "Previous two steps"));
        AutomationProperties.SetName(NextSteps, WindowsRefreshViewModel.Text("Hai bước tiếp", "Next two steps"));
    }
    private async void OpenDetails(object sender, RoutedEventArgs args)
    {
        _recoveryReview = false; UpdateOverlayLabels();
        _reader.SetText(Model.Details + _toolDetails); Workspace.IsEnabled = false;
        DetailsOverlay.Visibility = Visibility.Visible; RefreshDetails(); CloseDetailsButton.Focus();
        if (!_loadHistory || Window.GetWindow(this) is null || Model.IsBusy || Model.Operation is not { } operation || operation == Guid.Empty) { return; }
        var generation = Model.Generation;
        string details;
        try { details = await Task.Run(() => WindowsRefresh.ReadDetails(operation)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
        { details = WindowsRefreshViewModel.Text("Chưa đọc được nhật ký công cụ của lượt này.", "Tool history for this run could not be read."); }
        if (generation != Model.Generation || Model.Operation != operation || _recoveryReview || DetailsOverlay.Visibility != Visibility.Visible) { return; }
        _toolDetails = details.Length == 0 ? "" : "\n\n" + details;
        _reader.SetText(Model.Details + _toolDetails); RefreshDetails();
    }
    private void CloseDetails(object sender, RoutedEventArgs args)
    {
        var recovery = _recoveryReview; _recoveryReview = false;
        DetailsOverlay.Visibility = Visibility.Collapsed; Workspace.IsEnabled = true;
        (recovery ? RunButton : DetailsButton).Focus();
    }
    internal static string RecoveryReviewText => WindowsRefreshViewModel.Text(
        "Windows có thể cài lại phiên bản hiện tại qua Windows Update, giữ ứng dụng, tệp và cài đặt.\n\nCần kết nối Internet, nguồn điện và khởi động lại. Một số máy do cơ quan quản lý hoặc bản Windows cũ có thể chưa có tùy chọn này.\n\nTrong Phục hồi, chọn đúng mục “Khắc phục sự cố bằng Windows Update / Fix problems using Windows Update”, rồi “Cài đặt lại ngay / Reinstall now”.\n\n“Mở phục hồi Windows” mở trang để bạn xác nhận việc cài lại. “Kiểm tra lại” chuẩn bị lượt mới; sau đó bấm “Kiểm tra và bảo trì” để bắt đầu.",
        "Windows can reinstall the current version through Windows Update while keeping your apps, files and settings.\n\nAn Internet connection, power and a restart are required. This option may be unavailable on managed devices or older Windows versions.\n\nIn Recovery, select “Fix problems using Windows Update”, then “Reinstall now”.\n\n“Open Windows recovery” opens the page where you confirm reinstallation. “Check again” prepares a fresh run; then press “Check and maintain” to start.");
    internal void ReviewRecovery()
    {
        if (!Model.CheckRecoveryAdmission(Model.Generation)) { return; }
        _reviewGeneration = Model.Generation; _recoveryReview = true; _recoveryReviewed = false;
        _reader.SetText(RecoveryReviewText); Workspace.IsEnabled = false; DetailsOverlay.Visibility = Visibility.Visible;
        UpdateOverlayLabels(); RefreshDetails(); CloseDetailsButton.Focus();
    }
    private void UpdateOverlayLabels()
    {
        OverlayTitle.Text = _recoveryReview ? WindowsRefreshViewModel.Text("Phục hồi sâu bằng Windows Update", "Deep recovery through Windows Update") : Model.DetailsLabel;
        OpenRecoveryButton.Content = WindowsRefreshViewModel.Text("Mở phục hồi Windows", "Open Windows recovery");
        RecoveryRetryButton.Content = WindowsRefreshViewModel.Text("Kiểm tra lại", "Check again");
        RecoveryActions.Visibility = _recoveryReview ? Visibility.Visible : Visibility.Collapsed;
        ChooseSourceButton.Content = WindowsRefreshViewModel.Text("Nguồn sửa", "Repair source");
        ChooseSourceButton.Visibility = Model.CanChooseSource ? Visibility.Visible : Visibility.Collapsed;
        FollowupButton.Content = WindowsRefreshViewModel.Text("Xử lý tiếp", "Next step");
        FollowupButton.Visibility = !_recoveryReview && Model.CanFollowup && _followup is not null ? Visibility.Visible : Visibility.Collapsed;
        DetailsPlanButton.Visibility = _recoveryReview ? Visibility.Collapsed : Visibility.Visible;
        ManualToolsButton.Content = WindowsRefreshViewModel.Text("Công cụ", "Tools");
        ManualToolsButton.Visibility = !_recoveryReview && _toolsOpen is not null ? Visibility.Visible : Visibility.Collapsed;
    }
    private void OpenManualTools(object sender, RoutedEventArgs args)
    {
        if (Model.IsBusy || _admission() is not null || _toolsOpen is null) { return; }
        CloseDetails(sender, args); _toolsOpen();
    }
    private void UpdatePlanLabels()
    {
        DetailsPlanButton.Content = WindowsRefreshViewModel.Text("Phạm vi", "Scope");
        PlanTitle.Text = WindowsRefreshViewModel.Text("Windows + mục đang gặp lỗi", "Windows + affected areas");
        PlanBack.Content = Model.CloseLabel;
        NetworkLabel.Text = WindowsRefreshViewModel.Text("Website lỗi · làm mới cache DNS, giữ cấu hình mạng", "Website issue · refresh DNS cache, keep settings");
        StoreLabel.Text = WindowsRefreshViewModel.Text("Store lỗi · xử lý cache, có thể mở Store/dùng Internet", "Store issue · reset cache, may open Store/use Internet");
        PolicyLabel.Text = WindowsRefreshViewModel.Text("Chính sách · chỉ đọc kết quả áp dụng, không sửa", "Policies · read applied results, no changes");
        PlanNote.Text = WindowsRefreshViewModel.Text("Windows luôn được kiểm tra; chỉ dùng lựa chọn cho lượt này. Báo cáo chính sách có thể chứa tài khoản/miền, chỉ giữ trong phiên, không lưu/gửi. Quay lại rồi bấm Kiểm tra và bảo trì.",
            "Windows is always checked; selections apply to this run only. Policy output may identify accounts/domains; kept in this session, never saved/sent. Go back, then press Check and maintain.");
        if (Model.HasBundle)
        {
            PlanTitle.Text = WindowsRefreshViewModel.Text("Phạm vi lượt này", "This run");
            NetworkLabel.Text = WindowsRefreshViewModel.Text("Làm mới cache DNS · giữ cấu hình mạng", "Flush DNS cache · keep network settings");
            UpdateSection.Text = WindowsRefreshViewModel.Text("Windows Update và ổ đĩa", "Windows Update and disk");
            ConnectionSection.Text = WindowsRefreshViewModel.Text("Chính sách và mạng", "Policies and network");
            ThumbnailsLabel.Text = WindowsRefreshViewModel.Text("Xóa cache ảnh thu nhỏ cũ · Explorer sẽ tạo lại", "Delete old thumbnails · Explorer will rebuild them");
            AutomationProperties.SetName(ThumbnailsChoice, ThumbnailsLabel.Text);
            DirectXLabel.Text = WindowsRefreshViewModel.Text("Xóa shader DirectX cũ · game có thể khựng khi tạo lại", "Clear older DirectX shaders · rebuilding can cause stutter");
            AutomationProperties.SetName(DirectXChoice, DirectXLabel.Text);
            ReportsLabel.Text = WindowsRefreshViewModel.Text("Xóa báo cáo lỗi ứng dụng đã lưu từ 30 ngày", "Delete archived app error reports older than 30 days");
            AutomationProperties.SetName(ReportsChoice, ReportsLabel.Text);
            DumpsLabel.Text = WindowsRefreshViewModel.Text("Xóa crash dump tài khoản từ 30 ngày · mất dữ liệu điều tra", "Delete account crash dumps older than 30 days · removes diagnostic evidence");
            AutomationProperties.SetName(DumpsChoice, DumpsLabel.Text);
            OtherBinsLabel.Text = WindowsRefreshViewModel.Text("Dọn vĩnh viễn Thùng rác các ổ cố định khác · xác nhận từng ổ", "Empty other fixed drives’ Recycle Bins permanently · confirm each drive");
            AutomationProperties.SetName(OtherBinsChoice, OtherBinsLabel.Text);
            UpdateRepairLabel.Text = WindowsRefreshViewModel.Text("Khi có lỗi tải gần đây, thử khởi động dịch vụ cần thiết, dọn cache phân phối và quét lại qua mạng", "For recent download errors, try starting required services, clear delivery cache and rescan online");
            AutomationProperties.SetName(UpdateRepairChoice, UpdateRepairLabel.Text);
            OnlineScanLabel.Text = WindowsRefreshViewModel.Text("Quét NTFS trực tuyến · Windows có thể tự sửa", "Scan NTFS online · Windows may repair errors");
            AutomationProperties.SetName(OnlineScanChoice, OnlineScanLabel.Text);
            ScheduleLabel.Text = WindowsRefreshViewModel.Text("Nếu ổ Windows còn lỗi, đặt lịch kiểm tra và sửa khi khởi động · không tự khởi động lại", "If Windows marks the volume dirty, schedule a boot check and repair · no forced restart");
            AutomationProperties.SetName(ScheduleChoice, ScheduleLabel.Text);
            TempSection.Text = WindowsRefreshViewModel.Text("Dọn dẹp", "Cleanup");
            AllTempSection.Text = WindowsRefreshViewModel.Text("Tùy chọn · không hoàn tác", "Optional · cannot be undone");
            PlanNote.Text = WindowsRefreshViewModel.Text("DISM và SFC tự sửa khi phát hiện lỗi. Báo cáo chính sách chỉ xem trong phiên. Chọn xong, quay lại và bấm Chạy làm mới.", "DISM and SFC repair detected issues. Policy results stay in this session. Go back and select Run refresh.");
            TempLabel.Text = WindowsRefreshViewModel.Text("Dọn Temp cũ · .tmp, .temp, .cache từ 7 ngày", "Old Temp · .tmp, .temp, .cache at least 7 days old");
            AutomationProperties.SetName(TempChoice, TempLabel.Text);
            AllTempLabel.Text = WindowsRefreshViewModel.Text("Toàn bộ Temp đủ quyền · gồm tệp mới và thư mục rỗng. Đóng ứng dụng trước.", "All Temp · includes recent files and empty folders. Close apps first.");
            AutomationProperties.SetName(AllTempChoice, AllTempLabel.Text);
            RecentLabel.Text = WindowsRefreshViewModel.Text("Xóa lối tắt Recent · giữ tệp gốc và mục ghim", "Remove Recent shortcuts · keep originals and pinned items");
            AutomationProperties.SetName(RecentChoice, RecentLabel.Text);
            BinLabel.Text = WindowsRefreshViewModel.Text("Dọn vĩnh viễn Thùng rác ổ Windows · Windows sẽ hỏi lại", "Empty Windows drive Recycle Bin permanently · Windows will confirm");
            AutomationProperties.SetName(BinChoice, BinLabel.Text);
            DeliveryLabel.Text = WindowsRefreshViewModel.Text("Dọn cache phân phối cập nhật · có thể cần tải lại", "Clear Delivery Optimization cache · may require downloads");
            AutomationProperties.SetName(DeliveryChoice, DeliveryLabel.Text);
            VolumeLabel.Text = WindowsRefreshViewModel.Text("CHKDSK · kiểm tra ổ Windows ở chế độ chỉ đọc", "CHKDSK · read-only Windows volume check");
            AutomationProperties.SetName(VolumeChoice, VolumeLabel.Text);
            GroupPolicyLabel.Text = WindowsRefreshViewModel.Text("Áp dụng lại chính sách máy và tài khoản · có thể đổi thiết lập", "Reapply computer and user policies · settings may change");
            AutomationProperties.SetName(GroupPolicyChoice, GroupPolicyLabel.Text);
            WinsockLabel.Text = WindowsRefreshViewModel.Text("Đặt lại Winsock · có thể ngắt VPN, cần khởi động lại", "Reset Winsock · VPN may disconnect, restart required");
            AutomationProperties.SetName(WinsockChoice, WinsockLabel.Text);
            IpLabel.Text = WindowsRefreshViewModel.Text("Đặt lại TCP/IP · có thể mất IP tĩnh và kết nối, cần khởi động lại", "Reset TCP/IP · may lose static IP and connectivity, restart required");
            AutomationProperties.SetName(IpChoice, IpLabel.Text);
        }
        AutomationProperties.SetName(NetworkChoice, NetworkLabel.Text); AutomationProperties.SetName(StoreChoice, StoreLabel.Text); AutomationProperties.SetName(PolicyChoice, PolicyLabel.Text);
    }
    private void OpenPlan(object sender, RoutedEventArgs args)
    {
        if (!Model.CanChoosePlan || _recoveryReview) { return; }
        UpdatePlanLabels(); Workspace.IsEnabled = false; PlanOverlay.Visibility = Visibility.Visible; PlanBack.Focus();
    }
    private void ClosePlan(object sender, RoutedEventArgs args)
    {
        PlanOverlay.Visibility = Visibility.Collapsed; Workspace.IsEnabled = DetailsOverlay.Visibility != Visibility.Visible;
        (DetailsOverlay.Visibility == Visibility.Visible ? DetailsPlanButton : PlanButton.IsVisible ? PlanButton : DetailsButton).Focus();
    }
    private void OpenFollowup(object sender, RoutedEventArgs args)
    {
        if (!Model.CanFollowup || _admission() is not null) { return; }
        CloseDetails(sender, args); _followup?.Invoke();
    }
    private void ChooseSource(object sender, RoutedEventArgs args)
    {
        if (!Model.CanChooseSource || _admission() is not null) { return; }
        _selectedSource = null; SourceIndex.SelectedIndex = 0; SourceConsent.IsChecked = false;
        SourceTitle.Text = WindowsRefreshViewModel.Text("Nguồn Windows dự phòng", "Windows repair source");
        SourceBack.Content = Model.CloseLabel;
        SourceBrowse.Content = WindowsRefreshViewModel.Text("Chọn install.wim…", "Choose install.wim…");
        SourcePath.Text = WindowsRefreshViewModel.Text("ISO chính thức đã gắn ổ chỉ đọc", "Official ISO mounted as read-only media");
        SourceIndexLabel.Text = WindowsRefreshViewModel.Text("Index của edition Windows", "Windows edition index");
        SourceConsentText.Text = WindowsRefreshViewModel.Text("Tôi lấy bộ cài từ Microsoft. App chỉ kiểm tra tương thích; cho phép sửa nếu phù hợp, không có hoàn tác.",
            "I obtained the media from Microsoft. The app checks compatibility only; allow repair if compatible, with no undo.");
        SourceRun.Content = WindowsRefreshViewModel.Text("Kiểm tra nguồn và sửa", "Check source and repair");
        SourceOverlay.Visibility = Visibility.Visible; SourceBack.Focus(); UpdateSourceAdmission();
    }
    private void CloseSource(object sender, RoutedEventArgs args)
    { SourceOverlay.Visibility = Visibility.Collapsed; _selectedSource = null; ChooseSourceButton.Focus(); }
    private void BrowseSource(object sender, RoutedEventArgs args)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Windows installation image (install.wim)|install.wim", CheckFileExists = true, Multiselect = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) { return; }
        _selectedSource = dialog.FileName; SourcePath.Text = dialog.FileName; UpdateSourceAdmission();
    }
    private void SourceSelectionChanged(object sender, SelectionChangedEventArgs args) => UpdateSourceAdmission();
    private void SourceConsentChanged(object sender, RoutedEventArgs args) => UpdateSourceAdmission();
    private void UpdateSourceAdmission()
    {
        if (SourceRun is null) { return; }
        SourceRun.IsEnabled = _selectedSource is not null && SourceIndex.SelectedItem is int && SourceConsent.IsChecked == true && !Model.IsBusy;
    }
    private async void RunSource(object sender, RoutedEventArgs args)
    {
        if (!SourceRun.IsEnabled || _selectedSource is null || SourceIndex.SelectedItem is not int index || _admission() is not null) { return; }
        var choice = new RepairSourceChoice(_selectedSource, index);
        try { WindowsRepairSource.ValidateChoice(choice); }
        catch (IOException)
        {
            SourceOverlay.Visibility = Visibility.Collapsed; _recoveryReview = false; UpdateOverlayLabels();
            _reader.SetText(WindowsRefreshViewModel.Text("Chọn sources\\install.wim trên ISO Windows chính thức đã gắn ổ chỉ đọc. Chưa hỗ trợ ESD, WIM rời, ổ mạng hoặc ảnh tự tạo. Không có thao tác sửa nào được bắt đầu.",
                "Choose sources\\install.wim on mounted, read-only official Windows media. ESD, standalone WIM, network paths and custom images are not supported. No repair was started.")); RefreshDetails(); return;
        }
        SourceOverlay.Visibility = Visibility.Collapsed; _recoveryReview = false; CloseDetails(sender, args);
        await Model.RunSourceAsync(choice);
    }
    private void PrepareRetry(object sender, RoutedEventArgs args) => PrepareRecoveryRetry();
    internal void PrepareRecoveryRetry()
    {
        if (_openingRecovery || !_recoveryReview || !Model.PrepareRecoveryRetry(_reviewGeneration)) { return; }
        _toolDetails = ""; _stepPage = 0; RefreshStepPage(); CloseDetails(this, new RoutedEventArgs());
    }
    private async void AcceptRecovery(object sender, RoutedEventArgs args) => await OpenReviewedRecoveryAsync();
    internal async Task OpenReviewedRecoveryAsync()
    {
        if (_openingRecovery || !_recoveryReview || !_recoveryReviewed || _openRecovery is null || !Model.CheckRecoveryAdmission(_reviewGeneration)) { return; }
        _openingRecovery = true; OpenRecoveryButton.IsEnabled = false;
        try { await _openRecovery(); CloseDetails(this, new RoutedEventArgs()); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _recoveryReview = false; UpdateOverlayLabels();
            _reader.SetText(WindowsRefreshViewModel.Text("Chưa mở được Phục hồi Windows. Bạn có thể mở Cài đặt → Hệ thống → Phục hồi.", "Windows Recovery settings could not be opened. Open Settings → System → Recovery.")); RefreshDetails();
        }
        finally { _openingRecovery = false; }
    }
    private void DetailsSizeChanged(object sender, SizeChangedEventArgs args) => RefreshDetails();
    private void TurnPage(object sender, RoutedEventArgs args)
    { _reader.Move((sender as FrameworkElement)?.Tag as string == "-1" ? -1 : 1); RefreshDetails(false); }
    private void RefreshDetails(bool resize = true)
    {
        if (DetailText is null || DetailsOverlay.Visibility != Visibility.Visible) { return; }
        if (resize) { _reader.Resize(DetailText.ActualWidth, DetailText.ActualHeight, VisualTreeHelper.GetDpi(this).PixelsPerDip); }
        DetailText.Text = _reader.Text; PreviousPage.IsEnabled = _reader.HasPrevious; NextPage.IsEnabled = _reader.HasNext;
        _recoveryReviewed |= _recoveryReview && !_reader.HasNext;
        OpenRecoveryButton.IsEnabled = _recoveryReviewed && _openRecovery is not null && !_openingRecovery;
        RecoveryRetryButton.IsEnabled = !_openingRecovery;
        PageLabel.Text = WindowsRefreshViewModel.Text("Trang ", "Page ") + (_reader.Index + 1).ToString(System.Globalization.CultureInfo.CurrentCulture);
    }
    private void FrameKeyDown(object sender, KeyEventArgs args)
    {
        if (args.Key == Key.Escape && PlanOverlay.Visibility == Visibility.Visible)
        { ClosePlan(sender, args); args.Handled = true; return; }
        if (args.Key == Key.Escape && SourceOverlay.Visibility == Visibility.Visible)
        { CloseSource(sender, args); args.Handled = true; return; }
        if (args.Key == Key.Escape && DetailsOverlay.Visibility == Visibility.Visible)
        { CloseDetails(sender, args); args.Handled = true; }
    }
}

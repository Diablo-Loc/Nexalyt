using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nexalyt.Desktop;

// Only viewport presentation. All inspection, consent scopes and executors remain in the model.
public partial class MaintenanceView
{
    private readonly string[] _sections = ["Dọn dẹp", "Khởi động", "Làm mới Windows"];
    private int _cleanupPage, _appsPage, _refreshPage;
    private int _cleanupRows = 6, _appsRows = 8, _refreshRows = 4;
    private static readonly StartupCategory[] DeepStartupSources = [StartupCategory.Explorer, StartupCategory.Winlogon, StartupCategory.AppInit, StartupCategory.ImageHijack, StartupCategory.ActiveSetup, StartupCategory.BootExecute, StartupCategory.AppCertDlls, StartupCategory.Lsa, StartupCategory.PrintMonitor, StartupCategory.Driver];
    private int _startupGroup;
    private string _appsSortKey = "Name";
    private bool _appsSortDescending;
    private bool _frameReady, _updatingPages, _updateQueued;
    private readonly MaintenanceTextPages _reader = new();
    private TaskCompletionSource<bool>? _reviewCompletion;
    private bool _reviewCanAccept;
    private Visibility _reviewReturnConfiguration = Visibility.Collapsed;
    private Visibility _reviewReturnRepair = Visibility.Collapsed;
    private IInputElement? _configurationOpener, _repairToolsOpener, _reviewOpener;
    private void ConfigureFrame()
    {
        WideSections.ItemsSource = _sections; CompactSections.ItemsSource = _sections;
        _frameReady = true; WideSections.SelectedIndex = CompactSections.SelectedIndex = Sections.SelectedIndex = 0;
        ReviewPageText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Text") { Source = _reader, Mode = System.Windows.Data.BindingMode.OneWay });
        _model.PropertyChanged += FrameModelChanged;
        Loaded += (_, _) => { _model.PropertyChanged -= FrameModelChanged; _model.PropertyChanged += FrameModelChanged; QueueFrame(); };
        Loaded += (_, _) => { AdministrationSession.Changed -= AdministrationChanged; AdministrationSession.Changed += AdministrationChanged; AdministrationChanged(); };
        Unloaded += (_, _) => AdministrationSession.Changed -= AdministrationChanged;
        Unloaded += (_, _) => { RetireAppIcons(); _model.PropertyChanged -= FrameModelChanged; FinishReview(false); FinishFileReview(null); };
        RefreshFrame();
    }
    private void FrameModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MaintenanceViewModel.CanManage) && _model.CanManage && _appsReadWaiting) { QueueAppsRead(); }
        if (args.PropertyName is nameof(MaintenanceViewModel.StartupItems) or nameof(MaintenanceViewModel.InstalledApplications)) { _appsPage = 0; }
        if (args.PropertyName == nameof(MaintenanceViewModel.AutoExpertOptions) && ConfigOverlay.Visibility == Visibility.Visible) { UpdateConfigPage(); }
        QueueFrame();
    }
    private void QueueFrame()
    {
        if (!_frameReady || _updateQueued || Dispatcher.HasShutdownStarted) { return; }
        _updateQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { _updateQueued = false; RefreshFrame(); });
    }
    private void FrameChanged(object sender, SizeChangedEventArgs args) => QueueFrame();
    private void ListsChanged(object sender, SizeChangedEventArgs args) => QueueFrame();
    private void RefreshFrame()
    {
        if (!_frameReady || _updatingPages) { return; }
        _updatingPages = true;
        try
        {
            var narrow = ActualWidth < 760;
            var shortFrame = ActualHeight < 420;
            MaintenanceHeading.Margin = new Thickness(0, 0, 0, shortFrame ? 2 : 10);
            MaintenanceNavRow.Margin = new Thickness(0, 0, 0, shortFrame ? 4 : 12);
            CompactSections.Height = shortFrame ? 26 : 34;
            PageHeading.FontSize = shortFrame ? 20 : 23;
            MaintenanceHistory.MinHeight = shortFrame ? 28 : 32;
            ManagementAccess.MinHeight = ManagementAccess.Height = shortFrame ? 28 : 32;
            ManagementAccess.Padding = shortFrame ? new Thickness(6, 3, 6, 3) : new Thickness(8, 5, 8, 5);
            MaintenanceHistory.Padding = new Thickness(shortFrame ? 10 : 12, shortFrame ? 4 : 7, shortFrame ? 10 : 12, shortFrame ? 4 : 7);
            ActiveOperationStrip.Padding = new Thickness(8, shortFrame ? 2 : 5, 8, shortFrame ? 2 : 5);
            CleanupToolbar.Visibility = _model.IsWorking ? Visibility.Collapsed : Visibility.Visible;
            CleanupGate.Visibility = ActualHeight < 410 ? Visibility.Collapsed : Visibility.Visible;
            RepairResultCard.Padding = new Thickness(ActualHeight < 410 ? 8 : 16);
            WideSections.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            CompactSections.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
            PageHeading.Text = UiText.Translate(ActualWidth < 560 ? "Bảo trì" : "Bảo trì hệ thống");
            var detail = ActualWidth >= 920 && CleanerLayout.ActualHeight >= 280;
            CleanerOptions.Visibility = detail ? Visibility.Visible : Visibility.Collapsed;
            CleanupDetailColumn.Width = new GridLength(detail ? .65 : 0, GridUnitType.Star);
            _cleanupRows = Math.Clamp((int)((CleanerLayout.ActualHeight - 40) / 52), 1, _model.CleanupGroups.Count);
            CleanerFilePanel.Height = Math.Max(0, Math.Min(CleanerLayout.ActualHeight, _cleanupRows * 52 + 40));
            _cleanupPage = ClampPage(_cleanupPage, _model.CleanupGroups.Count, _cleanupRows);
            var cleanup = _model.CleanupGroups.Skip(_cleanupPage * _cleanupRows).Take(_cleanupRows).ToArray();
            if (!CleanupGroupList.Items.Cast<CleanupGroup>().SequenceEqual(cleanup)) { CleanupGroupList.ItemsSource = cleanup; }
            if (!cleanup.Contains(_model.CleanupSelected) && cleanup.Length > 0) { _model.CleanupSelected = cleanup[0]; }
            CleanupGroupList.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, _model.CleanupSelected);
            SetPager(CleanupPagePosition, CleanupPageBack, CleanupPageNext, _cleanupPage, _model.CleanupGroups.Count, _cleanupRows);
            // Hidden tabs do not filter or sort their inventories on unrelated progress updates.
            if (Sections.SelectedIndex == 1)
            {
            AppsSummary.Visibility = _model.IsWorking && ActualHeight < 360 ? Visibility.Collapsed : Visibility.Visible;
            var compactApps = ActualHeight < 420;
            StartupGroups.Visibility = ActualWidth >= 920 ? Visibility.Visible : Visibility.Collapsed;
            CompactStartupGroups.Visibility = ActualWidth >= 920 ? Visibility.Collapsed : Visibility.Visible;
            StartupGroups.SelectedIndex = CompactStartupGroups.SelectedIndex = _startupGroup;
            StartupSources.Visibility = _startupGroup == 2 ? Visibility.Visible : Visibility.Collapsed;
            StartupSourceColumn.Width = new GridLength(_startupGroup == 2 ? (ActualWidth < 760 ? 160 : 190) : 0);
            AppsSort.Visibility = _startupGroup == 2 && ActualWidth < 760 ? Visibility.Collapsed : Visibility.Visible;
            AppsSearch.Height = compactApps ? 26 : 34; AppsSearch.Padding = compactApps ? new Thickness(0, 3, 8, 2) : new Thickness(0, 6, 8, 4); AppsSearchLayout.Margin = new Thickness(0, 0, 0, compactApps ? 5 : 10);
            AppsSort.Height = AppsSearch.Height;
            AppsDetailColumn.Width = new GridLength(0);
            AppsActionPanel.Visibility = _model.IsWorking && ActualHeight < 360 ? Visibility.Collapsed : Visibility.Visible;
            // Reserve the same geometry before/after selection. Otherwise a last-row
            // selection can change page capacity, discard its container and reload icons.
            AppsActionPanel.Height = compactApps ? 56 : 84;
            AppsActionPanel.Padding = compactApps ? new Thickness(6) : new Thickness(14, 10, 14, 10);
            AppsSelectionHeading.Visibility = Visibility.Visible;
            AppsActions.Orientation = Orientation.Horizontal;
            foreach (var button in AppsActions.Children.OfType<Button>()) { button.Margin = new Thickness(0, 0, 8, 0); }
            const int columns = 1;
            var narrowRows = AppsListHost.ActualWidth < 760;
            var headerHeight = compactApps ? 0 : 26;
            StartupColumnHeaders.Visibility = compactApps ? Visibility.Collapsed : Visibility.Visible;
            StartupCards.Margin = new Thickness(0, headerHeight, 0, 0);
            var cardHeight = compactApps ? 52d : 60d;
            var availableRows = Math.Max(0, AppsListHost.ActualHeight - headerHeight);
            _appsRows = Math.Clamp((int)(availableRows / cardHeight), 1, 18);
            StartupCards.Tag = columns;
            StartupCards.FontSize = narrowRows ? 12 : 13;
            StartupColumnHeaders.Children[1].Visibility = narrowRows ? Visibility.Collapsed : Visibility.Visible;
            StartupColumnHeaders.ColumnDefinitions[1].Width = new GridLength(narrowRows ? 0 : 190);
            StartupColumnHeaders.ColumnDefinitions[2].Width = new GridLength(narrowRows ? 115 : 135);

            var query = AppsSearch.Text.Trim();
            var startupSource = SortAppRows(_model.StartupItems.Where(row => !MaintenanceViewModel.IsStartupSourceIssue(row) &&
                (row.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || row.Publisher.Contains(query, StringComparison.OrdinalIgnoreCase) || row.Source.Contains(query, StringComparison.OrdinalIgnoreCase)) &&
                MatchesStartupGroup(row, _startupGroup) && (_startupGroup != 2 || MatchesStartupSource(row, StartupSources.SelectedIndex))), row => _appsSortKey switch { "State" => UiText.Translate(row.State), "Publisher" => row.Publisher, _ => row.Name });
            var total = startupSource.Length;
            _appsPage = ClampPage(_appsPage, total, _appsRows);
            var visibleCount = Math.Min(_appsRows, Math.Max(0, total - _appsPage * _appsRows));
            var filledRows = Math.Max(1, (visibleCount + columns - 1) / columns);
            StartupCards.Height = Math.Min(availableRows, filledRows * cardHeight);
            var rows = startupSource.Skip(_appsPage * _appsRows).Take(_appsRows).ToArray();
            if (_model.SelectedStartup is { } selectedStartup && !rows.Contains(selectedStartup)) { _model.SelectedStartup = null; }
            if (!StartupCards.Items.Cast<StartupItem>().SequenceEqual(rows)) { RetireAppIcons(); StartupCards.ItemsSource = rows; }
            AppsEmptyText.Visibility = total == 0 ? Visibility.Visible : Visibility.Collapsed;
            AppsEmptyText.Text = query.Length > 0 || _startupGroup == 2 && StartupSources.SelectedIndex > 0 ? UiText.Translate("Không tìm thấy mục phù hợp") : UiText.Translate("Nhóm này chưa có mục. Xem phạm vi quét để biết nguồn chưa đọc đủ.");
            string Display(string? value) => MaintenanceTextPages.EncodeForDisplay(value ?? "", out _);
            var selectedName = _model.SelectedStartup?.Name;
            object? selectedMetadata = _model.SelectedStartup;
            AppsSelectionHeading.DataContext = selectedMetadata;
            AppsSelectionPlaceholder.Visibility = selectedName is null ? Visibility.Visible : Visibility.Collapsed;
            AppsSelectionPlaceholder.Text = UiText.Translate(_model.StartupOutcome.Length == 0 ? "Chọn một mục khởi động" : _model.StartupOutcome);
            AppsSelectionPlaceholder.ToolTip = _model.AppsStatus;
            AppsSelectionName.Visibility = selectedName is null ? Visibility.Collapsed : Visibility.Visible;
            AppsSelectionName.ToolTip = Display(selectedName);
            var pages = Math.Max(1, (total + _appsRows - 1) / _appsRows);
            AppsPagePosition.Text = $"{_appsPage + 1} / {pages}";
            AppsPageBack.IsEnabled = _appsPage > 0; AppsPageNext.IsEnabled = _appsPage + 1 < pages;
            AppsPageBack.Visibility = AppsPageNext.Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed;
            AppsPager.Visibility = pages > 1 ? Visibility.Visible : Visibility.Hidden;
            AppsVisibleRange.Text = total == 0 ? "0" : $"{_appsPage * _appsRows + 1}–{_appsPage * _appsRows + visibleCount} / {total}";
            AppsVisibleRange.Visibility = ActualWidth >= 600 ? Visibility.Visible : Visibility.Collapsed;
            AppsActions.Visibility = selectedMetadata is null ? Visibility.Collapsed : Visibility.Visible;
            AppsSelectionPublisher.Visibility = selectedMetadata is null || compactApps ? Visibility.Collapsed : Visibility.Visible;
            StartupSelectionHint.Text = UiText.Translate(_model.StartupOutcome.Length == 0 ? _model.StartupHint : _model.StartupOutcome);
            StartupSelectionHint.ToolTip = _model.AppsStatus;
            StartupSelectionHint.Visibility = selectedMetadata is null || compactApps ? Visibility.Collapsed : Visibility.Visible;
            AppsSummary.Text = UiText.Translate(_startupGroup switch { 0 => "Khi đăng nhập", 1 => "Chạy một lần", _ => "Thành phần hệ thống" }) + " · " + total + " " + UiText.Translate("mục") + (_model.StartupItems.Any(MaintenanceViewModel.IsStartupSourceIssue) ? " · " + UiText.Translate("Có nguồn chưa đọc đủ") : "");
            AppsSummary.ToolTip = _model.AppsStatus;
            AppsSummary.Text += " · " + startupSource.Count(row => row.CanToggle) + " " + UiText.Translate("Có thể bật/tắt");
            if (_model.StartupInventoryStale) { AppsSummary.Text = UiText.Translate("Dữ liệu cũ · chỉ xem"); }
            else if (_model.IsWorking) { AppsSummary.Text = UiText.Translate(_model.AppsStatusLine); }
            }
            // Page capacity follows the viewport, not the height of its current page.
            // A short final page must not change the page size and skip earlier steps.
            var refreshHeight = Math.Max(0, RefreshStepsViewport.ActualHeight - RefreshStepsViewport.Padding.Top - RefreshStepsViewport.Padding.Bottom -
                RefreshStepsViewport.BorderThickness.Top - RefreshStepsViewport.BorderThickness.Bottom);
            _refreshRows = Math.Clamp((int)(refreshHeight / 37), 1, Math.Max(1, _model.AutoSteps.Count));
            _refreshPage = ClampPage(_refreshPage, _model.AutoSteps.Count, _refreshRows);
            var steps = _model.AutoSteps.Skip(_refreshPage * _refreshRows).Take(_refreshRows).ToArray();
            if (!RefreshSteps.Items.Cast<AutoStep>().SequenceEqual(steps)) { RefreshSteps.ItemsSource = steps; }
            SetPager(RefreshPagePosition, RefreshBack, RefreshNext, _refreshPage, _model.AutoSteps.Count, _refreshRows);
            ScanCaption.Text = !_model.CleanupWorking && _model.CleanupGroups.Any(group => group.CurrentPart > 0) ? _model.CleanupCoverageBrief : _model.CleanupCaption;
            CleanupGate.Text = _model.CleanupNotice.StartsWith("Dọn tệp đang khóa", StringComparison.Ordinal) ? "Nhật ký chưa xác minh" : _model.CleanupFeedback;
            ActiveCaption.Text = UiText.Translate(_model.RepairActive ? "Đang chờ công cụ Windows" : "Đang xử lý · có thể dừng giữa các bước");
            RepairBrief.Text = UiText.Translate(_model.RepairActive ? "Đang chờ công cụ Windows." : _model.RepairOutput == "Chưa chạy công cụ Windows." ? "Chưa chạy kiểm tra." : "Đã có kết quả · mở để đọc.");
            if (_fileReviewCompletion is not null) { RefreshFileReview(); }
            UiText.Schedule(this);
        }
        finally { _updatingPages = false; }
    }
    private static int ClampPage(int page, int total, int count) => Math.Clamp(page, 0, Math.Max(0, (total - 1) / count));
    private static void SetPager(TextBlock label, Button back, Button next, int page, int total, int count)
    {
        var pages = Math.Max(1, (total + count - 1) / count);
        label.Text = total == 0 ? "Chưa có mục" : $"{page + 1} / {pages} · {total} mục";
        back.IsEnabled = page > 0; next.IsEnabled = page + 1 < pages;
        back.Visibility = next.Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed;
    }
    private void SectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_frameReady || sender is not ListBox && sender is not ComboBox) { return; }
        var index = sender is ListBox list ? list.SelectedIndex : ((ComboBox)sender).SelectedIndex;
        if (index < 0 || index == Sections.SelectedIndex) { return; } if (index == 2) { ShowAutoMaintenance(); } else { Sections.SelectedIndex = index; } QueueFrame();
    }
    private void BodySectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_frameReady || !ReferenceEquals(args.Source, Sections)) { return; }
        WideSections.SelectedIndex = CompactSections.SelectedIndex = Sections.SelectedIndex; QueueFrame();
    }
    private void CleanupPageTurn(object sender, RoutedEventArgs args) { _cleanupPage += int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture); RefreshFrame(); }
    private void AppsPageTurn(object sender, RoutedEventArgs args) { _appsPage += int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture); RefreshFrame(); }
    private void RefreshPageTurn(object sender, RoutedEventArgs args) { _refreshPage += int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture); RefreshFrame(); }
    private void AppsSearchChanged(object sender, TextChangedEventArgs args) { _appsPage = 0; QueueFrame(); }
    private T[] SortAppRows<T>(IEnumerable<T> rows, Func<T, string> value) =>
        (_appsSortDescending ? rows.OrderByDescending(value, StringComparer.CurrentCultureIgnoreCase) : rows.OrderBy(value, StringComparer.CurrentCultureIgnoreCase)).ToArray();
    private void AppsSortChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_frameReady) { return; }
        _appsSortDescending = AppsSort.SelectedIndex == 1;
        _appsSortKey = AppsSort.SelectedIndex switch { 2 => "Publisher", 3 => "State", _ => "Name" };
        _appsPage = 0; QueueFrame();
    }
    private void ShowCardDetails(object sender, RoutedEventArgs args)
    {
        if (sender is not Button button) { return; }
        if (button.Tag is StartupItem startup && StartupCards.Items.Contains(startup)) { StartupCards.SelectedItem = startup; }
        else { return; }
        ShowAppDetails(sender, args);
    }
    private void StartupSourceChanged(object sender, SelectionChangedEventArgs args) { if (!_frameReady || _updatingPages) { return; } _appsPage = 0; _model.SelectedStartup = null; QueueFrame(); }
    private void StartupGroupChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_frameReady || _updatingPages || !ReferenceEquals(args.Source, sender)) { return; }
        var index = sender is ListBox list ? list.SelectedIndex : ((ComboBox)sender).SelectedIndex;
        if (index < 0 || index == _startupGroup) { return; }
        _startupGroup = index; _appsPage = 0; _model.SelectedStartup = null; QueueFrame();
    }
    internal static bool MatchesStartupGroup(StartupItem row, int index) => StartupCatalog.Describe(row).Group switch
    { StartupGroup.Logon => index == 0, StartupGroup.Once => index == 1, _ => index == 2 };
    internal static bool MatchesStartupSource(StartupItem row, int index) => index switch
    {
        0 => StartupCatalog.Describe(row).Group is StartupGroup.System or StartupGroup.Unclassified,
        >= 1 and <= 10 => StartupCatalog.Describe(row).Category == DeepStartupSources[index - 1],
        11 => StartupCatalog.Describe(row).Group == StartupGroup.Unclassified,
        _ => false
    };
    private void AppSelectionChanged(object sender, SelectionChangedEventArgs args) { if (!_updatingPages) { QueueFrame(); } }
    private void AdministrationChanged()
    {
        if (!Dispatcher.CheckAccess()) { if (!Dispatcher.HasShutdownStarted) { Dispatcher.BeginInvoke(AdministrationChanged); } return; }
        ManagementAccess.Content = UiText.Translate(AdministrationSession.Ready ? "Quản trị sẵn sàng" : "Kết nối quản trị");
        ManagementAccess.ToolTip = UiText.Translate(AdministrationSession.Status);
    }
    private async void ConnectAdministration(object sender, RoutedEventArgs args)
    { await AdministrationSession.ConnectAsync(); AdministrationChanged(); }
    private void CleanupToolChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_frameReady || CleanupTools.SelectedIndex <= 0) { return; }
        var selected = CleanupTools.SelectedIndex; CleanupTools.SelectedIndex = 0;
        if (selected == 1) { OpenDeepStorage(sender, args); } else { OpenPerformance(sender, args); }
    }
    private async void ShowActiveDetails(object sender, RoutedEventArgs args) => await ReadInFrame("Tác vụ đang chạy", _model.ActiveMaintenanceSummary + "\n\nDừng an toàn chỉ áp dụng giữa các bước; không cưỡng bức dừng công cụ Windows đang chạy.");
    private async void ShowCleanupSource(object sender, RoutedEventArgs args)
    {
        var row = _model.CleanupSelected;
        var raw = row.Description + "\n\n" + row.Warning + "\n\n" + row.State + " · " + row.Size + "\n\n" + row.Details;
        await ReadInFrame(row.Label, raw, displayText: () => CleanupText.T(row.Description) + "\n\n" + CleanupText.T(row.Warning) + "\n\n" + CleanupText.T(row.State) + " · " + CleanupText.T(row.Size) + "\n\n" + CleanupText.T("Nhật ký gốc (giữ nguyên)") + "\n" + row.Details);
    }
    private async void ShowCleanupState(object sender, RoutedEventArgs args) => await ReadInFrame("Trạng thái dọn dẹp", _model.CleanupFeedback + "\n\n" + _model.CleanupNotice + "\n\n" + _model.CleanupCoverageDetails(false) + "\n\n" + _model.JournalStatus,
        displayText: () => CleanupText.T(_model.CleanupFeedback) + "\n\n" + CleanupText.T(_model.CleanupNotice) + "\n\n" + _model.CleanupCoverageDetails(true) + "\n\n" + CleanupText.T(_model.JournalStatus));
    private async void ShowCleanupResult(object sender, RoutedEventArgs args) => await ReadInFrame("Kết quả dọn dẹp", _model.CleanupCoverageDetails(false) + "\n\nBáo cáo lượt dọn gần nhất\n\n" + _model.CleanupResultSummary + "\n\n" + _model.CleanupDetails,
        displayText: () => _model.CleanupCoverageDetails(true) + "\n\n" + CleanupText.T("Báo cáo lượt dọn gần nhất") + "\n\n" + (_model.CleanupWorking ? CleanupText.T("Lượt mới đang chạy; đây là kết quả đã hoàn tất gần nhất.") + "\n\n" : "") + _model.CleanupResultDisplay());
    private async void ShowAppDetails(object sender, RoutedEventArgs args)
    {
        var row = _model.SelectedStartup;
        await ReadInFrame("Ứng dụng khởi động", (row?.Name ?? "Chưa chọn mục") + "\n\n" + _model.StartupHint + "\n\n" + _model.StartupDetails,
            displayText: () => (row?.Name ?? UiText.Translate("Chưa chọn mục")) + "\n\n" + UiText.Translate(_model.StartupHint) + "\n\n" + _model.StartupDetails);
    }
    private async void ShowStartupCoverage(object sender, RoutedEventArgs args)
    {
        var gaps = _model.StartupItems.Where(MaintenanceViewModel.IsStartupSourceIssue).ToArray();
        var report = _model.StartupAvailabilityReport() + "\n\n" + _model.AppsStatus + (gaps.Length == 0 ? "" : "\n\n" + string.Join("\n\n", gaps.Take(64).Select(row => row.Source + "\n" + row.State)));
        if (gaps.Length > 64) { report += "\n\n" + UiText.Translate("Còn cảnh báo nguồn khác; tải lại để kiểm tra."); }
        await ReadInFrame("Phạm vi khởi động", report);
    }
    private async void ShowRepairScope(object sender, RoutedEventArgs args) => await ReadInFrame("Phạm vi kiểm tra", _model.SelectedRepair.Name + "\n\n" + _model.SelectedRepair.Description);
    private async void ShowRepairResult(object sender, RoutedEventArgs args) => await ReadInFrame("Kết quả Windows", _model.RepairStatus + "\n\n" + _model.RepairNextStep + "\n\n" + _model.RepairOutput);
    private async void ShowRefreshResult(object sender, RoutedEventArgs args)
    {
        string Report(bool display) => (display ? UiText.Translate(_model.AutoStatus) : _model.AutoStatus) + "\n\n" + _model.BuildAutoReport(display) +
            "\n\n" + (display ? UiText.Translate("Nhật ký gốc (giữ nguyên)") : "Nhật ký gốc (giữ nguyên)") + "\n" + _model.AutoMeasurements + "\n\n" + _model.AutoDetails;
        await ReadInFrame("Kết quả tối ưu", Report(false), displayText: () => Report(true));
    }
    private async void ReviewConfigScope(object sender, RoutedEventArgs args) => await ReadInFrame("Phạm vi đã chọn", _model.BuildAutoDraftSummary(false), displayText: () => _model.BuildAutoDraftSummary(true));
    private void OpenConfiguration(object sender, RoutedEventArgs args)
    { _configurationOpener = sender as IInputElement ?? Keyboard.FocusedElement; WorkSurface.IsEnabled = false; ConfigOverlay.Visibility = Visibility.Visible; ConfigPages.SelectedIndex = 0; UpdateConfigPage(); ConfigOverlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); }
    private void CloseConfiguration(object sender, RoutedEventArgs args)
    { ConfigOverlay.Visibility = Visibility.Collapsed; WorkSurface.IsEnabled = true; RestoreOpener(_configurationOpener); _configurationOpener = null; }
    private int[] ConfigurationPages => _model.AutoExpertOptions ? [0, 1, 2, 3, 4, 5] : [0, 1, 2, 5];
    private void ConfigPageTurn(object sender, RoutedEventArgs args)
    {
        var pages = ConfigurationPages; var index = Array.IndexOf(pages, ConfigPages.SelectedIndex);
        ConfigPages.SelectedIndex = pages[Math.Clamp(Math.Max(0, index) + int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture), 0, pages.Length - 1)]; UpdateConfigPage();
    }
    private void UpdateConfigPage()
    {
        var pages = ConfigurationPages; var index = Array.IndexOf(pages, ConfigPages.SelectedIndex);
        if (index < 0) { ConfigPages.SelectedIndex = pages[^1]; index = pages.Length - 1; }
        ConfigBack.IsEnabled = index > 0; ConfigNext.IsEnabled = index < pages.Length - 1;
        ConfigPosition.Text = $"{index + 1} / {pages.Length}";
        ConfigTitle.Text = "Tùy chỉnh · " + ((TabItem)ConfigPages.SelectedItem).Header; UiText.Schedule(this);
    }
    private void OpenRepairTools(object sender, RoutedEventArgs args) { _repairToolsOpener = sender as IInputElement ?? Keyboard.FocusedElement; WorkSurface.IsEnabled = false; RepairToolsOverlay.Visibility = Visibility.Visible; RepairToolsOverlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); }
    private void CloseRepairTools(object sender, RoutedEventArgs args) { RepairToolsOverlay.Visibility = Visibility.Collapsed; WorkSurface.IsEnabled = ManualWindowsOverlay.Visibility != Visibility.Visible; RestoreOpener(_repairToolsOpener); _repairToolsOpener = null; }
    private void RestoreOpener(IInputElement? opener)
    {
        if (opener is UIElement { IsVisible: true, IsEnabled: true } element && element.Focus()) { return; }
        if (ConfigOverlay.Visibility == Visibility.Visible) { ConfigOverlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); }
        else if (RepairToolsOverlay.Visibility == Visibility.Visible) { RepairToolsOverlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); }
        else if (FileReviewOverlay.Visibility == Visibility.Visible) { FileReviewList.Focus(); }
        else if (ManualWindowsOverlay.Visibility == Visibility.Visible) { ManualWindowsOverlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); }
        else { (WideSections.Visibility == Visibility.Visible ? (UIElement)WideSections : CompactSections).Focus(); }
    }
    private Func<string>? _reviewDisplayText;
    private Task<bool> ReadInFrame(string title, string text, string? confirm = null, bool canAccept = true, Func<string>? displayText = null)
    {
        if (_reviewCompletion is not null) { return Task.FromResult(false); }
        // Callers compose translated authored copy separately from source metadata.
        // Never translate an opaque filename, path or Windows output as a whole.
        var display = displayText?.Invoke();
        _reviewOpener = Keyboard.FocusedElement;
        _reviewCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously); _reviewCanAccept = canAccept;
        _reviewDisplayText = displayText;
        if (displayText is not null) { UiText.Instance.PropertyChanged += ReviewLanguageChanged; }
        _reviewReturnConfiguration = ConfigOverlay.Visibility; _reviewReturnRepair = RepairToolsOverlay.Visibility;
        ConfigOverlay.Visibility = RepairToolsOverlay.Visibility = Visibility.Collapsed; WorkSurface.IsEnabled = false;
        ReviewTitle.Text = title; ReviewConsent.IsChecked = false;
        ReviewConsent.Visibility = confirm is null ? Visibility.Collapsed : Visibility.Visible;
        ReviewAccept.Visibility = confirm is null ? Visibility.Collapsed : Visibility.Visible; ReviewAccept.Content = confirm;
        ReviewOverlay.Visibility = Visibility.Visible; _reader.SetText(text, display); ReviewOverlay.UpdateLayout(); UpdateReview(); ReviewOverlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        return _reviewCompletion.Task;
    }
    private void ReviewLanguageChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(UiText.Language) || _reviewCompletion is null || _reviewDisplayText is null) { return; }
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => ReviewLanguageChanged(sender, args)); return; }
        _reader.SetText(_reader.Source, _reviewDisplayText());
        ReviewConsent.IsChecked = false;
        UpdateReview();
    }
    private void ReviewResized(object sender, SizeChangedEventArgs args) { if (_frameReady && ReviewOverlay.Visibility == Visibility.Visible) { UpdateReview(); } }
    private void UpdateReview()
    {
        var dpi = VisualTreeHelper.GetDpi(ReviewPageText).PixelsPerDip;
        _reader.Resize(ReviewPageHost.ActualWidth, ReviewPageHost.ActualHeight, dpi);
        ReviewPageText.GetBindingExpression(TextBlock.TextProperty)?.UpdateTarget(); ReviewPosition.Text = "Trang " + (_reader.Index + 1);
        ReviewBack.IsEnabled = _reader.HasPrevious; ReviewNext.IsEnabled = _reader.HasNext;
        ReviewAccept.IsEnabled = _reviewCanAccept && ReviewConsent.IsChecked == true;
        UiText.Schedule(this);
    }
    private void ReviewPageTurn(object sender, RoutedEventArgs args) { _reader.Move(int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture)); UpdateReview(); }
    private void CopyReview(object sender, RoutedEventArgs args)
    {
        try { Clipboard.SetText(_reader.Source); }
        catch (System.Runtime.InteropServices.COMException) { ReviewTitle.Text = "Chưa sao chép được · thử lại"; }
    }
    private void ReviewConsentChanged(object sender, RoutedEventArgs args) { if (_frameReady) { ReviewAccept.IsEnabled = _reviewCanAccept && ReviewConsent.IsChecked == true; } }
    private void CloseReview(object sender, RoutedEventArgs args) => FinishReview(false);
    private void AcceptReview(object sender, RoutedEventArgs args) { if (_reviewCanAccept && ReviewConsent.IsChecked == true) { FinishReview(true); } }
    private void FinishReview(bool accepted)
    {
        if (_reviewCompletion is not { } completion) { return; } _reviewCompletion = null;
        UiText.Instance.PropertyChanged -= ReviewLanguageChanged; _reviewDisplayText = null;
        ReviewOverlay.Visibility = Visibility.Collapsed; ConfigOverlay.Visibility = _reviewReturnConfiguration; RepairToolsOverlay.Visibility = _reviewReturnRepair;
        WorkSurface.IsEnabled = ConfigOverlay.Visibility != Visibility.Visible && RepairToolsOverlay.Visibility != Visibility.Visible && ManualWindowsOverlay.Visibility != Visibility.Visible;
        completion.TrySetResult(accepted); RestoreOpener(_reviewOpener); _reviewOpener = null;
    }
    private void FrameKeyDown(object sender, KeyEventArgs args)
    {
        if (args.Key != Key.Escape) { return; }
        if (ReviewOverlay.Visibility == Visibility.Visible) { FinishReview(false); args.Handled = true; }
        else if (FileReviewOverlay.Visibility == Visibility.Visible) { FinishFileReview(null); args.Handled = true; }
        else if (ConfigOverlay.Visibility == Visibility.Visible) { CloseConfiguration(sender, args); args.Handled = true; }
        else if (RepairToolsOverlay.Visibility == Visibility.Visible) { CloseRepairTools(sender, args); args.Handled = true; }
        else if (ManualWindowsOverlay.Visibility == Visibility.Visible) { CloseManualWindows(sender, args); args.Handled = true; }
    }
}

// Lazily measure only the next page. Filename/source text is preserved byte-for-byte in UTF-16.
internal sealed class MaintenanceTextPages
{
    private string _text = ""; private double _width, _height, _dpi = 1;
    private readonly List<int> _starts = [0]; private readonly List<int> _ends = [];
    private readonly TextBlock _measure = new() { FontFamily = new FontFamily("Segoe UI"), FontSize = 13, LineHeight = 20, TextWrapping = TextWrapping.Wrap };
    internal int Index { get; private set; }
    public string Text => Page;
    internal bool HasPrevious => Index > 0;
    internal bool HasNext => End() < _text.Length;
    internal string Page => _text[_starts[Index]..End()];
    internal string Source { get; private set; } = "";
    internal string DisplayText => _text;
    internal bool EncodedUnicode { get; private set; }
    internal void SetText(string text, string? display = null)
    {
        Source = text;
        var rendered = EncodeForDisplay(display ?? text, out var encoded); EncodedUnicode = encoded;
        _text = encoded ? UiText.Translate("Unicode kết hợp quá dài được hiển thị bằng mã. Sao chép để lấy bản gốc.") + "\n\n" + rendered : rendered;
        Reset();
    }
    internal static string EncodeForDisplay(string text, out bool encoded)
    {
        System.Text.StringBuilder? display = null; var elements = StringInfo.GetTextElementEnumerator(text); var previous = 0;
        void Segment(int start, int end)
        {
            if (end - start <= 64) { display?.Append(text, start, end - start); return; }
            if (display is null) { display = new System.Text.StringBuilder(text.Length); display.Append(text, 0, start); }
            for (var index = start; index < end; index++) { display.Append("\\u").Append(((int)text[index]).ToString("X4", CultureInfo.InvariantCulture)); }
        }
        while (elements.MoveNext()) { var next = elements.ElementIndex; if (next > previous) { Segment(previous, next); previous = next; } }
        Segment(previous, text.Length); encoded = display is not null; return display?.ToString() ?? text;
    }
    private void Reset() { Index = 0; _starts.Clear(); _starts.Add(0); _ends.Clear(); }
    internal void Resize(double width, double height, double dpi)
    { width = Math.Max(40, width - 2); height = Math.Max(20, height - 2); if (Math.Abs(width - _width) < .5 && Math.Abs(height - _height) < .5 && dpi == _dpi) { return; } _width = width; _height = height; _dpi = dpi; Reset(); }
    internal void Move(int direction)
    { if (direction < 0 && HasPrevious) { Index--; } else if (direction > 0 && HasNext) { var end = End(); if (_starts.Count == Index + 1) { _starts.Add(end); } Index++; } }
    private int End()
    {
        if (_ends.Count > Index) { return _ends[Index]; }
        var offset = _starts[Index]; if (offset == _text.Length) { _ends.Add(offset); return offset; }
        var budget = Math.Clamp((int)(Math.Max(1, _height / 20) * Math.Max(1, _width / 5) * 2 + 256), 256, 32768);
        var points = new List<int> { 0 }; var elements = StringInfo.GetTextElementEnumerator(_text, offset); var capped = false;
        while (elements.MoveNext())
        {
            var boundary = elements.ElementIndex;
            if (boundary == 0) { continue; } points.Add(boundary);
            if (boundary >= budget) { capped = true; break; }
        }
        if (!capped) { points.Add(_text.Length - offset); }
        var boundaries = points.ToArray(); var candidate = _text.Substring(offset, boundaries[^1]);
        var low = 0; var high = boundaries.Length - 1;
        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            _measure.Text = candidate[..boundaries[mid]]; _measure.Measure(new Size(Math.Max(40, _width), double.PositiveInfinity));
            var measuredHeight = _measure.DesiredSize.Height;
            if (measuredHeight <= Math.Max(20, _height)) { low = mid; } else { high = mid - 1; }
        }
        var length = boundaries[Math.Max(1, low)];
        if (length < candidate.Length) { var newline = candidate.LastIndexOf('\n', length - 1, length); if (newline >= length * .7) { length = newline + 1; } }
        _ends.Add(offset + length); return offset + length;
    }
}

// Encode exceptional metadata only for display; actual identifiers and actions retain their original strings.
public sealed class MaintenanceValueText : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var text = value as string ?? "";
        if (parameter is "publisher" && string.IsNullOrWhiteSpace(text)) { return UiText.Translate("Chưa xác định"); }
        return MaintenanceTextPages.EncodeForDisplay(text, out _);
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => System.Windows.Data.Binding.DoNothing;
}

public sealed class StartupStateText : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => UiText.Translate((value as string) switch { "Đang bật" => "Đang bật", "Đang tắt" => "Đang tắt", "Cấu hình · chỉ xem" => "Cấu hình", "Chạy một lần · chỉ đọc" => "Chạy một lần", _ => "Chưa xác minh" });
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => System.Windows.Data.Binding.DoNothing;
}

public sealed class StartupPresentationText : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is StartupItem row ?
        UiText.Translate(parameter as string == "readonly" ? StartupCatalog.AccessLabel(row) : StartupCatalog.Describe(row).Trigger) : "—";
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => System.Windows.Data.Binding.DoNothing;
}

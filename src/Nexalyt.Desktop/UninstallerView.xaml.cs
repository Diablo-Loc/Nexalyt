using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Nexalyt.Desktop;

public partial class UninstallerView : UserControl
{
    private readonly MaintenanceViewModel _model;
    private readonly Func<CleanerPlan, bool> _confirm;
    private bool _loadedApps;
    private bool _cancelBegin;
    private UninstallLaunch.Plan? _launchPlan;
    private readonly MaintenanceTextPages _launchPages = new();
    private int _wizardStep;
    private bool _compactWizard;
    private readonly List<string> _wizardOutcomes = [];
    private readonly Dictionary<ApplicationIconSource, Task<BitmapSource?>> _icons = [];
    private static readonly SemaphoreSlim IconReaders = new(2);
    private int _iconPending, _iconGeneration;
    private bool InteractionAdmission => Window.GetWindow(this) is not MainWindow { WaitingForMaintenanceClose: true } && Window.GetWindow(this) is not MainWindow { HasActiveBenchmark: true };
    private bool LaunchAdmission => _model.CanUninstallOpen && InteractionAdmission;
    private async Task ShowLaunchReviewAsync()
    {
        if (!LaunchAdmission) { return; }
        var plan = await _model.PreviewUninstallLaunchAsync();
        if (plan is null || !LaunchAdmission || _model.UninstallSelected is not { } app || !UninstallAnalysis.SameEntry(app, plan.Registration.App)) { return; }
        _launchPlan = plan;
        _launchPages.SetText(plan.Registration.App.Store is { } package
            ? plan.Registration.App.Name + "\n" + package.FullName + "\n\nGỡ gói Microsoft Store cho người dùng hiện tại qua Windows. Dữ liệu và thiết lập của ứng dụng có thể bị xóa; Nexalyt không thể hoàn tác việc gỡ. Không gỡ cho tài khoản khác, không xóa tay WindowsApps, không ép khởi động lại. Sau khi xác nhận, chờ Windows hoàn tất rồi kiểm tra sau gỡ.\n\nSHA256: " + plan.BinaryHash
            : plan.Registration.App.Name + "\n" + plan.Registration.App.Publisher + "\n\n" + UiText.Translate("Trình gỡ đã đăng ký:") + "\n" + plan.File + "\n" + plan.Arguments + "\n\n" + UiText.Translate("Trình gỡ của nhà cung cấp có thể mở cửa sổ riêng và hỏi UAC. Có thể xóa dữ liệu ứng dụng; Nexalyt không thể hoàn tác việc gỡ. Không chạy im lặng, không ép khởi động lại. Hoàn tất trình gỡ rồi kiểm tra sau gỡ tại đây.") + "\n\nSHA256: " + plan.BinaryHash);
        LaunchReview.Visibility = Visibility.Visible; UpdateLaunchReview(); LaunchBack.Focus();
    }
    private void LaunchReviewSized(object sender, SizeChangedEventArgs args) => UpdateLaunchReview();
    private void UpdateLaunchReview()
    {
        if (LaunchBody is null || LaunchReview.Visibility != Visibility.Visible) { return; }
        _launchPages.Resize(LaunchBody.ActualWidth, LaunchBody.ActualHeight, System.Windows.Media.VisualTreeHelper.GetDpi(this).PixelsPerDip);
        LaunchBody.Text = _launchPages.Page; LaunchPrevious.IsEnabled = _launchPages.HasPrevious; LaunchNext.IsEnabled = _launchPages.HasNext;
    }
    private void LaunchPage(object sender, RoutedEventArgs args) { _launchPages.Move(ReferenceEquals(sender, LaunchPrevious) ? -1 : 1); UpdateLaunchReview(); }
    private void CancelLaunch(object sender, RoutedEventArgs args) { _launchPlan = null; LaunchReview.Visibility = Visibility.Collapsed; }
    private async void ConfirmLaunch(object sender, RoutedEventArgs args)
    {
        var plan = _launchPlan; CancelLaunch(sender, args);
        if (plan is not null && LaunchAdmission)
        {
            _wizardOutcomes.Clear();
            await _model.ExecuteUninstallLaunchAsync(plan);
            _wizardOutcomes.Add(_model.UninstallStatus);
            if (_model.CanManage) { await _model.ReadUninstallAppsAsync(); }
            if (IsLoaded && InteractionAdmission) { OpenPostUninstall(); }
        }
    }
    private void PageLayoutChanged(object sender, SizeChangedEventArgs args)
    {
        if (AppDetailColumn is null || sender is not Grid grid) { return; }
        var compact = grid.ActualWidth < 690;
        AppDetailColumn.Width = new GridLength(compact ? 0 : grid.ActualWidth < 950 ? 245 : 285);
        var shortFrame = compact && grid.ActualHeight < 440;
        CompactDetailRow.Height = compact && !shortFrame ? new GridLength(190) : new GridLength(0);
        AppDetailPanel.Visibility = shortFrame ? Visibility.Collapsed : Visibility.Visible;
        CompactUninstallAction.Visibility = shortFrame ? Visibility.Visible : Visibility.Collapsed;
        AppListPanel.Padding = new Thickness(shortFrame ? 8 : 12);
        UninstallerViewTable1.RowHeight = shortFrame ? 40 : 58;
        UninstallerViewTable1.ColumnHeaderHeight = shortFrame ? 28 : 34;
        Grid.SetRow(AppDetailPanel, compact ? 1 : 0); Grid.SetColumn(AppDetailPanel, compact ? 0 : 1);
        AppDetailPanel.Margin = compact ? new Thickness(0, 10, 0, 0) : new Thickness(12, 0, 0, 0);
        AppDetailPanel.Padding = new Thickness(shortFrame ? 6 : 18);
        AppActions.Margin = new Thickness(0, shortFrame ? 0 : 12, 0, 0);
        AppActionHint.Visibility = shortFrame ? Visibility.Collapsed : Visibility.Visible;
        if (((Grid)AppDetailPanel.Child).Children[0] is ScrollViewer details) { details.Visibility = shortFrame ? Visibility.Collapsed : Visibility.Visible; }
        InlineFilters.Visibility = grid.ActualWidth < 1050 ? Visibility.Collapsed : Visibility.Visible;
        FilterButton.Visibility = grid.ActualWidth < 1050 ? Visibility.Visible : Visibility.Collapsed;
        UninstallerViewTable1.Columns[1].Visibility = grid.ActualWidth < 850 ? Visibility.Collapsed : Visibility.Visible;
        UninstallerViewTable1.Columns[2].Visibility = grid.ActualWidth < 500 ? Visibility.Collapsed : Visibility.Visible;
        UninstallerViewTable2.Columns[3].Visibility = grid.ActualWidth < 650 ? Visibility.Collapsed : Visibility.Visible;
        _compactWizard = grid.ActualHeight < 440;
        WizardFrame.Padding = new Thickness(_compactWizard ? 10 : 20);
        WizardFrame.Margin = new Thickness(_compactWizard ? 0 : 8);
        ScanNote.Visibility = _compactWizard ? Visibility.Collapsed : Visibility.Visible;
        WizardSteps.Visibility = !_compactWizard && _wizardStep is 1 or 2 ? Visibility.Visible : Visibility.Collapsed;
    }
    internal void OpenPostUninstall()
    {
        ResiduePane.Visibility = Visibility.Visible; ApplicationsPane.IsEnabled = false;
        SetWizardStep(0); WizardStatus.Text = "Chưa có tệp hoặc Registry bị xóa.";
    }
    private void SetWizardStep(int step)
    {
        _wizardStep = step;
        ScanStep.Visibility = step == 0 ? Visibility.Visible : Visibility.Collapsed;
        RegistryStep.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        FilesStep.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        ResultStep.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        WizardTitle.Text = step switch { 1 => "Registry còn lại", 2 => "Tệp còn lại", 3 => "Kết quả kiểm tra & dọn", _ => "Kiểm tra sau gỡ" };
        WizardSteps.Visibility = !_compactWizard && step is 1 or 2 ? Visibility.Visible : Visibility.Collapsed;
        WizardNext.Content = step == 3 ? "Hoàn tất" : step == 1 ? "Tiếp tục · Tệp còn lại" : "Kết thúc lượt kiểm tra";
        WizardNext.Visibility = step == 0 ? Visibility.Collapsed : Visibility.Visible;
        WizardBack.Visibility = step is 2 or 3 ? Visibility.Visible : Visibility.Collapsed;
        WizardBack.Content = step == 3 ? "Kiểm tra lại" : "Quay lại";
        WizardNext.IsEnabled = _model.CanManage; WizardBack.IsEnabled = _model.CanManage;
        if (step == 3) { WizardResult.Text = string.Join("\n\n", _wizardOutcomes.Append(_model.UninstallStatus).Distinct(StringComparer.Ordinal)); }
    }
    private void CloseResidue(object sender, RoutedEventArgs args)
    {
        if (!_model.CanManage) { _model.CancelUninstall(); return; }
        ResiduePane.Visibility = Visibility.Collapsed; ApplicationsPane.IsEnabled = true;
    }
    private async void ScanResidue(object sender, RoutedEventArgs args)
    {
        if (!InteractionAdmission || !_model.CanUninstallReview) { return; }
        ScanProgress.Visibility = Visibility.Visible;
        try
        {
            await _model.ReviewUninstallAsync();
            if (!IsLoaded || !InteractionAdmission) { return; }
            WizardStatus.Text = _model.UninstallVerifiedAbsent ? "Không tự chọn hoặc xóa phần dư." : "Chưa xác minh gỡ · chưa cho dọn phần dư.";
            if (_model.UninstallVerifiedAbsent && !_model.UninstallStoreReview) { SetWizardStep(1); }
            else { SetWizardStep(3); }
        }
        finally { ScanProgress.Visibility = Visibility.Collapsed; }
    }
    private async void NextResidue(object sender, RoutedEventArgs args)
    {
        if (!_model.CanManage) { return; }
        if (_wizardStep == 1)
        {
            // Registry writes invalidate the previous review. Re-read before admitting file cleanup.
            if (!_model.UninstallVerifiedAbsent) { await _model.ReviewUninstallAsync(); }
            await _model.LoadUninstallFilePageAsync(reset: true);
            SetWizardStep(_model.UninstallVerifiedAbsent ? 2 : 3);
        }
        else if (_wizardStep == 2) { _wizardOutcomes.Add("Các tệp chưa chọn được giữ nguyên."); SetWizardStep(3); }
        else { CloseResidue(sender, args); }
    }
    private void BackResidue(object sender, RoutedEventArgs args) { if (_model.CanManage) { SetWizardStep(_wizardStep == 3 ? 0 : 1); } }
    private async void PreviousApps(object sender, RoutedEventArgs args) => await _model.MoveUninstallPageAsync(-1);
    private async void NextApps(object sender, RoutedEventArgs args) => await _model.MoveUninstallPageAsync(1);
    private async void PreviousFiles(object sender, RoutedEventArgs args) => await _model.LoadUninstallFilePageAsync(-1);
    private async void NextFiles(object sender, RoutedEventArgs args) => await _model.LoadUninstallFilePageAsync(1);
    private async void ShowRecovery(object sender, RoutedEventArgs args)
    {
        if (RecoveryPopup.IsOpen) { RecoveryPopup.IsOpen = false; return; }
        if (!_model.CanManage) { return; }
        await _model.LoadHistoryAsync(); await _model.RefreshFileBackupsAsync();
        RecoveryPopup.IsOpen = true;
    }
    private void ShowFilters(object sender, RoutedEventArgs args) => FilterPopup.IsOpen = !FilterPopup.IsOpen;
    private void ShowDetails(object sender, RoutedEventArgs args) => UninstallDetailPopup.IsOpen = !UninstallDetailPopup.IsOpen;
    private RegistryResidue[] _observedResidues = [];
    private StorageEntry[] _observedFiles = [];
    private void ObserveResidueSelection()
    {
        foreach (var row in _observedResidues) { row.PropertyChanged -= ResidueSelectionChanged; }
        _observedResidues = _model.UninstallRegistry.ToArray();
        foreach (var row in _observedResidues) { row.PropertyChanged += ResidueSelectionChanged; }
    }
    private void ResidueSelectionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(RegistryResidue.Selected) && sender is RegistryResidue { Selected: true } selected)
        { foreach (var row in _observedResidues.Where(row => !ReferenceEquals(row, selected))) { row.Selected = false; } }
        System.Windows.Data.BindingOperations.GetBindingExpressionBase(RegistryPreviewButton, IsEnabledProperty)?.UpdateTarget();
    }
    private void ObserveFileSelection()
    {
        foreach (var row in _observedFiles) { row.PropertyChanged -= FileSelectionChanged; }
        _observedFiles = _model.UninstallFilePage.ToArray();
        foreach (var row in _observedFiles) { row.PropertyChanged += FileSelectionChanged; }
        _model.NotifyUninstallFileSelection();
    }
    private void FileSelectionChanged(object? sender, PropertyChangedEventArgs args)
    { if (args.PropertyName == nameof(StorageEntry.Selected)) { _model.NotifyUninstallFileSelection(); } }
    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MaintenanceViewModel.CanManage) && IsLoaded && _model.CanManage && !_loadedApps)
        {
            _loadedApps = true;
            _ = _model.ReadUninstallAppsAsync();
        }
        if (args.PropertyName == nameof(MaintenanceViewModel.UninstallRegistry)) { ObserveResidueSelection(); }
        if (args.PropertyName == nameof(MaintenanceViewModel.UninstallFilePage)) { ObserveFileSelection(); }
        if (args.PropertyName is nameof(MaintenanceViewModel.UninstallApps) or nameof(MaintenanceViewModel.UninstallStatus) or nameof(MaintenanceViewModel.UninstallQueryBusy)) { UpdateEmptyState(); }
        if (args.PropertyName == nameof(MaintenanceViewModel.CanManage)) { WizardNext.IsEnabled = _model.CanManage; WizardBack.IsEnabled = _model.CanManage; }
    }
    private void UpdateEmptyState()
    {
        AppEmptyText.Visibility = _model.UninstallApps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AppEmptyText.Text = _model.UninstallQueryBusy ? "Đang tải danh sách…" : !_loadedApps ? "Tải danh sách để xem ứng dụng." : "Không có ứng dụng khớp bộ lọc. Xóa tìm kiếm hoặc tải lại danh sách.";
    }
    private async void BeginUninstall(object sender, RoutedEventArgs args)
    {
        if (!InteractionAdmission || !_model.CanUninstallPrepare || _model.UninstallSelected is not { } app) { return; }
        _cancelBegin = false;
        await _model.PrepareUninstallAsync();
        if (!_cancelBegin && ReferenceEquals(app, _model.UninstallSelected) && LaunchAdmission) { await ShowLaunchReviewAsync(); }
    }
    internal UninstallerView(MaintenanceViewModel model, Func<CleanerPlan, bool> confirm)
    {
        InitializeComponent(); _model = model; _confirm = confirm; DataContext = model;
        Loaded += async (_, _) =>
        {
            _model.PropertyChanged -= ModelChanged; _model.PropertyChanged += ModelChanged;
            if (!_loadedApps && _model.CanManage) { _loadedApps = true; await _model.ReadUninstallAppsAsync(); }
            UpdateEmptyState();
        };
        Unloaded += (_, _) =>
        {
            _iconGeneration++;
            foreach (var key in _icons.Where(pair => !pair.Value.IsCompleted || pair.Value.IsCanceled).Select(pair => pair.Key).ToArray()) { _icons.Remove(key); }
            _model.PropertyChanged -= ModelChanged;
            foreach (var row in _observedResidues) { row.PropertyChanged -= ResidueSelectionChanged; }
            _observedResidues = [];
            foreach (var row in _observedFiles) { row.PropertyChanged -= FileSelectionChanged; }
            _observedFiles = [];
        };
    }
    private async void ReadApps(object sender, RoutedEventArgs e) { _loadedApps = true; await _model.ReadUninstallAppsAsync(); UpdateEmptyState(); }
    private async void Prepare(object sender, RoutedEventArgs e) => await _model.PrepareUninstallAsync();
    private async void OpenWindows(object sender, RoutedEventArgs e) { UninstallDetailPopup.IsOpen = false; await ShowLaunchReviewAsync(); }
    private void Review(object sender, RoutedEventArgs e) { if (InteractionAdmission && _model.CanUninstallReview) { RecoveryPopup.IsOpen = false; _wizardOutcomes.Clear(); OpenPostUninstall(); } }
    private void Cancel(object sender, RoutedEventArgs e) { _cancelBegin = true; _model.CancelUninstall(); }
    private async void Preview(object sender, RoutedEventArgs e) => await PreviewCleanupAsync();
    internal async Task PreviewCleanupAsync(Func<Task<CleanerPlan?>>? preview = null, Func<CleanerPlan, Task>? apply = null)
    {
        if (!InteractionAdmission || !_model.CanUninstallDelete) { return; }
        var plan = await (preview?.Invoke() ?? _model.PreviewUninstallAsync());
        if (plan is { Targets.Count: > 0 } && InteractionAdmission && _model.CanUninstallDelete && _confirm(plan) && InteractionAdmission && _model.CanUninstallDelete)
        {
            await (apply?.Invoke(plan) ?? _model.ExecuteUninstallCleanupAsync(plan));
            _wizardOutcomes.Add(_model.UninstallStatus);
            WizardStatus.Text = "Đã ghi nhận kết quả từng mục vào lịch sử.";
            if (ResiduePane.Visibility == Visibility.Visible) { SetWizardStep(3); }
        }
    }
    private void ClearDataFolders(object sender, RoutedEventArgs e) => _model.ClearUninstallDataRoots();
    private void AddDataFolder(object sender, RoutedEventArgs args)
    {
        if (!_model.CanUninstallPrepare) { return; }
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Chọn thư mục dữ liệu riêng của ứng dụng trong AppData/ProgramData" };
        if (picker.ShowDialog(Window.GetWindow(this)) == true && ProductMessage.Show(Window.GetWindow(this), picker.FolderName + "\n\nBạn xác nhận thư mục này thuộc ứng dụng đã chọn? Có thể gồm thiết lập và dữ liệu cá nhân. Nexalyt ghi nhận trước gỡ, rồi cho chọn từng tệp để xem trước và sao lưu trước khi xóa.", "Phạm vi dữ liệu ứng dụng", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
        { _model.AddUninstallDataRoot(picker.FolderName); }
    }
    private async void RestoreFile(object sender, RoutedEventArgs e)
    {
        if (!InteractionAdmission) { return; }
        RecoveryPopup.IsOpen = false;
        var receipt = _model.UninstallFileBackup; if (receipt is null) { return; }
        if (ProductMessage.Show(Window.GetWindow(this), receipt.Label + "\n\nKhôi phục từ bản sao được bảo vệ theo tài khoản. Chỉ tạo mới ở đúng thư mục gốc còn khớp; không ghi đè tệp hiện có. Không khôi phục ứng dụng đã gỡ.", "Xem trước khôi phục tệp", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes && InteractionAdmission) { await _model.RestoreUninstallFileAsync(receipt); }
    }
    private async void PreviewRegistry(object sender, RoutedEventArgs e)
    {
        if (!InteractionAdmission) { return; }
        var row = _model.SelectedUninstallRegistry(); if (row is null) { return; }
        var message = row.Key + "\nGiá trị: " + (row.Registration.ValueName.Length == 0 ? "(Default)" : row.Registration.ValueName) + "\nĐường dẫn liên quan: " + row.Registration.Executable + "\n\n" + row.Reason + "\n\nĐóng ứng dụng và chờ trình gỡ kết thúc trước khi tiếp tục. Chỉ xóa đúng giá trị đã chọn, không xóa khóa hoặc giá trị khác. HKLM cần bạn xác nhận UAC riêng. Lưu bản khôi phục bảo vệ theo tài khoản trước khi đổi. Khôi phục chỉ khi trạng thái còn khớp; không bảo đảm Undo trình gỡ ứng dụng.";
        if (ProductMessage.Show(Window.GetWindow(this), message, "Xem trước dọn đăng ký ứng dụng", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes && InteractionAdmission)
        {
            await _model.ChangeUninstallRegistryAsync(row, null); _wizardOutcomes.Add(_model.UninstallStatus);
            WizardStatus.Text = _model.UninstallStatus;
            await _model.ReviewUninstallAsync();
        }
    }
    private async void RestoreRegistry(object sender, RoutedEventArgs e)
    {
        if (!InteractionAdmission) { return; }
        RecoveryPopup.IsOpen = false;
        var receipt = _model.UninstallRegistryRestore; if (receipt is null) { return; }
        if (ProductMessage.Show(Window.GetWindow(this), receipt.Name + " · " + receipt.View + "\n\nKhôi phục đúng giá trị Registry đã lưu: " + receipt.Value + "\nChỉ thực hiện khi khóa còn nguyên và giá trị đã dọn chưa được tạo lại. Không ghi đè dữ liệu mới.", "Khôi phục đăng ký đã dọn", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes && InteractionAdmission) { await _model.ChangeUninstallRegistryAsync(null, receipt); }
    }
    private void AppIconContextChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is Image image)
        {
            image.Source = null;
            if (image.Parent is Grid tile) { foreach (var fallback in tile.Children.OfType<TextBlock>()) { fallback.Visibility = Visibility.Visible; } }
            if (image.IsLoaded) { AppIconLoaded(sender, new RoutedEventArgs()); }
        }
    }
    private async void AppIconLoaded(object sender, RoutedEventArgs args)
    {
        if (sender is not Image image || !image.IsLoaded || ApplicationIcons.Source(image.DataContext) is not { } source) { return; }
        var item = image.DataContext; var generation = _iconGeneration;
        if (!_icons.TryGetValue(source, out var work))
        {
            if (_iconPending >= 12) { return; }
            if (_icons.Count >= 96)
            { var old = _icons.FirstOrDefault(pair => pair.Value.IsCompleted); if (old.Key is null) { return; } _icons.Remove(old.Key); }
            work = ReadIconAsync(source, generation); _icons[source] = work;
        }
        var icon = await work;
        if (generation == _iconGeneration && image.IsLoaded && ReferenceEquals(item, image.DataContext))
        {
            image.Source = icon;
            if (image.Parent is Grid tile) { foreach (var fallback in tile.Children.OfType<TextBlock>()) { fallback.Visibility = icon is null ? Visibility.Visible : Visibility.Collapsed; } }
        }
    }
    private async Task<BitmapSource?> ReadIconAsync(ApplicationIconSource source, int generation)
    {
        _iconPending++;
        try
        {
            await IconReaders.WaitAsync();
            try { return generation == _iconGeneration ? await Task.Run(() => ApplicationIcons.Read(source, CancellationToken.None)) : null; }
            finally { IconReaders.Release(); }
        }
        finally { _iconPending--; }
    }
}

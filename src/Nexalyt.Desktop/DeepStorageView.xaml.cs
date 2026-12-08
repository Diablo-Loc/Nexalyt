using System.ComponentModel;
using System.Windows.Automation.Peers;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

// Navigation lives in the shell. Expose the selected visual workspace even though
// this control's template deliberately contains no tab-header item presenter.
public sealed class ExpertWorkspaceTabs : TabControl
{
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}

public partial class DeepStorageView : UserControl
{
    private readonly MaintenanceViewModel _model;
    private readonly Func<StorageDriveChoice[]>? _readDrives;
    private readonly Func<StorageDeletePlan, bool> _confirmStorage;
    private UninstallerView? _uninstaller;
    private ServicesAutorunsView? _services;
    private WinUtilEmbeddedView? _winUtil;
    private bool _synchronizingStorageSelection, _storageMapHidden;
    private int _storageColorMode;
    private readonly StorageMapDrawing _mapDrawing = new();
    private IReadOnlyList<StorageEntry>? _legacyMapRows;
    private IReadOnlyList<StorageMapNode> _legacyMapNodes = [];
    private IReadOnlyList<StorageMapNode>? _legendNodes;
    private int _legendMode = -1;
    private void StorageColorChanged(object sender, SelectionChangedEventArgs args)
    { _storageColorMode = Math.Max(0, StorageColorMode.SelectedIndex); if (_model is not null) { DrawStorageMap(); } }
    private void StorageAssessmentChanged(object sender, RoutedEventArgs args)
    { if (StorageLayout is not null) { ArrangeStorageWorkspace(); } }
    private void StorageWorkspaceChanged(object sender, SizeChangedEventArgs args) => ArrangeStorageWorkspace();
    internal void ArrangeStorageWorkspace()
    {
        if (StorageLayout is null || StorageDataArea is null) { return; }
        var width = StorageLayout.ActualWidth;
        static void Move(ContentControl from, ContentControl to, object content)
        {
            if (ReferenceEquals(to.Content, content)) { return; }
            from.Content = null; to.Content = content;
        }
        if (width < 900 || StorageLayout.ActualHeight < 520) { Move(StorageFilterHost, StorageFilterPopupHost, StorageFilterBar); }
        else { Move(StorageFilterPopupHost, StorageFilterHost, StorageFilterBar); }
        if (width < 760) { Move(StorageColorHost, StorageColorPopupHost, StorageColorControls); }
        else { Move(StorageColorPopupHost, StorageColorHost, StorageColorControls); }
        StorageToolbarFolder.Visibility = width < 620 ? Visibility.Collapsed : Visibility.Visible;
        StoragePopupFolder.Visibility = width < 620 ? Visibility.Visible : Visibility.Collapsed;
        Resources["Storage.SizeWidth"] = new GridLength(width < 520 ? 84 : 100);
        Resources["Storage.ShareWidth"] = new GridLength(width < 680 ? 0 : 115);
        Resources["Storage.AssessmentWidth"] = new GridLength(StorageAssessmentToggle.IsChecked == true && width >= 520 ? 148 : 0);
        var stacked = width < 420;
        Grid.SetRow(StorageSelectionActions, stacked ? 1 : 0); Grid.SetColumn(StorageSelectionActions, stacked ? 0 : 1);
        Grid.SetColumnSpan(StorageSelectionActions, stacked ? 2 : 1);
        StorageSelectionActions.Margin = stacked ? new Thickness(0, 7, 0, 0) : new Thickness(10, 0, 0, 0);
        if (width < 620) { CopyStorageButton.Visibility = Visibility.Collapsed; }
        if (_model.DeepNeedsRescan && !_model.DeepRunning)
        {
            StorageMapArea.Visibility = Visibility.Collapsed;
            StorageMapHeight.MinHeight = StorageMapHeight.MaxHeight = 0;
        }
        else if (_storageMapHidden)
        {
            StorageMapArea.Visibility = Visibility.Visible;
            StorageMapHeight.MinHeight = StorageMapHeight.MaxHeight = 42;
        }
        else
        {
            var compact = StorageResultsSplit.ActualHeight < 200;
            StorageMapArea.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            StorageMapCanvas.Visibility = StorageMapLegend.Visibility = Visibility.Visible;
            StorageMapHeight.MinHeight = compact ? 0 : 90;
            StorageMapHeight.MaxHeight = compact ? 0 : StorageResultsSplit.ActualHeight < 340 ? 130 : 290;
            StorageResultsSplit.RowDefinitions[3].MinHeight = compact ? 40 : 80;
        }
        if (DeepStorageViewTable1 is { Columns.Count: >= 6 } table)
        {
            table.Columns[5].Visibility = width < 1050 ? Visibility.Collapsed : Visibility.Visible;
            table.Columns[3].Visibility = width < 680 ? Visibility.Collapsed : Visibility.Visible;
            table.Columns[4].Visibility = StorageAssessmentToggle.IsChecked == true && width >= 520 ? Visibility.Visible : Visibility.Collapsed;
        }
        StorageOptions.Child.SetCurrentValue(FrameworkElement.MaxWidthProperty, Math.Max(200, width));
        StorageEvidence.Child.SetCurrentValue(FrameworkElement.MaxWidthProperty, Math.Max(240, width));
    }
    private bool UpdateStorageStage()
    {
        var landing = _model.DeepVisualSnapshot is null;
        StorageLanding.Visibility = landing ? Visibility.Visible : Visibility.Collapsed;
        foreach (var part in new FrameworkElement[] { StorageToolbar, StorageResultsSplit, StorageSelectionBar, StorageFooter }) { part.Visibility = landing ? Visibility.Collapsed : Visibility.Visible; }
        StorageLandingTitle.Text = _model.DeepRunning ? "Đang đọc dung lượng" : "Xem thứ gì đang chiếm dung lượng";
        StorageLandingProgress.Visibility = StorageLandingStop.Visibility = _model.DeepRunning ? Visibility.Visible : Visibility.Collapsed;
        StorageLandingScan.Visibility = StorageLandingFolder.Visibility = _model.DeepRunning ? Visibility.Collapsed : Visibility.Visible;
        return landing;
    }
    // Presentation only: selected-item workspace stacks without changing task state.
    internal static void ArrangeWorkspace(Grid layout, bool header = false)
    {
        if (layout.ColumnDefinitions.Count != 2 || layout.RowDefinitions.Count != 2 || layout.Children.Count < 2 ||
            layout.Children[1] is not FrameworkElement detail) { return; }
        var stacked = layout.ActualWidth < (header ? 850 : 980);
        layout.ColumnDefinitions[0].Width = new GridLength(header ? 1 : 1.55, GridUnitType.Star);
        layout.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : header ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(detail, stacked ? 0 : 1); Grid.SetRow(detail, stacked ? 1 : 0);
        detail.Margin = stacked ? new Thickness(0, 14, 0, 0) : new Thickness(14, 0, 0, 0);
        if (header) { detail.HorizontalAlignment = stacked ? HorizontalAlignment.Left : HorizontalAlignment.Right; }
    }
    private void HeaderLayoutChanged(object sender, SizeChangedEventArgs args) { if (sender is Grid grid) { ArrangeWorkspace(grid, true); } }
    private void OpenSmartOptimize(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenAutoMaintenance(); } }
    internal void ShowTool(int index)
    {
        if (index is < 0 or > 3) { return; }
        ExpertTools.SelectedIndex = index;
        if (index == 3) { _winUtil ??= new WinUtilEmbeddedView(_model); TuningHost.Content = _winUtil; }
        ExpertToolTitle.Text = new[] { "Phân tích ổ đĩa", "Gỡ ứng dụng chuyên sâu", "Dịch vụ & Tác vụ", "WinUtil" }[index];
    }
    internal void ShowAutoruns() { ShowTool(2); _services?.ShowAutoruns(); }
    private async void ToolChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_model is not null && ServicesTab is { IsSelected: true } && _services is null) { _services = new ServicesAutorunsView(_model); ServicesHost.Content = _services; }
        if (_model is not null && TuningTab is { IsSelected: true })
        { _winUtil ??= new WinUtilEmbeddedView(_model); TuningHost.Content = _winUtil; }
        if (_model is not null && IsLoaded && ExpertTools.SelectedIndex == 0 && !_model.DeepDrivesLoaded) { await _model.LoadDeepDrivesAsync(_readDrives); }
        if (_model is null || UninstallerTab is null || !UninstallerTab.IsSelected || _uninstaller is not null) { return; }
        _uninstaller = new UninstallerView(_model, ConfirmCleanup); UninstallerHost.Content = _uninstaller;
    }
    internal DeepStorageView(MaintenanceViewModel model, Func<StorageDriveChoice[]>? readDrives = null, Func<StorageDeletePlan, bool>? confirmStorage = null)
    {
        InitializeComponent(); _model = model; _model.DeepTreeMode = true; _readDrives = readDrives; _confirmStorage = confirmStorage ?? ConfirmStorageDelete; DataContext = model;
        _mapDrawing.Activated += StorageMapActivated;
        _mapDrawing.HoverChanged += node => { StorageMapCaption.Text = node is null ? _model.DeepLocation : node.Path + " · " + StorageEntry.FormatSize(node.Bytes) + (node.Aggregate ? $" · nhóm {node.Files:N0} tệp" : ""); };
        System.Windows.Automation.AutomationProperties.SetName(_mapDrawing, "Bản đồ tệp theo dung lượng; dùng phím mũi tên và Enter để chọn");
        RefreshStoragePresentation();
        Loaded += async (_, _) => { _model.PropertyChanged -= StorageModelChanged; _model.PropertyChanged += StorageModelChanged; RefreshStoragePresentation(); if (Window.GetWindow(this) is not null && ExpertTools.SelectedIndex == 0 && !_model.DeepDrivesLoaded) { await _model.LoadDeepDrivesAsync(_readDrives); } };
        Unloaded += (_, _) => { _model.PropertyChanged -= StorageModelChanged; foreach (var row in _storageRows) { row.PropertyChanged -= StorageFileChanged; } foreach (var row in _treeRows.Values) { row.Dispose(); if (row.Entry is { } entry) { entry.PropertyChanged -= StorageFileChanged; } } _treeRows.Clear(); StorageTree.Items.Clear(); _treeScope = null; _storageRows = []; };
    }
    // Bounded presentation of the existing retained scan result; no extra traversal or collector.
    private IReadOnlyList<StorageEntry> _storageRows = [];
    private readonly Dictionary<string, StorageTreeRow> _treeRows = new(StringComparer.OrdinalIgnoreCase);
    private string? _focusedStoragePath;
    private StorageEntry? _focusedStorageEntry;
    internal async Task FocusStorageMapEntryAsync(StorageEntry entry)
    {
        _focusedStoragePath = entry.Path; _focusedStorageEntry = entry;
        if (StorageTree.Visibility != Visibility.Visible)
        {
            if (!DeepStorageViewTable1.Items.Cast<StorageDisplayRow>().Any(row => StorageDeletionPolicy.Same(row.Path, entry.Path)))
            { await _model.LocateDeepFileAsync(entry); RefreshStoragePresentation(); }
            var match = DeepStorageViewTable1.Items.Cast<StorageDisplayRow>().FirstOrDefault(row => StorageDeletionPolicy.Same(row.Path, entry.Path));
            if (match is not null) { DeepStorageViewTable1.SelectedItem = match; DeepStorageViewTable1.ScrollIntoView(match); }
            else { DeepStorageViewTable1.SelectedItem = null; _focusedStoragePath = entry.Path; _focusedStorageEntry = entry; }
            UpdateMapSelection(); return;
        }
        var node = StorageTree.Items.Cast<StorageTreeRow>().FirstOrDefault(row => StorageDeletionPolicy.Within(entry.Path, row.Path));
        if (node is null) { return; }
        ItemsControl owner = StorageTree;
        while (true)
        {
            owner.UpdateLayout();
            if (owner.ItemContainerGenerator.ContainerFromItem(node) is not TreeViewItem)
            {
                static System.Windows.Controls.VirtualizingStackPanel? Panel(DependencyObject visual)
                {
                    if (visual is System.Windows.Controls.VirtualizingStackPanel panel) { return panel; }
                    for (var i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
                    { if (Panel(VisualTreeHelper.GetChild(visual, i)) is { } found) { return found; } }
                    return null;
                }
                Panel(owner)?.BringIndexIntoViewPublic(owner.Items.IndexOf(node)); owner.UpdateLayout();
            }
            if (owner.ItemContainerGenerator.ContainerFromItem(node) is not TreeViewItem container) { StorageItemReason.Text = entry.Path; break; }
            if (StorageDeletionPolicy.Same(node.Path, entry.Path)) { container.IsSelected = true; container.BringIntoView(); break; }
            await LoadStorageTreeAsync(node);
            container.IsExpanded = true;
            StorageTreeRow? child = null;
            for (var page = 0; page < 50; page++)
            {
                child = node.Children.FirstOrDefault(row => row.Entry is not null && StorageDeletionPolicy.Within(entry.Path, row.Path));
                if (child is not null || node.Children.LastOrDefault()?.IsMore != true) { break; }
                await LoadStorageTreeAsync(node, true);
            }
            if (child is null) { break; }
            owner = container; node = child;
        }
        UpdateMapSelection();
    }
    private IReadOnlyList<string>? _treeScope;
    private void ResetStorageTree()
    {
        if (StorageTree is null) { return; }
        var snapshot = _model.DeepVisualSnapshot;
        if (snapshot is null || _model.DeepNeedsRescan) { return; }
        if (!ReferenceEquals(_treeScope, snapshot.Roots)) { foreach (var previous in _treeRows.Values) { previous.Dispose(); if (previous.Entry is { } entry) { entry.PropertyChanged -= StorageFileChanged; } } _treeScope = snapshot.Roots; _treeRows.Clear(); StorageTree.Items.Clear(); }
        if (StorageTree.Items.Count == 0 && !_model.DeepRunning)
        {
            foreach (var path in snapshot.Roots)
            {
                var entry = new StorageEntry(path, true, snapshot.Bytes, snapshot.At, StorageDeletionPolicy.Assess(path, true, 0, snapshot.At, DateTimeOffset.UtcNow));
                entry.Selected = _model.DeepSelection.Any(selected => StorageDeletionPolicy.Same(selected.Path, entry.Path));
                entry.PropertyChanged += StorageFileChanged;
                var row = new StorageTreeRow(entry); _treeRows[path] = row; StorageTree.Items.Add(row);
            }
        }
    }
    private async void StorageTreeExpanded(object sender, RoutedEventArgs args)
    {
        if (args.OriginalSource is TreeViewItem { DataContext: StorageTreeRow row }) { await LoadStorageTreeAsync(row); args.Handled = true; }
    }
    private void StorageTreeCollapsed(object sender, RoutedEventArgs args)
    {
        if (args.OriginalSource is not TreeViewItem { DataContext: StorageTreeRow row }) { return; }
        foreach (var child in _treeRows.Values.Where(child => child != row && StorageDeletionPolicy.Within(child.Path, row.Path)).ToArray())
        { child.Dispose(); if (child.Entry is { } entry) { entry.PropertyChanged -= StorageFileChanged; } _treeRows.Remove(child.Path); }
        row.ResetChildren(); args.Handled = true;
    }
    private async Task LoadStorageTreeAsync(StorageTreeRow row, bool more = false)
    {
        if (row.Loading || row.Loaded && !more || row.Entry?.Directory != true) { return; }
        if (_treeRows.Count >= 10000) { StorageItemReason.Text = "Cây đang mở 10.000 mục. Dùng tìm kiếm hoặc đóng nhánh để thu gọn."; return; }
        row.Loading = true;
        var version = row.Version;
        try
        {
            var after = more ? row.Children.LastOrDefault()?.After : null;
            var page = await _model.ReadDeepBranchAsync(row.Path, after); if (page is null) { return; }
            if (version != row.Version) { return; }
            if (!more) { row.Children.Clear(); }
            else if (row.Children.LastOrDefault()?.IsMore == true) { row.Children.RemoveAt(row.Children.Count - 1); }
            foreach (var entry in page.Files)
            {
                entry.PropertyChanged += StorageFileChanged;
                var child = new StorageTreeRow(entry, row); _treeRows[entry.Path] = child; row.Children.Add(child);
            }
            if (page.HasMore) { row.Children.Add(StorageTreeRow.More(row, page.Files[^1])); }
            row.Loaded = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        { StorageItemReason.Text = "Chưa đọc được nhánh; thử mở lại. " + error.Message; }
        finally { row.Loading = false; }
    }
    private async void StorageTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> args)
    {
        if (args.NewValue is not StorageTreeRow row) { return; }
        if (row.IsMore && row.Parent is { } parent) { await LoadStorageTreeAsync(parent, true); return; }
        if (row.Entry is null) { return; }
        _focusedStoragePath = row.Path; _focusedStorageEntry = row.Entry;
        StorageItemReason.Text = row.Entry.Reason; CopyStorageButton.IsEnabled = true; CopyStorageButton.Visibility = Visibility.Visible;
        if (row.Entry.Directory) { await LoadStorageTreeAsync(row); await _model.OpenDeepFolderAsync(row.Path); }
        else { UpdateMapSelection(); }
        RefreshStorageSelection();
    }
    private void ClearStorageSelection(object sender, RoutedEventArgs args)
    {
        foreach (var entry in _model.DeepSelection) { entry.Selected = false; _model.SelectStorage(entry); }
        foreach (var entry in _storageRows) { entry.Selected = false; }
        foreach (var row in _treeRows.Values) { row.Selected = false; }
        foreach (var row in DeepStorageViewTable1.Items.OfType<StorageDisplayRow>()) { row.Selected = false; }
        RefreshStorageSelection(); UpdateMapSelection();
    }
    private void StorageMapChanged(object sender, SizeChangedEventArgs args) { ArrangeStorageWorkspace(); DrawStorageMap(); }
    private void ToggleStorageMap(object sender, RoutedEventArgs args)
    {
        _storageMapHidden = !_storageMapHidden;
        StorageMapArea.Visibility = Visibility.Visible;
        StorageMapCanvas.Visibility = StorageMapLegend.Visibility = _storageMapHidden ? Visibility.Collapsed : Visibility.Visible;
        StorageMapHeight.MinHeight = _storageMapHidden ? 42 : 90;
        StorageMapHeight.MaxHeight = _storageMapHidden ? 42 : 290;
        StorageMapHeight.Height = _storageMapHidden ? new GridLength(42) : new GridLength(.85, GridUnitType.Star);
        StorageMapToggle.Content = _storageMapHidden ? "Hiện" : "Ẩn"; ArrangeStorageWorkspace(); DrawStorageMap();
    }
    private void StorageCategoryChanged(object sender, SelectionChangedEventArgs args)
    { if (_model is not null && StorageCategory.SelectedItem is ComboBoxItem { Tag: string category }) { _model.DeepCategory = category; if (category != "Tất cả") { StorageFilesMode.IsChecked = true; } UpdateStorageTable(); } }
    private async void StorageMapActivated(StorageMapNode node, bool zoom)
    {
        if (!_model.CanManage || _model.DeepRunning) { return; }
        if (node.Entry is null || zoom && node.Entry.Directory)
        {
            StorageItemReason.Text = node.Aggregate ? $"Nhóm {node.Files:N0} tệp · mở thư mục để chọn từng mục." : "Mở thư mục của nhóm đang xem.";
            if (node.Path.Length > 0) { await _model.OpenDeepFolderAsync(node.Path); }
            return;
        }
        var entry = node.Entry;
        await FocusStorageMapEntryAsync(entry); RefreshStorageSelection();
    }
    private void DrawStorageMap()
    {
        if (StorageMapCanvas is null || _model is null) { return; }
        StorageMapCaption.Text = _model.DeepLocation;
        StorageMapCaption.ToolTip = _model.DeepLocation + " · dung lượng logic đã đọc; nhóm tệp nhỏ được ghi rõ";
        if (_legendMode != _storageColorMode || !ReferenceEquals(_legendNodes, _model.DeepMapNodes))
        {
            _legendNodes = _model.DeepMapNodes;
            _legendMode = _storageColorMode; StorageMapLegend.Children.Clear();
            (string Label, string Color)[] legend = _storageColorMode switch
            {
                1 => [("Lớn hơn", "#AB6756"), ("Nhỏ hơn", "#466E93")],
                2 => [("Tự xem xét", "#A7833F"), ("Ứng viên Temp", "#388B66"), ("Temp cần xem", "#3E7FA8"), ("Giữ lại", "#8169B8"), ("Nhóm nhiều tệp", "#566B7C")],
                _ => [("Tệp nén", "#4676BB"), ("Ảnh", "#368D7C"), ("Ảnh đĩa", "#A47549"), ("Video", "#A05994"), ("Khác", "#536B8F")]
            };
            if (_storageColorMode == 0 && _model.DeepMapNodes.Count > 0)
            {
                static IEnumerable<StorageMapNode> Leaves(IEnumerable<StorageMapNode> nodes)
                { foreach (var node in nodes) { if (node.Children.Count > 0) { foreach (var child in Leaves(node.Children)) { yield return child; } } else { yield return node; } } }
                legend = Leaves(_model.DeepMapNodes).GroupBy(node => node.Kind.Length > 0 ? node.Kind : node.Entry is { Directory: false } file ? Path.GetExtension(file.Path).ToLowerInvariant() : "")
                    .Select(group => (Kind: group.Key, Bytes: group.Sum(node => node.Bytes))).OrderByDescending(group => group.Bytes).Take(9)
                    .Select(group => ((group.Kind.Length == 0 ? "Không có đuôi" : group.Kind) + " · " + StorageEntry.FormatSize(group.Bytes), StorageAppearance.ExtensionColor(group.Kind))).ToArray();
            }
            foreach (var item in legend)
            {
                var group = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
                group.Children.Add(new System.Windows.Shapes.Rectangle { Width = 8, Height = 8, RadiusX = 2, RadiusY = 2, Fill = StorageAppearance.Brush(item.Color), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
                group.Children.Add(new TextBlock { Text = item.Label, FontSize = 11, Foreground = StorageAppearance.Brush("#B3C4D8"), VerticalAlignment = VerticalAlignment.Center }); StorageMapLegend.Children.Add(group);
            }
        }
        if (_storageMapHidden || _model.DeepRunning) { return; }
        if (_model.DeepQueryRunning) { _mapDrawing.SetNodes([], _storageColorMode); return; }
        IReadOnlyList<StorageMapNode> nodes = _model.DeepMapNodes;
        if (nodes.Count == 0)
        {
            var rows = _model.DeepMapRows.Count > 0 ? _model.DeepMapRows : _storageRows;
            if (!ReferenceEquals(rows, _legacyMapRows))
            { _legacyMapRows = rows; _legacyMapNodes = rows.Select(entry => new StorageMapNode(entry.Path, Path.GetFileName(Path.TrimEndingDirectorySeparator(entry.Path)), entry.Bytes, entry, [], Files: entry.FileCount)).ToArray(); }
            nodes = _legacyMapNodes;
        }
        _mapDrawing.Width = Math.Max(0, StorageMapCanvas.ActualWidth); _mapDrawing.Height = Math.Max(0, StorageMapCanvas.ActualHeight);
        if (StorageMapCanvas.Children.Count == 0) { StorageMapCanvas.Children.Add(_mapDrawing); }
        _mapDrawing.SetNodes(nodes, _storageColorMode); UpdateMapSelection();
    }
    private void ShowStorageOptions(object sender, RoutedEventArgs args) => StorageOptions.IsOpen = !StorageOptions.IsOpen;
    private void ShowStorageEvidence(object sender, RoutedEventArgs args) => StorageEvidence.IsOpen = !StorageEvidence.IsOpen;
    private void StorageModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MaintenanceViewModel.DeepNeedsRescan) && _model.DeepNeedsRescan)
        {
            foreach (var row in _treeRows.Values) { if (row.Entry is { } entry) { entry.Selected = false; entry.PropertyChanged -= StorageFileChanged; } row.Dispose(); }
            _treeRows.Clear(); StorageTree.Items.Clear(); _treeScope = null;
            _focusedStoragePath = null; _focusedStorageEntry = null;
            RefreshStoragePresentation();
        }
        if (args.PropertyName == nameof(MaintenanceViewModel.DeepSearch) && _model.DeepSearch.Length > 0) { StorageFilesMode.IsChecked = true; }
        if (args.PropertyName == nameof(MaintenanceViewModel.DeepStatus)) { UpdateStorageStage(); if (_model.DeepQueryRunning) { StorageEmpty.Text = _model.DeepStatus; } }
        if (args.PropertyName == nameof(MaintenanceViewModel.CanDeepStart) && _model.CanDeepStart && !_model.DeepRunning && StorageTree is not null)
        {
            foreach (var root in StorageTree.Items.OfType<StorageTreeRow>().Where(root => root.Expanded && !root.Loaded && !root.Loading).ToArray()) { _ = LoadStorageTreeAsync(root); }
        }
        if (args.PropertyName == nameof(MaintenanceViewModel.CanDeepStart) && IsLoaded && ExpertTools.SelectedIndex == 0 && !_model.DeepDrivesLoaded && _model.CanDeepStart) { _ = _model.LoadDeepDrivesAsync(_readDrives); }
        if (args.PropertyName is nameof(MaintenanceViewModel.DeepRows) or nameof(MaintenanceViewModel.CanDeepCancel)) { RefreshStoragePresentation(); }
        if (args.PropertyName == nameof(MaintenanceViewModel.CanDeepPreview)) { RefreshStorageSelection(); }
    }
    private void StorageFileChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (_synchronizingStorageSelection || args.PropertyName != nameof(StorageEntry.Selected)) { return; }
        if (sender is StorageEntry entry) { _model.SelectStorage(entry); SynchronizeStorageSelection(entry); }
        RefreshStorageSelection(); UpdateMapSelection();
    }
    private void SynchronizeStorageSelection(StorageEntry source)
    {
        _synchronizingStorageSelection = true;
        try
        {
            foreach (var entry in _storageRows.Concat(_model.DeepMapRows).Concat(_treeRows.Values.Select(row => row.Entry).OfType<StorageEntry>()).Where(entry => !ReferenceEquals(entry, source) && StorageDeletionPolicy.Same(entry.Path, source.Path))) { entry.Selected = source.Selected; }
        }
        finally { _synchronizingStorageSelection = false; }
    }
    private void UpdateMapSelection() => _mapDrawing.SetSelection(_model.DeepSelection.ToArray(), _focusedStoragePath);
    private void RefreshStorageSelection()
    {
        if (_model.DeepNeedsRescan && !_model.DeepRunning)
        {
            StorageSelected.Text = "Quét lại để cập nhật dung lượng";
            StorageItemReason.Text = "Danh sách và bản đồ cũ đã được bỏ. Kết quả từng mục nằm trong ⓘ.";
            StorageDeleteButton.IsEnabled = false; CopyStorageButton.Visibility = Visibility.Collapsed;
            UpdateMapSelection(); return;
        }
        var selected = _model.DeepSelection.ToArray();
        var roots = selected.Where(entry => !selected.Any(parent => parent != entry && parent.Directory && StorageDeletionPolicy.Within(entry.Path, parent.Path))).ToArray();
        StorageSelected.Text = roots.Length == 0 ? _focusedStorageEntry is { } focus ? Path.GetFileName(Path.TrimEndingDirectorySeparator(focus.Path)) + " · " + focus.Size : "Chọn tệp hoặc thư mục" : $"Đã đánh dấu {roots.Length} mục · {StorageEntry.FormatSize(roots.Sum(row => row.Bytes))}";
        if (roots.Length == 0) { StorageItemReason.Text = _focusedStorageEntry is { } focused ? focused.Path + " · " + focused.Reason : "Tích ô bên cạnh mục muốn xóa, rồi xem trước."; }
        if (roots.Length > 0 && selected.Length <= SafeCleaner.MaximumSelected) { StorageItemReason.Text = roots.Any(row => row.Directory) ? "Bao gồm toàn bộ nội dung thư mục · Xem trước và xác nhận trước khi xóa." : "Tệp tự chọn · Xem trước và xác nhận trước khi xóa."; }
        StorageDeleteButton.IsEnabled = selected.Length > 0 && selected.Length <= SafeCleaner.MaximumSelected && _model.CanDeepPreview;
        StorageDeleteButton.ToolTip = _model.DeepQueryRunning ? "Đang áp dụng bộ lọc. Chờ kết quả hoặc bấm Dừng." : selected.Length == 0 ? "Tích ô bên cạnh tệp hoặc thư mục muốn xóa." : !_model.CanDeepPreview ? "Chưa sẵn sàng xem trước. Kiểm tra trạng thái quét và nhật ký trong ⓘ." : "Xem danh sách và xác nhận trước khi xóa; mặc định chuyển vào Thùng rác.";
        ToolTipService.SetShowOnDisabled(StorageDeleteButton, true);
        if (_model.DeepQueryRunning && selected.Length > 0) { StorageItemReason.Text = "Đang áp dụng bộ lọc · các mục đã đánh dấu được giữ; chưa thể xem trước."; }
        if (selected.Length > SafeCleaner.MaximumSelected) { StorageItemReason.Text = "Chọn tối đa 40 mục gốc; thư mục được kiểm tra đầy đủ khi xem trước."; }
    }
    private void RefreshStoragePresentation()
    {
        if (UpdateStorageStage()) { return; }
        foreach (var row in _storageRows) { row.PropertyChanged -= StorageFileChanged; }
        _storageRows = _model.DeepBrowseRows;
        foreach (var row in _storageRows) { row.PropertyChanged += StorageFileChanged; }
        ResetStorageTree(); UpdateStorageTable(); RefreshStorageSelection(); ArrangeStorageWorkspace(); DrawStorageMap();
    }
    private void StorageRowChanged(object sender, SelectionChangedEventArgs args)
    {
        if (StorageTree.Visibility == Visibility.Visible) { return; }
        var row = DeepStorageViewTable1.SelectedItem as StorageDisplayRow;
        _focusedStoragePath = row?.Path; _focusedStorageEntry = row?.Entry;
        StorageItemReason.Text = row is null ? "Mở thư mục để xem bên trong. Chọn tệp rồi bấm Xóa…" : row.ActionHint + " · " + row.Reason;
        CopyStorageButton.IsEnabled = row is not null; CopyStorageButton.Visibility = row is null ? Visibility.Collapsed : Visibility.Visible; CopyStorageButton.Content = "Sao chép đường dẫn";
        RefreshStorageSelection(); UpdateMapSelection();
    }
    private async void StorageRowActivated(object sender, System.Windows.Input.MouseButtonEventArgs args)
    {
        if (DeepStorageViewTable1.SelectedItem is StorageDisplayRow { Directory: true } row) { await _model.OpenDeepFolderAsync(row.Path); }
    }
    private async void UpStorageFolder(object sender, RoutedEventArgs args) => await _model.UpDeepFolderAsync();
    private void CopyStoragePath(object sender, RoutedEventArgs args)
    {
        var path = StorageTree.Visibility == Visibility.Visible ? (StorageTree.SelectedItem as StorageTreeRow)?.Path : (DeepStorageViewTable1.SelectedItem as StorageDisplayRow)?.Path;
        if (path is null) { return; }
        try { Clipboard.SetText(path); CopyStorageButton.Content = "Đã sao chép"; }
        catch (System.Runtime.InteropServices.COMException) { CopyStorageButton.Content = "Clipboard bận"; }
    }
    private async void ReadDrives(object sender, RoutedEventArgs args) => await _model.LoadDeepDrivesAsync(_readDrives);
    private async void ScanDrives(object sender, RoutedEventArgs args)
    {
        foreach (var drive in _model.DeepDrives) { drive.Selected = ReferenceEquals(drive, _model.DeepDrive); }
        await _model.StartDeepAsync();
    }
    private async void PreviousStoragePage(object sender, RoutedEventArgs args) => await _model.PreviousDeepPageAsync();
    private async void ContinueStorageScan(object sender, RoutedEventArgs args) => await _model.ContinueDeepAsync();
    private async void NextStoragePage(object sender, RoutedEventArgs args) => await _model.NextDeepPageAsync();
    private void CancelDeep(object sender, RoutedEventArgs args) => _model.CancelDeep();
    private async void ScanFolder(object sender, RoutedEventArgs args)
    {
        if (!_model.CanDeepStart) { return; }
        StorageOptions.IsOpen = false;
        var dialog = new OpenFolderDialog { Title = "Chọn thư mục để phân tích chỉ đọc", Multiselect = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) { _model.ChooseDeepFolder(dialog.FolderName); await _model.StartDeepRootsAsync([dialog.FolderName]); }
    }
    private void ShowHistory(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenMaintenanceHistory(); } }
    private async void RecoverJournal(object sender, RoutedEventArgs args)
    {
        if (_model.CanRecoverJournal && ProductMessage.Show(Window.GetWindow(this),
            "Tạo nhật ký an toàn mới cho các thao tác tiếp theo?\n\nGiữ nguyên toàn bộ nhật ký và bản sao cũ. Không tự dùng bản ghi cũ để khôi phục hoặc cấp quyền thay đổi. Không xóa dữ liệu, không sửa quyền nhật ký cũ.\n\nCác thay đổi mới được ghi vào nhật ký mới và vẫn cần xem trước, xác nhận.",
            "Khôi phục khả năng ghi nhật ký", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
        { await _model.RecoverJournalAsync(); }
    }
    private async void DeleteStorageSelection(object sender, RoutedEventArgs args) => await DeleteStorageSelectionAsync();
    internal async Task DeleteStorageSelectionAsync()
    {
        if (!_model.CanDeepPreview) { return; }
        foreach (var entry in _model.DeepBrowseRows.Where(entry => entry.Selected)) { _model.SelectStorage(entry); }
        var plan = await _model.PreviewStorageDeleteAsync(); if (plan is null) { return; }
        if (plan.Targets.Count == 0)
        {
            ProductMessage.Show(Window.GetWindow(this), "Không có tệp đủ điều kiện xóa.\n\n" + string.Join('\n', plan.Skipped), "Tệp được giữ lại", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_confirmStorage(plan)) { await _model.ExecuteStorageDeleteAsync(plan, Window.GetWindow(this) is { } window ? new System.Windows.Interop.WindowInteropHelper(window).Handle : 0); }
    }
    private bool ConfirmStorageDelete(StorageDeletePlan plan)
    {
        var owner = Window.GetWindow(this);
        var dialog = new Window { Owner = owner, Title = "Xem trước xóa", Width = Math.Min(820, owner?.ActualWidth * .9 ?? 820), Height = Math.Min(650, owner?.ActualHeight * .85 ?? 650), WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = (Brush)new BrushConverter().ConvertFromString("#0D1928")! };
        var grid = new Grid { Margin = new Thickness(22) };
        foreach (var height in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) { grid.RowDefinitions.Add(new() { Height = height }); }
        grid.Children.Add(new TextBlock { Text = plan.Summary, FontSize = 18, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });
        var options = new StackPanel(); var recycle = new RadioButton { Content = "Chuyển vào Thùng rác · mặc định", IsChecked = true, Foreground = Brushes.LightSteelBlue, Margin = new Thickness(0, 0, 0, 10) };
        var permanent = new RadioButton { Content = "Xóa vĩnh viễn · không có bản sao khôi phục", Foreground = Brushes.LightSalmon, Margin = new Thickness(0, 0, 0, 14) };
        options.Children.Add(recycle); options.Children.Add(permanent); Grid.SetRow(options, 1); grid.Children.Add(options);
        var text = new DataGrid { IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false, AutoGenerateColumns = false, EnableRowVirtualization = true, EnableColumnVirtualization = true, RowHeight = 30, Style = (Style)FindResource("ExpertTable"),
            ItemsSource = plan.Targets.SelectMany(target => target.Entries.Select(entry => new { Kind = entry.Directory ? "Thư mục" : "Tệp", Path = entry.Path, Size = entry.Directory ? "—" : StorageEntry.FormatSize(entry.Facts.Length) }))
                .Concat(plan.Skipped.Select(reason => new { Kind = "Giữ lại", Path = reason, Size = "—" })).ToArray() };
        text.Columns.Add(new DataGridTextColumn { Header = "Loại", Binding = new Binding("Kind"), Width = 85 });
        var pathStyle = new Style(typeof(TextBlock)); pathStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis)); pathStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding("Path")));
        text.Columns.Add(new DataGridTextColumn { Header = "Đường dẫn", Binding = new Binding("Path"), ElementStyle = pathStyle, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        text.ClipboardCopyMode = DataGridClipboardCopyMode.IncludeHeader;
        text.Columns.Add(new DataGridTextColumn { Header = "Dung lượng", Binding = new Binding("Size"), Width = 100 });
        ScrollViewer.SetCanContentScroll(text, true); VirtualizingPanel.SetIsVirtualizing(text, true);
        Grid.SetRow(text, 2); grid.Children.Add(text);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = "Hủy", IsCancel = true, IsDefault = true, Style = (Style)FindResource("Action") };
        var execute = new Button { Content = "Chuyển vào Thùng rác", Style = (Style)FindResource("Action") };
        permanent.Checked += (_, _) => execute.Content = "Xác nhận xóa vĩnh viễn"; recycle.Checked += (_, _) => execute.Content = "Chuyển vào Thùng rác";
        execute.Click += (_, _) => { plan.Mode = permanent.IsChecked == true ? StorageDeleteMode.Permanent : StorageDeleteMode.Recycle; dialog.DialogResult = true; };
        buttons.Children.Add(cancel); buttons.Children.Add(execute); Grid.SetRow(buttons, 3); grid.Children.Add(buttons); dialog.Content = grid; UiText.AttachRoot(dialog);
        return dialog.ShowDialog() == true;
    }
    internal void ShowStorageTree() { StorageTreeMode.IsChecked = true; _model.DeepTreeMode = true; }
    private void ResetStorageFilters(object sender, RoutedEventArgs args)
    { StorageCategory.SelectedIndex = 0; StorageSearch.Text = ""; }
    private string _storageFilter = "tree";
    private void StorageFilterChanged(object sender, RoutedEventArgs args)
    {
        if (sender is RadioButton { Tag: string filter })
        {
            _storageFilter = filter;
            if (_model is not null)
            {
                if (filter == "tree") { StorageCategory.SelectedIndex = 0; StorageSearch.Text = ""; }
                _model.DeepTreeMode = filter == "tree"; _model.DeepFilter = filter;
            }
            UpdateStorageTable();
        }
    }
    private void StorageOrderChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_model is null) { return; }
        _treeScope = null;
        _model.DeepOrder = Math.Max(0, StorageOrder.SelectedIndex);
    }
    private async void ExpandStorageRow(object sender, RoutedEventArgs args)
    {
        if (sender is Button { Tag: StorageDisplayRow { Directory: true } row }) { await _model.OpenDeepFolderAsync(row.Path); args.Handled = true; }
    }
    private void UpdateStorageTable()
    {
        if (DeepStorageViewTable1 is null || _model is null) { return; }
        var useTree = _storageFilter == "tree" && _model.DeepSearch.Length == 0 && _model.DeepCategory == "Tất cả" && !_model.DeepRunning && !_model.DeepQueryRunning && !_model.DeepNeedsRescan && _model.DeepVisualSnapshot is not null;
        StorageTree.Visibility = StorageTreeHeader.Visibility = useTree ? Visibility.Visible : Visibility.Collapsed;
        DeepStorageViewTable1.Visibility = useTree ? Visibility.Collapsed : Visibility.Visible;
        if (useTree)
        {
            var focused = StorageTree.SelectedItem as StorageTreeRow;
            StorageItemReason.Text = focused?.Entry?.Reason ?? "Chọn tệp hoặc thư mục để xem trước.";
            CopyStorageButton.IsEnabled = focused?.Entry is not null;
            CopyStorageButton.Visibility = focused?.Entry is not null ? Visibility.Visible : Visibility.Collapsed;
        }
        StoragePageBar.Visibility = useTree ? Visibility.Collapsed : Visibility.Visible;
        ContinueStorageButton.Visibility = _model.CanDeepContinue ? Visibility.Visible : Visibility.Collapsed;
        var before = (DeepStorageViewTable1.SelectedItem as StorageDisplayRow)?.Path;
        var scan = _model.DeepVisualSnapshot;
        var rows = _model.DeepQueryRunning ? [] : _model.HasDeepIndex ? _model.DeepBrowseRows : (scan?.Files ?? []).Where(entry => entry.Path.Contains(_model.DeepSearch, StringComparison.OrdinalIgnoreCase) && (_model.DeepCategory == "Tất cả" || entry.Category == _model.DeepCategory)).ToArray();
        var observed = _model.DeepBrowseBytes > 0 ? _model.DeepBrowseBytes : scan?.Bytes ?? 0;
        var visible = rows.Select(entry => new StorageDisplayRow(entry.Path, entry, observed)).ToArray();
        DeepStorageViewTable1.ItemsSource = visible;
        DeepStorageViewTable1.SelectedItem = visible.FirstOrDefault(row => row.Path.Equals(before, StringComparison.OrdinalIgnoreCase));
        if (!_model.DeepRunning && DeepStorageViewTable1.SelectedItem is null && visible.Length > 0) { DeepStorageViewTable1.ScrollIntoView(visible[0]); }
        StorageEmpty.Visibility = visible.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        StorageEmpty.Text = _model.DeepQueryRunning ? "Đang lọc dữ liệu đã quét…" : _model.DeepNeedsRescan && !_model.DeepRunning ? "Kết quả cũ đã hết hiệu lực. Bấm Quét để cập nhật danh sách và bản đồ." : scan is null ? "Chọn ổ đĩa hoặc thư mục để bắt đầu." : _model.DeepRunning ? "Đang đọc dung lượng…" : "Không có tệp khớp bộ lọc. Thử Tất cả hoặc đổi từ khóa.";
    }
    internal bool ConfirmCleanup(CleanerPlan plan)
    {
        var owner = Window.GetWindow(this);
        var dialog = new Window { Owner = owner, Title = plan.RecoverFiles ? "Xem trước dọn phần dư · có bản sao" : "Xem trước Deep Storage · xóa vĩnh viễn", Width = Math.Min(800, owner.ActualWidth * .9), Height = Math.Min(640, owner.ActualHeight * .85), WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = System.Windows.Media.Brushes.MidnightBlue };
        var grid = new Grid { Margin = new Thickness(20) }; grid.RowDefinitions.Add(new() { Height = GridLength.Auto }); grid.RowDefinitions.Add(new()); grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var heading = new TextBlock { Text = plan.RecoverFiles ? "Lưu bản sao đã kiểm chứng trước khi dọn tệp đã chọn" : "Có thể là dữ liệu cá nhân — đọc đúng từng tệp trước khi xác nhận", Foreground = System.Windows.Media.Brushes.White, FontSize = 18, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) }; grid.Children.Add(heading);
        var text = new TextBox { Text = plan.Preview + (plan.Skipped.Count > 0 ? "\n\nBỏ qua:\n" + string.Join('\n', plan.Skipped) : ""), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Foreground = System.Windows.Media.Brushes.LightSteelBlue, Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0) }; Grid.SetRow(text, 1); grid.Children.Add(text);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var cancel = new Button { Content = "Hủy", IsCancel = true, IsDefault = true, Style = (Style)FindResource("Action") };
        var execute = new Button { Content = plan.RecoverFiles ? "Sao lưu & dọn tệp" : "Xác nhận xóa vĩnh viễn", IsEnabled = plan.Targets.Count > 0, Style = (Style)FindResource("Action") };
        execute.Click += (_, _) => dialog.DialogResult = true; buttons.Children.Add(cancel); buttons.Children.Add(execute); Grid.SetRow(buttons, 2); grid.Children.Add(buttons); dialog.Content = grid;
        UiText.AttachRoot(dialog);
        return dialog.ShowDialog() == true;
    }
}

// Presentation labels retain the original backend category semantics.
public sealed class StorageCategoryConverter : IValueConverter
{
    public bool Labels { get; set; }
    public bool Icons { get; set; }
    public bool Backgrounds { get; set; }
    public bool Borders { get; set; }
    internal static string Label(string category) => category switch { "Protected" => "Giữ lại", "Recommended" => "Ứng viên Temp", "Safe" => "Temp cần xem", "Context" => "Chưa đo tổng", _ => "Tự xem xét" };
    internal static Brush Brush(string category) => StorageAppearance.Brush(category switch { "Protected" => "#C0A6F5", "Recommended" => "#70D8A7", "Safe" => "#72C5F4", "Context" => "#91A5BB", _ => "#F1C774" });
    internal static Geometry Symbol(string category) => Geometry.Parse(category switch
    {
        "Protected" => "M4,7 V4 A4,4 0 0 1 12,4 V7 M2,7 H14 V15 H2 Z M8,10 V12",
        "Recommended" => "M2,14 Q1,2 14,1 Q15,13 3,13 M2,14 L11,5",
        "Safe" => "M8,1 L14,4 V8 Q14,12 8,15 Q2,12 2,8 V4 Z M8,5 V9 L10,10",
        "Context" => "M8,1 A7,7 0 1 1 8,15 A7,7 0 1 1 8,1 M6,5 Q6,3 8,3 Q11,3 10,6 L8,8 V9 M8,11 V12",
        _ => "M2,1 L13,9 L8,10 L6,15 Z M8,10 L11,15"
    });
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var category = value as string ?? "Context";
        if (Icons) { return Symbol(category); } if (Labels) { return Label(category); }
        var brush = Brush(category);
        if ((!Backgrounds && !Borders) || brush is not SolidColorBrush solid) { return brush; }
        var color = solid.Color; color.A = Borders ? (byte)80 : (byte)36; var background = new SolidColorBrush(color); background.Freeze(); return background;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

// A bounded view of existing scan evidence; contextual ancestors never fabricate measured size.
internal sealed class StorageDisplayRow(string path, StorageEntry? entry, long observedBytes) : INotifyPropertyChanged
{
    internal StorageEntry? Entry => entry;
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Path { get; } = path.Length == 2 && path[1] == ':' ? path + "\\" : path;
    public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\')) is { Length: > 0 } name ? name : Path;
    public bool Directory => entry?.Directory ?? true;
    public bool HasMeasurement => entry is not null;
    public long Bytes => entry?.Bytes ?? -1;
    public string Size => entry?.Size ?? "—";
    public DateTimeOffset Modified => entry?.Modified ?? DateTimeOffset.MinValue;
    public string Category => entry?.Category ?? "Context";
    public string Reason => entry?.Reason ?? "Nhánh dẫn đến dữ liệu đã giữ lại; chưa có phép đo tổng thư mục này. Chỉ xem, không xóa.";
    public string ActionHint => entry?.ActionHint ?? "Mở nhánh để xem";
    public string KindText => Directory ? "Thư mục" : "Tệp " + System.IO.Path.GetExtension(Path);
    public string ScopeText => Directory ? $"{Children.Count} mục con trong cây đã giữ" : entry?.Partial == true ? "Số đo một phần" : "Metadata đã đọc";
    public bool CanSelect => entry?.CanSelect == true;
    public bool Selected { get => entry?.Selected == true; set { if (entry is null) { return; } entry.Selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    public string FileCountText => Directory ? (entry?.FileCount ?? 0).ToString("N0", CultureInfo.CurrentCulture) : "1";
    public double PercentValue => Bytes >= 0 && observedBytes > 0 ? Math.Clamp(100d * Bytes / observedBytes, 0, 100) : 0;
    public string Percentage => Bytes >= 0 && observedBytes > 0 ? $"{Math.Clamp(100d * Bytes / observedBytes, 0, 100):0.0}%" : "—";
    public int Depth { get; set; }
    public Thickness Indent => new(Depth * 14, 0, 0, 0);
    public List<StorageDisplayRow> Children { get; } = [];
    public bool HasChildren => Children.Count > 0;
    private bool _expanded;
    public bool Expanded { get => _expanded; set { _expanded = value; PropertyChanged?.Invoke(this, new(nameof(Arrow))); } }
    public string Arrow => HasChildren ? Expanded ? "⌄" : "›" : "";
    public Geometry Icon => Geometry.Parse(Directory ? "M0,3 L7,3 10,6 22,6 22,18 0,18 Z" : "M3,1 L13,1 19,7 19,21 3,21 Z M13,1 L13,7 19,7");
    public Brush IconBrush => StorageAppearance.TypeBrush(entry);
}

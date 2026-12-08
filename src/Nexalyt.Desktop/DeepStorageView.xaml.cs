using System.ComponentModel;
using System.Windows.Automation.Peers;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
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
    private UninstallerView? _uninstaller;
    private ServicesAutorunsView? _services;
    private WinUtilEmbeddedView? _winUtil;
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
        ExpertToolTitle.Text = new[] { "Phân tích ổ đĩa (Deep Storage)", "Gỡ ứng dụng chuyên sâu", "Dịch vụ & Tác vụ", "WinUtil" }[index];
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
    internal DeepStorageView(MaintenanceViewModel model, Func<StorageDriveChoice[]>? readDrives = null)
    {
        InitializeComponent(); _model = model; _readDrives = readDrives; DataContext = model;
        Loaded += async (_, _) => { _model.PropertyChanged -= StorageModelChanged; _model.PropertyChanged += StorageModelChanged; RefreshStoragePresentation(); if (Window.GetWindow(this) is not null && ExpertTools.SelectedIndex == 0 && !_model.DeepDrivesLoaded) { await _model.LoadDeepDrivesAsync(_readDrives); } };
        Unloaded += (_, _) => { _model.PropertyChanged -= StorageModelChanged; foreach (var row in _storageRows) { row.PropertyChanged -= StorageFileChanged; } _storageRows = []; };
    }
    // Bounded presentation of the existing retained scan result; no extra traversal or collector.
    private IReadOnlyList<StorageEntry> _storageRows = [];
    private StorageScanResult? _chartedSnapshot;
    private static readonly string[] MapColors = ["#6434C8", "#125DB8", "#008D9F", "#997012", "#17784D", "#375267"];
    private void StorageLayoutChanged(object sender, SizeChangedEventArgs args)
    {
        // Only the result table/detail scroll. Compress secondary charts first on short windows.
        var occupied = StorageLayout.RowDefinitions.Where((_, index) => index is not (1 or 3)).Sum(row => row.ActualHeight);
        var available = StorageLayout.ActualHeight - occupied;
        StorageChartRow.Height = new GridLength(available < 300 ? 0 : available < 390 ? 112 : 172);
    }
    private void ShowStorageOptions(object sender, RoutedEventArgs args) => StorageOptions.IsOpen = !StorageOptions.IsOpen;
    private void ShowStorageEvidence(object sender, RoutedEventArgs args) => StorageEvidence.IsOpen = !StorageEvidence.IsOpen;
    private void MapSizeChanged(object sender, SizeChangedEventArgs args) => DrawStorageMap();
    private void StorageModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MaintenanceViewModel.CanDeepStart) && IsLoaded && ExpertTools.SelectedIndex == 0 &&
            !_model.DeepDrivesLoaded && _model.CanDeepStart) { _ = _model.LoadDeepDrivesAsync(_readDrives); }
        if (args.PropertyName is nameof(MaintenanceViewModel.DeepRows) or nameof(MaintenanceViewModel.CanDeepCancel)) { RefreshStoragePresentation(); }
    }
    private async void ReloadStorageDrives(object sender, RoutedEventArgs args) => await _model.LoadDeepDrivesAsync(_readDrives);
    private void StorageFileChanged(object? sender, PropertyChangedEventArgs args) => RefreshStorageSelection();
    private void RefreshStorageSelection()
    {
        _storagePlan = null; StorageDeleteButton.IsEnabled = false;
        var selected = _storageRows.Where(r => r.Selected && r.CanSelect).ToArray();
        var temp = selected.Count(row => row.Category is "Safe" or "Recommended");
        var manual = selected.Length - temp;
        StorageSelected.Text = selected.Length == 0 ? "Chưa chọn tệp" :
            $"{temp} ứng viên Temp · {manual} tệp tự chọn · {MaintenanceInspection.Size(selected.Sum(row => row.Bytes))}";
    }
    private void RefreshStoragePresentation()
    {
        foreach (var row in _storageRows) { row.PropertyChanged -= StorageFileChanged; }
        _storageRows = _model.DeepVisualSnapshot?.Files ?? [];
        foreach (var row in _storageRows) { row.PropertyChanged += StorageFileChanged; }

        UpdateStorageTable();

        RefreshStorageSelection();
        if (StorageRing.Children.Count == 0 || !ReferenceEquals(_chartedSnapshot, _model.DeepVisualSnapshot))
        {
            _chartedSnapshot = _model.DeepVisualSnapshot;
            DrawStorageRing();
            DrawStorageMap();
        }
    }
    private static TextBlock ChartText(string text, double size = 12) => new() { Text = text, FontSize = size, Foreground = Brushes.LightSteelBlue, TextWrapping = TextWrapping.Wrap };
    private void DrawStorageRing()
    {
        StorageRing.Children.Clear(); StorageLegend.Children.Clear();
        StorageRing.Children.Add(new Ellipse { Width = 126, Height = 126, Stroke = new SolidColorBrush(Color.FromRgb(29, 51, 70)), StrokeThickness = 20, Margin = new Thickness(10) });
        var scan = _model.DeepVisualSnapshot;
        StorageDistributionTitle.Text = scan?.Roots.Count == 1 ? "Phân bố dung lượng · " + scan.Roots[0] : "Phân bố dung lượng đã đọc";
        if (scan is null || scan.Bytes <= 0)
        {
            ObservedBytes.Text = scan is null ? "Chưa phân tích · dữ liệu thực sẽ hiện sau khi quét" : "Chưa đọc được dung lượng để tính tỷ lệ";
            StorageLegend.Children.Add(ChartText("Quét một nguồn để xem dung lượng và các nhóm dữ liệu đã nhận diện.", 11)); return;
        }
        ObservedBytes.Text = $"{MaintenanceInspection.Size(scan.Bytes)} logic · " + (scan.Cancelled ? "Đã dừng, kết quả một phần" : scan.Partial ? "Kết quả một phần" : "Đã đọc xong phạm vi chọn");
        // Disjoint retained folders + uncovered retained files partition part of observed logical bytes.
        // The remainder is explicitly unclassified; no attribution from file names or invented reclaim estimate.
        var folders = new List<StorageEntry>();
        foreach (var row in scan.Directories.OrderBy(r => r.Path.Count(c => c == '\\')).ThenByDescending(r => r.Bytes))
        {
            if (scan.Roots.Any(r => string.Equals(r.TrimEnd('\\'), row.Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) || folders.Any(f => Under(row.Path, f.Path))) { continue; }
            folders.Add(row);
        }
        static bool Under(string path, string root) => !string.IsNullOrWhiteSpace(root) && (path.TrimEnd('\\') + "\\").StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var apps = new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) };
        var users = System.IO.Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var temp = SafeCleaner.Root("Temp tài khoản");
        int Group(string path) => Under(path, temp) ? 3 : apps.Any(root => Under(path, root)) ? 0 : Under(path, windows) ? 1 : users is not null && Under(path, users) ? 2 : 4;
        long[] bytes = new long[5];
        foreach (var row in folders.Concat(scan.Files.Where(r => !folders.Any(f => Under(r.Path, f.Path)))))
        {
            var category = Group(row.Path);
            if (category != 4) { bytes[category] = checked(bytes[category] + row.Bytes); }
        }
        var assigned = bytes.Sum();
        if (assigned > scan.Bytes) { Array.Clear(bytes); assigned = 0; ObservedBytes.Text += " · chưa đủ căn cứ phân nhóm"; }
        bytes[4] = scan.Bytes - assigned;
        string[] names = ["Ứng dụng", "Hệ thống Windows", "Người dùng (Users)", "Trong thư mục Temp", "Khác / chưa phân nhóm"];
        string[] colors = ["#9748F2", "#258BEA", "#0DCCD8", "#F1BE38", "#44BB92"];
        double angle = -90;
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] <= 0) { continue; }
            var fraction = (double)bytes[i] / scan.Bytes;
            var sweep = Math.Min(359.999, fraction * 360);
            var brush = (Brush)new BrushConverter().ConvertFromString(colors[i])!;
            Point Position(double degrees) => new(73 + 63 * Math.Cos(degrees * Math.PI / 180), 73 + 63 * Math.Sin(degrees * Math.PI / 180));
            var geometry = new PathGeometry([new PathFigure(Position(angle), [new ArcSegment(Position(angle + sweep), new Size(63, 63), 0, sweep > 180, SweepDirection.Clockwise, true)], false)]);
            StorageRing.Children.Add(new System.Windows.Shapes.Path { Data = geometry, Stroke = brush, StrokeThickness = 20, ToolTip = $"{names[i]} · {MaintenanceInspection.Size(bytes[i])} · {fraction:P1} phần đã đọc" });
            angle += sweep;
            var line = new Grid { Margin = new Thickness(0, 1, 0, 1), ToolTip = names[i] + " · " + MaintenanceInspection.Size(bytes[i]) + " · tỷ lệ của dung lượng logic đã đọc" };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) }); line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) }); line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(55) });
            line.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = brush, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center });
            var name = ChartText(names[i], 11); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis; name.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(name, 1); line.Children.Add(name);
            var size = ChartText(MaintenanceInspection.Size(bytes[i]), 11); size.FontWeight = FontWeights.SemiBold; size.HorizontalAlignment = HorizontalAlignment.Right; size.TextWrapping = TextWrapping.NoWrap; Grid.SetColumn(size, 2); line.Children.Add(size);
            var percent = ChartText($"({fraction:P1})", 11); percent.Foreground = (Brush)new BrushConverter().ConvertFromString("#8EAAC0")!; percent.HorizontalAlignment = HorizontalAlignment.Right; percent.TextWrapping = TextWrapping.NoWrap; Grid.SetColumn(percent, 3); line.Children.Add(percent);
            StorageLegend.Children.Add(line);
        }
        var center = new StackPanel { Width = 114, Margin = new Thickness(16, 55, 0, 0) };
        center.Children.Add(new TextBlock { Text = MaintenanceInspection.Size(scan.Bytes), FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextAlignment = TextAlignment.Center });
        center.Children.Add(new TextBlock { Text = "Đã đọc", FontSize = 12, Foreground = Brushes.LightSteelBlue, TextAlignment = TextAlignment.Center }); StorageRing.Children.Add(center);
    }
    private void DrawStorageMap()
    {
        if (FolderMap is null || _model is null) { return; }
        FolderMap.Children.Clear(); FolderMap.ColumnDefinitions.Clear(); FolderMap.RowDefinitions.Clear();
        var scan = _model.DeepVisualSnapshot;
        var folders = new List<StorageEntry>();
        foreach (var row in (scan?.Directories ?? []).OrderBy(r => r.Path.Count(c => c == '\\')).ThenByDescending(r => r.Bytes))
        {
            if (row.Bytes <= 0 || scan!.Roots.Any(r => string.Equals(r.TrimEnd('\\'), row.Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) || folders.Any(f => (row.Path.TrimEnd('\\') + "\\").StartsWith(f.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) { continue; }
            folders.Add(row);
        }
        var top = folders.OrderByDescending(r => r.Bytes).Take(6).ToArray();
        if (top.Length == 0) { var empty = ChartText("Các thư mục lớn sẽ xuất hiện sau khi phân tích.\nKhông xóa thư mục qua công cụ này."); empty.VerticalAlignment = VerticalAlignment.Center; FolderMap.Children.Add(empty); return; }
        // Equal, labelled tiles are an ordered ranking, not a misleading proportional treemap.
        var columns = top.Length <= 3 ? top.Length : 3;
        var rows = (top.Length + columns - 1) / columns;
        for (var column = 0; column < columns; column++) { FolderMap.ColumnDefinitions.Add(new ColumnDefinition()); }
        for (var line = 0; line < rows; line++) { FolderMap.RowDefinitions.Add(new RowDefinition()); }
        var index = 0;
        foreach (var row in top)
        {
            var tile = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tile.Children.Add(new TextBlock { Text = System.IO.Path.GetFileName(row.Path.TrimEnd('\\')), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis });
            tile.Children.Add(new TextBlock { Text = row.Size, Foreground = Brushes.White, FontSize = 11, LineHeight = 15, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis });
            var block = new Border { Background = (Brush)new BrushConverter().ConvertFromString(MapColors[index])!, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 5, 4), ToolTip = row.Path + "\n" + row.Size + " · " + row.Reason, Child = tile };
            Grid.SetColumn(block, index % columns); Grid.SetRow(block, index / columns); index++; FolderMap.Children.Add(block);
        }
    }
    private void StorageRowChanged(object sender, SelectionChangedEventArgs args)
    {
        if (StorageItemName is null) { return; }
        var row = DeepStorageViewTable1.SelectedItem as StorageDisplayRow;
        StorageItemName.Text = row?.Name ?? "Chọn một mục trong danh sách";
        StorageItemModified.Text = row is { Directory: false, HasMeasurement: true } ? "Sửa đổi: " + row.Modified.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.CurrentCulture) : row is null ? "" : "Thư mục · chỉ xem, không xóa đệ quy";
        OpenStorageButton.IsEnabled = row is not null; CopyStorageButton.IsEnabled = row is not null; CopyStorageButton.Content = "Sao chép đường dẫn";
    }
    private void OpenStorageFolder(object sender, RoutedEventArgs args)
    {
        if (DeepStorageViewTable1.SelectedItem is not StorageDisplayRow row) { return; }
        var folder = row.Directory ? row.Path : System.IO.Path.GetDirectoryName(row.Path);
        if (string.IsNullOrWhiteSpace(folder)) { return; }
        try
        {
            WindowsMaintenanceTools.OpenFolder(folder);
        }
        catch (Exception error) when (error is Win32Exception or IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { OpenStorageButton.Content = "Không mở được thư mục"; }
    }
    private void CopyStoragePath(object sender, RoutedEventArgs args)
    {
        if (DeepStorageViewTable1.SelectedItem is not StorageDisplayRow row) { return; }
        try { Clipboard.SetText(row.Path); CopyStorageButton.Content = "Đã sao chép"; }
        catch (System.Runtime.InteropServices.COMException) { CopyStorageButton.Content = "Clipboard bận · thử lại"; }
    }
    private async void ReadDrives(object sender, RoutedEventArgs args) => await _model.LoadDeepDrivesAsync(_readDrives);
    private async void ScanDrives(object sender, RoutedEventArgs args) => await _model.StartDeepAsync();
    private async void PreviousStoragePage(object sender, RoutedEventArgs args) => await _model.PreviousDeepPageAsync();
    private async void ContinueStorageScan(object sender, RoutedEventArgs args) => await _model.ContinueDeepAsync();
    private async void NextStoragePage(object sender, RoutedEventArgs args) => await _model.NextDeepPageAsync();
    private void CancelDeep(object sender, RoutedEventArgs args) => _model.CancelDeep();
    private async void ScanFolder(object sender, RoutedEventArgs args)
    {
        if (!_model.CanDeepStart) { return; }
        StorageOptions.IsOpen = false;
        var dialog = new OpenFolderDialog { Title = "Chọn thư mục để phân tích chỉ đọc", Multiselect = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) { await _model.StartDeepRootsAsync([dialog.FolderName]); }
    }
    private void ShowHistory(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenMaintenanceHistory(); } }
    private async void RecoverJournal(object sender, RoutedEventArgs args)
    {
        if (_model.CanRecoverJournal && ProductMessage.Show(Window.GetWindow(this),
            "Tạo nhật ký an toàn mới cho các thao tác tiếp theo?\n\nGiữ nguyên toàn bộ nhật ký và bản sao cũ. Không tự dùng bản ghi cũ để khôi phục hoặc cấp quyền thay đổi. Không xóa dữ liệu, không sửa quyền nhật ký cũ.\n\nCác thay đổi mới được ghi vào nhật ký mới và vẫn cần xem trước, xác nhận.",
            "Khôi phục khả năng ghi nhật ký", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
        { await _model.RecoverJournalAsync(); }
    }
    private CleanerPlan? _storagePlan;
    private async void PreviewDeep(object sender, RoutedEventArgs args)
    {
        _storagePlan = null; StorageDeleteButton.IsEnabled = false;
        var plan = await _model.PreviewDeepAsync(); if (plan is null) { return; }
        var owner = Window.GetWindow(this);
        var dialog = new Window { Owner = owner, Title = "Xem trước · chưa xóa dữ liệu", Width = Math.Min(760, owner.ActualWidth * .9), Height = Math.Min(540, owner.ActualHeight * .85), WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = (Brush)new BrushConverter().ConvertFromString("#0D1F32")! };
        var layout = new DockPanel { Margin = new Thickness(20) };
        var close = new Button { Content = "Đóng xem trước", IsCancel = true, IsDefault = true, Style = (Style)FindResource("Action"), HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(close, Dock.Bottom); layout.Children.Add(close);
        layout.Children.Add(new TextBox { Text = plan.Preview + (plan.Skipped.Count > 0 ? "\n\nBỏ qua:\n" + string.Join('\n', plan.Skipped) : ""), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.Transparent, Foreground = Brushes.LightSteelBlue, BorderThickness = new Thickness(0) });
        dialog.Content = layout; UiText.AttachRoot(dialog); dialog.ShowDialog();
        _storagePlan = plan; StorageDeleteButton.IsEnabled = plan.Targets.Count > 0 && _model.CanDeepPreview;
    }
    private async void DeleteStorageSelection(object sender, RoutedEventArgs args)
    {
        var plan = _storagePlan; if (plan is null || !_model.CanDeepPreview) { return; }
        _storagePlan = null; StorageDeleteButton.IsEnabled = false;
        if (ConfirmCleanup(plan)) { await _model.ExecuteDeepAsync(plan); }
    }
    private string _storageFilter = "tree";
    private StorageScanResult? _storageTreeSnapshot;
    private readonly Dictionary<string, StorageDisplayRow> _storageTree = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<StorageDisplayRow> _storageRoots = [];
    private bool _storageTreeTruncated;
    private void StorageFilterChanged(object sender, RoutedEventArgs args)
    {
        if (sender is RadioButton { Tag: string filter }) { _storageFilter = filter; if (_model is not null) { _model.DeepFilter = filter; } UpdateStorageTable(); }
    }
    private void StorageOrderChanged(object sender, SelectionChangedEventArgs args) { if (_model is not null) { _model.DeepOrder = Math.Max(0, StorageOrder.SelectedIndex); UpdateStorageTable(); } }
    private void ExpandStorageRow(object sender, RoutedEventArgs args)
    {
        if (sender is Button { Tag: StorageDisplayRow row }) { row.Expanded = !row.Expanded; UpdateStorageTable(); args.Handled = true; }
    }
    private void UpdateStorageTable()
    {
        if (DeepStorageViewTable1 is null || _model is null) { return; }
        var scan = _model.DeepVisualSnapshot;
        if (!ReferenceEquals(scan, _storageTreeSnapshot))
        {
            _storageTreeSnapshot = scan; _storageTree.Clear(); _storageRoots.Clear(); _storageTreeTruncated = false;
            if (scan is not null)
            {
                var measured = scan.Directories.Concat(scan.Files).GroupBy(r => r.Path.TrimEnd('\\'), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);
                var scope = scan.Roots.Select(r => r.TrimEnd('\\')).ToHashSet(StringComparer.OrdinalIgnoreCase);
                StorageDisplayRow? AddPath(string path)
                {
                    path = path.TrimEnd('\\');
                    if (_storageTree.TryGetValue(path, out var found)) { return found; }
                    if (_storageTree.Count >= 4096) { _storageTreeTruncated = true; return null; }
                    StorageDisplayRow? parent = null;
                    if (!scope.Contains(path))
                    {
                        var parentPath = System.IO.Path.GetDirectoryName(path);
                        if (!string.IsNullOrWhiteSpace(parentPath)) { parent = AddPath(parentPath); if (parent is null) { return null; } }
                    }
                    if (_storageTree.Count >= 4096) { _storageTreeTruncated = true; return null; }
                    var node = new StorageDisplayRow(path, measured.GetValueOrDefault(path), scan.Bytes) { Expanded = scope.Contains(path) };
                    _storageTree[path] = node;
                    if (parent is null) { _storageRoots.Add(node); } else { parent.Children.Add(node); }
                    return node;
                }
                foreach (var entry in scan.Directories.Concat(scan.Files)) { AddPath(entry.Path); }
            }
        }
        var before = (DeepStorageViewTable1.SelectedItem as StorageDisplayRow)?.Path;
        IEnumerable<StorageDisplayRow> Order(IEnumerable<StorageDisplayRow> rows) => StorageOrder?.SelectedIndex switch
        {
            1 => rows.OrderBy(r => r.Bytes < 0 ? long.MaxValue : r.Bytes).ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase),
            2 => rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase),
            3 => rows.OrderByDescending(r => r.Modified).ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase),
            _ => rows.OrderByDescending(r => r.Bytes).ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase)
        };
        var query = _model.DeepSearch.Trim();
        var visible = new List<StorageDisplayRow>();
        if (_storageFilter == "tree")
        {
            var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var filtering = query.Length > 0 || _model.DeepCategory != "Tất cả";
            if (filtering)
            {
                foreach (var node in _storageTree.Values.Where(r => r.Path.Contains(query, StringComparison.OrdinalIgnoreCase) && (_model.DeepCategory == "Tất cả" || r.Category == _model.DeepCategory)))
                {
                    for (var path = node.Path; !string.IsNullOrEmpty(path); path = System.IO.Path.GetDirectoryName(path)) { matches.Add(path.TrimEnd('\\')); }
                }
            }
            void Visit(StorageDisplayRow row, int depth)
            {
                if (filtering && !matches.Contains(row.Path.TrimEnd('\\'))) { return; }
                row.Depth = Math.Min(depth, 12); visible.Add(row);
                if (row.Expanded || filtering) { foreach (var child in Order(row.Children)) { Visit(child, depth + 1); } }
            }
            foreach (var root in Order(_storageRoots)) { Visit(root, 0); }
        }
        else
        {
            var cutoff = (scan?.At ?? DateTimeOffset.UtcNow).AddDays(-30);
            var files = (scan?.Files ?? []).Select(entry => new StorageDisplayRow(entry.Path, entry, scan!.Bytes)).Where(r => !r.Directory && r.HasMeasurement && (_model.DeepCategory == "Tất cả" || r.Category == _model.DeepCategory) && (query.Length == 0 || r.Path.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .Where(r => _storageFilter switch { "large" => r.Bytes >= 1024L * 1024 * 1024, "old" => r.Modified <= cutoff, "temp" => r.Category is "Safe" or "Recommended", _ => true });
            foreach (var row in Order(files)) { row.Depth = 0; visible.Add(row); }
        }
        DeepStorageViewTable1.ItemsSource = visible;
        DeepStorageViewTable1.SelectedItem = visible.FirstOrDefault(r => string.Equals(r.Path, before, StringComparison.OrdinalIgnoreCase));
        StorageEmpty.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        StorageEmpty.Text = scan is null ? "Chọn nguồn rồi bấm Phân tích." : "Không có mục khớp trong dữ liệu đã giữ lại. Không đồng nghĩa ổ đĩa rỗng.";
        StorageTreeNote.Text = scan is null ? "Cây từ kết quả quét · thư mục chỉ xem" : _storageTreeTruncated ? "Cây đã chạm giới hạn 4.096 nút · dùng bộ lọc tệp để xem danh sách đã giữ" : $"{scan.Files.Count} tệp / {scan.Directories.Count} thư mục lớn được giữ lại · cây không phải toàn bộ ổ";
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
    internal static string Label(string category) => category switch { "Protected" => "Được bảo vệ", "Recommended" => "Ứng viên Temp", "Safe" => "Temp cần xem", "Context" => "Chưa đo tổng", _ => "Tệp tự chọn" };
    internal static Brush Brush(string category) => (Brush)new BrushConverter().ConvertFromString(category switch { "Protected" => "#A23E55", "Recommended" => "#087B69", "Safe" => "#187C90", "Context" => "#3A5369", _ => "#A07A25" })!;
    internal static Geometry Symbol(string category) => Geometry.Parse(category switch
    {
        "Protected" => "M4,7 V4 A4,4 0 0 1 12,4 V7 M2,7 H14 V15 H2 Z M8,10 V12",
        "Recommended" => "M2,14 Q1,2 14,1 Q15,13 3,13 M2,14 L11,5",
        "Safe" => "M8,1 L14,4 V8 Q14,12 8,15 Q2,12 2,8 V4 Z M8,5 V9 L10,10",
        "Context" => "M8,1 A7,7 0 1 1 8,15 A7,7 0 1 1 8,1 M6,5 Q6,3 8,3 Q11,3 10,6 L8,8 V9 M8,11 V12",
        _ => "M8,1 L15,14 H1 Z M8,5 V9 M8,11 V12"
    });
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Icons ? Symbol(value as string ?? "Context") : Labels ? Label(value as string ?? "") : Brush(value as string ?? "");
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

// A bounded view of existing scan evidence; contextual ancestors never fabricate measured size.
internal sealed class StorageDisplayRow(string path, StorageEntry? entry, long observedBytes) : INotifyPropertyChanged
{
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
    public string KindText => Directory ? "Thư mục · chỉ xem" : "Tệp " + System.IO.Path.GetExtension(Path);
    public string ScopeText => Directory ? $"{Children.Count} mục con trong cây đã giữ" : entry?.Partial == true ? "Số đo một phần" : "Metadata đã đọc";
    public bool CanSelect => entry?.CanSelect == true;
    public bool Selected { get => entry?.Selected == true; set { if (entry is null) { return; } entry.Selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    public string Percentage => Bytes >= 0 && observedBytes > 0 ? $"{Math.Clamp(100d * Bytes / observedBytes, 0, 100):0.0}%" : "—";
    public int Depth { get; set; }
    public Thickness Indent => new(Depth * 14, 0, 0, 0);
    public List<StorageDisplayRow> Children { get; } = [];
    public bool HasChildren => Children.Count > 0;
    private bool _expanded;
    public bool Expanded { get => _expanded; set { _expanded = value; PropertyChanged?.Invoke(this, new(nameof(Arrow))); } }
    public string Arrow => HasChildren ? Expanded ? "⌄" : "›" : "";
    public Geometry Icon => Geometry.Parse(Directory ? "M0,3 L7,3 10,6 22,6 22,18 0,18 Z" : "M3,1 L13,1 19,7 19,21 3,21 Z M13,1 L13,7 19,7");
    public Brush IconBrush => Directory ? (Brush)new BrushConverter().ConvertFromString("#EABB4A")! : Brushes.LightSteelBlue;
}

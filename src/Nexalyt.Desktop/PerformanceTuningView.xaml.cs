using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nexalyt.Desktop;

public partial class PerformanceTuningView : UserControl
{
    private readonly MaintenanceViewModel _model;
    private readonly HashSet<int> _loadedSections = [];
    private readonly MaintenanceTextPages _reader = new();
    private int _page, _rows = 4;
    private bool _ready, _queued, _refreshing;
    private TaskCompletionSource<bool>? _review;
    private Func<string>? _display;
    private bool _confirm;
    private string _readerTitle = "";
    private IInputElement? _readerOpener, _editorOpener;
    internal PerformanceTuningView(MaintenanceViewModel model)
    {
        _model = model; InitializeComponent(); DataContext = model;
        Navigation.ItemsSource = new[] { "Windows", "Nguồn điện", "Khôi phục" }; Navigation.SelectedIndex = 0;
        _ready = true; TuningSections.SelectedIndex = 0; _model.PropertyChanged += ModelChanged;
        Loaded += (_, _) => { _model.PropertyChanged -= ModelChanged; _model.PropertyChanged += ModelChanged; UiText.Instance.PropertyChanged -= LanguageChanged; UiText.Instance.PropertyChanged += LanguageChanged; QueueFrame(); };
        Unloaded += (_, _) => { _model.PropertyChanged -= ModelChanged; UiText.Instance.PropertyChanged -= LanguageChanged; FinishReader(false); CloseEditorCore(); };
        RefreshFrame();
    }
    private static string T(string text) => UiText.Translate(text);
    internal void ShowRecoverySection() { Navigation.SelectedIndex = 2; ((UIElement)Navigation.Parent).Visibility = Visibility.Collapsed; }
    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    { if (args.PropertyName == nameof(MaintenanceViewModel.VisibleTweakRows)) { _page = 0; } QueueFrame(); }
    private void FrameChanged(object sender, SizeChangedEventArgs args) => QueueFrame();
    private void QueueFrame()
    {
        if (!_ready || _queued) { return; } _queued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { _queued = false; RefreshFrame(); _ = ReadSectionAsync(); });
    }
    private void RefreshFrame()
    {
        if (!_ready || _refreshing) { return; } _refreshing = true;
        try
        {
            var labels = new[] { T("Windows"), T("Nguồn điện"), T("Khôi phục") };
            if (!Navigation.Items.Cast<string>().SequenceEqual(labels))
            { _ready = false; Navigation.ItemsSource = labels; Navigation.SelectedIndex = Math.Clamp(TuningSections.SelectedIndex, 0, 2); _ready = true; }
            var source = _model.VisibleTweakRows;
            TweakTable.RowHeight = ActualHeight < 380 ? 34 : 44;
            var rows = Math.Clamp((int)Math.Floor((Math.Max(62, TweakTable.ActualHeight) - 28) / TweakTable.RowHeight), 1, 40);
            if (rows != _rows && _model.TweakSelected is { } selected)
            { var index = source.ToList().IndexOf(selected); if (index >= 0) { _page = index / rows; } }
            _rows = rows; _page = Math.Clamp(_page, 0, Math.Max(0, (source.Count - 1) / _rows));
            var page = source.Skip(_page * _rows).Take(_rows).ToArray();
            if (!TweakTable.Items.Cast<TweakRow>().SequenceEqual(page)) { TweakTable.ItemsSource = page; }
            TweakTable.SelectedItem = page.Contains(_model.TweakSelected) ? _model.TweakSelected : null;
            TweakPageLabel.Text = source.Count == 0 ? T("Chưa có mục") : $"{_page + 1} / {Math.Max(1, (source.Count + _rows - 1) / _rows)} · {source.Count}";
            TweakBack.IsEnabled = _page > 0; TweakNext.IsEnabled = (_page + 1) * _rows < source.Count;
            PowerPlanLabel.Visibility = PowerActionLabel.Visibility = ActualHeight < 380 ? Visibility.Collapsed : Visibility.Visible;
            PowerEditor.Visibility = _model.PowerOperation == 1 ? Visibility.Visible : Visibility.Collapsed;
            PowerChoice.Visibility = _model.PowerChoices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            PowerNumeric.Visibility = _model.PowerChoices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_review is not null) { UpdateReader(); }
            UiText.Schedule(this);
        }
        finally { _refreshing = false; }
    }
    private void Navigate(object sender, SelectionChangedEventArgs args)
    { if (!_ready || !ReferenceEquals(args.Source, Navigation)) { return; } TuningSections.SelectedIndex = Navigation.SelectedIndex; }
    private async void SectionChanged(object sender, SelectionChangedEventArgs args)
    { if (_ready && ReferenceEquals(args.Source, TuningSections)) { Navigation.SelectedIndex = TuningSections.SelectedIndex; QueueFrame(); await ReadSectionAsync(); } }
    private async Task ReadSectionAsync()
    {
        if (!_ready || !IsLoaded || !_model.CanManage) { return; }
        var index = TuningSections.SelectedIndex;
        if (!_loadedSections.Add(index)) { return; }
        if (index == 0) { await _model.ReadTweaksAsync(); }
        else if (index == 1) { await _model.ReadPowerAsync(); }
        else { await _model.ReadTuningRecoveriesAsync(); }
    }
    private void TweakSelected(object sender, SelectionChangedEventArgs args)
    { if (!_refreshing) { _model.TweakSelected = TweakTable.SelectedItem as TweakRow; } }
    private void PageTurn(object sender, RoutedEventArgs args)
    { _model.TweakSelected = null; _page += int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture); RefreshFrame(); }
    private async void ReadTweaks(object sender, RoutedEventArgs args) => await _model.ReadTweaksAsync();
    private async void ReadPower(object sender, RoutedEventArgs args) => await _model.ReadPowerAsync();
    private async void InspectPower(object sender, RoutedEventArgs args) => await _model.InspectPowerAsync();
    private async void ReadRecoveries(object sender, RoutedEventArgs args) => await _model.ReadTuningRecoveriesAsync();
    private void EditTweak(object sender, RoutedEventArgs args)
    {
        if (!_model.CanOpenTweakSettings) { return; }
        _editorOpener = Keyboard.FocusedElement; WorkSurface.IsEnabled = false; TweakEditor.Visibility = Visibility.Visible;
        TweakEditor.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
    private void CloseEditor(object sender, RoutedEventArgs args) => CloseEditorCore();
    private void CloseEditorCore()
    { TweakEditor.Visibility = Visibility.Collapsed; WorkSurface.IsEnabled = true; RestoreFocus(_editorOpener); }
    private void RestoreFocus(IInputElement? opener)
    { if (opener is UIElement { IsVisible: true, IsEnabled: true } element) { element.Focus(); } else if (Navigation.IsVisible && Navigation.IsEnabled) { Navigation.Focus(); } }
    internal Task<bool> ReadInFrame(string title, string source, Func<string> display, bool confirm = false)
    {
        FinishReader(false); _readerOpener = Keyboard.FocusedElement; _display = display; _confirm = confirm;
        _review = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ReaderTools.Visibility = Visibility.Collapsed;
        _readerTitle = title; _reader.SetText(source, display()); ReaderTitle.Text = T(title); ReaderConsent.IsChecked = false;
        ReaderConsent.Visibility = ReaderAccept.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;
        WorkSurface.IsEnabled = TweakEditor.IsEnabled = false; ReaderOverlay.Visibility = Visibility.Visible;
        ReaderOverlay.UpdateLayout(); UpdateReader(); ReaderOverlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); return _review.Task;
    }
    private void UpdateReader()
    {
        _reader.Resize(Math.Max(40, ReaderHost.ActualWidth), Math.Max(20, ReaderHost.ActualHeight), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        ReaderText.Text = _reader.Page; ReaderBack.IsEnabled = _reader.HasPrevious; ReaderNext.IsEnabled = _reader.HasNext;
        ReaderAccept.IsEnabled = _confirm && ReaderConsent.IsChecked == true;
    }
    private void LanguageChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(UiText.Language)) { return; }
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => LanguageChanged(sender, args)); return; }
        if (_review is not null && _display is not null) { _reader.SetText(_reader.Source, _display()); ReaderTitle.Text = T(_readerTitle); ReaderConsent.IsChecked = false; UpdateReader(); }
        QueueFrame();
    }
    private void ReaderTurn(object sender, RoutedEventArgs args)
    { _reader.Move(int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture)); UpdateReader(); }
    private void ConsentChanged(object sender, RoutedEventArgs args) { if (_ready && _review is not null) { UpdateReader(); } }
    private void AcceptReader(object sender, RoutedEventArgs args) { if (ReaderAccept.IsEnabled) { FinishReader(true); } }
    private void CloseReader(object sender, RoutedEventArgs args) => FinishReader(false);
    private void FinishReader(bool accepted)
    {
        if (_review is null) { return; } var review = _review; _review = null; _display = null;
        ReaderOverlay.Visibility = Visibility.Collapsed; TweakEditor.IsEnabled = true; WorkSurface.IsEnabled = TweakEditor.Visibility != Visibility.Visible;
        RestoreFocus(_readerOpener); review.TrySetResult(accepted);
    }
    private void FrameKeyDown(object sender, KeyEventArgs args)
    {
        if (args.Key != Key.Escape) { return; }
        if (_review is not null) { FinishReader(false); args.Handled = true; }
        else if (TweakEditor.Visibility == Visibility.Visible) { CloseEditorCore(); args.Handled = true; }
    }
    private string TweakDisplayDetails()
    {
        var row = _model.TweakSelected; if (row is null) { return T("Chọn tùy chọn để xem tác động và cách kiểm chứng."); }
        return T(row.Definition.Name) + "\n" + T(row.Display) + "\n\n" + T(row.Definition.Impact) + "\n\n" + T("Nguồn & kiểm chứng") + "\n" + (row.Definition.Machine ? "HKLM\\" : "HKCU\\") + row.Definition.Key + "\\" + row.Definition.ValueName + "\n" + row.Definition.Source + "\n\n" + T("Giá trị lưu đúng chưa chứng minh hiệu lực hoặc tăng FPS. Khôi phục chỉ khi cấu hình còn khớp.");
    }
    private async void ShowTweakDetails(object sender, RoutedEventArgs args) => await ReadInFrame("Tác động & điều kiện", _model.TweakDetails, TweakDisplayDetails);
    private async void ShowTweakStatus(object sender, RoutedEventArgs args) => await ReadInFrame("Trạng thái", _model.TweakStatus, () => T("Nhật ký gốc") + "\n" + _model.TweakStatus);
    private async void ShowPowerDetails(object sender, RoutedEventArgs args) => await ReadInFrame("Nguồn điện", _model.PowerStatus + "\n" + _model.PowerSetting.Unit, () => T(_model.PowerSetting.Name) + "\n" + T(_model.PowerSetting.Unit) + "\n\n" + T("Nhật ký gốc") + "\n" + _model.PowerStatus);
    private async void ShowVerification(object sender, RoutedEventArgs args)
    {
        const string guide = "Đánh giá bằng cùng tác vụ trước và sau thay đổi. Dùng Hardware Monitor hoặc Gaming Lab để đối chiếu; không suy ra tăng FPS từ một cờ cấu hình. Đọc trạng thái hiện tại để có thêm chi tiết.";
        if (_model.CanManage) { await _model.PrepareTuningVerificationAsync(); }
        var review = ReadInFrame("Kiểm chứng", guide + "\n\n" + _model.TuningVerificationDetails, () => T(guide) + "\n\n" + T("Nhật ký gốc") + "\n" + _model.TuningVerificationDetails);
        ReaderTools.Visibility = Visibility.Visible; ReaderOverlay.UpdateLayout(); UpdateReader(); await review;
    }
    private void OpenHardware(object sender, RoutedEventArgs args) { FinishReader(false); if (Window.GetWindow(this) is MainWindow main) { main.OpenHardwareMonitor(); } }
    private void OpenGaming(object sender, RoutedEventArgs args) { FinishReader(false); if (Window.GetWindow(this) is MainWindow main) { main.OpenGamingBenchmark(); } }
    private async void OpenTweakSettings(object sender, RoutedEventArgs args)
    {
        if (!_model.CanOpenTweakSettings || _model.TweakSelected is not { } row) { return; }
        if (row.Definition.Id == "background-apps") { return; }
        try { WindowsTweaks.OpenSettings(row.Definition.Id); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        { const string message = "Chưa mở được Windows Settings; chưa thay đổi cấu hình."; await ReadInFrame("Trạng thái", message, () => T(message)); }
    }
    private async void ApplyTweak(object sender, RoutedEventArgs args)
    {
        var receipt = _model.PreviewTweak(); if (receipt is null) { return; } var definition = WindowsTweaks.Definition(receipt.Id);
        string Display() => T(definition.Name) + "\n" + T(receipt.Before.Exists ? definition.Describe(receipt.Before.Value!.Value) : "Chưa đặt · Windows quyết định") + " → " + T(definition.Describe(receipt.After)) + "\n\n" + T(definition.Impact) + "\n\n" + T("Lưu gốc và kiểm tra lại trước khi ghi. Mục HKLM cần UAC riêng. Không tự đăng xuất hoặc khởi động lại.");
        if (await ReadInFrame("Xem trước thay đổi", _model.TweakDetails, Display, true)) { CloseEditorCore(); await _model.ChangeTweakAsync(receipt, false); }
    }
    private async void RestoreTweak(object sender, RoutedEventArgs args)
    {
        var receipt = _model.TweakRecovery; if (!_model.CanTweakRestore || receipt is null) { return; }
        string Display() => T(receipt.Label) + "\n" + T(receipt.Before.Display) + "\n\n" + T("Khôi phục đúng giá trị gốc; nếu ban đầu chưa đặt thì xóa giá trị đã tạo. Không ghi đè cấu hình đã đổi bên ngoài.");
        if (await ReadInFrame("Xem trước khôi phục", receipt.Label + "\n" + receipt.Before.Display, Display, true)) { await _model.ChangeTweakAsync(receipt, true); }
    }
    private async void ApplyPower(object sender, RoutedEventArgs args)
    {
        var receipt = await _model.PreviewPowerAsync(); if (receipt is null) { return; }
        string Display() => (receipt.Operation == "Switch" ? T("Đổi gói nguồn") + "\n" + receipt.BeforeActive + " → " + receipt.Plan : T(PowerPlanTools.Setting(receipt.SettingId).Name) + "\n" + PowerPlanTools.Value(receipt.Before!, receipt.SettingId) + " → " + receipt.After + "\n" + T(PowerPlanTools.Setting(receipt.SettingId).Unit)) + "\n\n" + T(receipt.Reactivate ? "Kích hoạt lại đúng gói đang dùng sau áp dụng và khôi phục." : "Không kích hoạt lại gói sau khi sửa thông số.") + "\n\n" + T("Có thể ảnh hưởng nhiệt, quạt, hiệu năng và pin. Lưu gốc, đọc lại sau ghi; không bảo đảm tăng FPS. Không tự nâng quyền hoặc tạo gói thay thế.");
        if (await ReadInFrame("Xem trước nguồn điện", Display(), Display, true)) { await _model.ChangePowerAsync(receipt, false); }
    }
    private async void RestorePower(object sender, RoutedEventArgs args)
    {
        var receipt = _model.PowerRecovery; if (!_model.CanPowerRestore || receipt is null) { return; }
        string Display() => T(receipt.Label) + "\n" + (receipt.Operation == "Switch" ? receipt.BeforeActive.ToString() : PowerPlanTools.Value(receipt.Before!, receipt.SettingId).ToString(CultureInfo.InvariantCulture)) + "\n\n" + T("Khôi phục đúng cấu hình gốc khi hiện trạng còn khớp; không ghi đè thay đổi mới.") + (receipt.Reactivate ? "\n" + T("Kích hoạt lại đúng gói đang dùng sau áp dụng và khôi phục.") : "");
        if (await ReadInFrame("Xem trước khôi phục", Display(), Display, true)) { await _model.ChangePowerAsync(receipt, true); }
    }
    private void OpenAppGpu(object sender, RoutedEventArgs args) { if (_model.CanManage && Window.GetWindow(this) is { } owner) { AppGpuPreferenceDialog.Show(owner, this); } }
}

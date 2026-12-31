using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace Nexalyt.Desktop;
public partial class SettingsView : UserControl
{
    private bool _chosenBenchmarkFolder;
    public SettingsView()
    {
        InitializeComponent(); UiSeconds.ItemsSource = new[] { 1, 2, 3, 4, 5 };
        RecordMinutes.ItemsSource = new[] { 1, 3, 5 }; RecordSeconds.ItemsSource = new[] { 0, 2, 5 };
        var p = AppPreferences.Current;
        BenchmarkGpuTiming.IsChecked = p.BenchmarkGpuTiming;
        _chosenBenchmarkFolder = p.BenchmarkDirectory is not null;
        LanguageChoice.SelectedValue = p.Language; ModeChoice.SelectedValue = p.Performance; UiSeconds.SelectedItem = p.CustomUiSeconds;
        Compact.IsChecked = p.CompactNavigation; MinimizeClose.IsChecked = p.MinimizeOnClose;
        ConfirmClose.IsChecked = p.ConfirmUnsaved; RememberWindow.IsChecked = p.RememberWindow;
        AutomaticUpdates.IsChecked = p.CheckUpdatesAutomatically;
        AutoLive.IsChecked = p.StartLiveAutomatically;
        RecordMinutes.SelectedItem = p.RecordingMinutes; RecordSeconds.SelectedItem = p.RecordingSeconds;
        DiagnosticsChoice.IsChecked = p.SessionDiagnostics;
        BenchmarkPath.Text = p.BenchmarkDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Nexalyt", "Benchmarks");
    }
    internal void ShowGemini() => SettingsSections.SelectedIndex = 4;
    private void SectionChanged(object sender, SelectionChangedEventArgs args)
    { if (ReferenceEquals(args.Source, SettingsSections)) { SettingsScroll?.ScrollToTop(); UiText.Schedule(this); } }
    private void ModeChanged(object sender, SelectionChangedEventArgs args)
    { if (CustomPanel is not null) { CustomPanel.Visibility = ModeChoice.SelectedValue as string == "custom" ? Visibility.Visible : Visibility.Collapsed; } }
    private void ChooseFolder(object sender, RoutedEventArgs args)
    {
        var dialog = new OpenFolderDialog { Title = UiText.Translate("Chọn thư mục benchmark"), Multiselect = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) { return; }
        try { GamingLabViewModel.RequireLocalDirectory(dialog.FolderName); BenchmarkPath.Text = dialog.FolderName; _chosenBenchmarkFolder = true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        { SaveStatus.Text = UiText.Translate("Chọn thư mục cục bộ trên ổ cố định, không qua liên kết; thư mục trước vẫn được giữ."); }
    }
    private void Save(object sender, RoutedEventArgs args)
    {
        try
        {
            if (_chosenBenchmarkFolder) { GamingLabViewModel.RequireLocalDirectory(BenchmarkPath.Text); }
            AppPreferences.Save(AppPreferences.Current with
            {
                Language = (string)LanguageChoice.SelectedValue, Performance = (string)ModeChoice.SelectedValue,
                CustomUiSeconds = (int)UiSeconds.SelectedItem, CompactNavigation = Compact.IsChecked == true,
                MinimizeOnClose = MinimizeClose.IsChecked == true, ConfirmUnsaved = ConfirmClose.IsChecked == true,
                RememberWindow = RememberWindow.IsChecked == true, RecordingMinutes = (int)RecordMinutes.SelectedItem,
                RecordingSeconds = (int)RecordSeconds.SelectedItem, SessionDiagnostics = DiagnosticsChoice.IsChecked == true,
                BenchmarkGpuTiming = BenchmarkGpuTiming.IsChecked == true,
                BenchmarkDirectory = _chosenBenchmarkFolder ? BenchmarkPath.Text : null,
                CheckUpdatesAutomatically = AutomaticUpdates.IsChecked == true,
                StartLiveAutomatically = AutoLive.IsChecked == true,
            });
            SaveStatus.Text = UiText.Translate("Đã lưu và áp dụng. Không thay đổi cấu hình Windows.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        { SaveStatus.Text = UiText.Translate("Chưa lưu được cài đặt. Kiểm tra quyền thư mục; cấu hình trước vẫn được giữ."); }
    }
    private void Exit(object sender, RoutedEventArgs args)
    { if (Window.GetWindow(this) is MainWindow main) { main.ExitProduct(); } }
    private void ShowDetails(object sender, RoutedEventArgs args)
    { if (Window.GetWindow(this) is MainWindow main) { main.OpenDetails(); } }
    private void ShowSupport(object sender, RoutedEventArgs args)
    { if (Window.GetWindow(this) is MainWindow main) { main.OpenSupport(); } }
}

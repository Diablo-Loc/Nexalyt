using System.Windows;
using System.Windows.Controls;
namespace Nexalyt.Desktop;

public partial class MainWindow
{
    private TabItem? _settingsOrigin;
    private TabItem? _maintenanceOrigin;
    private void TrackMaintenanceOrigin(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => TrackMaintenanceOrigin(sender, args)); return; }
        if (_closing) { return; }
        if (!_maintenance.IsWorking) { _maintenanceOrigin = null; }
        else { _maintenanceOrigin ??= DashboardTabs.SelectedItem as TabItem; }
        RefreshActivity();
    }
    public static readonly DependencyProperty ActivityLabelProperty = DependencyProperty.Register(
        nameof(ActivityLabel), typeof(string), typeof(MainWindow), new PropertyMetadata(""));
    public string ActivityLabel => (string)GetValue(ActivityLabelProperty);

    private void RefreshActivity()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(RefreshActivity); return; }
        if (_closing) { return; }
        var interrupted = _viewModel.HasRetainedGuardFailure || _viewModel.State == DashboardState.Faulted;
        var text = interrupted ? "Live đã dừng · xem lý do" : _gamingLabPage?.IsCapturing == true ? "Đang ghi benchmark"
            : _maintenance.IsWorking ? "Đang bảo trì"
            : _viewModel.CanStopRecording ? "Đang ghi số liệu" : SupportSession.Current?.PreviousInterrupted == true ? "Có báo cáo phiên trước" : "";
        SetValue(ActivityLabelProperty, text);
    }
    private void OnOpenActiveTask(object sender, RoutedEventArgs args)
    {
        if (_viewModel.HasRetainedGuardFailure || _viewModel.State == DashboardState.Faulted) { DetailsTab.IsSelected = true; }
        else if (_gamingLabPage?.IsCapturing == true) { OpenGamingBenchmark(); }
        else if (_maintenance.IsWorking && _maintenanceOrigin is { } origin) { origin.IsSelected = true; }
        else if (_viewModel.CanStopRecording) { ShowHistory(); }
        else if (SupportSession.Current?.PreviousInterrupted == true) { OpenSupport(); }
        else { DetailsTab.IsSelected = true; }
    }
    internal void ReturnFromSettings()
    {
        if (_settingsOrigin is { } origin) { origin.IsSelected = true; _settingsOrigin = null; }
        else { OpenGamingDiagnosis(); }
    }
    internal void OpenMaintenanceSection(int index)
    {
        if (index is < 0 or > 3) { return; }
        OptimizationTab.IsSelected = true;
        _maintenancePage?.ShowSection(index);
    }
    private async void OnExportSystemRecording(object sender, RoutedEventArgs args)
    {
        if (!_viewModel.CanExportSystemRecording) { return; }
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = UiText.Translate("Xuất phiên số liệu hệ thống"),
            Filter = "Nexalyt system recording (*.nxlrec)|*.nxlrec", DefaultExt = ".nxlrec", FileName = "Nexalyt-system-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), OverwritePrompt = true };
        if (dialog.ShowDialog(this) == true) { await _viewModel.ExportSystemRecordingAsync(dialog.FileName); }
    }
    private async void OnImportSystemRecording(object sender, RoutedEventArgs args)
    {
        if (!_viewModel.CanImportSystemRecording) { return; }
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = UiText.Translate("Mở số liệu hệ thống"), Filter = "Nexalyt system recording (*.nxlrec)|*.nxlrec" };
        if (dialog.ShowDialog(this) == true) { await _viewModel.ImportSystemRecordingAsync(dialog.FileName); ShowHistory(); }
    }
    private void OnOverviewDiagnose(object sender, RoutedEventArgs args) => OpenSystemDiagnostics();
    private void OnGuideMaintenance(object sender, RoutedEventArgs args) => OpenMaintenanceSection(0);
    private void OnGuideSupport(object sender, RoutedEventArgs args) => OpenSupport();
    private void OnOverviewHardware(object sender, RoutedEventArgs args) => OpenHardwareMonitor();
}

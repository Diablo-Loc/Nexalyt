using System.IO;
using System.Windows;
using System.Windows.Controls;
namespace Nexalyt.Desktop;
public partial class MainWindow
{
    private bool _experienceEnabled;
    private long _lastPresentationAt;
    internal void EnableProductExperience()
    {
        if (_experienceEnabled) { return; }
        _experienceEnabled = true; _maintenance.PropertyChanged += TrackMaintenanceOrigin;
        UiText.AttachRoot(this); DashboardTabs.SelectionChanged += OnLocalizedNavigation;
        _viewModel.PropertyChanged += OnProductStateChanged; AppPreferences.Changed += ApplyProductPreferences; ApplyProductPreferences();
    }
    private bool _loggedLiveFailure;
    private void OnLocalizedNavigation(object sender, SelectionChangedEventArgs args) => UiText.Schedule(this);
    private void OnProductStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MainViewModel.State) or nameof(MainViewModel.CanStopRecording) or nameof(MainViewModel.HasUnsavedSystemRecordings))
        { Dispatcher.BeginInvoke(() => { if (!_closing && LiveTab.IsSelected) { RefreshOverviewHome(); } }); }
        if (!_loggedLiveFailure && (args.PropertyName == nameof(MainViewModel.State) && _viewModel.State == DashboardState.Faulted || args.PropertyName == nameof(MainViewModel.GuardFailureDetails) && _viewModel.HasRetainedGuardFailure))
        { _loggedLiveFailure = true; SupportSession.Current?.Record("live-interrupted"); SupportSession.Current?.Capture("live-interrupted"); }
    }
    private void ApplyProductPreferences()
    {
        var p = AppPreferences.Current;
        UiText.SetLanguage(p.Language); _viewModel.PreferTopNavigation = p.CompactNavigation;
        _viewModel.DiagnosticsEnabled = p.SessionDiagnostics;
        _viewModel.RecordingDurationMinutes = p.RecordingMinutes; _viewModel.RecordingIntervalSeconds = p.RecordingSeconds;
        _viewModel.LiveTrend.PresentationInterval = TimeSpan.FromSeconds(p.UiSeconds == 1 ? 0 : p.UiSeconds);
        if (!_loaded && p.RememberWindow)
        { Width = Math.Clamp(p.Width, MinWidth, Math.Max(MinWidth, SystemParameters.WorkArea.Width - 24)); Height = Math.Clamp(p.Height, MinHeight, Math.Max(MinHeight, SystemParameters.WorkArea.Height - 24)); }
    }
    private void OnExperienceWindowStateChanged(object? sender, EventArgs args) => _viewModel.SetLiveTrendVisible(LiveTab.IsSelected && WindowState != WindowState.Minimized);
    private bool PresentNow()
    {
        if (_viewModel.IsMinimized) { return false; }
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_experienceEnabled && _lastPresentationAt > 0 &&
            System.Diagnostics.Stopwatch.GetElapsedTime(_lastPresentationAt, now).TotalSeconds < AppPreferences.Current.UiSeconds) { return false; }
        _lastPresentationAt = now; return true;
    }
    private bool ConfirmProductClose()
    {
        if (!_experienceEnabled) { return true; }
        if (AppPreferences.Current.MinimizeOnClose && !_explicitExit) { SystemCommands.MinimizeWindow(this); return false; }
        if (AppPreferences.Current.ConfirmUnsaved && (_gamingLabPage?.IsCapturing == true || _viewModel.CanStopRecording || _viewModel.HasUnsavedSystemRecordings || _maintenance.IsWorking))
        {
            if (ProductMessage.Show(this, UiText.Translate("Tác vụ đang chạy hoặc có dữ liệu trong bộ nhớ chưa lưu. Đóng sẽ dừng an toàn và mất dữ liệu tạm. Bạn vẫn muốn thoát?"),
                UiText.Translate("Đóng Nexalyt"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) { return false; }
        }
        if (AppPreferences.Current.RememberWindow)
        {
            var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (bounds.Width >= 640 && bounds.Height >= 480)
            { try { AppPreferences.Save(AppPreferences.Current with { Width = bounds.Width, Height = bounds.Height }); } catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { } }
        }
        return true;
    }
    private bool _explicitExit;
    internal void OpenDetails() => DetailsTab.IsSelected = true;
    internal void OpenSupport() { ReportsTab.IsSelected = true; }
    internal bool SupportSendAllowed => !_maintenance.IsWorking && _gamingLabPage?.IsCapturing != true;
    private bool _supportPromptShown;
    private void TickSupportPrompt()
    {
        if (!_experienceEnabled || !_loaded || _closing || _supportPromptShown || !IsActive || !IsEnabled ||
            WindowState == WindowState.Minimized || _maintenance.IsWorking || _gamingLabPage?.IsCapturing == true || _viewModel.CanStopRecording ||
            SupportSession.Current?.PendingIncident(DateTimeOffset.UtcNow) is not { } incident) { return; }
        _supportPromptShown = true;
        var prompt = new SupportPrompt(this, incident); prompt.ShowDialog();
        var disposition = prompt.Choice switch { SupportPromptChoice.Review => "review", SupportPromptChoice.Decline => "declined", _ => "deferred" };
        SupportSession.Current.SetDisposition(incident.Id, disposition);
        if (prompt.Choice != SupportPromptChoice.Review || _closing) { return; }
        OpenSupport(); (ReportsTab.Content as SupportView)?.PrepareIncident(incident);
    }
    internal void ExitProduct() => OnExitApplication(this, new RoutedEventArgs());
    private void OnExitApplication(object sender, RoutedEventArgs args) { _explicitExit = true; Close(); if (!_closing) { _explicitExit = false; } }
}

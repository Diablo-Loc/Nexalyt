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
        if (SupportSession.Current is { } support) { support.IncidentCaptured += OnSupportIncidentCaptured; }
        if (DevelopmentLab.IsProductBuild) { _ = CheckProductUpdateAfterStartupAsync(); }
    }
    public static readonly DependencyProperty ProductUpdateLabelProperty = DependencyProperty.Register(
        nameof(ProductUpdateLabel), typeof(string), typeof(MainWindow), new PropertyMetadata(""));
    public string ProductUpdateLabel => (string)GetValue(ProductUpdateLabelProperty);
    internal async Task CheckProductUpdateAfterStartupAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), _windowLifetime.Token);
            while (!_closing && (_maintenance.IsWorking || HasActiveBenchmark))
            { await Task.Delay(TimeSpan.FromSeconds(10), _windowLifetime.Token); }
            if (_closing || !ReleaseDistribution.Contact.HasRepository ||
                !ReleaseDistribution.ShouldCheckAutomatically(AppPreferences.Current, DateTimeOffset.UtcNow)) { return; }
            // Persist the attempt, not a claim that a release was received. No UI-wide
            // settings notification is needed for this timestamp-only change.
            AppPreferences.Save(AppPreferences.Current with { LastUpdateAttemptUtc = DateTimeOffset.UtcNow }, notify: false);
            var release = await ReleaseDistribution.CheckAsync(ReleaseDistribution.Contact, _windowLifetime.Token);
            PresentProductUpdate(release);
        }
        catch (Exception error) when (error is OperationCanceledException or System.Net.Http.HttpRequestException or
            IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Text.Json.JsonException or InvalidOperationException or ArgumentException)
        { /* Offline/blocked checks remain retryable from About; no success notification. */ }
    }
    internal void PresentProductUpdate(ProductRelease? release)
    {
        if (_closing) { return; }
        SetValue(ProductUpdateLabelProperty, release is not null && ReleaseDistribution.IsNewer(release.Version, ReleaseDistribution.CurrentVersion)
            ? "Nexalyt " + release.Version + " ↗" : "");
    }
    private void OnProductUpdate(object sender, RoutedEventArgs args) => AboutTab.IsSelected = true;
    private bool _loggedLiveFailure;
    private bool _overviewRefreshQueued;
    private void OnLocalizedNavigation(object sender, SelectionChangedEventArgs args)
    {
        // SelectionChanged bubbles from live tables/selectors as well as the shell tabs.
        // A new reading is not navigation and must not walk/localize the entire window.
        if (ReferenceEquals(args.OriginalSource, DashboardTabs)) { UiText.Schedule(this); }
    }
    private void OnProductStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MainViewModel.State) or nameof(MainViewModel.CanStopRecording) or nameof(MainViewModel.HasUnsavedSystemRecordings))
        {
            if (!_overviewRefreshQueued && !_closing)
            {
                _overviewRefreshQueued = true;
                Dispatcher.BeginInvoke(() =>
                {
                    _overviewRefreshQueued = false;
                    if (!_closing && LiveTab.IsSelected && !_liveCpuPressure) { RefreshOverviewHome(); }
                });
            }
            if (_viewModel.LiveIndicator == "Live" && !_viewModel.HasRetainedGuardFailure) { _loggedLiveFailure = false; }
        }
        if (!_loggedLiveFailure && (args.PropertyName == nameof(MainViewModel.State) && _viewModel.State == DashboardState.Faulted || args.PropertyName == nameof(MainViewModel.GuardFailureDetails) && _viewModel.HasRetainedGuardFailure))
        {
            _loggedLiveFailure = true; var collector = _viewModel.IsolatedCollector; var failure = collector?.LastReadFailure;
            SupportSourceState.UpdateLive("Giám sát bị gián đoạn");
            SupportSourceState.UpdateLiveFailure(failure?.Stage, _viewModel.HasRetainedGuardFailure ? "ResourceGuard" : failure?.Cause, collector?.WorkerReadStage, _viewModel.GuardFailureSnapshot);
            SupportSession.Current?.Record("live-interrupted"); SupportSession.Current?.Capture("live-interrupted");
        }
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
            System.Diagnostics.Stopwatch.GetElapsedTime(_lastPresentationAt, now).TotalSeconds < (_liveCpuPressure ? Math.Max(3, AppPreferences.Current.UiSeconds) : AppPreferences.Current.UiSeconds)) { return false; }
        _lastPresentationAt = now; return true;
    }
    private bool ConfirmProductClose(out bool stopTasks)
    {
        stopTasks = _maintenanceCloseQueued && _stopTasksOnClose;
        // This is the terminal retry of a close the user already approved.
        // It must not turn into Minimize or reopen confirmation after draining.
        if (_maintenanceCloseQueued) { return true; }
        if (!_experienceEnabled) { return true; }
        if (AppPreferences.Current.MinimizeOnClose && !_explicitExit) { SystemCommands.MinimizeWindow(this); return false; }
        if (!_maintenanceCloseQueued && (_maintenance.IsWorking || HasActiveBenchmark || _viewModel.CanStopRecording ||
            (AppPreferences.Current.ConfirmUnsaved && _viewModel.HasUnsavedSystemRecordings)))
        {
            if (ProductMessage.ChooseClose(this) is not { } choice) { return false; }
            stopTasks = choice == ProductCloseChoice.StopAndClose;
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
    internal bool SupportSendAllowed => !_maintenance.IsWorking && !HasActiveBenchmark;
    private readonly HashSet<string> _supportPromptsShown = [];
    private bool _supportPromptOpen;
    private void OnSupportIncidentCaptured() => Dispatcher.BeginInvoke(() => { if (!_closing) { TickSupportPrompt(); } });
    private void TickSupportPrompt()
    {
        if (!_experienceEnabled || !_loaded || _closing || _supportPromptOpen || _supportPromptsShown.Count >= 3 || !IsActive || !IsEnabled ||
            WindowState == WindowState.Minimized || _maintenance.IsWorking || HasActiveBenchmark || _viewModel.CanStopRecording ||
            SupportSession.Current is not { } session) { return; }
        var incident = session.PendingIncident(DateTimeOffset.UtcNow, _supportPromptsShown);
        if (incident is null) { return; }
        _supportPromptOpen = true; _supportPromptsShown.Add(incident.Id);
        try
        {
            var prompt = new SupportPrompt(this, incident); prompt.ShowDialog();
            session.SetDisposition(incident.Id, prompt.Choice switch
            { SupportPromptChoice.Sent => "sent", SupportPromptChoice.Decline => "declined", _ => "deferred" });
        }
        finally { _supportPromptOpen = false; }
    }
    internal void ExitProduct() => OnExitApplication(this, new RoutedEventArgs());
    private void OnExitApplication(object sender, RoutedEventArgs args) { _explicitExit = true; Close(); if (!_closing && !WaitingForMaintenanceClose && !_maintenanceCloseQueued) { _explicitExit = false; } }
}

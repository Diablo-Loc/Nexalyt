using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using Nexalyt.Contracts;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "WPF owns this window lifecycle; Closed cancels and disposes its token.")]
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private GamingLabView? _gamingLabPage;
    private DiagnosticsView? _diagnosticsPage;
    private MaintenanceView? _maintenancePage;
    private DeepStorageView? _deepStoragePage;
    private readonly MaintenanceViewModel _maintenance = new();
    internal bool HasActiveBenchmark => _gamingLabPage is { IsCapturing: true } or { IsStartingBenchmark: true } || _diagnosticsPage?.LatencyWorking == true;
    public System.Collections.IEnumerable MaintenanceHistory => _maintenance.History;
    public object MaintenanceState => _maintenance;
    private readonly WindowChrome _windowChrome;
    private WindowState? _fullScreenRestoreState;
    private Button? _systemInformationEntryButton;
    private readonly DispatcherTimer _freshnessTimer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromSeconds(1),
    };
    private readonly CancellationTokenSource _windowLifetime = new();
    private bool _loaded;
    private volatile bool _closing;
    private bool _allowClose;
    private bool _powerSubscribed;
    private bool _themeSubscribed;
    private int _themePosted;
    private readonly Dictionary<string, object> _darkBrushes = [];
    private int _powerPosted;
    private readonly bool _developmentLab;
    internal bool WriteOverviewEvidence { get; init; }
    internal bool EnableIntelCpu { get; init; }
    internal bool EnableDimm { get; init; }
    internal bool EnableAcerSnapshot { get; init; }
    private CancellationTokenSource? _acerStop;
    private Task<bool>? _acerTask;
    private CancellationTokenSource? _dimmStop;
    private Task? _dimmTask;
    private IntelCpuLiveSession.DimmFrame? _dimmResource;
    private bool _dimmExitFailed;
    private bool _dimmExitUnconfirmed => SensorStopBlocked(_dimmExitFailed, _dimmTask, _dimmStop);
    private long _dimmReceivedAt;
    private CancellationTokenSource? _intelCpuStop;
    private IntelCpuLiveSession.Frame? _intelCpuResource;
    private bool _intelCpuExitFailed;
    private bool _intelCpuExitUnconfirmed => SensorStopBlocked(_intelCpuExitFailed, _intelCpuTask, _intelCpuStop);
    private Task? _intelCpuTask;
    private object? _intelCpuEvidence;
    internal CollectorDeployment? IntelUhdDeployment { get; init; }
    private IsolatedObservationProvider? _intelUhdWorker;
    private bool _intelUhdBusy, _intelUhdFailed;
    private int _intelUhdAttempts;
    private object? _intelUhdEvidence;
    private DevelopmentLab.ResourceBudget? _intelUhdBudget;
    private readonly System.Diagnostics.Stopwatch _intelUhdClock = new();
    private readonly bool _productProcessReadings = DevelopmentLab.IsProductBuild;
    private readonly Func<Task<DevelopmentLab.ProcessResources>> _readLabResources;
    private readonly TimeProvider _labTime;
    private readonly Func<bool> _labVisible;
    private Task? _developmentTrialTask;
    private Func<Task>? _cancelDevelopmentTrial;
    private bool _trialStarting;
    private bool _trialStopRequested;
    private bool _closeLiveStopRequested;

    public static readonly DependencyProperty NarrowLayoutProperty = DependencyProperty.Register(
        nameof(NarrowLayout), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    public static readonly DependencyProperty ReadingColumnsProperty = DependencyProperty.Register(
        nameof(ReadingColumns), typeof(int), typeof(MainWindow), new PropertyMetadata(2));

    public static readonly DependencyProperty WideOverviewProperty = DependencyProperty.Register(
        nameof(WideOverview), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    public bool WideOverview => (bool)GetValue(WideOverviewProperty);
    public bool NarrowLayout => (bool)GetValue(NarrowLayoutProperty);
    public int ReadingColumns => (int)GetValue(ReadingColumnsProperty);

    private void OnShellSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var width = e.NewSize.Width;
        var narrow = width < 730;
        var columns = narrow ? 1 : width >= 1060 ? 3 : 2;
        var wideOverview = width >= 1200;
        if (WideOverview != wideOverview) { SetValue(WideOverviewProperty, wideOverview); }
        if (NarrowLayout != narrow) { SetValue(NarrowLayoutProperty, narrow); }
        if (ReadingColumns != columns) { SetValue(ReadingColumnsProperty, columns); }
    }

    private void OnOverviewFitChanged(object sender, SizeChangedEventArgs e)
    {
        if (OverviewViewport is not { ActualWidth: > 0, ActualHeight: > 0 } viewport ||
            OverviewRecordingCard is null) { return; }

        // Keep the same card order at every width. Shrink the page uniformly only once its content no longer fits.
        const double minimumWidth = 1000;
        const double minimumHeight = 704;
        const double chartAndSpacing = 265;
        const double guidanceAndSpacing = 340;
        var requiredHeight = OverviewHeading.ActualHeight + Math.Max(
            OverviewKpis.ActualHeight + OverviewLowerCards.ActualHeight + chartAndSpacing,
            SystemOverviewPanel.ActualHeight + OverviewRecordingCard.ActualHeight + guidanceAndSpacing);
        var scale = Math.Min(1, Math.Min(viewport.ActualWidth / minimumWidth,
            viewport.ActualHeight / Math.Max(minimumHeight, requiredHeight)));
        var width = viewport.ActualWidth / scale;
        var height = viewport.ActualHeight / scale;
        if (Math.Abs(OverviewCanvas.Width - width) > 0.5) { OverviewCanvas.Width = width; }
        if (Math.Abs(OverviewCanvas.Height - height) > 0.5) { OverviewCanvas.Height = height; }
    }


    public MainWindow(MainViewModel viewModel, bool developmentLab = false)
        : this(viewModel, developmentLab, null, null, null) { }

    // Fixture seam is internal to Desktop tests; production always reads its own Process off Dispatcher.
    internal MainWindow(MainViewModel viewModel, bool developmentLab,
        Func<Task<DevelopmentLab.ProcessResources>>? readLabResources, TimeProvider? labTime, Func<bool>? labVisible)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _viewModel = viewModel;
        _maintenance.LiveActive = () => _viewModel.LiveIndicator == "Live";
        _maintenance.ExistingDiagnosticEvents = () => _diagnosticsPage?.MaintenanceEvents;
        _maintenance.AssessMaintenance = batch => DiagnosticsAnalysis.System(_viewModel.Cards, batch, DateTimeOffset.UtcNow).ToArray();
        _maintenance.StorageReading = () => _viewModel.StorageHealthSummary;
        _maintenance.ReadRefreshContext = () => WindowsRefreshContext.Capture(_viewModel.Cards,
            _maintenance.ExistingDiagnosticEvents?.Invoke(), DateTimeOffset.UtcNow);
        _developmentLab = developmentLab;
        _labTime = labTime ?? TimeProvider.System;
        _labVisible = labVisible ?? (() => IsVisible);
        _readLabResources = readLabResources ?? (() => Task.Run(() =>
        {
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            return new DevelopmentLab.ProcessResources(self.TotalProcessorTime.TotalMilliseconds, self.WorkingSet64,
                self.PrivateMemorySize64, self.HandleCount, GC.GetTotalMemory(forceFullCollection: false),
                GC.GetTotalAllocatedBytes(precise: false), GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2),
                System.Diagnostics.Stopwatch.GetTimestamp());
        }));
        InitializeComponent();
        _windowChrome = WindowChrome.GetWindowChrome(this);
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(Width, Math.Max(1, workArea.Width - 24));
        Height = Math.Min(Height, Math.Max(1, workArea.Height - 24));
        MinWidth = Math.Min(MinWidth, Width);
        MinHeight = Math.Min(MinHeight, Height);
        foreach (var key in new[] { "Surface", "Panel", "Control", "Text", "Muted", "Border", "Accent", "Cyan", "Violet", "Positive", "StorageAccent", "Temperature", "NavigationSelected", "Primary", "Brand" })
        { _darkBrushes.Add(key, Resources["Nexalyt." + key + "Brush"]); }
        ApplyContrastTheme(SystemParameters.HighContrast);
        DataContext = viewModel;
        RefreshOverviewHome();
        DashboardTabs.SelectionChanged += OnDashboardTabChanged;
        if (_productProcessReadings) { _viewModel.SetLiveHistoryPresentationActive(HistoryTab.IsSelected); }
        UpdateHardwarePage();
        _viewModel.SetLiveTrendVisible(LiveTab.IsSelected && WindowState != WindowState.Minimized);
        StateChanged += OnExperienceWindowStateChanged;
        Loaded += OnLoaded;
        Closing += OnClosing;
        Closed += OnClosed;
        _freshnessTimer.Tick += OnFreshnessTick;
    }

    private void OnMinimizeWindow(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void OnCloseWindow(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);


    private void OnShowAbout(object sender, RoutedEventArgs e) => AboutTab.IsSelected = true;
    private void OnShowAdvancedDetails(object sender, RoutedEventArgs e) => DetailsTab.IsSelected = true;

    private void OnShowSystemOverviewDetails(object sender, RoutedEventArgs e)
    {
        _systemInformationEntryButton = sender as Button;
        SystemInformationTab.IsSelected = true;
        Dispatcher.InvokeAsync(() =>
        {
            if (SystemInformationTab.IsSelected) { SystemInformationBackButton.Focus(); }
        }, DispatcherPriority.Loaded);
    }

    private void OnBackFromSystemOverviewDetails(object sender, RoutedEventArgs e)
    {
        LiveTab.IsSelected = true;
        var entryButton = _systemInformationEntryButton;
        _systemInformationEntryButton = null;
        Dispatcher.InvokeAsync(() =>
        {
            if (LiveTab.IsSelected) { entryButton?.Focus(); }
        }, DispatcherPriority.Loaded);
    }

    private void OnToggleMaximize(object sender, RoutedEventArgs e)
    {
        if (_fullScreenRestoreState.HasValue) { ExitFullScreen(); }
        else if (WindowState == WindowState.Maximized) { SystemCommands.RestoreWindow(this); }
        else { SystemCommands.MaximizeWindow(this); }
    }

    private async void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) { return; }
        if (e.Key == Key.F9 && GamingTab.IsSelected && _gamingLabPage is { } gaming)
        {
            e.Handled = true;
            if (!e.IsRepeat) { await gaming.ToggleBenchmarkAsync(); }
        }
        else if (e.Key == Key.F11)
        {
            e.Handled = true;
            if (e.IsRepeat) { return; }
            if (_fullScreenRestoreState.HasValue) { ExitFullScreen(); }
            else { EnterFullScreen(); }
        }
        else if (e.Key == Key.Escape && _fullScreenRestoreState.HasValue)
        {
            e.Handled = true;
            ExitFullScreen();
        }
    }

    private void EnterFullScreen()
    {
        _fullScreenRestoreState = WindowState;
        // Re-enter Maximized after switching chrome so Windows recomputes the bounds.
        WindowState = WindowState.Normal;
        WindowChrome.SetWindowChrome(this, null);
        WindowStyle = WindowStyle.None;
        WindowState = WindowState.Maximized;
    }

    private void ExitFullScreen()
    {
        if (_fullScreenRestoreState is not { } restoreState) { return; }
        _fullScreenRestoreState = null;
        WindowState = WindowState.Normal;
        WindowStyle = WindowStyle.SingleBorderWindow;
        WindowChrome.SetWindowChrome(this, _windowChrome);
        WindowState = restoreState;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded || _closing)
        {
            return;
        }

        _loaded = true;
        SystemParameters.StaticPropertyChanged += OnThemeParameterChanged;
        _themeSubscribed = true;
        _viewModel.RecordDiagnostic(DiagnosticEvent.WindowLoaded);
        if (_viewModel.RequiresPowerNotifications)
        {
            try
            {
                SystemEvents.PowerModeChanged += OnPowerModeChanged;
                _powerSubscribed = true;
            }
            catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.ExternalException or System.Security.SecurityException)
            {
                try { await _viewModel.StopForPowerTransitionAsync(); }
                catch (System.IO.IOException) { /* Keep cleanup-unconfirmed guidance visible. */ }
                return; // No first read without power lifecycle protection.
            }
            _viewModel.ConfirmPowerNotificationsReady();
            _gamingLabPage?.EnableCapture();
        }
        _freshnessTimer.Start();
        if (_viewModel.IsPrivatePreview)
        {
            // This task owns the whole Live lifetime; start it without delaying the readonly follow-up.
            var manual = EnablePortableSensors && _viewModel.DeferInitialLive(AppPreferences.Current.StartLiveAutomatically);
            var monitoring = _developmentLab && !manual ? StartPrivatePreviewAsync() : Task.CompletedTask;
            if (!_closing) { await _maintenance.CheckFollowupAsync(); }
            await monitoring;
            return; // A missing/untrusted Preview must not refresh as if it were Live.
        }
        if (_viewModel.CanStartMonitoring) { StartMonitoringButton.Focus(); }
        if (!_viewModel.RequiresPowerNotifications) { await RefreshIfReadyAsync(); }
        if (!_closing) { await _maintenance.CheckFollowupAsync(); }
    }

    internal void ApplyContrastTheme(bool highContrast)
    {
        foreach (var (key, brush) in _darkBrushes)
        {
            Resources["Nexalyt." + key + "Brush"] = !highContrast ? brush : key switch
            {
                "Surface" => SystemColors.WindowBrush,
                "Panel" or "Control" => SystemColors.ControlBrush,
                "Accent" => SystemColors.HighlightBrush,
                "NavigationSelected" or "Primary" => SystemColors.ControlBrush,
                "Muted" => SystemColors.GrayTextBrush,
                _ => SystemColors.WindowTextBrush,
            };
        }
    }

    private void OnThemeParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SystemParameters.HighContrast) || _closing || Interlocked.Exchange(ref _themePosted, 1) != 0) { return; }
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            Interlocked.Exchange(ref _themePosted, 0);
            if (!_closing) { ApplyContrastTheme(SystemParameters.HighContrast); }
        });
    }

    private async void OnRefresh(object sender, RoutedEventArgs e)
    {
        await RefreshIfReadyAsync();
    }

    private async Task RefreshIfReadyAsync()
    {
        if (!_viewModel.CanRefresh) { return; }
        try { await _viewModel.LoadAsync(CancellationToken.None); }
        catch (InvalidOperationException error) when (error.Message == "DashboardNotReadyForRefresh" &&
            _viewModel.RequiresPowerNotifications && !_viewModel.CanRefresh)
        {
            // A background power notification can retire admission after the UI readiness check.
            _freshnessTimer.Stop();
            await _viewModel.UpdateProcessResourcesAsync(false, _windowLifetime.Token);
            try { await _viewModel.StopForPowerTransitionAsync(); }
            catch (System.IO.IOException) { /* Keep cleanup-unconfirmed guidance visible. */ }
        }
    }

    private async void OnCancel(object sender, RoutedEventArgs e) => await _viewModel.CancelRefreshAsync();

    private async void OnStartMonitoring(object sender, RoutedEventArgs e)
    {
        if (_diagnosticsPage?.LatencyWorking == true) { return; }
        if (_viewModel.IsPrivatePreview || !_viewModel.CanStartMonitoring) { return; }
        if (_developmentLab && !_trialStarting)
        {
            if (_developmentTrialTask is { IsCompleted: false }) { return; }
            _developmentTrialTask = null; // A new actual Start owns a new guard, never an automatic retry.
            _trialStopRequested = false; _closeLiveStopRequested = false;
            await RunDevelopmentTrialAsync(automatedTrial: false);
            return;
        }
        try { await _viewModel.StartMonitoringAsync(); }
        catch (InvalidOperationException error) when (error.Message == "MonitoringStartNotAvailable" &&
            _viewModel.RequiresPowerNotifications && !_viewModel.CanStartMonitoring)
        {
            // Retirement can win between the handler readiness check and model admission.
            try { await _viewModel.StopMonitoringAsync(); }
            catch (System.IO.IOException) { /* Keep cleanup-unconfirmed guidance visible. */ }
        }
        catch (System.IO.IOException) { /* Retain explicit cleanup fault; never restart automatically. */ }
    }

    private async void OnStartRecording(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanStartRecording) { return; }
        await _viewModel.StartRecordingAsync();
        if (ReferenceEquals(sender, StartRecordingButton)) { ShowHistory(); }
    }

    private void OnDashboardTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, DashboardTabs))
        {
            if (_productProcessReadings) { _viewModel.SetLiveHistoryPresentationActive(HistoryTab.IsSelected); }
            UpdateHardwarePage();
            _viewModel.SetLiveTrendVisible(LiveTab.IsSelected);
            if (HistoryTab.IsSelected && IsLoaded) { _ = _maintenance.LoadHistoryAsync(); }
            if (OptimizationTab.IsSelected && _maintenancePage is null)
            {
                _maintenancePage = new MaintenanceView(_maintenance);
                OptimizationTab.Content = _maintenancePage;
                if (IsLoaded) { _ = _maintenance.LoadHistoryAsync(); }
            }
            if (ExpertOptimizationTab.IsSelected && _deepStoragePage is null)
            {
                _deepStoragePage = new DeepStorageView(_maintenance);
                _deepStoragePage.ShowTool(_expertToolIndex);
                ExpertOptimizationTab.Content = _deepStoragePage;
                if (IsLoaded) { _ = _maintenance.LoadHistoryAsync(); }
            }
            if (RecommendationsTab.IsSelected && _diagnosticsPage is null)
            {
                _diagnosticsPage = new DiagnosticsView(_viewModel, () => (null, null));
                _diagnosticsPage.ConfigureLatency(PrepareLatencyAsync);
                _diagnosticsPage.WorkingChanged += RefreshActivity;
                RecommendationsTab.Content = _diagnosticsPage;
            }
            if (GamingTab.IsSelected && _gamingLabPage is null)
            {
                _gamingLabPage = new GamingLabView();
                _gamingLabPage.MaintenanceRunning = () => _maintenance.IsWorking || _diagnosticsPage?.LatencyWorking == true;
                _gamingLabPage.Connect(_viewModel);
                if (_powerSubscribed) { _gamingLabPage.EnableCapture(); }
                GamingTab.Content = _gamingLabPage;
            }
        }
    }

    private int _expertToolIndex;
    private void OnExpertToolNavigation(object sender, RoutedEventArgs args)
    {
        if (sender is not FrameworkElement { Tag: string tag } || !int.TryParse(tag, out var index) || index is < 0 or > 3) { return; }
        _expertToolIndex = index;
        if (!IsLoaded) { return; }
        ExpertOptimizationTab.IsSelected = true;
        _deepStoragePage?.ShowTool(index);
        if (ExpertOptimizationTab.Template.FindName("ExpertTool" + tag, ExpertOptimizationTab) is RadioButton selected) { selected.IsChecked = true; }
        CloseExpertFlyout();
    }
    internal void OpenSystemOverview() => LiveTab.IsSelected = true;
    internal void OpenSystemDiagnostics() => RecommendationsTab.IsSelected = true;
    internal void OpenExpertTool(int index, bool autoruns = false)
    {
        if (!_maintenance.CanManage || index is < 0 or > 3) { return; }
        if (index == 2 && autoruns) { OpenMaintenanceApplications(false); return; }
        _expertToolIndex = index; ExpertOptimizationTab.IsSelected = true;
        if (ExpertOptimizationTab.Template.FindName("ExpertTool" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), ExpertOptimizationTab) is RadioButton selected) { selected.IsChecked = true; }
        _deepStoragePage?.ShowTool(index);
    }
    private void UpdateHardwarePage()
    {
        if (HardwareTab.IsSelected && HardwareTab.Content is null)
        {
            var monitor = new HardwareMonitorView();
            HardwareTab.Content = monitor;
            _acerCompanions = EnableAcerSnapshot && !EnableDimm;
        }
        _viewModel.SetSensorPageVisible(HardwareTab.IsSelected);
        TickAcerSnapshot();
    }

    internal void OpenHardwareMonitor() => HardwareTab.IsSelected = true;
    private PerformanceTuningView? _legacyRecovery;
    internal void OpenTuningRecovery()
    {
        if (!_maintenance.CanManage) { return; }
        OpenMaintenanceHistory();
        _legacyRecovery ??= new PerformanceTuningView(_maintenance);
        LegacyRecoveryHost.Content = _legacyRecovery;
        LegacyRecoverySection.IsExpanded = true;
        _legacyRecovery.ShowRecoverySection();
        Dispatcher.BeginInvoke(() => LegacyRecoverySection.BringIntoView());
    }
    private void OpenLegacyRecovery(object sender, RoutedEventArgs args) => OpenTuningRecovery();
    internal void OpenAutoMaintenance()
    {
        OptimizationTab.IsSelected = true;
        _maintenancePage?.ShowAutoMaintenance();
    }
    internal void OpenGamingBenchmark() => GamingTab.IsSelected = true;
    internal bool OpenDiagnosticBenchmark(GamingSessionView session, GamingStreamView stream, GamingStreamView analysis)
    {
        if (_gamingLabPage?.IsCapturing == true) { return false; }
        // Build the existing page without starting capture; keep the selected archive in memory.
        if (_gamingLabPage is null)
        {
            _gamingLabPage = new GamingLabView { MaintenanceRunning = () => _maintenance.IsWorking || _diagnosticsPage?.LatencyWorking == true }; _gamingLabPage.Connect(_viewModel);
            if (_powerSubscribed) { _gamingLabPage.EnableCapture(); }
            GamingTab.Content = _gamingLabPage;
        }
        if (!_gamingLabPage.ShowDiagnosticBenchmark(session, stream, analysis)) { return false; }
        GamingTab.IsSelected = true; return true;
    }
    internal void OpenMaintenanceHistory()
    {
        var alreadySelected = HistoryTab.IsSelected;
        ShowHistory(); HistorySections.SelectedIndex = 1;
        if (alreadySelected || !IsLoaded) { _ = _maintenance.LoadHistoryAsync(); }
        Dispatcher.BeginInvoke(() => MaintenanceHistorySection.BringIntoView());
    }
    private void OpenMaintenanceFromHistory(object sender, RoutedEventArgs args) => OptimizationTab.IsSelected = true;

    internal void OpenGeminiSettings() { if (!SettingsTab.IsSelected) { _settingsOrigin = DashboardTabs.SelectedItem as TabItem; } SettingsTab.IsSelected = true; ProductSettings.ShowGemini(); }
    internal void OpenGamingDiagnosis()
    {
        GamingTab.IsSelected = true;
        _gamingLabPage?.ShowDiagnosis();
    }
    private void ShowHistory()
    {
        HistoryTab.IsSelected = true; HistorySections.SelectedIndex = 0;
        HistoryScroll.ScrollToTop();
    }

    private void OnShowHistory(object sender, RoutedEventArgs e) => ShowHistory();

    private void OnToggleRecordingSettings(object sender, RoutedEventArgs e)
    {
        RecordingOptionsPopup.IsOpen = !RecordingOptionsPopup.IsOpen;
    }

    private void OnShowRamSession(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanSelectRecordedSession || sender is not FrameworkElement { DataContext: RamRecordingSession session }) { return; }
        _viewModel.SelectedRecordedSession = session;
        ShowHistory();
    }
    private async void OnStopRecording(object sender, RoutedEventArgs e)
    {
        try { await _viewModel.StopRecordingAsync(); }
        catch (System.IO.IOException) { /* Retained explicit cleanup failure;Live is separate. */ }
    }
    private async void OnRefreshFiles(object sender, RoutedEventArgs e)
    { if (_viewModel.CanUseFileLibrary) { await _viewModel.RefreshSavedFilesAsync(); } }
    private async void OnOpenFile(object sender, RoutedEventArgs e)
    { if (_viewModel.CanOpenFile) { await _viewModel.OpenSelectedFileAsync(); } }
    private async void OnDeleteFile(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanDeleteFile || _viewModel.SelectedFile is not { } selected) { return; }
        var consent = ProductMessage.Show(this, "Permanently delete this exact selected recording file?\n\n" + selected.Label +
            "\n\nIncomplete/corrupt data cannot be recovered by Nexalyt. Other files will not be selected. This does not guarantee secure erasure.",
            "Nexalyt — confirm selected-file deletion", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (consent == MessageBoxResult.Yes) { await _viewModel.DeleteSelectedFileAsync(selected, Guid.NewGuid()); }
    }
    private void OnClearRecording(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CanClearRecording) { _viewModel.ClearRecording(); }
    }

    private bool _resumingLive;
    private async void OnResumePreview(object sender, RoutedEventArgs e) => await ResumeLiveAsync();

    private async Task ResumeLiveAsync()
    {
        bool Ready() => !_closing && !WaitingForMaintenanceClose && Volatile.Read(ref _powerPosted) == 0 &&
            _viewModel.CanResumePreview && _developmentTrialTask?.IsCompleted != false;
        if (_resumingLive || !Ready()) { return; }
        _resumingLive = true;
        Task monitoring;
        try
        {
            await Task.WhenAll(StopPortableSensorsAsync(), StopIntelCpuAsync(), StopDimmAsync());
            if (!await StopAcerSnapshotAsync() || !Ready() || _portableSensorExitUnconfirmed || _intelCpuExitUnconfirmed || _dimmExitUnconfirmed) { return; }
            _portableSensorTask = _intelCpuTask = _dimmTask = null;
            _developmentTrialTask = null;
            _trialStopRequested = false; _closeLiveStopRequested = false;
            _freshnessTimer.Start();
            monitoring = StartPrivatePreviewAsync();
        }
        finally { _resumingLive = false; }
        await monitoring;
    }

    private async Task PrepareLatencyAsync()
    {
        if (_closing || WaitingForMaintenanceClose || _maintenance.IsWorking || _maintenance.EmbeddedWinUtilOpen || _viewModel.CanStopRecording || _gamingLabPage is { IsCapturing: true } or { IsStartingBenchmark: true }) { throw new System.IO.IOException("LatencyBusy"); }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        using var deployment = Nexalyt.Latency.LatencyTrust.Verify();
        _viewModel.MarkOperatorPause(); _trialStopRequested = true; _acerStop?.Cancel();
        var sensors = Task.WhenAll(StopIntelCpuAsync(), StopDimmAsync(), StopPortableSensorsAsync());
        var live = _viewModel.StopMonitoringAsync();
        if (_cancelDevelopmentTrial is { } cancel) { await cancel(); }
        await live; await sensors;
        if (_developmentTrialTask is { } trial) { await trial; }
        if (_intelUhdWorker is { } gpu) { await gpu.StopAsync(); if (gpu.CleanupPending) { throw new System.IO.IOException("LatencyLiveCleanupPending"); } }
        if (!await StopAcerSnapshotAsync() || _dimmExitUnconfirmed || _intelCpuExitUnconfirmed || _portableSensorExitUnconfirmed || _viewModel.IsolatedCollector?.CleanupPending == true) { throw new System.IO.IOException("LatencyLiveCleanupPending"); }
    }

    private async void OnStopMonitoring(object sender, RoutedEventArgs e)
    {
        if (_experienceEnabled && _gamingLabPage?.IsCapturing == true && ProductMessage.Show(this,
            "Benchmark đang chạy. Dừng Live sẽ làm thiếu cảm biến và tiến trình trong phần còn lại; thu khung hình vẫn tiếp tục. Bạn muốn dừng Live?",
            "Dừng Live khi đang benchmark", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) { return; }
        if (ReferenceEquals(sender, PauseLiveButton)) { _viewModel.MarkOperatorPause(); }
        var cpuStop = Task.WhenAll(StopIntelCpuAsync(), StopDimmAsync(), StopPortableSensorsAsync(), StopAcerSnapshotAsync());
        _trialStopRequested = true;
        try
        {
            // Fence Live immediately; cancelling the guard first can defer the actual Stop behind callbacks.
            var stop = _viewModel.StopMonitoringAsync();
            if (_cancelDevelopmentTrial is { } cancelTrial) { await cancelTrial(); }
            await stop;
            if (_developmentTrialTask is { } trial) { await trial; }
            await cpuStop;
        }
        catch (System.IO.IOException) { /* Keep unconfirmed-cleanup guidance visible. */ }
    }

    // Exactly one auto-start per verified Preview Window; recording controls cannot activate collectors.
    internal Task StartPrivatePreviewAsync()
    {
        if (!_developmentLab || !_viewModel.IsPrivatePreview) { throw new InvalidOperationException("PrivatePreviewNotEnabled"); }
        if (_developmentTrialTask is not null) { return _developmentTrialTask; }
        var cancellation = new CancellationTokenSource();
        _cancelDevelopmentTrial = cancellation.CancelAsync;
        return _developmentTrialTask = RunDevelopmentTrialCoreAsync(false, cancellation, privatePreview: true);
    }

    // Legacy explicit lab entry point; Preview owns a separate finite auto-start task.
    public Task RunDevelopmentTrialAsync(bool automatedTrial = true)
    {
        if (!_developmentLab || _viewModel.IsPrivatePreview) { throw new InvalidOperationException("DevelopmentLabNotEnabled"); }
        if (_developmentTrialTask is not null) { return _developmentTrialTask; }
        var cancellation = new CancellationTokenSource();
        _cancelDevelopmentTrial = cancellation.CancelAsync;
        return _developmentTrialTask = RunDevelopmentTrialCoreAsync(automatedTrial, cancellation);
    }

    private async Task RunDevelopmentTrialCoreAsync(bool automatedTrial, CancellationTokenSource cancellation, bool privatePreview = false)
    {
        using var cancellationLease = cancellation;
        var token = cancellation.Token;
        await Task.Yield(); // Publish the owned guard task before callbacks/Close can observe it.
        var budget = _viewModel.ContinuousMonitoring && DevelopmentLab.IsProductBuild
            ? DevelopmentLab.ResourceBudget.Product(Environment.ProcessorCount, _viewModel.Overview.MemoryBytes)
            : new DevelopmentLab.ResourceBudget(Environment.ProcessorCount, _viewModel.ExtendedSessions, _viewModel.ContinuousMonitoring);
        var observations = new List<object>(privatePreview ? 0 : _viewModel.MonitoringSampleLimit);
        var failed = false;
        var measured = 0;
        var measuredMetrics = new HashSet<string>(StringComparer.Ordinal);
        var started = _labTime.GetTimestamp();
        TimeSpan Elapsed() => _labTime.GetElapsedTime(started);
        var stopWatchdog = TimeSpan.FromSeconds(_viewModel.ExtendedSessions ? 615 : 115);
        var phase = "IdleBaseline";
        string? failureCode = null;
        string? readFailureReason = null;
        // Keep the source's allowlisted cause on the cards; MonitoringFaulted is a report category.
        string GuardStopReason() => failureCode == "MonitoringFaulted" && readFailureReason is not null
            ? readFailureReason : failureCode ?? "TrialOperationFailed";
        bool? visibleBeforeStart = null;
        bool? enabledBeforeStart = null;
        string? stateBeforeStart = null;
        var monitoringStartRequested = false;
        object? liveEvidence = null;
        async Task CaptureAsync()
        {
            DevelopmentLab.ProcessResources ui;
            try { ui = await _readLabResources(); }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                failureCode ??= "ResourceReadFailed";
                throw;
            }
            if (WriteOverviewEvidence && liveEvidence is null && _viewModel.MonitoringSamples >= 6)
            {
                liveEvidence = new
                {
                    _viewModel.OverviewCpuClock,
                    _viewModel.OverviewCpuRelativePerformance,
                    _viewModel.OverviewStorageHealthLabel,
                    Metrics = _viewModel.Cards.Concat(_viewModel.StorageHealthCards).Select(card => new
                    { Id = card.Capability.MetricId, card.NumericValue, card.Unit, card.Quality, At = card.Observation?.Measurement.TimestampUtc }).ToArray(),
                    Sensors = _viewModel.CounterRows.Where(row => row.Observation.Kind is not Nexalyt.Contracts.PerformanceCounterKind.LogicalProcessorUtilization)
                        .Take(32).Select(row => new
                        {
                            Kind = row.Observation.Kind.ToString(),
                            row.Observation.Alias,
                            row.Observation.Measurement.Value,
                            row.Observation.Measurement.Unit,
                            row.Observation.Measurement.TimestampUtc,
                            row.Observation.Measurement.Quality
                        }).ToArray(),
                    _viewModel.ProcessResourcesStatus,
                    ProcessGroups = _viewModel.ProcessResources.Count
                };
            }
            var worker = _viewModel.IsolatedCollector?.Resources;
            var storage = _viewModel.RecordingWorkerResources;
            var cpu = _intelCpuResource;
            var gpu = _intelUhdWorker?.Resources;
            var dimm = _dimmResource;
            var lastPoint = budget.Points.Count == 0 ? null : budget.Points[^1];
            var elapsedMs = Elapsed().TotalMilliseconds;
            budget.Add(elapsedMs, ui, worker is { } sample
                ? new(sample.CpuTime.TotalMilliseconds, sample.WorkingSetBytes, sample.PrivateBytes, sample.Handles) : null,
                ui.DispatchReadyTimestamp is { } ready ? TimeProvider.System.GetElapsedTime(ready).TotalMilliseconds : null,
                storage is { } fileWorker ? new(fileWorker.CpuTime.TotalMilliseconds, fileWorker.WorkingSetBytes, fileWorker.PrivateBytes, fileWorker.Handles) : null,
                _portableSensorResource is { } portable ? new(portable.CpuMs, 0, portable.PrivateBytes, 0) : cpu is null ? null : new(cpu.CpuMs, 0, cpu.PrivateBytes, 0),
                gpu is { } helper ? new(helper.CpuTime.TotalMilliseconds, helper.WorkingSetBytes, helper.PrivateBytes, helper.Handles) : null,
                // The legacy DIMM helper and the board host are mutually exclusive.
                dimm is null ? _boardResource : new(dimm.CpuMs, 0, dimm.PrivateBytes, 0));
            if (budget.Points.Count > 0 && budget.Points[^1] != lastPoint)
            {
                _viewModel.RecordDiagnosticResources(budget.Points[^1]);
                if (privatePreview && _viewModel.ContinuousMonitoring)
                {
                    _liveCpuPressure = budget.MemoryPressure ||
                        ReduceLivePresentation(budget.Points[^1].ObservedCapacityCpuPercent, _liveCpuPressure);
                    _viewModel.ConserveLive = _liveCpuPressure && !HasActiveBenchmark && !_viewModel.CanStopRecording;
                }
            }
            if (budget.FailureCode is { } reason)
            {
                failed = true;
                failureCode ??= reason;
                _viewModel.RecordGuardFailure(budget);
            }
            if (!_viewModel.ContinuousMonitoring && Elapsed() >= stopWatchdog)
            {
                failed = true;
                failureCode ??= "TrialDeadlineExceeded";
            }
        }
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (!monitoringStartRequested) { return; } // Preparation still exposes the preceding session's stopped history.
            if (_viewModel.State == DashboardState.Faulted)
            {
                failed = true;
                failureCode ??= "MonitoringFaulted";
                // Cards are replaced during Stop; retain only the original allowlisted UI reason.
                readFailureReason ??= _viewModel.Cards[0].Reason switch
                {
                    "CollectorReadTimedOut" => "CollectorReadTimedOut",
                    "CollectorCleanupUnconfirmed" => "CollectorCleanupUnconfirmed",
                    "CollectorSessionRetired" => "CollectorSessionRetired",
                    "ObservationContractViolation" => "ObservationContractViolation",
                    "ObservationReadFailed" => "ObservationReadFailed",
                    _ => "MonitoringFaulted",
                };
            }
            if (privatePreview) { return; } // Live history owns bounded frames; do not duplicate a lab trace.
            if (e.PropertyName != nameof(MainViewModel.MonitoringSamples) || _viewModel.MonitoringSamples <= observations.Count ||
                observations.Count >= _viewModel.MonitoringSampleLimit) { return; }
            var values = _viewModel.Cards.Select(card => card.Observation).Where(item => item is not null).ToArray();
            if (values.Length > 2 || values.Any(item => item!.Capability.MetricId is not ("cpu.utilization" or "memory.physical.used.percent")))
            {
                failed = true;
                failureCode ??= "UnexpectedLabMetric";
                return;
            }
            measured += values.Count(item => item!.Measurement.Quality == Nexalyt.Domain.MeasurementQuality.Measured);
            foreach (var item in values.Where(item => item!.Measurement.Quality == Nexalyt.Domain.MeasurementQuality.Measured))
            {
                measuredMetrics.Add(item!.Capability.MetricId);
            }
            if (values.Any(item => item!.Measurement.Quality == Nexalyt.Domain.MeasurementQuality.Synthetic))
            {
                failed = true;
                failureCode ??= "SyntheticValueRejected";
            }
            observations.Add(new { Sample = _viewModel.MonitoringSamples, Values = values });
        }
        async Task WriteReportAsync(bool passed)
        {
            if (privatePreview) { return; } // No telemetry trace or persistence on Preview.
            var collector = _viewModel.IsolatedCollector;
            var readFailure = collector?.LastReadFailure;
            var report = new
            {
                DevelopmentLab = true,
                AutomatedTrial = automatedTrial,
                MvpFlowPassed = passed,
                ManualStopVerified = !failed && _trialStopRequested && _viewModel.MonitoringSamples is >= 5 and < 30 &&
                    measuredMetrics.Contains("cpu.utilization") && measuredMetrics.Contains("memory.physical.used.percent") &&
                    collector is { CleanupPending: false, LastExitCode: 0 } && _viewModel.State == DashboardState.Stopped &&
                    _viewModel.HistoryFrameCount == _viewModel.MonitoringSamples && HistoryGrid.Items.Count == _viewModel.MonitoringSamples,
                StopButtonRequested = _trialStopRequested,
                FailurePhase = failed ? phase : null,
                FailureCode = failureCode,
                ReadFailureReason = readFailureReason,
                CollectorReadFailure = readFailure is { } diagnostic ? new
                {
                    diagnostic.Stage,
                    diagnostic.Cause,
                    diagnostic.ElapsedMilliseconds,
                    diagnostic.NativeErrorCode
                } : null,
                MonitoringStartRequested = monitoringStartRequested,
                WindowVisibleBeforeStart = visibleBeforeStart,
                StartEnabledBeforeAttempt = enabledBeforeStart,
                StateBeforeStart = stateBeforeStart,
                Samples = _viewModel.MonitoringSamples,
                SampleLimit = _viewModel.MonitoringSampleLimit,
                SessionTimeLimitSeconds = _viewModel.MonitoringTimeLimit.TotalSeconds,
                SessionTimeLimitReached = _viewModel.MonitoringTimeLimitReached,
                HistoryFrames = _viewModel.HistoryFrameCount,
                BoundHistoryRows = HistoryGrid.Items.Count,
                MeasuredValues = measured,
                CleanupPending = collector?.CleanupPending,
                LastExitCode = collector?.LastExitCode,
                UiVisible = IsVisible,
                EffectiveLogicalProcessors = Environment.ProcessorCount,
                DgpuWake = "NotTested_NoPassiveEvidence",
                Observations = observations,
                WorkerCpuCoverage = "LastLiveSnapshots_UnobservedTailExcluded",
                Resources = budget.Points.Select(point => new
                {
                    point.ElapsedMs,
                    point.Ui,
                    WorkerCpuMs = point.Worker?.CpuMs,
                    WorkerWorkingSet = point.Worker?.WorkingSet,
                    WorkerPrivateBytes = point.Worker?.PrivateBytes,
                    WorkerHandles = point.Worker?.Handles,
                    point.EffectiveCapacityCpuPercent,
                    point.ObservedCapacityCpuPercent,
                    point.CpuCoveragePartial,
                    point.UiDispatchDelayMs
                }).ToArray()
            };
            try
            {
                await Task.Run(() =>
                {
                    // Reserve space for LabReady/newline framing inside the harness's total byte quota.
                    var json = DevelopmentLab.SerializeReport(report, (_viewModel.ExtendedSessions ? 1024 * 1024 : 256 * 1024) - 128);
                    Console.WriteLine(json);
                    Console.Out.Flush();
                });
            }
            catch (NotSupportedException) // Fixed-capacity serializer refused an oversized report before any output.
            {
                failed = true;
                failureCode = "ReportSizeBoundExceeded";
                await _viewModel.StopForMonitoringGuardAsync(failureCode);
                try
                {
                    await Task.Run(() => Console.WriteLine("{\"DevelopmentLab\":true,\"MvpFlowPassed\":false,\"FailureCode\":\"ReportSizeBoundExceeded\",\"Evidence\":\"Incomplete\"}"));
                }
                catch (Exception error) when (error is System.IO.IOException or ObjectDisposedException) { /* Terminal sink failure; no retry. */ }
            }
            catch (Exception error) when (error is System.IO.IOException or ObjectDisposedException)
            {
                // A disconnected diagnostic sink is not a reason to crash a retained manual Window or retry output.
                if (_viewModel.State == DashboardState.Stopped)
                {
                    await _viewModel.StopForMonitoringGuardAsync(failureCode ?? "ReportWriteFailed");
                }
            }
        }
        _viewModel.PropertyChanged += Changed;
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); // Loaded/power setup must precede automated admission.
            token.ThrowIfCancellationRequested();
            await _viewModel.PrepareMonitoringGuardAsync(token);
            await CaptureAsync();
            if (failed) { throw new InvalidOperationException("LabResourceBudgetExceeded"); }
            // Finite trials capture a comparable ten-second idle baseline. Product Live can
            // start after the first resource check and still collects guarded CPU deltas every two seconds.
            if (!_viewModel.ContinuousMonitoring)
            {
                for (var index = 0; index < 5; index++)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), _labTime, token);
                    await CaptureAsync();
                    if (failed) { throw new InvalidOperationException("LabResourceBudgetExceeded"); }
                }
            }
            token.ThrowIfCancellationRequested();
            phase = "StartReadiness";
            // Wait/Keep open is reversible, but a pending close must not admit
            // the first Live read while maintenance is still draining.
            while (_pendingCloseAdmission is { } decision) { await decision.Task.WaitAsync(token); }
            token.ThrowIfCancellationRequested();
            visibleBeforeStart = _labVisible();
            if (!failed) { _viewModel.ConfirmMonitoringGuardReady(); }
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            token.ThrowIfCancellationRequested();
            enabledBeforeStart = privatePreview ? _viewModel.CanStartMonitoring : StartMonitoringButton.IsEnabled;
            stateBeforeStart = _viewModel.State.ToString();
            if (visibleBeforeStart != true || enabledBeforeStart != true || failed)
            {
                failureCode ??= visibleBeforeStart != true ? "WindowNotVisible" : enabledBeforeStart != true ? "StartUnavailable" : "ReadinessFailed";
                throw new InvalidOperationException("LabWindowNotReady");
            }
            phase = "Monitoring";
            monitoringStartRequested = true;
            _trialStarting = true;
            try
            {
                if (privatePreview) { _ = _viewModel.StartMonitoringAsync(); } // Owned/observed through MonitoringCompletion below.
                else { StartMonitoringButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent)); }
            }
            finally { _trialStarting = false; }
            if (!_viewModel.CanStopMonitoring) { failureCode = "StartUnavailable"; throw new InvalidOperationException("LabStartNotAdmitted"); }
            var completion = _viewModel.MonitoringCompletion;
            while (!completion.IsCompleted)
            {
                using var interval = CancellationTokenSource.CreateLinkedTokenSource(token);
                var delay = Task.Delay(TimeSpan.FromSeconds(2), _labTime, interval.Token);
                await Task.WhenAny(completion, delay);
                await interval.CancelAsync(); // No orphaned delay/timer when Stop wins.
                token.ThrowIfCancellationRequested();
                await CaptureAsync();
                if (failed)
                {
                    await _viewModel.StopForMonitoringGuardAsync(GuardStopReason());
                }
            }
            await completion;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var history = _viewModel.HistoryFrameCount;
            var rows = HistoryGrid.Items.Count;
            var collector = _viewModel.IsolatedCollector!;
            var expectedHistory = Math.Min(_viewModel.MonitoringSamples, Nexalyt.Modules.Telemetry.InMemoryHistoryBuffer.MaximumFrames);
            var completedBound = _viewModel.MonitoringSamples == _viewModel.MonitoringSampleLimit ||
                (_viewModel.ExtendedSessions && _viewModel.MonitoringTimeLimitReached);
            var validHistory = _viewModel.ExtendedSessions ? history > 0 && history <= expectedHistory : history == 30;
            var passed = !failed && completedBound && validHistory && rows == history &&
                measuredMetrics.Contains("cpu.utilization") && measuredMetrics.Contains("memory.physical.used.percent") &&
                _viewModel.State == DashboardState.Stopped && collector is { CleanupPending: false, LastExitCode: 0 };
            await WriteReportAsync(passed);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            var operatorStop = error is OperationCanceledException && token.IsCancellationRequested &&
                (_trialStopRequested || _closeLiveStopRequested) && !failed && failureCode is null;
            failed = !operatorStop;
            failureCode ??= token.IsCancellationRequested ? (_trialStopRequested ? "OperatorStop" : "WindowClosed") : "TrialOperationFailed";
            try
            {
                if (!_closing)
                {
                    if (failed) { await _viewModel.StopForMonitoringGuardAsync(GuardStopReason()); }
                    else { await _viewModel.StopMonitoringAsync(); }
                }
            }
            catch (System.IO.IOException) { /* Do not abandon an unconfirmed worker. */ }
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await WriteReportAsync(false); // Preserve partial evidence; a missing report is never a PASS.
        }
        finally
        {
            _viewModel.PropertyChanged -= Changed;
            _cancelDevelopmentTrial = null;
            _liveCpuPressure = false;
            _viewModel.ConserveLive = false;
            _viewModel.CompleteMonitoringGuard();
            if (WriteOverviewEvidence)
            {
                var collector = _viewModel.IsolatedCollector;
                var report = new
                {
                    OverviewEvidence = true,
                    Profile = _viewModel.PreviewProfile.Name,
                    Failed = failed,
                    Cause = failureCode,
                    ReadFailure = readFailureReason,
                    CollectorReadFailure = collector?.LastReadFailure is { } diagnostic
                        ? new { diagnostic.Stage, diagnostic.Cause, diagnostic.ElapsedMilliseconds, diagnostic.NativeErrorCode }
                        : null,
                    Samples = _viewModel.MonitoringSamples,
                    HistoryFrames = _viewModel.HistoryFrameCount,
                    _viewModel.RecordedFrameCount,
                    CleanupPending = collector?.CleanupPending,
                    WorkerExitCode = collector?.LastExitCode,
                    Processors = Environment.ProcessorCount,
                    Live = liveEvidence,
                    IntelUhd = _intelUhdEvidence,
                    IntelCpu = _intelCpuEvidence,
                    IntelCpuExitUnconfirmed = _intelCpuExitUnconfirmed,
                    IntelUhdCleanupPending = _intelUhdWorker?.CleanupPending,
                    IntelUhdWorkerExitCode = _intelUhdWorker?.LastExitCode,
                    Resources = budget.Points
                };
                try
                {
                    var json = DevelopmentLab.SerializeReport(report, 160 * 1024);
                    await Task.Run(() => { Console.WriteLine(json); Console.Out.Flush(); });
                }
                catch (Exception error) when (error is System.IO.IOException or ObjectDisposedException or NotSupportedException)
                { /* Loss of the opt-in evidence sink cannot reactivate a stopped worker. */ }
            }
        }
        if (automatedTrial && _viewModel.IsolatedCollector is { CleanupPending: false }) { Close(); }
    }

    private void OnClearHistory(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CanClearHistory) { _viewModel.ClearHistory(); }
    }

    // Let the Standard worker and initial WPF bindings settle before starting additional work.
    // Finite qualification sessions keep their original cadence.
    private bool _liveCpuPressure;
    private bool _freshnessRunning;
    internal static bool ReduceLivePresentation(double? measured, bool reduced) =>
        measured is { } value ? value >= DevelopmentLab.ResourceBudget.MaximumCpuPercent * (reduced ? 0.5 : 0.75) : reduced;
    private bool ReadyForOptionalWork(int minimumSamples) =>
        !_viewModel.ContinuousMonitoring || _viewModel.MonitoringSamples >= minimumSamples;

    private async void OnFreshnessTick(object? sender, EventArgs e)
    {
        if (_closing || _freshnessRunning) { return; }
        _freshnessRunning = true;
        try { await RefreshLivePresentationAsync(); }
        catch (OperationCanceledException) when (_closing || _windowLifetime.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (_closing) { }
        finally { _freshnessRunning = false; }
    }

    private async Task RefreshLivePresentationAsync()
    {
        RefreshActivity();
        TickSupportPrompt();
        SupportSourceState.UpdateLive(_viewModel.LiveIndicator, _viewModel.OverviewGpuTemperatureState);
        string? DiskState(Nexalyt.Contracts.PerformanceCounterKind kind) => _viewModel.LiveIndicator == "Live" &&
            _viewModel.CounterRows.FirstOrDefault(row => row.Observation.Kind == kind) is { } row
                ? row.Observation.Measurement.Value is not null ? "Measured" : row.Observation.Measurement.Reason : null;
        SupportSourceState.UpdateDisks(DiskState(Nexalyt.Contracts.PerformanceCounterKind.OverviewDiskRead), DiskState(Nexalyt.Contracts.PerformanceCounterKind.OverviewDiskWrite));
        _viewModel.UpdateRecordingClock();
        _viewModel.ExpireDiagnostics();
        _viewModel.IsMinimized = WindowState == WindowState.Minimized;
        var presentNow = !_viewModel.IsMinimized && PresentNow();
        if (presentNow) { _viewModel.FlushGpuPresentation(); if (LiveTab.IsSelected) { RefreshOverviewHome(); } }
        if (!_viewModel.IsMinimized) { _viewModel.ExpireReadings(); }
        _viewModel.ExpireCounterReadings();
        _viewModel.FlushCounterPresentation();
        if (presentNow) { _viewModel.RefreshSensorPage(); }
        TickIntelCpu();
        TickPortableSensors();
        TickDimm();
        TickAcerSnapshot();
        await TickIntelUhdAsync();
        if (_productProcessReadings && !_closing && (!_liveCpuPressure || presentNow || _gamingLabPage?.IsCapturing == true))
        {
            await _viewModel.UpdateProcessResourcesAsync(
                ((LiveTab.IsSelected && !_viewModel.IsMinimized) || _gamingLabPage?.IsCapturing == true) &&
                    _viewModel.LiveIndicator == "Live" && ReadyForOptionalWork(5) && (!_liveCpuPressure || HasActiveBenchmark) &&
                    CanSampleProcesses(_gamingLabPage?.IsCapturing == true, _viewModel.MonitoringSamples,
                        _portableSensorTask is { IsCompleted: false }, _portableSensorResource?.Status),
                _windowLifetime.Token, _gamingLabPage?.CaptureTarget);
        }
    }

    // Avoid scheduling the first background-process scan during hardware discovery.
    // Never hold a game capture or block indefinitely on a missing sensor frame.
    internal static bool CanSampleProcesses(bool gaming, int samples, bool sensorsRunning, string? status) =>
        gaming || !sensorsRunning || samples >= 12 || status is not (null or "Starting");

    private bool _acerCompanions;
    private readonly BoardVisit _boardVisit = new();

    // Only a previously productive reader may recover once from a confirmed exit.
    // Every restart still needs ownership, resource checks and the full cooldown.
    internal sealed class BoardVisit
    {
        internal string? Failure { get; private set; }
        private bool _recovered;
        internal bool RecoverOnce(bool hadSample, Exception error)
        {
            if (_recovered || !hadSample || error is not System.IO.IOException { Message: "SensorHelperStopped" or "SensorHelperExit7" })
            { return false; }
            _recovered = true;
            return true;
        }
        internal void Fail(string reason) => Failure = reason;
        internal bool CanStart(bool selected, Task<bool>? previous, TimeSpan? sinceExit)
        {
            if (!selected) { Failure = null; _recovered = false; return false; }
            return Failure is null && (previous is null ||
                previous.IsCompletedSuccessfully && previous.Result &&
                sinceExit is { } elapsed && elapsed >= TimeSpan.FromSeconds(10));
        }
    }
    private long? _lastBoardExit;
    private long _retiredBoardCpu;
    private DevelopmentLab.ProcessResources? _boardResource;

    internal static bool BoardVisible(bool live, bool selected, bool minimized, bool busy) =>
        live && selected && !minimized && !busy;

    private bool WantsBoard => !_closing && IsVisible && _acerCompanions && !_liveCpuPressure &&
        BoardVisible(_viewModel.LiveIndicator == "Live", HardwareTab.IsSelected, WindowState == WindowState.Minimized,
            WaitingForMaintenanceClose || HasActiveBenchmark || _maintenance.IsWorking || _powerPosted != 0);

    private void TickAcerSnapshot()
    {
        if (!_acerCompanions || _closing || HardwareTab.Content is not HardwareMonitorView monitor) { return; }
        var wanted = WantsBoard;
        if (!wanted) { _acerStop?.Cancel(); }
        _viewModel.ExpireAcerSnapshot(wanted);
        var allowed = _boardVisit.CanStart(HardwareTab.IsSelected, _acerTask,
            _lastBoardExit is { } exit ? _labTime.GetElapsedTime(exit) : null);
        if (wanted && allowed && AdministrationSession.Ready && !_portableSensorExitUnconfirmed &&
            _portableSensorResource is { Elevated: true, Status: "Ready" or "Partial" })
        {
            _acerStop?.Dispose();
            _acerStop = CancellationTokenSource.CreateLinkedTokenSource(_windowLifetime.Token);
            _acerTask = ReadAcerSnapshotAsync(_acerStop.Token);
        }
        var notice = !wanted ? null : _acerTask is { IsCompletedSuccessfully: true } task && !task.Result
            ? "Chưa xác nhận bộ đọc bo mạch đã thoát. Đã ngừng đọc để tránh chạy trùng."
            : _boardVisit.Failure ?? _viewModel.AcerNotice;
        monitor.AcerNotice.Text = notice ?? string.Empty;
        monitor.AcerNotice.Visibility = notice is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task<bool> ReadAcerSnapshotAsync(CancellationToken token)
    {
        var hadSample = false;
        try
        {
            await Task.Run(() => PortableSensorSession.RunBoardAsync(packet => Dispatcher.InvokeAsync(() =>
            {
                if (_closing || token.IsCancellationRequested || !WantsBoard) { return; }
                // The guard compares cumulative CPU across child replacements within one Live session.
                _boardResource = new(_retiredBoardCpu + packet.CpuMs, 0, packet.PrivateBytes, 0);
                if (packet.Sample is not { } sample) { return; }
                if (System.Diagnostics.Stopwatch.GetElapsedTime(packet.SourceQpc) > TimeSpan.FromSeconds(4)) { return; }
                var snapshot = AcerSensorSnapshot.Validate(sample);
                _viewModel.SetAcerSnapshot(snapshot with
                {
                    Captured = DateTimeOffset.UtcNow - System.Diagnostics.Stopwatch.GetElapsedTime(packet.SourceQpc),
                });
                hadSample |= snapshot.PchTemperature.HasValue || snapshot.ExternalTemperature.HasValue;
            }).Task, token), token);
        }
        catch (Exception error) when (SensorReadFailure(error) || error is ArgumentException)
        {
            var uncertain = error is System.IO.IOException { Message: "SensorHelperExitUnconfirmed" or "AdminLaunchUnverified" };
            if (uncertain || !token.IsCancellationRequested)
            {
                if (!_closing && HardwareTab.IsSelected && _boardVisit.Failure is null)
                {
                    _viewModel.SetAcerSnapshot(null);
                    if (!_boardVisit.RecoverOnce(hadSample, error))
                    {
                        _boardVisit.Fail(error.Message switch
                        {
                            "SensorHelperExit5" => "Bộ đọc Acer đã đạt giới hạn bộ nhớ.",
                            "SensorHelperExit6" => "Cảm biến Acer phản hồi quá chậm. Mở lại tab để thử lại.",
                            _ => "Không đọc được cảm biến Acer/PCH. Mở lại tab để thử lại.",
                        });
                    }
                }
            }
            return !uncertain;
        }
        finally
        {
            // Start the cooldown at exit, even if the last read was cancelled mid-sample.
            _lastBoardExit = _labTime.GetTimestamp();
            if (_boardResource is { } final) { _retiredBoardCpu = (long)final.CpuMs; }
            _boardResource = null;
        }
        return true;
    }

    private async Task<bool> StopAcerSnapshotAsync()
    {
        var stop = _acerStop;
        stop?.Cancel();
        if (_acerTask is not { } task) { return true; }
        var exited = await task;
        if (ReferenceEquals(stop, _acerStop)) { stop?.Dispose(); _acerStop = null; }
        return exited;
    }

    private void TickDimm()
    {
        if (!EnableDimm || _closing) { return; }
        if (_viewModel.LiveIndicator != "Live")
        {
            _dimmStop?.Cancel();
            _viewModel.PresentSpdTemperatures(null);
            return;
        }
        if (_dimmResource is not null && _labTime.GetElapsedTime(_dimmReceivedAt) > TimeSpan.FromSeconds(8))
        { _viewModel.PresentSpdTemperatures(null); }
        // Let Windows finish the CPU elevation prompt before requesting DIMM elevation.
        if (EnableIntelCpu && _intelCpuTask is { IsCompleted: false } && _intelCpuResource is null) { return; }
        if (_dimmTask is null && !_dimmExitUnconfirmed && ReadyForOptionalWork(12))
        {
            _dimmStop = new CancellationTokenSource();
            _dimmTask = RunDimmAsync(_dimmStop.Token);
        }
    }

    private async Task RunDimmAsync(CancellationToken token)
    {
        try
        {
            await Task.Run(() => IntelCpuLiveSession.RunDimmAsync(frame => Dispatcher.InvokeAsync(() =>
            {
                if (_closing || token.IsCancellationRequested || _viewModel.LiveIndicator != "Live") { return; }
                _dimmResource = frame;
                _dimmReceivedAt = frame.ReceivedAtQpc ?? _labTime.GetTimestamp();
                var now = _labTime.GetTimestamp();
                var fresh = frame.ReceivedAtQpc.HasValue && _labTime.TimestampFrequency == System.Diagnostics.Stopwatch.Frequency &&
                    _dimmReceivedAt >= 0 && _dimmReceivedAt <= now && _labTime.GetElapsedTime(_dimmReceivedAt, now) <= TimeSpan.FromSeconds(8);
                _viewModel.PresentSpdTemperatures(fresh ? frame.Sensors : null);
            }).Task, _viewModel.ContinuousMonitoring, token), token);
        }
        catch (Exception error) when (SensorReadFailure(error))
        {
            _dimmExitFailed |= error is System.IO.IOException { Message: "CpuHelperExitUnconfirmed" };
        }
        finally
        {
            _dimmResource = null;
            _viewModel.PresentSpdTemperatures(null);
        }
    }

    private async Task StopDimmAsync()
    {
        var stop = _dimmStop;
        stop?.Cancel();
        _viewModel.PresentSpdTemperatures(null);
        if (_dimmTask is { } running && !await WaitForSensorStopAsync(running, TimeSpan.FromSeconds(5))) { return; }
        if (ReferenceEquals(stop, _dimmStop))
        {
            stop?.Dispose();
            _dimmStop = null;
        }
    }

    private void TickIntelCpu()
    {
        if (!EnableIntelCpu || _closing) { return; }
        if (_viewModel.LiveIndicator != "Live")
        {
            _intelCpuStop?.Cancel();
            _viewModel.PresentIntelCpu(null);
            return;
        }
        _viewModel.ExpireIntelCpu();
        if (_intelCpuTask is null && !_intelCpuExitUnconfirmed && ReadyForOptionalWork(9))
        {
            _intelCpuStop = new CancellationTokenSource();
            _intelCpuTask = RunIntelCpuAsync(_intelCpuStop.Token);
        }
    }

    private async Task StopIntelCpuAsync()
    {
        var stop = _intelCpuStop;
        stop?.Cancel();
        _viewModel.PresentIntelCpu(null);
        if (_intelCpuTask is { } running && !await WaitForSensorStopAsync(running, TimeSpan.FromSeconds(5))) { return; }
        if (ReferenceEquals(stop, _intelCpuStop))
        {
            stop?.Dispose();
            _intelCpuStop = null;
        }
    }

    private async Task RunIntelCpuAsync(CancellationToken token)
    {
        try
        {
            await Task.Run(() => IntelCpuLiveSession.RunAsync(frame => Dispatcher.InvokeAsync(() =>
            {
                if (_closing || token.IsCancellationRequested || _viewModel.LiveIndicator != "Live") { return; }
                _intelCpuResource = frame;
                _viewModel.PresentIntelCpu(frame);
                if (WriteOverviewEvidence)
                {
                    _intelCpuEvidence = new
                    {
                        Frame = frame,
                        _viewModel.OverviewCpuTemperature,
                        _viewModel.OverviewCpuPower,
                        _viewModel.OverviewCpuEffectiveClock,
                    };
                }
            }).Task, _viewModel.ContinuousMonitoring, token), token);
        }
        catch (Exception error) when (SensorReadFailure(error))
        {
            _intelCpuExitFailed |= error is System.IO.IOException { Message: "CpuHelperExitUnconfirmed" };
            if (WriteOverviewEvidence && !token.IsCancellationRequested)
            { _intelCpuEvidence = new { Failure = error.GetType().Name }; }
        }
        finally
        {
            _intelCpuResource = null;
            _viewModel.PresentIntelCpu(null);
        }
    }

    private async Task TickIntelUhdAsync()
    {
        if (IntelUhdDeployment is null || _closing || _intelUhdBusy) { return; }
        _intelUhdBusy = true;
        try
        {
            if (_viewModel.LiveIndicator != "Live")
            {
                _viewModel.PresentIntelUhd(null);
                if (_intelUhdWorker is { } previous)
                {
                    await previous.StopAsync();
                    _intelUhdWorker = null;
                }
                _intelUhdFailed = false;
                _intelUhdAttempts = 0;
                _intelUhdBudget = null;
                _intelUhdClock.Reset();
                return;
            }
            if (!_viewModel.HasMappedIntelUhd || _intelUhdFailed || _intelUhdWorker is null && !ReadyForOptionalWork(6)) { return; }
            if (!_viewModel.ContinuousMonitoring && (_intelUhdAttempts >= 600 || _intelUhdClock.Elapsed >= TimeSpan.FromMinutes(10)))
            {
                if (_intelUhdWorker is { } expired) { await expired.StopAsync(); }
                _viewModel.PresentIntelUhd(null);
                return;
            }
            var worker = _intelUhdWorker ??= new(IntelUhdDeployment,
                CollectorProfile.IntelUhdProviderId, CollectorProfile.IntelUhd.Capabilities, TimeSpan.FromSeconds(2),
                profile: CollectorProfile.IntelUhd, startupTimeout: TimeSpan.FromSeconds(10));
            if (!_intelUhdClock.IsRunning) { _intelUhdClock.Start(); }
            if (_intelUhdAttempts < int.MaxValue) { _intelUhdAttempts++; }
            var samples = await worker.ReadAsync(_windowLifetime.Token);
            if (_closing || _viewModel.LiveIndicator != "Live") { return; }
            var ui = await _readLabResources();
            if (_closing || _viewModel.LiveIndicator != "Live") { return; }

            var standard = _viewModel.IsolatedCollector?.Resources;
            var auxiliary = worker.Resources;
            var budget = _intelUhdBudget ??= new(Environment.ProcessorCount, extendedSessions: true, rolling: _viewModel.ContinuousMonitoring);
            budget.Add(_intelUhdClock.Elapsed.TotalMilliseconds, ui,
                standard is { } main ? new(main.CpuTime.TotalMilliseconds, main.WorkingSetBytes, main.PrivateBytes, main.Handles) : null,
                storageWorker: auxiliary is { } side ? new(side.CpuTime.TotalMilliseconds, side.WorkingSetBytes, side.PrivateBytes, side.Handles) : null);
            if (budget.FailureCode is { } limits)
            {
                _intelUhdFailed = true;
                _viewModel.PresentIntelUhd(null);
                await worker.StopAsync();
                if (WriteOverviewEvidence) { _intelUhdEvidence = new { Guard = limits }; }
                return;
            }
            _viewModel.PresentIntelUhd(samples);
            if (WriteOverviewEvidence)
            {
                if (_intelUhdAttempts == 1) { _viewModel.SelectIntelUhdForEvidence(); }
                _intelUhdEvidence = new
                {
                    _viewModel.OverviewGpuStatus,
                    _viewModel.OverviewGpuClock,
                    _viewModel.OverviewGpuPower,
                    _viewModel.OverviewGpuTemperature,
                    Values = samples.Select(item => new
                    {
                        item.Capability.MetricId,
                        item.Measurement.Value,
                        item.Measurement.Unit,
                        item.Measurement.TimestampUtc,
                        item.Measurement.Quality,
                        item.Measurement.Reason,
                    }).ToArray(),
                    WorkerPrivateBytes = auxiliary?.PrivateBytes,
                };
            }
        }
        catch (Exception error) when (error is System.IO.IOException or TimeoutException or OperationCanceledException or InvalidOperationException)
        {
            _intelUhdFailed = true;
            _viewModel.PresentIntelUhd(null);
            if (WriteOverviewEvidence) { _intelUhdEvidence = new { Failure = error.GetType().Name, Diagnostic = _intelUhdWorker?.LastReadFailure }; }
        }
        finally { _intelUhdBusy = false; }
    }

    private Task<bool>? _powerDrain;
    private bool CanResumeAfterWake => !_closing && !WaitingForMaintenanceClose && !_trialStopRequested &&
        !_closeLiveStopRequested && !_maintenance.IsWorking && !_maintenance.EmbeddedWinUtilOpen &&
        !HasActiveBenchmark && _diagnosticsPage?.LatencyWorking != true;

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (_closing || Dispatcher.HasShutdownStarted || e.Mode is not (PowerModes.Suspend or PowerModes.Resume)) { return; }
        // This event can arrive off Dispatcher: fence the transport before queueing UI completion.
        _ = _viewModel.RetireForPowerTransition();
        var epoch = _viewModel.PowerEpoch;
        Interlocked.Exchange(ref _powerPosted, 1);
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (_closing || Dispatcher.HasShutdownStarted || epoch != _viewModel.PowerEpoch) { return; }
            var drain = _powerDrain ??= DrainPowerAsync();
            if (!await drain || e.Mode != PowerModes.Resume || _closing || _powerDrain != drain ||
                epoch != _viewModel.PowerEpoch || !_viewModel.FinishProductPowerTransition(epoch)) { return; }
            _powerDrain = null;
            Interlocked.Exchange(ref _powerPosted, 0);
            _freshnessTimer.Start();
            if (_viewModel.WasLiveAtSuspend && CanResumeAfterWake) { await ResumeLiveAsync(); }
        });
    }

    private async Task<bool> DrainPowerAsync()
    {
        _freshnessTimer.Stop();
        _gamingLabPage?.StopForPowerTransition();
        _diagnosticsPage?.CancelLatency();
        var acer = StopAcerSnapshotAsync();
        var drained = await DrainForCloseAsync(_viewModel.DrainProductPowerAsync(),
            _viewModel.UpdateProcessResourcesAsync(false, _windowLifetime.Token),
            StopIntelCpuAsync(), StopDimmAsync(), StopPortableSensorsAsync(), StopOptionalGpuAsync(),
            acer, _developmentTrialTask ?? Task.CompletedTask);
        if (drained && await acer && !_intelCpuExitUnconfirmed && !_portableSensorExitUnconfirmed && !_dimmExitUnconfirmed)
        { return true; }
        SupportSession.Current?.Record("close-pending");
        return false;
    }

    private void DetachPowerEvents()
    {
        if (!_powerSubscribed) { return; }
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _powerSubscribed = false;
    }

    internal static async Task<bool> DrainForCloseAsync(params Task[] tasks)
    {
        // Await every owner even on failure. WhenAll throws only the first error, so
        // inspect the entire set before classifying a failure as safe to retry.
        var all = Task.WhenAll(tasks);
        try { await all; return true; }
        catch (Exception error) when (Retryable(error) &&
            (all.Exception is null || all.Exception.Flatten().InnerExceptions.All(Retryable)))
        { return false; }

        static bool Retryable(Exception error) => error is System.IO.IOException or System.IO.InvalidDataException
            or OperationCanceledException or TimeoutException or UnauthorizedAccessException;
    }

    private async Task StopOptionalGpuAsync()
    {
        if (_intelUhdWorker is not { } optional) { return; }
        try { await optional.StopAsync(); }
        catch (System.IO.IOException) { _intelUhdFailed = true; }
        if (optional.CleanupPending) { throw new System.IO.IOException("IntelUhdCleanupUnconfirmed"); }
    }

    private bool _restartOnClose;
    private bool HasUnsavedRecordings => _viewModel.HasUnsavedSystemRecordings || _gamingLabPage?.HasUnsavedSessions == true;
    private bool ReadyForRefreshRestart => _experienceEnabled && !_closing && !_allowClose && !WaitingForMaintenanceClose &&
        !_maintenanceCloseQueued && !_maintenance.IsWorking && !_maintenance.EmbeddedWinUtilOpen &&
        !HasActiveBenchmark && !_viewModel.CanStopRecording && !HasUnsavedRecordings;

    internal void OfferRefreshRestart(WindowsRefreshViewModel model)
    {
        if (!model.CanOfferRestart) { return; }
        var generation = model.Generation;
        var title = WindowsRefreshViewModel.Text("Khởi động lại Windows", "Restart Windows");
        if (!ReadyForRefreshRestart)
        {
            MessageBox.Show(this, WindowsRefreshViewModel.Text(
                "Hãy lưu phiên ghi, đóng WinUtil và chờ các tác vụ kết thúc trước khi khởi động lại.",
                "Save recordings, close WinUtil and wait for active tasks to finish before restarting."), title);
            return;
        }
        if (MessageBox.Show(this, WindowsRefreshViewModel.Text(
                "Lưu công việc ở tất cả ứng dụng trước khi tiếp tục. Đóng Nexalyt và khởi động lại máy ngay?",
                "Save work in all apps first. Close Nexalyt and restart your PC now?"),
                title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes ||
            !ReadyForRefreshRestart || !model.CanOfferRestart || generation != model.Generation) { return; }
        _restartOnClose = true;
        _explicitExit = true;
        try { Close(); }
        finally { _restartOnClose = false; if (!_closing) { _explicitExit = false; } }
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        e.Cancel = true;
        if (_closing)
        {
            return;
        }

        if (WaitingForMaintenanceClose) { return; }
        // Single use. A cancelled/failed close cannot arm a later normal exit.
        var restart = _restartOnClose && ReadyForRefreshRestart;
        _restartOnClose = false;
        if (!ConfirmProductClose(out var stopTasks)) { return; }
        if (_maintenance.IsWorking || (!stopTasks && (HasActiveBenchmark || _viewModel.CanStopRecording)))
        {
            // Closing requests cancellation between steps, not permission for a new
            // system change. Do not open a blocking dialog for background metadata
            // or servicing; keep the pending-close status and Keep open action visible.
            await RequestMaintenanceCloseAsync(stopTasks);
            return;
        }
        _maintenanceCloseQueued = false;
        _closing = true;
        _closeLiveStopRequested = true;
        // Fence new Live admission synchronously, before any maintenance/optional
        // cleanup can yield. Keep the returned task owned until all drains finish.
        var stop = _viewModel.StopAsync();
        var trialCancel = _cancelDevelopmentTrial?.Invoke() ?? Task.CompletedTask;
        ResolvePendingLiveAdmission();
        SetValue(ActivityLabelProperty, "Đang đóng · hoàn tất bảo trì");
        var diagnosticsStop = _diagnosticsPage?.CloseAsync() ?? Task.CompletedTask;
        var maintenanceStop = _maintenance.StopForCloseAsync();
        var gamingStop = _gamingLabPage?.StopForCloseAsync() ?? Task.CompletedTask;
        DetachPowerEvents();
        _freshnessTimer.Stop();
        _acerStop?.Cancel();
        var cpuStop = Task.WhenAll(StopIntelCpuAsync(), StopDimmAsync(), StopPortableSensorsAsync());
        // Close/publication fence must precede guard cancellation; keep ownership while both drain.
        SetValue(ActivityLabelProperty, "Đang đóng · dừng bộ đo và hoàn tất phiên ghi");
        var acerStop = StopAcerSnapshotAsync();
        var drained = await DrainForCloseAsync(stop, trialCancel, maintenanceStop, cpuStop,
            gamingStop, diagnosticsStop, StopOptionalGpuAsync(), acerStop, _developmentTrialTask ?? Task.CompletedTask);
        if (!drained || _portableSensorExitUnconfirmed || _intelCpuExitUnconfirmed || _dimmExitUnconfirmed || !await acerStop)
        {
            SupportSession.Current?.Record("close-pending");
            SetValue(ActivityLabelProperty, AppPreferences.Current.Language == "en"
                ? "Shutdown unconfirmed · Close again to retry" : "Chưa xác nhận dừng hết tác vụ · Nhấn đóng để thử lại");
            _closing = false;
            return;
        }
        _diagnosticsPage?.Dispose();
        // Stop can complete synchronously: unwind the first Closing event before Close.
        await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
        if (restart && (_maintenance.IsWorking || HasActiveBenchmark || _viewModel.CanStopRecording ||
            HasUnsavedRecordings || !await WindowsRepair.RequestRestartAsync()))
        {
            MessageBox.Show(this, WindowsRefreshViewModel.Text(
                "Chưa xác nhận được yêu cầu khởi động lại. Nếu máy chưa khởi động lại, hãy dùng menu Start.",
                "Restart request unconfirmed. If Windows does not restart, use the Start menu."), "Nexalyt");
        }
        _allowClose = true;
        Close();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_experienceEnabled) { AppPreferences.Changed -= ApplyProductPreferences; _viewModel.PropertyChanged -= OnProductStateChanged; }
        SupportSession.Current?.Record("closed");
        _maintenance.PropertyChanged -= TrackMaintenanceOrigin;
        _maintenance.Dispose();
        if (_themeSubscribed) { SystemParameters.StaticPropertyChanged -= OnThemeParameterChanged; _themeSubscribed = false; }
        _viewModel.RecordDiagnostic(DiagnosticEvent.WindowClosed);
        _viewModel.ClearGuardFailure();
        DetachPowerEvents();
        _freshnessTimer.Stop();
        _freshnessTimer.Tick -= OnFreshnessTick;
        Loaded -= OnLoaded;
        _windowLifetime.Cancel();
        _windowLifetime.Dispose();
        _intelCpuStop?.Dispose();
        _dimmStop?.Dispose();
        StateChanged -= OnExperienceWindowStateChanged;
        Closing -= OnClosing;
        Closed -= OnClosed;
    }
}

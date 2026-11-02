using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _freshnessTimer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromSeconds(1),
    };
    private bool _loaded;
    private bool _closing;
    private bool _allowClose;
    private bool _powerSubscribed;
    private int _powerPosted;

    public MainWindow(MainViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
        Closing += OnClosing;
        Closed += OnClosed;
        _freshnessTimer.Tick += OnFreshnessTick;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded || _closing)
        {
            return;
        }

        _loaded = true;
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
        }
        _freshnessTimer.Start();
        if (_viewModel.CanStartMonitoring) { StartMonitoringButton.Focus(); }
        if (!_viewModel.RequiresPowerNotifications) { await RefreshIfReadyAsync(); }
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
            try { await _viewModel.StopForPowerTransitionAsync(); }
            catch (System.IO.IOException) { /* Keep cleanup-unconfirmed guidance visible. */ }
        }
    }

    private async void OnCancel(object sender, RoutedEventArgs e) => await _viewModel.CancelRefreshAsync();

    private async void OnStartMonitoring(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanStartMonitoring) { return; }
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

    private async void OnStopMonitoring(object sender, RoutedEventArgs e)
    {
        try { await _viewModel.StopMonitoringAsync(); }
        catch (System.IO.IOException) { /* Keep unconfirmed-cleanup guidance visible. */ }
    }

    // Explicit private Development Lab only; no native activation in tests/default startup.
    public async Task RunDevelopmentTrialAsync()
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var points = new List<object>(64);
        var observations = new List<object>(30);
        var failed = false;
        var measured = 0;
        var measuredMetrics = new HashSet<string>(StringComparer.Ordinal);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var stopWatchdog = TimeSpan.FromSeconds(115);
        double previousUiCpu = 0;
        double previousWorkerCpu = 0;
        double previousElapsed = 0;
        var highCpuIntervals = 0;
        var phase = "IdleBaseline";
        string? failureCode = null;
        bool? visibleBeforeStart = null;
        bool? enabledBeforeStart = null;
        string? stateBeforeStart = null;
        var monitoringStartRequested = false;
        async Task CaptureAsync()
        {
            var ui = await Task.Run(() =>
            {
                using var self = System.Diagnostics.Process.GetCurrentProcess();
                return new
                {
                    CpuMs = self.TotalProcessorTime.TotalMilliseconds,
                    WorkingSet = self.WorkingSet64,
                    PrivateBytes = self.PrivateMemorySize64,
                    Handles = self.HandleCount
                };
            });
            var worker = _viewModel.IsolatedCollector?.Resources;
            var elapsed = watch.Elapsed.TotalMilliseconds;
            var interval = elapsed - previousElapsed;
            var workerCpu = worker?.CpuTime.TotalMilliseconds ?? previousWorkerCpu;
            var percent = previousElapsed == 0 || interval <= 0 ? (double?)null :
                100 * (ui.CpuMs - previousUiCpu + workerCpu - previousWorkerCpu) / (interval * Environment.ProcessorCount);
            previousUiCpu = ui.CpuMs;
            previousWorkerCpu = workerCpu;
            previousElapsed = elapsed;
            highCpuIntervals = percent > 2 ? highCpuIntervals + 1 : 0;
            points.Add(new
            {
                ElapsedMs = watch.Elapsed.TotalMilliseconds,
                Ui = ui,
                WorkerCpuMs = worker?.CpuTime.TotalMilliseconds,
                WorkerWorkingSet = worker?.WorkingSetBytes,
                WorkerPrivateBytes = worker?.PrivateBytes,
                WorkerHandles = worker?.Handles,
                EffectiveCapacityCpuPercent = percent
            });
            if (highCpuIntervals >= 3 || points.Count >= 60)
            {
                failed = true;
                failureCode ??= highCpuIntervals >= 3 ? "CpuBudgetExceeded" : "ResourcePointBoundExceeded";
            }
            if (ui.PrivateBytes + (worker?.PrivateBytes ?? 0) > 350L * 1024 * 1024)
            {
                failed = true;
                failureCode ??= "PrivateMemoryBudgetExceeded";
                // Caller awaits Stop: no unobserved cleanup task or automatic retry.
            }
        }
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (_viewModel.State == DashboardState.Faulted) { failed = true; failureCode ??= "MonitoringFaulted"; }
            if (e.PropertyName != nameof(MainViewModel.MonitoringSamples) || _viewModel.MonitoringSamples <= observations.Count) { return; }
            var values = _viewModel.Cards.Select(card => card.Observation).Where(item => item is not null).ToArray();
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
        void WriteReport(bool passed)
        {
            var collector = _viewModel.IsolatedCollector;
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                DevelopmentLab = true,
                MvpFlowPassed = passed,
                FailurePhase = failed ? phase : null,
                FailureCode = failureCode,
                MonitoringStartRequested = monitoringStartRequested,
                WindowVisibleBeforeStart = visibleBeforeStart,
                StartEnabledBeforeAttempt = enabledBeforeStart,
                StateBeforeStart = stateBeforeStart,
                Samples = _viewModel.MonitoringSamples,
                HistoryFrames = _viewModel.HistoryFrameCount,
                BoundHistoryRows = HistoryGrid.Items.Count,
                MeasuredValues = measured,
                CleanupPending = collector?.CleanupPending,
                LastExitCode = collector?.LastExitCode,
                UiVisible = IsVisible,
                EffectiveLogicalProcessors = Environment.ProcessorCount,
                DgpuWake = "NotTested_NoPassiveEvidence",
                Observations = observations,
                Resources = points
            }));
            Console.Out.Flush();
        }
        _viewModel.PropertyChanged += Changed;
        try
        {
            await CaptureAsync();
            await Task.Delay(TimeSpan.FromSeconds(10)); // Visible idle baseline; zero hardware reads.
            await CaptureAsync();
            phase = "StartReadiness";
            visibleBeforeStart = IsVisible;
            enabledBeforeStart = StartMonitoringButton.IsEnabled;
            stateBeforeStart = _viewModel.State.ToString();
            if (!IsVisible || !StartMonitoringButton.IsEnabled || failed)
            {
                failureCode ??= !IsVisible ? "WindowNotVisible" : !StartMonitoringButton.IsEnabled ? "StartUnavailable" : "ReadinessFailed";
                throw new InvalidOperationException("LabWindowNotReady");
            }
            phase = "Monitoring";
            monitoringStartRequested = true;
            StartMonitoringButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            var completion = _viewModel.MonitoringCompletion;
            while (!completion.IsCompleted)
            {
                await Task.WhenAny(completion, Task.Delay(TimeSpan.FromSeconds(2)));
                await CaptureAsync();
                if (failed || watch.Elapsed >= stopWatchdog)
                {
                    failed = true;
                    failureCode ??= "TrialDeadlineExceeded";
                    await _viewModel.StopMonitoringAsync();
                }
            }
            await completion;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var history = _viewModel.HistoryFrameCount;
            var rows = HistoryGrid.Items.Count;
            var collector = _viewModel.IsolatedCollector!;
            var passed = !failed && _viewModel.MonitoringSamples == 30 && history == 30 && rows == 30 &&
                measuredMetrics.Contains("cpu.utilization") && measuredMetrics.Contains("memory.physical.used.percent") &&
                _viewModel.State == DashboardState.Stopped && !collector.CleanupPending && collector.LastExitCode == 0;
            WriteReport(passed);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            failed = true;
            failureCode ??= "TrialOperationFailed";
            try { await _viewModel.StopMonitoringAsync(); } catch (System.IO.IOException) { /* Do not abandon an unconfirmed worker. */ }
            WriteReport(false); // Preserve partial bounded evidence; never replace missing resource/exit data with zero.
        }
        finally { _viewModel.PropertyChanged -= Changed; }
        if (_viewModel.IsolatedCollector is { CleanupPending: false }) { Close(); }
    }

    private void OnClearHistory(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CanClearHistory) { _viewModel.ClearHistory(); }
    }

    private void OnFreshnessTick(object? sender, EventArgs e)
    {
        _viewModel.IsMinimized = WindowState == WindowState.Minimized;
        if (!_viewModel.IsMinimized) { _viewModel.ExpireReadings(); }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode is not (PowerModes.Suspend or PowerModes.Resume)) { return; }
        // This event can arrive off Dispatcher: fence the transport before queueing UI completion.
        _ = _viewModel.RetireForPowerTransition();
        if (Interlocked.Exchange(ref _powerPosted, 1) != 0) { return; }
        _ = Dispatcher.InvokeAsync(async () =>
        {
            _freshnessTimer.Stop();
            try { await _viewModel.StopForPowerTransitionAsync(); }
            catch (System.IO.IOException) { /* StopAsync leaves explicit cleanup-unconfirmed state. */ }
        });
    }

    private void DetachPowerEvents()
    {
        if (!_powerSubscribed) { return; }
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _powerSubscribed = false;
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

        _closing = true;
        DetachPowerEvents();
        _freshnessTimer.Stop();
        // Keep UI responsive while draining; no synchronous wait or abandoned read.
        try { await _viewModel.StopAsync(); }
        catch (System.IO.IOException)
        {
            // A failed owned-collector cleanup stays visible; do not claim shutdown or abandon its worker.
            _closing = false;
            return;
        }
        // Stop can complete synchronously: unwind the first Closing event before Close.
        await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
        _allowClose = true;
        Close();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        DetachPowerEvents();
        _freshnessTimer.Stop();
        _freshnessTimer.Tick -= OnFreshnessTick;
        Loaded -= OnLoaded;
        Closing -= OnClosing;
        Closed -= OnClosed;
    }
}

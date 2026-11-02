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
            try { SystemEvents.PowerModeChanged += OnPowerModeChanged; _powerSubscribed = true; }
            catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.ExternalException or System.Security.SecurityException)
            {
                try { await _viewModel.StopForPowerTransitionAsync(); }
                catch (System.IO.IOException) { /* Keep cleanup-unconfirmed guidance visible. */ }
                return; // No first read without power lifecycle protection.
            }
        }
        _freshnessTimer.Start();
        await RefreshIfReadyAsync();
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

    private void OnClearHistory(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CanClearHistory) { _viewModel.ClearHistory(); }
    }

    private void OnFreshnessTick(object? sender, EventArgs e) => _viewModel.ExpireReadings();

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

using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;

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
        _freshnessTimer.Start();
        await _viewModel.LoadAsync(CancellationToken.None);
    }

    private async void OnRefresh(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CanRefresh)
        {
            await _viewModel.LoadAsync(CancellationToken.None);
        }
    }

    private async void OnCancel(object sender, RoutedEventArgs e) => await _viewModel.CancelRefreshAsync();

    private void OnClearHistory(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CanClearHistory) { _viewModel.ClearHistory(); }
    }

    private void OnFreshnessTick(object? sender, EventArgs e) => _viewModel.ExpireReadings();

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
        _freshnessTimer.Stop();
        _freshnessTimer.Tick -= OnFreshnessTick;
        Loaded -= OnLoaded;
        Closing -= OnClosing;
        Closed -= OnClosed;
    }
}

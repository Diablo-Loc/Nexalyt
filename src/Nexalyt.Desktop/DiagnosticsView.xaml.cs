using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
namespace Nexalyt.Desktop;
public partial class DiagnosticsView : UserControl, IDisposable
{
    private readonly DiagnosticsViewModel _model;
    private readonly LatencyView _latency;
    private bool _disposed;
    private double _lastIndicatorAngle = -80;
    private Task? _eventRead;
    private Task? _workspaceWork;
    private DiagnosticsWorkspaceWindow? _workspace;
    private HardwareDiagnosticsWindow? _hardware;
    private readonly MainViewModel _sources;
    // Presentation expiry only: no log, sensor, process or network acquisition.
    private readonly System.Windows.Threading.DispatcherTimer _presentationTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    internal bool HasSystemResults => _model.HasResults;
    internal DiagnosticsViewModel Model => _model;
    internal void AnalyzeExistingData() { if (_model.CanRead) { _model.AnalyzeSystem(); } }
    internal bool LatencyWorking => _latency.IsWorking || _workspaceWork is { IsCompleted: false };
    internal event Action? WorkingChanged;
    internal void CancelLatency() { _latency.Cancel(); _model.CancelRead(); _hardware?.RequestStop(); }
    internal async Task CloseAsync() { _model.CancelRead(); await _latency.CloseAsync(); if (_eventRead is { } read) { await read; } if (_workspaceWork is { } work) { await work; } _workspace?.Close(); _hardware?.Close(); }
    internal void ConfigureLatency(Func<Task> prepare) => _latency.Prepare = async () =>
    { if (_model.IsReading) { throw new System.IO.IOException("LatencyBusy"); } await prepare(); };
    internal DiagnosticEventBatch? MaintenanceEvents => _model.MaintenanceEvents;
    internal DiagnosticsView(MainViewModel sources, Func<(GamingSessionView? Session, GamingStreamView? Stream)> currentGame,
        Func<(GamingSessionView? Session, GamingStreamView? Stream)>? wholeGame = null)
    {
        _sources = sources; InitializeComponent(); _latency = new(); LatencyHost.Content = _latency;
        _model = new(sources, currentGame, wholeGame); DataContext = _model; _latency.DataContext = _model;
        _latency.WorkingChanged += LatencyWorkingChanged; _latency.ReportReady += _model.AcceptLatencyReport; _latency.ToolRequested += OpenTool;
        _model.PropertyChanged += ModelChanged; IsVisibleChanged += VisibilityChanged; Unloaded += PageUnloaded;
        _presentationTimer.Tick += PresentationTick;
        RefreshAssistant(); // No scan, source acquisition, read or measurement here.
    }
    public void Dispose()
    {
        if (_disposed) { return; } _disposed = true; _presentationTimer.Stop(); _presentationTimer.Tick -= PresentationTick; StopMotion();
        _latency.WorkingChanged -= LatencyWorkingChanged; _latency.ReportReady -= _model.AcceptLatencyReport; _latency.ToolRequested -= OpenTool;
        _latency.Dispose(); _model.PropertyChanged -= ModelChanged; IsVisibleChanged -= VisibilityChanged; Unloaded -= PageUnloaded;
        Assistant.Dispose(); _model.Dispose(); GC.SuppressFinalize(this);
    }
    private void LatencyWorkingChanged()
    { _model.SetLatencyBusy(_latency.IsWorking); UpdateMotion(); WorkingChanged?.Invoke(); }
    private void ModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(DiagnosticsViewModel.IsReading) or nameof(DiagnosticsViewModel.IndicatorAngle))
        { UpdateMotion(); _latency.IsEnabled = !_model.IsReading; }
        if (args.PropertyName is nameof(DiagnosticsViewModel.SystemSelection) or nameof(DiagnosticsViewModel.SystemStatus) or nameof(DiagnosticsViewModel.IsReading) or nameof(DiagnosticsViewModel.LatencyConclusion) or nameof(DiagnosticsViewModel.SelectedInterval) or nameof(DiagnosticsViewModel.LatencyResultCaption)) { RefreshAssistant(); }
    }
    private void PresentationTick(object? sender, EventArgs args)
    { if (!_disposed && IsVisible && WindowsIssuesTab.IsSelected) { _model.RefreshPresentation(DateTimeOffset.UtcNow); RefreshAssistant(); } }
    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
    { if (_disposed) { return; } if (IsVisible) { _model.RefreshPresentation(DateTimeOffset.UtcNow); _presentationTimer.Start(); } else { _presentationTimer.Stop(); } UpdateMotion(); }
    private void PageUnloaded(object sender, RoutedEventArgs args) { _presentationTimer.Stop(); StopMotion(); }
    private void StopMotion()
    {
        SweepRotation.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
        IndicatorRotation.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
        GaugeSweep.Visibility = Visibility.Collapsed; ReadProgress.IsIndeterminate = false;
    }
    private void UpdateMotion()
    {
        var reading = _model.IsReading;
        PrimaryActions.Visibility = reading ? Visibility.Collapsed : Visibility.Visible;
        ReadingActions.Visibility = reading ? Visibility.Visible : Visibility.Collapsed;
        var animate = IsVisible && SystemParameters.ClientAreaAnimation && !_disposed;
        ReadProgress.IsIndeterminate = reading && animate;
        SweepRotation.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
        GaugeSweep.Visibility = reading ? Visibility.Visible : Visibility.Collapsed;
        if (reading && animate)
        {
            SweepRotation.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,
                new DoubleAnimation(-70, 70, TimeSpan.FromSeconds(1.5)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        }
        else if (animate && _model.HasResults && Math.Abs(_lastIndicatorAngle - _model.IndicatorAngle) > .1)
        {
            IndicatorRotation.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,
                new DoubleAnimation(_lastIndicatorAngle, _model.IndicatorAngle, TimeSpan.FromMilliseconds(220))
                { FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        else if (!animate || reading) { IndicatorRotation.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null); }
        _lastIndicatorAngle = _model.IndicatorAngle;
    }
    private void RefreshAssistant() { if (_model is not null && Assistant is not null) { Assistant.SetContext(LatencyTab.IsSelected ? _model.LatencyChatContext() : _model.ChatContext(true)); } }
    private void DiagnosticsTabChanged(object sender, SelectionChangedEventArgs args)
    { if (Assistant is not null && LatencyTab is not null && ReferenceEquals(args.Source, DiagnosticsTabs)) { Assistant.Visibility = Visibility.Visible; RefreshAssistant(); } }
    private void OpenHardwareDiagnostics(object sender, RoutedEventArgs args)
    {
        if (!_model.CanRead || LatencyWorking) { return; }
        _hardware = new HardwareDiagnosticsWindow(_sources, _model, operation => RunWorkspaceAsync(async () => { _model.SetHardwareBusy(true); try { await operation(); } finally { _model.SetHardwareBusy(false); } })) { Owner = Window.GetWindow(this) };
        try { _hardware.ShowDialog(); } finally { _hardware.Dispose(); _hardware = null; RefreshAssistant(); }
    }
    private void OpenWorkspace(object sender, RoutedEventArgs args)
    {
        if (!_model.CanRead) { return; }
        _workspace ??= new DiagnosticsWorkspaceWindow(_model, RunWorkspaceAsync) { Owner = Window.GetWindow(this) };
        _workspace.Closed += (_, _) => { _workspace = null; if (_model.Snapshot().Latency is { } report) { _latency.Present(report); } RefreshAssistant(); };
        _workspace.ShowDialog();
    }
    private async Task RunWorkspaceAsync(Func<Task> operation)
    {
        if (LatencyWorking) { return; }
        async Task Execute() { await Task.Yield(); await operation(); }
        _workspaceWork = Execute(); WorkingChanged?.Invoke();
        try { await _workspaceWork; } finally { WorkingChanged?.Invoke(); RefreshAssistant(); }
    }
    private void OpenTool(int tool)
    {
        if (!_model.CanRead || Window.GetWindow(this) is not MainWindow main) { return; }
        switch (tool) { case 0: main.OpenHardwareMonitor(); break; case 1: main.OpenExpertTool(0); break; case 2: main.OpenSystemOverview(); break; case 3: main.OpenMaintenanceSection(3); break; case 4: main.OpenExpertTool(2); break; case 5: main.OpenExpertTool(1); break; }
    }
    private void OpenFindingTool(object sender, RoutedEventArgs args)
    { if (sender is FrameworkElement { DataContext: DiagnosticFinding finding }) { _model.SystemSelection = finding; OpenTool(DiagnosticsViewModel.ToolFor(finding.Rule)); } }
    private async void PrimaryAction(object sender, RoutedEventArgs args)
    {
        if (!_model.CanRead) { return; }
        var requestedRepair = _model.ShowRepairAction;
        _model.RefreshPresentation(DateTimeOffset.UtcNow);
        if (requestedRepair && _model.ShowRepairAction)
        { if (Window.GetWindow(this) is MainWindow main) { _model.OpenWindowsRefresh(main.OpenMaintenanceSection); } return; }
        WindowsIssuesTab.IsSelected = true; _eventRead = _model.ReadEventsAsync(); await _eventRead;
    }
    private void ClearFilters(object sender, RoutedEventArgs args) => _model.ClearFilters();
    private void PrepareRecheck(object sender, RoutedEventArgs args) => _model.PrepareRecheck();
    private void StopRead(object sender, RoutedEventArgs args) => _model.CancelRead();
    private async void MeasureLatency(object sender, RoutedEventArgs args)
    { if (!_model.CanMeasure) { return; } LatencyTab.IsSelected = true; await _latency.MeasureAsync(); }
    private void ShowOptions(object sender, RoutedEventArgs args) { ScanOptions.DataContext = _model; ScanOptions.IsOpen = true; }
    private void PageSizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (OverviewGrid is null || Readouts is null) { return; }
        var narrow = ActualWidth < 760;
        OverviewGrid.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(1.15, GridUnitType.Star);
        Grid.SetColumn(Readouts, narrow ? 0 : 1); Grid.SetRow(Readouts, narrow ? 1 : 0);
        Readouts.Margin = narrow ? new Thickness(22, 0, 22, 22) : new Thickness(6, 20, 24, 20);
    }
}

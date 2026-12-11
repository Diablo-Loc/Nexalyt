using System.Windows;
using System.Windows.Controls;
namespace Nexalyt.Desktop;
public partial class DiagnosticsView : UserControl, IDisposable
{
    private readonly DiagnosticsViewModel _model;
    private readonly LatencyView _latency;
    internal bool HasSystemResults => _model.SystemFindings.Count > 0;
    internal void AnalyzeExistingData() { if (_model.CanRead) { _model.AnalyzeSystem(); } }
    internal bool LatencyWorking => _latency.IsWorking;
    internal event Action? WorkingChanged;
    internal void CancelLatency() => _latency.Cancel();
    internal Task CloseAsync() => _latency.CloseAsync();
    internal void ConfigureLatency(Func<Task> prepare) => _latency.Prepare = prepare;
    internal DiagnosticEventBatch? MaintenanceEvents => _model.MaintenanceEvents;
    internal DiagnosticsView(MainViewModel sources, Func<(GamingSessionView? Session, GamingStreamView? Stream)> currentGame,
        Func<(GamingSessionView? Session, GamingStreamView? Stream)>? wholeGame = null)
    {
        InitializeComponent(); _latency = new(); LatencyHost.Content = _latency; _latency.WorkingChanged += () => WorkingChanged?.Invoke(); _model = new(sources, currentGame, wholeGame); DataContext = _model;
        _latency.ReportReady += _model.AcceptLatencyReport;
        _model.PropertyChanged += ModelChanged; RefreshAssistant();
    }
    public void Dispose() { _latency.Dispose(); _model.PropertyChanged -= ModelChanged; Assistant.Dispose(); _model.Dispose(); GC.SuppressFinalize(this); }
    private void ModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(DiagnosticsViewModel.SystemFindings))
        { WindowsWorkspace.Visibility = HasSystemResults ? Visibility.Visible : Visibility.Collapsed; WindowsWelcome.Visibility = HasSystemResults ? Visibility.Collapsed : Visibility.Visible; }
        if (args.PropertyName is nameof(DiagnosticsViewModel.SystemSelection) or nameof(DiagnosticsViewModel.SystemStatus)) { RefreshAssistant(); }
    }
    private void RefreshAssistant() { if (_model is not null && Assistant is not null) { Assistant.SetContext(_model.ChatContext(true)); } }
    private void DiagnosticsTabChanged(object sender, SelectionChangedEventArgs args) { if (Assistant is not null && LatencyTab is not null && ReferenceEquals(args.Source, DiagnosticsTabs)) { Assistant.Visibility = LatencyTab.IsSelected ? Visibility.Collapsed : Visibility.Visible; RefreshAssistant(); } }
    private void OpenRecommendedTool(object sender, RoutedEventArgs args)
    {
        if (!_model.CanOpenTool || Window.GetWindow(this) is not MainWindow main) { return; }
        switch (DiagnosticsViewModel.ToolFor(_model.SystemSelection?.Rule))
        { case 0: main.OpenHardwareMonitor(); break; case 1: main.OpenExpertTool(0); break; case 2: main.OpenSystemOverview(); break; case 3: main.OpenMaintenanceSection(3); break; case 4: main.OpenExpertTool(2); break; case 5: main.OpenExpertTool(1); break; }
    }
    private void AnalyzeSystem(object sender, RoutedEventArgs args) => AnalyzeExistingData();
    private async void ReadEvents(object sender, RoutedEventArgs args) { WindowsIssuesTab.IsSelected = true; await _model.ReadEventsAsync(); }
    private void PageSizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (ResultsGrid is null || SummaryGrid is null) { return; }
        var narrow = ActualWidth < 850;
        ResultsGrid.ColumnDefinitions[0].Width = narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(350);
        ResultsGrid.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(12);
        ResultsGrid.ColumnDefinitions[2].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        ResultsGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
        ResultsGrid.RowDefinitions[1].Height = narrow ? new GridLength(1.3, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(DetailPanel, narrow ? 0 : 2); Grid.SetRow(DetailPanel, narrow ? 1 : 0);
        DetailPanel.Margin = narrow ? new Thickness(0, 8, 0, 0) : new Thickness(0);
        var compact = ActualWidth < 650;
        SummaryGrid.ColumnDefinitions[1].Width = compact ? new GridLength(0) : new GridLength(250);
        Grid.SetColumn(SourceSummary, compact ? 0 : 1); Grid.SetRow(SourceSummary, compact ? 1 : 0);
        SourceSummary.Margin = compact ? new Thickness(0, 8, 0, 0) : new Thickness(14, 0, 0, 0);
        PageSubtitle.Visibility = ActualHeight < 550 ? Visibility.Collapsed : Visibility.Visible;
        AssessmentNote.Visibility = ActualHeight < 550 ? Visibility.Collapsed : Visibility.Visible;
    }
}

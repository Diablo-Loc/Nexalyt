using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

public partial class DiagnosticsView : UserControl, IDisposable
{
    private readonly DiagnosticsViewModel _model;
    internal DiagnosticEventBatch? MaintenanceEvents => _model.MaintenanceEvents;
    internal DiagnosticsView(MainViewModel sources, Func<(GamingSessionView? Session, GamingStreamView? Stream)> currentGame,
        Func<(GamingSessionView? Session, GamingStreamView? Stream)>? wholeGame = null)
    {
        InitializeComponent(); _model = new(sources, currentGame, wholeGame); DataContext = _model; _model.PropertyChanged += ModelChanged; _model.AnalyzeSystem(); RefreshAssistant();
    }
    public void Dispose() { _model.PropertyChanged -= ModelChanged; Assistant.Dispose(); _model.Dispose(); GC.SuppressFinalize(this); }
    private void ModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    { if (args.PropertyName is nameof(DiagnosticsViewModel.SystemSelection) or nameof(DiagnosticsViewModel.GameSelection) or nameof(DiagnosticsViewModel.SystemStatus) or nameof(DiagnosticsViewModel.GameStatus)) { RefreshAssistant(); } }
    private void RefreshAssistant()
    { if (_model is not null && Assistant is not null) { Assistant.SetContext(_model.ChatContext(DiagnosticsTabs.SelectedIndex == 0)); } }
    private void DiagnosticsTabChanged(object sender, SelectionChangedEventArgs args)
    { if (ReferenceEquals(args.Source, DiagnosticsTabs)) { RefreshAssistant(); } }
    private void OpenRecommendedTool(object sender, RoutedEventArgs args)
    {
        if (Window.GetWindow(this) is not MainWindow main) { return; }
        switch (DiagnosticsViewModel.ToolFor(_model.SystemSelection?.Rule))
        { case 0: main.OpenHardwareMonitor(); break; case 1: main.OpenExpertTool(0); break; case 2: main.OpenSystemOverview(); break; }
    }
    private void AnalyzeSystem(object sender, RoutedEventArgs args) => _model.AnalyzeSystem();
    private async void ReadEvents(object sender, RoutedEventArgs args) => await _model.ReadEventsAsync();
    private void UseGaming(object sender, RoutedEventArgs args) => _model.UseCurrentGame();
    private void OpenGamingAnalysis(object sender, RoutedEventArgs args)
    { if (Window.GetWindow(this) is MainWindow window) { _model.OpenGaming(window.OpenDiagnosticBenchmark); } }
    private async void OpenArchive(object sender, RoutedEventArgs args)
    {
        var dialog = new OpenFileDialog { Title = "Mở phiên để điều tra hiệu năng game", Filter = "Phiên Nexalyt (*.nxbench)|*.nxbench", CheckFileExists = true, Multiselect = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) { await _model.ImportGameAsync(dialog.FileName); }
    }
}

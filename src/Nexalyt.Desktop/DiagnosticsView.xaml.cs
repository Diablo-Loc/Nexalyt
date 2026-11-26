using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

public partial class DiagnosticsView : UserControl, IDisposable
{
    private readonly DiagnosticsViewModel _model;
    internal DiagnosticsView(MainViewModel sources, Func<(GamingSessionView? Session, GamingStreamView? Stream)> currentGame)
    {
        InitializeComponent(); _model = new(sources, currentGame); DataContext = _model; _model.AnalyzeSystem();
    }
    public void Dispose() { _model.Dispose(); GC.SuppressFinalize(this); }
    private void AnalyzeSystem(object sender, RoutedEventArgs args) => _model.AnalyzeSystem();
    private async void ReadEvents(object sender, RoutedEventArgs args) => await _model.ReadEventsAsync();
    private void UseGaming(object sender, RoutedEventArgs args) => _model.UseCurrentGame();
    private async void OpenArchive(object sender, RoutedEventArgs args)
    {
        var dialog = new OpenFileDialog { Title = "Mở phiên để điều tra hiệu năng game", Filter = "Phiên Nexalyt (*.nxbench)|*.nxbench", CheckFileExists = true, Multiselect = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) { await _model.ImportGameAsync(dialog.FileName); }
    }
}

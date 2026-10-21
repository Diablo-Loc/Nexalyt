using System.Windows;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var provider = new InactiveMeasurementProvider(TimeProvider.System);
        var window = new MainWindow(new MainViewModel(provider, TimeProvider.System));
        MainWindow = window;
        window.Show();
    }
}

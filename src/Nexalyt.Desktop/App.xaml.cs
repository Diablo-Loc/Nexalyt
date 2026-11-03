using System.Windows;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

public partial class App : Application
{
    private DevelopmentLab? _lab;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Nexalyt.Contracts.IObservationProvider provider = new InactiveMeasurementProvider(TimeProvider.System);
        if (e.Args.Length != 0)
        {
            try
            {
                if (e.Args.Length != 2 || e.Args[0] != "--cpu-ram-lab") { throw new System.IO.InvalidDataException("LabArgumentsInvalid"); }
                _lab = await Task.Run(() => DevelopmentLab.Open(e.Args[1]));
                provider = new IsolatedObservationProvider(_lab.Deployment, WindowsObservationProvider.ProviderId,
                    WindowsObservationProvider.CpuMemoryCapabilities, TimeSpan.FromSeconds(2));
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                _lab?.Dispose();
                Console.WriteLine("{\"LabReady\":false,\"Reason\":\"TechnicalPreflightFailed\",\"NativeStarted\":false}");
                Shutdown(2);
                return;
            }
        }
        var lab = _lab;
        var window = new MainWindow(new MainViewModel(provider, TimeProvider.System, enableMonitoring: lab is not null,
            extendedSessions: lab?.ExtendedSessions == true, newSession: lab?.ExtendedSessions == true
                ? () => new IsolatedObservationProvider(lab.Deployment, WindowsObservationProvider.ProviderId,
                    WindowsObservationProvider.CpuMemoryCapabilities, TimeSpan.FromSeconds(2)) : null),
            developmentLab: _lab is not null);
        MainWindow = window;
        window.Show();
        if (_lab is not null) { Console.WriteLine("{\"LabReady\":true,\"NativeStarted\":false}"); Console.Out.Flush(); }
        if (_lab is { AutomatedTrial: true }) { await window.RunDevelopmentTrialAsync(); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _lab?.Dispose();
        base.OnExit(e);
    }
}

using System.IO;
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
        var product = DevelopmentLab.IsProductBuild;
        var useNvidiaSensors = product && e.Args is ["--nvidia-sensors"];
        var useCpuClockProbe = product && e.Args is ["--cpu-clock-probe"];
        var privatePreview = e.Args.Length == 0 || useNvidiaSensors || useCpuClockProbe;
        (string Code, string Guidance)? startupFailure = null;
        try
        {
            if (!privatePreview && (DevelopmentLab.IsProductBuild || e.Args.Length != 2 || e.Args[0] != "--cpu-ram-lab")) { throw new InvalidDataException("LabArgumentsInvalid"); }
            var manifest = privatePreview ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "preview.json")) : e.Args[1];
            _lab = await Task.Run(() => privatePreview && DevelopmentLab.IsProductBuild
                ? DevelopmentLab.OpenProduct(useNvidiaSensors, useCpuClockProbe)
                : DevelopmentLab.Open(manifest, privatePreview));
            provider = new IsolatedObservationProvider(_lab.Deployment, WindowsObservationProvider.ProviderId,
                _lab.Profile.Capabilities, TimeSpan.FromSeconds(2), enableGpuInventory: _lab.Profile.IncludesDisplayInventory, profile: _lab.Profile,
                enablePerformanceCounters: _lab.Profile.IncludesPerformanceCounters, enableStorageHealth: _lab.Profile.IncludesStorageHealth,
                startupTimeout: _lab.IsPrivatePreview ? TimeSpan.FromSeconds(10) : null);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            _lab?.Dispose();
            _lab = null;
            if (!privatePreview)
            {
                Console.WriteLine("{\"LabReady\":false,\"Reason\":\"TechnicalPreflightFailed\",\"NativeStarted\":false}");
                Shutdown(2);
                return;
            }
            // Ordinary launch stays explicit N/A if deployment is untrusted. Never fall back to in-process native calls.
            startupFailure = DevelopmentLab.DescribeStartupFailure(error);
        }
        SystemOverview overview;
        try
        {
            overview = await Task.Run(SystemOverview.Capture).WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException)
        {
            overview = SystemOverview.CaptureRuntime();
        }
        var lab = _lab;
        var model = new MainViewModel(provider, TimeProvider.System, enableMonitoring: lab is not null,
            extendedSessions: lab?.ExtendedSessions == true, newSession: lab is { ExtendedSessions: true, IsPrivatePreview: false }
                ? () => new IsolatedObservationProvider(lab.Deployment, WindowsObservationProvider.ProviderId,
                    WindowsObservationProvider.CpuMemoryCapabilities, TimeSpan.FromSeconds(2)) : null,
            privatePreview: privatePreview, systemOverview: overview, previewProfile: lab?.Profile,
            recordingStore: lab is { RecordingRoot: { } recordingRoot } ? new RecordingStore(lab.Deployment, recordingRoot) : null);
        if (startupFailure is { } failure) { model.SetPreviewStartupFailure(failure); }
        var window = new MainWindow(model, developmentLab: lab is not null);
        MainWindow = window;
        window.Show();
        if (lab is { IsPrivatePreview: false }) { Console.WriteLine("{\"LabReady\":true,\"NativeStarted\":false}"); Console.Out.Flush(); }
        if (lab is { AutomatedTrial: true }) { await window.RunDevelopmentTrialAsync(); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _lab?.Dispose();
        base.OnExit(e);
    }
}

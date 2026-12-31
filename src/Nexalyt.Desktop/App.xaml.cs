using System.IO;
using System.Windows;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

public partial class App : Application
{
    private DevelopmentLab? _lab;
    // One interactive window per user/session. Helpers and health probes must run independently.
    internal static EventWaitHandle? ClaimDesktop(string name)
    {
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var created);
        if (created) { return signal; }
        using (signal) { signal.Set(); }
        return null;
    }

    private bool OwnDesktop()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        var signal = ClaimDesktop(@"Local\Nexalyt.Show." + identity.User?.Value);
        if (signal is null) { return false; }
        var registration = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (MainWindow is not { IsLoaded: true, IsVisible: true } current) { return; }
                if (current.WindowState == WindowState.Minimized) { current.WindowState = WindowState.Normal; }
                current.Activate();
            });
        }, null, Timeout.Infinite, false);
        Exit += (_, _) => { registration.Unregister(null); signal.Dispose(); };
        return true;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length == 0 && DevelopmentLab.IsProductBuild)
        {
            try
            {
                if (Mutex.TryOpenExisting(@"Global\Nexalyt.Update.Apply", out var updating))
                { updating.Dispose(); Shutdown(0); return; }
            }
            catch (UnauthorizedAccessException) { Shutdown(0); return; }
        }
        // Setup/uninstall detect a live UI or authenticated servicing helper; never force-close it.
        var installLease = new Mutex(false, @"Global\Nexalyt.Install.Active", out var firstInstance);
        Exit += (_, _) => installLease.Dispose();
        // Published builds must not expose developer qualification commands. Real
        // product helpers below retain their authenticated, consented workflows.
        if (RejectDeveloperTrial(e.Args, DevelopmentLab.IsProductBuild, ReleaseDistribution.CurrentVersion))
        { Shutdown(2); return; }
        if (e.Args.Length > 0 && e.Args[0] == "--hardware-diagnostic-worker")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { Shutdown(await HardwareTestSession.WorkerAsync(e.Args)); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args.Length > 0 && e.Args[0] == "--startup-machine-helper")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { Shutdown(await StartupMachineHelper.HelperAsync(e.Args)); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args.Length > 0 && e.Args[0] == "--administration-session")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { Shutdown(await AdministrationSession.HelperAsync(e.Args)); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--install-sensor-component"] && DevelopmentLab.IsProductBuild)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { Shutdown(await SensorPrerequisite.InstallAsync()); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--real-gpu-hklm-effect-trial", var effectId, var effectProbe])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await RealGpuHklmEffectTrial.RunAsync(effectId, effectProbe); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException) { MessageBox.Show("Lượt thử dừng: " + error.GetType().Name + ": " + error.Message, "Nexalyt · hiệu lực thực tế"); Shutdown(7); }
            return;
        }
        if (e.Args is ["--owned-machine-gpu-trial", var ownedTrialId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await OwnedMachineGpuTrial.RunAsync(ownedTrialId); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException) { MessageBox.Show("Lượt thử dừng: " + error.GetType().Name + ": " + error.Message, "Nexalyt · mục tự tạo"); Shutdown(7); }
            return;
        }
        if (e.Args is ["--performance-tuning-trial", var tuningTrialId, var tuningPlanId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await PerformanceTuningTrial.RunAsync(tuningTrialId, tuningPlanId); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException) { MessageBox.Show("Lượt thử đã dừng; không tự đổi quyền hoặc chạy lại. " + error.GetType().Name, "Nexalyt · kiểm chứng 05D"); Shutdown(7); }
            return;
        }
        if (e.Args.Length > 0 && e.Args[0] == "--machine-tweak-helper")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { Shutdown(await MachineTweakHelper.HelperAsync(e.Args)); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--owned-refresh-trial"])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var code = 7;
            try { code = await WindowsRefresh.CheckInstalledHandoffAsync(); }
            catch (Exception error) when (error is not OutOfMemoryException)
            { if (Console.IsOutputRedirected) { Console.WriteLine(error.GetType().Name + " " + error.HResult); } }
            finally { AdministrationSession.Close(); }
            Shutdown(code);
            return;
        }
        if (e.Args.Length > 0 && e.Args[0] == "--windows-repair-helper")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { Shutdown(await WindowsRepair.HelperAsync(e.Args)); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args.Length > 0 && e.Args[0] == "--registry-maintenance-helper")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { Shutdown(await RegistryMaintenanceHelper.HelperAsync(e.Args)); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--registry-maintenance-trial"])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await RegistryMaintenanceHelper.RunTrialAsync(); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args.Length > 0 && e.Args[0] == "--service-maintenance-helper")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { Shutdown(await ServiceMaintenanceHelper.HelperAsync(e.Args)); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--service-maintenance-trial", var serviceTrialId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await ServiceMaintenanceHelper.TrialAsync(serviceTrialId); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args.Length > 0 && e.Args[0] == "--uninstall-file-helper")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { Shutdown(await UninstallFileHelper.HelperAsync(e.Args)); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--owned-uninstall-fixture-admin", var ownedUninstallFixtureId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { AdvancedFilesTrial.SetupUninstallProtectedFixture(ownedUninstallFixtureId); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--owned-deep-recovery-trial", var ownedDeepRecoveryId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { Shutdown(await AdvancedFilesTrial.RunDeepRecoveryAsync(ownedDeepRecoveryId) ? 0 : 7); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--owned-uninstall-folders-trial", var ownedUninstallFoldersId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await AdvancedFilesTrial.RunUninstallFoldersAsync(ownedUninstallFoldersId); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--storage-read-c-trial", var readCId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await AdvancedFilesTrial.ReadCAsync(readCId); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--storage-browser-trial", var storageBrowserId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await AdvancedFilesTrial.RunBrowserAsync(storageBrowserId); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--advanced-files-trial", var advancedFilesTrialId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await AdministrationSession.ConnectAsync(); if (!AdministrationSession.Ready) { throw new IOException("OwnedTrialAdministrationUnavailable"); } await AdvancedFilesTrial.RunAsync(advancedFilesTrialId); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (e.Args is ["--advanced-service-trial", var advancedServiceTrialId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
                if (!Guid.TryParseExact(advancedServiceTrialId, "N", out _)) { throw new IOException("OwnedTrialIdRequired"); }
                await AdministrationSession.ConnectAsync();
                if (!AdministrationSession.Ready) { throw new IOException("OwnedTrialAdministrationUnavailable"); }
                await ServiceMaintenanceHelper.AdvancedTrialAsync(advancedServiceTrialId); Shutdown(0);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                using var output = new FileStream(Path.Combine(Path.GetTempPath(), "Nexalyt-AdvancedLaunchTrial-" + Guid.NewGuid().ToString("N") + ".json"), FileMode.CreateNew, FileAccess.Write);
                System.Text.Json.JsonSerializer.Serialize(output, new { State = "Unverified", Error = error.ToString(), AdministrationSession.Status, AdministrationSession.LastFailure });
                Shutdown(7);
            }
            finally { AdministrationSession.Close(); }
            return;
        }
        if (e.Args is ["--scheduled-task-trial", var scheduledTrialId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await ServiceMaintenanceHelper.ScheduledTrialAsync(scheduledTrialId); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                using var report = new FileStream(Path.Combine(Path.GetTempPath(), "Nexalyt-TaskTrialFailure-" + Guid.NewGuid().ToString("N") + ".json"), FileMode.CreateNew, FileAccess.Write);
                System.Text.Json.JsonSerializer.Serialize(report, new { State = "Unverified", Error = error.ToString() }); Shutdown(7);
            }
            return;
        }
        if (e.Args is ["--service-profile-trial", var profileTrialId])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await ServiceMaintenanceHelper.ProfileTrialAsync(profileTrialId); Shutdown(0); }
            catch (Exception error) when (error is not OutOfMemoryException) { Shutdown(7); }
            return;
        }
        if (DevelopmentLab.IsProductBuild && e.Args is ["--update-health"])
        {
            // Exercise the private runtime and WPF package without Live, UAC or data migrations.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var modelCheck = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
            var check = new MainWindow(modelCheck);
            check.Measure(new Size(1024, 768));
            await modelCheck.DisposeAsync();
            Shutdown(check.IsInitialized ? 0 : 1);
            return;
        }
        if (e.Args.Length == 0 && DevelopmentLab.IsProductBuild)
        {
            try { if (!OwnDesktop()) { Shutdown(0); return; } }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
            { Shutdown(2); return; }
        }
        // Handoff is a normal exit before there is a main window. Opening a support
        // journal here would leave it marked running and report a crash on relaunch.
        AppPreferences.Load(); UiText.SetLanguage(AppPreferences.Current.Language);
        if (firstInstance && DevelopmentLab.IsProductBuild && e.Args.Length == 0 && await StartupUpdate.TryStartAsync())
        { Shutdown(0); return; }
        await SupportSession.StartProductAsync();
        DispatcherUnhandledException += (_, failureArgs) =>
        {
            SupportSession.Current?.Record("unhandled");
            SupportSession.Current?.Capture("app-crash", failureArgs.Exception);
            ProductMessage.Show("Không thể tiếp tục an toàn. Nexalyt sẽ đóng; dữ liệu chưa lưu có thể mất. Mở lại ứng dụng để xuất báo cáo trong Góp ý / Báo lỗi. Không tự chạy lại dọn hay sửa Windows.",
                "Lỗi ứng dụng", MessageBoxButton.OK, MessageBoxImage.Error);
            // Keep the fatal exception unhandled: do not continue with unknown task state.
        };
        AppDomain.CurrentDomain.UnhandledException += (_, failureArgs) =>
        { SupportSession.Current?.Record("unhandled"); SupportSession.Current?.Capture("app-crash", failureArgs.ExceptionObject as Exception); };
        TaskScheduler.UnobservedTaskException += (_, failureArgs) =>
        { SupportSession.Current?.Record("background-error"); SupportSession.Current?.Capture("background-error", failureArgs.Exception); };
        Nexalyt.Contracts.IObservationProvider provider = new InactiveMeasurementProvider(TimeProvider.System);
        var product = DevelopmentLab.IsProductBuild;
        var defaultProductLaunch = product && e.Args.Length == 0;
        var startupArgs = defaultProductLaunch ? ["--overview-live", "--nvidia-sensors"] : ResolveStartupArgs(e.Args, product);
        var softwareRendering = (product && e.Args is ["--overview-live", "--software-render", ..]) ||
            !product && e.Args is ["--software-render"];
        var launchArgs = softwareRendering
            ? (product ? ["--overview-live", .. e.Args[2..]] : Array.Empty<string>())
            : startupArgs;
        var evidence = Console.IsOutputRedirected && launchArgs is ["--overview-live", .., "--overview-evidence"];
        var requested = evidence ? launchArgs[..^1] : launchArgs;
        var useDimm = product && requested.Contains("--dimm-sensors", StringComparer.Ordinal);
        if (useDimm && requested.Count(argument => argument == "--dimm-sensors") == 1)
        {
            requested = requested.Where(argument => argument != "--dimm-sensors").ToArray();
        }
        var (args, useIntelCpu, useIntelUhd) = product ? SplitIntelOptions(requested) : (requested, false, false);
        var integrated = product && args is
            ["--overview-live"] or ["--overview-live", "--nvidia-sensors"] or
            ["--overview-live", "--nvidia-sensors", "--cpu-clock-probe"] or ["--overview-live", "--cpu-clock-probe"];
        var useNvidiaSensors = product && (args is ["--nvidia-sensors"] || integrated && args.Contains("--nvidia-sensors"));
        var useCpuClockProbe = product && (args is ["--cpu-clock-probe"] || integrated && args.Contains("--cpu-clock-probe"));
        var privatePreview = args.Length == 0 || integrated || useNvidiaSensors || useCpuClockProbe;
        // A hybrid renderer can exceed the Live memory cap. Use WPF acceleration
        // only on small CPU configurations with tier 2, a single adapter and RAM headroom.
        if (softwareRendering && (integrated || !product && args.Length == 0))
        {
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        }
        (string Code, string Guidance)? startupFailure = null;
        try
        {
            if (!privatePreview && (DevelopmentLab.IsProductBuild || e.Args.Length != 2 || e.Args[0] != "--cpu-ram-lab")) { throw new InvalidDataException("LabArgumentsInvalid"); }
            var manifest = privatePreview ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "preview.json")) : e.Args[1];
            _lab = await Task.Run(() => privatePreview && DevelopmentLab.IsProductBuild
                ? DevelopmentLab.OpenProduct(useNvidiaSensors, useCpuClockProbe, integrated, useIntelUhd, defaultProductLaunch)
                : DevelopmentLab.Open(manifest, privatePreview));
            provider = CreateCollector(_lab, defaultProductLaunch);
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
            SupportSourceState.StartupFailure(startupFailure.Value.Code);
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
        if (defaultProductLaunch && !PreferSystemRenderer(Environment.ProcessorCount,
            System.Windows.Media.RenderCapability.Tier >> 16, overview.DisplayAdapterNames.Count, overview.MemoryBytes))
        { System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly; }
        var lab = _lab;
        var continuousMonitoring = product && lab is not null && !evidence;
        var model = new MainViewModel(provider, TimeProvider.System, enableMonitoring: lab is not null,
            extendedSessions: lab?.ExtendedSessions == true, newSession: lab is { ExtendedSessions: true } &&
                (continuousMonitoring || !lab.IsPrivatePreview || lab.Profile.IsIntegratedOverview) ? () => CreateCollector(lab, defaultProductLaunch) : null,
            privatePreview: privatePreview, systemOverview: overview, previewProfile: lab?.Profile,
            recordingStore: lab is { RecordingRoot: { } recordingRoot } ? new RecordingStore(lab.Deployment, recordingRoot) : null,
            continuousMonitoring: continuousMonitoring);
        if (startupFailure is { } failure) { model.SetPreviewStartupFailure(failure); }
        if (product) { LiveChartPreferences.Attach(model.LiveTrend); }
        var window = new MainWindow(model, developmentLab: lab is not null)
        {
            WindowState = WindowState.Maximized,
            EnablePortableSensors = defaultProductLaunch && lab is not null,
            WriteOverviewEvidence = evidence && integrated && lab is not null,
            IntelUhdDeployment = lab?.IntelUhdDeployment,
            EnableIntelCpu = useIntelCpu && lab is not null && SupportsIntelCpu(overview.ProcessorModel),
            EnableDimm = useDimm && integrated && lab is not null && SupportsAcerDimm(overview.Baseboard),
            EnableAcerSnapshot = defaultProductLaunch && lab is not null && SupportsAcerDimm(overview.Baseboard)
                && ReleaseDistribution.ParseVersion(ReleaseDistribution.CurrentVersion) is { Rc: not null },
        };
        window.EnableProductExperience();
        MainWindow = window;
        if (e.Args.Length == 0 && startupFailure is null) { await AdministrationSession.ConnectAsync(); }
        window.Show();
        if (lab is { IsPrivatePreview: false }) { Console.WriteLine("{\"LabReady\":true,\"NativeStarted\":false}"); Console.Out.Flush(); }
        if (lab is { AutomatedTrial: true }) { await window.RunDevelopmentTrialAsync(); }
    }

    // The installed elevated helpers are qualified for these targets. Missing inventory must
    // leave standard monitoring active and must not trigger a speculative UAC prompt.
    internal static bool SupportsIntelCpu(string? model) =>
        model is not null && System.Text.RegularExpressions.Regex.IsMatch(model, @"\bi5-13500HX\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(50));

    internal static bool RejectDeveloperTrial(string[] args, bool product, string version) =>
        product && ReleaseDistribution.ParseVersion(version) is { Rc: null } && args.Length > 0 &&
        (args[0].EndsWith("-trial", StringComparison.Ordinal) || args[0].EndsWith("-trial-admin", StringComparison.Ordinal) ||
         args[0].StartsWith("--owned-", StringComparison.Ordinal) || args[0] == "--cpu-ram-lab");

    internal static bool SupportsAcerDimm(string? board) =>
        board?.Contains("Compass_RTX", StringComparison.OrdinalIgnoreCase) == true;

    internal static string[] ResolveStartupArgs(string[] args, bool product) =>
        product && args.Length == 0
            ? ["--overview-live", "--nvidia-sensors", "--intel-cpu-sensors", "--intel-uhd-sensors", "--dimm-sensors"]
            : args;

    internal static (string[] Args, bool Cpu, bool Uhd) SplitIntelOptions(string[] args)
    {
        if (args is not ["--overview-live", ..]) { return (args, false, false); }

        var prefixLength = args is ["--overview-live", "--nvidia-sensors", ..] ? 2 : 1;
        return args.AsSpan(prefixLength) switch
        {
            ["--intel-cpu-sensors", "--intel-uhd-sensors"] => (args[..prefixLength], true, true),
            ["--intel-cpu-sensors"] => (args[..prefixLength], true, false),
            ["--intel-uhd-sensors"] => (args[..prefixLength], false, true),
            _ => (args, false, false),
        };
    }

    internal static bool PreferSystemRenderer(int processors, int tier, int adapters, long? memory) =>
        processors is >= 1 and <= 4 && tier >= 2 && adapters == 1 && memory >= (8L << 30);

    private static IsolatedObservationProvider CreateCollector(DevelopmentLab lab, bool product) =>
        new(lab.Deployment, WindowsObservationProvider.ProviderId,
            lab.Profile.Capabilities, TimeSpan.FromSeconds(product ? 4 : 2), enableGpuInventory: lab.Profile.IncludesDisplayInventory, profile: lab.Profile,
            enablePerformanceCounters: lab.Profile.IncludesPerformanceCounters, enableStorageHealth: lab.Profile.IncludesStorageHealth,
            startupTimeout: lab.IsPrivatePreview ? TimeSpan.FromSeconds(10) : null);

    protected override void OnExit(ExitEventArgs e)
    {
        AdministrationSession.Close();
        if (e.ApplicationExitCode == 0) { SupportSession.Current?.Record("closed"); }
        SupportSession.Current?.Dispose();
        _lab?.Dispose();
        base.OnExit(e);
    }
}

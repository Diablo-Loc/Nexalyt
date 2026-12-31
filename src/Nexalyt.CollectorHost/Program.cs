using Nexalyt.Modules.Telemetry;

namespace Nexalyt.CollectorHost;

// Compile/review only until the owner approves the supported-client native lab.
// Dormant reviewed profiles only; no standalone sampling, synthetic mode, persistent state or automatic restart.
internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var storage = args is ["--recording-worker"];
        if ((!storage && args.Length != 0) || !Console.IsInputRedirected || !Console.IsOutputRedirected ||
            !Console.IsErrorRedirected || !Guid.TryParseExact(
                Environment.GetEnvironmentVariable(CollectorWorker.StartupEnvironmentVariable), "N", out var nonce) || nonce == Guid.Empty)
        { return 26; }
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        if (storage)
        {
            return RecordingWorker.RunHost(() =>
            {
                var root = Environment.GetEnvironmentVariable(RecordingProtocol.RootEnvironment) ?? throw new InvalidOperationException("StorageRootRequired");
                var canonical = Path.GetFullPath(root);
                var candidate = Path.GetDirectoryName(canonical);
                var privateRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Nexalyt-PrivateLab");
                if (!string.Equals(canonical, root, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(canonical) != "recordings" ||
                    candidate is null || !string.Equals(Path.GetDirectoryName(candidate), privateRoot, StringComparison.OrdinalIgnoreCase))
                { throw new InvalidOperationException("StorageRootOutsideApprovedPreview"); }
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                var user = identity.User ?? throw new InvalidOperationException("StorageUserRequired");
                var backend = new RecordingStoreBackend(new WindowsRecordingFileApi(user), new HandleRecordingArchiveIo(), root);
                return (backend.Execute, backend);
            }, input, output, nonce);
        }
        var profile = Environment.GetEnvironmentVariable(CollectorProfile.ProfileEnvironmentVariable);
        var overview = profile is CollectorProfile.OverviewName or CollectorProfile.IntegratedOverviewName;
        return await CollectorWorker.RunHostAsync(
            CreateProvider,
            profile == CollectorProfile.IntelUhdName
                ? CollectorProfile.IntelUhdProviderId : WindowsObservationProvider.ProviderId,
            input, output, nonce, TimeSpan.FromSeconds(overview ? 4 : 2), TimeSpan.FromSeconds(10));
    }

    // Invoked only after nonce/startup validation under the existing EOF/deadline watchdog.
    private static Nexalyt.Contracts.IObservationProvider CreateProvider()
    {
        var profile = CollectorProfile.Parse(Environment.GetEnvironmentVariable(CollectorProfile.ProfileEnvironmentVariable),
            Environment.GetEnvironmentVariable(CollectorProfile.VolumeEnvironmentVariable),
            ParseSlot(Environment.GetEnvironmentVariable(CollectorProfile.NvmeSlotEnvironmentVariable)));
        if (profile == CollectorProfile.IntelUhd)
        {
            return new IntelUhdObservationProvider(
                new WindowsNativeGpuApi(false, mapOverviewAdapters: true), TimeProvider.System);
        }
        if (profile.IncludesMappedNvme && !string.Equals(profile.VolumeRoot, Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase))
        { throw new InvalidOperationException("MappedNvmeProbeRequiresWindowsVolume"); }
        var source = profile.Compose(new WindowsSystemReader(), TimeProvider.System, Guid.NewGuid(),
            profile.IsCombined ? new DriveVolumeReader(profile.VolumeRoot!) : null,
            profile.IncludesDisplayInventory ? new WindowsDisplayAdapterReader() : null,
            profile.IncludesMappedNvme ? new WindowsNvmeHealthReader(profile.VolumeRoot!,
                new WindowsNvmeApi(), Nexalyt.Domain.MeasurementQuality.Measured)
            : profile.IncludesNvmeHealth ? new WindowsNvmeHealthReader(profile.NvmeSlot!.Value,
                new WindowsNvmeApi(), Nexalyt.Domain.MeasurementQuality.Measured, deviceScoped: profile.IncludesNativeGpu) : null);
        source.ReadStage = CollectorWorker.ReportReadStage;
        if (profile.IncludesWindowsVolumeHealth || profile.IncludesMappedNvme)
        { source.VolumeHealthReader = new WindowsVolumeHealthReader(profile.VolumeRoot!); }
        if (profile.IncludesCardSensors || profile.IncludesWindowsVolumeHealth)
        {
            var gpu = profile.IncludesCardSensors ? CreateGpu(cardSensors: true, environmentSensors: profile.IncludesEnvironmentSensors,
                mapOverviewAdapters: profile.IncludesOverviewCounters) : null;
            var overview = profile.IncludesOverviewCounters ? new OverviewPdhReader(new WindowsPdhApi(), TimeProvider.System, profile.IncludesCpuClockProbe) : null;
            return new PdhObservationProvider(source, null, gpu, overview);
        }
        return profile.IncludesPerformanceCounters ? new PdhObservationProvider(source,
            new PdhReader(new WindowsPdhApi(), TimeProvider.System, profile.IncludesGpuMemory ? PdhChannels.GpuMemoryAndDiskReadWrite : profile.IncludesGpuPerformanceCounters
                ? PdhChannels.GpuAndDiskReadWrite : PdhChannels.DiskReadWrite),
            profile.IncludesNativeGpu ? CreateGpu() : null) : source;
    }

    private static NativeGpuReader CreateGpu(bool cardSensors = false, bool environmentSensors = false, bool mapOverviewAdapters = false)
    {
        var api = new WindowsNativeGpuApi(ParseNvidia(), cardSensors, environmentSensors, mapOverviewAdapters,
            Environment.GetEnvironmentVariable(CollectorProfile.NvapiHashEnvironmentVariable)) { ReadStage = CollectorWorker.ReportReadStage };
        try
        {
            api.Initialize(CancellationToken.None);
            return new(api, TimeProvider.System, Nexalyt.Domain.MeasurementQuality.Measured);
        }
        catch { api.Dispose(); throw; }
    }
    private static bool ParseNvidia() => Environment.GetEnvironmentVariable(CollectorProfile.NvidiaEnvironmentVariable) switch
    { "0" => false, "1" => true, _ => throw new ArgumentException("GpuOptInRequired") };

    private static int? ParseSlot(string? text) => text is null ? null
        : text.Length == 1 && text[0] is >= '0' and <= '7' ? text[0] - '0'
        : throw new ArgumentException("CollectorStorageSelectionInvalid");
}

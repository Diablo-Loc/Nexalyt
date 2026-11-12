using Nexalyt.Modules.Telemetry;

namespace Nexalyt.CollectorHost;

// Compile/review only until the owner approves the supported-client native lab.
// Dormant reviewed profiles only; no standalone sampling, synthetic mode, persistent state or automatic restart.
internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length != 0 || !Console.IsInputRedirected || !Console.IsOutputRedirected ||
            !Console.IsErrorRedirected || !Guid.TryParseExact(
                Environment.GetEnvironmentVariable(CollectorWorker.StartupEnvironmentVariable), "N", out var nonce) ||
            nonce == Guid.Empty)
        {
            return 26;
        }
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        return await CollectorWorker.RunHostAsync(
            CreateProvider,
            WindowsObservationProvider.ProviderId, input, output, nonce, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10));
    }

    // Invoked only after nonce/startup validation under the existing EOF/deadline watchdog.
    private static Nexalyt.Contracts.IObservationProvider CreateProvider()
    {
        var profile = CollectorProfile.Parse(Environment.GetEnvironmentVariable(CollectorProfile.ProfileEnvironmentVariable),
            Environment.GetEnvironmentVariable(CollectorProfile.VolumeEnvironmentVariable),
            ParseSlot(Environment.GetEnvironmentVariable(CollectorProfile.NvmeSlotEnvironmentVariable)));
        var source = profile.Compose(new WindowsSystemReader(), TimeProvider.System, Guid.NewGuid(),
            profile.IsCombined ? new DriveVolumeReader(profile.VolumeRoot!) : null,
            profile.IsCombined ? new WindowsDisplayAdapterReader() : null,
            profile.IncludesStorageHealth ? new WindowsNvmeHealthReader(profile.NvmeSlot!.Value,
                new WindowsNvmeApi(), Nexalyt.Domain.MeasurementQuality.Measured) : null);
        return profile.IncludesPerformanceCounters ? new PdhObservationProvider(source,
            new PdhReader(new WindowsPdhApi(), TimeProvider.System, profile.IncludesGpuMemory ? PdhChannels.GpuMemoryAndDiskReadWrite : profile.IncludesGpuPerformanceCounters
                ? PdhChannels.GpuAndDiskReadWrite : PdhChannels.DiskReadWrite)) : source;
    }

    private static int? ParseSlot(string? text) => text is null ? null
        : text.Length == 1 && text[0] is >= '0' and <= '7' ? text[0] - '0'
        : throw new ArgumentException("CollectorStorageSelectionInvalid");
}

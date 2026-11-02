using Nexalyt.Modules.Telemetry;

namespace Nexalyt.CollectorHost;

// Compile/review only until the owner approves the supported-client native lab.
// No standalone CLI sampling, synthetic mode, GPU discovery, persistent state or automatic restart.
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
            () => new WindowsObservationProvider(new WindowsSystemReader(), TimeProvider.System,
                Guid.NewGuid(), TimeSpan.FromSeconds(5), includeBattery: false),
            WindowsObservationProvider.ProviderId, input, output, nonce, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10));
    }
}

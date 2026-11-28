using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Nexalyt.Desktop;

internal static class IntelCpuLiveSession
{
    private const string HelperHash = "AD39F0AEAA0264233ACCAFE21CC27A3069D1161A9A86458AA297F4338CE136BA";
    private const string ContinuousHelperHash = "B275B6C74EB5238C28D48742C0A44B2A462A75079594C2755170DF1202F2D8BA";
    private const int MaximumFrameBytes = 4096;
    private const int MaximumSamples = 600;
    private const int MaximumDurationSeconds = 600;
    private static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    internal sealed record Frame(long Sample, double? PackageC, double? PackageW, Core[] Cores, Logical[] Logical, long CpuMs, long PrivateBytes) { [System.Text.Json.Serialization.JsonIgnore] public long? ReceivedAtQpc { get; init; } }
    internal sealed record Core(int Group, int FirstLogical, double? C);
    internal sealed record Logical(int Group, int Index, double? EffectiveMHz);

    internal sealed record DimmFrame(long Sample, long CpuMs, long PrivateBytes, DimmSensor[] Sensors) { [System.Text.Json.Serialization.JsonIgnore] public long? ReceivedAtQpc { get; init; } }
    internal sealed record DimmSensor(int Address, double Celsius);
    private const string DimmHelperHash = "28CD1F0792CF36B411480D443F1D059A1DFDCB5D913695828F066555A236D524";

    internal static Task RunDimmAsync(Func<DimmFrame, Task> publish, bool continuous, CancellationToken token)
    {
        long previousCpuMs = 0;
        int[]? endpoints = null;
        return RunFramesAsync("ddr5-live.exe", DimmHelperHash, "Nexalyt-Dimm-", continuous, 7, Validate, publish, token);

        void Validate(DimmFrame sample, long sequence)
        {
            if (sample.Sample != sequence || sample.CpuMs < previousCpuMs || sample.PrivateBytes is <= 0 or > 64 * 1024 * 1024 ||
                sample.Sensors is not { Length: >= 1 and <= 8 } || sample.Sensors.Any(sensor =>
                    sensor is null || sensor.Address is < 0x50 or > 0x57 || !InBounds(sensor.Celsius, 0, 125)))
            { throw new IOException("DimmHelperFrameRejected"); }
            var addresses = sample.Sensors.Select(sensor => sensor.Address).ToArray();
            if (addresses.Distinct().Count() != addresses.Length || endpoints is not null && !endpoints.SequenceEqual(addresses))
            { throw new IOException("DimmHelperTopologyChanged"); }
            endpoints ??= addresses;
            previousCpuMs = sample.CpuMs;
        }
    }

    internal static Task RunAsync(Func<Frame, Task> publish, bool continuous, CancellationToken token)
    {
        int[]? coreMap = null;
        int[]? logicalMap = null;
        long previousCpuMs = 0;
        return RunFramesAsync(continuous ? "intel-cpu-continuous.exe" : "intel-cpu-monitor.exe",
            continuous ? ContinuousHelperHash : HelperHash, "Nexalyt-IntelCpu-", continuous, 2, Validate, publish, token);

        void Validate(Frame sample, long sequence)
        {
            if (sample.Sample != sequence ||
                sample.CpuMs < previousCpuMs || sample.PrivateBytes <= 0 ||
                sample.PrivateBytes > DevelopmentLab.ResourceBudget.MaximumPrivateBytes ||
                sample.Cores is not { Length: 14 } || sample.Logical is not { Length: 20 } ||
                !InBounds(sample.PackageC, -100, 150) || !InBounds(sample.PackageW, 0, 500) ||
                sequence == 0 && (sample.PackageW is not null || sample.Logical.Any(item => item?.EffectiveMHz is not null)) ||
                sample.Cores.Any(item => item is null || item.Group != 0 || item.FirstLogical is < 0 or >= 64 || !InBounds(item.C, -100, 150)) ||
                sample.Logical.Any(item => item is null || item.Group != 0 || item.Index is < 0 or >= 64 || !InBounds(item.EffectiveMHz, 0, 10000)))
            { throw new IOException("CpuHelperFrameRejected"); }
            var cores = sample.Cores.Select(item => item.FirstLogical).ToArray();
            var logical = sample.Logical.Select(item => item.Index).ToArray();
            if (cores.Distinct().Count() != cores.Length || logical.Distinct().Count() != logical.Length ||
                cores.Any(index => !logical.Contains(index)) ||
                coreMap is not null && (!cores.SequenceEqual(coreMap) || !logical.SequenceEqual(logicalMap!)))
            { throw new IOException("CpuHelperTopologyChanged"); }
            previousCpuMs = sample.CpuMs;
            coreMap ??= cores;
            logicalMap ??= logical;
        }
    }

    private static async Task RunFramesAsync<T>(string filename, string digest, string prefix, bool continuous, int readSeconds,
        Action<T, long> validate, Func<T, Task> publish, CancellationToken token) where T : class
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var directory = Path.Combine(root, "Nexalyt");
        var path = Path.Combine(directory, filename);
        var name = prefix + Guid.NewGuid().ToString("N");
        using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var cancellation = token.Register(static state => ((NamedPipeServerStream)state!).Dispose(), pipe);
        token.ThrowIfCancellationRequested();
        foreach (var item in new[] { root, directory, path })
        {
            if ((File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0) { throw new IOException("CpuHelperPathRejected"); }
        }
        using var lease = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (lease.Length is < 1 or > 1024 * 1024 ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(lease), Convert.FromHexString(digest)))
        { throw new IOException("CpuHelperHashMismatch"); }
        token.ThrowIfCancellationRequested();

        var start = new ProcessStartInfo(path)
        {
            Arguments = name,
            WorkingDirectory = directory,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        using var helper = Process.Start(start) ?? throw new IOException("CpuHelperLaunchFailed");
        Exception? failure = null;
        bool exited;
        try
        {
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(token);
            startup.CancelAfter(TimeSpan.FromSeconds(5));
            await pipe.WaitForConnectionAsync(startup.Token).ConfigureAwait(false);
            if (!IsOwnedPipePeer(pipe, helper.Id))
            { throw new IOException("CpuHelperPeerRejected"); }
            using var buffer = new BufferedStream(pipe, MaximumFrameBytes);
            var frame = new byte[MaximumFrameBytes];
            var single = new byte[1];
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            if (!continuous) { lifetime.CancelAfter(TimeSpan.FromSeconds(MaximumDurationSeconds)); }
            for (long sequence = 0; continuous || sequence < MaximumSamples;)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(readSeconds));
                var count = 0;
                // A normal EOF is allowed between frames only.
                if (await buffer.ReadAsync(single, timeout.Token).ConfigureAwait(false) == 0) { break; }
                while (true)
                {
                    if (single[0] == (byte)'\n') { break; }
                    if (count == frame.Length) { throw new IOException("CpuHelperFrameTooLarge"); }
                    frame[count++] = single[0];
                    if (await buffer.ReadAsync(single, timeout.Token).ConfigureAwait(false) != 1)
                    { throw new IOException("CpuHelperFrameMissing"); }
                }
                if (count == 0) { continue; } // A helper heartbeat is not an observation.
                var receivedAt = Stopwatch.GetTimestamp();
                var sample = JsonSerializer.Deserialize<T>(frame.AsSpan(0, count), Format) ?? throw new IOException("HelperFrameMissing");
                if (sample is Frame cpuFrame) { sample = (T)(object)(cpuFrame with { ReceivedAtQpc = receivedAt }); }
                if (sample is DimmFrame dimmFrame) { sample = (T)(object)(dimmFrame with { ReceivedAtQpc = receivedAt }); }
                validate(sample, sequence);
                token.ThrowIfCancellationRequested();
                await publish(sample).ConfigureAwait(false);
                sequence++;
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { failure = error; }
        finally
        {
            pipe.Dispose();
            exited = helper.WaitForExit(5_000);
        }
        if (!exited) { throw new IOException("CpuHelperExitUnconfirmed"); }
        if (failure is not null) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure); }
        if (helper.ExitCode != 0) { throw new IOException("CpuHelperExitFailed"); }
    }

    private static bool InBounds(double? value, double minimum, double maximum) =>
        value is null || double.IsFinite(value.Value) && value >= minimum && value <= maximum;

    internal static bool IsOwnedPipePeer(NamedPipeServerStream pipe, int processId) =>
        GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var client) && client == (uint)processId;

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);
}

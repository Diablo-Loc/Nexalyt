using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Management;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nexalyt.SensorHost;

// Local preview only. This mode has its own process because the pinned one-shot
// module has a process-exit watchdog. Never run it on the ordinary sensor loop.
internal static class AcerBoardReader
{
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(2);
    private const string WmiClass = "AcerGamingFunction";
    private const string MethodName = "GetGamingSysInfo";
    private const string Library = @"C:\Program Files\PawnIO\PawnIOLib.dll";
    private const string Driver = @"C:\Windows\System32\DriverStore\FileRepository\pawnio.inf_amd64_a72a2f969b8b7496\PawnIO.sys";
    private const string Device = @"PCI\VEN_8086&DEV_7A0C&SUBSYS_170F1025&REV_11\";
    private sealed record Row(string Kind, string? Status, int? Value);
    private sealed record Reply(string Status, Row[] Rows, string PchStatus, uint[]? PchRaw);

    internal static async Task<int> RunAsync(Process parent, NamedPipeClientStream pipe, StreamWriter output)
    {
        using var self = Process.GetCurrentProcess();
        var clock = Stopwatch.StartNew();
        long sequence = 0;
        Task<Reply>? reading = null;
        TimeSpan started = default;
        try
        {
            while (!parent.HasExited && pipe.IsConnected && clock.Elapsed < TimeSpan.FromHours(8))
            {
                Reply? sample = null;
                if (reading is { IsCompleted: true })
                {
                    sample = await reading.ConfigureAwait(false);
                    reading = null;
                }
                if (reading is not null && clock.Elapsed - started > TimeSpan.FromSeconds(12)) { return 6; }
                self.Refresh();
                if (self.PrivateMemorySize64 > 96 * 1024 * 1024) { return 5; }
                var packet = new { Sequence = sequence++, SourceQpc = Stopwatch.GetTimestamp(),
                    CpuMs = (long)self.TotalProcessorTime.TotalMilliseconds, PrivateBytes = self.PrivateMemorySize64, Sample = sample };
                // A heartbeat proves the pipe is open. It never repeats or re-dates a reading.
                try { await output.WriteLineAsync(JsonSerializer.Serialize(packet)).ConfigureAwait(false); }
                catch (IOException) { return 0; }
                if (sample is { PchStatus: not "Read" }) { return 7; }
                if (reading is null && (sequence == 1 || clock.Elapsed - started >= TimeSpan.FromSeconds(10)))
                {
                    started = clock.Elapsed;
                    reading = Task.Run(Read);
                }
                await Task.Delay(1000).ConfigureAwait(false);
            }
            return 0;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return 7; }
        finally
        {
            // Let the owned operation release its handles on normal tab changes.
            if (reading is { IsCompleted: false }) { await Task.WhenAny(reading, Task.Delay(3000)).ConfigureAwait(false); }
        }
    }

    private static ManagementObject Single(string scope, string query)
    {
        using var search = new ManagementObjectSearcher(scope, query);
        search.Options.Timeout = QueryTimeout;
        using var items = search.Get();
        using var it = items.GetEnumerator();
        if (!it.MoveNext()) { throw new InvalidDataException("BoardMissing"); }
        var result = (ManagementObject)it.Current;
        if (!it.MoveNext()) { return result; }
        result.Dispose();
        throw new InvalidDataException("BoardAmbiguous");
    }

    private static Reply Read()
    {
        using var machine = Single(@"root\cimv2", "SELECT Manufacturer, Model FROM Win32_ComputerSystem");
        if (machine["Manufacturer"] is not string manufacturer || !manufacturer.StartsWith("Acer", StringComparison.OrdinalIgnoreCase) ||
            machine["Model"] is not string model || !(model.Equals("PHN16-71", StringComparison.OrdinalIgnoreCase) ||
            model.EndsWith(" PHN16-71", StringComparison.OrdinalIgnoreCase))) { throw new InvalidDataException("BoardModel"); }
        using var type = new ManagementClass(@"root\wmi:" + WmiClass);
        var method = type.Methods[MethodName];
        if (!Guid.TryParse(type.Qualifiers["guid"].Value as string, out var protocol) ||
            protocol != new Guid("7A4DDFE7-5B5D-40B4-8595-4408E0CC7F56") ||
            Convert.ToInt32(method.Qualifiers["WmiMethodId"].Value, CultureInfo.InvariantCulture) != 5 ||
            method.InParameters.Properties["gmInput"].Type != CimType.UInt32 ||
            method.OutParameters.Properties["gmOutput"].Type != CimType.UInt64)
        { throw new InvalidDataException("BoardProtocol"); }
        using var device = Single(@"root\wmi", "SELECT * FROM AcerGamingFunction WHERE Active = TRUE");
        ulong ReadChannel(uint selector)
        {
            using var input = device.GetMethodParameters(MethodName);
            input["gmInput"] = selector;
            using var result = device.InvokeMethod(MethodName, input, new InvokeMethodOptions { Timeout = QueryTimeout });
            if (result["gmOutput"] is not ulong raw || (raw & 255) != 0) { throw new InvalidDataException("BoardChannel"); }
            return raw;
        }
        var mask = (int)((ReadChannel(0) >> 24) & 65535);
        Row Channel(string kind, int number) => (mask & (1 << (number - 1))) == 0
            ? new(kind, "Unsupported", null)
            : new(kind, "Measured", (int)((ReadChannel(1u | ((uint)number << 8)) >> 8) & 65535));
        Row[] rows = [new("Capabilities", null, mask), Channel("ExternalTemperature2", 3), Channel("CpuFan", 2), Channel("GpuFan", 6)];
        try { return new("Complete", rows, "Read", ReadPch()); }
        catch (Exception e) when (e is not OutOfMemoryException) { return new("Complete", rows, "Unverified", null); }
    }

    private static FileStream Hold(string path, string digest, long maximum)
    {
        for (var part = path; part is not null; part = Path.GetDirectoryName(part))
        {
            if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) { throw new IOException("BoardRedirect"); }
        }
        var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (file.Length > maximum || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(file), Convert.FromHexString(digest)))
            { throw new IOException("BoardDigest"); }
            return file;
        }
        catch { file.Dispose(); throw; }
    }

    private static Func<byte[], string>? _read;
    private static uint[] ReadPch()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "pch"));
        var assembly = Path.Combine(root, "PchTrial.dll");
        var module = Path.Combine(root, "IntelPCHThermal.bin");
        using var dll = Hold(assembly, "41B90981B985E35A4B1A7D1CBFBB0642B072305CBD814F5F3139E4229CA946E9", 5120);
        using var bin = Hold(module, "478500AE78AEBEF3AE7A0B5FE4848D2D5737E8F7C5D51200C284A61C21D7865D", 13380);
        using var driver = Hold(Driver, "FCA6E7D58B0CF38DBB913A2B9E532F48629145D395F454B16A9F58E97B8D3940", 4 << 20);
        using var cat = Hold(Path.ChangeExtension(Driver, ".cat"), "A37D46840280EFEC92063D3A21014C803939E599B4C0DA4A4D063B79EECA9446", 1 << 20);
        using var lib = Hold(Library, "D71F62627D66983BB9F5B1C269F27BCD8C1B8A46E794377A6330F84C198F4443", 1 << 20);
        using var svc = Single(@"root\cimv2", "SELECT State,PathName FROM Win32_SystemDriver WHERE Name='PawnIO'");
        if (!string.Equals(svc["State"] as string, "Running", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(svc["PathName"] as string, Driver, StringComparison.OrdinalIgnoreCase))
        { throw new InvalidDataException("BoardDriver"); }
        using var pci = Single(@"root\cimv2", @"SELECT * FROM Win32_PnPEntity WHERE Present=TRUE AND PNPClass='System' AND DeviceID LIKE 'PCI\\VEN[_]8086&DEV[_]7A0C&SUBSYS[_]170F1025&REV[_]11%'");
        if (pci["DeviceID"] is not string id || !id.StartsWith(Device, StringComparison.OrdinalIgnoreCase))
        { throw new InvalidDataException("BoardDevice"); }
        using var input = pci.GetMethodParameters("GetDeviceProperties");
        input["devicePropertyKeys"] = new[] { "DEVPKEY_Device_LocationPaths" };
        using var props = pci.InvokeMethod("GetDeviceProperties", input, new InvokeMethodOptions { Timeout = QueryTimeout });
        if (props["ReturnValue"] is not 0u || props["deviceProperties"] is not ManagementBaseObject[] { Length: 1 } properties ||
            properties[0]["Data"] is not string[] paths || !paths.Contains("PCIROOT(0)#PCI(1F00)", StringComparer.OrdinalIgnoreCase))
        { throw new InvalidDataException("BoardLocation"); }
        _read ??= Assembly.Load(File.ReadAllBytes(assembly)).GetType("PchTrial", true)!.GetMethod("Read", BindingFlags.Static | BindingFlags.Public)!
            .CreateDelegate<Func<byte[], string>>();
        var response = _read(File.ReadAllBytes(module));
        var match = Regex.Match(response, @"\AIdentity=8086:7A0C@00:1F\.0;Route=2;Raw=0x([0-9A-F]{8});Raw=0x([0-9A-F]{8});Raw=0x([0-9A-F]{8});Close=0x00000000\z",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        if (!match.Success) { throw new InvalidDataException("BoardRoute"); }
        return [Convert.ToUInt32(match.Groups[1].Value, 16), Convert.ToUInt32(match.Groups[2].Value, 16), Convert.ToUInt32(match.Groups[3].Value, 16)];
    }
}

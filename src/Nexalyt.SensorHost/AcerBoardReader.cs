using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nexalyt.SensorHost;

// The supervised board process is independent of the ordinary sensor loop.
internal static class AcerBoardReader
{
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(2);
    private const string WmiClass = "AcerGamingFunction";
    private const string MethodName = "GetGamingSysInfo";
    private const string Device = @"PCI\VEN_8086&DEV_7A0C&SUBSYS_170F1025&REV_11\";
    private sealed record Row(string Kind, string? Status, int? Value);
    private sealed record Reply(string Status, Row[] Rows, string PchStatus, uint[]? PchRaw);

    internal static async Task<int> RunAsync(Process parent, NamedPipeClientStream pipe, StreamWriter output)
    {
        using var self = Process.GetCurrentProcess();
        var clock = Stopwatch.StartNew();
        long sequence = 0;
        Task<Reply>? reading = null;
        var pch = new PchChannel();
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
                if (reading is null && (sequence == 1 || clock.Elapsed - started >= TimeSpan.FromSeconds(10)))
                {
                    started = clock.Elapsed;
                    var attempt = started;
                    reading = Task.Run(() => Read(pch, attempt));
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

    internal sealed class PchChannel
    {
        private int _failures;
        private TimeSpan _next;
        private string? _blocked;

        internal (string Status, uint[]? Values) Sample(TimeSpan now, Func<uint[]> read)
        {
            if (_blocked is not null) { return (_blocked, null); }
            if (now < _next) { return ("Unavailable", null); }
            try
            {
                var values = read();
                _failures = 0;
                return ("Read", values);
            }
            catch (Exception e) when (e is InvalidDataException or UnauthorizedAccessException or FileNotFoundException
                or DirectoryNotFoundException or BadImageFormatException or EntryPointNotFoundException or DllNotFoundException)
            {
                // Never retry a trust rejection, missing prerequisite or failed close in this process.
                _blocked = e is FileNotFoundException or DirectoryNotFoundException ? "Missing" : "Unverified";
                return (_blocked, null);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // Retry only within the existing reader, with no extra broker/UAC launch.
                _next = now + TimeSpan.FromSeconds(++_failures == 1 ? 10 : 30);
                if (_failures >= 3) { _blocked = "Unavailable"; }
                return ("Unavailable", null);
            }
        }
    }

    internal static bool CompatibleMachine(string? manufacturer, string? model) =>
        string.Equals(manufacturer?.Trim(), "Acer", StringComparison.OrdinalIgnoreCase) &&
        (string.Equals(model?.Trim(), "PHN16-71", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(model?.Trim(), "Predator PHN16-71", StringComparison.OrdinalIgnoreCase));

    private static Reply Read(PchChannel pch, TimeSpan started)
    {
        using var machine = Single(@"root\cimv2", "SELECT Manufacturer, Model FROM Win32_ComputerSystem");
        if (!CompatibleMachine(machine["Manufacturer"] as string, machine["Model"] as string))
        { throw new InvalidDataException("BoardModel"); }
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
        Row Channel(string kind, int number)
        {
            if ((mask & (1 << (number - 1))) == 0) { return new(kind, "Unsupported", null); }
            try
            {
                var value = (int)((ReadChannel(1u | ((uint)number << 8)) >> 8) & 65535);
                if (number == 3 ? value is >= 1 and <= 150 : value <= 50_000) { return new(kind, "Measured", value); }
            }
            catch (Exception e) when (e is ManagementException or InvalidDataException or COMException or TimeoutException) { }
            return new(kind, "Unavailable", null);
        }
        Row[] rows = [new("Capabilities", null, mask), Channel("ExternalTemperature2", 3), Channel("CpuFan", 2), Channel("GpuFan", 6)];
        var result = pch.Sample(started, ReadPch);
        return new("Complete", rows, result.Status, result.Values);
    }

    private static FileStream Hold(string path, string digest, long maximum)
    {
        for (var part = path; part is not null; part = Path.GetDirectoryName(part))
        {
            if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) { throw new InvalidDataException("BoardRedirect"); }
        }
        var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (file.Length > maximum || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(file), Convert.FromHexString(digest)))
            { throw new InvalidDataException("BoardDigest"); }
            return file;
        }
        catch { file.Dispose(); throw; }
    }

    private const string ModuleDigest = "478500AE78AEBEF3AE7A0B5FE4848D2D5737E8F7C5D51200C284A61C21D7865D";

    internal static bool TrustedDriverLocation(string? path, string system)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) { return false; }
        var folder = Path.GetDirectoryName(path);
        var root = Path.Combine(system, "DriverStore", "FileRepository");
        return folder is not null && string.Equals(Path.GetDirectoryName(folder), root, StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(Path.GetFileName(folder), @"\Apawnio\.inf_amd64_[0-9a-f]{16}\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) &&
            string.Equals(Path.Combine(folder, "PawnIO.sys"), path, StringComparison.OrdinalIgnoreCase);
    }

    private static uint[] ReadPch()
    {
        var module = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "prerequisites", "IntelPCHThermal.bin"));
        var library = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PawnIO", "PawnIOLib.dll");
        using var bin = Hold(module, ModuleDigest, 13380);
        using var svc = Single(@"root\cimv2", "SELECT State,PathName FROM Win32_SystemDriver WHERE Name='PawnIO'");
        if (!string.Equals(svc["State"] as string, "Running", StringComparison.OrdinalIgnoreCase) ||
            svc["PathName"] is not string path || !TrustedDriverLocation(path, Environment.SystemDirectory))
        { throw new InvalidDataException("BoardDriver"); }
        using var driver = Hold(path, "FCA6E7D58B0CF38DBB913A2B9E532F48629145D395F454B16A9F58E97B8D3940", 4 << 20);
        using var cat = Hold(Path.ChangeExtension(path, ".cat"), "A37D46840280EFEC92063D3A21014C803939E599B4C0DA4A4D063B79EECA9446", 1 << 20);
        using var lib = Hold(library, "D71F62627D66983BB9F5B1C269F27BCD8C1B8A46E794377A6330F84C198F4443", 1 << 20);
        using var pci = Single(@"root\cimv2", @"SELECT * FROM Win32_PnPEntity WHERE Present=TRUE AND PNPClass='System' AND DeviceID LIKE 'PCI\\VEN[_]8086&DEV[_]7A0C&SUBSYS[_]170F1025&REV[_]11%'");
        if (pci["DeviceID"] is not string id || !id.StartsWith(Device, StringComparison.OrdinalIgnoreCase))
        { throw new InvalidDataException("BoardDevice"); }
        using var input = pci.GetMethodParameters("GetDeviceProperties");
        input["devicePropertyKeys"] = new[] { "DEVPKEY_Device_LocationPaths" };
        using var props = pci.InvokeMethod("GetDeviceProperties", input, new InvokeMethodOptions { Timeout = QueryTimeout });
        if (props["ReturnValue"] is not 0u || props["deviceProperties"] is not ManagementBaseObject[] { Length: 1 } properties ||
            properties[0]["Data"] is not string[] paths || !paths.Contains("PCIROOT(0)#PCI(1F00)", StringComparer.OrdinalIgnoreCase))
        { throw new InvalidDataException("BoardLocation"); }
        bin.Position = 0;
        var blob = new byte[13380];
        bin.ReadExactly(blob);
        return ReadRegisters(library, blob);
    }

    // Same four PawnIO 2.2 exports as the qualification probe. No external managed
    // assembly, generic command surface, or process-exit timer on the sampling path.
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Open(out nint handle);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Load(nint handle, [In] byte[] blob, nuint bytes);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Execute(nint handle, [MarshalAs(UnmanagedType.LPStr)] string operation,
        nint input, nuint inputs, [Out] ulong[] output, nuint count, out nuint written);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Close(nint handle);

    internal static bool IdentityMatches(ulong[] identity) =>
        identity is [2, 0x7A0C8086, 0x1F00, 0xFE000000, 0x2000];

    private static uint[] ReadRegisters(string path, byte[] blob)
    {
        var library = NativeLibrary.Load(path, typeof(AcerBoardReader).Assembly, DllImportSearchPath.System32);
        try
        {
            T Bind<T>(string name) where T : Delegate =>
                Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));
            var open = Bind<Open>("pawnio_open");
            var load = Bind<Load>("pawnio_load");
            var execute = Bind<Execute>("pawnio_execute");
            var close = Bind<Close>("pawnio_close");
            if (open(out var handle) != 0 || handle == 0 || handle == -1) { throw new IOException("BoardOpen"); }
            var raw = new uint[3];
            int closed;
            try
            {
                if (load(handle, blob, (nuint)blob.Length) != 0) { throw new IOException("BoardLoad"); }
                var identity = new ulong[5];
                if (execute(handle, "ioctl_identity", 0, 0, identity, 5, out var count) != 0 ||
                    count != 5 || !IdentityMatches(identity)) { throw new InvalidDataException("BoardRoute"); }
                var row = new ulong[2];
                for (var i = 0; i < raw.Length; i++)
                {
                    if (i != 0) { Thread.Sleep(1000); }
                    Array.Clear(row);
                    if (execute(handle, "ioctl_read_raw", 0, 0, row, 2, out count) != 0 ||
                        count != 2 || row[0] > uint.MaxValue || row[1] != 2) { throw new IOException("BoardRead"); }
                    raw[i] = (uint)row[0];
                }
            }
            finally { closed = close(handle); }
            if (closed != 0) { throw new InvalidDataException("BoardClose"); }
            return raw;
        }
        finally { NativeLibrary.Free(library); }
    }
}

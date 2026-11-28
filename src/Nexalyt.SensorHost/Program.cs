using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32.SafeHandles;
using Nexalyt.Desktop;

namespace Nexalyt.SensorHost;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args is not [var pipeName, var parentText] || !pipeName.StartsWith("Nexalyt-Sensors-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(pipeName[16..], "N", out _) || !int.TryParse(parentText, CultureInfo.InvariantCulture, out var parentId) || parentId <= 0)
        { return 2; }
        try
        {
            // Process-local loader hardening: no current-directory/PATH DLL probing in this host.
            if (!SetDefaultDllDirectories(0x00000200 | 0x00000800)) { return 3; }
            using var parent = Process.GetProcessById(parentId);
            var expected = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "ui", "Nexalyt.exe"));
            if (!string.Equals(parent.MainModule?.FileName, expected, StringComparison.OrdinalIgnoreCase)) { return 3; }
            // A high-integrity helper and medium-integrity UI can have different token-owner SIDs.
            // The server retains CurrentUserOnly ACL; authenticate this client endpoint with kernel server PID below.
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(5000).ConfigureAwait(false);
            if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || server != (uint)parentId) { return 3; }
            using var output = new StreamWriter(pipe, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
            using var identity = WindowsIdentity.GetCurrent();
            var elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            // No controller, network or PSU polling; never expose or call sensor Control setters.
            // Only explicitly elevated runs may open motherboard/SMBus access through installed PawnIO.
            var computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMotherboardEnabled = elevated,
                IsMemoryEnabled = elevated, IsStorageEnabled = true, IsBatteryEnabled = true };
            try
            {
                try { computer.Open(); }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    await output.WriteLineAsync(JsonSerializer.Serialize(new { Error = error.GetType().Name })).ConfigureAwait(false);
                    return 4;
                }
                using var self = Process.GetCurrentProcess();
                long sequence = 0;
                while (!parent.HasExited && pipe.IsConnected)
                {
                    var sensors = new List<PortableSensorValue>(256);
                    var partial = false;
                    foreach (var hardware in computer.Hardware)
                    {
                        try { Collect(hardware, hardware.Identifier.ToString(), sensors); }
                        catch (Exception error) when (error is not OutOfMemoryException) { partial = true; }
                    }
                    partial |= sensors.Count >= 1024;
                    var normalized = PortableSensorProtocol.Normalize(sensors, out var normalizationPartial);
                    partial |= normalizationPartial;
                    self.Refresh();
                    var memoryStatus = !elevated ? "PermissionRequired" : sensors.Any(s => s.Device.StartsWith("/memory/dimm/", StringComparison.Ordinal) &&
                        s.Kind == "Temperature" && s.Id.EndsWith("/temperature/0", StringComparison.Ordinal) && s.Value is >= 0 and <= 125)
                        ? "ReadingsAvailable" : sequence < 15 ? "Starting"
                        : sensors.Any(s => s.Device.StartsWith("/memory/dimm/", StringComparison.Ordinal)) ? "ModulesWithoutTemperature"
                        : RAMSPDToolkit.I2CSMBus.SMBusManager.RegisteredSMBuses.Count == 0 ? "BusUnavailable" : "NoModulesDetected";
                    var frame = new PortableSensorFrame(sequence++, Stopwatch.GetTimestamp(), (long)self.TotalProcessorTime.TotalMilliseconds,
                        self.PrivateMemorySize64, elevated, partial ? "Partial" : "Ready", normalized) { MemoryStatus = memoryStatus };
                    if (frame.PrivateBytes > 192 * 1024 * 1024) { return 5; }
                    var json = JsonSerializer.Serialize(frame, PortableSensorProtocol.Json);
                    while (Encoding.UTF8.GetByteCount(json) > PortableSensorProtocol.MaximumBytes && frame.Sensors.Length > 0)
                    {
                        var keep = Math.Max(0, frame.Sensors.Length * PortableSensorProtocol.MaximumBytes / Encoding.UTF8.GetByteCount(json) - 1);
                        frame = frame with { Status = "Partial", Sensors = frame.Sensors[..keep] };
                        json = JsonSerializer.Serialize(frame, PortableSensorProtocol.Json);
                    }
                    try { await output.WriteLineAsync(json).ConfigureAwait(false); }
                    catch (IOException) { return 0; } // Parent closed its pipe: normal owned shutdown, not a sensor reading.
                    await Task.Delay(1000).ConfigureAwait(false);
                }
            }
            finally { computer.Close(); }
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
            ArgumentException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        { return 4; }
    }

    private static void Collect(IHardware hardware, string device, List<PortableSensorValue> result)
    {
        hardware.Update();
        foreach (var sensor in hardware.Sensors)
        {
            if (result.Count == 1024) { break; }
            var kind = sensor.SensorType.ToString();
            if (PortableSensorProtocol.Unit(kind) is null) { continue; }
            var value = sensor.Value is { } number ? (double?)number : null;
            result.Add(new(device, hardware.Name, kind, sensor.Name, sensor.Identifier.ToString(), value));
            // Nexalyt owns bounded history/statistics; discard the library's separate day-long history.
            sensor.ClearValues();
        }
        foreach (var child in hardware.SubHardware) { Collect(child, device, result); }
    }

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetDefaultDllDirectories(uint directoryFlags);
}

using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Reflection;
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
        var board = args is [_, _, "--acer-board"];
        if (board)
        {
            var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (version?.Contains("-rc.", StringComparison.Ordinal) != true) { return 2; }
            args = args[..2];
        }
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
            if (board) { return elevated ? await AcerBoardReader.RunAsync(parent, pipe, output).ConfigureAwait(false) : 3; }
            // No controller, network or PSU polling; never expose or call sensor Control setters.
            // Only explicitly elevated runs may open motherboard/SMBus access through installed PawnIO.
            var computer = new Computer();
            Task? initialization = null;
            try
            {
                var failedGroups = new List<string>(6);
                using var self = Process.GetCurrentProcess();
                long sequence = 0;
                PortableSensorFrame Frame(string status, PortableSensorValue[] sensors, string memory)
                {
                    self.Refresh();
                    return new(sequence++, Stopwatch.GetTimestamp(), (long)self.TotalProcessorTime.TotalMilliseconds,
                        self.PrivateMemorySize64, elevated, status, sensors) { MemoryStatus = memory };
                }
                try { computer.Open(); }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    await output.WriteLineAsync(JsonSerializer.Serialize(new { Error = error.GetType().Name })).ConfigureAwait(false);
                    return 4;
                }
                // Enable existing sources independently. A failed firmware/driver group must
                // not prevent unrelated CPU/GPU/memory sources from being sampled.
                (string Name, Action Enable)[] groups = [("Cpu", () => computer.IsCpuEnabled = true),
                        ("Gpu", () => computer.IsGpuEnabled = true),
                        ("Battery", () => computer.IsBatteryEnabled = true), ("Motherboard", () => computer.IsMotherboardEnabled = elevated),
                        ("Memory", () => computer.IsMemoryEnabled = elevated)];
                initialization = Task.Run(() => EnableGroups(groups, failedGroups));
                var startup = Stopwatch.GetTimestamp();
                while (!initialization.IsCompleted)
                {
                    if (parent.HasExited || !pipe.IsConnected || Stopwatch.GetElapsedTime(startup) > TimeSpan.FromSeconds(30)) { return 6; }
                    var progress = Frame("Starting", [], elevated ? "Starting" : "PermissionRequired");
                    if (progress.PrivateBytes > 192 * 1024 * 1024) { return 5; }
                    // Explicitly empty startup frames: never re-stamp an old sensor value
                    // while SMBus discovery is taking longer than the normal read interval.
                    await output.WriteLineAsync(JsonSerializer.Serialize(progress, PortableSensorProtocol.Json)).ConfigureAwait(false);
                    await Task.WhenAny(initialization, Task.Delay(1000)).ConfigureAwait(false);
                }
                await initialization.ConfigureAwait(false);
                var sampleNumber = 0;
                while (!parent.HasExited && pipe.IsConnected)
                {
                    var sensors = new List<PortableSensorValue>(256);
                    var partial = failedGroups.Count > 0;
                    var hardwareList = computer.Hardware;
                    var share = Math.Min(256, Math.Max(1, 1024 / Math.Max(1, hardwareList.Count)));
                    foreach (var hardware in hardwareList.Take(64))
                    {
                        var remaining = share;
                        Collect(hardware, hardware.Identifier.ToString(), sensors, ref remaining, ref partial, 0);
                    }
                    partial |= hardwareList.Count > 64 || sensors.Count >= 1024;
                    var normalized = PortableSensorProtocol.Normalize(sensors, out var normalizationPartial);
                    partial |= normalizationPartial;
                    var memoryStatus = !elevated ? "PermissionRequired" : sensors.Any(s => s.Device.StartsWith("/memory/dimm/", StringComparison.Ordinal) &&
                        s.Kind == "Temperature" && s.Id.EndsWith("/temperature/0", StringComparison.Ordinal) && s.Value is >= 0 and <= 125)
                        ? "ReadingsAvailable" : sampleNumber < 15 ? "Starting"
                        : sensors.Any(s => s.Device.StartsWith("/memory/dimm/", StringComparison.Ordinal)) ? "ModulesWithoutTemperature"
                        : RAMSPDToolkit.I2CSMBus.SMBusManager.RegisteredSMBuses.Count == 0 ? "BusUnavailable" : "NoModulesDetected";
                    var frame = Frame(partial ? "Partial" : "Ready", normalized, memoryStatus) with { FailedGroups = failedGroups.ToArray() };
                    sampleNumber++;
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
            // Never race Close against a native startup operation. If startup timed out,
            // exiting this owned process contains that background thread instead.
            finally { if (initialization is null || initialization.IsCompleted) { computer.Close(); } }
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
            ArgumentException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        { return 4; }
    }

    internal static void EnableGroups((string Name, Action Enable)[] groups, List<string> failed)
    {
        foreach (var group in groups)
        {
            // Storage health is owned by the existing collector's zero-access Windows
            // query. LHM SMART discovery can request raw-disk write access and trigger
            // Defender CFA sector protection. Never initialize it or allow an exclusion.
            if (group.Name is not ("Cpu" or "Gpu" or "Battery" or "Motherboard" or "Memory"))
            { failed.Add(group.Name); continue; }
            try { group.Enable(); }
            catch (Exception error) when (error is not OutOfMemoryException) { failed.Add(group.Name); }
        }
    }

    internal static void Collect(IHardware hardware, string device, List<PortableSensorValue> result, ref int remaining, ref bool partial, int depth)
    {
        if (depth > 8 || remaining == 0 || result.Count >= 1024) { partial = true; return; }
        try
        {
            hardware.Update();
            foreach (var sensor in hardware.Sensors.OrderBy(s => s.SensorType is SensorType.Temperature or SensorType.Power ? 0 : 1))
            {
                if (remaining == 0 || result.Count >= 1024) { partial = true; break; }
                try
                {
                    var kind = sensor.SensorType.ToString();
                    if (PortableSensorProtocol.Unit(kind) is null) { continue; }
                    var value = sensor.Value is { } number ? (double?)number : null;
                    result.Add(new(device, hardware.Name, kind, sensor.Name, sensor.Identifier.ToString(), value));
                    remaining--;
                    sensor.ClearValues();
                }
                catch (Exception error) when (error is not OutOfMemoryException) { partial = true; }
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException) { partial = true; }
        // A failed parent/child update omits its values; siblings still get a chance.
        foreach (var child in hardware.SubHardware.Take(64)) { Collect(child, device, result, ref remaining, ref partial, depth + 1); }
    }

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetDefaultDllDirectories(uint directoryFlags);
}

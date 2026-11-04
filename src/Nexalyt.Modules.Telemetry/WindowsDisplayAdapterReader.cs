// Owner-approved compile-only binding. No registration/activation: real GPU calls still require a combined Preview approval.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Nexalyt.Modules.Telemetry;

internal sealed class WindowsDisplayAdapterReader : IDisplayAdapterReader
{
    public DisplayAdapterRead Read(uint index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, (uint)Nexalyt.Contracts.GpuInventorySnapshot.MaximumAdapters);
        if (!OperatingSystem.IsWindows()) { return default; }
        var device = new DisplayDevice { Size = (uint)Marshal.SizeOf<DisplayDevice>() };
        if (EnumDisplayDevicesW(0, index, ref device, 0) == 0) { return default; }
        return Project(device);
    }

    // Pure bounded projection seam: tests supply the native-shaped bytes without calling Windows.
    private static DisplayAdapterRead Project(DisplayDevice device)
    {
        var text = new char[128]; var length = 0;
        while (length < text.Length && device.Description[length] != 0) { text[length] = (char)device.Description[length]; length++; }
        return new(true, new string(text, 0, length), device.Flags);
    }
    [InlineArray(32)] private struct Words32 { private ushort _element; }
    [InlineArray(128)] private struct Words128 { private ushort _element; }
    [InlineArray(256)] private struct Words256 { private ushort _element; }
    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayDevice
    {
        public uint Size;
        public Words32 DeviceName;
        public Words128 Description;
        public uint Flags;
        public Words256 Ignored; // Native DeviceID/DeviceKey fields are never decoded or included in returned data.
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int EnumDisplayDevicesW(nint device, uint index, ref DisplayDevice description, uint flags);
}

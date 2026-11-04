using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

// Compile-only in 01B: internal, no factory/registration, no static initializer or native calls on construction.
[SupportedOSPlatform("windows")]
internal sealed class WindowsSystemReader : IWindowsSystemReader
{
    public WindowsReadResult<CpuSnapshot> ReadCpu()
    {
        var groups = GetActiveProcessorGroupCount();
        if (groups == 0)
        {
            // This API documents zero failure, not a GetLastError contract.
            return new WindowsReadResult<CpuSnapshot>("ProcessorGroupQueryFailed");
        }

        if (groups != 1)
        {
            return new WindowsReadResult<CpuSnapshot>("ProcessorGroupScopeUnsupported");
        }

        if (GetSystemTimes(out var idle, out var kernel, out var user) == 0)
        {
            return new WindowsReadResult<CpuSnapshot>(LastError());
        }

        return new WindowsReadResult<CpuSnapshot>(value: new(
            new CpuCounters(idle.ToTicks(), kernel.ToTicks(), user.ToTicks()), groups));
    }

    public WindowsReadResult<PhysicalMemorySnapshot> ReadPhysicalMemory()
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref memory) == 0)
        {
            return new WindowsReadResult<PhysicalMemorySnapshot>(LastError());
        }

        return new WindowsReadResult<PhysicalMemorySnapshot>(value: new(memory.TotalPhysical, memory.AvailablePhysical));
    }

    public WindowsReadResult<BatterySnapshot> ReadBattery()
    {
        if (GetSystemPowerStatus(out var power) == 0)
        {
            return new WindowsReadResult<BatterySnapshot>(LastError());
        }

        return new WindowsReadResult<BatterySnapshot>(value: new(power.BatteryFlags, power.BatteryPercent, power.AcLineStatus));
    }

    private static string LastError()
    {
        var error = Marshal.GetLastPInvokeError();
        return error == 0 ? "NativeCallFailed" : "Win32Error" + error.ToString(CultureInfo.InvariantCulture);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FileTime
    {
        public uint Low;
        public uint High;

        public readonly ulong ToTicks() => ((ulong)High << 32) | Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlags;
        public byte BatteryPercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    // Win32 BOOL is a 32-bit int, WORD is ushort; no string/bool marshalling or native handles.
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int GlobalMemoryStatusEx(ref MemoryStatus memory);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int GetSystemPowerStatus(out PowerStatus power);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern ushort GetActiveProcessorGroupCount();
}

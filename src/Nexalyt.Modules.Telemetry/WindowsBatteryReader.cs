using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

// Reads the Windows battery class only. Device paths and battery tags stay in the owned worker.
internal static class WindowsBatteryReader
{
    private static readonly Guid BatteryInterface = new("72631E54-78A4-11D0-BCF7-00AA00B7B32A");
    private const string BatterySuffix = "#{72631e54-78a4-11d0-bcf7-00aa00b7b32a}";
    private const int MaximumDevices = 4;
    private const uint QueryTag = 0x294040, QueryInformation = 0x294044, QueryStatus = 0x29404C;

    internal static IReadOnlyList<GpuScalar> Capture(CancellationToken token)
    {
        var result = new List<GpuScalar>(MaximumDevices * 4);
        var id = BatteryInterface;
        var devices = SetupDiGetClassDevsW(ref id, 0, 0, 0x12); // PRESENT | DEVICEINTERFACE
        if (devices == -1) { return Missing(FailureReason()); }
        try
        {
            for (var index = 0; index < MaximumDevices; index++)
            {
                token.ThrowIfCancellationRequested();
                var data = new InterfaceData { Size = 32 };
                if (SetupDiEnumDeviceInterfaces(devices, 0, ref id, (uint)index, ref data) == 0)
                {
                    return result.Count > 0 ? result : Missing(Marshal.GetLastPInvokeError() == 259 ? "BatteryNotReported" : FailureReason());
                }
                var detail = new byte[1024];
                BinaryPrimitives.WriteUInt32LittleEndian(detail, 8); // SP_DEVICE_INTERFACE_DETAIL_DATA_W x64
                if (SetupDiGetDeviceInterfaceDetailW(devices, ref data, detail, (uint)detail.Length, out var bytes, 0) == 0 ||
                    bytes < 10 || bytes > detail.Length)
                { AddMissing(result, $"battery-{index:D2}", FailureReason()); continue; }

                var chars = MemoryMarshal.Cast<byte, char>(detail.AsSpan(4, (int)bytes - 4));
                var end = chars.IndexOf('\0');
                if (end < 1) { AddMissing(result, $"battery-{index:D2}", "BatteryReadFailed"); continue; }
                var path = chars[..end];
                if (!path.StartsWith(@"\\?\", StringComparison.Ordinal) || !path.EndsWith(BatterySuffix, StringComparison.OrdinalIgnoreCase) ||
                    path[4..].Contains('\\') || path.Contains('/') || path.Contains(':'))
                { AddMissing(result, $"battery-{index:D2}", "BatteryReadFailed"); continue; }

                using var battery = CreateFileW(path.ToString(), 0x80000000, 3, 0, 3, 0, 0); // GENERIC_READ, OPEN_EXISTING
                var alias = $"battery-{index:D2}";
                if (battery.IsInvalid) { AddMissing(result, alias, FailureReason()); continue; }
                ReadBattery(battery, alias, result, token);
            }
            return result.Count > 0 ? result : Missing("BatteryNotReported");
        }
        finally
        {
            _ = SetupDiDestroyDeviceInfoList(devices);
        }
    }

    private static void ReadBattery(SafeFileHandle battery, string alias, List<GpuScalar> readings, CancellationToken token)
    {
        // No waiting for absent tags. The isolated worker's read deadline also covers driver I/O.
        var tag = new byte[4];
        if (!Read(battery, QueryTag, new byte[4], tag, out var tagReason) || BinaryPrimitives.ReadUInt32LittleEndian(tag) == 0)
        { AddMissing(readings, alias, tagReason ?? "BatteryNotReported"); return; }

        token.ThrowIfCancellationRequested();
        var request = new byte[12]; // BatteryInformation, AtRate = 0
        tag.CopyTo(request, 0);
        var info = new byte[36];
        if (!Read(battery, QueryInformation, request, info, out var reason))
        { AddMissing(readings, alias, reason ?? "BatteryReadFailed"); return; }
        var capabilities = BinaryPrimitives.ReadUInt32LittleEndian(info);
        if ((capabilities & 0x80000000) == 0) { return; } // Only system batteries.

        token.ThrowIfCancellationRequested();
        var wait = new byte[20]; // BATTERY_WAIT_STATUS with zero timeout
        tag.CopyTo(wait, 0);
        var status = new byte[16];
        var hasStatus = Read(battery, QueryStatus, wait, status, out var statusReason);
        double? volts = hasStatus && BinaryPrimitives.ReadUInt32LittleEndian(status.AsSpan(8)) is > 0 and < 100_000 and var millivolts
            ? millivolts / 1000d : null;
        readings.Add(new(PerformanceCounterKind.BatteryVoltage, alias, volts, volts.HasValue ? null : statusReason ?? "BatteryNotReported"));

        var absolute = (capabilities & 0x40000000) == 0; // Relative counts are not mWh.
        var designed = Capacity(BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(12)), absolute);
        var full = Capacity(BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(16)), absolute);
        var wear = Wear(designed, full);
        readings.Add(new(PerformanceCounterKind.BatteryDesignCapacity, alias, designed, designed.HasValue ? null : "BatteryNotReported"));
        readings.Add(new(PerformanceCounterKind.BatteryFullCapacity, alias, full, full.HasValue ? null : "BatteryNotReported"));
        readings.Add(new(PerformanceCounterKind.BatteryWear, alias, wear, wear.HasValue ? null :
            full > designed ? "BatteryCapacityAboveDesign" : "BatteryNotReported"));
    }

    internal static double? Capacity(uint capacity, bool absolute) =>
        absolute && capacity is > 0 and <= 1_000_000 ? capacity : null;

    internal static double? Wear(double? design, double? full) =>
        design is > 0 && full is > 0 && full <= design ? (design.Value - full.Value) / design.Value * 100 : null;

    private static bool Read(SafeFileHandle battery, uint code, byte[] input, byte[] output, out string? reason)
    {
        var success = DeviceIoControl(battery, code, input, (uint)input.Length, output, (uint)output.Length, out var bytes, 0) != 0;
        reason = !success ? FailureReason() : bytes != output.Length ? "BatteryReadFailed" : null;
        return reason is null;
    }

    private static string FailureReason() => Marshal.GetLastPInvokeError() switch
    {
        2 or 433 => "BatteryNotReported",
        5 => "AccessDenied",
        _ => "BatteryReadFailed",
    };

    private static List<GpuScalar> Missing(string reason)
    {
        var list = new List<GpuScalar>(4);
        AddMissing(list, "battery-00", reason);
        return list;
    }

    private static void AddMissing(List<GpuScalar> readings, string alias, string reason)
    {
        readings.Add(new(PerformanceCounterKind.BatteryVoltage, alias, null, reason));
        readings.Add(new(PerformanceCounterKind.BatteryDesignCapacity, alias, null, reason));
        readings.Add(new(PerformanceCounterKind.BatteryFullCapacity, alias, null, reason));
        readings.Add(new(PerformanceCounterKind.BatteryWear, alias, null, reason));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InterfaceData
    {
        public uint Size;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public nuint Reserved;
    }

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SetupDiGetClassDevsW(ref Guid guid, nint enumerator, nint parent, uint flags);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SetupDiEnumDeviceInterfaces(nint devices, nint device, ref Guid guid, uint index, ref InterfaceData data);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SetupDiGetDeviceInterfaceDetailW(nint devices, ref InterfaceData data, [In, Out] byte[] detail,
        uint capacity, out uint bytes, nint device);

    [DllImport("setupapi.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SetupDiDestroyDeviceInfoList(nint devices);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFileW(string device, uint access, uint share, nint security, uint creation, uint flags, nint template);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DeviceIoControl(SafeFileHandle device, uint readCode, byte[] input, uint inputBytes,
        [Out] byte[] output, uint outputBytes, out uint bytes, nint overlapped);
}

using System.Buffers.Binary;
using System.Collections;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.CSharp.RuntimeBinder;
using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

// Only the opt-in collector worker constructs this reader. It never starts or configures another provider.
[SupportedOSPlatform("windows")]
internal sealed class CardEnvironmentReader : IDisposable
{
    private const string SensorQuery = "SELECT Name,Identifier,Parent,SensorType,Value FROM Sensor WHERE " +
        "(Parent='/intelcpu/0' AND Name='CPU Package' AND (SensorType='Power' OR SensorType='Temperature')) OR " +
        "(Parent LIKE '/memory/dimm/%' AND SensorType='Temperature')";
    private static readonly Devpropkey InstanceId = new(new("78c34fc8-104a-4aca-9ea4-524d52996e57"), 256);
    private static readonly Devpropkey PowerData = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 32);
    private static readonly UnicodeEncoding StrictUtf16 = new(false, false, true);
    private const int MaximumSensorRows = 96;
    private readonly List<string> _dimmAliases = new(16);
    private object? _services;
    private bool _thermalRetired;

    internal IReadOnlyList<GpuScalar> ReadThermals(CancellationToken token)
    {
        if (_thermalRetired) { return StabilizeDimms(MissingThermals("ExternalSensorSourceUnavailable")); }
        object? query = null;
        try
        {
            token.ThrowIfCancellationRequested();
            _services ??= ConnectLocal();
            if (_services is null)
            {
                _thermalRetired = true;
                return StabilizeDimms(MissingThermals("ExternalSensorSourceUnavailable"));
            }
            query = ((dynamic)_services).ExecQuery(SensorQuery, "WQL", 48); // ReturnImmediately | ForwardOnly.
            var rows = new List<(string Parent, string Name, string Id, string Type, double? Value)>();
            foreach (object sample in (IEnumerable)query)
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (rows.Count == MaximumSensorRows) { return MissingThermals("ExternalSensorDataInvalid"); }
                    dynamic item = sample;
                    rows.Add(((string)item.Parent, (string)item.Name, (string)item.Identifier, (string)item.SensorType, Numeric(item.Value)));
                }
                finally { Release(sample); }
            }
            return StabilizeDimms(ProjectThermals(rows));
        }
        catch (Exception error) when (error is COMException or InvalidCastException or RuntimeBinderException)
        {
            _thermalRetired = true;
            Dispose();
            return StabilizeDimms(MissingThermals("ExternalSensorSourceUnavailable"));
        }
        finally { Release(query); }
    }

    private ReadOnlyCollection<GpuScalar> StabilizeDimms(IReadOnlyList<GpuScalar> sensors)
    {
        var output = new List<GpuScalar>(18);
        foreach (var sensor in sensors)
        {
            if (sensor.Kind != PerformanceCounterKind.ExternalDimmTemperature) { output.Add(sensor); }
            else if (!_dimmAliases.Contains(sensor.Alias, StringComparer.Ordinal)) { _dimmAliases.Add(sensor.Alias); }
        }
        foreach (var alias in _dimmAliases)
        {
            var item = sensors.FirstOrDefault(sensor => sensor.Alias == alias);
            output.Add(item.Alias is null
                ? new(PerformanceCounterKind.ExternalDimmTemperature, alias, null, "ExternalSensorNotReported")
                : item);
        }
        return output.AsReadOnly();
    }

    private static object? ConnectLocal()
    {
        var locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
        if (locatorType is null) { return null; }
        var locator = Activator.CreateInstance(locatorType);
        try
        {
            return locator is null ? null : ((dynamic)locator).ConnectServer(".", @"root\LibreHardwareMonitor", "", "", "", "", 128);
        }
        finally { Release(locator); }
    }

    // Intel package values only; other board/VRM/ACPI and DIMM limit readings are excluded.
    internal static IReadOnlyList<GpuScalar> ProjectThermals(IReadOnlyList<(string Parent, string Name, string Id, string Type, double? Value)> rows)
    {
        if (rows.Count > MaximumSensorRows) { return MissingThermals("ExternalSensorDataInvalid"); }
        var values = new Dictionary<(PerformanceCounterKind Kind, string Alias), (double? Number, string? Reason)>();
        foreach (var row in rows)
        {
            if (row.Parent is null || row.Id is null) { continue; }
            if (row.Parent == "/intelcpu/0" && row.Name == "CPU Package")
            {
                if (row.Type == "Power" && row.Id == "/intelcpu/0/power/0")
                {
                    Add(PerformanceCounterKind.ExternalCpuPackagePower, "cpu-sensor-00", row.Value, 0, 1000);
                }
                else if (row.Type == "Temperature" && row.Id.StartsWith("/intelcpu/0/temperature/", StringComparison.Ordinal) &&
                    ParseIndex(row.Id.AsSpan("/intelcpu/0/temperature/".Length), 128, out _))
                {
                    Add(PerformanceCounterKind.ExternalCpuPackageTemperature, "cpu-sensor-00", row.Value, 1, 150);
                }
            }
            const string dimmPrefix = "/memory/dimm/";
            if (row.Type == "Temperature" && row.Parent.StartsWith(dimmPrefix, StringComparison.Ordinal) &&
                ParseIndex(row.Parent.AsSpan(dimmPrefix.Length), 16, out var index) &&
                row.Id == row.Parent + "/temperature/0")
            {
                Add(PerformanceCounterKind.ExternalDimmTemperature, $"dimm-{index:D2}", row.Value, 1, 125);
            }
        }
        AddMissingCpu(PerformanceCounterKind.ExternalCpuPackageTemperature);
        AddMissingCpu(PerformanceCounterKind.ExternalCpuPackagePower);
        return values.OrderBy(pair => pair.Key.Alias, StringComparer.Ordinal).ThenBy(pair => pair.Key.Kind)
            .Select(pair => new GpuScalar(pair.Key.Kind, pair.Key.Alias, pair.Value.Number, pair.Value.Reason)).ToArray();

        void Add(PerformanceCounterKind kind, string alias, double? number, int minimum, int maximum)
        {
            var valid = number is { } value && double.IsFinite(value) && value >= minimum && value <= maximum;
            if (!values.TryAdd((kind, alias), (valid ? number : null, valid ? null : "ExternalSensorDataInvalid")))
            {
                values[(kind, alias)] = (null, "ExternalSensorDataInvalid");
            }
        }
        void AddMissingCpu(PerformanceCounterKind kind) => values.TryAdd((kind, "cpu-sensor-00"), (null, "ExternalSensorNotReported"));
    }

    private static bool ParseIndex(ReadOnlySpan<char> text, int limit, out int index) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out index) && index >= 0 && index < limit;

    private static double? Numeric(object? value) => value switch { float value32 => value32, double value64 => value64, _ => null };

    private static GpuScalar[] MissingThermals(string reason) =>
    [
        new(PerformanceCounterKind.ExternalCpuPackageTemperature, "cpu-sensor-00", null, reason),
        new(PerformanceCounterKind.ExternalCpuPackagePower, "cpu-sensor-00", null, reason),
    ];

    internal static uint? ResolveAdapterNode(ReadOnlySpan<byte> luid)
    {
        if (luid.Length != 8 || luid.IndexOfAnyExcept((byte)0) < 0) { return null; }
        var path = new DisplayAdapterName
        {
            Type = 4,
            Size = (uint)Marshal.SizeOf<DisplayAdapterName>(),
            Path = string.Empty,
            LuidLow = BinaryPrimitives.ReadUInt32LittleEndian(luid),
            LuidHigh = BinaryPrimitives.ReadInt32LittleEndian(luid[4..]),
        };
        if (DisplayConfigGetDeviceInfo(ref path) != 0 || !path.Path.StartsWith(@"\\?\", StringComparison.Ordinal)) { return null; }
        var data = new byte[400]; // MAX_DEVICE_ID_LEN (200 UTF-16 code units).
        var length = (uint)data.Length;
        if (CM_Get_Device_Interface_PropertyW(path.Path, in InstanceId, out var type, data, ref length, 0) != 0 ||
            type != 0x12 || length is < 4 or > 400 || (length & 1) != 0 || data[length - 2] != 0 || data[length - 1] != 0)
        { return null; }
        string instance;
        try { instance = StrictUtf16.GetString(data.AsSpan(0, (int)length - 2)); }
        catch (DecoderFallbackException) { return null; }
        if (!instance.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase) || instance.Any(char.IsControl)) { return null; }
        return CM_Locate_DevNodeW(out var node, instance, 0) == 0 ? node : null;
    }

    internal static int? ReadPowerState(uint node)
    {
        var data = new byte[56];
        var size = (uint)data.Length;
        return CM_Get_DevNode_PropertyW(node, in PowerData, out var type, data, ref size, 0) == 0 &&
            type == 0x1003 && size == data.Length ? DecodePowerState(data) : null;
    }

    internal static int? DecodePowerState(ReadOnlySpan<byte> data)
    {
        if (data.Length != 56 || BinaryPrimitives.ReadUInt32LittleEndian(data) != data.Length) { return null; }
        var state = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
        return state is >= 1 and <= 4 ? state - 1 : null;
    }

    public void Dispose()
    {
        var services = _services;
        _services = null;
        Release(services);
    }

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) { Marshal.FinalReleaseComObject(value); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Devpropkey(Guid format, uint id)
    {
        public readonly Guid Format = format;
        public readonly uint Id = id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayAdapterName
    {
        public uint Type, Size, LuidLow;
        public int LuidHigh;
        public uint Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Path;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DisplayConfigGetDeviceInfo(ref DisplayAdapterName adapter);
    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint CM_Get_Device_Interface_PropertyW(string path, in Devpropkey key, out uint type, [Out] byte[] data, ref uint size, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint CM_Locate_DevNodeW(out uint node, string instance, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint CM_Get_DevNode_PropertyW(uint node, in Devpropkey key, out uint type, [Out] byte[] data, ref uint size, uint flags);
}

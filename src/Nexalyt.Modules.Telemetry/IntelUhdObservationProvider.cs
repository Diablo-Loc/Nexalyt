using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

// Separate optional host. x64 layouts verified with Intel's public header and the installed 1.0 loader.
[SupportedOSPlatform("windows")]
internal sealed class IntelUhdObservationProvider : IObservationProvider, IDisposable
{
    private const string LoaderHash = "BA498D9978F1ECF99838FC56C7421A22FC77DB61F3DBB9A1BB0C8BEB8A49A276";
    private const string DxCoreHash = "D8C3ACCBFF9CC78DF216038C79B52450EA01ABDFFB272D4606BEE664BFA7387F";
    private readonly TimeProvider _time;
    private readonly Guid _session = Guid.NewGuid();
    private readonly byte[] _telemetry = new byte[1024];
    private readonly FileStream? _loader;
    private nint _api, _adapter, _temperatureSensor;
    private bool _temperatureEnumerated;
    private string _temperatureSourceStatus = "IntelTelemetryUnsupported";
    private readonly ulong _luid;
    private (double Time, double Joules, long Tick)? _previous;
    private long _sequence;
    private readonly string _initialStatus;

    internal IntelUhdObservationProvider(WindowsNativeGpuApi dxcore, TimeProvider time)
    {
        _time = time;
        using (dxcore)
        {
            using var dx = HoldSystemLibrary("dxcore.dll", DxCoreHash);
            if (dx is null) { _initialStatus = "ReviewedLibraryUnavailable"; return; }
            dxcore.Initialize(CancellationToken.None);
            if (dxcore.UniqueIntelLuid is not { } luid) { _initialStatus = "AdapterNotMatched"; return; }
            _luid = luid;
        }

        _loader = HoldSystemLibrary("ControlLib.dll", LoaderHash);
        if (_loader is null) { _initialStatus = "ReviewedLibraryUnavailable"; return; }
        _initialStatus = "AdapterNotMatched";
        try
        {
            var init = new byte[36];
            BinaryPrimitives.WriteUInt32LittleEndian(init, (uint)init.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(init.AsSpan(8), 1u << 16);
            BinaryPrimitives.WriteUInt32LittleEndian(init.AsSpan(12), 1); // Level Zero telemetry.
            if (ctlInit(init, out _api) != 0 || _api == 0) { _initialStatus = "IntelTelemetryUnavailable"; return; }
            uint count = 0;
            if (ctlEnumerateDevices(_api, ref count, null) != 0 || count is < 1 or > 8)
            { _initialStatus = "IntelTelemetryUnavailable"; return; }
            var adapters = new nint[count];
            if (ctlEnumerateDevices(_api, ref count, adapters) != 0 || count > adapters.Length)
            { _initialStatus = "IntelTelemetryUnavailable"; return; }
            var identity = Marshal.AllocHGlobal(8);
            try
            {
                var properties = new byte[320];
                for (var index = 0; index < count; index++)
                {
                    if (adapters[index] == 0) { continue; }
                    Array.Clear(properties);
                    Marshal.WriteInt64(identity, 0);
                    BinaryPrimitives.WriteUInt32LittleEndian(properties, (uint)properties.Length);
                    BinaryPrimitives.WriteUInt64LittleEndian(properties.AsSpan(8), (ulong)(nuint)identity);
                    BinaryPrimitives.WriteUInt32LittleEndian(properties.AsSpan(16), 8);
                    if (ctlGetDeviceProperties(adapters[index], properties) != 0 ||
                        BinaryPrimitives.ReadUInt32LittleEndian(properties.AsSpan(16)) != 8 ||
                        BinaryPrimitives.ReadUInt32LittleEndian(properties.AsSpan(64)) != 0x8086 ||
                        (BinaryPrimitives.ReadUInt32LittleEndian(properties.AsSpan(188)) & 1) == 0 ||
                        unchecked((ulong)Marshal.ReadInt64(identity)) != _luid) { continue; }
                    if (_adapter != 0) { _adapter = 0; return; }
                    _adapter = adapters[index];
                }
            }
            finally { Marshal.FreeHGlobal(identity); }
        }
        catch (Exception failure) when (failure is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { _initialStatus = "IntelTelemetryUnavailable"; }
    }

    public string Id => CollectorProfile.IntelUhdProviderId;
    public IReadOnlyList<MetricCapability> Capabilities => CollectorProfile.IntelUhd.Capabilities;

    public ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var start = _time.GetTimestamp();
        double? frequency = null, power = null, temp = null;
        var clockReason = _initialStatus; var powerReason = _initialStatus; var tempReason = _initialStatus;
        long? interval = null;
        if (_adapter != 0)
        {
            Array.Clear(_telemetry);
            BinaryPrimitives.WriteUInt32LittleEndian(_telemetry, (uint)_telemetry.Length);
            if (ctlPowerTelemetryGet(_adapter, _telemetry) == 0)
            {
                frequency = ReadItem(80, 0, 10_000, out clockReason);
                temp = ReadItem(104, 5, 150, out tempReason);
                if (temp is <= 0) { temp = null; tempReason = "IntelTelemetryValueInvalid"; }
                var time = ReadItem(8, 7, double.MaxValue, out var timeReason);
                var energy = ReadItem(32, 6, double.MaxValue, out powerReason);
                if (time is { } t && energy is { } e)
                {
                    var tick = _time.GetTimestamp();
                    powerReason = "IntelTelemetryWarmup";
                    if (_previous is { } previous)
                    {
                        var seconds = t - previous.Time;
                        var delta = e - previous.Joules;
                        if (tick > previous.Tick && seconds is >= .25 and <= 5 && delta >= 0 && delta / seconds <= 1500)
                        { power = delta / seconds; interval = tick - previous.Tick; }
                        else { powerReason = "IntelTelemetryIntervalInvalid"; }
                    }
                    _previous = (t, e, tick);
                }
                else { _previous = null; if (time is null) { powerReason = timeReason; } }
            }
            else { _previous = null; clockReason = powerReason = tempReason = "IntelTelemetryReadFailed"; }
            if (temp is null) { temp = ReadDeviceTemperature(token, out tempReason); }
        }
        token.ThrowIfCancellationRequested();
        var end = _time.GetTimestamp();
        var utc = _time.GetUtcNow();
        var sequence = _sequence++;
        var alias = "intel-igpu-" + _luid.ToString("X16", CultureInfo.InvariantCulture);
        return ValueTask.FromResult<IReadOnlyList<MetricObservation>>(
            [Project(0, frequency, clockReason), Project(1, power, powerReason, interval), Project(2, temp, tempReason)]);

        MetricObservation Project(int index, double? value, string reason, long? elapsed = null)
        {
            var capability = Capabilities[index];
            return new(_session, alias, "intel-igcl-v1", capability, sequence, start, end, _time.TimestampFrequency, elapsed, 0,
                new(capability.MetricId, value, capability.Unit, utc, Id,
                    value is not null ? MeasurementQuality.Measured : MeasurementQuality.Unavailable, value is null ? reason : null));
        }
    }

    private double? ReadDeviceTemperature(CancellationToken token, out string reason)
    {
        reason = _temperatureSourceStatus;
        try
        {
            if (!_temperatureEnumerated)
            {
                _temperatureEnumerated = true;
                uint count = 0;
                var status = ctlEnumTemperatureSensors(_adapter, ref count, null);
                if (status != 0) { reason = _temperatureSourceStatus = "IntelTelemetryReadFailed"; return null; }
                if (count is 0 or > 4) { return null; }
                var sensors = new nint[count];
                if (ctlEnumTemperatureSensors(_adapter, ref count, sensors) != 0 || count > sensors.Length)
                { reason = _temperatureSourceStatus = "IntelTelemetryReadFailed"; return null; }
                foreach (var sensor in sensors.Take((int)count))
                {
                    token.ThrowIfCancellationRequested();
                    var properties = new TemperatureProperties { Size = 24 };
                    if (sensor == 0 || ctlTemperatureGetProperties(sensor, ref properties) != 0 ||
                        properties.Type != 1) { continue; } // Intel's GPU-only temperature.
                    if (_temperatureSensor != 0) { _temperatureSensor = 0; return null; }
                    _temperatureSensor = sensor;
                }
            }
            if (_temperatureSensor == 0) { return null; }
            if (ctlTemperatureGetState(_temperatureSensor, out var temperature) != 0)
            { reason = "IntelTelemetryReadFailed"; return null; }
            if (temperature is > 0 and <= 150) { return temperature; }
            reason = "IntelTelemetryValueInvalid";
            return null;
        }
        catch (EntryPointNotFoundException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TemperatureProperties
    {
        public uint Size;
        public byte Version;
        public uint Type;
        public double Maximum;
    }

    [DllImport("ControlLib.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint ctlEnumTemperatureSensors(nint adapter, ref uint count, [Out] nint[]? sensors);

    [DllImport("ControlLib.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint ctlTemperatureGetProperties(nint sensor, ref TemperatureProperties properties);

    [DllImport("ControlLib.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint ctlTemperatureGetState(nint sensor, out double temperature);

    private double? ReadItem(int offset, uint unit, double limit, out string reason)
    {
        var item = _telemetry.AsSpan(offset, 24);
        if (item[0] == 0) { reason = "IntelTelemetryUnsupported"; return null; }
        reason = "IntelTelemetryValueInvalid";
        if (item[0] != 1 || BinaryPrimitives.ReadUInt32LittleEndian(item[4..]) != unit ||
            BinaryPrimitives.ReadUInt32LittleEndian(item[8..]) != 9) { return null; }
        var value = BinaryPrimitives.ReadDoubleLittleEndian(item[16..]);
        return double.IsFinite(value) && value >= 0 && value <= limit ? value : null;
    }

    private static FileStream? HoldSystemLibrary(string name, string expected)
    {
        var path = Path.Combine(Environment.SystemDirectory, name);
        CollectorDeployment.RejectReparsePath(path);
        if (!File.Exists(path)) { return null; }
        var lease = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (lease.Length is > 0 and <= 64 * 1024 * 1024 &&
                CryptographicOperations.FixedTimeEquals(SHA256.HashData(lease), Convert.FromHexString(expected))) { return lease; }
        }
        catch { lease.Dispose(); throw; }
        lease.Dispose();
        return null;
    }

    public void Dispose()
    {
        try
        {
            if (_api != 0)
            {
                var api = _api; _api = 0; _adapter = 0;
                if (ctlClose(api) != 0) { throw new IOException("IntelTelemetryCleanupUnconfirmed"); }
            }
        }
        finally { _loader?.Dispose(); }
    }

    [DllImport("ControlLib.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint ctlInit([In, Out] byte[] args, out nint api);
    [DllImport("ControlLib.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint ctlEnumerateDevices(nint api, ref uint count, [Out] nint[]? adapters);
    [DllImport("ControlLib.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint ctlGetDeviceProperties(nint adapter, [In, Out] byte[] properties);
    [DllImport("ControlLib.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint ctlPowerTelemetryGet(nint adapter, [In, Out] byte[] telemetry);
    [DllImport("ControlLib.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint ctlClose(nint api);
}

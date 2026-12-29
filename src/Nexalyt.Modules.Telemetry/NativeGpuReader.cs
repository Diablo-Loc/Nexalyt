using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

internal readonly record struct GpuScalar(PerformanceCounterKind Kind, string Alias, double? Value, string? Reason = null, string? AdapterName = null, ulong? AdapterLuid = null, DateTimeOffset? TimestampUtc = null);
internal interface INativeGpuApi : IDisposable
{
    IReadOnlyList<GpuScalar> Read(CancellationToken token);
    IReadOnlyDictionary<ulong, string>? OverviewAdapterAliases => null;
}

// No independent polling. Called only by the owned source worker for its existing admitted read.
internal sealed class NativeGpuReader(INativeGpuApi api, TimeProvider time, MeasurementQuality sourceQuality) : IDisposable
{
    private bool _retired, _disposed;
    private int _busy;
    internal IReadOnlyDictionary<ulong, string>? OverviewAdapterAliases => api.OverviewAdapterAliases;
    internal PerformanceCounterSnapshot Capture(Guid session, string provider, long sequence, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) { throw new InvalidOperationException("GpuReadInProgress"); }
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (sourceQuality is not (MeasurementQuality.Measured or MeasurementQuality.Synthetic)) { throw new InvalidOperationException("GpuSourceQuality"); }
            var start = time.GetTimestamp();
            IReadOnlyList<GpuScalar> scalars = [];
            if (!_retired)
            {
                try { scalars = api.Read(token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception error) when (error is IOException or COMException or InvalidOperationException or ArgumentException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
                { _retired = true; }
            }
            token.ThrowIfCancellationRequested();
            if (scalars.Count > 163) { throw new InvalidDataException("GpuReadingLimit"); }
            var end = time.GetTimestamp(); var utc = time.GetUtcNow();
            if (start < 0 || end < start || time.TimestampFrequency <= 0) { throw new InvalidDataException("GpuClockInvalid"); }
            var readings = new List<PerformanceCounterReading>(scalars.Count);
            foreach (var raw in scalars)
            {
                if (!PerformanceCounterReading.IsNativeGpu(raw.Kind) && !PerformanceCounterReading.IsCardSensor(raw.Kind) &&
                    !PerformanceCounterReading.IsEnvironmentSensor(raw.Kind) && !PerformanceCounterReading.IsBatterySensor(raw.Kind)) { throw new InvalidDataException("GpuKindInvalid"); }
                var spec = PerformanceCounterReading.Specification(raw.Kind);
                var reason = raw.Reason is null or "GpuSensorUnsupported" or "GpuSensorAccessDenied" or "GpuSensorUnavailable" or "GpuDeviceRemoved" or "GpuValueInvalid" or "GpuPowerReferenceUnavailable" or
                    "GpuNvapiIntegrityRejected" or "GpuPciIdentityUnavailable" or "GpuNvapiInitializationFailed" or "GpuPciIdentityMismatch" or "GpuNvapiReadFailed" or "ExternalSensorSourceUnavailable" or "ExternalSensorNotReported" or "ExternalSensorDataInvalid" or "BatteryNotReported" or
                    "BatteryReadFailed" or "BatteryCapacityAboveDesign" or "AccessDenied"
                    ? raw.Reason : "GpuSensorUnavailable";
                var quality = raw.Value is not null ? sourceQuality : reason == "GpuValueInvalid" ? MeasurementQuality.Invalid : MeasurementQuality.Unavailable;
                var measuredAt = raw.TimestampUtc ?? utc;
                if (measuredAt > utc) { continue; }
                try { readings.Add(new(raw.Kind, raw.Alias, new(spec.Metric, raw.Value, spec.Unit, measuredAt, spec.Source, quality, reason), raw.AdapterName, raw.AdapterLuid)); }
                catch (ArgumentException) when (raw.Value is not null)
                { readings.Add(new(raw.Kind, raw.Alias, new(spec.Metric, null, spec.Unit, utc, spec.Source, MeasurementQuality.Invalid, "GpuValueInvalid"), raw.AdapterName)); }
            }
            return new(session, provider, sequence, start, end, time.TimestampFrequency, utc, sourceQuality, readings,
                readings.Count == 0 ? "GpuSourceUnavailable" : readings.Any(r => r.Measurement.Value is null) ? "GpuSourcePartialUnavailable" : null);
        }
        finally { Volatile.Write(ref _busy, 0); }
    }
    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) { throw new InvalidOperationException("GpuReadInProgress"); }
        try { if (!_disposed) { _disposed = true; api.Dispose(); } }
        finally { Volatile.Write(ref _busy, 0); }
    }
}

// System32-only read APIs, no setter, event registration, process query or driver installation.
// NVML device acquisition can wake/keep a dGPU awake;the explicit sensor profile must disclose/opt in.
[SupportedOSPlatform("windows")]
internal sealed class WindowsNativeGpuApi(bool enableNvidia, bool cardSensors = false, bool environmentSensors = false, bool mapOverviewAdapters = false,
    string? reviewedNvapiHash = null) : INativeGpuApi
{
    internal Action<WorkerReadStage>? ReadStage { get; set; }
    private readonly Dictionary<ulong, string> _overviewAdapterAliases = [];
    private readonly Dictionary<string, ulong> _intelLuids = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<ulong, string>? OverviewAdapterAliases => mapOverviewAdapters ? _overviewAdapterAliases : null;
    private IDxFactory? _factory;
    private IDxList? _list;
    private readonly List<(IDxAdapter Adapter, string Alias, string? Name, IntegratedRead? Reads, uint? Node)> _adapters = new(8);
    private readonly List<(nint Handle, string Alias, string? Error, uint? MaximumPower, string? Name)> _nvidia = new(8);
    private readonly byte[]? _processorInfo = cardSensors ? new byte[64 * 24] : null;
    private readonly CardEnvironmentReader? _environment = environmentSensors ? new() : null;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private sealed class IntegratedRead(int engines, bool sharedMemory)
    {
        internal ulong[] Previous { get; } = new ulong[engines];
        internal ulong[] Current { get; } = new ulong[engines];
        internal bool SharedMemory { get; } = sharedMemory;
        internal long? PreviousTick { get; set; }
    }
    private bool _opened, _nvmlOpened, _disposed;
    private readonly Dictionary<string, NvidiaExtendedThermals> _nvidiaThermals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _nvidiaThermalFailures = new(StringComparer.Ordinal);
    private bool _nvidiaThermalCleanupFailed;
    private GpuScalar[]? _battery;
    private long _batteryTick;

    public IReadOnlyList<GpuScalar> Read(CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); token.ThrowIfCancellationRequested();
        Initialize(token);
        ReadStage?.Invoke(WorkerReadStage.GpuAdapters);
        var result = new List<GpuScalar>(_adapters.Count * (cardSensors ? 5 : 3) + _nvidia.Count * NvidiaKinds.Length + (cardSensors ? 1 : 0));
        if (_processorInfo is { } processorInfo)
        {
            Add(result, PerformanceCounterKind.WindowsCpuReportedClock, "cpu-clock-00", ReadProcessorClock(processorInfo));
        }
        foreach (var (adapter, alias, name, reads, node) in _adapters)
        {
            token.ThrowIfCancellationRequested();
            if (!adapter.IsValid())
            {
                Add(result, PerformanceCounterKind.WindowsGpuDedicatedCapacity, alias, null, "GpuDeviceRemoved");
                Add(result, PerformanceCounterKind.WindowsGpuSharedMaximum, alias, null, "GpuDeviceRemoved");
                Add(result, PerformanceCounterKind.WindowsGpuIntegratedRole, alias, null, "GpuDeviceRemoved", name);
                if (reads is not null) { reads.PreviousTick = null; }
                continue;
            }
            var capacity = Property(adapter, 7, 8); var shared = Property(adapter, 9, 8);
            var hardware = Property(adapter, 11, 1); var integrated = Property(adapter, 12, 1);
            Add(result, PerformanceCounterKind.WindowsGpuDedicatedCapacity, alias, capacity is null ? null : BinaryPrimitives.ReadUInt64LittleEndian(capacity));
            Add(result, PerformanceCounterKind.WindowsGpuSharedMaximum, alias, shared is null ? null : BinaryPrimitives.ReadUInt64LittleEndian(shared));
            var role = hardware is [1] && integrated is [0 or 1] ? (byte?)integrated[0] : null;
            result.Add(new(PerformanceCounterKind.WindowsGpuIntegratedRole, alias, role,
                role is null ? "GpuSensorUnsupported" : null, name, role.HasValue ? AdapterLuid(alias) : null));
            if (reads is not null && role == 1) { ReadIntegrated(adapter, alias, reads, result, token); }
            if (_environment is not null)
            {
                Add(result, PerformanceCounterKind.WindowsGpuPowerState, alias,
                    node is { } id ? CardEnvironmentReader.ReadPowerState(id) : null);
            }
        }
        ReadStage?.Invoke(WorkerReadStage.NvidiaSensors);
        // Some mobile drivers return a successful but stale first sample after
        // an idle interval. A clock query initiates refresh. Discard its value
        // and share one cancellable settling interval across all adapters.
        var primed = false;
        foreach (var entry in _nvidia)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Handle != 0 && nvmlDeviceGetClockInfo(entry.Handle, 0, out _) == 0) { primed = true; }
        }
        if (primed && token.WaitHandle.WaitOne(35)) { token.ThrowIfCancellationRequested(); }
        foreach (var (device, alias, unavailable, maximumPower, name) in _nvidia)
        {
            token.ThrowIfCancellationRequested();
            if (device == 0)
            {
                foreach (var kind in NvidiaKinds) { Add(result, kind, alias, null, unavailable); }
                if (mapOverviewAdapters)
                {
                    Add(result, PerformanceCounterKind.NvidiaMemoryTemperature, alias, null, unavailable);
                    Add(result, PerformanceCounterKind.NvidiaFanRpm, alias, null, unavailable);
                }
                continue;
            }
            var firstScalar = result.Count;
            ReadFramebuffer(device, alias, result);
            var coreTemperature = ReadCoreTemperature(device, alias);
            var mappedThermals = _nvidiaThermals.GetValueOrDefault(alias);
            var coreFallback = coreTemperature.Value is null ? mappedThermals?.TryReadCore(alias) : null;
            result.Add(coreFallback ?? (coreTemperature.Value is not null ? coreTemperature : coreTemperature with
                { Reason = mappedThermals?.CoreFailure ?? _nvidiaThermalFailures.GetValueOrDefault(alias) ?? coreTemperature.Reason }));
            var status = nvmlDeviceGetClockInfo(device, 0, out var core);
            Add(result, PerformanceCounterKind.NvidiaCoreClock, alias, status == 0 ? core : null, Reason(status));
            status = nvmlDeviceGetClockInfo(device, 2, out var clock);
            Add(result, PerformanceCounterKind.NvidiaMemoryClock, alias, status == 0 ? clock : null, Reason(status));
            if (maximumPower is { } upperBound)
            {
                status = nvmlDeviceGetPowerUsage(device, out var power);
                result.Add(PowerReading(alias, status, power, upperBound));
            }
            else
            {
                result.Add(PowerReading(alias, 0, 0, null));
            }
            status = nvmlDeviceGetUtilizationRates(device, out var utilization);
            Add(result, PerformanceCounterKind.NvidiaUtilization, alias, status == 0 ? utilization.Gpu : null, Reason(status), name);
            Add(result, PerformanceCounterKind.NvidiaMemoryActivity, alias, status == 0 ? utilization.Memory : null, Reason(status));
            if (mapOverviewAdapters)
            {
                if (mappedThermals is { } thermals)
                {
                    var (hotspot, junction) = thermals.Read(alias);
                    result.Add(hotspot);
                    result.Add(thermals.ReadVoltage(alias));
                    result.Add(junction.Value.HasValue ? junction : ReadMemoryTemperature(device, alias));
                }
                else
                {
                    result.Add(ReadMemoryTemperature(device, alias));
                }
                result.Add(ReadFanMaximum(device, alias, token));
            }
            // PCI-qualified NVAPI handle -> OS LUID -> currently valid DXCore adapter, never a name join.
            var sourceLuid = mappedThermals?.ReadAdapterLuid();
            if (sourceLuid is { } identity && _overviewAdapterAliases.TryGetValue(identity, out var dxAlias) &&
                !string.IsNullOrEmpty(dxAlias) && _adapters.Count(a => a.Alias == dxAlias && a.Adapter.IsValid()) == 1)
            {
                for (var i = firstScalar; i < result.Count; i++) { result[i] = result[i] with { AdapterLuid = identity }; }
            }
        }
        ReadStage?.Invoke(WorkerReadStage.EnvironmentThermals);
        if (_environment is not null) { result.AddRange(_environment.ReadThermals(token)); }
        if (cardSensors && mapOverviewAdapters)
        {
            ReadStage?.Invoke(WorkerReadStage.Battery);
            var tick = Environment.TickCount64;
            if (_battery is null || BatterySampleNeedsRefresh(tick - _batteryTick))
            {
                var capture = WindowsBatteryReader.Capture(token);
                var timestamp = DateTimeOffset.UtcNow;
                _battery = capture.Select(item => item with { TimestampUtc = timestamp }).ToArray();
                _batteryTick = tick;
            }
            result.AddRange(_battery);
        }
        token.ThrowIfCancellationRequested(); return result.AsReadOnly();
    }
    internal void Initialize(CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); token.ThrowIfCancellationRequested();
        if (!_opened) { _opened = true; OpenWindows(token); if (enableNvidia) { OpenNvidia(token); } }
    }
    private static readonly PerformanceCounterKind[] NvidiaKinds =
    [
        PerformanceCounterKind.NvidiaMemoryTotal, PerformanceCounterKind.NvidiaMemoryUsed, PerformanceCounterKind.NvidiaTemperature,
        PerformanceCounterKind.NvidiaCoreClock, PerformanceCounterKind.NvidiaMemoryClock, PerformanceCounterKind.NvidiaPower, PerformanceCounterKind.NvidiaUtilization,
        PerformanceCounterKind.NvidiaMemoryActivity
    ];
    private static void Add(List<GpuScalar> result, PerformanceCounterKind kind, string alias, double? value, string? reason = null, string? adapterName = null) =>
        result.Add(new(kind, alias, value, reason ?? (value is null ? "GpuSensorUnsupported" : null), adapterName));
    private bool _legacyMemoryOnly;
    private const uint MemoryVersion = 40u | (2u << 24);

    [StructLayout(LayoutKind.Sequential)]
    private struct NvMemoryV2
    {
        public uint Version;
        public ulong Total, Reserved, Free, Used;
    }

    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint nvmlDeviceGetMemoryInfo_v2(nint device, ref NvMemoryV2 memory);

    internal static ulong? ActiveFramebufferBytes(ulong total, ulong reserved, ulong free, ulong used)
    {
        // NVML documents inclusive used bytes. Some WDDM drivers report
        // allocations separately. Require one complete accounting identity.
        if (total is 0 or > 9_007_199_254_740_991UL || free > total || reserved > total - free) { return null; }
        var allocated = total - free - reserved;
        return used == total - free || used == allocated ? allocated : null;
    }

    private void ReadFramebuffer(nint device, string alias, List<GpuScalar> result)
    {
        if (!_legacyMemoryOnly)
        {
            try
            {
                var memory = new NvMemoryV2 { Version = MemoryVersion };
                var status = nvmlDeviceGetMemoryInfo_v2(device, ref memory);
                if (status == 0)
                {
                    var valid = memory.Version == MemoryVersion && memory.Total is > 0 and <= 9_007_199_254_740_991UL;
                    var active = valid ? ActiveFramebufferBytes(memory.Total, memory.Reserved, memory.Free, memory.Used) : null;
                    Add(result, PerformanceCounterKind.NvidiaMemoryTotal, alias, valid ? memory.Total : null, valid ? null : "GpuValueInvalid");
                    Add(result, PerformanceCounterKind.NvidiaMemoryUsed, alias, active, active.HasValue ? null : "GpuValueInvalid");
                    return;
                }
                if (status is not (3 or 13 or 25)) // unsupported, function not found, argument version mismatch
                {
                    Add(result, PerformanceCounterKind.NvidiaMemoryTotal, alias, null, Reason(status));
                    Add(result, PerformanceCounterKind.NvidiaMemoryUsed, alias, null, Reason(status));
                    return;
                }
            }
            catch (EntryPointNotFoundException) { _legacyMemoryOnly = true; }
        }
        var legacyStatus = nvmlDeviceGetMemoryInfo(device, out var legacy);
        Add(result, PerformanceCounterKind.NvidiaMemoryTotal, alias, legacyStatus == 0 ? legacy.Total : null, Reason(legacyStatus));
        Add(result, PerformanceCounterKind.NvidiaMemoryUsed, alias,
            legacyStatus == 0 && legacy.Used <= legacy.Total ? legacy.Used : null,
            legacyStatus == 0 && legacy.Used > legacy.Total ? "GpuValueInvalid" : Reason(legacyStatus));
    }

    private static GpuScalar ReadCoreTemperature(nint device, string alias)
    {
        try
        {
            var field = new NvFieldValue { FieldId = 308 }; // NVML_FI_DEV_GPU_TEMP, double in Celsius
            var status = nvmlDeviceGetFieldValues(device, 1, ref field);
            if (status == 0 && field.Status == 0 && field.FieldId == 308 && field.ScopeId == 0 && field.ValueType == 0)
            {
                var precise = PreciseCoreTemperature(alias, field.Timestamp, BitConverter.Int64BitsToDouble((long)field.Value), DateTimeOffset.UtcNow);
                if (precise.HasValue) { return precise.Value; }
            }
        }
        catch (EntryPointNotFoundException) { }
        var legacyStatus = nvmlDeviceGetTemperature(device, 0, out var degrees);
        return TemperatureReading(alias, legacyStatus, degrees);
    }

    internal static GpuScalar? PreciseCoreTemperature(string alias, long microseconds, double degrees, DateTimeOffset now)
    {
        var end = (now.UtcTicks - DateTimeOffset.UnixEpoch.Ticks) / 10;
        if (microseconds <= 0 || microseconds > end || microseconds < end - 2_000_000 || degrees is not (> 0 and <= 150)) { return null; }
        return new GpuScalar(PerformanceCounterKind.NvidiaTemperature, alias, degrees,
            TimestampUtc: DateTimeOffset.UnixEpoch.AddTicks(microseconds * 10));
    }

    internal static GpuScalar TemperatureReading(string alias, uint status, uint degrees)
    {
        // This ambient-cooled Preview treats the observed successful zero as suspect.
        if (status != 0) { return new(PerformanceCounterKind.NvidiaTemperature, alias, null, Reason(status)); }
        return degrees is > 0 and <= 150
            ? new(PerformanceCounterKind.NvidiaTemperature, alias, degrees)
            : new(PerformanceCounterKind.NvidiaTemperature, alias, null, "GpuValueInvalid");
    }

    internal static GpuScalar PowerReading(string alias, uint status, uint milliwatts, uint? maximumPower)
    {
        if (status != 0) { return new(PerformanceCounterKind.NvidiaPower, alias, null, Reason(status)); }
        if (maximumPower is null)
        {
            return new(PerformanceCounterKind.NvidiaPower, alias, null, "GpuPowerReferenceUnavailable");
        }

        // Allow transient overshoot. This is a data quality check, not an enforced power limit.
        return (ulong)milliwatts * 4 <= (ulong)maximumPower.Value * 5 && milliwatts <= 1_500_000
            ? new(PerformanceCounterKind.NvidiaPower, alias, milliwatts / 1000d)
            : new(PerformanceCounterKind.NvidiaPower, alias, null, "GpuValueInvalid");
    }

    // IPC rejects readings older than five seconds. Leave room for the two-second read deadline.
    internal static bool BatterySampleNeedsRefresh(long ageMilliseconds) => ageMilliseconds is < 0 or >= 2_000;

    private static GpuScalar ReadMemoryTemperature(nint device, string alias)
    {
        var thermal = ReadMemoryThermalSensor(device, alias);
        if (thermal.Value is not null) { return thermal; }
        try
        {
            var field = new NvFieldValue { FieldId = 82 }; // NVML_FI_DEV_MEMORY_TEMP
            var status = nvmlDeviceGetFieldValues(device, 1, ref field);
            if (status != 0 || field.Status != 0) { return thermal with { Reason = Reason(status != 0 ? status : field.Status) }; }
            var now = DateTimeOffset.UtcNow;
            var nowMicroseconds = (now.Ticks - DateTimeOffset.UnixEpoch.Ticks) / 10;
            if (field.FieldId != 82 || field.Timestamp < nowMicroseconds - 2_000_000 || field.Timestamp > nowMicroseconds)
            { return thermal with { Reason = "GpuSensorUnavailable" }; }
            var temp = field.ValueType switch
            {
                0 => BitConverter.Int64BitsToDouble((long)field.Value),
                1 or 2 => (uint)field.Value,
                3 => field.Value,
                4 => (long)field.Value,
                5 => (int)field.Value,
                _ => double.NaN,
            };
            return temp is > 0 and <= 150
                ? thermal with { Value = temp, Reason = null, TimestampUtc = DateTimeOffset.UnixEpoch.AddTicks(field.Timestamp * 10) }
                : thermal with { Reason = "GpuValueInvalid" };
        }
        catch (EntryPointNotFoundException) { return thermal; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvFieldValue
    {
        public uint FieldId, ScopeId;
        public long Timestamp, Latency;
        public uint ValueType, Status;
        public ulong Value;
    }

    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint nvmlDeviceGetFieldValues(nint device, int count, ref NvFieldValue field);

    private static GpuScalar ReadMemoryThermalSensor(nint device, string alias)
    {
        const PerformanceCounterKind kind = PerformanceCounterKind.NvidiaMemoryTemperature;
        try
        {
            int? hottest = null;
            for (uint index = 0; index < 3; index++)
            {
                var status = nvmlDeviceGetThermalSettings(device, index, out var thermal);
                if (status == 2 && index > 0) { break; } // No further sensor at that index.
                if (status != 0) { return new(kind, alias, null, Reason(status)); }
                if (thermal.Count > 3) { return new(kind, alias, null, "GpuValueInvalid"); }
                for (var item = 0; item < thermal.Count; item++)
                {
                    var sensor = item switch { 0 => thermal.First, 1 => thermal.Second, _ => thermal.Third };
                    if (sensor.Target != 2) { continue; } // NVIDIA memory target
                    if (sensor.Current is <= 0 or > 150) { return new(kind, alias, null, "GpuValueInvalid"); }
                    hottest = Math.Max(hottest ?? sensor.Current, sensor.Current);
                }
                if (thermal.Count is 0 or 3) { break; }
            }
            return hottest is { } degrees ? new(kind, alias, degrees) : new(kind, alias, null, "GpuSensorUnsupported");
        }
        catch (EntryPointNotFoundException) { return new(kind, alias, null, "GpuSensorUnsupported"); }
    }

    private static GpuScalar ReadFanMaximum(nint device, string alias, CancellationToken token)
    {
        const PerformanceCounterKind kind = PerformanceCounterKind.NvidiaFanRpm;
        try
        {
            var status = nvmlDeviceGetNumFans(device, out var fans);
            if (status != 0) { return new(kind, alias, null, Reason(status)); }
            if (fans == 0) { return new(kind, alias, null, "GpuSensorUnsupported"); }
            if (fans > 4) { return new(kind, alias, null, "GpuValueInvalid"); }
            uint maximum = 0;
            for (uint index = 0; index < fans; index++)
            {
                token.ThrowIfCancellationRequested();
                var fan = new NvFan { Version = 12u | (1u << 24), Fan = index };
                status = nvmlDeviceGetFanSpeedRPM(device, ref fan);
                if (status != 0) { return new(kind, alias, null, Reason(status)); }
                if (fan.Speed > 50_000) { return new(kind, alias, null, "GpuValueInvalid"); }
                maximum = Math.Max(maximum, fan.Speed);
            }
            return new(kind, alias, maximum);
        }
        catch (EntryPointNotFoundException) { return new(kind, alias, null, "GpuSensorUnsupported"); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvThermalSensor
    {
        public int Controller, DefaultMinimum, DefaultMaximum, Current, Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvThermal
    {
        public uint Count;
        public NvThermalSensor First, Second, Third;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvFan
    {
        public uint Version, Fan, Speed;
    }

    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint nvmlDeviceGetThermalSettings(nint device, uint sensorIndex, out NvThermal settings);

    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint nvmlDeviceGetNumFans(nint device, out uint fans);

    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint nvmlDeviceGetFanSpeedRPM(nint device, ref NvFan fan);

    private static uint? ReadMaximumPower(nint device)
    {
        try
        {
            return nvmlDeviceGetPowerManagementLimitConstraints(device, out var minimum, out var maximum) == 0 &&
                maximum is >= 1000 and <= 1_500_000 && minimum <= maximum
                ? maximum : null;
        }
        catch (EntryPointNotFoundException) { return null; }
    }

    private static string? Reason(uint status) => status switch
    { 0 => null, 3 => "GpuSensorUnsupported", 4 => "GpuSensorAccessDenied", 15 => "GpuDeviceRemoved", _ => "GpuSensorUnavailable" };

    private void OpenWindows(CancellationToken token)
    {
        try
        {
            var factoryId = typeof(IDxFactory).GUID;
            if (DXCoreCreateAdapterFactory(in factoryId, out _factory) < 0) { return; }
            var listId = typeof(IDxList).GUID;
            var d3d11Graphics = new Guid("8c47866b-7583-450d-f0f0-6bada895af4b");
            var d3d12Graphics = new Guid("0c9ece4d-2f6e-4f01-8c96-e89e331b47b1");
            var status = _factory.CreateAdapterList(1, [mapOverviewAdapters ? d3d12Graphics : d3d11Graphics], in listId, out _list);
            if (mapOverviewAdapters && (status < 0 || _list.GetAdapterCount() == 0))
            {
                if (_list is not null) { Marshal.FinalReleaseComObject(_list); _list = null; }
                status = _factory.CreateAdapterList(1, [d3d11Graphics], in listId, out _list);
            }
            if (status < 0) { return; }
            var count = _list.GetAdapterCount(); if (count > 8) { throw new InvalidDataException("GpuAdapterLimit"); }
            var adapterId = typeof(IDxAdapter).GUID;
            for (uint index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested(); IDxAdapter? adapter = null;
                try
                {
                    Marshal.ThrowExceptionForHR(_list.GetAdapter(index, in adapterId, out adapter));
                    if (!adapter.IsValid() || Property(adapter, 11, 1) is [0]) { continue; }
                    var name = cardSensors ? ReadDxName(adapter) : null;
                    var reads = cardSensors && Property(adapter, 11, 1) is [1] && Property(adapter, 12, 1) is [1]
                        ? PrepareIntegrated(adapter) : null;
                    var node = _environment is not null && Property(adapter, 0, 8) is { } luid
                        ? CardEnvironmentReader.ResolveAdapterNode(luid) : null;
                    var alias = "dxcore-gpu-" + index.ToString("D2", CultureInfo.InvariantCulture);
                    var physical = mapOverviewAdapters ? Property(adapter, 15, 4) : null;
                    if (mapOverviewAdapters && Property(adapter, 11, 1) is [1] &&
                        (physical is null || BinaryPrimitives.ReadUInt32LittleEndian(physical) == 1) &&
                        Property(adapter, 0, 8) is { } identity)
                    {
                        // Equal LUIDs are ambiguous. Once ambiguous, keep the entry unusable for the whole session.
                        var key = BinaryPrimitives.ReadUInt64LittleEndian(identity);
                        if (!_overviewAdapterAliases.TryAdd(key, alias)) { _overviewAdapterAliases[key] = string.Empty; }
                        if (key != 0 && Property(adapter, 12, 1) is [1] && Property(adapter, 3, 16) is { } hardware &&
                            BinaryPrimitives.ReadUInt32LittleEndian(hardware) == 0x8086)
                        { _intelLuids.Add(alias, key); }
                    }
                    _adapters.Add((adapter, alias, name, reads, node));
                    adapter = null;
                }
                finally { if (adapter is not null) { Marshal.FinalReleaseComObject(adapter); } }
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
    }
    internal ulong? UniqueIntelLuid
    {
        get
        {
            ulong? match = null;
            foreach (var (adapter, alias, _, _, _) in _adapters)
            {
                if (!adapter.IsValid() || IntelLuid(alias) is not { } luid) { continue; }
                if (match is not null) { return null; }
                match = luid;
            }
            return match;
        }
    }

    private ulong? AdapterLuid(string alias)
    {
        var matches = _overviewAdapterAliases.Where(p => p.Key != 0 && p.Value == alias).Select(p => p.Key).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private ulong? IntelLuid(string alias) => _intelLuids.TryGetValue(alias, out var key) &&
        _overviewAdapterAliases.GetValueOrDefault(key) == alias ? key : null;

    private void OpenNvidia(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            if (nvmlInitWithFlags(0) != 0) { return; } // Standard lazy init;never FORCE_INIT.
            _nvmlOpened = true;
            if (nvmlDeviceGetCount_v2(out var count) != 0) { return; }
            if (count > 8) { throw new InvalidDataException("GpuAdapterLimit"); }
            for (uint index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested();
                var status = nvmlDeviceGetHandleByIndex_v2(index, out var device);
                var maximumPower = status == 0 && device != 0 ? ReadMaximumPower(device) : null;
                var name = cardSensors && status == 0 && device != 0 ? ReadNvidiaName(device) : null;
                _nvidia.Add((status == 0 ? device : 0, "nvml-gpu-" + index.ToString("D2", CultureInfo.InvariantCulture), Reason(status), maximumPower, name));
                if (mapOverviewAdapters && status == 0 && device != 0)
                {
                    var thermals = NvidiaExtendedThermals.TryOpen(device, reviewedNvapiHash, token, out var cleanupFailed, out var failure);
                    _nvidiaThermalCleanupFailed |= cleanupFailed;
                    if (thermals is not null) { _nvidiaThermals.Add(_nvidia[^1].Alias, thermals); }
                    else { _nvidiaThermalFailures[_nvidia[^1].Alias] = failure; }
                }
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
    }
    private static string? ReadDxName(IDxAdapter adapter)
    {
        const uint driverDescription = 2;
        if (!adapter.IsPropertySupported(driverDescription) || adapter.GetPropertySize(driverDescription, out var size) < 0 ||
            size is < 2 or > 384) { return null; }
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            var bytes = new byte[(int)size];
            Marshal.Copy(bytes, 0, buffer, bytes.Length);
            if (adapter.GetProperty(driverDescription, size, buffer) < 0) { return null; }
            Marshal.Copy(buffer, bytes, 0, bytes.Length);
            return DecodeAdapterName(bytes);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static string? ReadNvidiaName(nint device)
    {
        var bytes = new byte[96];
        try { return nvmlDeviceGetName(device, bytes, (uint)bytes.Length) == 0 ? DecodeAdapterName(bytes) : null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    internal static string? DecodeAdapterName(ReadOnlySpan<byte> bytes)
    {
        var zero = bytes.IndexOf((byte)0);
        if (zero < 1) { return null; }
        try
        {
            var name = StrictUtf8.GetString(bytes[..zero]).Trim();
            return PerformanceCounterReading.IsAdapterNameSafe(name) ? name : null;
        }
        catch (DecoderFallbackException) { return null; }
    }

    private static uint? ReadProcessorClock(byte[] bytes)
    {
        if (Environment.ProcessorCount > 64) { return null; }
        Array.Clear(bytes);
        try { return CallNtPowerInformation(11, 0, 0, bytes, (uint)bytes.Length) == 0 ? DecodeProcessorClock(bytes) : null; }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return null; }
    }

    internal static uint? DecodeProcessorClock(ReadOnlySpan<byte> bytes)
    {
        const int recordSize = 24;
        if (bytes.Length == 0 || bytes.Length % recordSize != 0 || bytes.Length > 64 * recordSize) { return null; }
        var max = 0u;
        var firstUnused = false;
        for (var index = 0; index < bytes.Length / recordSize; index++)
        {
            var row = bytes.Slice(index * recordSize, recordSize);
            if (row.IndexOfAnyExcept((byte)0) < 0) { firstUnused = true; continue; }
            if (firstUnused || BinaryPrimitives.ReadUInt32LittleEndian(row) != (uint)index) { return null; }
            var frequency = BinaryPrimitives.ReadUInt32LittleEndian(row[8..]);
            if (frequency is 0 or > 20_000) { return null; }
            max = Math.Max(max, frequency);
        }
        return max == 0 ? null : max;
    }

    private static IntegratedRead? PrepareIntegrated(IDxAdapter adapter)
    {
        // Query a physical index only after the driver has confirmed this logical adapter has exactly one.
        if (Property(adapter, 15, 4) is not { } physical || BinaryPrimitives.ReadUInt32LittleEndian(physical) != 1) { return null; }
        var shared = adapter.IsQueryStateSupported(2);
        var engines = 0u;
        if (adapter.IsQueryStateSupported(4) && adapter is IDxAdapter1 extended && adapter.IsPropertySupported(16))
        {
            uint physicalIndex = 0;
            if (extended.GetPropertyWithInput(16, 4, in physicalIndex, 4, out var count) >= 0 && count is >= 1 and <= 16) { engines = count; }
        }
        return shared || engines != 0 ? new((int)engines, shared) : null;
    }

    private static void ReadIntegrated(IDxAdapter adapter, string alias, IntegratedRead reads, List<GpuScalar> result, CancellationToken token)
    {
        var buffer = Marshal.AllocHGlobal(32);
        try
        {
            var output = buffer + 8;
            Marshal.WriteInt32(buffer, 0);
            if (reads.SharedMemory)
            {
                Marshal.WriteInt32(buffer, 4, 1); // Shared; the 16-byte output is committed, resident.
                Marshal.WriteInt64(output, 0); Marshal.WriteInt64(output, 8, 0);
                var status = adapter.QueryState(2, 8, buffer, 16, output);
                var resident = status >= 0 ? Marshal.ReadInt64(output, 8) : -1;
                Add(result, PerformanceCounterKind.WindowsGpuSharedResident, alias, resident < 0 ? null : resident);
            }
            if (reads.Current.Length == 0) { return; }
            var tick = Stopwatch.GetTimestamp();
            for (var index = 0; index < reads.Current.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                Marshal.WriteInt32(buffer, 4, index);
                Marshal.WriteInt64(output, 0); Marshal.WriteInt64(output, 8, 0);
                if (adapter.QueryState(4, 8, buffer, 16, output) < 0) { reads.PreviousTick = null; return; }
                reads.Current[index] = unchecked((ulong)Marshal.ReadInt64(output));
            }
            var load = reads.PreviousTick is { } previous && tick > previous
                ? CalculateEngineLoad(reads.Previous, reads.Current, Stopwatch.GetElapsedTime(previous, tick).TotalMicroseconds) : null;
            reads.Current.CopyTo(reads.Previous, 0);
            reads.PreviousTick = tick;
            Add(result, PerformanceCounterKind.WindowsGpuEngineLoad, alias, load);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    internal static double? CalculateEngineLoad(ReadOnlySpan<ulong> previous, ReadOnlySpan<ulong> current, double elapsedMicroseconds)
    {
        if (previous.Length != current.Length || current.IsEmpty || elapsedMicroseconds is < 250_000 or > 5_000_000) { return null; }
        var peak = 0d;
        for (var index = 0; index < current.Length; index++)
        {
            if (current[index] < previous[index]) { return null; }
            var delta = current[index] - previous[index];
            if (delta > elapsedMicroseconds) { return null; }
            peak = Math.Max(peak, delta * 100d / elapsedMicroseconds);
        }
        return peak;
    }

    private static byte[]? Property(IDxAdapter adapter, uint property, int expected)
    {
        if (!adapter.IsPropertySupported(property) || adapter.GetPropertySize(property, out var size) < 0) { return null; }
        if (size != (nuint)expected || size is < 1 or > 16) { throw new InvalidDataException("GpuPropertySize"); }
        var memory = Marshal.AllocHGlobal(expected);
        try
        {
            var bytes = new byte[expected]; Marshal.Copy(bytes, 0, memory, expected);
            if (adapter.GetProperty(property, size, memory) < 0) { return null; }
            Marshal.Copy(memory, bytes, 0, expected); return bytes;
        }
        finally { Marshal.FreeHGlobal(memory); }
    }
    public void Dispose()
    {
        if (_disposed) { return; }
        _disposed = true;
        var failed = _nvidiaThermalCleanupFailed;
        foreach (var thermals in _nvidiaThermals.Values)
        {
            failed |= !thermals.Close();
        }
        _nvidiaThermals.Clear();
        if (_nvmlOpened)
        {
            _nvmlOpened = false;
            try { failed |= nvmlShutdown() != 0; }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { failed = true; }
        }
        foreach (var (adapter, _, _, _, _) in _adapters) { try { Marshal.FinalReleaseComObject(adapter); } catch (COMException) { failed = true; } }
        _adapters.Clear(); _nvidia.Clear(); _intelLuids.Clear();
        try { _environment?.Dispose(); } catch (COMException) { failed = true; }
        if (_list is not null) { try { Marshal.FinalReleaseComObject(_list); } catch (COMException) { failed = true; } _list = null; }
        if (_factory is not null) { try { Marshal.FinalReleaseComObject(_factory); } catch (COMException) { failed = true; } _factory = null; }
        if (failed) { throw new IOException("GpuCleanupUnconfirmed"); }
    }
    internal static double? DecodeNvidiaExtendedTemperature(int raw) =>
        raw is > 0 and <= 150 * 256 ? raw / 256d : null;

    internal static bool SameNvidiaPci(uint domain, uint bus, uint slot, uint device, uint subsystem,
        uint candidateBus, uint candidateSlot, uint candidateDevice, uint candidateSubsystem) =>
        domain == 0 && bus <= 255 && slot <= 31 && (device & 0xFFFF) == 0x10DE &&
        bus == candidateBus && slot == candidateSlot && device == candidateDevice && subsystem == candidateSubsystem;

    internal static double? DecodeNvidiaCoreVoltage(uint low, uint high) =>
        high == 0 && low is > 0 and <= 2_000_000 ? low / 1_000_000d : null;

    internal static int? DecodeNvidiaCoreTemperature(ReadOnlySpan<int> sample)
    {
        if (sample.Length != 17 || sample[1] is < 1 or > 3) { return null; }
        int? value = null;
        for (var index = 0; index < sample[1]; index++)
        {
            var offset = 2 + 5 * index;
            if (sample[offset + 4] != 1) { continue; }
            var current = sample[offset + 3];
            if (value.HasValue || current is <= 0 or > 150) { return null; }
            value = current;
        }
        return value;
    }

    // The private thermal layout is qualified only for this board and exact driver DLL.
    // Both libraries must independently enumerate one device and agree on the PCI identity.
    [StructLayout(LayoutKind.Sequential)]
    internal struct LogicalGpuData
    {
        internal uint Version;
        internal nint OsAdapterId;
        internal uint PhysicalCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)] internal nint[] Handles;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] internal uint[] Reserved;
    }

    private sealed class NvidiaExtendedThermals
    {
        private readonly FileStream _lease;
        private readonly nint _gpu;
        private readonly ReadThermals? _read;
        private readonly ReadCoreThermal? _readCore;
        private readonly Control _unload;
        private readonly ReadVoltageRail? _readVoltage;
        private LogicalFromPhysical? _logical;
        private ReadLogicalInfo? _logicalInfo;
        internal string CoreFailure { get; private set; } = "GpuNvapiReadFailed";

        private NvidiaExtendedThermals(FileStream lease, nint gpu, ReadThermals? read, ReadCoreThermal? readCore, ReadVoltageRail? readVoltage, Control unload)
        {
            _lease = lease;
            _gpu = gpu;
            _read = read;
            _readCore = readCore;
            _readVoltage = readVoltage;
            _unload = unload;
        }

        private const uint QualifiedDevice = 0x28E010DE;
        private const uint QualifiedSubsystem = 0x170F1025;
        private const string QualifiedDigest = "24B2BD04AD44855A92F541B42970EEB345ECB9BB9A542C8201FAA3E165A0403A";
        private readonly int[] _sample = new int[42];
        private readonly int[] _coreSample = new int[17];
        private readonly uint[] _voltageSample = new uint[19];

        internal static NvidiaExtendedThermals? TryOpen(nint nvmlDevice, string? reviewedHash, CancellationToken token, out bool cleanupFailed, out string failure)
        {
            FileStream? held = null;
            Control? shutdown = null;
            var initialized = false;
            cleanupFailed = false;
            failure = "GpuNvapiIntegrityRejected";
            try
            {
                var path = Path.Combine(Environment.SystemDirectory, "nvapi64.dll");
                CollectorDeployment.RejectReparsePath(path);
                held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var expected = reviewedHash ?? QualifiedDigest;
                if (expected.Length != 64 || !expected.All(char.IsAsciiHexDigit)) { return null; }
                if (held.Length is < 1 or > 64 * 1024 * 1024 ||
                    !CryptographicOperations.FixedTimeEquals(SHA256.HashData(held), Convert.FromHexString(expected)))
                { return null; }

                token.ThrowIfCancellationRequested();
                failure = "GpuPciIdentityUnavailable";
                if (nvmlDeviceGetPciInfo_v3(nvmlDevice, out var nvml) != 0 ||
                    nvml.Domain != 0 || (nvml.DeviceId & 0xFFFF) != 0x10DE || nvml.Bus > 255 || nvml.Device > 31)
                { return null; }

                var init = Resolve<Control>(0x0150E828);
                failure = "GpuNvapiInitializationFailed";
                shutdown = Resolve<Control>(0xD22BDD7E);
                var enumerate = Resolve<EnumerateGpu>(0xE5AC921F);
                var pci = Resolve<ReadPci>(0x2DDFB66E);
                var bus = Resolve<ReadPciPosition>(0x1BE0B8E5);
                var slot = Resolve<ReadPciPosition>(0x2A0A350F);
                var core = Resolve<ReadCoreThermal>(0xE3640A56); // Public NvAPI_GPU_GetThermalSettings V2.
                if (init is null || shutdown is null || enumerate is null || pci is null ||
                    bus is null || slot is null || core is null || init() != 0)
                { return null; }
                initialized = true;
                failure = "GpuPciIdentityMismatch";
                var handles = new nint[64];
                if (enumerate(handles, out var count) != 0 || count is < 1 or > 64) { return null; }
                nint matched = 0;
                uint matchedRevision = 0;
                foreach (var handle in handles.Take(count))
                {
                    if (handle == 0 || pci(handle, out var device, out var subsystem, out var revision, out _) != 0 ||
                        bus(handle, out var nvapiBus) != 0 || slot(handle, out var nvapiSlot) != 0 ||
                        !SameNvidiaPci(nvml.Domain, nvml.Bus, nvml.Device, nvml.DeviceId, nvml.SubsystemId,
                            nvapiBus, nvapiSlot, device, subsystem)) { continue; }
                    if (matched != 0) { return null; } // Ambiguous identity is never an index/name fallback.
                    matched = handle; matchedRevision = revision;
                }
                if (matched == 0) { return null; }
                var legacyExtended = nvml.DeviceId == QualifiedDevice && nvml.SubsystemId == QualifiedSubsystem &&
                    matchedRevision == 0xA1 && string.Equals(expected, QualifiedDigest, StringComparison.OrdinalIgnoreCase);
                if (reviewedHash is null && !legacyExtended) { return null; }

                token.ThrowIfCancellationRequested();
                var reader = new NvidiaExtendedThermals(held, matched, legacyExtended ? Resolve<ReadThermals>(0x65FE3AAD) : null, core,
                    legacyExtended ? Resolve<ReadVoltageRail>(0x465F9BCF) : null, shutdown)
                { _logical = Resolve<LogicalFromPhysical>(0xADD604D1), _logicalInfo = Resolve<ReadLogicalInfo>(0x842B066E) };
                held = null;
                initialized = false;
                return reader;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            { return null; }
            finally
            {
                try
                {
                    if (initialized) { cleanupFailed = shutdown!() != 0; }
                }
                finally { held?.Dispose(); }
            }
        }

        internal GpuScalar? TryReadCore(string alias)
        {
            if (_readCore is null) { return null; }
            Array.Clear(_coreSample);
            _coreSample[0] = 68 | (2 << 16);
            _coreSample[1] = 3; // Capacity of NV_GPU_THERMAL_SETTINGS_V2.sensor[3], required by supported drivers.
            if (_readCore(_gpu, 15, _coreSample) != 0) { CoreFailure = "GpuNvapiReadFailed"; return null; }
            var temperature = DecodeNvidiaCoreTemperature(_coreSample);
            CoreFailure = temperature is null ? "GpuValueInvalid" : "GpuNvapiReadFailed";
            return temperature is { } value ? new(PerformanceCounterKind.NvidiaNvapiCoreTemperature, alias, value) : null;
        }

        internal GpuScalar ReadVoltage(string alias)
        {
            const PerformanceCounterKind kind = PerformanceCounterKind.NvidiaCoreVoltage;
            if (_readVoltage is null) { return new(kind, alias, null, "GpuSensorUnsupported"); }
            Array.Clear(_voltageSample);
            _voltageSample[0] = 0x1004C;
            var status = _readVoltage(_gpu, _voltageSample);
            if (status != 0)
            { return new(kind, alias, null, status == -104 ? "GpuSensorUnsupported" : "GpuSensorUnavailable"); }
            var volts = DecodeNvidiaCoreVoltage(_voltageSample[10], _voltageSample[11]);
            return new(kind, alias, volts, volts.HasValue ? null : "GpuValueInvalid");
        }

        internal (GpuScalar Hotspot, GpuScalar Junction) Read(string alias)
        {
            Array.Clear(_sample);
            _sample[0] = 168 | (2 << 16);
            _sample[1] = 0x82;
            var status = _read is null ? -104 : _read(_gpu, _sample);
            return (Reading(PerformanceCounterKind.NvidiaHotspotTemperature, 11),
                Reading(PerformanceCounterKind.NvidiaMemoryJunctionTemperature, 17));

            GpuScalar Reading(PerformanceCounterKind kind, int channel)
            {
                var value = status == 0 ? DecodeNvidiaExtendedTemperature(_sample[channel]) : null;
                return new(kind, alias, value, value is not null ? null :
                    status == 0 ? "GpuValueInvalid" : status == -104 ? "GpuSensorUnsupported" : "GpuSensorUnavailable");
            }
        }

        // NVIDIA NV_LOGICAL_GPU_DATA_V1: x64 default alignment, reserved words zero.
        internal ulong? ReadAdapterLuid()
        {
            if (IntPtr.Size != 8 || _logical is null || _logicalInfo is null || _logical(_gpu, out var logical) != 0 || logical == 0) { return null; }
            var luid = Marshal.AllocHGlobal(8);
            try
            {
                Marshal.WriteInt64(luid, 0);
                var data = new LogicalGpuData { Version = (uint)Marshal.SizeOf<LogicalGpuData>() | 0x10000, OsAdapterId = luid,
                    Handles = new nint[64], Reserved = new uint[8] };
                if (_logicalInfo(logical, ref data) != 0 || data.OsAdapterId != luid || data.PhysicalCount != 1 || data.Handles[0] != _gpu) { return null; }
                var identity = unchecked((ulong)Marshal.ReadInt64(luid));
                return identity == 0 ? null : identity;
            }
            finally { Marshal.FreeHGlobal(luid); }
        }

        internal bool Close()
        {
            try { return _unload() == 0; }
            finally { _lease.Dispose(); }
        }

        private static T? Resolve<T>(uint id) where T : Delegate
        {
            var address = nvapi_QueryInterface(id);
            return address == 0 ? null : Marshal.GetDelegateForFunctionPointer<T>(address);
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Control();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int LogicalFromPhysical(nint physical, out nint logical);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ReadLogicalInfo(nint logical, ref LogicalGpuData data);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int EnumerateGpu([Out, MarshalAs(UnmanagedType.LPArray, SizeConst = 64)] nint[] handles, out int count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ReadPci(nint gpu, out uint device, out uint subsystem, out uint revision, out uint externalDevice);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ReadPciPosition(nint gpu, out uint value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ReadThermals(nint gpu, [In, Out, MarshalAs(UnmanagedType.LPArray, SizeConst = 42)] int[] buffer);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ReadCoreThermal(nint gpu, int target, [In, Out, MarshalAs(UnmanagedType.LPArray, SizeConst = 17)] int[] buffer);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ReadVoltageRail(nint gpu, [In, Out, MarshalAs(UnmanagedType.LPArray, SizeConst = 19)] uint[] buffer);
    }

    [StructLayout(LayoutKind.Explicit, Size = 68)]
    private struct NvPciInfo
    {
        [FieldOffset(16)] public uint Domain;
        [FieldOffset(20)] public uint Bus;
        [FieldOffset(24)] public uint Device;
        [FieldOffset(28)] public uint DeviceId;
        [FieldOffset(32)] public uint SubsystemId;
    }

    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint nvmlDeviceGetPciInfo_v3(nint device, out NvPciInfo pci);
    [DllImport("nvapi64.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint nvapi_QueryInterface(uint id);

    [StructLayout(LayoutKind.Sequential)] private struct NvMemory { public ulong Total, Free, Used; }
    [StructLayout(LayoutKind.Sequential)] private struct NvUtil { public uint Gpu, Memory; }
    [DllImport("dxcore.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DXCoreCreateAdapterFactory(in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IDxFactory factory);
    [ComImport, Guid("78ee5945-c36e-4b13-a669-005dd11c0f06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDxFactory
    {
        [PreserveSig]
        int CreateAdapterList(uint count, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] Guid[] filters,
            in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IDxList list);
    }
    [ComImport, Guid("526c7776-40e9-459b-b711-f32ad76dfc28"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDxList
    {
        [PreserveSig] int GetAdapter(uint index, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IDxAdapter adapter);
        [PreserveSig] uint GetAdapterCount();
    }
    [ComImport, Guid("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDxAdapter
    {
        [PreserveSig][return: MarshalAs(UnmanagedType.I1)] bool IsValid();
        [PreserveSig][return: MarshalAs(UnmanagedType.I1)] bool IsAttributeSupported(in Guid attribute);
        [PreserveSig][return: MarshalAs(UnmanagedType.I1)] bool IsPropertySupported(uint property);
        [PreserveSig] int GetProperty(uint property, nuint size, nint output);
        [PreserveSig] int GetPropertySize(uint property, out nuint size);
        [PreserveSig][return: MarshalAs(UnmanagedType.I1)] bool IsQueryStateSupported(uint state);
        [PreserveSig] int QueryState(uint state, nuint inputSize, nint input, nuint outputSize, nint output);
    }
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint nvmlInitWithFlags(uint flags);
    [ComImport, Guid("a0783366-cfa3-43be-9d79-55b2da97c63c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDxAdapter1
    {
        // Slots 1-10 are the inherited IDXCoreAdapter methods. Only the added read method is called through this interface.
        [PreserveSig] int InheritedSlot1();
        [PreserveSig] int InheritedSlot2();
        [PreserveSig] int InheritedSlot3();
        [PreserveSig] int InheritedSlot4();
        [PreserveSig] int InheritedSlot5();
        [PreserveSig] int InheritedSlot6();
        [PreserveSig] int InheritedSlot7();
        [PreserveSig] int InheritedSlot8();
        [PreserveSig] int InheritedSlot9();
        [PreserveSig] int InheritedSlot10();
        [PreserveSig] int GetPropertyWithInput(uint property, nuint inputSize, in uint physicalIndex, nuint outputSize, out uint result);
    }
    [DllImport("powrprof.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CallNtPowerInformation(uint level, nint input, uint inputSize, [Out] byte[] output, uint outputSize);
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint nvmlDeviceGetName(nint device, [Out] byte[] name, uint length);
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint nvmlShutdown();
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint nvmlDeviceGetCount_v2(out uint count);
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint nvmlDeviceGetMemoryInfo(nint device, out NvMemory memory);
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint nvmlDeviceGetTemperature(nint device, uint sensor, out uint temperature);
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint nvmlDeviceGetClockInfo(nint device, uint clock, out uint mhz);
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint nvmlDeviceGetPowerUsage(nint device, out uint milliwatts);
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint nvmlDeviceGetPowerManagementLimitConstraints(nint device, out uint minimum, out uint maximum);
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint nvmlDeviceGetUtilizationRates(nint device, out NvUtil utilization);
}

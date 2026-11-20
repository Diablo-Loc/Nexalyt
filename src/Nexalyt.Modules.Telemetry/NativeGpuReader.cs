using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

internal readonly record struct GpuScalar(PerformanceCounterKind Kind, string Alias, double? Value, string? Reason = null);
internal interface INativeGpuApi : IDisposable
{
    IReadOnlyList<GpuScalar> Read(CancellationToken token);
}

// No independent polling. Called only by the owned source worker for its existing admitted read.
internal sealed class NativeGpuReader(INativeGpuApi api, TimeProvider time, MeasurementQuality sourceQuality) : IDisposable
{
    private bool _retired, _disposed;
    private int _busy;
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
            if (scalars.Count > 80) { throw new InvalidDataException("GpuReadingLimit"); }
            var end = time.GetTimestamp(); var utc = time.GetUtcNow();
            if (start < 0 || end < start || time.TimestampFrequency <= 0) { throw new InvalidDataException("GpuClockInvalid"); }
            var readings = new List<PerformanceCounterReading>(scalars.Count);
            foreach (var raw in scalars)
            {
                if (!PerformanceCounterReading.IsNativeGpu(raw.Kind)) { throw new InvalidDataException("GpuKindInvalid"); }
                var spec = PerformanceCounterReading.Specification(raw.Kind);
                var reason = raw.Reason is null or "GpuSensorUnsupported" or "GpuSensorAccessDenied" or "GpuSensorUnavailable" or "GpuDeviceRemoved" or "GpuValueInvalid" or "GpuPowerReferenceUnavailable"
                    ? raw.Reason : "GpuSensorUnavailable";
                var quality = raw.Value is not null ? sourceQuality : reason == "GpuValueInvalid" ? MeasurementQuality.Invalid : MeasurementQuality.Unavailable;
                try { readings.Add(new(raw.Kind, raw.Alias, new(spec.Metric, raw.Value, spec.Unit, utc, spec.Source, quality, reason))); }
                catch (ArgumentException) when (raw.Value is not null)
                { readings.Add(new(raw.Kind, raw.Alias, new(spec.Metric, null, spec.Unit, utc, spec.Source, MeasurementQuality.Invalid, "GpuValueInvalid"))); }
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
internal sealed class WindowsNativeGpuApi(bool enableNvidia) : INativeGpuApi
{
    private IDxFactory? _factory;
    private IDxList? _list;
    private readonly List<(IDxAdapter Adapter, string Alias)> _adapters = new(8);
    private readonly List<(nint Handle, string Alias, string? Error, uint? MaximumPower)> _nvidia = new(8);
    private bool _opened, _nvmlOpened, _disposed;

    public IReadOnlyList<GpuScalar> Read(CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); token.ThrowIfCancellationRequested();
        Initialize(token);
        var result = new List<GpuScalar>(_adapters.Count * 3 + _nvidia.Count * 7);
        foreach (var (adapter, alias) in _adapters)
        {
            token.ThrowIfCancellationRequested();
            if (!adapter.IsValid())
            {
                Add(result, PerformanceCounterKind.WindowsGpuDedicatedCapacity, alias, null, "GpuDeviceRemoved");
                Add(result, PerformanceCounterKind.WindowsGpuSharedMaximum, alias, null, "GpuDeviceRemoved");
                Add(result, PerformanceCounterKind.WindowsGpuIntegratedRole, alias, null, "GpuDeviceRemoved"); continue;
            }
            var capacity = Property(adapter, 7, 8); var shared = Property(adapter, 9, 8);
            var hardware = Property(adapter, 11, 1); var integrated = Property(adapter, 12, 1);
            Add(result, PerformanceCounterKind.WindowsGpuDedicatedCapacity, alias, capacity is null ? null : BinaryPrimitives.ReadUInt64LittleEndian(capacity));
            Add(result, PerformanceCounterKind.WindowsGpuSharedMaximum, alias, shared is null ? null : BinaryPrimitives.ReadUInt64LittleEndian(shared));
            Add(result, PerformanceCounterKind.WindowsGpuIntegratedRole, alias, hardware is [1] && integrated is [0 or 1] ? integrated[0] : null);
        }
        foreach (var (device, alias, unavailable, maximumPower) in _nvidia)
        {
            token.ThrowIfCancellationRequested();
            if (device == 0)
            {
                foreach (var kind in NvidiaKinds) { Add(result, kind, alias, null, unavailable); }
                continue;
            }
            var status = nvmlDeviceGetMemoryInfo(device, out var memory);
            Add(result, PerformanceCounterKind.NvidiaMemoryTotal, alias, status == 0 ? memory.Total : null, Reason(status));
            Add(result, PerformanceCounterKind.NvidiaMemoryUsed, alias,
                status == 0 && memory.Used <= memory.Total ? memory.Used : null, status == 0 && memory.Used > memory.Total ? "GpuValueInvalid" : Reason(status));
            status = nvmlDeviceGetTemperature(device, 0, out var temperature);
            result.Add(TemperatureReading(alias, status, temperature));
            status = nvmlDeviceGetClockInfo(device, 0, out var core);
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
            Add(result, PerformanceCounterKind.NvidiaUtilization, alias, status == 0 ? utilization.Gpu : null, Reason(status));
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
        PerformanceCounterKind.NvidiaCoreClock, PerformanceCounterKind.NvidiaMemoryClock, PerformanceCounterKind.NvidiaPower, PerformanceCounterKind.NvidiaUtilization
    ];
    private static void Add(List<GpuScalar> result, PerformanceCounterKind kind, string alias, double? value, string? reason = null) =>
        result.Add(new(kind, alias, value, reason ?? (value is null ? "GpuSensorUnsupported" : null)));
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
            Guid[] filters = [new("8c47866b-7583-450d-f0f0-6bada895af4b")];
            if (_factory.CreateAdapterList(1, filters, in listId, out _list) < 0) { return; }
            var count = _list.GetAdapterCount(); if (count > 8) { throw new InvalidDataException("GpuAdapterLimit"); }
            var adapterId = typeof(IDxAdapter).GUID;
            for (uint index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested(); IDxAdapter? adapter = null;
                try
                {
                    Marshal.ThrowExceptionForHR(_list.GetAdapter(index, in adapterId, out adapter));
                    if (!adapter.IsValid() || Property(adapter, 11, 1) is [0]) { continue; }
                    _adapters.Add((adapter, "dxcore-gpu-" + index.ToString("D2", CultureInfo.InvariantCulture))); adapter = null;
                }
                finally { if (adapter is not null) { Marshal.FinalReleaseComObject(adapter); } }
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
    }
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
                _nvidia.Add((status == 0 ? device : 0, "nvml-gpu-" + index.ToString("D2", CultureInfo.InvariantCulture), Reason(status), maximumPower));
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
    }
    private static byte[]? Property(IDxAdapter adapter, uint property, int expected)
    {
        if (!adapter.IsPropertySupported(property) || adapter.GetPropertySize(property, out var size) < 0) { return null; }
        if (size != (nuint)expected || size is < 1 or > 8) { throw new InvalidDataException("GpuPropertySize"); }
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
        var failed = false;
        if (_nvmlOpened)
        {
            _nvmlOpened = false;
            try { failed = nvmlShutdown() != 0; }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { failed = true; }
        }
        foreach (var (adapter, _) in _adapters) { try { Marshal.FinalReleaseComObject(adapter); } catch (COMException) { failed = true; } }
        _adapters.Clear(); _nvidia.Clear();
        if (_list is not null) { try { Marshal.FinalReleaseComObject(_list); } catch (COMException) { failed = true; } _list = null; }
        if (_factory is not null) { try { Marshal.FinalReleaseComObject(_factory); } catch (COMException) { failed = true; } _factory = null; }
        if (failed) { throw new IOException("GpuCleanupUnconfirmed"); }
    }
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
    }
    [DllImport("nvml.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint nvmlInitWithFlags(uint flags);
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

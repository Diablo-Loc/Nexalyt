using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

// Injected seam for managed fault/buffer fixtures. The native implementation is never selected by the app.
internal interface IPdhApi
{
    uint Open(out nint query);
    uint AddEnglish(nint query, string path, out nint counter);
    uint Info(nint counter, byte[]? buffer, ref uint bytes, out nuint baseAddress);
    uint Expand(string path, byte[]? buffer, ref uint characters);
    uint Add(nint query, string path, out nint counter);
    uint Remove(nint counter);
    uint Collect(nint query);
    uint Value(nint counter, out uint type, out PdhFormattedValue value);
    uint Close(nint query);
}

[StructLayout(LayoutKind.Explicit, Size = 16)]
internal struct PdhFormattedValue
{
    [FieldOffset(0)] internal uint Status;
    [FieldOffset(8)] internal double Value;
}

internal enum PdhChannels { DiskReadWrite, GpuAndDiskReadWrite, GpuMemoryAndDiskReadWrite }
internal enum PdhMetricKind { GpuEngineInstance, DiskReadBytesPerSecond, DiskWriteBytesPerSecond, GpuDedicatedBytes, GpuSharedBytes }
internal sealed record PdhCounterReading(PdhMetricKind Kind, string Alias, Measurement Measurement);
internal sealed record PdhChannelStatus(PdhMetricKind Kind, string? Reason);
internal sealed record PdhSnapshot(long CaptureStarted, long CaptureCompleted, long TimestampFrequency, DateTimeOffset TimestampUtc,
    IReadOnlyList<PdhCounterReading> Readings, IReadOnlyList<PdhChannelStatus> Channels);

// Synchronous owned-worker component, NOT an IObservationProvider/activation factory.
// No background work, queues, path export, device mapping, GPU aggregation or automatic session renewal.
internal sealed class PdhReader : IDisposable
{
    internal const uint MoreData = 0x800007D2;
    private const uint InvalidArgument = 0xC0000BBD; // SDK: undersized nonzero fill can report this instead of MORE_DATA.
    internal const int MaximumCounters = 256;
    internal const int MaximumBufferBytes = 256 * 1024;
    internal const int MaximumPathCharacters = 2048;
    private static readonly string[] Paths = [
        @"\GPU Engine(*)\Utilization Percentage",
        @"\PhysicalDisk(*)\Disk Read Bytes/sec",
        @"\PhysicalDisk(*)\Disk Write Bytes/sec",
        @"\GPU Adapter Memory(*)\Dedicated Usage",
        @"\GPU Adapter Memory(*)\Shared Usage"];
    private static readonly UnicodeEncoding StrictUnicode = new(false, false, true);
    private readonly IPdhApi _api;
    private readonly PdhChannels _channels;
    private readonly TimeProvider _time;
    private readonly long _frequency;
    private readonly List<Counter> _counters = new(MaximumCounters);
    private readonly string?[] _channelReasons;
    private nint _query;
    private int _busy;
    private bool _retired;
    private string? _terminalReason; // One fixed safe code; never an exception,raw path or status text.
    private bool _closeAttempted;
    private bool _baseline;
    private long _lastCollection;
    private int _counterCount;

    private sealed class Counter(nint handle, PdhMetricKind kind, string alias)
    {
        public nint Handle { get; } = handle;
        public PdhMetricKind Kind { get; } = kind;
        public string Alias { get; } = alias;
        public string? Failure { get; set; }
    }

    internal PdhReader(IPdhApi api, TimeProvider time, PdhChannels channels)
    {
        ArgumentNullException.ThrowIfNull(api); ArgumentNullException.ThrowIfNull(time);
        if (!Enum.IsDefined(channels)) { throw new ArgumentOutOfRangeException(nameof(channels)); }
        _channels = channels;
        // Additional counters are opt-in. No production profile/factory selects this new mode.
        _channelReasons = new string?[channels == PdhChannels.GpuMemoryAndDiskReadWrite ? Paths.Length : 3];
        if (IntPtr.Size != 8 || time.TimestampFrequency <= 0) { throw new ArgumentException("PdhRequiresX64Clock", nameof(time)); }
        _api = api; _time = time; _frequency = time.TimestampFrequency; // Pure; no API call/allocation of native buffers.
    }

    internal bool CleanupPending => Volatile.Read(ref _query) != 0;
    internal int CounterCount => Volatile.Read(ref _counterCount);

    // Pure correlation/redaction bridge around the same injected read;not a provider/native factory.
    internal PerformanceCounterSnapshot Capture(Guid sessionId, string providerId, long sequence, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        if (sessionId == Guid.Empty || sequence < 0 || providerId.Length > 128 ||
            providerId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or '/')))
        { throw new ArgumentException("InvalidPerformanceCounterIdentity"); }
        var source = Read(token);
        var readings = source.Readings.Select(reading => new PerformanceCounterReading(reading.Kind switch
        {
            PdhMetricKind.GpuEngineInstance => PerformanceCounterKind.GpuEngineInstance,
            PdhMetricKind.DiskReadBytesPerSecond => PerformanceCounterKind.DiskReadBytesPerSecond,
            PdhMetricKind.DiskWriteBytesPerSecond => PerformanceCounterKind.DiskWriteBytesPerSecond,
            PdhMetricKind.GpuDedicatedBytes => PerformanceCounterKind.GpuDedicatedBytes,
            PdhMetricKind.GpuSharedBytes => PerformanceCounterKind.GpuSharedBytes,
            _ => throw new InvalidOperationException("PdhCounterTypeUnsupported"),
        }, reading.Alias, reading.Measurement)).ToArray();
        return new(sessionId, providerId, sequence, source.CaptureStarted, source.CaptureCompleted, source.TimestampFrequency,
            source.TimestampUtc, readings.Any(item => item.Measurement.Quality == MeasurementQuality.Measured)
                ? MeasurementQuality.Measured : MeasurementQuality.Unavailable, readings,
            source.Channels.Select(channel => channel.Reason).FirstOrDefault(reason => reason is not null));
    }


    internal PdhSnapshot Read(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Enter();
        long started = 0;
        try
        {
            started = _time.GetTimestamp();
            if (_retired) { return Snapshot(started, _terminalReason ?? "PdhSessionRetired"); }
            if (started < 0 || _time.TimestampFrequency != _frequency) { return Fail(started, "PdhClockChanged"); }
            if (_query == 0) { Initialize(token); }
            if (_counters.Count == 0) { return Fail(started, "PdhCounterUnavailable"); }
            token.ThrowIfCancellationRequested();
            if (_baseline)
            {
                var elapsed = _time.GetElapsedTime(_lastCollection, started);
                if (elapsed < TimeSpan.Zero) { return Fail(started, "PdhClockChanged"); }
                if (elapsed < TimeSpan.FromSeconds(1)) { return Snapshot(started, "PdhIntervalTooShort"); }
                if (elapsed > TimeSpan.FromSeconds(5)) { _baseline = false; }
            }
            var status = _api.Collect(_query);
            if (status != 0) { return Fail(started, StatusReason(status, "PdhCollectionFailed")); }
            token.ThrowIfCancellationRequested();
            var warmup = !_baseline;
            _baseline = true; _lastCollection = _time.GetTimestamp();
            if (warmup) { return Snapshot(started, "PdhWarmup"); }
            var values = new PdhCounterReading[_counters.Count];
            for (var index = 0; index < values.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var counter = _counters[index];
                double? value = null;
                var quality = MeasurementQuality.Unavailable;
                if (counter.Failure is null)
                {
                    status = _api.Value(counter.Handle, out var type, out var formatted);
                    if (status != 0 || formatted.Status > 1) { counter.Failure = StatusReason(status != 0 ? status : formatted.Status, "PdhCounterUnavailable"); }
                    else if (type != (counter.Kind == PdhMetricKind.GpuEngineInstance ? 0x20510500u :
                        counter.Kind is PdhMetricKind.GpuDedicatedBytes or PdhMetricKind.GpuSharedBytes ? 0x00010100u : 0x10410500u))
                    { counter.Failure = "PdhCounterTypeUnsupported"; }
                    else if (!double.IsFinite(formatted.Value) || formatted.Value < 0 ||
                        (counter.Kind == PdhMetricKind.GpuEngineInstance && formatted.Value > 100) ||
                        (counter.Kind is PdhMetricKind.GpuDedicatedBytes or PdhMetricKind.GpuSharedBytes &&
                            (formatted.Value > 9_007_199_254_740_991d || formatted.Value != Math.Truncate(formatted.Value))))
                    { counter.Failure = "PdhCounterValueInvalid"; }
                    else { value = formatted.Value; quality = MeasurementQuality.Measured; }
                }
                if (counter.Failure is "PdhCounterTypeUnsupported" or "PdhCounterValueInvalid") { quality = MeasurementQuality.Invalid; }
                values[index] = Reading(counter, value, quality, counter.Failure, _time.GetUtcNow());
            }
            token.ThrowIfCancellationRequested();
            return Snapshot(started, null, values);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { Retire(); throw; }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return Fail(started, error is PdhFailure failure ? failure.Reason :
                error is UnauthorizedAccessException ? "AccessDenied" :
                error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException ? "PdhApiUnavailable" : "PdhReadFailed");
        }
        finally { Volatile.Write(ref _busy, 0); }
    }

    private void Initialize(CancellationToken token)
    {
        var status = _api.Open(out var query);
        if (status != 0 || query == 0) { throw new PdhFailure(StatusReason(status, "PdhQueryOpenFailed")); }
        _query = query; // Only a successful, nonzero query becomes owned.
        var scratch = new byte[MaximumBufferBytes]; // One reused native scratch array;released after initialization.
        var disks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var adapters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            for (var channel = _channels == PdhChannels.DiskReadWrite ? 1 : 0; channel < _channelReasons.Length; channel++)
            {
                token.ThrowIfCancellationRequested();
                // Count the temporary localization counter as well as retained counters.
                if (_counters.Count == MaximumCounters) { throw new PdhFailure("PdhCounterLimit"); }
                status = _api.AddEnglish(_query, Paths[channel], out var template);
                if (status is 0xC0000BB8 or 0xC0000BB9 or 0x800007D1)
                { _channelReasons[channel] = "PdhCounterUnavailable"; continue; }
                Require(status, "PdhCounterAddFailed");
                if (template == 0 || _counters.Any(item => item.Handle == template)) { throw new PdhFailure("PdhInvalidCounterHandle"); }
                (string Path, string? MachinePrefix) info;
                try { info = LocalizedPath(template, scratch, token); }
                finally { Require(_api.Remove(template), "PdhCounterRemoveFailed"); }
                // Remove the localization counter BEFORE adding instances,so query ownership never exceeds256 counters.
                var localized = info.Path;
                var star = localized.IndexOf('*');
                if (!ValidTemplate(localized, star)) { throw new PdhFailure("PdhTemplateWildcardInvalid"); }
                var found = false;
                var instances = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var channelStart = _counters.Count;
                try
                {
                    Expand(localized, scratch, path =>
                    {
                        token.ThrowIfCancellationRequested();
                        path = LocalCounterPath(path, info.MachinePrefix);
                        var prefix = localized.AsSpan(0, star);
                        var suffix = localized.AsSpan(star + 1);
                        if (path.Length > MaximumPathCharacters || !path.AsSpan().StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                            !path.AsSpan().EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ||
                            path.Length <= prefix.Length + suffix.Length) { throw new PdhFailure("PdhExpandedPathMismatch"); }
                        var instance = path.Substring(prefix.Length, path.Length - prefix.Length - suffix.Length);
                        if (instance.Any(c => char.IsControl(c) || c is '\\' or '(' or ')' or '*' or '?')) { throw new PdhFailure("PdhInstanceNameInvalid"); }
                        if (instance.Equals("_Total", StringComparison.OrdinalIgnoreCase)) { return; }
                        if (!instances.Add(instance)) { throw new PdhFailure("PdhDuplicateInstance"); }
                        // Reserve all32+32 disk and (when enabled)8+8 memory slots.
                        // Too many process-engine instances omit that entire channel, never a misleading subset.
                        var engineBudget = MaximumCounters - 64 - (_channelReasons.Length == 5 ? 16 : 0);
                        if (channel == 0 && _counters.Count - channelStart == engineBudget) { throw new PdhFailure("PdhGpuEngineLimit"); }
                        if (_counters.Count == MaximumCounters) { throw new PdhFailure("PdhCounterLimit"); }
                        var alias = "engine-instance-" + _counters.Count.ToString("D3", CultureInfo.InvariantCulture);
                        if (channel != 0)
                        {
                            var memory = channel >= 3;
                            var aliases = memory ? adapters : disks;
                            if (!aliases.TryGetValue(instance, out alias))
                            {
                                if (aliases.Count == (memory ? 8 : 32))
                                { throw new PdhFailure(memory ? "PdhGpuMemoryLimit" : "PdhDiskLimit"); }
                                alias = (memory ? "gpu-memory-" : "disk-") + aliases.Count.ToString("D2", CultureInfo.InvariantCulture);
                                aliases.Add(instance, alias);
                            }
                        }
                        Require(_api.Add(_query, path, out var handle), "PdhCounterAddFailed");
                        if (handle == 0 || _counters.Any(item => item.Handle == handle)) { throw new PdhFailure("PdhInvalidCounterHandle"); }
                        _counters.Add(new(handle, (PdhMetricKind)channel, alias));
                        Volatile.Write(ref _counterCount, _counters.Count); found = true;
                    }, token);
                }
                catch (PdhFailure failure) when (channel == 0 && failure.Reason == "PdhGpuEngineLimit")
                {
                    // Remove every retained engine handle before continuing with independent sources.
                    // A failed removal remains a whole-query fault/owned cleanup obligation.
                    for (var i = channelStart; i < _counters.Count; i++) { Require(_api.Remove(_counters[i].Handle), "PdhCounterRemoveFailed"); }
                    _counters.RemoveRange(channelStart, _counters.Count - channelStart);
                    Volatile.Write(ref _counterCount, _counters.Count);
                    _channelReasons[channel] = failure.Reason;
                    continue;
                }
                if (!found) { _channelReasons[channel] = "PdhCounterUnavailable"; }
            }
            Volatile.Write(ref _counterCount, _counters.Count);
        }
        finally { Array.Clear(scratch); disks.Clear(); adapters.Clear(); } // Raw paths/instance names are never retained in samples/logs.
    }


    private (string Path, string? MachinePrefix) LocalizedPath(nint counter, byte[] scratch, CancellationToken token)
    {
        uint growthFrom = 0;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            token.ThrowIfCancellationRequested();
            uint size = 0;
            var status = _api.Info(counter, null, ref size, out _);
            token.ThrowIfCancellationRequested();
            if (status != MoreData || size < 106 || size > scratch.Length) { throw new PdhFailure("PdhInfoSizeInvalid"); }
            if (growthFrom != 0 && size <= growthFrom) { throw new PdhFailure("PdhCounterInfoFailed"); }
            var capacity = size; Array.Clear(scratch);
            status = _api.Info(counter, scratch, ref size, out var address);
            token.ThrowIfCancellationRequested();
            if (status == MoreData) { continue; } // Discard failed-fill size; restart from zero once,never grow unbounded.
            if (status == InvalidArgument && attempt == 0) { growthFrom = capacity; continue; }
            Require(status, "PdhCounterInfoFailed");
            if (size < 106 || size > capacity) { throw new PdhFailure("PdhInfoSizeInvalid"); }
            return DecodeLocalizedPath(scratch.AsSpan(0, (int)size), address);
        }
        throw new PdhFailure("PdhBufferChanged");
    }

    // The template handle originates ONLY from the fixed, machine-less AddEnglish paths above.
    // Machine-qualified metadata is never sent back to PDH: all Expand/Add calls stay machine-less/local.
    internal static (string Path, string? MachinePrefix) DecodeLocalizedPath(ReadOnlySpan<byte> bytes, nuint baseAddress)
    {
        if (bytes.Length < 106 || baseAddress == 0) { throw new PdhFailure("PdhInfoInvalid"); }
        var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        if (length < 106 || length > bytes.Length) { throw new PdhFailure("PdhInfoInvalid"); }
        var path = InfoString(bytes, baseAddress, length, 40); // x64 szFullPath.
        string? machine = null;
        if (BinaryPrimitives.ReadUInt64LittleEndian(bytes[48..]) != 0) // x64 szMachineName,not a host-name query.
        {
            var name = InfoString(bytes, baseAddress, length, 48);
            if (name.StartsWith(@"\\", StringComparison.Ordinal)) { name = name[2..]; }
            if (string.IsNullOrWhiteSpace(name)) { throw new PdhFailure("PdhMachineNameEmpty"); }
            if (name.Length > 255 || name.Any(c => char.IsControl(c) || c is '\\' or '/' or '(' or ')' or '*' or '?' or '#' or ':'))
            { throw new PdhFailure("PdhMachineNameInvalid"); }
            // Actual local PDH metadata can retain a machine name while szFullPath stays machine-less.
            // The handle came only from the compiled local AddEnglish paths. This prefix is for
            // checking/stripping returned metadata, NEVER for constructing an outgoing API path.
            machine = @"\\" + name;
        }
        return (LocalCounterPath(path, machine), machine);
    }

    private static string InfoString(ReadOnlySpan<byte> bytes, nuint baseAddress, uint length, int field)
    {
        var pointer = BinaryPrimitives.ReadUInt64LittleEndian(bytes[field..]); // Offset math only;no native pointer dereference.
        if (pointer < baseAddress || pointer - baseAddress < 104 || pointer - baseAddress > length - 2 ||
            (pointer - baseAddress) % 2 != 0) { throw new PdhFailure("PdhInfoPointerInvalid"); }
        return DecodeString(bytes.Slice((int)(pointer - baseAddress), (int)(length - (pointer - baseAddress))), out _);
    }

    private static string LocalCounterPath(string path, string? machinePrefix)
    {
        if (!path.StartsWith(@"\\", StringComparison.Ordinal)) { return path; }
        if (machinePrefix is null || path.Length <= machinePrefix.Length || path[machinePrefix.Length] != '\\' ||
            !path.StartsWith(machinePrefix, StringComparison.OrdinalIgnoreCase))
        { throw new PdhFailure("PdhMachinePathMismatch"); }
        return path[machinePrefix.Length..]; // Strip ONLY the matching metadata prefix;never connect to that machine.
    }

    private void Expand(string localized, byte[] scratch, Action<string> accept, CancellationToken token)
    {
        uint growthFrom = 0;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            token.ThrowIfCancellationRequested();
            uint size = 0;
            var status = _api.Expand(localized, null, ref size);
            token.ThrowIfCancellationRequested();
            if (status is 0xC0000BB8 or 0xC0000BB9 or 0x800007D1) { return; }
            if (status != MoreData || size < 2 || size > scratch.Length / 2) { throw new PdhFailure("PdhExpansionSizeInvalid"); }
            if (growthFrom != 0 && size <= growthFrom) { throw new PdhFailure("PdhExpansionFailed"); }
            var capacity = size; Array.Clear(scratch);
            status = _api.Expand(localized, scratch, ref size);
            token.ThrowIfCancellationRequested();
            if (status == MoreData) { continue; }
            // Do not classify every invalid argument as buffer growth: a new zero-size probe must prove it.
            if (status == InvalidArgument && attempt == 0) { growthFrom = capacity; continue; }
            Require(status, "PdhExpansionFailed");
            if (size < 2 || size > capacity) { throw new PdhFailure("PdhExpansionSizeInvalid"); }
            var bytes = scratch.AsSpan(0, (int)size * 2);
            var count = 0; var offset = 0;
            while (offset < bytes.Length)
            {
                var path = DecodeString(bytes[offset..], out var consumed);
                offset += consumed;
                if (path.Length == 0)
                {
                    if (offset == 2 && bytes.Length < 4) { break; }
                    if (bytes[offset..].IndexOfAnyExcept((byte)0) >= 0) { break; }
                    return;
                }
                if (++count > MaximumCounters + 1) { throw new PdhFailure("PdhCounterLimit"); }
                accept(path);
            }
            throw new PdhFailure("PdhMultiStringInvalid");
        }
        throw new PdhFailure("PdhBufferChanged");
    }

    private static string DecodeString(ReadOnlySpan<byte> bytes, out int consumed)
    {
        var limit = Math.Min(bytes.Length / 2, MaximumPathCharacters + 1);
        for (var i = 0; i < limit; i++)
        {
            if (BinaryPrimitives.ReadUInt16LittleEndian(bytes[(i * 2)..]) != 0) { continue; }
            consumed = (i + 1) * 2;
            try { return StrictUnicode.GetString(bytes[..(i * 2)]); }
            catch (DecoderFallbackException) { throw new PdhFailure("PdhStringInvalid"); }
        }
        throw new PdhFailure("PdhStringUnterminated");
    }

    private static bool ValidTemplate(string path, int star) =>
        path.Length <= MaximumPathCharacters && path.StartsWith('\\') && !path.StartsWith(@"\\", StringComparison.Ordinal) &&
        path.Count(c => c == '\\') == 2 && !path.Any(char.IsControl) && star > 2 && path[star - 1] == '(' &&
        star + 2 < path.Length && path[star + 1] == ')' && path[star + 2] == '\\' && path.LastIndexOf('*') == star;

    private PdhSnapshot Snapshot(long started, string? reason, PdhCounterReading[]? readings = null)
    {
        var completed = _time.GetTimestamp();
        if (started < 0 || completed < started || _time.TimestampFrequency != _frequency) { throw new InvalidOperationException("PdhClockChanged"); }
        var utc = _time.GetUtcNow();
        readings ??= _counters.Select(counter => Reading(counter, null, MeasurementQuality.Unavailable, reason ?? "PdhCounterUnavailable", utc)).ToArray();
        var channels = new PdhChannelStatus[_channelReasons.Length];
        for (var i = 0; i < channels.Length; i++)
        {
            channels[i] = new((PdhMetricKind)i, _terminalReason ?? _channelReasons[i] ?? reason ??
                (_counters.Any(item => (int)item.Kind == i && item.Failure is not null) ? "PdhPartialUnavailable" : null));
        }
        return new(started, completed, _frequency, utc, Array.AsReadOnly(readings), Array.AsReadOnly(channels));
    }

    private static PdhCounterReading Reading(Counter counter, double? value, MeasurementQuality quality, string? reason, DateTimeOffset utc)
    {
        var (id, unit) = counter.Kind switch
        {
            PdhMetricKind.GpuEngineInstance => ("gpu.engine.instance.utilization", "%"),
            PdhMetricKind.DiskReadBytesPerSecond => ("storage.physical.read.rate", "B/s"),
            PdhMetricKind.DiskWriteBytesPerSecond => ("storage.physical.write.rate", "B/s"),
            PdhMetricKind.GpuDedicatedBytes => ("gpu.adapter.memory.dedicated.usage", "B"),
            PdhMetricKind.GpuSharedBytes => ("gpu.adapter.memory.shared.usage", "B"),
            _ => throw new InvalidOperationException("PdhCounterTypeUnsupported"),
        };
        return new(counter.Kind, counter.Alias, new(id, value, unit, utc, "Windows.PDH/v1", quality, reason));
    }

    private PdhSnapshot Fail(long started, string reason)
    {
        _terminalReason ??= reason;
        Retire();
        return Snapshot(started, _terminalReason);
    }
    private void Retire()
    {
        _retired = true; _baseline = false;
        if (_query == 0 || _closeAttempted) { return; }
        _closeAttempted = true;
        try
        {
            if (_api.Close(_query) == 0) { _query = 0; _counters.Clear(); Volatile.Write(ref _counterCount, 0); }
        }
        catch (Exception error) when (error is not OutOfMemoryException) { /* Keep ownership/cleanup unconfirmed;no silent retry. */ }
    }

    public void Dispose()
    {
        Enter();
        try { Retire(); if (CleanupPending) { throw new IOException("PdhCleanupUnconfirmed"); } }
        finally { Volatile.Write(ref _busy, 0); }
    }

    private void Enter()
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) { throw new InvalidOperationException("PdhOperationInProgress"); }
    }
    private static void Require(uint status, string reason) { if (status != 0) { throw new PdhFailure(StatusReason(status, reason)); } }
    private static string StatusReason(uint status, string fallback) => status is 5 or 0xC0000BDB ? "AccessDenied" : fallback;
    private sealed class PdhFailure(string reason) : Exception { internal string Reason { get; } = reason; }
}

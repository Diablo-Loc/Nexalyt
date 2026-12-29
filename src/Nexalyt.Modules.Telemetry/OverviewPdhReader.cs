using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

internal interface IPdhArrayApi : IPdhApi
{
    uint ReadArray(nint counter, byte[] buffer, ref uint bytes, out uint count, out ulong baseAddress);
}

// Owned by the isolated Overview worker. Windows resolves wildcard membership on each sample.
internal sealed class OverviewPdhReader(IPdhArrayApi api, TimeProvider time, bool includeClockProbe = false) : IDisposable
{
    private const int MaximumEngines = 2048;
    private const int MaximumProcesses = 96;
    // Windows identifies a logical processor by both group and index (0..63 within its group).
    private const int MaximumLogicalProcessors = 128;
    private const int MaximumThermalZones = 16;
    private const int MaximumPhysicalDisks = 16;
    private const int EngineItemBytes = 24;
    private readonly byte[] _buffer = new byte[PdhReader.MaximumBufferBytes];
    private nint _query, _gpu, _read, _write, _shared, _dedicated, _logicalCpu, _frequencyProbe, _performanceProbe, _thermal, _thermalWholeKelvin, _physicalRead, _physicalWrite;
    private bool _opened;
    private string? _readFailure, _writeFailure;
    private long? _previous;
    private DateTimeOffset _previousUtc;

    internal PerformanceCounterSnapshot Capture(Guid session, string provider, long sequence, IReadOnlyDictionary<ulong, string>? adapterAliases, CancellationToken token)
    {
        var started = time.GetTimestamp();
        var utc = time.GetUtcNow();
        var readings = new List<PerformanceCounterReading>();
        string? reason;
        try
        {
            token.ThrowIfCancellationRequested();
            reason = Sample(session, started, utc, readings, adapterAliases, token);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            _opened = true;
            reason = "PdhApiUnavailable";
        }

        token.ThrowIfCancellationRequested();
        return new(session, provider, sequence, started, time.GetTimestamp(), time.TimestampFrequency, utc,
            readings.Any(reading => reading.Measurement.Quality == MeasurementQuality.Measured)
                ? MeasurementQuality.Measured : MeasurementQuality.Unavailable, readings, reason);
    }

    private string? Sample(Guid session, long now, DateTimeOffset utc, List<PerformanceCounterReading> values,
        IReadOnlyDictionary<ulong, string>? adapterAliases, CancellationToken token)
    {
        if (!_opened)
        {
            _opened = true;
            if (api.Open(out var query) == 0 && query != 0)
            {
                _query = query;
                _read = Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec", out _readFailure);
                _write = Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec", out _writeFailure);
                _physicalRead = Add(@"\PhysicalDisk(*)\Disk Read Bytes/sec");
                _physicalWrite = Add(@"\PhysicalDisk(*)\Disk Write Bytes/sec");
                _gpu = Add(@"\GPU Engine(*)\Utilization Percentage");
                _logicalCpu = Add(@"\Processor Information(*)\% Processor Time");
                _thermal = Add(@"\Thermal Zone Information(*)\High Precision Temperature");
                if (_thermal == 0) { _thermalWholeKelvin = Add(@"\Thermal Zone Information(*)\Temperature"); }
                if (includeClockProbe)
                {
                    _frequencyProbe = Add(@"\Processor Information(*)\Processor Frequency");
                    _performanceProbe = Add(@"\Processor Information(*)\% Processor Performance");
                }
                if (adapterAliases is { Count: > 0 })
                {
                    _shared = Add(@"\GPU Adapter Memory(*)\Shared Usage");
                    _dedicated = Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
                }
            }
        }

        if (_query == 0 || (_read == 0 && _write == 0 && _gpu == 0 && _logicalCpu == 0 && _thermal == 0 && _thermalWholeKelvin == 0 &&
            _physicalRead == 0 && _physicalWrite == 0 && _shared == 0 && _dedicated == 0 &&
            _frequencyProbe == 0 && _performanceProbe == 0)) { return "PdhCounterUnavailable"; }
        if (api.Collect(_query) != 0)
        {
            _previous = null;
            return "PdhCollectionFailed";
        }

        var prior = _previous;
        var priorUtc = _previousUtc;
        _previous = now;
        _previousUtc = utc;
        if (prior is null) { return "PdhWarmup"; }
        var elapsed = time.GetElapsedTime(prior.Value, now).TotalSeconds;
        if (elapsed is < 0.25 or > 5 || utc < priorUtc) { return "PdhWarmup"; }

        token.ThrowIfCancellationRequested();
        var hasRead = AddRate(_read, PerformanceCounterKind.OverviewDiskRead, utc, values, _readFailure);
        var hasWrite = AddRate(_write, PerformanceCounterKind.OverviewDiskWrite, utc, values, _writeFailure);
        var diskReadIssue = AddPhysicalDiskRates(_physicalRead, PerformanceCounterKind.PhysicalDiskRead, utc, values);
        var diskWriteIssue = AddPhysicalDiskRates(_physicalWrite, PerformanceCounterKind.PhysicalDiskWrite, utc, values);
        var hasGpu = AddGpu(session, priorUtc, utc, values, adapterAliases, token, out var processLimit);
        if (adapterAliases is { Count: > 0 })
        {
            AddAdapterMemory(_shared, PerformanceCounterKind.OverviewAdapterSharedBytes, utc, values, adapterAliases);
            AddAdapterMemory(_dedicated, PerformanceCounterKind.OverviewAdapterDedicatedBytes, utc, values, adapterAliases);
        }
        var cpuIssue = AddLogicalCpu(utc, values);
        var thermalIssue = AddThermalZones(utc, values);
        if (includeClockProbe)
        {
            AddCpuProbe(_frequencyProbe, PerformanceCounterKind.WindowsPdhReportedFrequency, utc, values);
            AddCpuProbe(_performanceProbe, PerformanceCounterKind.WindowsPdhProcessorPerformance, utc, values);
        }
        // The complete non-process set fits the existing 256-reading wire contract.
        // Never publish an arbitrary subset of processes or a partial CPU group.
        if (values.Count > PerformanceCounterSnapshot.MaximumReadings)
        {
            values.RemoveAll(static row => row.Kind == PerformanceCounterKind.OverviewProcessGpu);
            processLimit = true;
        }
        if (processLimit) { return "PdhCounterLimit"; }
        return cpuIssue ?? diskReadIssue ?? diskWriteIssue ?? thermalIssue ?? (hasRead && hasWrite && hasGpu ? null :
            values.Count == 0 ? "PdhCounterUnavailable" : "PdhPartialUnavailable");
    }

    private string? AddPhysicalDiskRates(nint handle, PerformanceCounterKind kind, DateTimeOffset utc, List<PerformanceCounterReading> values)
    {
        var bytes = (uint)_buffer.Length;
        if (handle == 0) { return null; }
        if (api.ReadArray(handle, _buffer, ref bytes, out var count, out var address) != 0 ||
            bytes > _buffer.Length || count > bytes / EngineItemBytes) { return "PdhPartialUnavailable"; }
        if (count > MaximumPhysicalDisks + 1) { return "PdhDiskLimit"; }

        var span = _buffer.AsSpan(0, (int)bytes);
        var length = (int)count * EngineItemBytes;
        var samples = new Dictionary<int, double?>((int)count);
        for (var index = 0; index < length; index += EngineItemBytes)
        {
            var row = span.Slice(index, EngineItemBytes);
            if (!TryGetName(span, row, length, address, out var name)) { return "PdhPartialUnavailable"; }
            if (!TryReadPhysicalDiskNumber(name, out var disk)) { continue; }
            var rate = BinaryPrimitives.ReadDoubleLittleEndian(row[16..]);
            var valid = BinaryPrimitives.ReadUInt32LittleEndian(row[8..]) <= 1 && double.IsFinite(rate) && rate >= 0;
            if (!samples.TryAdd(disk, valid ? rate : null)) { samples[disk] = null; }
        }
        if (samples.Count > MaximumPhysicalDisks) { return "PdhDiskLimit"; }
        var spec = PerformanceCounterReading.Specification(kind);
        foreach (var (disk, value) in samples.OrderBy(sample => sample.Key))
        {
            var alias = FormattableString.Invariant($"disk-rate-{disk:D3}");
            values.Add(value is { } rate ? Reading(kind, alias, rate, utc)
                : new(kind, alias, new(spec.Metric, null, spec.Unit, utc, spec.Source, MeasurementQuality.Unavailable, "PdhCounterUnavailable")));
        }
        return samples.Values.Any(rate => rate is null) ? "PdhPartialUnavailable" : null;
    }

    internal static bool TryReadPhysicalDiskNumber(ReadOnlySpan<char> name, out int number)
    {
        var separator = name.IndexOf(' ');
        var prefix = separator < 0 ? name : name[..separator];
        number = 0;
        return prefix.Length is >= 1 and <= 3 && int.TryParse(prefix, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    private string? AddThermalZones(DateTimeOffset utc, List<PerformanceCounterReading> values)
    {
        var bytes = (uint)_buffer.Length;
        var handle = _thermal != 0 ? _thermal : _thermalWholeKelvin;
        if (handle == 0) { return null; }
        if (api.ReadArray(handle, _buffer, ref bytes, out var count, out var address) != 0 ||
            bytes > _buffer.Length || count > bytes / EngineItemBytes) { return "PdhPartialUnavailable"; }
        if (count > MaximumThermalZones) { return "PdhCounterLimit"; }

        var span = _buffer.AsSpan(0, (int)bytes);
        var length = (int)count * EngineItemBytes;
        var zones = new Dictionary<string, double?>((int)count, StringComparer.Ordinal);
        for (var index = 0; index < length; index += EngineItemBytes)
        {
            var row = span.Slice(index, EngineItemBytes);
            if (!TryGetName(span, row, length, address, out var name) || name.Length is < 2 or > 30 || name[0] != '\\') { continue; }
            var normalized = name[1..].ToString().ToUpperInvariant();
            if (!PerformanceCounterReading.IsAcpiZonePath(normalized)) { continue; }
            // Windows reports Kelvin in the standard counter and tenths of a kelvin in the high-precision counter.
            var kelvin = BinaryPrimitives.ReadDoubleLittleEndian(row[16..]) / (_thermal != 0 ? 10 : 1);
            double? celsius = BinaryPrimitives.ReadUInt32LittleEndian(row[8..]) <= 1 && kelvin is >= 273.15 and <= 423.15
                ? Math.Round(kelvin - 273.15, _thermal != 0 ? 1 : 0) : null;
            var alias = "acpi-" + normalized;
            if (!zones.TryAdd(alias, celsius)) { zones[alias] = null; }
        }
        const PerformanceCounterKind kind = PerformanceCounterKind.AcpiThermalZoneTemperature;
        var spec = PerformanceCounterReading.Specification(kind);
        foreach (var (alias, value) in zones)
        {
            values.Add(value is { } temperature ? Reading(kind, alias, temperature, utc)
                : new(kind, alias, new(spec.Metric, null, spec.Unit, utc, spec.Source, MeasurementQuality.Unavailable, "PdhCounterUnavailable")));
        }
        return zones.Count != count || zones.Values.Any(value => value is null) ? "PdhPartialUnavailable" : null;
    }

    private void AddCpuProbe(nint handle, PerformanceCounterKind kind, DateTimeOffset utc, List<PerformanceCounterReading> values)
    {
        var bytes = (uint)_buffer.Length;
        if (handle == 0 || api.ReadArray(handle, _buffer, ref bytes, out var count, out var address) != 0 ||
            bytes > _buffer.Length || count > bytes / EngineItemBytes) { return; }
        var span = _buffer.AsSpan(0, (int)bytes);
        var length = (int)count * EngineItemBytes;
        var seen = new HashSet<(int Group, int Processor)>();
        double? maximum = null;
        for (var index = 0; index < length; index += EngineItemBytes)
        {
            var row = span.Slice(index, EngineItemBytes);
            if (!TryGetName(span, row, length, address, out var name) ||
                !TryLogicalProcessor(name, out var group, out var processor, out var aggregate)) { return; }
            if (aggregate) { continue; }
            var value = BinaryPrimitives.ReadDoubleLittleEndian(row[16..]);
            if (!seen.Add((group, processor)) || seen.Count > MaximumLogicalProcessors ||
                BinaryPrimitives.ReadUInt32LittleEndian(row[8..]) > 1 ||
                (kind == PerformanceCounterKind.WindowsPdhReportedFrequency ? value is not (> 0 and <= 20_000) : value is not (>= 0 and <= 1000)))
            { return; }
            maximum = Math.Max(maximum ?? value, value);
        }
        if (maximum is { } observed) { values.Add(Reading(kind, "cpu-pdh-maximum", observed, utc)); }
    }

    private string? AddLogicalCpu(DateTimeOffset utc, List<PerformanceCounterReading> values)
    {
        var bytes = (uint)_buffer.Length;
        if (_logicalCpu == 0 || api.ReadArray(_logicalCpu, _buffer, ref bytes, out var count, out var address) != 0 ||
            bytes > _buffer.Length || count > bytes / EngineItemBytes) { return "PdhLogicalCpuUnavailable"; }
        var span = _buffer.AsSpan(0, (int)bytes);
        var length = (int)count * EngineItemBytes;
        var first = values.Count;
        var seen = new HashSet<(int, int)>();
        for (var i = 0; i < length; i += EngineItemBytes)
        {
            var item = span.Slice(i, EngineItemBytes);
            if (!TryGetName(span, item, length, address, out var name) ||
                !TryLogicalProcessor(name, out var group, out var processor, out var aggregate))
            {
                values.RemoveRange(first, values.Count - first);
                return "PdhLogicalCpuUnavailable";
            }
            if (aggregate) { continue; }
            var duplicate = !seen.Add((group, processor));
            if (duplicate || seen.Count > MaximumLogicalProcessors)
            {
                values.RemoveRange(first, values.Count - first);
                return duplicate ? "PdhLogicalCpuUnavailable" : "PdhLogicalCpuLimit";
            }
            var status = BinaryPrimitives.ReadUInt32LittleEndian(item[8..]);
            var value = BinaryPrimitives.ReadDoubleLittleEndian(item[16..]);
            var alias = string.Create(CultureInfo.InvariantCulture, $"cpu-{group:000}-{processor:00}");
            if (status <= 1 && value is >= 0 and <= 100)
            {
                values.Add(Reading(PerformanceCounterKind.LogicalProcessorUtilization, alias, value, utc));
            }
            else
            {
                var (metric, unit, source) = PerformanceCounterReading.Specification(PerformanceCounterKind.LogicalProcessorUtilization);
                values.Add(new(PerformanceCounterKind.LogicalProcessorUtilization, alias,
                    new(metric, null, unit, utc, source, MeasurementQuality.Unavailable, "PdhCounterUnavailable")));
            }
        }
        return seen.Count > 0 ? null : "PdhLogicalCpuUnavailable";
    }

    internal static bool TryLogicalProcessor(ReadOnlySpan<char> name, out int group, out int processor, out bool aggregate)
    {
        group = processor = 0;
        aggregate = name.SequenceEqual("_Total");
        if (aggregate) { return true; }
        var separator = name.IndexOf(',');
        if (separator is < 1 or > 3 ||
            !int.TryParse(name[..separator], NumberStyles.None, CultureInfo.InvariantCulture, out group) || group >= 256)
        { return false; }
        var suffix = name[(separator + 1)..];
        aggregate = suffix.SequenceEqual("_Total");
        return aggregate || (suffix.Length <= 2 &&
            int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out processor) && processor < 64);
    }

    private nint Add(string path) => Add(path, out _);
    private nint Add(string path, out string? failure)
    {
        var status = api.AddEnglish(_query, path, out var handle);
        failure = status == 0 ? handle == 0 ? "PdhCounterHandleUnavailable" : null : RateFailure(status);
        return status == 0 ? handle : 0;
    }
    private static string RateFailure(uint status) => status is 5 or 0xC0000BDB ? "AccessDenied"
        : "PdhStatus" + status.ToString("X8", CultureInfo.InvariantCulture);

    private bool AddRate(nint handle, PerformanceCounterKind kind, DateTimeOffset utc, List<PerformanceCounterReading> values, string? addFailure)
    {
        string? failure = addFailure;
        if (handle != 0)
        {
            var status = api.Value(handle, out var type, out var value);
            failure = status != 0 ? RateFailure(status) : value.Status > 1 ? RateFailure(value.Status)
                : type != 0x10410500 ? "PdhCounterTypeUnsupported"
                : !double.IsFinite(value.Value) || value.Value < 0 ? "PdhCounterValueInvalid" : null;
            if (failure is null) { values.Add(Reading(kind, "disk-total", value.Value, utc)); return true; }
        }
        var spec = PerformanceCounterReading.Specification(kind);
        values.Add(new(kind, "disk-total", new(spec.Metric, null, spec.Unit, utc, spec.Source,
            failure is "PdhCounterTypeUnsupported" or "PdhCounterValueInvalid" ? MeasurementQuality.Invalid : MeasurementQuality.Unavailable,
            failure ?? "PdhCounterUnavailable")));
        return false;
    }

    private bool AddGpu(Guid session, DateTimeOffset priorUtc, DateTimeOffset utc, List<PerformanceCounterReading> values,
        IReadOnlyDictionary<ulong, string>? adapterAliases, CancellationToken token, out bool processLimit)
    {
        processLimit = false;
        var before = values.Count;
        var adapterEngines = adapterAliases is { Count: > 0 } ? new Dictionary<(ulong Luid, int Engine), double?>() : null;
        var processAdapters = new Dictionary<int, HashSet<ulong>?>();
        var bytes = (uint)_buffer.Length;
        if (_gpu == 0 || api.ReadArray(_gpu, _buffer, ref bytes, out var count, out var address) != 0 ||
            bytes > _buffer.Length || !ReadGpuChannels(_buffer.AsSpan(0, (int)bytes), count, address, out var peaks, adapterEngines, processAdapters, out processLimit)) { return false; }

        if (adapterEngines is not null && adapterAliases is not null)
        {
            foreach (var (key, alias) in adapterAliases)
            {
                if (alias.Length == 0) { continue; }
                var peak = ReadAdapterEnginePeak(adapterEngines, key);
                if (peak is { } load) { values.Add(Reading(PerformanceCounterKind.OverviewAdapterGpuLoad, alias, load, utc)); }
            }
        }
        foreach (var (pid, peak) in peaks)
        {
            token.ThrowIfCancellationRequested();
            if (peak is not { } value) { continue; }
            try
            {
                using var process = Process.GetProcessById(pid);
                var born = process.StartTime.ToUniversalTime();
                // A PID reused since the previous collection cannot inherit another process's rate.
                if (born.Ticks <= priorUtc.UtcTicks)
                {
                    var alias = PerformanceCounterReading.ProcessGpuAlias(session, pid, born.Ticks);
                    var mapped = value > 0 && processAdapters.TryGetValue(pid, out var luids) && luids is { Count: > 0 } && adapterAliases is not null
                        ? luids.Select(key => adapterAliases.GetValueOrDefault(key)).ToArray() : null;
                    if (mapped?.Any(alias => string.IsNullOrEmpty(alias)) == true) { mapped = null; }
                    var spec = PerformanceCounterReading.Specification(PerformanceCounterKind.OverviewProcessGpu);
                    values.Add(new(PerformanceCounterKind.OverviewProcessGpu, alias,
                        new(spec.Metric, value, spec.Unit, utc, spec.Source, MeasurementQuality.Measured), processAdapterAliases: mapped!));
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
            {
                // An exited or protected process cannot safely be correlated.
            }
        }
        return values.Count > before;
    }

    // PDH_FMT_COUNTERVALUE_ITEM_W on x64; the returned pointer is used only as a checked buffer offset.
    internal static bool TryReadGpuPeaks(ReadOnlySpan<byte> buffer, uint count, ulong address, out Dictionary<int, double?> peaks, Dictionary<(ulong Luid, int Engine), double?>? adapterEngines = null, Dictionary<int, HashSet<ulong>?>? processAdapters = null)
    {
        return ReadGpuChannels(buffer, count, address, out peaks, adapterEngines, processAdapters, out var processLimit) && !processLimit;
    }

    private static bool ReadGpuChannels(ReadOnlySpan<byte> buffer, uint count, ulong address, out Dictionary<int, double?> peaks,
        Dictionary<(ulong Luid, int Engine), double?>? adapterEngines, Dictionary<int, HashSet<ulong>?>? processAdapters, out bool processLimit)
    {
        processLimit = false;
        peaks = [];
        if (count > MaximumEngines || count > (uint)(buffer.Length / EngineItemBytes)) { return false; }
        var seenEngines = adapterEngines is null ? null : new HashSet<(ulong Luid, int Engine, int Pid)>();
        var tableLength = (int)count * EngineItemBytes;
        for (var index = 0; index < tableLength; index += EngineItemBytes)
        {
            var item = buffer.Slice(index, EngineItemBytes);
            if (!TryGetName(buffer, item, tableLength, address, out var name)) { return false; }
            if (!name.StartsWith("pid_", StringComparison.Ordinal)) { continue; }
            var separator = name[4..].IndexOf("_luid_", StringComparison.Ordinal);
            if (separator < 1 || !int.TryParse(name.Slice(4, separator), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) || pid < 0) { continue; }

            var status = BinaryPrimitives.ReadUInt32LittleEndian(item[8..]);
            var value = BinaryPrimitives.ReadDoubleLittleEndian(item[16..]);
            var valid = status <= 1 && double.IsFinite(value) && value is >= 0 and <= 100;
            if (adapterEngines is not null && TryReadAdapter(name[(separator + 5)..], out var luid, out var suffix) &&
                suffix.StartsWith("_eng_", StringComparison.Ordinal))
            {
                var end = suffix[5..].IndexOf('_');
                if (end > 0 && int.TryParse(suffix.Slice(5, end), NumberStyles.None, CultureInfo.InvariantCulture, out var engine))
                {
                    var key = (luid, engine);
                    if (!adapterEngines.TryGetValue(key, out var current)) { current = 0; }
                    var unique = seenEngines!.Add((luid, engine, pid));
                    adapterEngines[key] = valid && unique ? current + value : null;
                }
            }
            if (pid == 0 || processLimit) { continue; }
            if (peaks.Count >= MaximumProcesses && !peaks.ContainsKey(pid))
            {
                // Keep validating every engine for adapter totals. No process lookup on overflow.
                processLimit = true;
                peaks.Clear();
                processAdapters?.Clear();
                continue;
            }
            // Process load includes every engine. Only positive, identified 3D work can
            // locate a render adapter. A display copy alone is common on hybrid laptops.
            if (processAdapters is not null)
            {
                if (!valid) { processAdapters[pid] = null; }
                else if (value > 0 && name.EndsWith("_engtype_3D", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadAdapter(name[(separator + 5)..], out var renderLuid, out var renderSuffix) &&
                        renderSuffix.Length > 5 + "_engtype_3D".Length && renderSuffix.StartsWith("_eng_", StringComparison.Ordinal) &&
                        int.TryParse(renderSuffix[5..^"_engtype_3D".Length], NumberStyles.None, CultureInfo.InvariantCulture, out _))
                    { AddActiveAdapter(processAdapters, pid, renderLuid); }
                    else { processAdapters[pid] = null; }
                }
            }
            if (peaks.TryGetValue(pid, out var previous))
            {
                peaks[pid] = valid && previous is { } peak ? Math.Max(peak, value) : null;
            }
            else
            {
                peaks.Add(pid, valid ? value : null);
            }
        }
        return true;
    }

    private static void AddActiveAdapter(Dictionary<int, HashSet<ulong>?> mapping, int pid, ulong luid)
    {
        if (!mapping.TryGetValue(pid, out var adapters)) { mapping[pid] = adapters = []; }
        if (adapters is null) { return; }
        adapters.Add(luid);
        if (adapters.Count > 8) { mapping[pid] = null; }
    }
    internal static double? ReadAdapterEnginePeak(IReadOnlyDictionary<(ulong Luid, int Engine), double?> engines, ulong luid)
    {
        double? peak = null;
        foreach (var (key, total) in engines)
        {
            if (key.Luid != luid) { continue; }
            if (total is not (>= 0 and <= 100)) { return null; }
            peak = Math.Max(peak ?? 0, total.Value);
        }
        return peak;
    }

    private void AddAdapterMemory(nint handle, PerformanceCounterKind kind, DateTimeOffset utc, List<PerformanceCounterReading> values,
        IReadOnlyDictionary<ulong, string> aliases)
    {
        var bytes = (uint)_buffer.Length;
        if (handle == 0 || api.ReadArray(handle, _buffer, ref bytes, out var count, out var address) != 0 ||
            bytes > _buffer.Length || count > 64 || count > bytes / EngineItemBytes) { return; }
        var span = _buffer.AsSpan(0, (int)bytes);
        var tableLength = (int)count * EngineItemBytes;
        var samples = new Dictionary<ulong, double?>();
        for (var index = 0; index < tableLength; index += EngineItemBytes)
        {
            var item = span.Slice(index, EngineItemBytes);
            if (!TryGetName(span, item, tableLength, address, out var name)) { return; }
            if (!TryReadAdapter(name, out var luid, out var suffix) || !suffix.IsEmpty ||
                !aliases.TryGetValue(luid, out var alias) || alias.Length == 0) { continue; }
            var value = BinaryPrimitives.ReadDoubleLittleEndian(item[16..]);
            var valid = BinaryPrimitives.ReadUInt32LittleEndian(item[8..]) <= 1 && value is >= 0 and <= 9_007_199_254_740_991d &&
                value == Math.Truncate(value);
            if (!samples.TryAdd(luid, valid ? value : null)) { samples[luid] = null; }
        }
        foreach (var (luid, data) in samples)
        {
            if (data is { } value) { values.Add(Reading(kind, aliases[luid], value, utc)); }
        }
    }

    private static bool TryGetName(ReadOnlySpan<byte> buffer, ReadOnlySpan<byte> item, int tableLength, ulong address, out ReadOnlySpan<char> name)
    {
        var pointer = BinaryPrimitives.ReadUInt64LittleEndian(item);
        name = default;
        if (pointer < address || ((pointer - address) & 1) != 0 ||
            pointer - address < (ulong)tableLength || pointer - address >= (ulong)buffer.Length) { return false; }
        var start = (int)(pointer - address);
        var characters = MemoryMarshal.Cast<byte, char>(buffer.Slice(start, Math.Min(buffer.Length - start, 384)));
        var end = characters.IndexOf('\0');
        if (end < 0) { return false; }
        name = characters[..end];
        return true;
    }

    internal static bool TryReadAdapter(ReadOnlySpan<char> name, out ulong luid, out ReadOnlySpan<char> suffix)
    {
        luid = 0;
        suffix = default;
        const string prefix = "luid_0x";
        const string lowPart = "_0x";
        const string physicalZero = "_phys_0";
        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { return false; }
        var highStart = prefix.Length;
        var separator = name[highStart..].IndexOf(lowPart, StringComparison.OrdinalIgnoreCase);
        if (separator is < 1 or > 8 ||
            !uint.TryParse(name.Slice(highStart, separator), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var high)) { return false; }
        var lowStart = highStart + separator + lowPart.Length;
        var physical = name[lowStart..].IndexOf(physicalZero, StringComparison.OrdinalIgnoreCase);
        if (physical is < 1 or > 8 ||
            !uint.TryParse(name.Slice(lowStart, physical), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var low)) { return false; }
        suffix = name[(lowStart + physical + physicalZero.Length)..];
        if (!suffix.IsEmpty && suffix[0] != '_') { return false; }
        luid = ((ulong)high << 32) | low;
        return true;
    }

    private static PerformanceCounterReading Reading(PerformanceCounterKind kind, string alias, double value, DateTimeOffset utc)
    {
        var (metric, unit, source) = PerformanceCounterReading.Specification(kind);
        return new(kind, alias, new(metric, value, unit, utc, source, MeasurementQuality.Measured));
    }

    public void Dispose()
    {
        var query = _query;
        _query = 0;
        if (query != 0 && api.Close(query) != 0) { throw new InvalidOperationException("PdhCloseQueryFailed"); }
    }
}

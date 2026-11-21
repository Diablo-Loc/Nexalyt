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
internal sealed class OverviewPdhReader(IPdhArrayApi api, TimeProvider time) : IDisposable
{
    private const int MaximumEngines = 2048;
    private const int MaximumProcesses = 96;
    private const int EngineItemBytes = 24;
    private readonly byte[] _buffer = new byte[PdhReader.MaximumBufferBytes];
    private nint _query, _gpu, _read, _write;
    private bool _opened;
    private long? _previous;
    private DateTimeOffset _previousUtc;

    internal PerformanceCounterSnapshot Capture(Guid session, string provider, long sequence, CancellationToken token)
    {
        var started = time.GetTimestamp();
        var utc = time.GetUtcNow();
        var readings = new List<PerformanceCounterReading>();
        string? reason;
        try
        {
            token.ThrowIfCancellationRequested();
            reason = Sample(session, started, utc, readings, token);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            _opened = true;
            reason = "PdhApiUnavailable";
        }

        token.ThrowIfCancellationRequested();
        return new(session, provider, sequence, started, time.GetTimestamp(), time.TimestampFrequency, utc,
            readings.Count == 0 ? MeasurementQuality.Unavailable : MeasurementQuality.Measured, readings, reason);
    }

    private string? Sample(Guid session, long now, DateTimeOffset utc, List<PerformanceCounterReading> values, CancellationToken token)
    {
        if (!_opened)
        {
            _opened = true;
            if (api.Open(out var query) == 0 && query != 0)
            {
                _query = query;
                _read = Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
                _write = Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
                _gpu = Add(@"\GPU Engine(*)\Utilization Percentage");
            }
        }

        if (_query == 0 || (_read == 0 && _write == 0 && _gpu == 0)) { return "PdhCounterUnavailable"; }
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
        var hasRead = AddRate(_read, PerformanceCounterKind.OverviewDiskRead, utc, values);
        var hasWrite = AddRate(_write, PerformanceCounterKind.OverviewDiskWrite, utc, values);
        var hasGpu = AddGpu(session, priorUtc, utc, values, token);
        return hasRead && hasWrite && hasGpu ? null :
            values.Count == 0 ? "PdhCounterUnavailable" : "PdhPartialUnavailable";
    }

    private nint Add(string path) => api.AddEnglish(_query, path, out var handle) == 0 ? handle : 0;

    private bool AddRate(nint handle, PerformanceCounterKind kind, DateTimeOffset utc, List<PerformanceCounterReading> values)
    {
        if (handle == 0 || api.Value(handle, out var type, out var value) != 0 || type != 0x10410500 ||
            value.Status > 1 || !double.IsFinite(value.Value) || value.Value < 0) { return false; }
        values.Add(Reading(kind, "disk-total", value.Value, utc));
        return true;
    }

    private bool AddGpu(Guid session, DateTimeOffset priorUtc, DateTimeOffset utc, List<PerformanceCounterReading> values, CancellationToken token)
    {
        var bytes = (uint)_buffer.Length;
        if (_gpu == 0 || api.ReadArray(_gpu, _buffer, ref bytes, out var count, out var address) != 0 ||
            bytes > _buffer.Length || !TryReadGpuPeaks(_buffer.AsSpan(0, (int)bytes), count, address, out var peaks)) { return false; }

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
                    values.Add(Reading(PerformanceCounterKind.OverviewProcessGpu, alias, value, utc));
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
            {
                // An exited or protected process cannot safely be correlated.
            }
        }
        return true;
    }

    // PDH_FMT_COUNTERVALUE_ITEM_W on x64; the returned pointer is used only as a checked buffer offset.
    internal static bool TryReadGpuPeaks(ReadOnlySpan<byte> buffer, uint count, ulong address, out Dictionary<int, double?> peaks)
    {
        peaks = [];
        if (count > MaximumEngines || count > (uint)(buffer.Length / EngineItemBytes)) { return false; }
        var tableLength = (int)count * EngineItemBytes;
        for (var index = 0; index < tableLength; index += EngineItemBytes)
        {
            var item = buffer.Slice(index, EngineItemBytes);
            var pointer = BinaryPrimitives.ReadUInt64LittleEndian(item);
            if (pointer < address || ((pointer - address) & 1) != 0 ||
                pointer - address < (ulong)tableLength || pointer - address >= (ulong)buffer.Length) { return false; }
            var nameStart = (int)(pointer - address);
            var name = MemoryMarshal.Cast<byte, char>(buffer.Slice(nameStart, Math.Min(buffer.Length - nameStart, 384)));
            var end = name.IndexOf('\0');
            if (end < 0) { return false; }
            name = name[..end];
            if (!name.StartsWith("pid_", StringComparison.Ordinal)) { continue; }
            var separator = name[4..].IndexOf("_luid_", StringComparison.Ordinal);
            if (separator < 1 || !int.TryParse(name.Slice(4, separator), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) || pid <= 0) { continue; }

            var status = BinaryPrimitives.ReadUInt32LittleEndian(item[8..]);
            var value = BinaryPrimitives.ReadDoubleLittleEndian(item[16..]);
            var valid = status <= 1 && double.IsFinite(value) && value is >= 0 and <= 100;
            if (peaks.TryGetValue(pid, out var previous))
            {
                peaks[pid] = valid && previous is { } peak ? Math.Max(peak, value) : null;
            }
            else
            {
                if (peaks.Count >= MaximumProcesses) { return false; }
                peaks.Add(pid, valid ? value : null);
            }
        }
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

using System.Collections.ObjectModel;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

// Not registered by Desktop. Call only from a reviewed non-UI worker after activation gates.
// Three sequential reads, no queue/retry/background task. Cancellation cannot interrupt P/Invoke.
public sealed class WindowsObservationProvider : IObservationProvider
{
    public const string ProviderId = "windows-system/v1";
    private static readonly ReadOnlyCollection<MetricCapability> SupportedMetrics = Array.AsReadOnly<MetricCapability>(
    [
        new("cpu.utilization", "%", "GetSystemTimes", "system-single-processor-group"),
        new("memory.physical.used.percent", "%", "GlobalMemoryStatusEx", "system-physical-memory"),
        new("battery.remaining", "%", "GetSystemPowerStatus", "system-battery"),
    ]);

    private readonly IWindowsSystemReader _reader;
    private readonly bool _includeBattery;
    private static readonly ReadOnlyCollection<MetricCapability> CpuMemoryMetrics = Array.AsReadOnly(
        SupportedMetrics.Take(2).ToArray());
    private readonly TimeProvider _time;
    private readonly Guid _sessionId;
    private readonly TimeSpan _maximumCpuInterval;
    private readonly long _timestampFrequency;
    private CpuCounters? _previousCpu;
    private long _previousCpuTimestamp;
    private DateTimeOffset _previousCpuUtc;
    private long _sequence;
    private long _discardedReadCount;
    private int _reading;

    public WindowsObservationProvider(
        IWindowsSystemReader reader, TimeProvider timeProvider, Guid sessionId, TimeSpan maximumCpuInterval,
        bool includeBattery = true)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("Use a new session for start/resume/device changes.", nameof(sessionId));
        }

        if (maximumCpuInterval <= TimeSpan.Zero || maximumCpuInterval > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(nameof(maximumCpuInterval));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeProvider.TimestampFrequency);
        _reader = reader;
        _includeBattery = includeBattery;
        _time = timeProvider;
        _sessionId = sessionId;
        _maximumCpuInterval = maximumCpuInterval;
        _timestampFrequency = timeProvider.TimestampFrequency;
    }

    public string Id => ProviderId;
    public static IReadOnlyList<MetricCapability> CpuMemoryCapabilities => CpuMemoryMetrics;
    public IReadOnlyList<MetricCapability> Capabilities => _includeBattery ? SupportedMetrics : CpuMemoryMetrics;

    public ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref _reading, 1, 0) != 0)
        {
            throw new InvalidOperationException("ObservationReadAlreadyInProgress");
        }

        try
        {
            if (_time.TimestampFrequency != _timestampFrequency)
            {
                throw new InvalidOperationException("MonotonicFrequencyChanged");
            }

            var sequence = checked(_sequence++);
            var cpu = Capture(SupportedMetrics[0], _reader.ReadCpu, CalculateCpu, sequence, cancellationToken);
            var memory = Capture(SupportedMetrics[1], _reader.ReadPhysicalMemory,
                (snapshot, _, _) => (SystemMetricCalculations.PhysicalMemoryUsedPercent(
                    snapshot.TotalBytes, snapshot.AvailableBytes), null), sequence, cancellationToken);
            MetricObservation[] values;
            if (_includeBattery)
            {
                var battery = Capture(SupportedMetrics[2], _reader.ReadBattery,
                    (snapshot, _, _) => (SystemMetricCalculations.BatteryRemainingPercent(
                        snapshot.Flags, snapshot.RemainingPercent), null), sequence, cancellationToken);
                values = [cpu, memory, battery];
            }
            else { values = [cpu, memory]; }
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<MetricObservation> observations = Array.AsReadOnly(values);
            return ValueTask.FromResult(observations);
        }
        catch
        {
            // A partial/cancelled attempt is discarded as a whole; never bridge its CPU baseline.
            _previousCpu = null;
            _discardedReadCount = checked(_discardedReadCount + 1);
            throw;
        }
        finally
        {
            Volatile.Write(ref _reading, 0);
        }
    }

    private MetricObservation Capture<T>(MetricCapability capability, Func<WindowsReadResult<T>> read,
        Func<T, long, DateTimeOffset, (MetricCalculation Calculation, long? Interval)> calculate,
        long sequence, CancellationToken cancellationToken) where T : struct
    {
        cancellationToken.ThrowIfCancellationRequested();
        var started = _time.GetTimestamp();
        WindowsReadResult<T> result;
        try
        {
            result = read();
        }
        catch (DllNotFoundException)
        {
            result = new WindowsReadResult<T>("NativeLibraryUnavailable");
        }
        catch (EntryPointNotFoundException)
        {
            result = new WindowsReadResult<T>("NativeEntryPointUnavailable");
        }
        catch (BadImageFormatException)
        {
            result = new WindowsReadResult<T>("NativeArchitectureMismatch");
        }
        catch (UnauthorizedAccessException)
        {
            result = new WindowsReadResult<T>("AccessDenied");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var completed = _time.GetTimestamp();
        var utc = _time.GetUtcNow();
        if (_time.TimestampFrequency != _timestampFrequency)
        {
            throw new InvalidOperationException("MonotonicFrequencyChanged");
        }

        // A broken monotonic clock cannot produce a valid envelope. No clamping/fabrication.
        if (started < 0 || completed < started)
        {
            throw new InvalidOperationException("MonotonicClockDiscontinuity");
        }

        MetricCalculation calculation;
        long? interval = null;
        if (result.Value is { } snapshot)
        {
            (calculation, interval) = calculate(snapshot, completed, utc);
        }
        else
        {
            calculation = MetricCalculation.Unavailable(result.Reason!);
            if (capability.MetricId == "cpu.utilization")
            {
                _previousCpu = null;
            }
        }

        var quality = calculation.Status switch
        {
            CalculationStatus.Valid => MeasurementQuality.Measured,
            CalculationStatus.Invalid => MeasurementQuality.Invalid,
            _ => MeasurementQuality.Unavailable,
        };
        var measurement = new Measurement(capability.MetricId, calculation.Value, capability.Unit,
            utc, Id, quality, calculation.ReasonCode);
        return new MetricObservation(_sessionId, "local-system", "0.1.0-dev", capability, sequence,
            started, completed, _timestampFrequency, interval, _discardedReadCount, measurement);
    }

    private (MetricCalculation Calculation, long? Interval) CalculateCpu(
        CpuSnapshot snapshot, long timestamp, DateTimeOffset utc)
    {
        long? interval = null;
        string? discontinuity = null;
        if (_previousCpu.HasValue)
        {
            if (timestamp <= _previousCpuTimestamp || utc < _previousCpuUtc)
            {
                discontinuity = "CpuClockDiscontinuity";
            }
            else
            {
                interval = timestamp - _previousCpuTimestamp;
                var elapsedSeconds = (decimal)interval.Value / _timestampFrequency;
                // UTC is correlation metadata, never a rate denominator. A >1s discrepancy
                // with the monotonic clock segments the series; this is a policy tolerance.
                if (Math.Abs((utc - _previousCpuUtc).Ticks / (decimal)TimeSpan.TicksPerSecond - elapsedSeconds) > 1)
                {
                    discontinuity = "CpuClockDiscontinuity";
                }
                else if (elapsedSeconds > _maximumCpuInterval.Ticks / (decimal)TimeSpan.TicksPerSecond)
                {
                    discontinuity = "CpuSamplingGap";
                }
            }
        }

        var calculation = SystemMetricCalculations.CpuUtilization(
            discontinuity is null ? _previousCpu : null, snapshot.Counters, snapshot.ProcessorGroupCount);
        if (discontinuity is not null && calculation.Status != CalculationStatus.Invalid && snapshot.ProcessorGroupCount == 1)
        {
            calculation = MetricCalculation.Unavailable(discontinuity);
        }

        // Do not retain bad counters or ambiguous processor groups as a future baseline.
        _previousCpu = calculation.Status == CalculationStatus.Invalid || snapshot.ProcessorGroupCount != 1
            ? null : snapshot.Counters;
        _previousCpuTimestamp = timestamp;
        _previousCpuUtc = utc;
        return (calculation, calculation.Status == CalculationStatus.Valid ? interval : null);
    }
}

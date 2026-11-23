using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Desktop;

public sealed record ProcessResourceRow(string Name, int ProcessCount, long WorkingSetBytes, double? CpuPercent, int CpuSampleCount)
{
    public double? GpuPercent { get; init; }
    public string GpuDisplay => GpuPercent is { } percent ? percent.ToString("0.0", CultureInfo.CurrentCulture) + "%" : "—";
    public string GpuHint => GpuPercent.HasValue
        ? "Windows PDH · tải engine cao nhất trong các tiến trình đo được của nhóm."
        : "Chưa có mẫu GPU hợp lệ khớp với tiến trình hiện tại.";
    public string DisplayName => ProcessCount > 1 ? $"{Name} ({ProcessCount})" : Name;
    public string CpuDisplay
    {
        get
        {
            if (CpuPercent is not { } percent) { return "N/A"; }
            if (CpuSampleCount == ProcessCount) { return percent.ToString("0.0", CultureInfo.CurrentCulture) + "%"; }
            var lowerBound = Math.Floor(percent * 10) / 10;
            return "≥ " + lowerBound.ToString("0.0", CultureInfo.CurrentCulture) + "%";
        }
    }
    public string CpuHint => $"CPU từ {CpuSampleCount}/{ProcessCount} tiến trình qua hai mẫu cùng định danh. N/A khi chưa có cặp hợp lệ hoặc Windows từ chối đọc.";
    public string WorkingSetDisplay =>
        (WorkingSetBytes / 1048576d).ToString("N1", CultureInfo.CurrentCulture) + " MiB";
}

public sealed class ProcessResourceDisplay(ProcessResourceRow initial) : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs ReadingChanged = new(nameof(Reading));
    public event PropertyChangedEventHandler? PropertyChanged;
    public ProcessResourceRow Reading { get; private set; } = initial;

    internal void Update(ProcessResourceRow reading)
    {
        if (Reading == reading) { return; }
        Reading = reading;
        PropertyChanged?.Invoke(this, ReadingChanged);
    }
}

public sealed partial class MainViewModel
{
    private const int MaximumProcessReads = 1024;
    private const int MaximumProcessRows = 5;
    private const int MaximumCpuReads = 128;
    private static readonly TimeSpan ProcessInterval = TimeSpan.FromSeconds(2);
    private const string ProcessIdleStatus = "Tiến trình sẽ cập nhật khi Tổng quan đang Live.";
    private const string ProcessSourceStatus = "Gộp theo tên tiến trình · RAM cư trú · mỗi 2 giây";
    private IReadOnlyDictionary<int, ProcessCpuSample>? _previousProcesses;
    private long? _processReadStartedAt;
    private int _processGeneration;
    private bool _processReadPending;

    internal readonly record struct ProcessGroup(string Name, int Count, long WorkingSetBytes);
    internal readonly record struct ProcessCpuSample(string Name, long StartedUtcTicks, long ObservedAt, long CpuTicks);
    private sealed record ProcessSnapshot(ProcessGroup[] Groups, Dictionary<int, ProcessCpuSample> Cpu);

    private readonly ObservableCollection<ProcessResourceDisplay> _processResources = [];
    public IReadOnlyList<ProcessResourceDisplay> ProcessResources => _processResources;
    internal event Action<long, ProcessResourceRow[]>? ProcessResourcesSampled;
    public string ProcessResourcesStatus { get; private set; } = ProcessIdleStatus;

    internal async Task UpdateProcessResourcesAsync(bool active, CancellationToken cancellationToken)
    {
        if (!active)
        {
            if (_processReadStartedAt is null) { return; }
            _processGeneration++;
            _processReadStartedAt = null;
            _previousProcesses = null;
            PublishProcessResources([], ProcessIdleStatus);
            return;
        }

        if (_processReadPending || cancellationToken.IsCancellationRequested ||
            _processReadStartedAt is { } start && Stopwatch.GetElapsedTime(start) < ProcessInterval) { return; }

        var generation = _processGeneration;
        _processReadPending = true;
        _processReadStartedAt = Stopwatch.GetTimestamp();
        try
        {
            var current = await Task.Run(() => ReadProcessResources(cancellationToken), cancellationToken);
            if (generation != _processGeneration || cancellationToken.IsCancellationRequested) { return; }
            var rows = SummarizeProcessResources(current.Groups, _previousProcesses, current.Cpu, Environment.ProcessorCount,
                _counterSnapshot is { } snapshot && _time.GetUtcNow() - snapshot.TimestampUtc <= _displayMaximumAge ? snapshot : null);
            _previousProcesses = current.Cpu;
            ProcessResourcesSampled?.Invoke(Stopwatch.GetTimestamp(), rows);
            PublishProcessResources(rows, rows.Length == 0 ? "N/A · Không có tiến trình đọc được." : ProcessSourceStatus);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            if (generation == _processGeneration && !cancellationToken.IsCancellationRequested)
            {
                _previousProcesses = null;
                PublishProcessResources([], "N/A · Không đọc được danh sách tiến trình.");
            }
        }
        finally { _processReadPending = false; }
    }

    internal static double? ProcessCpuPercentage(long previousTicks, long currentTicks, TimeSpan elapsed, int logicalProcessors)
    {
        if (previousTicks < 0 || currentTicks < previousTicks || elapsed.Ticks <= 0 || logicalProcessors <= 0)
        { return null; }
        var percentage = (currentTicks - previousTicks) * 100d / elapsed.Ticks / logicalProcessors;
        return percentage <= 100 ? percentage : null;
    }

    private void PublishProcessResources(ProcessResourceRow[] rows, string status)
    {
        while (_processResources.Count > rows.Length) { _processResources.RemoveAt(_processResources.Count - 1); }
        for (var i = 0; i < rows.Length; i++)
        {
            if (i < _processResources.Count) { _processResources[i].Update(rows[i]); }
            else { _processResources.Add(new(rows[i])); }
        }
        if (ProcessResourcesStatus == status) { return; }
        ProcessResourcesStatus = status;
        PropertyChanged?.Invoke(this, new(nameof(ProcessResourcesStatus)));
    }

    internal static ProcessResourceRow[] SummarizeProcessResources(IReadOnlyList<ProcessGroup> groups,
        IReadOnlyDictionary<int, ProcessCpuSample>? previous, IReadOnlyDictionary<int, ProcessCpuSample> current,
        int logicalProcessors, PerformanceCounterSnapshot? counters = null)
    {
        var gpu = counters?.Readings.Where(item => item.Kind == PerformanceCounterKind.OverviewProcessGpu &&
            item.Measurement.Quality == MeasurementQuality.Measured && item.Measurement.Value.HasValue)
            .ToDictionary(item => item.Alias, item => item.Measurement.Value!.Value, StringComparer.Ordinal);
        var rows = new ProcessResourceRow[groups.Count];
        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            var coverage = 0;
            var cpu = 0d;
            double? gpuPeak = null;
            foreach (var (id, sample) in current)
            {
                if (!string.Equals(sample.Name, group.Name, StringComparison.OrdinalIgnoreCase) || sample.StartedUtcTicks <= 0) { continue; }
                if (gpu is { Count: > 0 } && counters is not null &&
                    gpu.TryGetValue(PerformanceCounterReading.ProcessGpuAlias(counters.SessionId, id, sample.StartedUtcTicks), out var measured))
                {
                    gpuPeak = Math.Max(gpuPeak ?? measured, measured);
                }

                if (previous?.TryGetValue(id, out var old) != true || old.StartedUtcTicks != sample.StartedUtcTicks ||
                    !string.Equals(old.Name, sample.Name, StringComparison.OrdinalIgnoreCase)) { continue; }
                var value = ProcessCpuPercentage(old.CpuTicks, sample.CpuTicks,
                    Stopwatch.GetElapsedTime(old.ObservedAt, sample.ObservedAt), logicalProcessors);
                if (value is not { } percentage) { continue; }
                coverage++;
                cpu += percentage;
            }

            var name = group.Name.Length > 80 ? group.Name[..80] : group.Name;
            rows[index] = new(name, group.Count, group.WorkingSetBytes, coverage > 0 && cpu <= 100 ? cpu : null, coverage) { GpuPercent = gpuPeak };
        }
        return rows;
    }

    private static ProcessSnapshot ReadProcessResources(CancellationToken cancellationToken)
    {
        var processes = Process.GetProcesses();
        try
        {
            if (processes.Length > MaximumProcessReads)
            {
                throw new InvalidOperationException("Process snapshot exceeds the dashboard limit.");
            }

            var groups = new Dictionary<string, ProcessGroup>(StringComparer.OrdinalIgnoreCase);
            var candidates = new List<(Process Process, string Name)>(processes.Length);
            foreach (var process in processes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var bytes = process.WorkingSet64;
                    if (bytes <= 0) { continue; }
                    var name = process.ProcessName;
                    if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl)) { continue; }
                    groups[name] = groups.TryGetValue(name, out var current)
                        ? current with { Count = current.Count + 1, WorkingSetBytes = current.WorkingSetBytes + bytes }
                        : new(name, 1, bytes);
                    candidates.Add((process, name));
                }
                catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    // Process exit or insufficient query rights.
                }
            }

            var top = groups.Values.OrderByDescending(group => group.WorkingSetBytes)
                .ThenBy(group => group.Name, StringComparer.OrdinalIgnoreCase).Take(MaximumProcessRows).ToArray();
            var shownNames = top.Select(group => group.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var samples = new Dictionary<int, ProcessCpuSample>(MaximumCpuReads);
            var cpuReads = 0;
            foreach (var (process, name) in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!shownNames.Contains(name)) { continue; }
                if (cpuReads++ >= MaximumCpuReads) { break; }
                try
                {
                    var started = process.StartTime.ToUniversalTime().Ticks;
                    var cpu = process.TotalProcessorTime.Ticks;
                    samples.Add(process.Id, new(name, started, Stopwatch.GetTimestamp(), cpu));
                }
                catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    // Report partial CPU coverage; keep this process in the RAM group.
                }
            }
            return new(top, samples);
        }
        finally
        {
            foreach (var process in processes) { process.Dispose(); }
        }
    }
}

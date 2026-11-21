using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Nexalyt.Desktop;

public sealed record ProcessResourceRow(string Name, long WorkingSetBytes, double? CpuPercent)
{
    public string CpuDisplay => CpuPercent?.ToString("0.0", CultureInfo.CurrentCulture) is { } value ? value + "%" : "N/A";
    public string WorkingSetDisplay =>
        (WorkingSetBytes / 1048576d).ToString("N1", CultureInfo.CurrentCulture) + " MiB";
}

public sealed partial class MainViewModel
{
    private const int MaximumProcessReads = 1024;
    private const int MaximumProcessRows = 5;
    private static readonly TimeSpan ProcessInterval = TimeSpan.FromSeconds(2);
    private const string ProcessIdleStatus = "Tiến trình sẽ cập nhật khi Tổng quan đang Live.";
    private const string ProcessSourceStatus = "RAM cư trú · cập nhật mỗi 2 giây khi Live";
    private IReadOnlyList<ProcessSample> _previousProcesses = [];
    private long? _processReadStartedAt;
    private int _processGeneration;
    private bool _processReadPending;

    private readonly record struct ProcessSample(int Id, long StartedUtcTicks, long ObservedAt,
        long CpuTicks, string Name, long WorkingSetBytes);

    public IReadOnlyList<ProcessResourceRow> ProcessResources { get; private set; } = [];
    public string ProcessResourcesStatus { get; private set; } = ProcessIdleStatus;

    internal async Task UpdateProcessResourcesAsync(bool active, CancellationToken cancellationToken)
    {
        if (!active)
        {
            if (_processReadStartedAt is null) { return; }
            _processGeneration++;
            _processReadStartedAt = null;
            _previousProcesses = [];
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
            var rows = new ProcessResourceRow[current.Length];
            for (var i = 0; i < current.Length; i++)
            {
                var sample = current[i];
                double? percentage = null;
                foreach (var previous in _previousProcesses)
                {
                    if (sample.Id != previous.Id || sample.StartedUtcTicks == 0 ||
                        sample.StartedUtcTicks != previous.StartedUtcTicks) { continue; }
                    percentage = ProcessCpuPercentage(previous.CpuTicks, sample.CpuTicks,
                        Stopwatch.GetElapsedTime(previous.ObservedAt, sample.ObservedAt), Environment.ProcessorCount);
                    break;
                }
                rows[i] = new(sample.Name, sample.WorkingSetBytes, percentage);
            }
            _previousProcesses = current;
            PublishProcessResources(rows, rows.Length == 0 ? "N/A · Không có tiến trình đọc được." : ProcessSourceStatus);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            if (generation == _processGeneration && !cancellationToken.IsCancellationRequested)
            {
                _previousProcesses = [];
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

    private void PublishProcessResources(IReadOnlyList<ProcessResourceRow> rows, string status)
    {
        ProcessResources = rows;
        PropertyChanged?.Invoke(this, new(nameof(ProcessResources)));
        if (ProcessResourcesStatus == status) { return; }
        ProcessResourcesStatus = status;
        PropertyChanged?.Invoke(this, new(nameof(ProcessResourcesStatus)));
    }

    private static ProcessSample[] ReadProcessResources(CancellationToken cancellationToken)
    {
        var processes = Process.GetProcesses();
        try
        {
            if (processes.Length > MaximumProcessReads)
            {
                throw new InvalidOperationException("Process snapshot exceeds the dashboard limit.");
            }

            var largest = new List<(Process Process, string Name, long Bytes)>(MaximumProcessRows);
            foreach (var process in processes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var bytes = process.WorkingSet64;
                    if (bytes <= 0 || (largest.Count == MaximumProcessRows && bytes <= largest[^1].Bytes)) { continue; }
                    var name = process.ProcessName;
                    if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl)) { continue; }
                    var index = largest.FindIndex(row => row.Bytes < bytes);
                    if (index < 0) { index = largest.Count; }
                    if (largest.Count == MaximumProcessRows) { largest.RemoveAt(MaximumProcessRows - 1); }
                    largest.Insert(index, (process, name.Length > 80 ? name[..80] : name, bytes));
                }
                catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    // Process exit or insufficient query rights.
                }
            }

            var samples = new ProcessSample[largest.Count];
            for (var index = 0; index < largest.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (process, name, bytes) = largest[index];
                long started = 0, cpu = -1;
                try
                {
                    started = process.StartTime.ToUniversalTime().Ticks;
                    cpu = process.TotalProcessorTime.Ticks;
                }
                catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    // The working set remains a valid snapshot even without a CPU reading.
                }
                samples[index] = new(process.Id, started, Stopwatch.GetTimestamp(), cpu, name, bytes);
            }
            return samples;
        }
        finally
        {
            foreach (var process in processes) { process.Dispose(); }
        }
    }
}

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
    public bool IsGameTarget { get; init; }
    public bool WorkingSetAvailable { get; init; } = true;
    public long? CpuWindowStartQpc { get; init; }
    public long? CpuWindowEndQpc { get; init; }
    public long? GpuSampleQpc { get; init; }
    public string EvidenceNote { get; init; } = "Nhóm theo tên; chưa có cửa sổ đo nguồn.";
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
    public string CpuHint => $"CPU từ {CpuSampleCount}/{ProcessCount} tiến trình qua hai mẫu cùng định danh. " +
        (CpuWindowStartQpc is { } a && CpuWindowEndQpc is { } b ? $"Trung bình trong cửa sổ nguồn {Stopwatch.GetElapsedTime(a, b).TotalSeconds:0.00} s; không phải tải tức thời. " : "Chưa có cửa sổ đo nguồn. ") +
        "N/A khi chưa có cặp hợp lệ hoặc Windows từ chối đọc.";
    public string WorkingSetDisplay => WorkingSetAvailable
        ? (WorkingSetBytes / 1048576d).ToString("N1", CultureInfo.CurrentCulture) + " MiB" : "N/A";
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

internal sealed record ProcessResourceSnapshot(long StartedAt, long CompletedAt, ProcessResourceRow[] Rows,
    int Enumerated, int Inspected, int CpuReads, int UnavailableReads, bool Limited, GamingTarget? Target);

public sealed partial class MainViewModel
{
    private const int MaximumProcessReads = 1024;
    private const int MaximumProcessRows = 5;
    private const int MaximumCpuReads = 128;
    private static readonly TimeSpan ProcessInterval = TimeSpan.FromSeconds(2);
    private const string ProcessIdleStatus = "Tiến trình sẽ cập nhật khi Tổng quan đang Live.";
    private IReadOnlyDictionary<int, ProcessCpuSample>? _previousProcesses;
    private long? _processReadStartedAt;
    private int _processGeneration, _processRotation;
    private bool _processReadPending;

    internal readonly record struct ProcessGroup(string Name, int Count, long WorkingSetBytes);
    internal readonly record struct ProcessCpuSample(string Name, long StartedUtcTicks, long ObservedAt, long CpuTicks);
    internal sealed record ProcessSnapshot(long StartedAt, long CompletedAt, ProcessGroup[] Groups,
        Dictionary<int, ProcessCpuSample> Cpu, HashSet<int> PresentIds, int Enumerated, int Inspected,
        int CpuReads, int UnavailableReads, bool Limited, long? TargetWorkingSet);

    private readonly ObservableCollection<ProcessResourceDisplay> _processResources = [];
    public IReadOnlyList<ProcessResourceDisplay> ProcessResources => _processResources;
    internal event Action<ProcessResourceSnapshot>? ProcessResourcesSampled;
    public string ProcessResourcesStatus { get; private set; } = ProcessIdleStatus;

    internal async Task UpdateProcessResourcesAsync(bool active, CancellationToken cancellationToken, GamingTarget? target = null)
    {
        if (!active)
        {
            if (_processReadStartedAt is null) { return; }
            _processGeneration++; _processReadStartedAt = null; _previousProcesses = null;
            PublishProcessResources([], ProcessIdleStatus); return;
        }
        if (_processReadPending || cancellationToken.IsCancellationRequested ||
            _processReadStartedAt is { } start && Stopwatch.GetElapsedTime(start) < ProcessInterval) { return; }
        var generation = _processGeneration;
        _processReadPending = true; _processReadStartedAt = Stopwatch.GetTimestamp();
        try
        {
            var rotation = _processRotation;
            var current = await Task.Run(() => ReadProcessResources(target, rotation, cancellationToken), cancellationToken);
            if (generation != _processGeneration || cancellationToken.IsCancellationRequested) { return; }
            _processRotation = (_processRotation + MaximumCpuReads) % MaximumProcessReads;
            var counters = ProcessCountersAt(_counterSnapshot, current.CompletedAt);
            var all = SummarizeProcessResources(current.Groups, _previousProcesses, current.Cpu, Environment.ProcessorCount, counters);
            var evidence = BuildProcessEvidence(all, _previousProcesses, current, Environment.ProcessorCount, target, counters);
            _previousProcesses = MergeProcessBaselines(_previousProcesses, current);
            // Preserve source time even if the dispatcher was delayed. Never restamp a historical read as fresh.
            ProcessResourcesSampled?.Invoke(new(current.StartedAt, current.CompletedAt, evidence, current.Enumerated,
                current.Inspected, current.CpuReads, current.UnavailableReads, current.Limited, target));
            if (Stopwatch.GetElapsedTime(current.CompletedAt) > _displayMaximumAge)
            { PublishProcessResources([], "N/A · Mẫu tiến trình đến UI quá muộn; dữ liệu nguồn giữ thời điểm gốc."); return; }
            var status = $"RAM cư trú · {current.Inspected}/{current.Enumerated} tiến trình · {current.CpuReads} lượt CPU" +
                (current.Limited || current.UnavailableReads > 0 ? $" · Một phần ({current.UnavailableReads} lượt không đọc được/đã thoát)" : "");
            PublishProcessResources(all.OrderByDescending(r => r.WorkingSetBytes).Take(MaximumProcessRows).ToArray(), status);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception) when (ProcessReadFailure(exception))
        {
            if (generation == _processGeneration && !cancellationToken.IsCancellationRequested)
            { _previousProcesses = null; PublishProcessResources([], "N/A · Không đọc được danh sách tiến trình."); }
        }
        finally { _processReadPending = false; }
    }

    internal static bool ProcessReadFailure(Exception error) => error is InvalidOperationException or Win32Exception or NotSupportedException
        or UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException or ArgumentException;

    internal static PerformanceCounterSnapshot? ProcessCountersAt(PerformanceCounterSnapshot? snapshot, long completed) =>
        snapshot is not null && snapshot.TimestampFrequency == Stopwatch.Frequency && snapshot.CaptureCompleted <= completed &&
        snapshot.CaptureCompleted >= 0 && Stopwatch.GetElapsedTime(snapshot.CaptureCompleted, completed) <= TimeSpan.FromSeconds(5) ? snapshot : null;

    internal static double? ProcessCpuPercentage(long previousTicks, long currentTicks, TimeSpan elapsed, int logicalProcessors)
    {
        if (previousTicks < 0 || currentTicks < previousTicks || elapsed.Ticks <= 0 || logicalProcessors <= 0) { return null; }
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
        ProcessResourcesStatus = status; PropertyChanged?.Invoke(this, new(nameof(ProcessResourcesStatus)));
    }

    internal static ProcessResourceRow[] SummarizeProcessResources(IReadOnlyList<ProcessGroup> groups,
        IReadOnlyDictionary<int, ProcessCpuSample>? previous, IReadOnlyDictionary<int, ProcessCpuSample> current,
        int logicalProcessors, PerformanceCounterSnapshot? counters = null)
    {
        var gpu = counters?.Readings.Where(r => r.Kind == PerformanceCounterKind.OverviewProcessGpu &&
            r.Measurement.Quality == MeasurementQuality.Measured && r.Measurement.Value.HasValue)
            .ToDictionary(r => r.Alias, r => r.Measurement.Value!.Value, StringComparer.Ordinal);
        var rows = new ProcessResourceRow[groups.Count];
        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index]; var coverage = 0; var cpu = 0d;
            double? gpuPeak = null; long? windowStart = null, windowEnd = null;
            foreach (var (id, sample) in current)
            {
                if (!string.Equals(sample.Name, group.Name, StringComparison.OrdinalIgnoreCase) || sample.StartedUtcTicks <= 0) { continue; }
                if (gpu is { Count: > 0 } && counters is not null &&
                    gpu.TryGetValue(PerformanceCounterReading.ProcessGpuAlias(counters.SessionId, id, sample.StartedUtcTicks), out var measured))
                { gpuPeak = Math.Max(gpuPeak ?? measured, measured); }
                if (previous?.TryGetValue(id, out var old) != true || old.StartedUtcTicks != sample.StartedUtcTicks ||
                    !string.Equals(old.Name, sample.Name, StringComparison.OrdinalIgnoreCase) ||
                    Stopwatch.GetElapsedTime(old.ObservedAt, sample.ObservedAt) > TimeSpan.FromSeconds(30)) { continue; }
                var value = ProcessCpuPercentage(old.CpuTicks, sample.CpuTicks,
                    Stopwatch.GetElapsedTime(old.ObservedAt, sample.ObservedAt), logicalProcessors);
                if (value is not { } percentage) { continue; }
                coverage++; cpu += percentage;
                windowStart = Math.Min(windowStart ?? old.ObservedAt, old.ObservedAt);
                windowEnd = Math.Max(windowEnd ?? sample.ObservedAt, sample.ObservedAt);
            }
            rows[index] = new(group.Name, group.Count, group.WorkingSetBytes, coverage > 0 && cpu <= 100 ? cpu : null, coverage)
            {
                GpuPercent = gpuPeak, GpuSampleQpc = gpuPeak.HasValue ? counters?.CaptureCompleted : null,
                CpuWindowStartQpc = windowStart, CpuWindowEndQpc = windowEnd,
                EvidenceNote = "Nhóm theo tên; CPU trung bình trên các cặp thời gian nguồn, không phải tải tức thời tại frame.",
            };
        }
        return rows;
    }

    internal static ProcessResourceRow[] BuildProcessEvidence(ProcessResourceRow[] all,
        IReadOnlyDictionary<int, ProcessCpuSample>? previous, ProcessSnapshot snapshot, int logicalProcessors,
        GamingTarget? target, PerformanceCounterSnapshot? counters)
    {
        // The group can include the game and cannot be split reliably into other
        // PIDs. Keep only the exact target below and rank the remaining groups.
        var groups = target is null ? all : all.Where(r => !string.Equals(r.Name, target.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
        var rows = groups.OrderByDescending(r => r.CpuPercent).Take(12)
            .Concat(groups.OrderByDescending(r => r.WorkingSetBytes).Take(MaximumProcessRows))
            .DistinctBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (target is not null)
        {
            var exact = snapshot.Cpu.TryGetValue(target.ProcessId, out var sample) && sample.StartedUtcTicks == target.StartTicks;
            var game = exact ? SummarizeProcessResources([new(sample.Name, 1, snapshot.TargetWorkingSet ?? 0)], previous,
                new Dictionary<int, ProcessCpuSample> { [target.ProcessId] = sample }, logicalProcessors, counters)[0]
                : new ProcessResourceRow(target.Name, 1, 0, null, 0);
            rows.Insert(0, game with { IsGameTarget = true, WorkingSetAvailable = exact && snapshot.TargetWorkingSet.HasValue,
                EvidenceNote = exact ? "Đúng PID/thời điểm khởi động game; CPU là trung bình theo cửa sổ đo."
                    : "Không đọc được đúng định danh game hoặc tiến trình đã thoát/đổi; không suy là tải bằng 0." });
        }
        return rows.ToArray();
    }

    internal static IReadOnlyDictionary<int, ProcessCpuSample> MergeProcessBaselines(IReadOnlyDictionary<int, ProcessCpuSample>? previous, ProcessSnapshot snapshot)
    {
        var result = previous?.Where(pair => snapshot.PresentIds.Contains(pair.Key) && pair.Value.ObservedAt <= snapshot.CompletedAt &&
            Stopwatch.GetElapsedTime(pair.Value.ObservedAt, snapshot.CompletedAt) <= TimeSpan.FromSeconds(30))
            .ToDictionary(pair => pair.Key, pair => pair.Value) ?? [];
        foreach (var pair in snapshot.Cpu) { result[pair.Key] = pair.Value; }
        return result;
    }

    internal static int[] SelectProcessCpuIds(IReadOnlyList<(int Id, string Name)> candidates, ISet<string> topNames, int? targetId, int rotation)
    {
        var priority = candidates.Where(c => c.Id == targetId).Concat(candidates.Where(c => c.Id != targetId && topNames.Contains(c.Name)).Take(31))
            .Select(c => c.Id).ToArray();
        var chosen = priority.ToHashSet();
        var rest = candidates.Where(c => !chosen.Contains(c.Id)).Select(c => c.Id).ToArray();
        if (rest.Length == 0) { return priority; }
        var offset = rotation % rest.Length;
        return priority.Concat(rest.Skip(offset).Concat(rest.Take(offset)).Take(MaximumCpuReads - priority.Length)).ToArray();
    }

    internal static ProcessSnapshot ReadProcessResources(GamingTarget? target, int rotation, CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp(); var processes = Process.GetProcesses();
        try
        {
            var ordered = processes.OrderBy(p => p.Id == target?.ProcessId ? 0 : 1).ThenBy(p => p.Id).Take(MaximumProcessReads).ToArray();
            var groups = new Dictionary<string, ProcessGroup>(StringComparer.OrdinalIgnoreCase);
            var candidates = new Dictionary<int, (Process Process, string Name)>();
            var present = new HashSet<int>(); int unavailable = 0, inspected = 0; long? targetMemory = null;
            foreach (var process in ordered)
            {
                cancellationToken.ThrowIfCancellationRequested(); inspected++; present.Add(process.Id);
                try
                {
                    var name = process.ProcessName;
                    if (string.IsNullOrWhiteSpace(name) || name.Length > 512 || name.Any(char.IsControl)) { unavailable++; continue; }
                    var bytes = process.WorkingSet64;
                    if (bytes < 0) { unavailable++; continue; }
                    if (process.Id == target?.ProcessId) { targetMemory = bytes; }
                    groups[name] = groups.TryGetValue(name, out var current)
                        ? current with { Count = current.Count + 1, WorkingSetBytes = current.WorkingSetBytes + bytes } : new(name, 1, bytes);
                    candidates.Add(process.Id, (process, name));
                }
                catch (Exception exception) when (ProcessReadFailure(exception))
                {
                    unavailable++;
                    if (process.Id == target?.ProcessId) { candidates.TryAdd(process.Id, (process, target.Name)); }
                }
            }
            var top = groups.Values.OrderByDescending(g => g.WorkingSetBytes).Take(MaximumProcessRows).Select(g => g.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var ids = SelectProcessCpuIds(candidates.Select(c => (c.Key, c.Value.Name)).ToArray(), top, target?.ProcessId, rotation);
            var cpu = new Dictionary<int, ProcessCpuSample>(MaximumCpuReads);
            foreach (var id in ids)
            {
                cancellationToken.ThrowIfCancellationRequested(); var candidate = candidates[id];
                try
                {
                    var born = candidate.Process.StartTime.ToUniversalTime().Ticks;
                    if (id == target?.ProcessId && born != target.StartTicks) { unavailable++; targetMemory = null; continue; }
                    var ticks = candidate.Process.TotalProcessorTime.Ticks;
                    cpu.Add(id, new(candidate.Name, born, Stopwatch.GetTimestamp(), ticks));
                }
                catch (Exception exception) when (ProcessReadFailure(exception)) { unavailable++; }
            }
            return new(startedAt, Stopwatch.GetTimestamp(), groups.Values.ToArray(), cpu, present,
                processes.Length, inspected, ids.Length, unavailable, processes.Length > inspected || candidates.Count > ids.Length, targetMemory);
        }
        finally { foreach (var process in processes) { process.Dispose(); } }
    }
}

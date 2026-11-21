using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Nexalyt.Desktop;

public sealed record ProcessResourceRow(string Name, long WorkingSetBytes)
{
    public string WorkingSetDisplay =>
        (WorkingSetBytes / 1048576d).ToString("N1", CultureInfo.CurrentCulture) + " MiB";
}

public sealed partial class MainViewModel
{
    private const int MaximumProcessReads = 1024;
    private const int MaximumProcessRows = 5;

    public IReadOnlyList<ProcessResourceRow> ProcessResources { get; private set; } = [];
    public string ProcessResourcesStatus { get; private set; } = "Bấm Làm mới để xem các tiến trình hiện tại.";
    public bool CanRefreshProcesses { get; private set; } = true;

    internal async Task RefreshProcessResourcesAsync(CancellationToken cancellationToken)
    {
        if (!CanRefreshProcesses || cancellationToken.IsCancellationRequested) { return; }
        CanRefreshProcesses = false;
        PropertyChanged?.Invoke(this, new(nameof(CanRefreshProcesses)));
        PublishProcessResources([], "Đang đọc danh sách tiến trình…");
        try
        {
            var result = await Task.Run(() => ReadProcessResources(cancellationToken), cancellationToken);
            if (!cancellationToken.IsCancellationRequested)
            {
                var status = result.Rows.Count == 0
                    ? "N/A · Không có tiến trình đọc được."
                    : string.Create(CultureInfo.CurrentCulture, $"Đọc lúc {result.Timestamp.ToLocalTime():HH:mm:ss} · Working set");
                PublishProcessResources(result.Rows, status);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                PublishProcessResources([], "N/A · Không đọc được danh sách tiến trình.");
            }
        }
        finally
        {
            CanRefreshProcesses = true;
            if (!cancellationToken.IsCancellationRequested)
            {
                PropertyChanged?.Invoke(this, new(nameof(CanRefreshProcesses)));
            }
        }
    }

    private void PublishProcessResources(IReadOnlyList<ProcessResourceRow> rows, string status)
    {
        ProcessResources = rows;
        ProcessResourcesStatus = status;
        PropertyChanged?.Invoke(this, new(nameof(ProcessResources)));
        PropertyChanged?.Invoke(this, new(nameof(ProcessResourcesStatus)));
    }

    private static (IReadOnlyList<ProcessResourceRow> Rows, DateTimeOffset Timestamp) ReadProcessResources(
        CancellationToken cancellationToken)
    {
        var processes = Process.GetProcesses();
        try
        {
            if (processes.Length > MaximumProcessReads)
            {
                throw new InvalidOperationException("Process snapshot exceeds the dashboard limit.");
            }

            var largest = new List<ProcessResourceRow>(MaximumProcessRows);
            foreach (var process in processes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var bytes = process.WorkingSet64;
                    if (bytes <= 0 || (largest.Count == MaximumProcessRows && bytes <= largest[^1].WorkingSetBytes))
                    {
                        continue;
                    }

                    var name = process.ProcessName;
                    if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl)) { continue; }
                    var index = largest.FindIndex(row => row.WorkingSetBytes < bytes);
                    if (index < 0) { index = largest.Count; }
                    if (largest.Count == MaximumProcessRows) { largest.RemoveAt(MaximumProcessRows - 1); }
                    largest.Insert(index, new(name.Length > 80 ? name[..80] : name, bytes));
                }
                catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    // Snapshot races and unreadable processes do not invalidate the other readings.
                }
            }

            return (largest.AsReadOnly(), DateTimeOffset.UtcNow);
        }
        finally
        {
            foreach (var process in processes) { process.Dispose(); }
        }
    }
}

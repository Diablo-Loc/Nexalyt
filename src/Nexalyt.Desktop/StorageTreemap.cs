using System.Windows;

namespace Nexalyt.Desktop;

internal sealed record StorageMapTile(StorageEntry? Entry, long Bytes, Rect Bounds);
internal static class StorageTreemap
{
    // Balanced binary partition: area is proportional to observed logical bytes.
    // Unshown page data is represented explicitly, never given a fabricated size.
    internal static IReadOnlyList<StorageMapTile> Layout(IReadOnlyList<StorageEntry> rows, long observedBytes, double width, double height)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0) { return []; }
        var values = rows.Where(row => row.Bytes > 0).OrderByDescending(row => row.Bytes).Take(200).Select(row => (Entry: (StorageEntry?)row, row.Bytes)).ToList();
        var remainder = Math.Max(0, observedBytes - values.Sum(value => value.Bytes));
        if (remainder > 0) { values.Add((null, remainder)); }
        var result = new List<StorageMapTile>();
        void Split(int start, int count, Rect bounds)
        {
            if (count == 0) { return; }
            if (count == 1) { result.Add(new(values[start].Entry, values[start].Bytes, bounds)); return; }
            var total = values.Skip(start).Take(count).Sum(value => (double)value.Bytes);
            double sum = 0; var left = 0;
            while (left < count - 1 && (left == 0 || sum + values[start + left].Bytes <= total / 2)) { sum += values[start + left].Bytes; left++; }
            var ratio = sum / total;
            if (bounds.Width >= bounds.Height)
            {
                var part = bounds.Width * ratio;
                Split(start, left, new(bounds.X, bounds.Y, part, bounds.Height)); Split(start + left, count - left, new(bounds.X + part, bounds.Y, bounds.Width - part, bounds.Height));
            }
            else
            {
                var part = bounds.Height * ratio;
                Split(start, left, new(bounds.X, bounds.Y, bounds.Width, part)); Split(start + left, count - left, new(bounds.X, bounds.Y + part, bounds.Width, bounds.Height - part));
            }
        }
        Split(0, values.Count, new Rect(0, 0, width, height)); return result;
    }
}

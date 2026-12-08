using System.Windows;

namespace Nexalyt.Desktop;

internal sealed record StorageMapTile(StorageEntry? Entry, long Bytes, Rect Bounds);
internal static class StorageAppearance
{
    internal static System.Windows.Media.Brush TypeBrush(StorageEntry? entry) => Brush(TypeColor(entry));
    internal static string TypeColor(StorageEntry? entry)
    {
        if (entry is null) { return "#34485D"; }
        if (entry.Directory) { return "#C69B54"; }
        return System.IO.Path.GetExtension(entry.Path).ToLowerInvariant() switch
        {
            ".zip" or ".rar" or ".7z" or ".gz" or ".tar" => "#4676BB",
            ".jpg" or ".jpeg" or ".png" or ".tif" or ".tiff" or ".webp" or ".bmp" => "#368D7C",
            ".mp4" or ".mkv" or ".mov" or ".avi" or ".webm" => "#A05994",
            ".iso" or ".img" or ".vhd" or ".vhdx" => "#A47549",
            ".mp3" or ".flac" or ".wav" or ".ogg" => "#7572B9",
            ".pdf" or ".doc" or ".docx" or ".txt" or ".xlsx" => "#428C9D",
            _ => "#536B8F"
        };
    }
    internal static string MapColor(StorageEntry? entry, int mode, long scopeBytes)
    {
        if (entry is null) { return "#34485D"; }
        if (mode == 2) { return entry.Category switch { "Protected" => "#665F79", "Recommended" => "#348875", "Safe" => "#417F92", _ => "#8C7246" }; }
        if (mode == 1)
        {
            var share = scopeBytes > 0 ? (double)entry.Bytes / scopeBytes : 0;
            return share >= .25 ? "#AB6756" : share >= .1 ? "#A18048" : share >= .03 ? "#4E8587" : "#466E93";
        }
        if (entry.Directory)
        {
            uint hash = 2166136261;
            foreach (var character in entry.Path) { hash = unchecked((hash ^ char.ToUpperInvariant(character)) * 16777619); }
            string[] branchColors = ["#4676BB", "#368D7C", "#A47549", "#A05994", "#6872BF", "#428C9D"];
            return branchColors[hash % branchColors.Length];
        }
        return TypeColor(entry);
    }
    internal static System.Windows.Media.Brush Brush(string color)
    {
        var brush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color)); brush.Freeze(); return brush;
    }
    internal static System.Windows.Media.Geometry Icon(bool directory) => System.Windows.Media.Geometry.Parse(directory ? "M0,3 L7,3 10,6 22,6 22,18 0,18 Z" : "M3,1 L13,1 19,7 19,21 3,21 Z M13,1 L13,7 19,7");
}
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

using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation.Peers;

namespace Nexalyt.Desktop;

internal sealed record StorageMapTile(StorageEntry? Entry, long Bytes, Rect Bounds);
internal sealed record StorageMapNode(string Path, string Label, long Bytes, StorageEntry? Entry,
    IReadOnlyList<StorageMapNode> Children, string Kind = "", long Files = 0, bool Aggregate = false);
internal sealed record StorageMapCell(StorageMapNode Node, Rect Bounds);

// All observed bytes remain represented. Exact files are bounded by both count
// and metadata bytes; the rest are honest, non-deletable extension aggregates.
internal sealed class StorageMapBuilder
{
    private sealed record FileRow(string Root, string Path, long Bytes, DateTimeOffset Modified, System.IO.FileAttributes Attributes, string Kind);
    private readonly PriorityQueue<FileRow, long> _files = new();
    private readonly Dictionary<(string Root, string Kind), (long Bytes, long Files)> _groups = new();
    private long _metadata;
    private static long Cost(FileRow row) => 256L + row.Path.Length * 2L + row.Root.Length * 2L;
    internal void Observe(string root, string path, long bytes, DateTimeOffset modified, System.IO.FileAttributes attributes)
    {
        if (bytes <= 0) { return; }
        var kind = System.IO.Path.GetExtension(path).ToLowerInvariant(); if (kind.Length > 16) { kind = ""; }
        var key = (root, kind);
        if (_groups.TryGetValue(key, out var total) || _groups.Count < 4096) { _groups[key] = (checked(total.Bytes + bytes), total.Files + 1); }
        if (_files.Count >= 4096 && _files.Peek().Bytes >= bytes) { return; }
        var row = new FileRow(root, path, bytes, modified, attributes, kind); _files.Enqueue(row, bytes); _metadata += Cost(row);
        while (_files.Count > 4096 || _metadata > 12 * 1024 * 1024) { _metadata -= Cost(_files.Dequeue()); }
    }
    private sealed class Branch(string path)
    {
        internal readonly string Path = path;
        internal readonly Dictionary<string, Branch> Branches = new(StringComparer.OrdinalIgnoreCase);
        internal readonly List<StorageMapNode> Leaves = [];
        internal StorageMapNode Complete(StorageEntry? entry = null)
        {
            var children = Branches.Values.Select(branch => branch.Complete()).Concat(Leaves).OrderByDescending(node => node.Bytes).ToArray();
            return new(Path, System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Path)), children.Sum(node => node.Bytes), entry, children, Files: children.Sum(node => node.Files));
        }
    }
    internal IReadOnlyList<StorageMapNode> Complete(IReadOnlyList<StorageEntry> directories, string? folder, long observedBytes, long observedFiles)
    {
        var retained = _files.UnorderedItems.Select(item => item.Element).ToLookup(row => row.Root, StringComparer.OrdinalIgnoreCase);
        var output = new List<StorageMapNode>(); var branches = 0;
        StorageMapNode[] Children(string root)
        {
            var branch = new Branch(root); var selected = retained[root].ToArray();
            foreach (var file in selected)
            {
                var parent = System.IO.Path.GetDirectoryName(file.Path)!; var current = branch;
                if (!StorageDeletionPolicy.Same(parent, root))
                {
                    var relative = parent[(root.TrimEnd('\\').Length + 1)..];
                    foreach (var part in relative.Split('\\', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (branches >= 8192) { break; }
                        var path = System.IO.Path.Combine(current.Path, part);
                        if (!current.Branches.TryGetValue(path, out var next)) { next = new(path); current.Branches.Add(path, next); branches++; }
                        current = next;
                    }
                }
                var entry = new StorageEntry(file.Path, false, file.Bytes, file.Modified, StorageDeletionPolicy.Assess(file.Path, false, file.Attributes, file.Modified, DateTimeOffset.UtcNow));
                current.Leaves.Add(new(file.Path, System.IO.Path.GetFileName(file.Path), file.Bytes, entry, [], file.Kind, 1));
            }
            foreach (var group in _groups.Where(pair => pair.Key.Root.Equals(root, StringComparison.OrdinalIgnoreCase)))
            {
                var held = selected.Where(row => row.Kind == group.Key.Kind).ToArray();
                var bytes = group.Value.Bytes - held.Sum(row => row.Bytes); var count = group.Value.Files - held.LongLength;
                if (bytes > 0) { branch.Leaves.Add(new(root, (group.Key.Kind.Length == 0 ? "Tệp khác" : group.Key.Kind + " khác") + $" · {count:N0} tệp", bytes, null, [], group.Key.Kind, count, true)); }
            }
            return branch.Complete().Children.ToArray();
        }
        foreach (var directory in directories.OrderByDescending(row => row.Bytes).Take(1024))
        {
            if (directory.Bytes <= 0) { continue; }
            var children = Children(directory.Path).ToList(); var represented = children.Sum(node => node.Bytes);
            if (directory.Bytes > represented) { children.Add(new(directory.Path, "Các tệp nhỏ khác", directory.Bytes - represented, null, [], Files: Math.Max(0, directory.FileCount - children.Sum(node => node.Files)), Aggregate: true)); }
            output.Add(new(directory.Path, System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(directory.Path)), directory.Bytes, directory, children, Files: directory.FileCount));
        }
        if (folder is not null) { output.AddRange(Children(folder)); }
        var totalBytes = output.Sum(node => node.Bytes);
        if (observedBytes > totalBytes) { output.Add(new(folder ?? "", "Phần đã đọc còn lại", observedBytes - totalBytes, null, [], Files: Math.Max(0, observedFiles - output.Sum(node => node.Files)), Aggregate: true)); }
        return output.OrderByDescending(node => node.Bytes).ToArray();
    }
}
internal static class StorageAppearance
{
    internal static System.Windows.Media.Brush TypeBrush(StorageEntry? entry) => Brush(TypeColor(entry));
    internal static string TypeColor(StorageEntry? entry)
    {
        if (entry is null) { return "#34485D"; }
        if (entry.Directory) { return "#C69B54"; }
        return ExtensionColor(System.IO.Path.GetExtension(entry.Path));
    }
    internal static string ExtensionColor(string extension) => extension.ToLowerInvariant() switch
        {
            ".zip" or ".rar" or ".7z" or ".gz" or ".tar" => "#4676BB",
            ".jpg" or ".jpeg" or ".png" or ".tif" or ".tiff" or ".webp" or ".bmp" => "#368D7C",
            ".mp4" or ".mkv" or ".mov" or ".avi" or ".webm" => "#A05994",
            ".iso" or ".img" or ".vhd" or ".vhdx" => "#A47549",
            ".mp3" or ".flac" or ".wav" or ".ogg" => "#7572B9",
            ".pdf" or ".doc" or ".docx" or ".txt" or ".xlsx" => "#428C9D",
            _ => OtherExtensionColor(extension)
        };
    private static string OtherExtensionColor(string extension)
    {
        uint hash = 2166136261;
        foreach (var character in extension.ToUpperInvariant()) { hash = unchecked((hash ^ character) * 16777619); }
        string[] palette = ["#4E86BA", "#7B72C3", "#43A896", "#B79A4D", "#AF6C92", "#648AB5", "#578E67", "#AD7D52", "#579FAE", "#967DAE", "#7C9D55", "#BD7166"];
        return palette[hash % palette.Length];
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

// One retained drawing, not thousands of Button/style/localization trees.
// Keyboard and pointer hit testing refer to the same exact layout cells.
internal sealed class StorageMapDrawing : FrameworkElement
{
    private IReadOnlyList<StorageMapNode> _nodes = [];
    private IReadOnlyList<StorageMapCell> _cells = [];
    private IReadOnlyList<StorageEntry> _selected = [];
    private DrawingGroup? _drawing;
    private Size _size;
    private int _mode, _hover = -1, _keyboard = -1;
    private string? _focused;
    internal event Action<StorageMapNode, bool>? Activated;
    internal event Action<StorageMapNode?>? HoverChanged;
    internal StorageMapDrawing() { Focusable = true; Cursor = Cursors.Hand; }
    internal void SetNodes(IReadOnlyList<StorageMapNode> nodes, int mode)
    {
        if (ReferenceEquals(nodes, _nodes) && mode == _mode) { return; }
        _nodes = nodes; _mode = mode; _drawing = null; _hover = _keyboard = -1; InvalidateVisual();
    }
    internal void SetSelection(IReadOnlyList<StorageEntry> selected, string? focused)
    { _selected = selected; _focused = focused; InvalidateVisual(); }
    private void Build()
    {
        _cells = StorageTreemap.Hierarchy(_nodes, ActualWidth, ActualHeight); _size = RenderSize;
        var drawing = new DrawingGroup(); var colors = new Dictionary<string, Brush>(StringComparer.Ordinal);
        using (var context = drawing.Open())
        {
            var total = Math.Max(1, _nodes.Sum(node => node.Bytes));
            foreach (var cell in _cells)
            {
                var node = cell.Node;
                var color = node.Entry is { } entry ? StorageAppearance.MapColor(entry, _mode, total) : _mode == 2 ? "#566B7C" : _mode == 1 ? (node.Bytes >= total * .1 ? "#A18048" : "#466E93") : StorageAppearance.ExtensionColor(node.Kind);
                if (!colors.TryGetValue(color, out var brush)) { brush = StorageAppearance.Brush(color); colors.Add(color, brush); }
                var box = cell.Bounds; context.DrawRectangle(brush, null, box);
                if (box.Width > 3 && box.Height > 3) { var gap = box; gap.Inflate(-.5, -.5); context.DrawRectangle(null, new Pen(StorageAppearance.Brush("#162335"), 1), gap); }
                if (box.Width < 105 || box.Height < 48) { continue; }
                var name = new FormattedText(node.Label, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = Math.Max(1, box.Width - 16), MaxTextHeight = 18, Trimming = TextTrimming.CharacterEllipsis };
                context.DrawText(name, new(box.X + 8, box.Y + 7));
                var size = new FormattedText(StorageEntry.FormatSize(node.Bytes), System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), box.Height > 90 ? 17 : 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = Math.Max(1, box.Width - 16), MaxTextHeight = 23, Trimming = TextTrimming.CharacterEllipsis };
                context.DrawText(size, new(box.X + 8, box.Bottom - 28));
            }
        }
        drawing.Freeze(); _drawing = drawing;
    }
    protected override void OnRender(DrawingContext context)
    {
        if (_drawing is null || _size != RenderSize) { Build(); }
        context.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        context.DrawDrawing(_drawing!);
        var pen = new Pen(StorageAppearance.Brush("#CEF8FF"), 2);
        foreach (var cell in _cells)
        {
            if (_focused is not null && StorageDeletionPolicy.Same(cell.Node.Path, _focused) || _selected.Any(entry => StorageDeletionPolicy.Same(entry.Path, cell.Node.Path) || entry.Directory && StorageDeletionPolicy.Within(cell.Node.Path, entry.Path)))
            { var box = cell.Bounds; if (box.Width > 3 && box.Height > 3) { box.Inflate(-1, -1); context.DrawRectangle(null, pen, box); } }
        }
        if (IsKeyboardFocused && _keyboard >= 0 && _keyboard < _cells.Count) { context.DrawRectangle(null, pen, _cells[_keyboard].Bounds); }
    }
    private int Hit(Point point)
    { for (var i = 0; i < _cells.Count; i++) { if (_cells[i].Bounds.Contains(point)) { return i; } } return -1; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); var index = Hit(e.GetPosition(this)); if (index == _hover) { return; } _hover = index;
        ToolTip = index < 0 ? null : Describe(_cells[index].Node);
        HoverChanged?.Invoke(index < 0 ? null : _cells[index].Node);
    }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); _hover = -1; HoverChanged?.Invoke(null); }
    private static string Describe(StorageMapNode node) => node.Path + "\n" + node.Label + " · " + StorageEntry.FormatSize(node.Bytes) +
        (node.Aggregate ? $"\nNhóm {node.Files:N0} tệp đã đọc · mở thư mục để xem từng tệp; không xóa cả nhóm này." : node.Entry?.Reason is { } reason ? "\n" + reason : "\nNhóm hiển thị · mở thư mục để xem toàn bộ nội dung.");
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    { base.OnMouseLeftButtonDown(e); var index = Hit(e.GetPosition(this)); if (index < 0) { return; } Focus(); _keyboard = index; Activated?.Invoke(_cells[index].Node, e.ClickCount > 1); e.Handled = true; }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (_cells.Count == 0) { return; }
        if (e.Key is Key.Left or Key.Up or Key.Right or Key.Down)
        { _keyboard = Math.Clamp(_keyboard + (e.Key is Key.Left or Key.Up ? -1 : 1), 0, _cells.Count - 1); ToolTip = Describe(_cells[_keyboard].Node); InvalidateVisual(); e.Handled = true; }
        else if (e.Key is Key.Enter or Key.Space) { _keyboard = Math.Max(0, _keyboard); Activated?.Invoke(_cells[_keyboard].Node, false); e.Handled = true; }
    }
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}
internal static class StorageTreemap
{
    internal static IReadOnlyList<StorageMapCell> Hierarchy(IReadOnlyList<StorageMapNode> nodes, double width, double height)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0) { return []; }
        var result = new List<StorageMapCell>();
        void Partition(IReadOnlyList<StorageMapNode> siblings, Rect bounds, int depth)
        {
            var positive = siblings.Where(node => node.Bytes > 0).OrderByDescending(node => node.Bytes).ToArray();
            void Split(int start, int count, Rect box)
            {
                if (count == 0) { return; }
                if (count == 1)
                {
                    var node = positive[start];
                    if (node.Children.Count > 0 && box.Width * box.Height >= 32 && depth < 128 && result.Count < 8192) { Partition(node.Children, box, depth + 1); }
                    else { result.Add(new(node, box)); }
                    return;
                }
                double total = 0; for (var i = start; i < start + count; i++) { total += positive[i].Bytes; }
                double leftBytes = 0; var left = 0;
                while (left < count - 1 && (left == 0 || leftBytes + positive[start + left].Bytes <= total / 2)) { leftBytes += positive[start + left].Bytes; left++; }
                var ratio = leftBytes / total;
                if (box.Width >= box.Height)
                { var part = box.Width * ratio; Split(start, left, new(box.X, box.Y, part, box.Height)); Split(start + left, count - left, new(box.X + part, box.Y, box.Width - part, box.Height)); }
                else
                { var part = box.Height * ratio; Split(start, left, new(box.X, box.Y, box.Width, part)); Split(start + left, count - left, new(box.X, box.Y + part, box.Width, box.Height - part)); }
            }
            Split(0, positive.Length, bounds);
        }
        Partition(nodes, new(0, 0, width, height), 0); return result;
    }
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

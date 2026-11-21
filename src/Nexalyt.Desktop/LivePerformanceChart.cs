using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Nexalyt.Desktop;

// One WPF visual, five reusable path geometries and one tooltip. No per-point controls or timer.
public sealed class LivePerformanceChart : Control
{
    public static readonly DependencyProperty TrendProperty = DependencyProperty.Register(nameof(Trend), typeof(LivePerformanceTrend),
        typeof(LivePerformanceChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnTrendChanged));
    public LivePerformanceTrend? Trend { get => (LivePerformanceTrend?)GetValue(TrendProperty); set => SetValue(TrendProperty, value); }

    private static readonly Brush[] Colors = [Frozen(0x4CA9FF), Frozen(0xBD7DFF), Frozen(0x32DD98), Frozen(0xFFA855), Frozen(0xF87969)];
    private static readonly string[] Labels = ["CPU", "RAM", "GPU", "Đọc đĩa", "Ghi đĩa"];
    private static readonly Pen[] Lines = Colors.Select(brush =>
    {
        var pen = new Pen(brush, 1.65); pen.Freeze(); return pen;
    }).ToArray();
    private static readonly Pen GridPen = MakePen(0x223549);
    private static readonly Pen AxisPen = MakePen(0x425875);
    private readonly StreamGeometry[] _paths = Enumerable.Range(0, LivePerformanceTrend.SeriesCount).Select(_ => new StreamGeometry()).ToArray();
    private readonly StreamGeometryContext?[] _contexts = new StreamGeometryContext[LivePerformanceTrend.SeriesCount];
    private readonly ToolTip _pointTip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
    private LivePerformanceTrend? _listening;
    private Rect _plot;
    private int _hoverIndex = -2, _hoverRevision = -1;
    private Typeface? _typeface;
    private DrawingGroup? _grid;
    private (Rect Plot, int Divisions, bool Percent, bool AbsoluteTime, double Dpi) _gridKey;
    private RectangleGeometry? _plotClip;
    private DrawingGroup? _diskLabels;
    private (Rect Plot, int Divisions, double Scale, double Dpi) _diskLabelsKey;

    public LivePerformanceChart()
    {
        ClipToBounds = true;
        _pointTip.SetResourceReference(BackgroundProperty, "Nexalyt.PanelBrush");
        _pointTip.SetResourceReference(ForegroundProperty, "Nexalyt.TextBrush");
        ToolTip = _pointTip;
        ToolTipService.SetInitialShowDelay(this, 125);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private static SolidColorBrush Frozen(uint rgb)
    {
        var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        brush.Freeze(); return brush;
    }

    private static Pen MakePen(uint rgb)
    {
        var pen = new Pen(Frozen(rgb), 1);
        pen.Freeze(); return pen;
    }

    private static void OnTrendChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var chart = (LivePerformanceChart)sender;
        chart.Unsubscribe();
        if (chart.IsLoaded) { chart.Subscribe(); }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Subscribe();
        InvalidateVisual();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Unsubscribe();
        _pointTip.IsOpen = false;
        _pointTip.Content = null;
        _hoverIndex = -2;
        _hoverRevision = -1;
    }

    private void Subscribe()
    {
        if (Trend is not { } trend || ReferenceEquals(_listening, trend)) { return; }
        _listening = trend;
        PropertyChangedEventManager.AddHandler(trend, OnPlotChanged, nameof(LivePerformanceTrend.PlotRevision));
    }

    private void Unsubscribe()
    {
        if (_listening is not { } trend) { return; }
        PropertyChangedEventManager.RemoveHandler(trend, OnPlotChanged, nameof(LivePerformanceTrend.PlotRevision));
        _listening = null;
    }

    private void OnPlotChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_pointTip.IsOpen) { UpdateTip(Mouse.GetPosition(this)); }
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ForegroundProperty || e.Property == BackgroundProperty)
        {
            _grid = null;
            _diskLabels = null;
            InvalidateVisual();
        }
        else if (e.Property == FontFamilyProperty || e.Property == FontStyleProperty ||
                 e.Property == FontStretchProperty || e.Property == FontWeightProperty)
        {
            _typeface = null;
            _grid = null;
            _diskLabels = null;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        DrawPlot(drawingContext);
    }

    internal void DrawPlot(DrawingContext drawing)
    {
        _plot = Rect.Empty;
        if (ActualWidth < 130 || ActualHeight < 82 || Trend is not { } trend) { return; }
        drawing.DrawRectangle(Background, null, new Rect(RenderSize));

        var percentAxis = trend.ShowCpu || trend.ShowRam || trend.ShowGpu;
        var diskAxis = trend.ShowDisk && (trend.Stats(TrendSeries.Read).Count > 0 || trend.Stats(TrendSeries.Write).Count > 0);
        var axisGutter = percentAxis || diskAxis ? 54 : 10;
        _plot = new Rect(axisGutter, 13, ActualWidth - 2 * axisGutter, ActualHeight - 54);
        var maxDisk = Math.Max(trend.Stats(TrendSeries.Read).Max, trend.Stats(TrendSeries.Write).Max);

        var diskScale = maxDisk > 0 ? maxDisk : 1;
        var divisions = _plot.Width >= 390 ? 5 : 3;
        DrawGrid(drawing, divisions, percentAxis, trend.EndUtc.HasValue);
        if (diskAxis) { DrawDiskLabels(drawing, divisions, diskScale); }
        for (var index = 0; index <= divisions; index++)
        {
            var fraction = index / (double)divisions;
            var x = _plot.Left + fraction * _plot.Width;
            var secondsAgo = trend.Seconds * (1 - fraction);
            var timeLabel = trend.EndUtc is { } end
                ? new DateTimeOffset(Math.Max(0, end.UtcTicks - (long)(secondsAgo * TimeSpan.TicksPerSecond)), TimeSpan.Zero)
                    .ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                : secondsAgo == 0 ? "0" : "−" + secondsAgo.ToString("0", CultureInfo.InvariantCulture) + "s";
            var labelWidth = Math.Min(61, _plot.Width / divisions);
            var labelX = Math.Clamp(x - labelWidth / 2, 2, ActualWidth - labelWidth - 2);
            Text(drawing, timeLabel, new Point(labelX, _plot.Bottom + 7), labelWidth, TextAlignment.Center);
        }

        if (!trend.HasNumeric)
        {
            Text(drawing, trend.ShowCpu || trend.ShowRam || trend.ShowGpu || trend.ShowDisk
                    ? "Đang chờ số liệu trong khung xem" : "Bật một đường trong chú giải để xem",
                new Point(_plot.Left, _plot.Top + _plot.Height / 2 - 8), _plot.Width, TextAlignment.Center, 12.5);
            return;
        }

        DrawSeries(drawing, trend, diskScale);
    }

    private void DrawGrid(DrawingContext drawing, int divisions, bool percentAxis, bool absoluteTime)
    {
        var key = (_plot, divisions, percentAxis, absoluteTime, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (_grid is null || _gridKey != key)
        {
            _gridKey = key;
            _grid = new DrawingGroup();
            using var grid = _grid.Open();
            for (var index = 0; index <= divisions; index++)
            {
                var fraction = index / (double)divisions;
                var x = _plot.Left + fraction * _plot.Width;
                var y = _plot.Top + fraction * _plot.Height;
                grid.DrawLine(GridPen, new Point(_plot.Left, y), new Point(_plot.Right, y));
                grid.DrawLine(GridPen, new Point(x, _plot.Top), new Point(x, _plot.Bottom));
                if (percentAxis)
                {
                    Text(grid, (100 * (1 - fraction)).ToString("0", CultureInfo.InvariantCulture) + "%", new Point(0, y - 8), _plot.Left - 6, TextAlignment.Right);
                }
            }
            grid.DrawRectangle(null, AxisPen, _plot);
            Text(grid, absoluteTime ? "UTC" : "Thời gian tương đối",
                new Point(_plot.Left, ActualHeight - 18), _plot.Width, TextAlignment.Center);
        }

        drawing.DrawDrawing(_grid);
    }

    private void DrawDiskLabels(DrawingContext drawing, int divisions, double scale)
    {
        var key = (_plot, divisions, scale, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (_diskLabels is null || _diskLabelsKey != key)
        {
            _diskLabelsKey = key;
            _diskLabels = new DrawingGroup();
            using var labels = _diskLabels.Open();
            if (scale > 0)
            {
                for (var index = 0; index <= divisions; index++)
                {
                    var fraction = index / (double)divisions;
                    var y = _plot.Top + fraction * _plot.Height;
                    Text(labels, (scale * (1 - fraction)).ToString("G3", CultureInfo.InvariantCulture),
                        new Point(_plot.Right + 6, y - 8), ActualWidth - _plot.Right - 6);
                }
            }

        }

        drawing.DrawDrawing(_diskLabels);
    }

    private void DrawSeries(DrawingContext drawing, LivePerformanceTrend trend, double diskScale)
    {
        Span<TrendPoint?> previous = stackalloc TrendPoint?[LivePerformanceTrend.SeriesCount];
        previous.Clear();
        Span<bool> joined = stackalloc bool[LivePerformanceTrend.SeriesCount];
        joined.Clear();
        if (_plotClip is null || _plotClip.Rect != _plot)
        {
            _plotClip = new RectangleGeometry(_plot);
            _plotClip.Freeze();
        }
        drawing.PushClip(_plotClip);
        try
        {
            for (var s = 0; s < _paths.Length; s++)
            {
                if (trend.IsVisible((TrendSeries)s) && trend.Stats((TrendSeries)s).Count != 0)
                {
                    _contexts[s] = _paths[s].Open();
                }
            }
            for (var index = 0; index < trend.Count; index++)
            {
                var frame = trend.Read(index);
                for (var s = 0; s < _paths.Length; s++)
                {
                    if (_contexts[s] is not { } path) { continue; }
                    var current = frame[(TrendSeries)s];
                    var scale = s < (int)TrendSeries.Read ? 100 : diskScale;
                    if (current is { } value && previous[s] is { } prior && value.ConnectsTo(prior, trend.Frequency))
                    {
                        path.LineTo(Project(trend, value, scale), isStroked: true, isSmoothJoin: true);
                        joined[s] = true;
                    }
                    else
                    {
                        if (!joined[s] && previous[s] is { } isolated)
                        {
                            drawing.DrawEllipse(Colors[s], null, Project(trend, isolated, scale), 2, 2);
                        }

                        if (current is { } first) { path.BeginFigure(Project(trend, first, scale), isFilled: false, isClosed: false); }
                        joined[s] = false;
                    }
                    previous[s] = current;
                }
            }
        }
        finally
        {
            for (var s = 0; s < _contexts.Length; s++)
            {
                if (_contexts[s] is { } context) { ((IDisposable)context).Dispose(); _contexts[s] = null; }
            }
        }

        for (var s = 0; s < _paths.Length; s++)
        {
            var stats = trend.Stats((TrendSeries)s);
            if (!trend.IsVisible((TrendSeries)s) || stats.Count == 0) { continue; }
            drawing.DrawGeometry(null, Lines[s], _paths[s]);
            var scale = s < (int)TrendSeries.Read ? 100 : diskScale;
            if (!joined[s] && previous[s] is { } isolated)
            {
                drawing.DrawEllipse(Colors[s], null, Project(trend, isolated, scale), 2, 2);
            }
            if (stats.Max > stats.Min)
            {
                drawing.DrawEllipse(Colors[s], null, Project(trend, stats.Peak, scale), 2.6, 2.6);
            }
        }
        drawing.Pop();
    }

    private Point Project(LivePerformanceTrend trend, TrendPoint point, double scale)
    {
        var age = (trend.EndTicks - point.Ticks) / (double)trend.Frequency;
        return new(_plot.Right - _plot.Width * (age / trend.Seconds),
            _plot.Bottom - _plot.Height * Math.Clamp(point.Value / scale, 0, 1));
    }

    protected override void OnToolTipOpening(ToolTipEventArgs e)
    {
        UpdateTip(Mouse.GetPosition(this));
        if (_pointTip.Content is null) { e.Handled = true; }
        base.OnToolTipOpening(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_pointTip.IsOpen) { UpdateTip(e.GetPosition(this)); }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _pointTip.IsOpen = false;
        _pointTip.Content = null;
        _hoverIndex = -2;
    }

    private void UpdateTip(Point pointer)
    {
        if (Trend is not { } trend || _plot.IsEmpty || !_plot.Contains(pointer))
        {
            _pointTip.Content = null; _hoverIndex = -2; return;
        }
        var fraction = (_plot.Right - pointer.X) / _plot.Width;
        var ticks = trend.EndTicks - (long)Math.Min(trend.EndTicks, fraction * trend.Seconds * trend.Frequency);
        var index = trend.NearestFrame(ticks);
        if (index == _hoverIndex && _hoverRevision == trend.PlotRevision) { return; }
        _hoverIndex = index;
        _hoverRevision = trend.PlotRevision;
        if (index < 0) { _pointTip.Content = null; return; }

        var frame = trend.Read(index);
        var tooltip = new StringBuilder(180);
        for (var s = 0; s < LivePerformanceTrend.SeriesCount; s++)
        {
            var series = (TrendSeries)s;
            if (!trend.IsVisible(series) || frame[series] is not { } point) { continue; }
            if (tooltip.Length != 0) { tooltip.AppendLine(); }
            var label = series == TrendSeries.Gpu ? trend.GpuLabel : Labels[s];
            var unit = s < (int)TrendSeries.Read ? "%" : " MB/s";
            tooltip.Append(CultureInfo.InvariantCulture, $"{label}  {point.Value:0.##}{unit}   {point.Utc:HH:mm:ss.fff} UTC");
        }
        _pointTip.Content = tooltip.Length == 0 ? null : tooltip.ToString();
    }

    private void Text(DrawingContext drawing, string text, Point origin, double width, TextAlignment alignment = TextAlignment.Left, double fontSize = 14)
    {
        _typeface ??= new Typeface(FontFamily, FontStyle, FontWeight, FontStretch);
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            _typeface, fontSize, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth = Math.Max(1, width), MaxLineCount = 1, TextAlignment = alignment, Trimming = TextTrimming.CharacterEllipsis };
        drawing.DrawText(formatted, origin);
    }
}

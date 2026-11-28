using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

// Presentation of the existing UI-owned series only. No provider, clock polling, timer or point controls.
public sealed class MetricHistoryChart : Control
{
    public static readonly DependencyProperty ReadingsProperty = DependencyProperty.Register(nameof(Readings),
        typeof(IReadOnlyList<MetricObservation>), typeof(MetricHistoryChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnReadingsChanged));
    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(nameof(Unit), typeof(string),
        typeof(MetricHistoryChart), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(nameof(LineBrush), typeof(Brush),
        typeof(MetricHistoryChart), new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SelectedIndexProperty = DependencyProperty.Register(nameof(SelectedIndex), typeof(int),
        typeof(MetricHistoryChart), new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsRender));
    public int SelectedIndex { get => (int)GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }
    private INotifyCollectionChanged? _listening;

    public MetricHistoryChart()
    {
        Focusable = false; ClipToBounds = true;
        Loaded += OnLoaded; Unloaded += OnUnloaded;
    }
    public IReadOnlyList<MetricObservation>? Readings
    {
        get => (IReadOnlyList<MetricObservation>?)GetValue(ReadingsProperty);
        set => SetValue(ReadingsProperty, value);
    }
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    private static void OnReadingsChanged(DependencyObject owner, DependencyPropertyChangedEventArgs e)
    {
        var chart = (MetricHistoryChart)owner;
        chart.Detach();
        if (chart.IsLoaded) { chart.Listen(); }
    }
    private void OnLoaded(object sender, RoutedEventArgs e) { Listen(); InvalidateVisual(); }
    private void OnUnloaded(object sender, RoutedEventArgs e) => Detach();
    private void Listen()
    {
        if (_listening is not null || Readings is not INotifyCollectionChanged source) { return; }
        _listening = source; CollectionChangedEventManager.AddHandler(source, OnSeriesChanged);
    }
    private void Detach()
    {
        if (_listening is not { } source) { return; }
        CollectionChangedEventManager.RemoveHandler(source, OnSeriesChanged); _listening = null;
    }
    private void OnSeriesChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ForegroundProperty || e.Property == BackgroundProperty || e.Property == BorderBrushProperty) { InvalidateVisual(); }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (ActualWidth < 100 || ActualHeight < 80) { return; }
        drawingContext.DrawRectangle(Background, null, new Rect(RenderSize));
        var series = Readings;
        if (series is null || series.Count == 0) { Message(drawingContext, "N/A — no source samples yet"); return; }
        if (series.Count > InMemoryHistoryBuffer.MaximumFrames || !Consistent(series))
        { Message(drawingContext, "N/A — inconsistent or oversized series"); return; }
        if (Unit is "bool" or "bitmask") { Message(drawingContext, "Status metric — inspect the sample table"); return; }

        double minimum = 0, maximum = 0; var numeric = 0;
        for (var i = 0; i < series.Count; i++)
        {
            if (!Plottable(series[i])) { continue; }
            var value = series[i].Measurement.Value!.Value;
            minimum = Math.Min(minimum, value); maximum = Math.Max(maximum, value); numeric++;
        }
        if (Unit == "%") { minimum = 0; maximum = 100; }
        else if (maximum == 0 && minimum == 0) { maximum = 1; }
        var plot = new Rect(70, 12, Math.Max(1, ActualWidth - 84), Math.Max(1, ActualHeight - 48));
        var grid = new Pen(BorderBrush, 1); if (grid.CanFreeze) { grid.Freeze(); }
        for (var i = 0; i <= 2; i++)
        {
            var y = plot.Bottom - plot.Height * i / 2;
            drawingContext.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
            var value = i == 0 ? minimum : i == 2 ? maximum : minimum / 2 + maximum / 2;
            Text(drawingContext, value.ToString("G3", CultureInfo.InvariantCulture), new Point(0, y - 8), 64);
        }
        var first = series[0]; var last = series[^1];
        var span = last.CaptureCompleted - first.CaptureCompleted;
        var timeFormat = first.Measurement.TimestampUtc.Date == last.Measurement.TimestampUtc.Date ? "HH:mm:ss" : "MM-dd HH:mm:ss";
        Text(drawingContext, first.Measurement.TimestampUtc.ToString(timeFormat, CultureInfo.InvariantCulture), new Point(plot.Left, plot.Bottom + 9), plot.Width / 2 - 4);
        var end = last.Measurement.TimestampUtc.ToString(timeFormat, CultureInfo.InvariantCulture) + " UTC";
        Text(drawingContext, end, new Point(plot.Left + plot.Width / 2, plot.Bottom + 9), plot.Width / 2, TextAlignment.Right);
        if (SelectedIndex >= 0 && SelectedIndex < series.Count)
        {
            var x = span == 0 ? plot.Left + plot.Width / 2 : plot.Left + plot.Width *
                ((double)(series[SelectedIndex].CaptureCompleted - first.CaptureCompleted) / span);
            var cursor = new Pen(Foreground, 1) { DashStyle = DashStyles.Dash }; if (cursor.CanFreeze) { cursor.Freeze(); }
            drawingContext.DrawLine(cursor, new Point(x, plot.Top), new Point(x, plot.Bottom));
        }
        if (numeric == 0) { Message(drawingContext, "N/A — no numeric samples; missing is not zero"); return; }

        // Normalize before subtraction so even finite extreme values cannot overflow the scale.
        var scale = Math.Max(Math.Abs(minimum), Math.Abs(maximum));
        var low = minimum / scale; var range = maximum / scale - low;
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            var connected = false; MetricObservation? previous = null;
            for (var i = 0; i < series.Count; i++)
            {
                var sample = series[i];
                if (!Plottable(sample)) { connected = false; previous = sample; continue; }
                var x = span == 0 ? plot.Left + plot.Width / 2 : plot.Left + plot.Width * ((double)(sample.CaptureCompleted - first.CaptureCompleted) / span);
                var normalized = (sample.Measurement.Value!.Value / scale - low) / range;
                var point = new Point(x, plot.Bottom - Math.Clamp(normalized, 0, 1) * plot.Height);
                var contiguous = connected && previous is not null && sample.Sequence - previous.Sequence == 1 &&
                    sample.DiscardedReadCount == previous.DiscardedReadCount && sample.Measurement.Quality == previous.Measurement.Quality;
                if (contiguous) { path.LineTo(point, isStroked: true, isSmoothJoin: false); }
                else { path.BeginFigure(point, isFilled: false, isClosed: false); }
                drawingContext.DrawEllipse(LineBrush, null, point, 1.8, 1.8); // Single points and genuine zero remain visible.
                connected = true; previous = sample;
            }
        }
        geometry.Freeze(); var line = new Pen(LineBrush, 1.6); if (line.CanFreeze) { line.Freeze(); }
        drawingContext.DrawGeometry(null, line, geometry);
    }

    private bool Consistent(IReadOnlyList<MetricObservation> series)
    {
        if (series[0] is not { } first || first.Measurement.Unit != Unit) { return false; }
        for (var i = 1; i < series.Count; i++)
        {
            var sample = series[i]; var prior = series[i - 1];
            if (sample is null || sample.SessionId != first.SessionId || sample.ProviderId != first.ProviderId ||
                sample.ProviderVersion != first.ProviderVersion || sample.DeviceAlias != first.DeviceAlias || sample.Capability != first.Capability ||
                sample.TimestampFrequency != first.TimestampFrequency || sample.Sequence <= prior.Sequence || sample.CaptureCompleted < prior.CaptureCompleted)
            { return false; }
        }
        return true;
    }
    private bool Plottable(MetricObservation sample) => sample.Measurement.Quality is MeasurementQuality.Measured or MeasurementQuality.Synthetic &&
        sample.Measurement.Value is { } value && double.IsFinite(value) && (Unit != "%" || value is >= 0 and <= 100);
    private void Message(DrawingContext drawing, string message) => Text(drawing, message,
        new Point(8, Math.Max(0, ActualHeight / 2 - 10)), Math.Max(1, ActualWidth - 16), TextAlignment.Center);
    private void Text(DrawingContext drawing, string text, Point at, double width, TextAlignment alignment = TextAlignment.Left)
    {
        var formatted = new FormattedText(UiText.Translate(text), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), 12, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth = Math.Max(1, width), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = alignment };
        drawing.DrawText(formatted, at);
    }
}

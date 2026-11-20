using System.Windows;
using System.Windows.Media;

namespace Nexalyt.Desktop;

// A bounded, decorative meter. The adjacent value and quality text carry the reading.
public sealed class MetricDial : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double?),
        typeof(MetricDial), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush),
        typeof(MetricDial), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush),
        typeof(MetricDial), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public double? Value { get => (double?)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    protected override void OnRender(DrawingContext drawingContext)
    {
        const double thickness = 4;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = Math.Min(center.X, center.Y) - thickness;
        if (radius <= 0) { return; }

        var track = new Pen(Track, thickness);
        track.Freeze();
        drawingContext.DrawEllipse(null, track, center, radius, radius);
        if (Value is not (> 0 and <= 100)) { return; }
        var pen = new Pen(Fill, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        if (Value == 100)
        {
            drawingContext.DrawEllipse(null, pen, center, radius, radius);
            return;
        }

        var angle = Value.Value * (Math.PI / 50);
        var segment = new StreamGeometry();
        using (var context = segment.Open())
        {
            context.BeginFigure(new Point(center.X, center.Y - radius), isFilled: false, isClosed: false);
            context.ArcTo(new Point(center.X + Math.Sin(angle) * radius, center.Y - Math.Cos(angle) * radius),
                new Size(radius, radius), 0, Value > 50, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }
        segment.Freeze();
        drawingContext.DrawGeometry(null, pen, segment);
    }
}

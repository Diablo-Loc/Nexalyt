using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Desktop;

public partial class GamingLabView : UserControl
{
    private GamingLabViewModel? _model;
    private MainViewModel? _sources;
    private GamingGemini? _gemini;
    private CancellationTokenSource? _questionLifetime;
    private string? _lastQuestion, _lastAnswer;
    internal bool IsCapturing => _model?.IsCapturing == true;

    public GamingLabView() => InitializeComponent();

    internal void Connect(MainViewModel sources)
    {
        _sources = sources;
        _model = new(sources.ReadGamingHardwareWindow);
        sources.ProcessResourcesSampled += _model.ObserveProcesses;
        sources.IntelCpuSampled += _model.ObserveIntelCpu;
        _model.PropertyChanged += SelectionChanged;
        DataContext = _model;
    }

    internal Task StopForCloseAsync()
    {
        if (_sources is not null && _model is not null)
        {
            _sources.ProcessResourcesSampled -= _model.ObserveProcesses;
            _sources.IntelCpuSampled -= _model.ObserveIntelCpu;
        }
        _questionLifetime?.Cancel();
        _gemini?.Dispose();
        GeminiKey.Clear();
        return _model?.CloseAsync() ?? Task.CompletedTask;
    }

    internal void EnableCapture() => _model?.EnableCapture();
    internal void StopForPowerTransition() => _model?.Stop("Đã dừng do máy chuyển trạng thái nguồn.");

    private void SelectionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(GamingLabViewModel.Stream)) { return; }
        _questionLifetime?.Cancel();
        _lastQuestion = _lastAnswer = null;
        GeminiAnswer.Text = string.Empty;
    }

    private async void AskGemini(object sender, RoutedEventArgs args)
    {
        if (_questionLifetime is not null || _model is not { Session: { } session, Stream: { Metrics: not null } stream }) { return; }
        var question = GeminiQuestion.Text.Trim();
        using var cancellation = new CancellationTokenSource();
        _questionLifetime = cancellation;
        GeminiSend.IsEnabled = false;
        GeminiAnswer.Text = "Đang chờ Gemini…";
        try
        {
            _gemini ??= new();
            var reply = await _gemini.AskAsync(GeminiModel.Text.Trim(), GeminiKey.Password,
                GamingDiagnosis.Evidence(session, stream), question, _lastQuestion, _lastAnswer, cancellation.Token);
            if (!cancellation.IsCancellationRequested)
            {
                _lastQuestion = question;
                _lastAnswer = reply;
                GeminiAnswer.Text = reply;
                GeminiQuestion.Clear();
            }
        }
        catch (OperationCanceledException)
        {
            if (!cancellation.IsCancellationRequested) { GeminiAnswer.Text = "Gemini quá thời gian chờ."; }
        }
        catch (Exception error) when (error is ArgumentException or InvalidDataException)
        {
            if (!cancellation.IsCancellationRequested) { GeminiAnswer.Text = error.Message; }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or InvalidOperationException)
        {
            if (!cancellation.IsCancellationRequested) { GeminiAnswer.Text = "Không đọc được phản hồi Gemini. Kiểm tra kết nối rồi gửi lại."; }
        }
        finally
        {
            _questionLifetime = null;
            GeminiSend.IsEnabled = true;
        }
    }
    private async void RefreshTargets(object sender, RoutedEventArgs args)
    { if (_model is { } model) { await model.RefreshTargetsAsync(); } }

    private async void ImportTrace(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model) { return; }
        var typedPath = TracePath.Text.Trim().Trim('"');
        if (typedPath.Length > 0)
        {
            await model.ImportAsync(typedPath);
            return;
        }

        var dialog = new OpenFileDialog { Title = "Chọn trace PresentMon v2", Filter = "CSV PresentMon (*.csv)|*.csv", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) { await model.ImportAsync(dialog.FileName); }
    }

    private async void StartCapture(object sender, RoutedEventArgs args)
    { if (_model is { } model) { await model.StartAsync(); } }

    private void StopCapture(object sender, RoutedEventArgs args) => _model?.Stop();
}

public sealed class GamingFrameChart : FrameworkElement
{
    public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(nameof(Series), typeof(GameFrameSeries),
        typeof(GamingFrameChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ReferenceSeriesProperty = DependencyProperty.Register(nameof(ReferenceSeries), typeof(GameFrameSeries),
        typeof(GamingFrameChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CaptureStartProperty = DependencyProperty.Register(nameof(CaptureStart), typeof(long?),
        typeof(GamingFrameChart), new PropertyMetadata(null));

    private GameFrameSeries? _hoverSeries;
    private int _hoverIndex = -1;

    public long? CaptureStart { get => (long?)GetValue(CaptureStartProperty); set => SetValue(CaptureStartProperty, value); }
    public GameFrameSeries? Series { get => (GameFrameSeries?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    public GameFrameSeries? ReferenceSeries { get => (GameFrameSeries?)GetValue(ReferenceSeriesProperty); set => SetValue(ReferenceSeriesProperty, value); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pointer = e.GetPosition(this);
        if (Series?.Frames is not { Length: > 0 } frames || ActualWidth < 120 ||
            pointer.X < 58 || pointer.X > ActualWidth - 12 || pointer.Y < 11 || pointer.Y > ActualHeight - 26)
        {
            ToolTip = null;
            _hoverIndex = -1;
            return;
        }
        var fraction = (pointer.X - 58) / (ActualWidth - 70);
        var index = Math.Min(frames.Length - 1, (int)(fraction * frames.Length));
        if (index == _hoverIndex && ReferenceEquals(_hoverSeries, Series)) { return; }
        _hoverSeries = Series;
        _hoverIndex = index;
        var frame = frames[index];
        var time = CaptureStart is { } start && frame.Qpc >= start
            ? $" · {Stopwatch.GetElapsedTime(start, frame.Qpc).TotalSeconds:0.000} s" : string.Empty;
        ToolTip = $"Khoảng #{index + 1:N0}{time} · {frame.Milliseconds:0.##} ms";
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (ActualWidth < 120 || ActualHeight < 60) { return; }
        var plot = new Rect(58, 11, ActualWidth - 70, ActualHeight - 37);
        var displayBrush = TryFindResource("Nexalyt.MutedBrush") as Brush ?? Brushes.Gray;
        var axis = new Pen(TryFindResource("Nexalyt.BorderBrush") as Brush ?? Brushes.Gray, 1);
        var first = Series?.Frames;
        var second = ReferenceSeries?.Frames;
        var scale = Math.Max(16.7, Math.Max(Maximum(first), Maximum(second)));
        for (var i = 0; i <= 4; i++)
        {
            var y = plot.Bottom - i * plot.Height / 4;
            drawingContext.DrawLine(axis, new(plot.Left, y), new(plot.Right, y));
            Write(drawingContext, (scale * i / 4).ToString("0.#", CultureInfo.CurrentCulture), new(4, y - 6), displayBrush);
        }
        Write(drawingContext, "0%", new(plot.Left, plot.Bottom + 6), displayBrush);
        Write(drawingContext, "100%", new(plot.Right - 36, plot.Bottom + 6), displayBrush);
        if (first is not { Length: > 0 } && second is not { Length: > 0 })
        {
            Write(drawingContext, "Mở một phiên để xem frametime.", new(plot.Left + 10, plot.Top + 10), displayBrush);
            return;
        }

        drawingContext.PushClip(new RectangleGeometry(plot));
        DrawSeries(drawingContext, plot, second, scale, TryFindResource("Nexalyt.VioletBrush") as Brush ?? Brushes.Violet);
        DrawSeries(drawingContext, plot, first, scale, TryFindResource("Nexalyt.CyanBrush") as Brush ?? Brushes.Cyan);
        drawingContext.Pop();
    }

    private static double Maximum(GameFrame[]? frames)
    {
        var max = 0d;
        if (frames is not null)
        {
            foreach (var frame in frames) { max = Math.Max(max, frame.Milliseconds); }
        }
        return max;
    }

    private static void DrawSeries(DrawingContext drawing, Rect area, GameFrame[]? frames, double scale, Brush color)
    {
        if (frames is not { Length: > 0 }) { return; }
        var pen = new Pen(color, 1.3);
        var bucketCount = Math.Min(Math.Min(800, (int)area.Width), frames.Length);
        Point? previous = null;
        for (var bucket = 0; bucket < bucketCount; bucket++)
        {
            var start = bucket * frames.Length / bucketCount;
            var end = (bucket + 1) * frames.Length / bucketCount;
            var low = double.MaxValue;
            var high = 0d;
            var gap = false;
            for (var index = start; index < end; index++)
            {
                low = Math.Min(low, frames[index].Milliseconds);
                high = Math.Max(high, frames[index].Milliseconds);
                gap |= frames[index].GapBefore;
            }
            if (gap) { previous = null; }
            var x = area.Left + (bucket + .5) * area.Width / bucketCount;
            var top = new Point(x, area.Bottom - area.Height * high / scale);
            var bottom = new Point(x, area.Bottom - area.Height * low / scale);
            if (high > low && !gap) { drawing.DrawLine(pen, top, bottom); }
            if (previous is { } prior) { drawing.DrawLine(pen, prior, top); }
            else { drawing.DrawEllipse(color, null, top, 1.6, 1.6); }
            previous = gap ? null : top;
        }
    }

    private void Write(DrawingContext drawing, string label, Point point, Brush brush)
    {
        var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new("Segoe UI"), 12,
            brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        drawing.DrawText(text, point);
    }
}

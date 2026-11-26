using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
        _model = new();
        sources.GamingHardwareSampled += _model.ObserveHardware;
        sources.ProcessResourcesSampled += _model.ObserveProcesses;
        sources.IntelCpuSampled += _model.ObserveIntelCpu;
        _model.PropertyChanged += SelectionChanged;
        DataContext = _model;
    }

    internal Task StopForCloseAsync()
    {
        if (_sources is not null && _model is not null)
        {
            _sources.GamingHardwareSampled -= _model.ObserveHardware;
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
        if (args.PropertyName != nameof(GamingLabViewModel.AnalysisStream)) { return; }
        AnalysisError.Text = string.Empty;
        if (_model is { AnalysisSession.AnalysisRange: null }) { SetAnalysisFields(); }
        _questionLifetime?.Cancel();
        _lastQuestion = _lastAnswer = null;
        GeminiAnswer.Text = string.Empty;
    }

    private void SetAnalysisFields()
    {
        AnalysisFrom.Text = "0";
        AnalysisTo.Text = _model is { AnalysisDuration: > 0 } model
            ? (Math.Ceiling(model.AnalysisDuration * 100) / 100).ToString("0.##", CultureInfo.CurrentCulture) : "";
    }

    private void OpenAnalysisRange(object sender, RoutedEventArgs args)
    {
        DiagnosisTab.IsSelected = true;
        AnalysisFrom.Focus();
    }

    private void ApplyAnalysisRange(object sender, RoutedEventArgs args)
    {
        if (_model is not { } model) { return; }
        static bool Parse(string value, out double seconds) =>
            double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out seconds) ||
            double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out seconds);
        AnalysisError.Text = Parse(AnalysisFrom.Text.Trim(), out var start) && Parse(AnalysisTo.Text.Trim(), out var end)
            ? model.SetAnalysisRange(start, end) ?? string.Empty : "Nhập hai mốc thời gian bằng giây.";
    }

    private void ResetAnalysisRange(object sender, RoutedEventArgs args) => _model?.ClearAnalysisRange();

    private async void AskGemini(object sender, RoutedEventArgs args)
    {
        if (_questionLifetime is not null || _model is not { AnalysisSession: { } session, AnalysisStream: { Metrics: not null } stream }) { return; }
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
    private bool _loadedTargets;

    private async void OnTargetsOpened(object sender, EventArgs args)
    {
        if (_loadedTargets || _model is not { CanOperate: true } model || sender is not ComboBox selector) { return; }
        _loadedTargets = true;
        await model.RefreshTargetsAsync();
        if (selector.IsVisible && selector.IsKeyboardFocusWithin && model.CanOperate) { selector.IsDropDownOpen = true; }
    }

    private async void RefreshTargets(object sender, RoutedEventArgs args)
    { if (_model is { } model) { await model.RefreshTargetsAsync(); } }

    private void OnSessionPopupOpened(object? sender, EventArgs args)
    {
        FrameOptions.IsExpanded = false;
        ImportSessionButton.Focus();
    }

    private void OnDurationPopupOpened(object? sender, EventArgs args)
    {
        CustomDurationPanel.Visibility = Visibility.Collapsed;
        DurationError.Visibility = Visibility.Collapsed;
        if (DurationOptions.Children[0] is Button first) { first.Focus(); }
    }

    private void OnPopupKeyDown(object sender, KeyEventArgs args)
    {
        if (args.Key != Key.Escape) { return; }
        // Let the combo box dismiss its own list first.
        for (var source = args.OriginalSource as DependencyObject; source is Visual; source = VisualTreeHelper.GetParent(source))
        {
            if (source is ComboBox { IsDropDownOpen: true }) { return; }
        }
        args.Handled = true;
        if (DurationPopup.IsOpen) { CloseDuration(); }
        else { CloseSessions(sender, args); }
    }

    private void CloseSessions(object sender, RoutedEventArgs args)
    {
        TraceTools.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
        TraceTools.Focus();
    }

    private void OnViewSession(object sender, SelectionChangedEventArgs args)
    {
        if (_model is { } model && sender is ComboBox { SelectedItem: GamingSessionView session })
        { model.Session = session; }
    }

    private void OnCompareSession(object sender, SelectionChangedEventArgs args)
    {
        if (_model is { } model && sender is ComboBox { SelectedItem: GamingSessionView session })
        { model.Comparison = session; }
    }

    private void ClearComparison(object sender, RoutedEventArgs args)
    { if (_model is { } model) { model.Comparison = null; } }

    private async void ImportTrace(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model) { return; }
        var dialog = new OpenFileDialog
        {
            Title = "Mở tệp trace CSV",
            Filter = "CSV PresentMon (*.csv)|*.csv",
            CheckFileExists = true,
            InitialDirectory = model.BenchmarkFolder()
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) { return; }
        var previous = model.Session;
        await model.ImportAsync(dialog.FileName);
        if (ReferenceEquals(previous, model.Session) && IsVisible)
        { TraceTools.SetCurrentValue(ToggleButton.IsCheckedProperty, true); }
        else { CloseSessions(sender, args); }
    }

    private async void ChooseTraceFolder(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model) { return; }
        var picker = new OpenFolderDialog { Title = "Chọn thư mục chứa trace CSV", InitialDirectory = model.BenchmarkFolder() };
        if (picker.ShowDialog(Window.GetWindow(this)) != true) { return; }
        await model.LoadTraceFolderAsync(picker.FolderName);
        if (IsVisible) { TraceTools.SetCurrentValue(ToggleButton.IsCheckedProperty, true); }
    }

    private async void OpenSelectedTrace(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true, SelectedTrace: { } trace } model) { return; }
        var previous = model.Session;
        await model.ImportAsync(trace.Path);
        if (!ReferenceEquals(previous, model.Session)) { CloseSessions(sender, args); }
    }

    private void ChooseDuration(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model || sender is not Button { Tag: string value } ||
            !int.TryParse(value, CultureInfo.InvariantCulture, out var seconds) || !GamingCapture.IsValidDuration(seconds)) { return; }
        model.CaptureDuration = seconds;
        CloseDuration();
    }

    private void ShowCustomDuration(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model) { return; }
        CustomDurationInput.Text = model.CaptureDuration.ToString(CultureInfo.InvariantCulture);
        CustomDurationPanel.Visibility = Visibility.Visible;
        CustomDurationInput.Focus();
        CustomDurationInput.SelectAll();
    }

    private void ApplyCustomDuration(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model) { return; }
        if (!int.TryParse(CustomDurationInput.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) ||
            !GamingCapture.IsValidDuration(seconds))
        {
            DurationError.Visibility = Visibility.Visible;
            CustomDurationInput.Focus();
            return;
        }
        model.CaptureDuration = seconds;
        CloseDuration();
    }

    private void OnCustomDurationKeyDown(object sender, KeyEventArgs args)
    { if (args.Key == Key.Enter) { args.Handled = true; ApplyCustomDuration(sender, args); } }

    private void CloseDuration()
    {
        DurationToggle.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
        DurationToggle.Focus();
    }

    private bool _startingBenchmark;

    private async void StartCapture(object sender, RoutedEventArgs args) => await StartBenchmarkAsync();

    private async Task StartBenchmarkAsync()
    {
        if (_startingBenchmark || _model is not { CanStart: true } model) { return; }
        _startingBenchmark = true;
        try
        {
            if (!model.CanTryWithPermission) { await model.StartAsync(); }
            if (model.CanTryWithPermission && model.Target is { } target)
            {
                var consent = MessageBox.Show(Window.GetWindow(this),
                    $"Windows cần quyền bổ sung để thu khung hình cho {target.Name} trong {model.DurationLabel}. Tiếp tục để Windows hỏi xác nhận? Chỉ bộ thu được cấp quyền, Nexalyt vẫn chạy quyền thường.",
                    "Cấp quyền thu benchmark", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                if (consent == MessageBoxResult.Yes) { await model.StartAsync(elevated: true); }
            }
        }
        finally { _startingBenchmark = false; }
    }

    private void StopCapture(object sender, RoutedEventArgs args) => _model?.Stop();

    internal async Task ToggleBenchmarkAsync()
    {
        if (LabTabs.SelectedIndex != 0) { return; }
        if (_model is { CanStop: true } active) { active.Stop(); }
        else { await StartBenchmarkAsync(); }
    }

    private void ShowFrametime(object sender, RoutedEventArgs e) { if (TimelineChart is { } chart) { chart.SetFps(false); } }
    private void ShowFps(object sender, RoutedEventArgs e) => TimelineChart.SetFps(true);
    private void ZoomIn(object sender, RoutedEventArgs e) => TimelineChart.Zoom(2);
    private void ZoomOut(object sender, RoutedEventArgs e) => TimelineChart.Zoom(.5);
    private void ResetZoom(object sender, RoutedEventArgs e) => TimelineChart.Zoom(0);
}

public sealed class GamingFrameChart : FrameworkElement
{
    public static readonly DependencyProperty SeriesProperty = Register(nameof(Series), typeof(GameFrameSeries), null, Reset);
    public static readonly DependencyProperty ReferenceSeriesProperty = Register(nameof(ReferenceSeries), typeof(GameFrameSeries), null, InvalidateChart);
    public static readonly DependencyProperty ReferenceCaptureStartProperty = Register(nameof(ReferenceCaptureStart), typeof(long?), null, InvalidateChart);
    public static readonly DependencyProperty CaptureStartProperty = Register(nameof(CaptureStart), typeof(long?), null, Reset);
    public static readonly DependencyProperty SpikesProperty = Register(nameof(Spikes), typeof(IReadOnlyList<GameFrame>), null, InvalidateChart);
    public static readonly DependencyProperty IsDistributionProperty = Register(nameof(IsDistribution), typeof(bool), false, Reset);

    private static readonly Pen GridPen = MakePen("#263752", 1);
    private static readonly Pen CurrentPen = MakePen("#19E5FF", 1.4);
    private static readonly Pen ReferencePen = MakePen("#AB82FF", 1);
    private static readonly Pen MarkerPen = MakePen("#FFD359", 1);
    private static readonly Brush Muted = MakePen("#ACC0DC", 1).Brush;
    private static readonly Typeface ChartFace = new("Segoe UI");
    private const int DistributionBins = 17;
    private double[] _times = [];
    private GameFrame[] _displayFrames = [];
    private int[] _bins = new int[DistributionBins];
    private double _zoom = 1;
    private double _center = .5;
    private bool _fps;
    private int _hover = -1;
    private DrawingGroup? _chart;
    private Size _chartSize;
    private double _chartDpi;
    private double _scale;

    public GameFrameSeries? Series { get => (GameFrameSeries?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    public GameFrameSeries? ReferenceSeries { get => (GameFrameSeries?)GetValue(ReferenceSeriesProperty); set => SetValue(ReferenceSeriesProperty, value); }
    public long? ReferenceCaptureStart { get => (long?)GetValue(ReferenceCaptureStartProperty); set => SetValue(ReferenceCaptureStartProperty, value); }
    public long? CaptureStart { get => (long?)GetValue(CaptureStartProperty); set => SetValue(CaptureStartProperty, value); }
    public IReadOnlyList<GameFrame>? Spikes { get => (IReadOnlyList<GameFrame>?)GetValue(SpikesProperty); set => SetValue(SpikesProperty, value); }
    public bool IsDistribution { get => (bool)GetValue(IsDistributionProperty); set => SetValue(IsDistributionProperty, value); }

    private static DependencyProperty Register(string name, Type type, object? value = null, PropertyChangedCallback? changed = null) =>
        DependencyProperty.Register(name, type, typeof(GamingFrameChart),
            new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender, changed));

    private static Pen MakePen(string color, double thickness)
    {
        var pen = new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)), thickness);
        pen.Freeze();
        return pen;
    }

    private static void Reset(DependencyObject sender, DependencyPropertyChangedEventArgs _) =>
        ((GamingFrameChart)sender).Rebuild();

    private static void InvalidateChart(DependencyObject sender, DependencyPropertyChangedEventArgs _) =>
        ((GamingFrameChart)sender)._chart = null;

    private void Rebuild()
    {
        _hover = -1;
        ToolTip = null;
        _zoom = 1;
        _center = .5;
        _chart = null;
        Array.Clear(_bins);
        _times = [];
        _displayFrames = [];
        if (Series is not { IntervalCount: > 0 } series) { return; }
        if (IsDistribution)
        {
            if (series.Histogram.Length == DistributionBins) { series.Histogram.CopyTo(_bins, 0); }
            else { foreach (var frame in series.Frames) { _bins[(int)Math.Min(DistributionBins - 1, frame.Milliseconds / 4)]++; } }
            return;
        }
        (_displayFrames, _times) = DisplaySeries(series, CaptureStart);
    }

    private static (GameFrame[] Frames, double[] Times) DisplaySeries(GameFrameSeries series, long? captureStart)
    {
        if (series.Frames.Length == 0)
        {
            return (series.Timeline.Select(bucket => new GameFrame(0, bucket.MeanMilliseconds,
                    bucket.GapBefore || series.TimelineContinuityUnknown)).ToArray(),
                series.Timeline.Select(bucket => bucket.EndSeconds).ToArray());
        }
        var elapsed = 0d;
        var times = new double[series.Frames.Length];
        for (var i = 0; i < times.Length; i++)
        {
            var frame = series.Frames[i];
            elapsed += frame.Milliseconds / 1000;
            var time = captureStart is { } start ? Stopwatch.GetElapsedTime(start, frame.Qpc).TotalSeconds : elapsed;
            times[i] = Math.Max(i == 0 ? 0 : times[i - 1], time);
        }
        return (series.Frames, times);
    }

    internal void SetFps(bool enabled)
    {
        _fps = enabled;
        _chart = null;
        _hover = -1;
        InvalidateVisual();
    }

    internal void Zoom(double factor)
    {
        if (_hover >= 0 && _times.Length > 0) { _center = Math.Clamp((_times[_hover] - AxisStart) / Duration, 0, 1); }
        _zoom = factor == 0 ? 1 : Math.Clamp(_zoom * factor, 1, 16);
        _chart = null;
        _hover = -1;
        InvalidateVisual();
    }

    private double AxisStart => Series?.AnalysisStartSeconds ?? 0;
    private double Duration => _times.Length == 0 ? 60 :
        Math.Max(.01, (Series?.AnalysisEndSeconds ?? Math.Max(1, _times[^1])) - AxisStart);
    private (double Start, double End) Window
    {
        get
        {
            var width = 1 / _zoom;
            var offset = Math.Clamp(_center - width / 2, 0, 1 - width);
            return (AxisStart + offset * Duration, AxisStart + (offset + width) * Duration);
        }
    }

    private Rect Plot => new Rect(IsDistribution ? 36 : 56, 9, Math.Max(0, ActualWidth - (IsDistribution ? 48 : 68)),
        Math.Max(0, ActualHeight - 47));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var plot = Plot;
        var point = e.GetPosition(this);
        if (_times.Length == 0 || !plot.Contains(point)) { ClearHover(); return; }
        var (start, end) = Window;
        var time = start + (end - start) * (point.X - plot.Left) / plot.Width;
        var index = Array.BinarySearch(_times, time);
        if (index < 0)
        {
            index = Math.Min(_times.Length - 1, ~index);
            if (index > 0 && time - _times[index - 1] < _times[index] - time) { index--; }
        }
        if (index == _hover) { return; }
        _hover = index;
        var frame = _displayFrames[index];
        ToolTip = Series is { Frames.Length: 0 } reduced
            ? BucketTooltip(reduced.Timeline[index])
            : $"{_times[index]:0.000} s · {frame.Milliseconds:0.##} ms · {1000 / frame.Milliseconds:0.#} FPS";
        InvalidateVisual();
    }

    private static string BucketTooltip(GamingTimelinePoint bucket) =>
        $"{bucket.StartSeconds:0.#}–{bucket.EndSeconds:0.#} s · {bucket.Intervals:N0} mốc\n" +
        $"TB {1000 / bucket.MeanMilliseconds:0.#} FPS · {bucket.MeanMilliseconds:0.##} ms\n" +
        $"Min {bucket.MinimumMilliseconds:0.##} ms · Max {bucket.MaximumMilliseconds:0.##} ms";

    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); ClearHover(); }

    private void ClearHover()
    {
        if (_hover < 0) { return; }
        _hover = -1;
        ToolTip = null;
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (_chart is null || _chartSize != RenderSize || _chartDpi != dpi)
        {
            _chartSize = RenderSize;
            _chartDpi = dpi;
            var chart = new DrawingGroup();
            using (var context = chart.Open()) { DrawChart(context); }
            chart.Freeze();
            _chart = chart;
        }
        drawingContext.DrawDrawing(_chart);
        if (_hover < 0 || _displayFrames.Length == 0) { return; }
        var plot = Plot;
        var (start, end) = Window;
        var x = plot.Left + plot.Width * (_times[_hover] - start) / (end - start);
        if (x < plot.Left || x > plot.Right || _scale <= 0) { return; }
        var y = plot.Bottom - plot.Height * ChartValue(_displayFrames[_hover]) / _scale;
        drawingContext.DrawLine(MarkerPen, new(x, plot.Top), new(x, plot.Bottom));
        drawingContext.DrawEllipse(CurrentPen.Brush, MarkerPen, new(x, y), 4, 4);
    }

    private void DrawChart(DrawingContext drawingContext)
    {
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var plot = Plot;
        if (plot.Width < 40 || plot.Height < 22) { return; }
        if (IsDistribution) { DrawDistribution(drawingContext, plot); return; }

        var (start, end) = Window;
        var frames = _displayFrames;
        var max = 0d;
        var lowIndex = 0;
        var highIndex = 0;
        if (frames is { Length: > 0 } && _times.Length == frames.Length)
        {
            lowIndex = Math.Max(0, LowerBound(start) - 1);
            highIndex = Math.Min(frames.Length, LowerBound(end) + 1);
            for (var i = lowIndex; i < highIndex; i++) { max = Math.Max(max, ChartValue(frames[i])); }
        }
        var (reference, referenceTimes) = ReferenceSeries is { } other ? DisplaySeries(other, ReferenceCaptureStart) : ([], []);
        if (reference is not null)
        {
            foreach (var frame in reference) { max = Math.Max(max, ChartValue(frame)); }
        }
        var envelopes = Series is { Frames.Length: 0 } reduced ? reduced.Timeline : [];
        foreach (var bucket in envelopes)
        {
            if (bucket.EndSeconds < start || bucket.StartSeconds > end) { continue; }
            max = Math.Max(max, _fps ? 1000 / bucket.MinimumMilliseconds : bucket.MaximumMilliseconds);
        }
        var scale = _scale = AxisMaximum(max, _fps ? 120 : 64);
        DrawGrid(drawingContext, plot, scale, false);
        for (var tick = 0; tick <= 6; tick++)
        {
            var x = plot.Left + plot.Width * tick / 6;
            drawingContext.DrawLine(GridPen, new(x, plot.Top), new(x, plot.Bottom));
            Center(drawingContext, $"{start + (end - start) * tick / 6:0.#}s", x, plot.Bottom + 4);
        }
        Center(drawingContext, CaptureStart.HasValue ? "Thời gian từ lúc bắt đầu thu (s)" : "Thời gian khung tích lũy (s)",
            plot.Left + plot.Width / 2, plot.Bottom + 23);
        Write(drawingContext, _fps ? "FPS" : "ms", new(0, plot.Top + plot.Height / 2));

        if (frames is null || highIndex <= lowIndex)
        {
            Center(drawingContext, "Chưa có phiên benchmark · Nhập trace hoặc bắt đầu thu", plot.Left + plot.Width / 2, plot.Top + plot.Height / 2);
            return;
        }

        drawingContext.PushClip(new RectangleGeometry(plot));
        double X(double t) => plot.Left + plot.Width * (t - start) / (end - start);
        double Y(GameFrame frame) => plot.Bottom - plot.Height * ChartValue(frame) / scale;
        if (reference is { Length: > 0 })
        {
            var stride = Math.Max(1, (int)Math.Ceiling(reference.Length / plot.Width));
            Point? lastReference = null;
            for (var i = 0; i < reference.Length; i++)
            {
                var frame = reference[i];
                var elapsed = referenceTimes[i];
                if (frame.GapBefore) { lastReference = null; }
                if (elapsed > end) { break; }
                if (elapsed < start || i % stride != 0) { continue; }
                var next = new Point(X(elapsed), Y(frame));
                if (lastReference is { } old) { drawingContext.DrawLine(ReferencePen, old, next); }
                lastReference = next;
            }
        }
        if (Series?.TimelineContinuityUnknown != true)
        {
            foreach (var bucket in envelopes)
            {
                if (bucket.EndSeconds < start || bucket.StartSeconds > end) { continue; }
                var x = X(bucket.EndSeconds);
                drawingContext.DrawLine(CurrentPen,
                    new(x, Y(new(0, bucket.MinimumMilliseconds, false))), new(x, Y(new(0, bucket.MaximumMilliseconds, false))));
            }
        }
        var step = Math.Max(1, (int)Math.Ceiling((highIndex - lowIndex) / plot.Width));
        Point? prior = null;
        for (var first = lowIndex; first < highIndex; first += step)
        {
            var last = Math.Min(first + step, highIndex);
            var low = plot.Bottom;
            var high = plot.Top;
            var gap = false;
            for (var i = first; i < last; i++)
            {
                var y = Y(frames[i]);
                low = Math.Min(low, y);
                high = Math.Max(high, y);
                gap |= frames[i].GapBefore;
            }
            var x = X(_times[first]);
            var current = new Point(x, Y(frames[first]));
            if (!gap && low < high) { drawingContext.DrawLine(CurrentPen, new(x, low), new(x, high)); }
            if (!gap && prior is { } previous) { drawingContext.DrawLine(CurrentPen, previous, current); }
            else { drawingContext.DrawEllipse(CurrentPen.Brush, null, current, 1.4, 1.4); }
            prior = gap ? null : current;
        }

        var marker = 0;
        if (Spikes is { Count: > 0 } && Series?.Summary is { TimedSpikes.Count: > 0 } summary)
        {
            foreach (var spike in summary.TimedSpikes)
            {
                marker++;
                if (spike.Seconds < start || spike.Seconds > end) { continue; }
                var position = new Point(X(spike.Seconds), Y(spike.Frame));
                drawingContext.DrawEllipse(MarkerPen.Brush, null, position, 3, 3);
                Center(drawingContext, $"S{marker}", position.X, Math.Max(plot.Top, position.Y - 18), MarkerPen.Brush);
            }
        }
        else if (Spikes is { } spikes)
        {
            foreach (var spike in spikes)
            {
                marker++;
                var index = Array.BinarySearch(frames, spike, FrameClockComparer.Instance);
                if (index < lowIndex || index >= highIndex || frames[index] != spike) { continue; }
                var position = new Point(X(_times[index]), Y(spike));
                drawingContext.DrawEllipse(MarkerPen.Brush, null, position, 3, 3);
                Center(drawingContext, $"S{marker}", position.X, Math.Max(plot.Top, position.Y - 18), MarkerPen.Brush);
            }
        }

        drawingContext.Pop();
    }

    private sealed class FrameClockComparer : IComparer<GameFrame>
    {
        internal static readonly FrameClockComparer Instance = new();
        public int Compare(GameFrame left, GameFrame right) => left.Qpc.CompareTo(right.Qpc);
    }

    private int LowerBound(double time)
    {
        var index = Array.BinarySearch(_times, time);
        return index < 0 ? ~index : index;
    }

    private double ChartValue(GameFrame frame) => _fps ? 1000 / frame.Milliseconds : frame.Milliseconds;

    private static double AxisMaximum(double maximum, double empty) =>
        maximum <= 0 ? empty : Math.Max(4, Math.Ceiling(maximum / 4) * 4);

    private void DrawDistribution(DrawingContext drawingContext, Rect plot)
    {
        var count = Series?.IntervalCount ?? 0;
        var scale = count == 0 ? 40 : Math.Max(10, Math.Ceiling(_bins.Max() * 100d / count / 10) * 10);
        DrawGrid(drawingContext, plot, scale, true);
        var width = plot.Width / DistributionBins;
        for (var bin = 0; bin < DistributionBins; bin++)
        {
            var x = plot.Left + bin * width;
            if (count > 0 && _bins[bin] > 0)
            {
                var height = _bins[bin] * 100d / count / scale * plot.Height;
                drawingContext.DrawRectangle(CurrentPen.Brush, null, new Rect(x + 2, plot.Bottom - height, Math.Max(1, width - 4), height));
            }
            if (bin % 2 == 0) { Center(drawingContext, bin == DistributionBins - 1 ? "≥64" : $"{bin * 4}", x + width / 2, plot.Bottom + 4); }
        }
        if (count == 0 || _bins.All(bin => bin == 0)) { Center(drawingContext, "Chưa có dữ liệu phân bố", plot.Left + plot.Width / 2, plot.Top + plot.Height / 2); }
        Center(drawingContext, "Frametime (ms)", plot.Left + plot.Width / 2, plot.Bottom + 23);
    }

    private void DrawGrid(DrawingContext drawingContext, Rect plot, double scale, bool percentage)
    {
        for (var tick = 0; tick <= 4; tick++)
        {
            var y = plot.Bottom - tick * plot.Height / 4;
            drawingContext.DrawLine(GridPen, new(plot.Left, y), new(plot.Right, y));
            var value = scale * tick / 4;
            var label = Format($"{value:0.#}{(percentage ? "%" : "")}", Muted);
            drawingContext.DrawText(label, new(plot.Left - label.Width - 6, y - 7));
        }
    }

    private FormattedText Format(string label, Brush color) => new(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        ChartFace, 12, color, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void Write(DrawingContext drawingContext, string label, Point point) => drawingContext.DrawText(Format(label, Muted), point);

    private void Center(DrawingContext drawingContext, string label, double x, double y, Brush? color = null)
    {
        var text = Format(label, color ?? Muted);
        drawingContext.DrawText(text, new(x - text.Width / 2, y));
    }
}
public enum GamingSensorChannel { Cpu, Gpu, Ram, Temperature }

public sealed class GamingSensorTrend : FrameworkElement
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points),
        typeof(IReadOnlyList<GamingHardwarePoint>), typeof(GamingSensorTrend),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ChannelProperty = DependencyProperty.Register(nameof(Channel),
        typeof(GamingSensorChannel), typeof(GamingSensorTrend),
        new FrameworkPropertyMetadata(GamingSensorChannel.Cpu, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LineProperty = DependencyProperty.Register(nameof(Line),
        typeof(Brush), typeof(GamingSensorTrend), new FrameworkPropertyMetadata(Brushes.SkyBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<GamingHardwarePoint>? Points { get => (IReadOnlyList<GamingHardwarePoint>?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public GamingSensorChannel Channel { get => (GamingSensorChannel)GetValue(ChannelProperty); set => SetValue(ChannelProperty, value); }
    public Brush Line { get => (Brush)GetValue(LineProperty); set => SetValue(LineProperty, value); }

    private GamingHardwarePoint? _hoverSample;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Points is not { Count: > 0 } points || ActualWidth <= 0) { return; }
        var start = points[0].Seconds;
        var end = points[^1].Seconds;
        var time = start + Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1) * (end - start);
        var nearest = points.MinBy(point => Math.Abs(point.Seconds - time));
        if (ReferenceEquals(nearest, _hoverSample)) { return; }
        _hoverSample = nearest;
        ToolTip = nearest is null ? null :
            $"{nearest.Time} s\n{nearest.Load}\n{nearest.Thermals}\n{nearest.Power}\n{nearest.Clocks}\n{nearest.MemoryAndIo}";
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverSample = null;
        ToolTip = null;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (Points is not { Count: > 0 } samples || ActualWidth < 3 || ActualHeight < 3) { return; }
        var start = samples[0].Seconds;
        var duration = Math.Max(.001, samples[^1].Seconds - start);
        Draw(drawingContext, samples, new Pen(Line, 1.5), start, duration, Channel switch
        {
            GamingSensorChannel.Cpu => point => point.Cpu,
            GamingSensorChannel.Gpu => point => point.Gpu,
            GamingSensorChannel.Ram => point => point.Ram,
            _ => point => point.CpuTemperature,
        });
        if (Channel == GamingSensorChannel.Temperature)
        { Draw(drawingContext, samples, new Pen(Brushes.Plum, 1.2), start, duration, point => point.GpuTemperature); }
    }

    private void Draw(DrawingContext drawingContext, IReadOnlyList<GamingHardwarePoint> samples, Pen pen, double start,
        double duration, Func<GamingHardwarePoint, double?> select)
    {
        var scale = Math.Max(100, samples.Select(select).Max() ?? 100);
        Point? prior = null;
        double? priorSeconds = null;
        foreach (var sample in samples)
        {
            if (select(sample) is not { } value) { prior = null; priorSeconds = null; continue; }
            if (priorSeconds is { } previousTime && sample.Seconds - previousTime > 3) { prior = null; }
            var point = new Point(1 + (ActualWidth - 2) * (sample.Seconds - start) / duration,
                1 + (ActualHeight - 2) * (1 - Math.Clamp(value / scale, 0, 1)));
            if (prior is { } previous) { drawingContext.DrawLine(pen, previous, point); }
            else { drawingContext.DrawEllipse(pen.Brush, null, point, 1.5, 1.5); }
            prior = point;
            priorSeconds = sample.Seconds;
        }
    }
}

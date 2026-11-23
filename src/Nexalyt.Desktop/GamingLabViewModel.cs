using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Desktop;

internal sealed record GamingHardwareSummary(int Count, double? CpuMean, double? RamMean, double? GpuMean)
{
    public IReadOnlyList<GamingHardwarePoint> Timeline { get; init; } = [];
    private static string Percent(double? value) => value is { } percent ? $"{percent:0.#}%" : "N/A";
    public string Text => Count == 0 ? "Không có mẫu phần cứng đồng thời."
        : $"{Count} mẫu hệ thống · CPU {Percent(CpuMean)} · RAM {Percent(RamMean)} · GPU NVIDIA {Percent(GpuMean)}";
}

internal sealed record GamingStreamView(GameFrameSeries Stream, GameFrameMetrics? Metrics, bool UnlocatedLoss)
{
    public string Label => Stream.Label;
    public string Fps => Metrics is { } m ? $"{m.AverageFps:0.##}" : "N/A";
    public string OnePercentLow => Metrics?.OnePercentLow is { } value ? $"{value:0.##}" : "N/A";
    public string Percentiles => Metrics is { } m ? $"p50 {m.MedianMilliseconds:0.##} ms · p95 {m.P95Milliseconds:0.##} ms · p99 {m.P99Milliseconds:0.##} ms" : "";
    public string P99 => Metrics is { } m ? $"{m.P99Milliseconds:0.##} ms" : "N/A";
    public string Stutters => !UnlocatedLoss && Metrics is { Intervals: >= 31 } m ? $"{m.StutterCandidates}" : "N/A";
    public string Details => Metrics is { } m
        ? $"{m.Intervals:N0} khoảng ứng dụng · {m.DurationSeconds:0.0} s hợp lệ · {Stream.NotDisplayed:N0} không hiển thị · {Stream.Generated:N0} tạo thêm · {Stream.FrameTypeUnknown + Stream.Excluded:N0} loại khỏi phép tính"
        : "Luồng chưa có đủ khoảng khung hình hợp lệ.";
}

internal sealed record GamingSessionView(string Name, string Source, GamingTrace Trace, GamingStreamView[] Streams,
    GamingHardwareSummary Hardware, DateTimeOffset At)
{
    public IReadOnlyList<GamingProcessPoint> Processes { get; init; } = [];
    public long? CaptureStart { get; init; }
    public string? EndEvent { get; init; }
    public string Label => $"{At:HH:mm:ss} · {Name} · {Source}";
    public string Quality => Trace.LimitReached ? "Một phần dữ liệu: chạm giới hạn dòng."
        : Trace.HasKnownLoss ? $"Có mất dữ liệu: ETW {Trace.EventsLost ?? 0:N0} sự kiện, {Trace.BuffersLost ?? 0:N0} buffer, {Trace.OverflowedPresents ?? 0:N0} present tràn."
        : Trace.EventsLost is not null && Trace.BuffersLost is not null && Trace.OverflowedPresents is not null
            ? "Các mẫu không báo mất sự kiện ETW."
            : "Nguồn này không cung cấp đủ bộ đếm mất sự kiện ETW.";
}

internal sealed class GamingLabViewModel(Func<long, long, GamingHardwareSummary> readHardware) : INotifyPropertyChanged
{
    private const int RetainedSessions = 4;
    private const int MaximumProcessSamples = 64;
    private readonly List<(long Timestamp, ProcessResourceRow[] Rows)> _processSamples = [];
    private readonly List<(long Timestamp, double? Temperature, double? Power)> _intelSamples = [];
    private string? _stopEvent;
    public IReadOnlyList<int> CaptureDurations { get; } = [30, 60, GamingCapture.MaximumCaptureSeconds];
    public int CaptureDuration { get; set; } = 60;
    internal bool IsCapturing => _captureStop is not null;
    public string Diagnosis => GamingDiagnosis.Describe(Session, Stream);
    public bool HasEvidence => Session is not null && Stream?.Metrics is not null;
    public IReadOnlyList<GamingSpike> Spikes => GamingDiagnosis.Spikes(Session, Stream);
    public string SystemEvents => Session?.EndEvent ?? "Phiên này không có sự kiện vòng đời. Nhật ký Windows chưa được thu.";
    private readonly bool _captureInstalled = GamingCapture.Installed;
    private GamingTarget[] _targets = [];
    private GamingTarget? _target;
    private GamingSessionView? _session, _comparison;
    private GamingStreamView? _stream, _otherStream;
    private Task? _work;
    private TaskCompletionSource? _captureStop;
    private CancellationTokenSource? _import;
    private bool _pending, _closing, _captureBlocked, _captureReady;
    private string _status = "Chọn tiến trình đang chạy hoặc nhập CSV PresentMon v2 có CPUStartQPC và FrameType.";

    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<GamingTarget> Targets => _targets;
    public ObservableCollection<GamingSessionView> Sessions { get; } = [];
    public bool CanOperate => !_pending && !_closing;
    public bool CanStart => CanOperate && _target is not null && _captureInstalled && _captureReady && !_captureBlocked;
    public bool CanStop => _captureStop is { Task.IsCompleted: false };
    public string Status => _status;
    public string CaptureAvailability => _captureInstalled
        ? "Phiên tối đa 120 giây · dữ liệu trong RAM · quyền ETW do Windows quyết định."
        : "Bản EXE này chưa kèm bộ thu. Vẫn có thể nhập trace.";

    public GamingTarget? Target
    {
        get => _target;
        set { if (_target == value) { return; } _target = value; Notify(); Notify(nameof(CanStart)); }
    }

    public GamingSessionView? Session
    {
        get => _session;
        set
        {
            if (ReferenceEquals(_session, value)) { return; }
            _session = value;
            Notify();
            Stream = value?.Streams.FirstOrDefault();
            Notify(nameof(Diagnosis));
            Notify(nameof(HasEvidence));
            Notify(nameof(Spikes));
            Notify(nameof(SystemEvents));
            Notify(nameof(ComparisonSummary));
        }
    }

    public GamingStreamView? Stream
    {
        get => _stream;
        set
        {
            if (ReferenceEquals(_stream, value)) { return; }
            _stream = value;
            Notify();
            Notify(nameof(Diagnosis));
            Notify(nameof(HasEvidence));
            Notify(nameof(Spikes));
            Notify(nameof(ComparisonSummary));
        }
    }

    public GamingSessionView? Comparison
    {
        get => _comparison;
        set
        {
            if (ReferenceEquals(_comparison, value)) { return; }
            _comparison = value;
            Notify();
            OtherStream = value?.Streams.FirstOrDefault();
            Notify(nameof(ComparisonSummary));
        }
    }

    public GamingStreamView? OtherStream
    {
        get => _otherStream;
        set
        {
            if (ReferenceEquals(_otherStream, value)) { return; }
            _otherStream = value;
            Notify();
            Notify(nameof(ComparisonSummary));
        }
    }

    public string ComparisonSummary
    {
        get
        {
            if (Stream?.Metrics is not { } left || OtherStream?.Metrics is not { } right ||
                ReferenceEquals(Session, Comparison))
            { return "Chọn hai phiên khác nhau để đối chiếu."; }

            if (!string.Equals(Stream.Stream.Application, OtherStream.Stream.Application, StringComparison.OrdinalIgnoreCase))
            { return "Hai luồng thuộc ứng dụng khác nhau. Chọn cùng game để đối chiếu."; }
            var warning = Session?.Trace.HasKnownLoss == true || Comparison?.Trace.HasKnownLoss == true ||
                Session?.Trace.LimitReached == true || Comparison?.Trace.LimitReached == true
                ? " · Có phiên thiếu dữ liệu." : string.Empty;
            var low = left.OnePercentLow is { } a && right.OnePercentLow is { } b
                ? $" · 1% Low {a - b:+0.##;-0.##;0} FPS" : " · 1% Low chưa đủ mẫu";
            return $"Phiên đang xem − phiên đối chiếu: {left.AverageFps - right.AverageFps:+0.##;-0.##;0} FPS" + low + " · " +
                $"{left.P99Milliseconds - right.P99Milliseconds:+0.##;-0.##;0} ms p99{warning}. " +
                "Giữ cùng cảnh, cấu hình và thời lượng để đánh giá.";
        }
    }

    internal void EnableCapture() { _captureReady = true; Notify(nameof(CanStart)); }

    internal Task RefreshTargetsAsync()
    {
        if (!CanOperate) { return Task.CompletedTask; }
        return BeginAsync(async () =>
        {
            var previous = Target;
            _targets = await Task.Run(GamingCapture.FindTargets);
            Notify(nameof(Targets));
            Target = _targets.FirstOrDefault(item => item == previous);
            SetStatus(_targets.Length == 0 ? "Chưa thấy tiến trình có cửa sổ. Mở game rồi làm mới." : "Chọn game đang chạy.");
        });
    }

    internal Task ImportAsync(string path)
    {
        if (!CanOperate) { return Task.CompletedTask; }
        return BeginAsync(async () =>
        {
            using var cancellation = new CancellationTokenSource();
            _import = cancellation;
            SetStatus("Đang đọc trace…");
            var session = await Task.Run(async () =>
            {
                var fullPath = Path.GetFullPath(path);
                var root = Path.GetPathRoot(fullPath);
                if (root is not { Length: 3 } || new DriveInfo(root).DriveType != DriveType.Fixed ||
                    (File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
                { throw new InvalidDataException("Chỉ nhập tệp CSV trên ổ cố định cục bộ."); }
                using var file = File.Open(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (file.Length > GamingTraceReader.MaximumImportBytes)
                { throw new InvalidDataException("Trace lớn hơn giới hạn 32 MiB."); }
                using var reader = new StreamReader(file);
                var trace = await GamingTraceReader.ReadAsync(reader, null, null, cancellation.Token).ConfigureAwait(false);
                return BuildSession(trace, "Trace nhập", new(0, null, null, null));
            }, cancellation.Token);
            Publish(session);
        });
    }

    internal Task StartAsync()
    {
        if (!CanStart || Target is not { } target) { return Task.CompletedTask; }
        _processSamples.Clear();
        _intelSamples.Clear();
        _stopEvent = null;
        var duration = CaptureDuration;
        _captureStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var signal = _captureStop.Task;
        Notify(nameof(CanStop));
        return BeginAsync(async () =>
        {
            SetStatus("Đang mở phiên ETW cho " + target.Name + "…");
            var captured = await Task.Run(() => GamingCapture.RunAsync(target, duration, signal));
            var hardware = readHardware(captured.StartedAt, captured.EndedAt);
            if (_intelSamples.Count > 0 && hardware.Timeline.Count > 0)
            {
                var intel = _intelSamples.Where(sample => sample.Timestamp >= captured.StartedAt && sample.Timestamp <= captured.EndedAt)
                    .Select(sample => (Seconds: Stopwatch.GetElapsedTime(captured.StartedAt, sample.Timestamp).TotalSeconds, sample.Temperature, sample.Power))
                    .ToArray();
                var next = 0;
                var merged = hardware.Timeline.Select(point =>
                {
                    while (next < intel.Length && intel[next].Seconds <= point.Seconds) { next++; }
                    if (next == 0 || point.Seconds - intel[next - 1].Seconds > 1.5) { return point; }
                    var sample = intel[next - 1];
                    return point with
                    {
                        CpuTemperature = sample.Temperature ?? point.CpuTemperature,
                        CpuPower = sample.Power ?? point.CpuPower,
                        IntelOffset = sample.Temperature.HasValue || sample.Power.HasValue ? point.Seconds - sample.Seconds : null,
                    };
                }).ToArray();
                hardware = hardware with { Timeline = Array.AsReadOnly(merged) };
            }
            if (captured.Trace.Streams.Any(stream => stream.Frames.Length > 0))
            {
                var session = await Task.Run(() => BuildSession(captured.Trace, "Live ETW", hardware));
                var processPoints = _processSamples.Where(sample => sample.Timestamp >= captured.StartedAt && sample.Timestamp <= captured.EndedAt)
                    .Select(sample => new GamingProcessPoint(Stopwatch.GetElapsedTime(captured.StartedAt, sample.Timestamp).TotalSeconds, sample.Rows))
                    .ToArray();
                Publish(session with
                {
                    CaptureStart = captured.StartedAt,
                    Processes = Array.AsReadOnly(processPoints),
                    EndEvent = $"{Stopwatch.GetElapsedTime(captured.StartedAt, captured.EndedAt).TotalSeconds:0.0} s · " + (_stopEvent ?? captured.Status),
                });
            }
            SetStatus(captured.Status);
        });
    }

    internal void ObserveIntelCpu(long timestamp, double? temperature, double? power)
    {
        if (IsCapturing && _intelSamples.Count < 512) { _intelSamples.Add((timestamp, temperature, power)); }
    }

    internal void ObserveProcesses(long timestamp, ProcessResourceRow[] rows)
    {
        if (IsCapturing && _processSamples.Count < MaximumProcessSamples && rows.Length > 0)
        { _processSamples.Add((timestamp, rows)); }
    }

    internal void Stop(string reason = "Đã yêu cầu dừng.")
    {
        if (_captureStop?.TrySetResult() == true)
        {
            _stopEvent = reason;
            SetStatus("Đang đóng phiên thu…");
            Notify(nameof(CanStop));
        }
    }

    internal Task CloseAsync()
    {
        _closing = true;
        Stop();
        _import?.Cancel();
        return _work ?? Task.CompletedTask;
    }

    private Task BeginAsync(Func<Task> run)
    {
        _pending = true;
        Notify(nameof(CanOperate));
        Notify(nameof(CanStart));
        return _work = RunAsync(run);
    }

    private async Task RunAsync(Func<Task> run)
    {
        await Task.Yield();
        try { if (!_closing) { await run(); } }
        catch (UnauthorizedAccessException error)
        {
            SetStatus(error.Message.StartsWith("Windows từ chối", StringComparison.Ordinal)
                ? error.Message : "Windows từ chối quyền đọc. Kiểm tra tệp hoặc quyền phiên hiệu năng.");
        }
        catch (InvalidDataException error)
        {
            SetStatus(error.Message);
        }
        catch (OperationCanceledException) { SetStatus("Đã hủy."); }
        catch (IOException error)
        {
            if (error.Message.StartsWith("Chưa xác nhận", StringComparison.Ordinal) ||
                error.Message.StartsWith("Phiên thu quá thời hạn", StringComparison.Ordinal))
            {
                _captureBlocked = true;
                SetStatus(error.Message);
            }
            else if (error.Message.StartsWith("Trình thu", StringComparison.Ordinal)) { SetStatus(error.Message); }
            else { SetStatus("Không đọc được tệp hoặc bộ thu. Kiểm tra bản cài và đường dẫn."); }
        }
        catch (InvalidOperationException) { SetStatus("Tiến trình đã thay đổi hoặc đã đóng. Hãy chọn lại."); }
        catch (ArgumentException) { SetStatus("Nguồn đã chọn không còn khả dụng."); }
        catch (Win32Exception) { SetStatus("Windows không mở được tiến trình hoặc bộ thu."); }
        finally
        {
            _import = null;
            _captureStop = null;
            _processSamples.Clear();
            _intelSamples.Clear();
            _pending = false;
            Notify(nameof(CanOperate));
            Notify(nameof(CanStart));
            Notify(nameof(CanStop));
        }
    }

    private static GamingSessionView BuildSession(GamingTrace trace, string source, GamingHardwareSummary hardware)
    {
        var streams = trace.Streams.Where(stream => stream.Frames.Length > 0)
            .Select(stream => new GamingStreamView(stream, stream.Calculate(), trace.UnlocatedLoss)).ToArray();
        if (streams.Length == 0) { throw new InvalidDataException("Trace không có đủ hai khung hình ứng dụng cùng một luồng."); }
        return new(streams[0].Stream.Application, source, trace, streams, hardware, DateTimeOffset.Now);
    }

    private void Publish(GamingSessionView session)
    {
        if (_closing) { return; }
        Sessions.Insert(0, session);
        Session = session;
        if (Sessions.Count > RetainedSessions)
        {
            if (ReferenceEquals(Comparison, Sessions[^1])) { Comparison = null; }
            Sessions.RemoveAt(Sessions.Count - 1);
        }
        SetStatus("Đã mở phiên. Các phiên được giữ trong RAM.");
    }

    private void SetStatus(string status) { _status = status; Notify(nameof(Status)); }
    private void Notify([CallerMemberName] string? property = null) => PropertyChanged?.Invoke(this, new(property));
}

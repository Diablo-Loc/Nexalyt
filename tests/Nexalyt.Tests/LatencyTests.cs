using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.LatencyHost;
namespace Nexalyt.Tests;

[TestClass]
public sealed class LatencyTests
{
    private static readonly string[] NativeImports = ["StartTraceW", "ControlTraceW", "GetNamedPipeServerProcessId"];
    private static readonly double[] DpiScales = [1, 1.25, 1.5, 2];
    private static readonly double[] DpiWidths = [425, 740, 1200];
    private static readonly string[] TimelineLabels = ["Mốc thứ nhất", "Mốc thứ hai"];
    private static readonly Guid Nonce = Guid.Parse("2cb2b131-04cd-4f15-90fa-b9831882b5d3");
    private static LatencyReport Report() => new(1, Nonce, DateTimeOffset.UtcNow, 30, "DurationElapsed", 4, 0, 0, true, false, 0, 0, 0, 1, 1, 1, 1200, 250,
        [new("fixture.sys", 1, 1, 1450, 1200)], [new(17, 1, "fixture.exe", 1)], [new(0, 1, 1, 1450, 1200)]);
    private static void Feed(LatencyAccumulator value, Action action) { value.EventTime(0); Assert.IsTrue(value.AcceptEvent()); action(); }

    [TestMethod]
    public void AbsentInitialQpcCannotBecomeDurationSinceTraceStart()
    {
        var a = new LatencyAccumulator(); var payload = new byte[8];
        a.EventTime(.0007251); Assert.IsTrue(a.AcceptEvent());
        if (a.InterruptStart(payload)) { a.Interrupt(true, 15, 1, .7251); }
        BinaryPrimitives.WriteInt64LittleEndian(payload, -1); Assert.IsFalse(a.InterruptStart(payload));
        Assert.IsFalse(a.InterruptStart(new byte[7]));
        BinaryPrimitives.WriteInt64LittleEndian(payload, 481141601978); Assert.IsTrue(a.InterruptStart(payload));
        Feed(a, () => a.Interrupt(true, 7, 1, .2135));
        Feed(a, () => a.IsrEvent(50, 2, 1, 0, 1, .1003));
        var report = a.Build(Nonce, DateTimeOffset.UtcNow, 30, "DurationElapsed", 0, true);
        LatencyProtocol.Validate(report, Nonce);
        Assert.AreEqual(213.5, report.HighestDpcUs, .000001); Assert.AreEqual(100.3, report.HighestIsrUs, .000001);
        Assert.AreEqual(1L, report.DpcCount); Assert.AreEqual(3L, report.InvalidEvents);
        Assert.IsFalse(report.Complete, "Excluded invalid data must remain disclosed, never a complete measurement.");
    }
    [TestMethod]
    public void DpcIsrConvertMillisecondsAndResolveOnlyKnownKernelRanges()
    {
        var value = new LatencyAccumulator();
        Feed(value, () => value.ImageLoad(4, 0x1000, 0x200, @"C:\Windows\System32\drivers\fixture.sys"));
        Feed(value, () => value.Interrupt(true, 0, 0x1001, 1.2)); Feed(value, () => value.Interrupt(false, 0, 0x1002, .25));
        Feed(value, () => value.ImageLoad(22, 0x2000, 0x100, "user.dll")); Feed(value, () => value.Interrupt(true, 1, 0x2001, .1));
        var report = value.Build(Nonce, DateTimeOffset.UtcNow, 30, "DurationElapsed", 0, true);
        LatencyProtocol.Validate(report, Nonce); Assert.AreEqual(1200d, report.HighestDpcUs); Assert.AreEqual(250d, report.HighestIsrUs);
        Assert.AreEqual(1L, report.UnmappedRoutines); Assert.HasCount(1, report.Modules); Assert.AreEqual("fixture.sys", report.Modules[0].Module);
        Assert.AreEqual(1450d, report.Modules[0].TotalUs); Assert.HasCount(2, report.Cpus);
    }
    [TestMethod]
    public void UnloadedOverlappingAndOverflowingImageRangesCannotMisattribute()
    {
        var value = new LatencyAccumulator();
        Feed(value, () => value.ImageLoad(4, 100, 50, "old.sys")); Feed(value, () => value.ImageLoad(4, 110, 50, "new.sys"));
        Feed(value, () => value.Interrupt(true, 0, 105, 1)); Feed(value, () => value.Interrupt(true, 0, 120, 1));
        Feed(value, () => value.ImageUnload(110)); Feed(value, () => value.Interrupt(false, 0, 120, 1));
        Feed(value, () => value.ImageLoad(4, ulong.MaxValue - 2, 20, "overflow.sys"));
        var report = value.Build(Nonce, DateTimeOffset.UtcNow, 30, "DurationElapsed", 0, true);
        Assert.AreEqual(2L, report.UnmappedRoutines); Assert.AreEqual(1L, report.InvalidEvents); Assert.AreEqual("new.sys", report.Modules.Single().Module); Assert.IsFalse(report.Complete);
    }
    [TestMethod]
    public void ExitedAndReusedPidsKeepSeparateFaultInstancesAndRejectStaleThreads()
    {
        var value = new LatencyAccumulator();
        Feed(value, () => value.ProcessStart(17, "first.exe")); Feed(value, () => value.ThreadStart(23, 17)); Feed(value, () => value.HardFault(23));
        Feed(value, () => value.ProcessStop(17)); Feed(value, () => value.ProcessStart(17, "second.exe"));
        Feed(value, () => value.HardFault(23)); Feed(value, () => value.ThreadStart(23, 17)); Feed(value, () => value.HardFault(23));
        var report = value.Build(Nonce, DateTimeOffset.UtcNow, 30, "DurationElapsed", 0, true); LatencyProtocol.Validate(report, Nonce);
        Assert.HasCount(2, report.Processes); Assert.AreEqual(1L, report.UnknownProcessFaults); Assert.AreEqual(3L, report.HardFaults);
        Assert.AreNotEqual(report.Processes[0].Instance, report.Processes[1].Instance); Assert.IsTrue(report.Complete);
    }
    [TestMethod]
    public void InvalidDurationsAndEventBudgetYieldExplicitPartialReport()
    {
        var value = new LatencyAccumulator();
        Feed(value, () => value.Interrupt(true, 0, 1, double.NaN)); Feed(value, () => value.Interrupt(false, -1, 1, 1));
        for (var i = 2; i < LatencyProtocol.MaximumEvents; i++) { Assert.IsTrue(value.AcceptEvent()); }
        Assert.IsFalse(value.AcceptEvent()); Assert.IsTrue(value.Limited);
        var report = value.Build(Nonce, DateTimeOffset.UtcNow, 2, "EventLimit", 2, true, 1); LatencyProtocol.Validate(report, Nonce);
        Assert.AreEqual(2L, report.InvalidEvents); Assert.AreEqual(0L, report.DpcCount); Assert.IsFalse(report.Complete);
    }
    [TestMethod]
    public void AggregateCapAndWireTruncationAreDisclosed()
    {
        var value = new LatencyAccumulator();
        for (var i = 0; i <= LatencyProtocol.MaximumAggregates; i++) { Feed(value, () => value.ProcessStart(i + 1, "fixture.exe")); }
        Assert.IsTrue(value.Limited); Assert.IsFalse(value.Build(Nonce, DateTimeOffset.UtcNow, 30, "DurationElapsed", 0, true).Complete);
    }
    [TestMethod]
    public void NewNativeImportsAreExactlyScopedSystem32DeclarationsOnly()
    {
        var methods = typeof(LatencySessionLease).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            .Where(method => Attribute.IsDefined(method, typeof(System.Runtime.InteropServices.DllImportAttribute))).ToArray();
        CollectionAssert.AreEquivalent(NativeImports, methods.Select(method => method.Name).ToArray());
        foreach (var method in methods)
        {
            var paths = (System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute)Attribute.GetCustomAttribute(method, typeof(System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute))!;
            Assert.AreEqual(System.Runtime.InteropServices.DllImportSearchPath.System32, paths.Paths);
        }
    }
    [TestMethod]
    public void SessionAbiHasFixedKernelFlagsQpcBuffersAndNoFileOrStackCapture()
    {
        var name = LatencyProtocol.SessionName(Nonce); var data = LatencySessionLease.Properties(name, true);
        uint At(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));
        Assert.AreEqual((uint)data.Length, At(0)); Assert.AreEqual(120u, At(116)); Assert.AreEqual(name + "\0", Encoding.Unicode.GetString(data, 120, data.Length - 120));
        Assert.AreEqual(Nonce, new Guid(data.AsSpan(24, 16)));
        Assert.ThrowsExactly<IOException>(() => LatencySessionLease.Properties(LatencyProtocol.SessionName(new Guid("9e814aad-3204-11d2-9a82-006008a86939")), true));
        Assert.AreEqual(1u, At(40)); Assert.AreEqual(0x20000u, At(44)); Assert.AreEqual(64u, At(48)); Assert.AreEqual(64u, At(52)); Assert.AreEqual(512u, At(56));
        Assert.AreEqual(0x02000100u, At(64)); Assert.AreEqual(0x10002067u, At(72)); Assert.AreEqual(0u, At(112));
        Assert.ThrowsExactly<IOException>(() => LatencySessionLease.Properties("NT Kernel Logger", true));
    }
    private sealed class Api : ILatencySessionApi
    {
        internal readonly List<(ulong Handle, string Name, uint Mode)> Calls = [];
        internal uint StartCode, StopCode;
        public uint Start(string name, byte[] properties, out ulong handle) { handle = 0x12345678; return StartCode; }
        public uint Control(ulong handle, string name, byte[] properties, uint mode)
        {
            Calls.Add((handle, name, mode)); if (mode == 1) { return StopCode; }
            BinaryPrimitives.WriteUInt32LittleEndian(properties.AsSpan(88), 7); BinaryPrimitives.WriteUInt32LittleEndian(properties.AsSpan(100), 2); return 0;
        }
    }
    [TestMethod]
    public void LeaseNeverTakesOverExistingSessionAndRetainsFailedStopOwnership()
    {
        var occupied = new Api { StartCode = 183 }; var rejected = new LatencySessionLease(Nonce, occupied);
        Assert.ThrowsExactly<System.ComponentModel.Win32Exception>(rejected.Start); Assert.IsTrue(rejected.Stop()); Assert.HasCount(0, occupied.Calls);
        var api = new Api { StopCode = 5 }; var lease = new LatencySessionLease(Nonce, api); lease.Start();
        Assert.AreEqual((7L, 2L), lease.Loss()); Assert.IsFalse(lease.Stop()); Assert.IsFalse(lease.Stopped);
        api.StopCode = 0; Assert.IsTrue(lease.Stop()); Assert.IsTrue(lease.Stop()); Assert.HasCount(3, api.Calls);
        Assert.IsTrue(api.Calls.All(call => call.Handle == 0x12345678 && call.Name == LatencyProtocol.SessionName(Nonce)));
        Assert.ThrowsExactly<IOException>(lease.Start);
    }
    [TestMethod]
    public void ProtocolRejectsInvalidNoncesCountsNamesAndNonfiniteValues()
    {
        var report = Report(); LatencyProtocol.Validate(report, Nonce); Assert.IsTrue(report.Complete);
        foreach (var invalid in new[] { report with { Nonce = Guid.NewGuid() }, report with { Schema = 4 }, report with { EventsRead = 0 }, report with { DurationSeconds = double.NaN }, report with { DurationSeconds = 41 }, report with { HighestDpcUs = 0 },
            report with { Modules = [new(@"C:\secret\bad.sys", 1, 0, 1, 1)] }, report with { Cpus = [new(-1, 1, 0, 1, 1)] }, report with { Modules = [report.Modules[0], report.Modules[0]] } })
        { Assert.ThrowsExactly<InvalidDataException>(() => LatencyProtocol.Validate(invalid, Nonce)); }
        Assert.IsFalse((report with { BuffersLost = 1 }).Complete); Assert.IsFalse((report with { SessionStopped = false }).Complete); Assert.IsFalse((report with { DurationSeconds = 2 }).Complete);
    }
    private static MemoryStream Frame(LatencyReport report)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(report); var bytes = new byte[4 + payload.Length]; BinaryPrimitives.WriteInt32LittleEndian(bytes, payload.Length); payload.CopyTo(bytes, 4); return new(bytes);
    }
    [TestMethod]
    public void EscapedUnicodeNamesRemainWithinWireBudgetWithExplicitPartialRows()
    {
        var report = Report() with { EventsRead = 1024, DpcCount = 256, IsrCount = 0, HardFaults = 128, HighestDpcUs = 1, HighestIsrUs = 0, UnmappedRoutines = 128,
            Modules = Enumerable.Range(0, 128).Select(i => new LatencyModuleRow(new string('界', 124) + i, 1, 0, 1, 1)).ToArray(),
            Processes = Enumerable.Range(1, 128).Select(i => new LatencyProcessRow(i, i, new string('界', 128), 1)).ToArray(),
            Cpus = Enumerable.Range(0, 256).Select(i => new LatencyCpuRow(i, 1, 0, 1, 1)).ToArray() };
        var payload = LatencyProtocol.Encode(report); Assert.IsTrue(payload.Length <= LatencyProtocol.MaximumWireBytes);
        var result = JsonSerializer.Deserialize<LatencyReport>(payload)!; LatencyProtocol.Validate(result, Nonce);
        Assert.IsTrue(result.Limited); Assert.IsFalse(result.Complete); Assert.AreEqual(256L, result.DpcCount); Assert.AreEqual(128L, result.HardFaults);
        Assert.IsTrue(result.Modules.Length < report.Modules.Length);
    }
    [TestMethod]
    public async Task FramingRejectsOversizeEofAndWrongNonceBeforePublishing()
    {
        using var valid = Frame(Report()); var report = await LatencyCapture.ReadResultAsync(valid, Nonce, CancellationToken.None); Assert.IsTrue(report.Complete);
        using var mismatch = Frame(Report()); await Assert.ThrowsAsync<InvalidDataException>(() => LatencyCapture.ReadResultAsync(mismatch, Guid.NewGuid(), CancellationToken.None));
        var header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, LatencyProtocol.MaximumWireBytes + 1);
        using var large = new MemoryStream(header); await Assert.ThrowsAsync<InvalidDataException>(() => LatencyCapture.ReadResultAsync(large, Nonce, CancellationToken.None));
        using var shortFrame = new MemoryStream(new byte[2]); await Assert.ThrowsAsync<EndOfStreamException>(() => LatencyCapture.ReadResultAsync(shortFrame, Nonce, CancellationToken.None));
    }
    private sealed class StopReceiptStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream _input = new(bytes);
        private readonly TaskCompletionSource _stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Requests;
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        { await _stop.Task.WaitAsync(cancellationToken); return await _input.ReadAsync(buffer, cancellationToken); }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        { Assert.HasCount(1, buffer.ToArray()); Assert.AreEqual((byte)0x43, buffer.Span[0]); Requests++; _stop.TrySetResult(); return ValueTask.CompletedTask; }
        public override void Flush() { }
        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) { _input.Dispose(); } base.Dispose(disposing); }
    }
    [TestMethod]
    public async Task OperatorStopRetainsPartialResultAndConfirmedCleanupReceipt()
    {
        using var frame = Frame(Report() with { StopReason = "Cancelled", DurationSeconds = 2 });
        using var stream = new StopReceiptStream(frame.ToArray()); using var cancel = new CancellationTokenSource();
        var pending = LatencyCapture.ReadWithStopAsync(stream, Nonce, cancel.Token); Assert.IsFalse(pending.IsCompleted);
        cancel.Cancel(); var result = await pending; Assert.AreEqual(1, stream.Requests); Assert.IsTrue(result.SessionStopped);
        Assert.AreEqual("Cancelled", result.StopReason); Assert.AreEqual(1200d, result.HighestDpcUs); Assert.IsFalse(result.Complete);
    }
    [TestMethod]
    public async Task WireCancellationAndUnknownJsonFieldsAreRejected()
    {
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel(); using var valid = Frame(Report());
        await Assert.ThrowsAsync<OperationCanceledException>(() => LatencyCapture.ReadResultAsync(valid, Nonce, cancelled.Token));
        var json = JsonSerializer.Serialize(Report()); json = json[..^1] + ",\"Unexpected\":1}"; var payload = Encoding.UTF8.GetBytes(json);
        var bytes = new byte[payload.Length + 4]; BinaryPrimitives.WriteInt32LittleEndian(bytes, payload.Length); payload.CopyTo(bytes, 4); using var unknown = new MemoryStream(bytes);
        await Assert.ThrowsAsync<JsonException>(() => LatencyCapture.ReadResultAsync(unknown, Nonce, CancellationToken.None));
    }
    [TestMethod]
    public async Task WindowsFilterAndSearchDoNotRetainHiddenSelection()
    {
        await using var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null)); model.AnalyzeSystem();
        Assert.IsTrue(model.VisibleSystemFindings.Count > 0); model.SystemSearch = "nomatch-unique-fixture"; Assert.HasCount(0, model.VisibleSystemFindings); Assert.IsNull(model.SystemSelection);
        model.SystemSearch = ""; Assert.IsNotNull(model.SystemSelection); model.SystemFilter = "Ứng dụng"; Assert.IsTrue(model.VisibleSystemFindings.All(f => f.Rule.StartsWith("WIN-APPLICATION-", StringComparison.Ordinal)));
        model.SystemFilter = "Tất cả"; Assert.IsNotNull(model.SystemSelection);
    }
    [TestMethod]
    [DoNotParallelize] // DiagnosticsView and LatencyView share the WPF package part across STA fixtures.
    public void ResponsiveWindowsAndLatencyViewsConstructWithSuppliedResultsOnly()
    {
        Exception? failure = null; var thread = new Thread(() =>
        {
            try
            {
                var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
                using var windows = new DiagnosticsView(source, () => (null, null));
                Assert.IsFalse(windows.HasSystemResults);
                windows.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                ((TabItem)windows.FindName("LatencyTab")).IsSelected = true; ((TabItem)windows.FindName("WindowsIssuesTab")).IsSelected = true;
                Assert.IsFalse(windows.HasSystemResults, "Load and tab switches cannot begin diagnostics."); Assert.IsFalse(windows.LatencyWorking);
                windows.AnalyzeExistingData();
                Assert.IsTrue(windows.HasSystemResults);
                using var latency = new LatencyView(); latency.Present(Report());
                foreach (var size in new[] { new Size(425, 317), new Size(680, 480), new Size(1100, 700) })
                {
                    windows.Measure(size); windows.Arrange(new Rect(size)); windows.UpdateLayout(); latency.Measure(size); latency.Arrange(new Rect(size)); latency.UpdateLayout();
                    Assert.IsFalse(windows.LatencyWorking); Assert.IsFalse(latency.IsWorking);
                    if (size.Height < 400)
                    { Assert.IsTrue(((ScrollViewer)windows.FindName("PageScroll")).ScrollableHeight > 0); Assert.IsTrue(((ScrollViewer)latency.FindName("LatencyScroll")).ScrollableHeight > 0); }
                }
                Assert.AreEqual($"{1200:N2} µs", ((TextBlock)latency.FindName("DpcValue")).Text);
                StringAssert.Contains(((TextBlock)latency.FindName("Coverage")).Text, "không phải độ trễ chuột");
                Assert.IsNotNull(windows.FindName("WindowsIssuesTab")); Assert.IsNotNull(windows.FindName("LatencyTab"));
                source.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true }; thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(8))); Assert.IsNull(failure, failure?.ToString());
    }

    [TestMethod]
    [DoNotParallelize] // DiagnosticsView and LatencyView share the WPF package part across STA fixtures.
    public void LatencyControlsReflowAtMultipleDpiWithoutStartingMeasurement()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var repo = new DirectoryInfo(AppContext.BaseDirectory);
                while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "Nexalyt.slnx"))) { repo = repo.Parent; }
                Assert.IsNotNull(repo);
                var directory = Path.Combine(repo.FullName, "artifacts", "diagnostics-dpi-20261211", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                foreach (var scale in DpiScales)
                {
                    foreach (var width in DpiWidths)
                    {
                        using var page = new LatencyView();
                        page.Background = System.Windows.Media.Brushes.Black;
                        page.Present(Report());
                        System.Windows.Media.VisualTreeHelper.SetRootDpi(page, new System.Windows.DpiScale(scale, scale));
                        var size = new Size(width, 600);
                        page.Measure(size); page.Arrange(new Rect(size)); page.UpdateLayout();
                        Assert.AreEqual(scale, System.Windows.Media.VisualTreeHelper.GetDpi(page).DpiScaleX);
                        var start = (Button)page.FindName("StartButton"); var stop = (Button)page.FindName("StopButton");
                        Assert.IsTrue(start.IsEnabled); Assert.IsFalse(stop.IsEnabled); Assert.IsFalse(page.IsWorking);
                        var position = start.TransformToAncestor(page).Transform(new Point());
                        Assert.IsTrue(position.X >= 0 && position.X + start.ActualWidth <= width + 1, "Start must remain within the viewport.");
                        var coverage = (TextBlock)page.FindName("Coverage");
                        Assert.IsInstanceOfType<ScrollViewer>(coverage.Parent, "Narrow views must allow all coverage text to be read.");
                        // The optional time details are collapsed by default; verify the
                        // named keyboard selector/template without forcing it into the compact summary.
                        var selector = (ComboBox)page.FindName("TimelineSelector"); selector.ApplyTemplate();
                        Assert.IsNotNull(selector); selector.ItemsSource = TimelineLabels; selector.SelectedIndex = 1;
                        Assert.AreEqual("Mốc thứ hai", selector.SelectedItem);
                        Assert.IsNotNull(selector.Template.FindName("PART_Popup", selector));
                        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(width * scale), (int)(600 * scale), 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
                        bitmap.Render(page);
                        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                        using var file = File.Create(Path.Combine(directory, $"latency-{width:0}-{scale * 100:0}.png")); encoder.Save(file);
                    }
                }
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20))); Assert.IsNull(failure, failure?.ToString());
    }

    [TestMethod]
    [DataRow(30, 1)]
    [DataRow(120, 4)]
    [DataRow(300, 10)]
    public void SelectedDurationKeepsCompleteBoundedTimelineAndPeak(int seconds, int bucket)
    {
        var accumulator = new LatencyAccumulator(seconds);
        accumulator.ImageLoad(4, 0x1000, 0x100, "owned.sys");
        for (var second = 0; second < seconds; second++)
        {
            accumulator.EventTime(second + .2); Assert.IsTrue(accumulator.AcceptEvent());
            accumulator.Interrupt(true, 0, 0x1001, second == seconds - 1 ? 2.5 : .01);
        }
        var report = accumulator.Build(Nonce, DateTimeOffset.UtcNow, seconds + .25, "DurationElapsed", 0, true);
        LatencyProtocol.Validate(report, Nonce);
        Assert.AreEqual(3, report.Schema); Assert.AreEqual(seconds, report.RequestedDurationSeconds);
        Assert.AreEqual(bucket, report.TimelineBucketSeconds); Assert.IsTrue(report.Complete);
        Assert.HasCount(30, report.Timeline); Assert.IsTrue(report.Timeline.All(row => row.Second % bucket == 0));
        Assert.AreEqual((long)seconds, report.Timeline.Sum(row => row.DpcCount));
        Assert.AreEqual(2500d, report.HighestDpcUs); Assert.AreEqual(2500d, report.Timeline[^1].HighestDpcUs);
        Assert.IsTrue(LatencyProtocol.Encode(report).Length <= LatencyProtocol.MaximumWireBytes);
        var contexts = DiagnosticInsights.Timeline(report, null);
        Assert.AreEqual(bucket, (contexts[0].ToUtc - contexts[0].FromUtc).TotalSeconds);
        if (seconds > 30) { Assert.IsFalse((report with { DurationSeconds = 30 }).Complete); }
        Assert.IsFalse((report with { StopReason = "Cancelled" }).Complete);
        Assert.IsFalse((report with { EventsLost = 1 }).Complete);
        Assert.IsFalse((report with { Limited = true }).Complete);
    }

    [TestMethod]
    public void LongDurationMetadataCannotBypassFixedPresetsAndLegacyBounds()
    {
        var report = Report() with { Schema = 3, RequestedDurationSeconds = 120, TimelineBucketSeconds = 4 };
        foreach (var invalid in new[] { report with { RequestedDurationSeconds = 31 }, report with { TimelineBucketSeconds = 0 },
            report with { TimelineBucketSeconds = 1 }, report with { Schema = 2 }, report with { DurationSeconds = 131 } })
        { Assert.ThrowsExactly<InvalidDataException>(() => LatencyProtocol.Validate(invalid, Nonce)); }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LatencyAccumulator(600));
        Assert.AreEqual(300, LatencyProtocol.ReadStartCommand(LatencyProtocol.StartCommand(300)));
        Assert.AreEqual(120, LatencyProtocol.ReadStartCommand(LatencyProtocol.StartCommand(120)));
        Assert.AreEqual(30, LatencyProtocol.ReadStartCommand(LatencyProtocol.StartCommand(30)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => LatencyProtocol.StartCommand(600));
        Assert.ThrowsExactly<InvalidDataException>(() => LatencyProtocol.ReadStartCommand([1, 30]));
        Assert.ThrowsExactly<InvalidDataException>(() => LatencyProtocol.ReadStartCommand([2, 30, 0, 0, 0]));
        Assert.ThrowsExactly<InvalidDataException>(() => LatencyProtocol.ReadStartCommand([1, 31, 0, 0, 0]));
    }

    [TestMethod]
    public void LongCpuSamplesKeepLaterEvidenceWithinSameRowBudgetAndRealAveragingWindow()
    {
        var sampler = new LatencyCpuSampler(20, 300); var created = DateTimeOffset.UtcNow.AddMinutes(-1).UtcTicks;
        for (var second = 0; second <= 300; second += 2)
        { sampler.Observe([new(17, created, "owned.exe", (long)second * TimeSpan.TicksPerSecond, second)], false); }
        var samples = sampler.Snapshot();
        Assert.IsTrue(samples.Length <= 128); Assert.IsTrue(samples.Any(row => row.ToSeconds >= 290));
        Assert.IsTrue(samples.All(row => row.ToSeconds - row.FromSeconds == 2 && Math.Abs(row.CpuPercent - 5) < .001));
        Assert.IsTrue(sampler.Partial, "Representative windows must disclose omitted samples.");
    }

    [STATestMethod]
    [DoNotParallelize]
    public void ReportWithoutLatencyClearsVisiblePriorMetricsAndDriverTables()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        using var page = new LatencyView(); page.Present(Report());
        Assert.IsNotNull(((DataGrid)page.FindName("Drivers")).ItemsSource);
        page.Present(null);
        Assert.AreEqual("— µs", ((TextBlock)page.FindName("DpcValue")).Text);
        Assert.AreEqual("— µs", ((TextBlock)page.FindName("IsrValue")).Text);
        Assert.AreEqual("—", ((TextBlock)page.FindName("FaultValue")).Text);
        foreach (var name in new[] { "Drivers", "Processes", "Cpus", "ProcessCpu" })
        { Assert.IsNull(((DataGrid)page.FindName(name)).ItemsSource); }
        Assert.HasCount(0, ((Canvas)page.FindName("TimelinePlot")).Children);
        Assert.AreEqual("", ((TextBlock)page.FindName("PlotCeiling")).Text);
        Assert.AreEqual("Đo", ((Button)page.FindName("StartButton")).Content);
    }
    [STATestMethod]
    [DoNotParallelize]
    public void FailedRemeasureDoesNotShowOldCoverageAsCurrent()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        using var page = new LatencyView();
        page.Present(Report());
        var coverage = (TextBlock)page.FindName("Coverage");
        Assert.Contains("DPC 1", coverage.Text);
        page.Prepare = () => throw new IOException("LatencyBusy");
        ProductExperienceTests.PumpFixtureTask(page.MeasureAsync());
        Assert.AreEqual("Chưa có số liệu của lần đo này.", coverage.Text);
        Assert.AreEqual("— µs", ((TextBlock)page.FindName("DpcValue")).Text);
        Assert.IsFalse(page.IsWorking);
        Assert.IsTrue(((Button)page.FindName("StartButton")).IsEnabled);
    }

    [TestMethod]
    public void IsrClassificationPreservesUnclaimedHandlersAndAllTiming()
    {
        var accumulator = new LatencyAccumulator();
        Feed(accumulator, () => accumulator.IsrEvent(67, 2, 0, 0, 1, .4313));
        Feed(accumulator, () => accumulator.IsrEvent(67, 2, 1, 0, 1, .1849));
        Feed(accumulator, () => accumulator.IsrEvent(50, 1, 1, 0, 1, .01));
        var report = accumulator.Build(Nonce, DateTimeOffset.UtcNow, 30, "DurationElapsed", 0, true);
        LatencyProtocol.Validate(report, Nonce);
        Assert.AreEqual(3L, report.IsrCount); Assert.AreEqual(431.3, report.HighestIsrUs, .00001);
        Assert.IsTrue(report.IsrClassesComplete); Assert.HasCount(3, report.IsrClasses);
        Assert.AreEqual(1L, report.IsrClasses.Single(row => row.ReturnValue == 0).Count);
        Assert.AreEqual(3L, report.Timeline.Sum(row => row.IsrCount));
        Assert.Contains("claimed=0", LatencyView.IsrClassification(report));
        Assert.ThrowsExactly<InvalidDataException>(() => LatencyProtocol.Validate(report with { IsrCount = 2 }, Nonce));
        Assert.ThrowsExactly<InvalidDataException>(() => LatencyProtocol.Validate(report with { IsrClasses = [report.IsrClasses[0]], IsrClassesComplete = true }, Nonce));
        Assert.ThrowsExactly<InvalidDataException>(() => LatencyProtocol.Validate(report with { IsrClasses = [report.IsrClasses[0] with { Opcode = 99 }] }, Nonce));
    }

    [TestMethod]
    public void IsrClassificationNeverExtendsEventAndAggregateBudgets()
    {
        var accumulator = new LatencyAccumulator();
        for (var version = 0; version < 17; version++)
        { Feed(accumulator, () => accumulator.IsrEvent(67, version, 1, 0, 1, .1)); }
        var report = accumulator.Build(Nonce, DateTimeOffset.UtcNow, 1, "EventLimit", 0, true);
        LatencyProtocol.Validate(report, Nonce);
        Assert.IsTrue(report.Limited); Assert.IsFalse(report.IsrClassesComplete);
        Assert.HasCount(16, report.IsrClasses); Assert.AreEqual(17L, report.IsrCount);
        Assert.AreEqual(17L, report.EventsRead); Assert.IsFalse(report.Complete);
    }

    [TestMethod]
    public void DriverAndCpuPeaksKeepDpcAndIsrSeparateWithoutChangingGlobalTiming()
    {
        var accumulator = new LatencyAccumulator();
        Feed(accumulator, () => accumulator.ImageLoad(4, 100, 20, "owned.sys"));
        Feed(accumulator, () => accumulator.Interrupt(true, 0, 101, 1.5));
        Feed(accumulator, () => accumulator.IsrEvent(67, 2, 1, 0, 101, .2));
        var report = accumulator.Build(Nonce, DateTimeOffset.UtcNow, 30, "DurationElapsed", 0, true);
        LatencyProtocol.Validate(report, Nonce);
        Assert.AreEqual(1500d, report.Modules[0].HighestDpcUs); Assert.AreEqual(200d, report.Modules[0].HighestIsrUs);
        Assert.AreEqual(1500d, report.Cpus[0].HighestDpcUs); Assert.AreEqual(200d, report.Cpus[0].HighestIsrUs);
        Assert.AreEqual(1700d, report.Modules[0].TotalUs); Assert.AreEqual(1500d, report.Modules[0].MaximumUs);
        Assert.ThrowsExactly<InvalidDataException>(() => LatencyProtocol.Validate(report with
            { Modules = [report.Modules[0] with { HighestIsrUs = 1500 }] }, Nonce));
        LatencyProtocol.Validate(Report(), Nonce); // Legacy combined peaks stay explicitly unknown.
    }

    [STATestMethod]
    [DoNotParallelize]
    public void TimelinePlotPreservesMissingBinsAndClickSelectsActualTime()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        using var page = new LatencyView { DataContext = model };
        try
        {
            var report = Report() with { Schema = 3, Timeline =
                [new(3, 1, 0, 1200, 0, "fixture.sys", 0, null, null, null, 0),
                 new(8, 0, 1, 0, 250, "fixture.sys", 1, 17, 1, "fixture.exe", 1)] };
            model.AcceptLatencyReport(report); page.Present(report);
            var size = new Size(740, 600); page.Measure(size); page.Arrange(new Rect(size)); page.UpdateLayout();
            var plot = (Canvas)page.FindName("TimelinePlot"); Assert.HasCount(2, plot.Children);
            Assert.AreEqual(plot.ActualWidth * 3 / 30, Canvas.GetLeft(plot.Children[0]), .01);
            Assert.AreEqual(plot.ActualWidth * 8 / 30, Canvas.GetLeft(plot.Children[1]), .01);
            ((Button)plot.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.AreEqual(report.StartedUtc.AddSeconds(8), model.SelectedInterval?.FromUtc);
            Assert.IsTrue(((Expander)page.FindName("TimeDetails")).IsExpanded);
            Assert.IsFalse(page.IsWorking);
            ((Expander)page.FindName("TimeDetails")).IsExpanded = false;
            var repo = new DirectoryInfo(AppContext.BaseDirectory);
            while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "Nexalyt.slnx"))) { repo = repo.Parent; }
            Assert.IsNotNull(repo);
            var folder = Path.Combine(repo.FullName, "artifacts", "diagnostics-isr-comparison-20261211", "ui-render-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            foreach (var width in new[] { 425, 740 })
            {
                var viewport = new Size(width, 680); page.Measure(viewport); page.Arrange(new Rect(viewport)); page.UpdateLayout();
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, 680, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); bitmap.Render(page);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using var image = File.Create(Path.Combine(folder, $"result-fixture-{width}.png")); encoder.Save(image);
            }
        }
        finally { ProductExperienceTests.PumpFixtureTask(source.DisposeAsync().AsTask()); }
    }

    [STATestMethod]
    [DoNotParallelize]
    public void FailedRemeasureClearsIntegratedConclusionTimelineAndAssistantContext()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var diagnostics = new DiagnosticsView(source, () => (null, null));
        var host = (ContentControl)diagnostics.FindName("LatencyHost");
        var page = (LatencyView)host.Content;
        var model = diagnostics.Model;
        try
        {
            foreach (var failure in new Exception[] { new IOException("LatencyBusy"), new OperationCanceledException(),
                new System.ComponentModel.Win32Exception(1223), new InvalidDataException("fixture invalid report"),
                new FileNotFoundException("fixture missing helper") })
            {
                var previous = Report(); model.AcceptLatencyReport(previous); page.Present(previous);
                Assert.IsTrue(model.HasLatencyResult); Assert.IsNotNull(model.LatencyConclusion);
                page.Prepare = () => throw failure;
                ProductExperienceTests.PumpFixtureTask(page.MeasureAsync());
                Assert.IsFalse(page.IsWorking); Assert.IsFalse(model.HasLatencyResult);
                Assert.IsNull(model.LatencyConclusion); Assert.HasCount(0, model.Timeline); Assert.IsNull(model.SelectedInterval);
                Assert.AreEqual("— µs", ((TextBlock)page.FindName("DpcValue")).Text);
                Assert.HasCount(0, ((Canvas)page.FindName("TimelinePlot")).Children);
                using var evidence = JsonDocument.Parse(model.LatencyChatContext().Evidence);
                Assert.AreEqual(JsonValueKind.Null, evidence.RootElement.GetProperty("report").ValueKind);
                Assert.AreEqual(JsonValueKind.Null, evidence.RootElement.GetProperty("guidance").ValueKind);
                Assert.IsTrue(((Button)page.FindName("StartButton")).IsEnabled);
            }
            var fresh = Report() with { HighestDpcUs = 1500, Modules = [new("fresh.sys", 1, 1, 1750, 1500)], Cpus = [new(0, 1, 1, 1750, 1500)] };
            model.AcceptLatencyReport(fresh); page.Present(fresh);
            Assert.IsTrue(model.HasLatencyResult); Assert.Contains("fresh.sys", model.LatencyConclusion!.Title);
            Assert.AreEqual($"{1500:N2} µs", ((TextBlock)page.FindName("DpcValue")).Text);
        }
        finally { ProductExperienceTests.PumpFixtureTask(source.DisposeAsync().AsTask()); }
    }

    [STATestMethod]
    [DoNotParallelize]
    public void CancelDuringPreparationDoesNotResurrectOldReportOrPublishAfterClose()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var diagnostics = new DiagnosticsView(source, () => (null, null));
        var page = (LatencyView)((ContentControl)diagnostics.FindName("LatencyHost")).Content;
        try
        {
            diagnostics.Model.AcceptLatencyReport(Report()); page.Present(Report());
            var prepared = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            page.Prepare = () => { entered.SetResult(); return prepared.Task; };
            var measure = page.MeasureAsync(); ProductExperienceTests.PumpFixtureTask(entered.Task);
            Assert.IsTrue(page.IsWorking); Assert.IsFalse(diagnostics.Model.HasLatencyResult);
            var closing = page.CloseAsync(); Assert.IsFalse(closing.IsCompleted);
            prepared.SetResult(); ProductExperienceTests.PumpFixtureTask(Task.WhenAll(measure, closing));
            Assert.IsFalse(page.IsWorking); Assert.IsFalse(diagnostics.Model.HasLatencyResult);
            Assert.IsNull(diagnostics.Model.LatencyConclusion); Assert.IsFalse(((Button)page.FindName("StartButton")).IsEnabled);
        }
        finally { ProductExperienceTests.PumpFixtureTask(source.DisposeAsync().AsTask()); }
    }
}

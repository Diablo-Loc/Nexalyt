using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;
namespace Nexalyt.Tests;

// WPF/BAML metadata is process-shared; match the app single-STA construction and existing UI fixtures.
[TestClass]
[DoNotParallelize]
public sealed class DiagnosticsPresentationTests
{
    private static readonly double[] LayoutWidths = [360, 640, 1200];
    private sealed class SuppliedProvider : IObservationProvider
    {
        public string Id => "supplied-diagnosis/v1";
        public Guid Session { get; } = Guid.NewGuid();
        public IReadOnlyList<MetricCapability> Capabilities { get; } = [
            new("cpu.utilization", "%", "Fixture", "test-only"), new("memory.physical.used.percent", "%", "Fixture", "test-only"),
            new("storage.volume.capacity", "GiB", "Fixture", "test-only"), new("storage.volume.available", "GiB", "Fixture", "test-only")];
        public ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested(); var at = DateTimeOffset.UtcNow;
            return ValueTask.FromResult<IReadOnlyList<MetricObservation>>(Capabilities.Select((c, i) =>
                new MetricObservation(Session, "fixture-device", "fixture/v1", c, 0, 10, 11, 1000, null, 0,
                    new(c.MetricId, new double[] { 18, 54, 100, 40 }[i], c.Unit, at, Id, MeasurementQuality.Measured))).ToArray());
        }
    }
    private static DiagnosticEventBatch Batch(params WindowsDiagnosticEvent[] events)
    {
        var now = DateTimeOffset.UtcNow;
        return new(events, "supplied 4-channel batch") { WindowStartUtc = now.AddDays(-7), WindowEndUtc = now };
    }
    [TestMethod]
    public async Task GreenRequiresValidFreshInputsAndReadFailureCannotKeepGreen()
    {
        await using var source = new MainViewModel(new SuppliedProvider()); await source.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Ready, source.State);
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        Assert.IsFalse(model.HasResults); Assert.AreEqual("Chưa đủ dữ liệu", model.GaugeTitle);
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch()));
        Assert.AreEqual(0, model.DisplayLevel); Assert.AreEqual("Chưa thấy lỗi", model.GaugeTitle);
        Assert.AreEqual("CPU 18%", model.CpuLabel); Assert.IsFalse(model.ShowRepairAction);
        await model.ReadEventsCoreAsync(_ => throw new System.IO.IOException("supplied read failure"));
        Assert.IsTrue(model.HasReadNotice); Assert.AreEqual(-1, model.DisplayLevel);
        Assert.AreEqual("Chưa đủ dữ liệu", model.GaugeTitle); Assert.IsFalse(model.ShowRepairAction);
        Assert.IsNotNull(model.MaintenanceEvents, "Old evidence must be retained, not presented as new success.");
    }
    [TestMethod]
    public async Task PartialInvalidAndExpiredLogsStayUnknownWithoutHidingRecordedIssues()
    {
        await using var source = new MainViewModel(new SuppliedProvider()); await source.LoadAsync(CancellationToken.None);
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        foreach (var batch in new[] { Batch() with { MissingChannel = true }, Batch() with { Truncated = true },
            Batch() with { WindowStartUtc = null }, Batch() with { WindowStartUtc = DateTimeOffset.UtcNow.AddDays(1) } })
        { await model.ReadEventsCoreAsync(_ => Task.FromResult(batch)); Assert.AreEqual(-1, model.DisplayLevel); }
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch()));
        Assert.AreEqual(0, model.DisplayLevel);
        model.RefreshPresentation(DateTimeOffset.UtcNow.AddMinutes(6));
        Assert.AreEqual(-1, model.DisplayLevel); Assert.IsFalse(model.ShowRepairAction);
        var crash = new WindowsDiagnosticEvent(DateTimeOffset.UtcNow.AddMinutes(-1), "System", "Microsoft-Windows-WER-SystemErrorReporting", 1001);
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(crash) with { MissingChannel = true }));
        Assert.IsTrue(model.DisplayLevel >= 2); Assert.AreEqual("Ưu tiên", model.GaugeTitle);
        Assert.AreEqual(1, model.DisplayIssues.Count); Assert.IsTrue(model.HasNotes);
    }
    [TestMethod]
    public async Task OnlyApplicableWindowsIssuesOfferRefreshAndRecheckDoesNotDiscardEvidence()
    {
        await using var source = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        var now = DateTimeOffset.UtcNow;
        var application = new WindowsDiagnosticEvent(now.AddMinutes(-1), "Application", "Application Error", 1000) { Application = "owned.exe" };
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(application)));
        Assert.IsFalse(model.ShowRepairAction, "An app crash is not evidence of damaged Windows.");
        var hardware = new WindowsDiagnosticEvent(now.AddMinutes(-1), "System", "Microsoft-Windows-WHEA-Logger", 18);
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(hardware)));
        Assert.IsFalse(model.ShowRepairAction, "Hardware issues must route to hardware evidence.");
        var restart = new WindowsDiagnosticEvent(now.AddMinutes(-1), "System", "Microsoft-Windows-Kernel-Power", 41);
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(restart)));
        Assert.IsTrue(model.ShowRepairAction); Assert.AreEqual("Kiểm tra & sửa lỗi", model.PrimaryActionText);
        var destination = -1; Assert.IsTrue(model.OpenWindowsRefresh(index => destination = index)); Assert.AreEqual(0, destination);
        var findings = model.SystemFindings; model.PrepareRecheck();
        Assert.AreEqual("Kiểm tra Windows", model.PrimaryActionText); Assert.AreSame(findings, model.SystemFindings);
        Assert.AreEqual(1, model.DisplayIssues[0].Occurrences); Assert.IsNotNull(model.DisplayIssues[0].LastObservedUtc);
    }
    [TestMethod]
    public async Task CancelAndMeasurementBusyDoNotPermitOverlappingReadsOrLateGreen()
    {
        await using var source = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        model.SetLatencyBusy(true); Assert.IsFalse(model.CanRead);
        await model.ReadEventsCoreAsync(_ => throw new InvalidOperationException("Must not read while measuring"));
        model.SetLatencyBusy(false);
        var pending = model.ReadEventsCoreAsync(async token => { await Task.Delay(Timeout.InfiniteTimeSpan, token); return Batch(); });
        Assert.IsTrue(model.IsReading); model.CancelRead(); await pending;
        Assert.IsFalse(model.IsReading); Assert.IsTrue(model.HasReadNotice); Assert.IsFalse(model.ShowRepairAction);
        var previous = model.SelectedLogDays; model.SelectedLogDays = 365; Assert.AreEqual(previous, model.SelectedLogDays);
        model.SelectedLogDays = 30; Assert.AreEqual(30, model.LogScope.Days);
    }
    [TestMethod]
    public void WrongUnitAndInvalidPercentagesCannotCreateResourceDiagnoses()
    {
        var now = DateTimeOffset.UtcNow;
        MetricCard Card(string unit, double value) => MetricCard.FromObservation(new(Guid.NewGuid(), "fixture", "1",
            new("cpu.utilization", unit, "fixture", "test-only"), 0, 1, 2, 1000, null, 0,
            new("cpu.utilization", value, unit, now, "fixture", MeasurementQuality.Measured)));
        foreach (var card in new[] { Card("ms", 99), Card("%", 101), Card("%", -1) })
        { Assert.IsFalse(DiagnosticsAnalysis.System([card], null, now).Any(f => f.Rule == "SYS-CPU-01")); }
    }
    [TestMethod]
    public void ChosenLayoutRealizesFindingContentAndReflowsWithoutStartingSources()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var source = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
                using var page = new DiagnosticsView(source, () => (null, null));
                page.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(8, 14, 24));
                var repo = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
                while (repo is not null && !System.IO.File.Exists(System.IO.Path.Combine(repo.FullName, "Nexalyt.slnx"))) { repo = repo.Parent; }
                Assert.IsNotNull(repo);
                var images = System.IO.Path.Combine(repo.FullName, "artifacts", "diagnostics-ui-20261211", "render-" + Guid.NewGuid().ToString("N"));
                System.IO.Directory.CreateDirectory(images);
                Assert.IsFalse(page.HasSystemResults);
                var at = DateTimeOffset.UtcNow;
                page.Model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(new WindowsDiagnosticEvent(at.AddMinutes(-1), "System",
                    "Microsoft-Windows-Kernel-Power", 41)))).GetAwaiter().GetResult();
                var assistant = (DiagnosticsChatView)page.FindName("Assistant");
                var preview = (System.Windows.Controls.TextBlock)assistant.FindName("EvidencePreview");
                using var context = System.Text.Json.JsonDocument.Parse(preview.Text);
                Assert.AreEqual("Cần xem", context.RootElement.GetProperty("status").GetString(), "Assistant context must reflect the completed scan, not a stale busy state.");
                foreach (var width in LayoutWidths)
                {
                    var size = new System.Windows.Size(width, 900);
                    page.Measure(size); page.Arrange(new System.Windows.Rect(size)); page.UpdateLayout();
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    var pending = new Stack<System.Windows.DependencyObject>(); pending.Push(page);
                    var labels = new List<string>(); var expanders = 0;
                    while (pending.TryPop(out var item))
                    {
                        if (item is System.Windows.Controls.TextBlock label) { labels.Add(label.Text); }
                        if (item is System.Windows.Controls.Expander expander && expander.IsExpanded) { expanders++; }
                        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(item); i++)
                        { pending.Push(System.Windows.Media.VisualTreeHelper.GetChild(item, i)); }
                    }
                    Assert.IsTrue(labels.Any(s => s.Contains("tắt máy không đúng cách", StringComparison.Ordinal)), $"Finding header missing at {width}px.");
                    Assert.IsTrue(expanders > 0, "Selected finding must open its evidence/action content.");
                    Assert.IsTrue(labels.Contains("Phát hiện"), "Finding detection content must be realized.");
                    Assert.IsTrue(labels.Contains("Nên làm gì"), "Finding advice content must be realized.");
                    Assert.IsFalse(labels.Any(s => s.Contains("Dọn dẹp", StringComparison.Ordinal)));
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)width, 900, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    bitmap.Render(page);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    using var file = System.IO.File.Create(System.IO.Path.Combine(images, $"layout-{width:0}.png"));
                    encoder.Save(file);
                }
                source.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(8)), "Inactive WPF fixture did not finish.");
        Assert.IsNull(failure, failure?.ToString());
    }

    [TestMethod]
    public async Task WindowsConclusionWorksWithoutLiveAndOptionalChannelsDoNotInvalidateCompletedCore()
    {
        await using var source = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        var batch = Batch() with { MissingChannel = true, Channels = [
            new("System", true), new("Application", true), new("Microsoft-Windows-TaskScheduler/Operational", false),
            new("Microsoft-Windows-WindowsUpdateClient/Operational", false)] };
        await model.ReadEventsCoreAsync(_ => Task.FromResult(batch));
        Assert.AreEqual(0, model.DisplayLevel, "Complete Windows core is independent of Live and optional log channels.");
        Assert.AreEqual("Chưa thấy lỗi", model.GaugeTitle); Assert.IsFalse(model.HasResourceSnapshot);
        Assert.AreEqual(50d, model.WindowsCoveragePercent); Assert.IsTrue(model.HasNotes);
        StringAssert.Contains(model.LogSummary, "System / Application");
        await model.ReadEventsCoreAsync(_ => Task.FromResult(batch with { Channels = [new("System", true), new("Application", false)] }));
        Assert.AreEqual(-1, model.DisplayLevel);
        Assert.AreEqual("Kiểm tra Windows", model.PrimaryActionText);
    }

    [TestMethod]
    public async Task ChangingNextQueryRangeDoesNotRelabelTheExistingResult()
    {
        await using var source = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch()));
        model.SelectedLogDays = 30;
        Assert.AreEqual(30, model.SelectedLogDays); StringAssert.Contains(model.LogSummary, "7 ngày");
    }
    [TestMethod]
    public void RefreshDestinationClosesAnOldManualToolsOverlayWithoutRunningMaintenance()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var model = new MaintenanceViewModel(); var view = new MaintenanceView(model);
                var overlay = (System.Windows.FrameworkElement)view.FindName("ManualWindowsOverlay");
                var work = (System.Windows.FrameworkElement)view.FindName("WorkSurface");
                overlay.Visibility = System.Windows.Visibility.Visible; work.IsEnabled = false;
                view.ShowSection(DiagnosticsViewModel.WindowsRefreshSection);
                Assert.AreEqual(System.Windows.Visibility.Collapsed, overlay.Visibility); Assert.IsTrue(work.IsEnabled);
                Assert.AreEqual(System.Windows.Visibility.Visible, ((System.Windows.FrameworkElement)view.FindName("RefreshHost")).Visibility);
                Assert.AreEqual(2, ((System.Windows.Controls.TabControl)view.FindName("Sections")).SelectedIndex);
                Assert.IsFalse(model.IsWorking, "Navigation must not start checks, cleanup or Windows servicing.");
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(5))); Assert.IsNull(failure, failure?.ToString());
    }

    [TestMethod]
    public async Task CorrectedWarningsAndBugcheckRecordsHaveDifferentAttentionLevels()
    {
        await using var source = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        var now = DateTimeOffset.UtcNow;
        var whea = new WindowsDiagnosticEvent(now.AddMinutes(-1), "System", "Microsoft-Windows-WHEA-Logger", 17) { Level = 3 };
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(whea)));
        Assert.AreEqual("Cần xem", model.GaugeTitle);
        StringAssert.Contains(model.DisplayIssues[0].Summary, "corrected"); Assert.IsFalse(model.ShowRepairAction);
        var restart = new WindowsDiagnosticEvent(now.AddMinutes(-1), "System", "Microsoft-Windows-Kernel-Power", 41);
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(restart)));
        Assert.AreEqual("Cần xem", model.GaugeTitle);
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(restart with { ErrorCode = "0x00000139" })));
        Assert.AreEqual("Ưu tiên", model.GaugeTitle); Assert.AreEqual(4, model.DisplayIssues[0].Priority);
        StringAssert.Contains(model.DisplayIssues[0].Title, "mã dừng"); Assert.IsTrue(model.ShowRepairAction);
        Assert.IsFalse(DiagnosticsAnalysis.HasBugcheck(restart with { ErrorCode = "invalid" }));
        Assert.IsFalse(DiagnosticsAnalysis.HasBugcheck(restart with { ErrorCode = "0x00000000" }));
    }
    [TestMethod]
    public async Task HistoricalOrInvalidWindowIssuesDoNotOfferCurrentRepair()
    {
        await using var source = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        var restart = new WindowsDiagnosticEvent(DateTimeOffset.UtcNow.AddDays(-3), "System", "Microsoft-Windows-Kernel-Power", 41);
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(restart)));
        Assert.HasCount(1, model.DisplayIssues); Assert.IsFalse(model.ShowRepairAction);
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(restart with { At = DateTimeOffset.UtcNow.AddMinutes(-1) }) with { WindowStartUtc = null }));
        Assert.IsFalse(model.ShowRepairAction);
    }
    [TestMethod]
    public async Task FilterEmptyAndTwoWayCollectionResetKeepTheOriginalEvidenceAndSelection()
    {
        await using var source = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        var now = DateTimeOffset.UtcNow;
        var app = new WindowsDiagnosticEvent(now.AddMinutes(-1), "Application", "Application Error", 1000) { Application = "owned.exe" };
        var restart = new WindowsDiagnosticEvent(now.AddMinutes(-2), "System", "Microsoft-Windows-Kernel-Power", 41);
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(restart, app)));
        var selected = model.SystemFindings.Single(f => f.Rule.StartsWith("WIN-APPLICATION-", StringComparison.Ordinal));
        model.SystemSelection = selected;
        model.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(DiagnosticsViewModel.DisplayIssues)) { model.SystemSelection = null; } };
        await model.ReadEventsCoreAsync(_ => Task.FromResult(Batch(restart, app)));
        Assert.AreEqual(selected.Rule, model.SystemSelection?.Rule);
        model.SystemSearch = "nonexistent-fixture-name";
        Assert.IsTrue(model.HasFilteredOutIssues); Assert.IsFalse(model.HasNoIssues);
        model.ClearFilters(); Assert.IsFalse(model.HasFilteredOutIssues); Assert.HasCount(2, model.DisplayIssues);
    }
    [TestMethod]
    public async Task TimelineSelectionSurvivesSynchronousTwoWayReset()
    {
        await using var source = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        var at = DateTimeOffset.UtcNow.AddMinutes(-1); var nonce = Guid.NewGuid();
        var report = new LatencyReport(2, nonce, at, 30, "DurationElapsed", 24, 0, 0, true, false, 0, 0, 0, 4, 2, 4, 1500, 250,
            [new("fixture.sys", 4, 2, 4000, 1500)], [new(12, 1, "app.exe", 4)], [new(0, 4, 2, 4000, 1500)])
        { Timeline = [new(3, 2, 1, 1500, 250, "fixture.sys", 2, 12, 1, "app.exe", 2),
                      new(8, 2, 1, 1500, 250, "fixture.sys", 2, 12, 1, "app.exe", 2)] };
        model.AcceptLatencyReport(report); model.SelectedInterval = model.Timeline[1];
        var selected = model.SelectedInterval.FromUtc;
        model.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(DiagnosticsViewModel.Timeline)) { model.SelectedInterval = null; } };
        model.AcceptLatencyReport(report);
        Assert.AreEqual(selected, model.SelectedInterval?.FromUtc);
    }


    [STATestMethod]
    [DoNotParallelize]
    public void LatencyTabShowsFloatingAssistantWithLatencyContextWithoutStartingSources()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var source = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        using var page = new DiagnosticsView(source, () => (null, null));
        try
        {
            ((System.Windows.Controls.TabItem)page.FindName("LatencyTab")).IsSelected = true;
            var assistant = (DiagnosticsChatView)page.FindName("Assistant");
            Assert.AreEqual(System.Windows.Visibility.Visible, assistant.Visibility);
            var preview = (System.Windows.Controls.TextBlock)assistant.FindName("EvidencePreview");
            using var data = System.Text.Json.JsonDocument.Parse(preview.Text);
            Assert.AreEqual("Độ trễ hệ thống", data.RootElement.GetProperty("scope").GetString());
            Assert.AreEqual(System.Text.Json.JsonValueKind.Null, data.RootElement.GetProperty("report").ValueKind);
            Assert.IsFalse(page.LatencyWorking);
            var draft = (System.Windows.Controls.TextBox)assistant.FindName("Question");
            assistant.SetContext(new(true, "Windows", "{}")); draft.Text = "Windows draft";
            assistant.SetContext(new(true, "Latency", "{}", true)); Assert.AreEqual("", draft.Text); draft.Text = "Latency draft";
            assistant.SetContext(new(true, "Windows", "{}")); Assert.AreEqual("Windows draft", draft.Text);
            assistant.SetContext(new(true, "Latency", "{}", true)); Assert.AreEqual("Latency draft", draft.Text);
            ((System.Windows.Controls.Button)assistant.FindName("NewChat")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Assert.AreEqual("", draft.Text);
            assistant.SetContext(new(true, "Windows", "{}")); Assert.AreEqual("Windows draft", draft.Text);
        }
        finally { ProductExperienceTests.PumpFixtureTask(source.DisposeAsync().AsTask()); }
    }
}

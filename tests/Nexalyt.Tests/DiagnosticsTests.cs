using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry.Gaming;
using System.Diagnostics;

namespace Nexalyt.Tests;

[TestClass]
public sealed class DiagnosticsTests
{
    [TestMethod]
    public void RecurrenceSeparatesModulesCodesProvidersAndExcludesFutureOrOutsideCoverage()
    {
        var now = DateTimeOffset.UtcNow;
        var crash = new WindowsDiagnosticEvent(now.AddMinutes(-1), "Application", "Application Error", 1000)
        { Application = "game.exe", Module = "a.dll", ErrorCode = "0xC0000005" };
        var batch = new DiagnosticEventBatch([crash, crash with { At = now.AddMinutes(-2), Application = "GAME.EXE" },
            crash with { Module = "b.dll" }, crash with { ErrorCode = "0x80000003" },
            crash with { Module = null, ErrorCode = null }, crash with { At = now.AddHours(1) },
            crash with { At = now.AddDays(-10) }], "fixture partial")
        { WindowStartUtc = now.AddDays(-7), WindowEndUtc = now, Truncated = true };
        var findings = DiagnosticsAnalysis.System([], batch, now);
        var apps = findings.Where(f => f.Rule.StartsWith("WIN-", StringComparison.Ordinal)).ToArray();
        Assert.AreEqual(4, apps.Length); Assert.AreEqual(4, apps.Select(f => f.Rule).Distinct().Count());
        Assert.AreEqual(4, apps.Select(f => f.Title).Distinct().Count());
        StringAssert.Contains(apps[0].Summary, "2 lần cùng nhóm lỗi");
        StringAssert.Contains(apps[0].Verify, "a.dll"); StringAssert.Contains(apps[0].Verify, "0xC0000005");
        Assert.IsTrue(findings.Any(f => f.Rule == "SYS-LOG-LIMIT"));
    }

    [TestMethod]
    public void NearbyEventsSeparateNameMatchOtherApplicationsAndUnmappedSystemEvidence()
    {
        var at = DateTimeOffset.UtcNow.AddMinutes(-1);
        var batch = new DiagnosticEventBatch([
            new(at.AddSeconds(10), "Application", "Application Error", 1000) { Application = "GAME.EXE", Module = "ntdll.dll", ErrorCode = "0xC0000005" },
            new(at.AddSeconds(10), "Application", "Application Error", 1000) { Application = "other.exe" },
            new(at.AddSeconds(10), "System", "Display", 4101),
            new(at.AddSeconds(40), "Application", "Application Error", 1000) { Application = "game.exe" }], "fixture")
        { WindowStartUtc = at.AddDays(-1), WindowEndUtc = at.AddSeconds(20) };
        var context = DiagnosticsAnalysis.EventContext(at, 10, 10.1, .5, batch, "game.exe");
        StringAssert.Contains(context, "Có 3 bản ghi"); StringAssert.Contains(context, "Trùng tên game");
        StringAssert.Contains(context, "Ứng dụng khác"); StringAssert.Contains(context, "chưa gắn được với thiết bị");
        StringAssert.Contains(context, "ntdll.dll"); StringAssert.Contains(context, "không chứng minh nguyên nhân");
        StringAssert.Contains(DiagnosticsAnalysis.EventContext(at, 0, 1, 1, batch with { WindowStartUtc = at }, "game.exe"), "chạm biên");
    }

    [TestMethod]
    public void SensorFindingsRejectStaleSyntheticAndAcpiAndKeepStartupHealthSeparate()
    {
        var now = DateTimeOffset.UtcNow;
        PerformanceCounterReading Temperature(PerformanceCounterKind kind, MeasurementQuality quality, DateTimeOffset time)
        {
            var spec = PerformanceCounterReading.Specification(kind);
            var alias = kind == PerformanceCounterKind.AcpiThermalZoneTemperature ? "acpi-_TZ.TZ00"
                : kind == PerformanceCounterKind.ExternalCpuPackageTemperature ? "cpu-sensor-00" : "nvml-gpu-00";
            return new(kind, alias, new(spec.Metric, 95, spec.Unit, time, spec.Source, quality));
        }
        var health = MetricCard.FromObservation(new(Guid.NewGuid(), "health", "1", new("storage.nvme.critical.warning", "bitmask", "NVMe", "controller"),
            0, 1, 2, 1000, null, 0, new("storage.nvme.critical.warning", 1, "bitmask", now.AddHours(-1), "NVMe", MeasurementQuality.Measured)));
        var findings = DiagnosticsAnalysis.System([], null, now,
            [Temperature(PerformanceCounterKind.NvidiaTemperature, MeasurementQuality.Measured, now),
             Temperature(PerformanceCounterKind.AcpiThermalZoneTemperature, MeasurementQuality.Measured, now),
             Temperature(PerformanceCounterKind.ExternalCpuPackageTemperature, MeasurementQuality.Synthetic, now),
             Temperature(PerformanceCounterKind.NvidiaNvapiCoreTemperature, MeasurementQuality.Measured, now.AddMinutes(-1))], [health]);
        Assert.AreEqual(1, findings.Count(f => f.Rule == "SYS-THERMAL"));
        StringAssert.Contains(findings.Single(f => f.Rule == "SYS-THERMAL").Missing, "không kết luận phần cứng hỏng");
        StringAssert.Contains(findings.Single(f => f.Rule == "SYS-STORAGE-HEALTH").Evidence, "không phải kiểm tra mới");
    }

    private static (GamingSessionView Session, GamingStreamView Stream) GameFixture()
    {
        var start = Stopwatch.Frequency * 2;
        var frames = Enumerable.Range(0, 40).Select(i => new GameFrame(start + i * Stopwatch.Frequency / 10,
            i == 35 ? 120 : 10, i == 0)).ToArray();
        var series = new GameFrameSeries("game.exe", 7, 1, frames, 0, 0, 0, 0)
        { Timeline = [new(0, 1, 10, 10, 10, 10, false), new(1, 2, 10, 10, 10, 10, false), new(2, 4, 20, 15.5, 10, 120, false)] };
        var stream = new GamingStreamView(series, series.Calculate(), false);
        return (new("game.exe", "fixture", new([series], 40, 0, 0, 0, false), [stream],
            new(1, 10, 95, 0) { Timeline = [new(3.5, 10, 95, 0, null, null, null, null)] }, DateTimeOffset.UtcNow)
            { CaptureStart = start, CaptureStartUtc = DateTimeOffset.UtcNow.AddMinutes(-1), ClockUncertaintySeconds = .2, DurationSeconds = 4 }, stream);
    }

    [TestMethod]
    public void GameFindingsReuseSpecificVerificationAndLossCannotClaimCompleteSensors()
    {
        var game = GameFixture();
        var spikes = GamingDiagnosis.Spikes(game.Session, game.Stream);
        Assert.IsTrue(spikes.Count > 0);
        var finding = DiagnosticsAnalysis.Game(game.Session, game.Stream).First(f => f.Rule == "GAME-SPIKE");
        Assert.AreEqual(spikes[0].Verification, finding.Verify); Assert.AreEqual(spikes[0].Suspected, finding.Suspected);
        StringAssert.Contains(finding.Verify, "pagefile");
        Assert.IsFalse(DiagnosticsAnalysis.Game(game.Session with { Trace = game.Session.Trace with { LimitReached = true } }, game.Stream)
            .Any(f => f.Rule == "GAME-SPIKE"));
    }

    [TestMethod]
    public async Task GamingHandoffReusesMemoryAndKeepsWholeSessionWhenRangeChanges()
    {
        var game = GameFixture(); var model = new GamingLabViewModel();
        Assert.IsTrue(model.UseDiagnosticSession(game.Session, game.Stream, game.Stream));
        Assert.IsNull(model.SetAnalysisRange(1, 3)); var range = model.AnalysisStream!;
        var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var diagnosis = new DiagnosticsViewModel(source, () => (model.AnalysisSession, model.AnalysisStream), () => (model.Session, model.Stream));
        diagnosis.UseCurrentGame();
        var destination = new GamingLabViewModel();
        Assert.IsTrue(diagnosis.OpenGaming(destination.UseDiagnosticSession));
        Assert.AreSame(game.Session, destination.Session); Assert.AreSame(game.Stream, destination.Stream);
        Assert.AreEqual(range.Stream.AnalysisStartSeconds, destination.AnalysisStream!.Stream.AnalysisStartSeconds);
        destination.ClearAnalysisRange(); Assert.AreSame(game.Stream, destination.AnalysisStream);
        Assert.AreEqual(1, destination.Sessions.Count);
        Assert.IsFalse(destination.UseDiagnosticSession(game.Session, game.Stream, range with { Stream = range.Stream with { ProcessId = 999 } }));
        await destination.CloseAsync(); Assert.IsFalse(destination.UseDiagnosticSession(game.Session, game.Stream, game.Stream));
        await model.CloseAsync(); await source.DisposeAsync();
    }

    [TestMethod]
    public void AssistantHistoryIsBoundedAndSeparateFromDiagnosis()
    {
        var conversation = new DiagnosticsConversation();
        for (var i = 0; i < 100; i++) { conversation.Add(new("fixture", new string('x', 1500))); }
        Assert.IsTrue(conversation.Messages.Count <= 24);
        Assert.IsTrue(conversation.Messages.Sum(m => m.Text.Length) <= 24000);
        var otherTab = new DiagnosticsConversation();
        Assert.AreEqual(0, otherTab.Messages.Count);
        var message = new DiagnosticsChatMessage("GEMINI", "* **Bằng chứng:** 2 mẫu");
        Assert.AreEqual("GEMINI", message.ToString());
        Assert.AreEqual("• Bằng chứng: 2 mẫu", message.DisplayText);
    }

    [TestMethod]
    public async Task AssistantContextKeepsUnavailableEvidenceExplicitWithoutInventingGame()
    {
        var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        model.AnalyzeSystem();
        var system = model.ChatContext(true);
        Assert.IsTrue(system.System);
        using var json = System.Text.Json.JsonDocument.Parse(system.Evidence);
        Assert.AreEqual("Chưa đủ dữ liệu", json.RootElement.GetProperty("status").GetString());
        var game = model.ChatContext(false);
        Assert.IsFalse(game.System);
        using var gameJson = System.Text.Json.JsonDocument.Parse(game.Evidence);
        Assert.AreEqual(System.Text.Json.JsonValueKind.Null, gameJson.RootElement.GetProperty("benchmark").ValueKind);
        Assert.IsTrue(system.Evidence.Length < 12000);
        await source.DisposeAsync();
    }

    [TestMethod]
    public async Task PresentationDoesNotInventHealthOrSessionMeasurements()
    {
        var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var presentation = new DiagnosticsViewModel(source, () => (null, null));
        presentation.AnalyzeSystem();
        Assert.AreEqual("Chưa đủ dữ liệu", presentation.SystemAssessment);
        Assert.AreEqual("—", presentation.GameSpikeValue);
        Assert.IsNull(presentation.GameSeries);
        Assert.AreEqual(0, presentation.SelectedGameFrames.Count);
        await source.DisposeAsync();
    }

    [TestMethod]
    public void AccessibleFindingNameDoesNotRepeatTechnicalEvidence()
    {
        var evidence = new string('x', 16000);
        var finding = new DiagnosticFinding("fixture", "Vấn đề đã đo", "Tóm tắt", evidence,
            "Chưa xác nhận", "Thử an toàn", "Đo lại", "Thiếu dữ liệu");
        Assert.AreEqual(finding.Title, finding.ToString());
        Assert.AreEqual(evidence, finding.Evidence);
    }

    [TestMethod]
    public void SelectedEventFieldsAreBoundedAndApplicationsStaySeparate()
    {
        Assert.AreEqual("game.exe", WindowsDiagnosticEvents.SafeName(@"C:\Private\game.exe"));
        Assert.IsNull(WindowsDiagnosticEvents.SafeName("bad\nname"));
        Assert.IsNull(WindowsDiagnosticEvents.SafeName(new string('a', 129)));
        Assert.AreEqual("0xC0000005", WindowsDiagnosticEvents.HexCode("c0000005"));
        Assert.IsNull(WindowsDiagnosticEvents.HexCode("not a code"));
        var now = DateTimeOffset.UtcNow;
        var batch = new DiagnosticEventBatch([
            new(now, "Application", "Application Error", 1000) { Application = "game.exe", Module = "ntdll.dll", ErrorCode = "0xC0000005" },
            new(now, "Application", "Application Error", 1000) { Application = "other.exe" }], "fixture");
        var findings = DiagnosticsAnalysis.System([], batch, now);
        Assert.AreEqual(2, findings.Count);
        StringAssert.Contains(findings[0].Title, "game.exe");
        StringAssert.Contains(findings[0].Evidence, "ntdll.dll");
        StringAssert.Contains(findings[0].Suspected, "chưa phải thủ phạm");
    }

    [TestMethod]
    public void EventQueryHasOnlyReviewedPathsAndProviderScopedSelections()
    {
        foreach (var channel in new[] { "System", "Application" })
        {
            var query = global::System.Xml.Linq.XDocument.Parse(WindowsDiagnosticEvents.BuildQuery(channel));
            foreach (var select in query.Descendants("Select"))
            {
                Assert.AreEqual(channel, (string?)select.Attribute("Path"));
                StringAssert.Contains(select.Value, "Provider[@Name=");
                StringAssert.Contains(select.Value, "604800000");
            }
        }
        Assert.ThrowsExactly<ArgumentException>(() => WindowsDiagnosticEvents.BuildQuery("Security"));
    }

    [TestMethod]
    public void WindowsTimeMatchPreservesPartialCoverageAndNeverClaimsCausation()
    {
        var at = DateTimeOffset.UtcNow;
        var events = new DiagnosticEventBatch([new(at.AddSeconds(10), "System", "Display", 4101)], "fixture")
        { WindowStartUtc = at.AddDays(-1), WindowEndUtc = at.AddMinutes(1), Truncated = true };
        var match = DiagnosticsAnalysis.EventContext(at, 10, 10.1, 1.25, events);
        StringAssert.Contains(match, "Có 1 bản ghi");
        StringAssert.Contains(match, "không chứng minh nguyên nhân");
        StringAssert.Contains(match, "bị giới hạn/thiếu kênh");
        StringAssert.Contains(DiagnosticsAnalysis.EventContext(at, 100, 101, 1, events), "ngoài khoảng");
        StringAssert.Contains(DiagnosticsAnalysis.EventContext(at, 10, 11, 1, null), "chưa có khoảng đọc");
        StringAssert.Contains(DiagnosticsAnalysis.EventContext(at, 10, 11, double.NaN, events), "không hợp lệ");
    }

    [TestMethod]
    [DoNotParallelize] // DiagnosticsView and LatencyView share the WPF package part across STA fixtures.
    public void DiagnosticsPageConstructsWithoutRequiringAnAttachedWindowTheme()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var model = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
                using var view = new DiagnosticsView(model, () => (null, null));
                Assert.IsFalse(view.HasSystemResults, "Opening diagnostics must not start analysis.");
                view.AnalyzeExistingData(); // Explicit supplied-data action; no log or native source.
                var size = new System.Windows.Size(1200, 760);
                view.Measure(size);
                view.Arrange(new System.Windows.Rect(size));
                view.UpdateLayout();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { },
                    System.Windows.Threading.DispatcherPriority.ContextIdle);
                var pending = new Stack<System.Windows.DependencyObject>();
                pending.Push(view);
                System.Windows.Controls.ProgressBar? coverage = null;
                while (pending.TryPop(out var node))
                {
                    if (node is System.Windows.Controls.ProgressBar bar) { coverage = bar; break; }
                    for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(node); i++)
                    { pending.Push(System.Windows.Media.VisualTreeHelper.GetChild(node, i)); }
                }
                Assert.IsNotNull(coverage, "Coverage control must be realized, not just parse as XAML.");
                Assert.AreEqual(System.Windows.Data.BindingMode.OneWay,
                    System.Windows.Data.BindingOperations.GetBinding(coverage, System.Windows.Controls.Primitives.RangeBase.ValueProperty)?.Mode);
                Assert.AreEqual(0d, coverage.Value);
                model.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception failure) { error = failure; }
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(5)), "WPF construction did not finish in the expected interval.");
        Assert.IsNull(error, error?.ToString());
    }

    [TestMethod]
    public void StoppedMeasurementsCannotBecomeCurrentFindingsButHistorySurvives()
    {
        var now = DateTimeOffset.UtcNow;
        var specification = PerformanceCounterReading.Specification(PerformanceCounterKind.NvidiaTemperature);
        var temperature = new PerformanceCounterReading(PerformanceCounterKind.NvidiaTemperature, "nvml-gpu-00",
            new(specification.Metric, 95, specification.Unit, now, specification.Source, MeasurementQuality.Measured));
        var events = new DiagnosticEventBatch([new(now.AddMinutes(-1), "System", "Display", 4101)], "supplied");
        var findings = DiagnosticsAnalysis.System([Card(now, MeasurementQuality.Measured)], events, now,
            [temperature], intelPackageC: 99, currentMeasurementsAvailable: false);
        Assert.IsTrue(findings.Any(f => f.Rule.StartsWith("WIN-DISPLAY-", StringComparison.Ordinal)));
        Assert.IsFalse(findings.Any(f => f.Rule is "SYS-CPU-01" or "SYS-THERMAL"));
        foreach (var state in new[] { DashboardState.Stopped, DashboardState.Stopping, DashboardState.Cancelled, DashboardState.Cancelling, DashboardState.Faulted })
        { Assert.IsFalse(DiagnosticsViewModel.AllowsCurrentMeasurements(state)); }
        Assert.IsTrue(DiagnosticsViewModel.AllowsCurrentMeasurements(DashboardState.Ready));
    }

    [TestMethod]
    public void RecentCrashIsPrioritizedAndInvalidPercentagesAreNotDiagnosed()
    {
        var now = DateTimeOffset.UtcNow;
        var events = new DiagnosticEventBatch([new(now.AddMinutes(-1), "System", "Microsoft-Windows-WER-SystemErrorReporting", 1001)], "supplied");
        var findings = DiagnosticsAnalysis.System([Card(now, MeasurementQuality.Measured)], events, now);
        Assert.IsTrue(findings[0].Rule.StartsWith("WIN-CRASH-", StringComparison.Ordinal));
        Assert.IsTrue(findings.Any(f => f.Rule == "SYS-CPU-01"));
        foreach (var value in new[] { 101d, -1d })
        {
            var invalid = Card(now, MeasurementQuality.Measured, value);
            Assert.IsFalse(DiagnosticsAnalysis.System([invalid], null, now).Any(f => f.Rule == "SYS-CPU-01"));
        }
    }

    [TestMethod]
    public async Task EventRefreshPreservesSelectedFindingAndSeparatesLimitsFromIssues()
    {
        await using var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var diagnosis = new DiagnosticsViewModel(source, () => (null, null));
        diagnosis.AnalyzeSystem();
        Assert.AreEqual("0 dấu hiệu · 1 thông tin / giới hạn", diagnosis.SystemFindingCount);
        var now = DateTimeOffset.UtcNow;
        var application = new WindowsDiagnosticEvent(now.AddMinutes(-1), "Application", "Application Error", 1000) { Application = "owned.exe" };
        var restart = new WindowsDiagnosticEvent(now.AddMinutes(-2), "System", "Microsoft-Windows-Kernel-Power", 41);
        await diagnosis.ReadEventsCoreAsync(_ => Task.FromResult(new DiagnosticEventBatch([restart, application], "supplied") { MissingChannel = true }));
        diagnosis.SystemSelection = diagnosis.SystemFindings.Single(f => f.Title.Contains("owned.exe", StringComparison.Ordinal));
        var selectedRule = diagnosis.SystemSelection.Rule;
        await diagnosis.ReadEventsCoreAsync(_ => Task.FromResult(new DiagnosticEventBatch([application, restart], "supplied reordered") { MissingChannel = true }));
        Assert.AreEqual(selectedRule, diagnosis.SystemSelection?.Rule);
        Assert.AreEqual("2 dấu hiệu · 1 thông tin / giới hạn", diagnosis.SystemFindingCount);
    }

    [TestMethod]
    public async Task PendingReadDisablesNavigationAndDisposalRejectsLatePublication()
    {
        await using var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        var diagnosis = new DiagnosticsViewModel(source, () => (null, null));
        diagnosis.AnalyzeSystem();
        diagnosis.SystemSelection = new("SYS-CPU-01", "CPU", "", "", "", "", "", "");
        Assert.AreEqual("Xem Tổng quan", diagnosis.RecommendedToolLabel);
        Assert.IsTrue(diagnosis.CanOpenTool);
        var completion = new TaskCompletionSource<DiagnosticEventBatch>(TaskCreationOptions.RunContinuationsAsynchronously);
        var read = diagnosis.ReadEventsCoreAsync(_ => completion.Task);
        Assert.IsFalse(diagnosis.CanRead); Assert.IsFalse(diagnosis.CanOpenTool);
        var original = diagnosis.SystemFindings;
        diagnosis.Dispose(); diagnosis.Dispose();
        completion.SetResult(new([new(DateTimeOffset.UtcNow, "System", "Display", 4101)], "late owned result"));
        await read;
        diagnosis.AnalyzeSystem();
        await diagnosis.ReadEventsCoreAsync(_ => throw new InvalidOperationException("Disposed model must not read"));
        Assert.AreSame(original, diagnosis.SystemFindings);
        Assert.IsNull(diagnosis.MaintenanceEvents);
        Assert.IsFalse(diagnosis.CanRead); Assert.IsFalse(diagnosis.CanOpenTool);
    }

    [TestMethod]
    public void DiagnosisDestinationsAreSpecificAndDiskAdviceStaysInNexalyt()
    {
        Assert.AreEqual(2, DiagnosticsViewModel.ToolFor("SYS-CPU-01"));
        Assert.AreEqual(2, DiagnosticsViewModel.ToolFor("SYS-RAM-01"));
        Assert.AreEqual(1, DiagnosticsViewModel.ToolFor("SYS-SPACE-01"));
        Assert.AreEqual(0, DiagnosticsViewModel.ToolFor("SYS-STORAGE-HEALTH"));
        var now = DateTimeOffset.UtcNow;
        MetricCard Capacity(string metric, double value) => MetricCard.FromObservation(new(
            Guid.NewGuid(), "capacity", "1", new(metric, "GiB", "supplied", "system"), 1, 1, 2, 1000, 1, 0,
            new(metric, value, "GiB", now, "supplied", MeasurementQuality.Measured)));
        var finding = DiagnosticsAnalysis.System([Capacity("storage.volume.capacity", 100), Capacity("storage.volume.available", 1)], null, now).Single();
        Assert.AreEqual("SYS-SPACE-01", finding.Rule);
        StringAssert.Contains(finding.FirstStep, "Phân tích ổ đĩa trong Nexalyt");
        StringAssert.Contains(finding.FirstStep, "xem trước và xác nhận riêng");
    }

    private static MetricCard Card(DateTimeOffset at, MeasurementQuality quality, double value = 99) => MetricCard.FromObservation(new(
        Guid.NewGuid(), "cpu", "1", new("cpu.utilization", "%", "existing source", "system"), 1, 1, 2, 1000, 1, 0,
        new("cpu.utilization", value, "%", at, "existing source", quality)));

    [TestMethod]
    public void SystemDiagnosisRejectsSyntheticStaleAndFutureMeasurements()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.IsTrue(DiagnosticsAnalysis.System([Card(now, MeasurementQuality.Measured)], null, now).Any(f => f.Rule == "SYS-CPU-01"));
        foreach (var card in new[] { Card(now, MeasurementQuality.Synthetic), Card(now.AddMinutes(-1), MeasurementQuality.Measured), Card(now.AddSeconds(1), MeasurementQuality.Measured) })
        { Assert.IsFalse(DiagnosticsAnalysis.System([card], null, now).Any(f => f.Rule == "SYS-CPU-01")); }
    }

    [TestMethod]
    public void EventIdentityRequiresChannelProviderAndIdWithoutGuessingCause()
    {
        var now = DateTimeOffset.UtcNow;
        var restart = new WindowsDiagnosticEvent(now, "System", "Microsoft-Windows-Kernel-Power", 41);
        Assert.AreEqual("restart", WindowsDiagnosticEvents.Category(restart));
        Assert.IsNull(WindowsDiagnosticEvents.Category(restart with { Provider = "Unrelated" }));
        Assert.IsNull(WindowsDiagnosticEvents.Category(restart with { Channel = "Application" }));
        var finding = DiagnosticsAnalysis.System([], new([restart], "fixture metadata"), now).Single();
        StringAssert.Contains(finding.Suspected, "không chứng minh bộ nguồn hỏng");
        StringAssert.Contains(finding.Evidence, "ID 41");
        StringAssert.Contains(finding.Missing, "Không phân tích dump");
    }

    [TestMethod]
    public void EmptyEvidenceNeverCertifiesHealthyWindows()
    {
        var finding = DiagnosticsAnalysis.System([], null, DateTimeOffset.UtcNow).Single();
        Assert.AreEqual("SYS-EVIDENCE", finding.Rule);
        StringAssert.Contains(finding.Summary, "không phải chứng nhận máy hoàn toàn khỏe");
        StringAssert.Contains(finding.Evidence, "chưa được đọc");
    }
}

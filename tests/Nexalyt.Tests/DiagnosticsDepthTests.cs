using System.Buffers.Binary;
using System.IO;
using System.Text;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class DiagnosticsDepthTests
{
    private static LatencyReport Latency() => new(1, Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(-2), 30, "DurationElapsed", 4, 0, 0, true, false, 0, 0, 0, 1, 1, 1, 1200, 250,
        [new("fixture.sys", 1, 1, 1450, 1200)], [new(17, 1, "fixture.exe", 1)], [new(0, 1, 1, 1450, 1200)]);
    private static DiagnosticsReport Report()
    {
        var now = DateTimeOffset.UtcNow;
        return new(1, now, new DiagnosticEventBatch([new(now.AddMinutes(-1), "System", "Display", 4101)], "supplied")
        { WindowStartUtc = now.AddDays(-1), WindowEndUtc = now, Channels = [new("System", true), new("Application", true)] }, Latency(),
            [new("Device", "Fixture device", "Attention", "code10", "Observed, not cause", "Compare logs", "Repeat normally", now, "supplied")], [new("cpu.utilization", "%", 20, now, "fixture")], "Supplied, never hardware qualification");
    }
    [TestMethod]
    public void DiskConfirmationDescribesOnePassNotHeatLoadDuration()
    {
        var text = HardwareDiagnosticsWindow.Confirmation(new(HardwareComponent.Disk, 120, 10, 1, 16, 16, "C:\\", 0, null));
        Assert.Contains("một lượt", text); Assert.Contains("16 MiB", text); Assert.DoesNotContain("tải mục tiêu", text);
        var reference = DiagnosticReferences.Wpa("Type,Max Inclusive Duration (ms)\nDPC,0.2135\nInterrupt,0.1003\n");
        Assert.AreEqual(100.3, reference.HighestIsrUs, .000001);
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticReferences.Wpa("Type,Inclusive Duration (ms)\nDPC,1\nInterrupt,2"));
    }
    [TestMethod]
    public void ReportRoundtripPreservesScopesWithoutGrantingMeasurementOrRepair()
    {
        var report = Report(); var reopened = DiagnosticsReports.Decode(DiagnosticsReports.Encode(report));
        Assert.AreEqual(report.Latency!.HighestDpcUs, reopened.Latency!.HighestDpcUs); Assert.AreEqual(report.Logs!.WindowStartUtc, reopened.Logs!.WindowStartUtc);
        Assert.AreEqual("Attention", reopened.Checks[0].State); Assert.AreEqual("Cần xem", reopened.Checks[0].StateLabel);
        var bad = DiagnosticsReports.Encode(report); bad[bad.Length / 2] ^= 1;
        Assert.Throws<Exception>(() => DiagnosticsReports.Decode(bad));
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticsReports.Decode(new byte[DiagnosticsReports.MaximumBytes + 1]));
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticsReports.Encode(report with { Metrics = [new("bad", "%", double.NaN, report.CreatedUtc, "fixture")] }));
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticsReports.Encode(report with { Logs = report.Logs with { WindowEndUtc = report.CreatedUtc.AddDays(1) } }));
    }
    [TestMethod]
    public void ComparisonsDiscloseDifferentWindowsQualityAndInclusivePeakDefinition()
    {
        var before = Report(); var after = Report() with { Latency = before.Latency! with { StopReason = "Cancelled" } };
        Assert.Contains("không xếp hạng", DiagnosticsReports.Compare(before, after));
        var reference = DiagnosticReferences.Wpa("Type,Module,Max of Inclusive Duration (ms)\nDPC,fixture.sys,1.2\nISR,fixture.sys,0.25\n");
        Assert.AreEqual(1200d, reference.HighestDpcUs); Assert.AreEqual(250d, reference.HighestIsrUs);
        Assert.AreEqual("Partial", DiagnosticReferences.Compare(reference, before.Latency!).State);
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticReferences.Wpa("Type,Exclusive Duration (ms)\nDPC,1\nISR,2"));
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticReferences.Wpa("Type,Max of Inclusive Duration (ms)\nDPC,NaN\nISR,1"));
        var mon = DiagnosticReferences.LatencyMon("LatencyMon has been analyzing your system for 0:02:00\nHighest DPC routine execution time (µs): 1200.5\nHighest ISR routine execution time (µs): 250.2\n");
        Assert.AreEqual(120d, mon.DurationSeconds); Assert.AreEqual(1200.5, mon.HighestDpcUs);
    }
    [TestMethod]
    public async Task OpeningImportedReportDoesNotOfferRepairOrPretendFreshLive()
    {
        await using var sources = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(sources, () => (null, null));
        model.OpenReport(Report()); Assert.IsFalse(model.ShowRepairAction); Assert.IsTrue(model.HasReadNotice); Assert.IsTrue(model.HasLatencyResult);
        model.BeginLatencyAttempt(); Assert.IsFalse(model.HasLatencyResult); Assert.IsNull(model.LatencyConclusion);
        using var context = System.Text.Json.JsonDocument.Parse(model.LatencyChatContext().Evidence);
        Assert.AreEqual(System.Text.Json.JsonValueKind.Null, context.RootElement.GetProperty("report").ValueKind);
    }
    [TestMethod]
    public async Task OpeningReportWithoutLatencyClearsPriorConclusionTimelineAndChatContext()
    {
        await using var sources = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(sources, () => (null, null));
        var prior = Report() with { Latency = Latency() with { Schema = 3, Timeline = [new(0, 1, 1, 1200, 250, "fixture.sys", 1, 17, 1, "fixture.exe", 1)] } };
        model.OpenReport(prior); Assert.IsNotNull(model.LatencyConclusion); Assert.IsTrue(model.HasLatencyTimeline);
        model.OpenReport(Report() with { Latency = null });
        Assert.IsFalse(model.HasLatencyResult); Assert.IsFalse(model.HasLatencyTimeline);
        Assert.IsNull(model.LatencyConclusion); Assert.HasCount(0, model.Timeline); Assert.IsNull(model.SelectedInterval);
        using var context = System.Text.Json.JsonDocument.Parse(model.LatencyChatContext().Evidence);
        Assert.AreEqual(System.Text.Json.JsonValueKind.Null, context.RootElement.GetProperty("report").ValueKind);
    }
    [TestMethod]
    public async Task ReportFileDoesNotOverwriteExistingData()
    {
        var path = Path.Combine(Path.GetTempPath(), "Nexalyt-report-fixture-" + Guid.NewGuid().ToString("N") + ".nxdiag");
        try
        {
            await DiagnosticsReports.SaveNewAsync(path, Report(), CancellationToken.None); var original = await File.ReadAllBytesAsync(path);
            await Assert.ThrowsExactlyAsync<IOException>(() => DiagnosticsReports.SaveNewAsync(path, Report(), CancellationToken.None));
            CollectionAssert.AreEqual(original, await File.ReadAllBytesAsync(path)); Assert.IsNotNull(await DiagnosticsReports.OpenAsync(path, CancellationToken.None));
        }
        finally { if (File.Exists(path)) { File.Delete(path); } }
    }
    [TestMethod]
    public async Task FailedAndCancelledInspectionNeverRetainOldInspectionAdvice()
    {
        await using var sources = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(sources, () => (null, null));
        DiagnosticCheck Old() => new("Thiết bị", "Old fixture advice", "Attention", "Old source", "not cause", "inspect", "repeat", DateTimeOffset.UtcNow, "Win32_PnPEntity");
        model.AddDeepCheck(Old());
        await Assert.ThrowsExactlyAsync<IOException>(() => model.InspectDeepCoreAsync(_ => Task.FromException<DiagnosticCheck[]>(new IOException("fixture"))));
        Assert.IsFalse(model.DeepChecks.Any(c => c.Title == "Old fixture advice"));
        Assert.AreEqual("Unavailable", model.DeepChecks.Single(c => c.Group == "Kiểm kê Windows").State);
        model.AddDeepCheck(Old());
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => model.InspectDeepCoreAsync(token => { model.CancelRead(); token.ThrowIfCancellationRequested(); return Task.FromResult(Array.Empty<DiagnosticCheck>()); }));
        Assert.AreEqual("Cancelled", model.DeepChecks.Single(c => c.Group == "Kiểm kê Windows").State);
        Assert.IsFalse(model.DeepChecks.Any(c => c.Title == "Old fixture advice")); Assert.IsTrue(model.CanRead);
        model.SetHardwareBusy(true); Assert.IsFalse(model.CanRead); Assert.IsFalse(model.CanMeasure);
        model.SetHardwareBusy(false); Assert.IsTrue(model.CanRead);
    }
    [TestMethod]
    public void HardwareImportRejectsFalsePassMalformedOrRegressingEvidence()
    {
        var report = Report(); var plan = new HardwareTestPlan(HardwareComponent.Cpu, 10, 10, 1, 16, 16, "C:\\", 0, 1);
        var result = new HardwareTestResult(plan, report.CreatedUtc.AddSeconds(-12), 12, "Completed", "fixture", 4096, 0, "values",
            [new(0, "Before", 40, 10, 1000, 0, 0, 100), new(10, "After", 45, 10, 1000, 4096, 0, 100)], true) { WorkloadSeconds = 10 };
        DiagnosticsReports.Validate(report with { Hardware = [result] });
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticsReports.Validate(report with { Hardware = [result with { CleanupConfirmed = false }] }));
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticsReports.Validate(report with { Hardware = [result with { Errors = 1 }] }));
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticsReports.Validate(report with { Hardware = [result with { StartedUtc = report.CreatedUtc.AddHours(1) }] }));
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticsReports.Validate(report with { Hardware = [result with { Points = [result.Points[1], result.Points[0]] }] }));
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticsReports.Validate(report with { Hardware = [result with { Points = [null!] }] }));
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticReferences.Wpa("Type,Type,Max of Inclusive Duration (ms)\nDPC,DPC,1\nISR,ISR,1"));
        Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticReferences.LatencyMon("LatencyMon has been analyzing your system for 0:99:00"));
    }
    [TestMethod]
    public async Task GeminiProjectionIsBoundedPrioritizesAttentionAndDisclosesOmission()
    {
        await using var sources = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(sources, () => (null, null));
        for (var i = 0; i < 80; i++) { model.AddDeepCheck(new("fixture", "Item" + i, i == 79 ? "Attention" : "Observed", new string('ệ', 4000), "fixture certainty", "next", "verify", DateTimeOffset.UtcNow, "fixture")); }
        var evidence = model.ChatContext(true).Evidence; Assert.IsTrue(Encoding.UTF8.GetByteCount(evidence) <= 24 * 1024);
        using var json = System.Text.Json.JsonDocument.Parse(evidence);
        Assert.AreEqual(80, json.RootElement.GetProperty("deepChecksTotal").GetInt32());
        Assert.IsTrue(json.RootElement.GetProperty("deepChecksOmitted").GetInt32() > 0);
        Assert.AreEqual("Attention", json.RootElement.GetProperty("deepChecks")[0].GetProperty("State").GetString());
    }
    [STATestMethod]
    public void DeepDialogsRemainFiniteAtSmallViewportWithoutStartingAnySource()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        var deep = new DiagnosticsWorkspaceWindow(model, operation => operation());
        using var hardware = new HardwareDiagnosticsWindow(source, model, operation => operation(), ["C:\\"]);
        try
        {
            foreach (System.Windows.Window window in new System.Windows.Window[] { deep, hardware })
            {
                var surface = (System.Windows.FrameworkElement)window.Content;
                var scroll = surface as System.Windows.Controls.ScrollViewer ?? ((System.Windows.Controls.DockPanel)surface).Children.OfType<System.Windows.Controls.ScrollViewer>().Single();
                surface.Measure(new System.Windows.Size(540, 360)); surface.Arrange(new System.Windows.Rect(0, 0, 540, 360)); surface.UpdateLayout();
                Assert.IsTrue(double.IsFinite(scroll.ExtentHeight)); Assert.IsTrue(scroll.ExtentHeight > scroll.ViewportHeight);
                Assert.IsTrue(scroll.ViewportHeight <= 360); Assert.IsTrue(model.CanRead);
                Assert.IsInstanceOfType<System.Windows.Style>(window.FindResource("Nexalyt.Table"));
                surface.Measure(new System.Windows.Size(860, 620)); surface.Arrange(new System.Windows.Rect(0, 0, 860, 620)); surface.UpdateLayout();
                if (surface is System.Windows.Controls.DockPanel dock) { var footer = dock.Children.OfType<System.Windows.Controls.WrapPanel>().Single(); var position = footer.TransformToAncestor(dock).Transform(new System.Windows.Point()); Assert.IsTrue(position.Y + footer.ActualHeight <= dock.ActualHeight + 1, "Emergency stop footer must always stay visible."); }
                Assert.IsTrue(scroll.ExtentHeight <= scroll.ViewportHeight + 1, "Normal viewport must fit the footer; only small windows should need scrolling.");
                var table = ((System.Windows.Controls.Grid)scroll.Content).Children.OfType<System.Windows.Controls.DataGrid>().Single();
                Assert.IsNotNull(table.Style, "Product table theme must be explicit in an owned window.");
            }
            Assert.AreEqual(0, model.DeepChecks.Count); Assert.IsNull(model.Snapshot().Latency);
        }
        finally { deep.Close(); hardware.Close(); ProductExperienceTests.PumpFixtureTask(source.DisposeAsync().AsTask()); }
    }
    [TestMethod]
    public void IntegritySourceFailureNeverBecomesWindowsFaultOrHealthyClaim()
    {
        var at = DateTimeOffset.UtcNow;
        var result = new RefreshResult(Guid.NewGuid(), "Partial", false, false,
            [new(1, "Completed", "fixture healthy within scope", WindowsRepairTask.ScanHealth), new(2, "Failed", "fixture source unavailable", WindowsRepairTask.VerifyFiles)]) { VerificationOnly = true };
        var checks = DiagnosticsViewModel.IntegrityChecks(result, at);
        Assert.AreEqual("Completed", checks[0].State); Assert.AreEqual("Unavailable", checks[1].State);
        Assert.IsFalse(checks.Any(c => c.State == "Attention"));
        Assert.AreEqual(3, DiagnosticsViewModel.ToolFor("SYS-DEEP-Windows integrity"));
    }
    [TestMethod]
    public async Task AppendingCurrentEvidenceToOldImportedReportCanSaveWithoutRelabellingOldReadings()
    {
        await using var sources = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(sources, () => (null, null));
        var old = Report() with { CreatedUtc = DateTimeOffset.UtcNow.AddHours(-2), Logs = null, Latency = null, Checks = [], Metrics = [] };
        model.OpenReport(old); model.AddDeepCheck(new("Crash", "New supplied evidence", "Observed", "metadata only", "supplied", "compare", "repeat", DateTimeOffset.UtcNow, "fixture"));
        var snapshot = model.Snapshot(); Assert.IsTrue(snapshot.CreatedUtc > old.CreatedUtc); Assert.Contains("Bản nhập gốc", snapshot.Scope);
        var reopened = DiagnosticsReports.Decode(DiagnosticsReports.Encode(snapshot)); Assert.AreEqual("New supplied evidence", reopened.Checks.Single().Title);
        Assert.IsFalse(model.ShowRepairAction);
        using var context = System.Text.Json.JsonDocument.Parse(model.ChatContext(true).Evidence);
        Assert.IsTrue(context.RootElement.GetProperty("viewingImportedReport").GetBoolean());
    }
    [TestMethod]
    public void MinidumpReadsDocumentedMetadataAndRejectsOverflowWithoutExecutingCode()
    {
        var dump = new byte[512];
        void U(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(dump.AsSpan(offset), value);
        U(0, 0x504d444d); U(4, 0xa793); U(8, 2); U(12, 32);
        U(32, 6); U(36, 168); U(40, 64); U(44, 4); U(48, 112); U(52, 232);
        U(72, 0xc0000005); BinaryPrimitives.WriteUInt64LittleEndian(dump.AsSpan(88), 0x1020);
        U(232, 1); BinaryPrimitives.WriteUInt64LittleEndian(dump.AsSpan(236), 0x1000); U(244, 0x100); U(256, 344);
        var name = Encoding.Unicode.GetBytes("C:\\private\\fixture.dll"); U(344, (uint)name.Length); name.CopyTo(dump, 348);
        var check = DiagnosticCrash.Minidump(dump, DateTimeOffset.UtcNow); Assert.Contains("fixture.dll", check.Evidence); Assert.DoesNotContain("private", check.Evidence);
        Assert.Contains("C0000005", check.Evidence); U(40, uint.MaxValue); Assert.ThrowsExactly<InvalidDataException>(() => DiagnosticCrash.Minidump(dump, DateTimeOffset.UtcNow));
        var debug = DiagnosticCrash.WinDbg("Microsoft Windows Debugger\nBugcheck Analysis\nBUGCHECK_CODE: 133\nIMAGE_NAME: fixture.sys\nWRONG_SYMBOLS\n", DateTimeOffset.UtcNow);
        Assert.AreEqual("Partial", debug.State); Assert.Contains("fixture.sys", debug.Evidence);
    }
    [TestMethod]
    public void ExtendedLogsAreExplicitAndRoutineBootOrMemoryMetadataDoesNotBecomeFailure()
    {
        Assert.HasCount(4, WindowsDiagnosticEvents.Channels); Assert.HasCount(8, WindowsDiagnosticEvents.AllChannels);
        foreach (var channel in WindowsDiagnosticEvents.AllChannels) { Assert.Contains("<QueryList>", WindowsDiagnosticEvents.BuildQuery(channel)); }
        var at = DateTimeOffset.UtcNow;
        var findings = DiagnosticsAnalysis.System([], new([new(at, "Microsoft-Windows-Diagnostics-Performance/Operational", "Microsoft-Windows-Diagnostics-Performance", 100)], "fixture"), at);
        Assert.IsFalse(findings.Any(f => f.IsSystemIssue));
        Assert.AreEqual("powerlimit", WindowsDiagnosticEvents.Category(new(at, "System", "Microsoft-Windows-Kernel-Processor-Power", 37)));
        Assert.IsNull(WindowsDiagnosticEvents.Category(new(at, "Application", "Microsoft-Windows-Kernel-PnP", 219)));
    }
}

[TestClass]
public sealed class HardwareDiagnosticsTests
{
    private static HardwareTestPlan Plan() => new(HardwareComponent.Cpu, 10, 10, 1, 16, 16, "C:\\", 0, 1);
    private static HardwareTelemetry Telemetry() => new(DateTimeOffset.UtcNow, 50, 45, 1, 8192, 20, 15, 3000, 1000, "supplied");
    [TestMethod]
    public void LargeRamNeedsFullFreshModuleCoverageAndKeepsReserveDuringAllocation()
    {
        var plan = Plan() with { Component = HardwareComponent.Ram, MemoryMiB = 4096, Seconds = 300, LoadPercent = 100 };
        var sample = Telemetry() with { RamC = 52, RamSensors = 2, InstalledDimms = 2, AvailableMiB = 12000 };
        Assert.IsNull(HardwareSafety.Check(plan, sample, DateTimeOffset.UtcNow, false));
        Assert.IsNull(HardwareSafety.Check(plan, sample with { AvailableMiB = 3000 }, DateTimeOffset.UtcNow, true));
        Assert.IsNotNull(HardwareSafety.Check(plan, sample with { AvailableMiB = 1900 }, DateTimeOffset.UtcNow, true));
        Assert.IsNotNull(HardwareSafety.Check(plan, sample with { RamSensors = 1 }, DateTimeOffset.UtcNow, false));
        Assert.IsNotNull(HardwareSafety.Check(plan, sample with { RamC = 70 }, DateTimeOffset.UtcNow, true));
        Assert.IsNotNull(HardwareSafety.Check(plan, sample with { At = DateTimeOffset.UtcNow.AddSeconds(-4) }, DateTimeOffset.UtcNow, true));
        var vram = Plan() with { Component = HardwareComponent.Gpu, VramMiB = 1024 };
        Assert.IsNotNull(HardwareSafety.Check(vram, sample, DateTimeOffset.UtcNow, false));
        Assert.IsNull(HardwareSafety.Check(vram, sample with { GpuMemoryC = 55 }, DateTimeOffset.UtcNow, false));
        Assert.IsNotNull(HardwareSafety.Check(vram, sample with { GpuMemoryC = 85 }, DateTimeOffset.UtcNow, true));
    }
    [TestMethod]
    public void HigherCpuThresholdRequiresReviewedSkuAndStillStopsBelowJunction()
    {
        Assert.AreEqual(100d, HardwareSafety.CpuJunction("13th Gen Intel(R) Core(TM) i5-13500HX"));
        Assert.IsNull(HardwareSafety.CpuJunction("i5-13500HXX"));
        var plan = Plan() with { CpuStopC = 95 };
        var sample = Telemetry() with { CpuJunctionC = 100, CpuC = 94 };
        Assert.IsNull(HardwareSafety.Check(plan, sample, DateTimeOffset.UtcNow, true));
        Assert.IsNotNull(HardwareSafety.Check(plan, sample with { CpuC = 95 }, DateTimeOffset.UtcNow, true));
        Assert.IsNotNull(HardwareSafety.Check(plan, sample with { CpuJunctionC = null }, DateTimeOffset.UtcNow, true));
        Assert.ThrowsExactly<InvalidDataException>(() => (plan with { CpuStopC = 100 }).Validate());
    }
    [TestMethod]
    public void GpuComputeOracleAndAddressPatternsDetectChangedDataWithoutGpuActivation()
    {
        var transform = HardwareGpu.Affine(HardwareGpu.ComputeRounds);
        foreach (var seed in new uint[] { 0, 1, 17, uint.MaxValue })
        {
            var scalar = seed;
            unchecked { for (var i = 0; i < HardwareGpu.ComputeRounds; i++) { scalar = scalar * 1664525u + 1013904223u; } }
            Assert.AreEqual(scalar, unchecked(transform.A * seed + transform.B));
        }
        Assert.AreNotEqual(HardwareGpu.MemoryWord(0, 1), HardwareGpu.MemoryWord(4194304, 1));
        var words = Enumerable.Range(0, 4096).Select(i => HardwareWorkloads.RamWord((uint)i + 4194304, 7)).ToArray();
        Assert.AreEqual(0L, HardwareWorkloads.VerifyRam(words, 4194304, 7, CancellationToken.None)); words[37] ^= 1;
        Assert.AreEqual(1L, HardwareWorkloads.VerifyRam(words, 4194304, 7, CancellationToken.None));
        Assert.ThrowsExactly<OperationCanceledException>(() => HardwareWorkloads.VerifyRam(words, 4194304, 7, new CancellationToken(true)));
    }
    [TestMethod]
    public void GpuOracleVerifiesEveryDependentDispatchRatherThanOnlyLastCopy()
    {
        var single = HardwareGpu.Affine(HardwareGpu.ComputeRounds);
        var whole = HardwareGpu.Affine(HardwareGpu.ComputeRounds * HardwareGpu.ComputeDispatches);
        foreach (var seed in new uint[] { 0, 1, 17, uint.MaxValue })
        {
            var actual = seed;
            unchecked { for (var i = 0; i < HardwareGpu.ComputeDispatches; i++) { actual = single.A * actual + single.B; } }
            Assert.AreEqual(unchecked(whole.A * seed + whole.B), actual);
            Assert.AreNotEqual(unchecked(single.A * seed + single.B), actual);
        }
    }
    [TestMethod]
    public async Task DiskBenchmarkUsesOnlyDirectRouteAndHasNoBufferedFallback()
    {
        var plan = Plan() with { Component = HardwareComponent.Disk, StorageBenchmark = true, DiskMiB = 2048 };
        var evidence = new HardwareStorageResult(1, 1, 1, 1, 1, 1, 1);
        var benchmarkCalls = 0;
        var ordinaryCalls = 0;
        HardwareStorageResult Benchmark(HardwareTestPlan _, Action<long, long> progress, CancellationToken token)
        {
            benchmarkCalls++;
            progress(1, 0);
            return evidence;
        }
        Task Ordinary(HardwareTestPlan _, Action<long, long> progress, CancellationToken token)
        {
            ordinaryCalls++;
            return Task.CompletedTask;
        }
        long verified = 0;
        void Progress(long bytes, long _) => verified += bytes;
        Assert.AreSame(evidence, await HardwareWorkloads.RunDiskAsync(plan, Progress, Benchmark, Ordinary, CancellationToken.None));
        Assert.AreEqual(1, benchmarkCalls);
        Assert.AreEqual(0, ordinaryCalls);
        Assert.AreEqual(1L, verified);
        await Assert.ThrowsExactlyAsync<IOException>(() => HardwareWorkloads.RunDiskAsync(plan, Progress,
            (_, _, _) => throw new IOException("Thermal guard"), Ordinary, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<IOException>(() => HardwareWorkloads.RunDiskAsync(
            plan with { StorageBenchmark = false }, Progress, Benchmark, Ordinary, CancellationToken.None));
        Assert.AreEqual(0, ordinaryCalls);
        Assert.IsNull(await HardwareWorkloads.RunDiskAsync(
            plan with { StorageBenchmark = false, DiskMiB = 64 }, Progress, Benchmark, Ordinary, CancellationToken.None));
        Assert.AreEqual(1, ordinaryCalls);
    }

    [TestMethod]
    public void StorageBenchmarkCountsIoOnlyAndVerifiesOffsetSpecificBytesWithoutFiles()
    {
        var bytes = new byte[4096]; HardwareStorage.Fill(bytes, 8192);
        Assert.AreEqual(0L, HardwareStorage.Verify(bytes, 8192)); Assert.IsTrue(HardwareStorage.Verify(bytes, 0) > 0);
        bytes[37] ^= 1; Assert.AreEqual(1L, HardwareStorage.Verify(bytes, 8192));
        Assert.AreEqual(19d, HardwareStorage.Percentile95(Enumerable.Range(1, 20).Select(i => (double)i).ToArray()));
        new HardwareStorageResult(1048576, 1, 1048576, 2, 1024, 3, .1).Validate();
        Assert.ThrowsExactly<InvalidDataException>(() => new HardwareStorageResult(1, double.NaN, 1, 1, 1, 1, 1).Validate());
    }
    [TestMethod]
    public void GuardRejectsMissingStaleHotMismatchedAndOvercommittedInputs()
    {
        var p = Plan(); var s = Telemetry(); Assert.IsNull(HardwareSafety.Check(p, s, DateTimeOffset.UtcNow, false));
        Assert.IsNotNull(HardwareSafety.Check(p with { Component = HardwareComponent.Disk, DiskMiB = 1024 }, s, DateTimeOffset.UtcNow, false));
        Assert.IsNotNull(HardwareSafety.Check(p, s with { CpuC = null }, DateTimeOffset.UtcNow, false));
        Assert.IsNotNull(HardwareSafety.Check(p, s with { At = DateTimeOffset.UtcNow.AddSeconds(-4) }, DateTimeOffset.UtcNow, true));
        Assert.IsNotNull(HardwareSafety.Check(p, s with { CpuC = 88 }, DateTimeOffset.UtcNow, true));
        Assert.IsNotNull(HardwareSafety.Check(p with { Component = HardwareComponent.Gpu }, s with { GpuLuid = 2 }, DateTimeOffset.UtcNow, false));
        Assert.IsNotNull(HardwareSafety.Check(p with { Component = HardwareComponent.Ram, MemoryMiB = 2048 }, s with { AvailableMiB = 4096 }, DateTimeOffset.UtcNow, false));
        Assert.ThrowsExactly<InvalidDataException>(() => (p with { Seconds = int.MaxValue }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (p with { Volume = "C:\\Windows\\" }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (p with { LoadPercent = 101 }).Validate());
    }
    [TestMethod]
    public void ComponentProjectionNeverLabelsCpuPowerOrThermalAsDiskOrRamData()
    {
        var sample = Telemetry() with { CpuPercent = 80, GpuPercent = 12 };
        var disk = HardwareTestSession.Point(HardwareComponent.Disk, sample, 1, "Load", 10, 0, 100);
        Assert.IsNull(disk.TemperatureC); Assert.IsNull(disk.PowerW); Assert.IsNull(disk.ClockMhz); Assert.IsNull(disk.UtilizationPercent);
        var ram = HardwareTestSession.Point(HardwareComponent.Ram, sample, 1, "Load", 10, 0, 100);
        Assert.AreEqual(sample.CpuC, ram.TemperatureC); Assert.IsNull(ram.PowerW); Assert.IsNull(ram.UtilizationPercent);
        var gpu = HardwareTestSession.Point(HardwareComponent.Gpu, sample, 1, "Load", 10, 0, 100);
        Assert.AreEqual(sample.GpuC, gpu.TemperatureC); Assert.AreEqual(sample.GpuW, gpu.PowerW); Assert.AreEqual(12d, gpu.UtilizationPercent);
    }
    [TestMethod]
    public void DeterministicPatternDetectsCorruptionAndCancellationWithoutStress()
    {
        Assert.AreEqual(9000, HardwareWorkloads.DutyRestMilliseconds(1000, 10));
        Assert.AreEqual(0, HardwareWorkloads.DutyRestMilliseconds(1000, 100));
        Assert.AreEqual(0x0A935CB6u, HardwareWorkloads.Pattern(0, 1));
        Assert.AreEqual(4096d * 4097 * 8193 / 6, HardwareWorkloads.FloatingCheckpoint());
        var words = Enumerable.Range(0, 4096).Select(i => HardwareWorkloads.Pattern((uint)i, 123)).ToArray();
        Assert.AreEqual(0L, HardwareWorkloads.VerifyMemory(words, 123, CancellationToken.None)); words[17] ^= 1;
        Assert.AreEqual(1L, HardwareWorkloads.VerifyMemory(words, 123, CancellationToken.None));
        Assert.ThrowsExactly<OperationCanceledException>(() => HardwareWorkloads.VerifyMemory(words, 123, new CancellationToken(true)));
        Assert.AreEqual(24, System.Runtime.InteropServices.Marshal.SizeOf<HardwareGpu.BufferDescription>());
        Assert.AreEqual(20, System.Runtime.InteropServices.Marshal.SizeOf<HardwareGpu.UavDescription>());
        Assert.AreEqual(16, System.Runtime.InteropServices.Marshal.SizeOf<HardwareGpu.Mapped>());
    }
}

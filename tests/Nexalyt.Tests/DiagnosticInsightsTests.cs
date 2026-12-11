using System.Xml.Linq;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.LatencyHost;
namespace Nexalyt.Tests;
[TestClass]
public sealed class DiagnosticInsightsTests
{
    private static readonly int[] ExpectedSeconds = [3, 8];
    private static readonly Guid Nonce = Guid.Parse("fed479f9-bd10-4644-b420-5809f7eb8ded");
    private static LatencyReport Report(DateTimeOffset at) => new(2, Nonce, at, 30, "DurationElapsed", 12, 0, 0, true, false, 0, 0, 0, 2, 1, 2, 1500, 250,
        [new("fixture.sys", 2, 1, 2000, 1500)], [new(12, 1, "app.exe", 2)], [new(0, 2, 1, 2000, 1500)])
        { Timeline = [new(3, 2, 1, 1500, 250, "fixture.sys", 2, 12, 1, "app.exe", 2)], CpuActivity = [new(2, 4, 12, at.AddMinutes(-1).UtcTicks, "app", 15)] };
    [TestMethod]
    public void TimelineKeepsCountsAtTheirActualSecondAndDoesNotInventMissingBins()
    {
        var accumulator = new LatencyAccumulator(); accumulator.AcceptEvent(); accumulator.EventTime(.1); accumulator.ImageLoad(4, 100, 20, "driver.sys");
        accumulator.AcceptEvent(); accumulator.EventTime(3.2); accumulator.Interrupt(true, 0, 101, 1.5);
        accumulator.AcceptEvent(); accumulator.EventTime(8.9); accumulator.Interrupt(false, 0, 102, .2);
        var report = accumulator.Build(Nonce, DateTimeOffset.UtcNow, 30, "DurationElapsed", 0, true); LatencyProtocol.Validate(report, Nonce);
        CollectionAssert.AreEqual(ExpectedSeconds, report.Timeline.Select(row => row.Second).ToArray());
        Assert.AreEqual(1500d, report.Timeline[0].HighestDpcUs); Assert.AreEqual(200d, report.Timeline[1].HighestIsrUs);
    }
    [TestMethod]
    public void InvalidEventClockIsDisclosedInsteadOfClamped()
    {
        var accumulator = new LatencyAccumulator(); accumulator.AcceptEvent(); accumulator.EventTime(-1); accumulator.Interrupt(true, 0, 1, 1);
        var report = accumulator.Build(Nonce, DateTimeOffset.UtcNow, 30, "DurationElapsed", 0, true);
        Assert.HasCount(0, report.Timeline); Assert.IsTrue(report.TimelineTruncated); Assert.IsFalse(report.Complete);
    }
    [TestMethod]
    public void NearbyLogsNeedSourceCoverageAndNeverBecomeAConfirmedCause()
    {
        var at = DateTimeOffset.UtcNow.AddMinutes(-1); var report = Report(at);
        var crash = new WindowsDiagnosticEvent(at.AddSeconds(3.5), "Application", "Application Error", 1000) { Application = "app.exe" };
        var logs = new DiagnosticEventBatch([crash, crash, crash with { At = at.AddSeconds(15) }], "fixture") { WindowStartUtc = at.AddDays(-1), WindowEndUtc = at.AddMinutes(1) };
        var row = DiagnosticInsights.Timeline(report, logs).Single(); Assert.HasCount(1, row.Events); Assert.AreEqual(1, row.MatchedEvents);
        Assert.AreEqual(15d, row.CpuPercent); StringAssert.Contains(row.Relationship, "chưa chứng minh"); StringAssert.Contains(row.Coverage, "bao phủ khoảng");
        Assert.IsNull(row.SystemCpuPercent); Assert.IsNull(row.RamPercent);
    }
    [TestMethod]
    public void ClockDiscontinuityDisablesUtcCorrelationAndPartialLogsStayPartial()
    {
        var at = DateTimeOffset.UtcNow.AddMinutes(-1); var logs = new DiagnosticEventBatch([new(at.AddSeconds(3), "System", "Display", 4101)], "fixture") { WindowStartUtc = at.AddDays(-1), WindowEndUtc = at, Truncated = true };
        var row = DiagnosticInsights.Timeline(Report(at), logs).Single(); Assert.HasCount(0, row.Events); StringAssert.Contains(row.Coverage, "không bao phủ");
        row = DiagnosticInsights.Timeline(Report(at) with { ClockDiscontinuous = true }, logs with { WindowEndUtc = at.AddMinutes(1), Truncated = false }).Single();
        Assert.HasCount(0, row.Events); StringAssert.Contains(row.Coverage, "Đồng hồ không liên tục");
    }
    [TestMethod]
    public void UnknownGlobalMaximumIsNotAssignedToTheHighestMappedDriver()
    {
        var report = Report(DateTimeOffset.UtcNow.AddMinutes(-1)) with { HighestDpcUs = 9000, UnmappedRoutines = 1, DpcCount = 3, EventsRead = 13, TimelineTruncated = true };
        var conclusion = DiagnosticInsights.Latency(report, null); StringAssert.Contains(conclusion.Title, "phần đã ánh xạ");
        StringAssert.Contains(conclusion.Evidence, "chưa ánh xạ"); StringAssert.Contains(conclusion.Limits, "không phải độ trễ chuột");
    }
    [TestMethod]
    public void LegacyAggregateReportsNeverInventTimeCorrelation()
    {
        var report = Report(DateTimeOffset.UtcNow.AddMinutes(-1)) with { Schema = 1, Timeline = [], CpuActivity = [] };
        Assert.HasCount(0, DiagnosticInsights.Timeline(report, null));
        StringAssert.Contains(DiagnosticInsights.Latency(report, null).Meaning, "Chưa có nhật ký");
    }
    [TestMethod]
    public void ProtocolRejectsOutOfOrderOvercountedAndInvalidCpuWindows()
    {
        var report = Report(DateTimeOffset.UtcNow.AddMinutes(-1));
        foreach (var invalid in new[] { report with { Timeline = [report.Timeline[0], report.Timeline[0]] },
            report with { Timeline = [report.Timeline[0] with { DpcCount = 10 }] }, report with { Timeline = [report.Timeline[0] with { Second = 35 }] },
            report with { CpuActivity = [report.CpuActivity[0] with { CpuPercent = 101 }] }, report with { CpuActivity = [report.CpuActivity[0] with { FromSeconds = 5 }] },
            report with { Schema = 1 } })
        { Assert.ThrowsExactly<System.IO.InvalidDataException>(() => LatencyProtocol.Validate(invalid, Nonce)); }
    }
    [TestMethod]
    public async Task PendingCpuReadHasSingleAdmissionAndRetainsPendingTaskUntilDrain()
    {
        var result = new TaskCompletionSource<(LatencyCpuObservation[], bool)>(TaskCreationOptions.RunContinuationsAsynchronously); var calls = 0;
        var reader = new LatencyCpuRead(() => { calls++; return result.Task; });
        Assert.IsTrue(reader.Start()); Assert.IsFalse(reader.Start()); Assert.IsFalse(reader.TryTake(out _)); Assert.AreEqual(1, calls);
        var drain = reader.DrainAsync(); Assert.IsFalse(drain.IsCompleted); Assert.IsTrue(reader.Pending);
        result.SetResult(([], true)); await drain; Assert.IsFalse(reader.Pending);
    }
    [TestMethod]
    public void CpuSamplerUsesCreationIdentityAndMachineCapacityAndPreservesObservedWindow()
    {
        var sampler = new LatencyCpuSampler(4); var created = DateTimeOffset.UtcNow.AddMinutes(-1).UtcTicks;
        sampler.Observe([new(12, created, "app", 100, 1)], false); sampler.Observe([new(12, created, "app", 20000100, 3)], false);
        var row = sampler.Snapshot().Single(); Assert.AreEqual(25d, row.CpuPercent); Assert.AreEqual(1d, row.FromSeconds); Assert.AreEqual(3d, row.ToSeconds);
        sampler.Observe([new(12, created + 1, "other", 999999999, 5)], false); Assert.HasCount(1, sampler.Snapshot());
    }
    [TestMethod]
    public void CpuSamplerRejectsResetGapDuplicatePidAndOverCapacityWithoutFabricatingCpu()
    {
        var sampler = new LatencyCpuSampler(4); var created = DateTimeOffset.UtcNow.UtcTicks;
        sampler.Observe([new(12, created, "app", 100, 0)], false);
        sampler.Observe([new(12, created, "app", 50, 2), new(12, created, "duplicate", 100, 2)], false);
        sampler.Observe([new(12, created, "app", 100, 10)], false);
        Assert.IsTrue(sampler.Partial); Assert.HasCount(0, sampler.Snapshot());
        var invalid = new LatencyCpuSampler(0); invalid.Observe([], false); Assert.IsTrue(invalid.Partial);
    }
    [TestMethod]
    public void CpuRankingTruncationIsExplicitAndDoesNotClaimFullProcessCoverage()
    {
        var sampler = new LatencyCpuSampler(20); var created = DateTimeOffset.UtcNow.AddMinutes(-1).UtcTicks;
        sampler.Observe(Enumerable.Range(1, 12).Select(pid => new LatencyCpuObservation(pid, created, "app" + pid, 0, 0)).ToArray(), false);
        sampler.Observe(Enumerable.Range(1, 12).Select(pid => new LatencyCpuObservation(pid, created, "app" + pid, pid * 1000000, 2)).ToArray(), false);
        Assert.HasCount(8, sampler.Snapshot()); Assert.IsTrue(sampler.Partial); Assert.AreEqual(12, sampler.Snapshot()[0].ProcessId);
    }
    [TestMethod]
    public void FourLogScopesHaveFixedChannelsBoundsAndProviderFilters()
    {
        foreach (var channel in WindowsDiagnosticEvents.Channels)
        {
        foreach (var days in new[] { 1, 7, 30 })
        {
            var query = XDocument.Parse(WindowsDiagnosticEvents.BuildQuery(channel, days));
            foreach (var select in query.Descendants("Select"))
            { Assert.AreEqual(channel, (string?)select.Attribute("Path")); StringAssert.Contains(select.Value, "Provider[@Name="); StringAssert.Contains(select.Value, (days * 86400000L).ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        }
        }
        Assert.ThrowsExactly<ArgumentException>(() => WindowsDiagnosticEvents.BuildQuery("Security"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiagnosticLogScope(365).Validate());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiagnosticLogScope(7, 501).Validate());
    }
    [TestMethod]
    public void NewLogCategoriesRequireProviderAndChannelAndHaveInAppRoutes()
    {
        var at = DateTimeOffset.UtcNow;
        var cases = new[] { (new WindowsDiagnosticEvent(at, "System", "Service Control Manager", 7000), "service", 4),
            (new WindowsDiagnosticEvent(at, "System", "Microsoft-Windows-DNS-Client", 1014), "network", 3),
            (new WindowsDiagnosticEvent(at, "System", "Microsoft-Windows-WindowsUpdateClient", 20), "update", 3),
            (new WindowsDiagnosticEvent(at, "Microsoft-Windows-TaskScheduler/Operational", "Microsoft-Windows-TaskScheduler", 101), "task", 4) };
        foreach (var (item, category, route) in cases)
        {
            Assert.AreEqual(category, WindowsDiagnosticEvents.Category(item)); Assert.IsNull(WindowsDiagnosticEvents.Category(item with { Provider = "unrelated" }));
            var findings = DiagnosticsAnalysis.System([], new([item], "fixture"), at);
            Assert.AreEqual(route, DiagnosticsViewModel.ToolFor(findings[0].Rule)); StringAssert.Contains(findings[0].FirstStep, "Nexalyt");
        }
    }
    [TestMethod]
    public void TemporalResourceHintsRejectSyntheticStaleAndWrongUnitReadings()
    {
        var at = DateTimeOffset.UtcNow.AddMinutes(-1); var report = Report(at);
        MetricObservation Observation(DateTimeOffset time, Nexalyt.Domain.MeasurementQuality quality, string unit = "%") => new(
            Guid.NewGuid(), "fixture", "1", new("cpu.utilization", unit, "fixture", "system"), 0, 1, 2, 1000, null, 0,
            new("cpu.utilization", 95, unit, time, "fixture", quality));
        var good = Observation(at.AddSeconds(3.5), Nexalyt.Domain.MeasurementQuality.Measured);
        var row = DiagnosticInsights.Timeline(report, null, [good, Observation(at.AddSeconds(3.2), Nexalyt.Domain.MeasurementQuality.Synthetic)]).Single();
        Assert.AreEqual(95d, row.SystemCpuPercent);
        row = DiagnosticInsights.Timeline(report, null, [Observation(at.AddSeconds(1), Nexalyt.Domain.MeasurementQuality.Measured), Observation(at.AddSeconds(3.5), Nexalyt.Domain.MeasurementQuality.Measured, "ms")]).Single();
        Assert.IsNull(row.SystemCpuPercent);
    }
    [TestMethod]
    public void SameLeafTaskNamesHaveSeparateOpaqueIdentityWithoutRawPaths()
    {
        var at = DateTimeOffset.UtcNow;
        var item = new WindowsDiagnosticEvent(at, "Microsoft-Windows-TaskScheduler/Operational", "Microsoft-Windows-TaskScheduler", 101);
        var a = WindowsDiagnosticEvents.WithSubject(item, @"\FolderA\Update"); var b = WindowsDiagnosticEvents.WithSubject(item, @"\FolderB\Update");
        Assert.AreEqual(a.Subject, b.Subject); Assert.AreNotEqual(a.SubjectKey, b.SubjectKey); Assert.IsFalse(a.Details.Contains("FolderA", StringComparison.Ordinal));
        Assert.HasCount(2, DiagnosticsAnalysis.System([], new([a, b], "fixture"), at));
    }
    [TestMethod]
    public void CpuOverlapPreservesTheMeasuredAverageWindowInsteadOfInventingInstantCpu()
    {
        var at = DateTimeOffset.UtcNow.AddMinutes(-1); var report = Report(at) with { CpuActivity = [new(2.6, 4.7, 12, at.AddMinutes(-1).UtcTicks, "app", 15)] };
        var row = DiagnosticInsights.Timeline(report, null).Single(); Assert.AreEqual(at.AddSeconds(2.6), row.CpuFromUtc); Assert.AreEqual(at.AddSeconds(4.7), row.CpuToUtc);
        StringAssert.Contains(row.Coverage, "không phải CPU tức thời");
    }
    [TestMethod]
    public void DifferentServiceSubjectsDoNotCollapseIntoOneIncidentGroup()
    {
        var at = DateTimeOffset.UtcNow;
        var first = new WindowsDiagnosticEvent(at, "System", "Service Control Manager", 7000) { Subject = "OwnedServiceA" };
        var result = DiagnosticsAnalysis.System([], new([first, first with { Subject = "OwnedServiceB" }], "fixture"), at);
        Assert.HasCount(2, result); Assert.AreNotEqual(result[0].Rule, result[1].Rule); StringAssert.Contains(result[0].Title, "OwnedService");
    }
    [TestMethod]
    public async Task VmPublishesDerivedInsightsOnlyAfterExplicitDataAdmissionAndKeepsUiLayoutUnchanged()
    {
        await using var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null)); Assert.IsNull(model.Conclusion); Assert.IsNull(model.LatencyConclusion);
        var at = DateTimeOffset.UtcNow.AddMinutes(-1); model.AcceptLatencyReport(Report(at)); Assert.IsNotNull(model.LatencyConclusion); Assert.HasCount(1, model.Timeline);
        await model.ReadEventsCoreAsync(_ => Task.FromResult(new DiagnosticEventBatch([new(at.AddSeconds(3), "System", "Display", 4101)], "fixture") { WindowStartUtc = at.AddDays(-1), WindowEndUtc = at.AddMinutes(1) }));
        Assert.IsNotNull(model.Conclusion); Assert.HasCount(1, model.Timeline[0].Events);
        model.Dispose(); model.AcceptLatencyReport(Report(at)); Assert.HasCount(1, model.Timeline);
    }

    [TestMethod]
    public void LocalLatencyAdvicePointsToEvidenceAndNeverTurnsPeakIntoConfirmedCause()
    {
        var report = Report(DateTimeOffset.UtcNow.AddMinutes(-1)) with
            { Modules = [new("dxgkrnl.sys", 2, 1, 2000, 1500)] };
        var result = DiagnosticInsights.Latency(report, null);
        Assert.Contains("Đồ họa", result.Focus); Assert.AreEqual(0, result.Tool);
        Assert.Contains("trước khi quy", result.NextStep); Assert.Contains("Lặp lại cùng", result.Verify);
        var partial = DiagnosticInsights.Latency(report with { StopReason = "Cancelled" }, null);
        Assert.AreEqual("Kết quả một phần", partial.Focus);
        Assert.Contains("không thay cấu hình", partial.NextStep);
        Assert.AreEqual(2, DiagnosticInsights.DriverAdvice("rspLLL64.sys").Tool);
        Assert.Contains("công cụ đo", DiagnosticInsights.DriverAdvice("rspLLL64.sys").Focus);
    }

    [TestMethod]
    public async Task LatencyChatContextIsBoundedQualifiedAndOmitsProcessIdentities()
    {
        await using var source = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        using var model = new DiagnosticsViewModel(source, () => (null, null));
        var report = Report(DateTimeOffset.UtcNow.AddMinutes(-1)) with { Schema = 3,
            IsrClasses = [new(50, 2, 1, 1, 250, 250)], IsrClassesComplete = true };
        model.AcceptLatencyReport(report);
        var context = model.LatencyChatContext(); Assert.IsTrue(context.Latency); Assert.IsTrue(context.System);
        using var json = System.Text.Json.JsonDocument.Parse(context.Evidence);
        Assert.AreEqual("Độ trễ hệ thống", json.RootElement.GetProperty("scope").GetString());
        Assert.IsTrue(json.RootElement.GetProperty("report").GetProperty("IsrClassesComplete").GetBoolean());
        Assert.DoesNotContain("ProcessId", context.Evidence); Assert.DoesNotContain("CreatedUtcTicks", context.Evidence);
        Assert.DoesNotContain("Nonce", context.Evidence); Assert.IsTrue(context.Evidence.Length < 12000);
        model.SetLatencyBusy(true);
        Assert.IsFalse(model.HasLatencyResult);
        using var busyJson = System.Text.Json.JsonDocument.Parse(model.LatencyChatContext().Evidence);
        Assert.Contains("lần trước", busyJson.RootElement.GetProperty("status").GetString()!);
        model.SetLatencyBusy(false); Assert.IsTrue(model.HasLatencyResult);
    }
}

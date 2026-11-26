using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;

namespace Nexalyt.Tests;

[TestClass]
public sealed class DiagnosticsTests
{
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
    public void DiagnosticsPageConstructsWithoutRequiringAnAttachedWindowTheme()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var model = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
                using var view = new DiagnosticsView(model, () => (null, null));
                view.Measure(new System.Windows.Size(1200, 760));
                model.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception failure) { error = failure; }
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(5)), "WPF construction did not finish in the expected interval.");
        Assert.IsNull(error, error?.ToString());
    }

    private static MetricCard Card(DateTimeOffset at, MeasurementQuality quality) => MetricCard.FromObservation(new(
        Guid.NewGuid(), "cpu", "1", new("cpu.utilization", "%", "existing source", "system"), 1, 1, 2, 1000, 1, 0,
        new("cpu.utilization", 99, "%", at, "existing source", quality)));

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

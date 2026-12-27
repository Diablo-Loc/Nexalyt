using System.IO;
using System.Text;
using System.IO.Compression;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry;
namespace Nexalyt.Tests;
[TestClass]
[DoNotParallelize]
public sealed class ProductReliabilityTests
{
    [TestMethod]
    public void PreferencesRoundTripRejectsInvalidOrCorruptStateWithoutOverwritingGoodSettings()
    {
        var root = Directory.CreateTempSubdirectory("Nexalyt-owned-preferences-");
        try
        {
            var expected = new ProductPreferences { Language = "en", Performance = "economy", RecordingMinutes = 3, BenchmarkGpuTiming = false };
            AppPreferences.Write(root.FullName, expected);
            Assert.AreEqual(expected, AppPreferences.Read(root.FullName)); Assert.AreEqual(3, expected.UiSeconds);
            Assert.ThrowsExactly<ArgumentException>(() => AppPreferences.Write(root.FullName, expected with { Language = "xx" }));
            Assert.AreEqual(expected, AppPreferences.Read(root.FullName));
            File.WriteAllText(Path.Combine(root.FullName, "product-v1.json"), "{broken");
            Assert.AreEqual(new ProductPreferences(), AppPreferences.Read(root.FullName));
        }
        finally { root.Delete(true); }
    }
    [TestMethod]
    public void EconomyThrottlesPresentationButRetainsEverySourceFrame()
    {
        var buffer = new InMemoryHistoryBuffer(); var trend = new LivePerformanceTrend { PresentationInterval = TimeSpan.FromHours(1) };
        var first = RecordingArchiveTests.Frame(1, 10); var second = RecordingArchiveTests.Frame(2, 25);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(first));
        buffer.TryGetSnapshot(first.Observations[0].SessionId, first.CaptureCompleted, first.Observations[0].TimestampFrequency, out var a);
        trend.SetSnapshot(a); var revision = trend.PlotRevision;
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(second));
        buffer.TryGetSnapshot(second.Observations[0].SessionId, second.CaptureCompleted, second.Observations[0].TimestampFrequency, out var b);
        trend.SetSnapshot(b);
        Assert.AreEqual(revision, trend.PlotRevision);
        Assert.AreEqual(2, b!.Frames.Count); Assert.AreEqual(second.CaptureCompleted, trend.EndTicks);
        trend.SetPresentationActive(false); trend.SetPresentationActive(true);
        Assert.IsTrue(trend.PlotRevision > revision);
    }
    [TestMethod]
    public void SystemRecordingExportsReopensAndRejectsOverwriteAndCorruption()
    {
        var root = Directory.CreateTempSubdirectory("Nexalyt-owned-transfer-");
        try
        {
            var frames = new[] { RecordingArchiveTests.Frame(1, 0), RecordingArchiveTests.Frame(2, 25) };
            var bytes = RecordingTransferCodec.Encode(frames, CollectorProfile.CpuRamName);
            var path = Path.Combine(root.FullName, "owned.nxlrec");
            SystemRecordingTransfer.WriteNew(path, bytes);
            var read = SystemRecordingTransfer.Read(path);
            Assert.HasCount(2, read.Frames); Assert.AreEqual(frames[0].CaptureStarted, read.Frames[0].CaptureStarted);
            Assert.AreEqual(0, read.Frames[0].Observations[0].Measurement.Value);
            Assert.ThrowsExactly<IOException>(() => SystemRecordingTransfer.WriteNew(path, bytes));
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path));
            bytes[^1] ^= 1; File.WriteAllBytes(Path.Combine(root.FullName, "corrupt.nxlrec"), bytes);
            Assert.ThrowsExactly<InvalidDataException>(() => SystemRecordingTransfer.Read(Path.Combine(root.FullName, "corrupt.nxlrec")));
        }
        finally { root.Delete(true); }
    }
    [TestMethod]
    public void ManualReportRedactsSecretsAndSourcePathsAndFreezesReviewedAttachments()
    {
        var root = Directory.CreateTempSubdirectory("Nexalyt-owned-report-");
        try
        {
            var key = "AIza" + new string('x', 35);
            var text = "api_key=" + key + "\nAuthorization: Bearer unique-secret-value\n" + "{\"token\":\"token-canary\"}\n" + @"C:\Users\PRIVATE-CANARY\Desktop\personal.log";
            var clean = SupportReport.Redact(text);
            Assert.IsFalse(clean.Contains(key, StringComparison.Ordinal));
            Assert.IsFalse(clean.Contains("unique-secret-value", StringComparison.Ordinal));
            Assert.IsFalse(clean.Contains("token-canary", StringComparison.Ordinal));
            Assert.IsFalse(clean.Contains("PRIVATE-CANARY", StringComparison.Ordinal));
            var source = Path.Combine(root.FullName, "private-source-name.log"); File.WriteAllText(source, text);
            var attached = SupportReport.Attach(source, 1);
            var package = SupportReport.Preview("problem", text, false, [attached]);
            Assert.IsFalse(package.Preview.Contains("private-source-name", StringComparison.Ordinal));
            Assert.IsFalse(package.Preview.Contains(root.FullName, StringComparison.Ordinal));
            attached.Bytes[0] ^= 1;
            var target = Path.Combine(root.FullName, "report.zip"); SupportReport.ExportNew(target, package);
            using var zip = ZipFile.OpenRead(target);
            Assert.HasCount(2, zip.Entries);
            using var entry = zip.GetEntry("attachment-01.log")!.Open(); using var reader = new StreamReader(entry);
            Assert.AreEqual(clean, reader.ReadToEnd());
            Assert.ThrowsExactly<IOException>(() => SupportReport.ExportNew(target, package));
            Assert.ThrowsExactly<ArgumentException>(() => SupportReport.Preview("problem", "owned", false,
                [new("bad", "../escape.log", Encoding.UTF8.GetBytes("owned"))]));
        }
        finally { root.Delete(true); }
    }
    [TestMethod]
    public void SessionMarkerDistinguishesConcurrentInstanceCleanExitAndInterruptedExit()
    {
        var root = Directory.CreateTempSubdirectory("Nexalyt-owned-session-");
        try
        {
            using (var first = SupportSession.Start(root.FullName))
            {
                Assert.IsTrue(first.Available); Assert.IsFalse(first.PreviousInterrupted);
                using var parallel = SupportSession.Start(root.FullName);
                Assert.IsFalse(parallel.Available); Assert.IsFalse(parallel.PreviousInterrupted);
            }
            using (var reopened = SupportSession.Start(root.FullName))
            { Assert.IsTrue(reopened.PreviousInterrupted); reopened.Record("closed"); }
            using (var clean = SupportSession.Start(root.FullName))
            { Assert.IsFalse(clean.PreviousInterrupted); clean.Record("unhandled"); clean.Record("closed"); }
            using var fault = SupportSession.Start(root.FullName); Assert.IsTrue(fault.PreviousInterrupted); fault.Record("closed");
        }
        finally { root.Delete(true); }
    }
    [STATestMethod]
    [DataRow("Đọc", "Read")]
    [DataRow("Ghi", "Write")]
    public void InlineReadingsRemainLiveAcrossLocalizationAndLanguageChanges(string vietnamese, string english)
    {
        var value = new System.Windows.Controls.TextBox { Text = "N/A / N/A / N/A" };
        var reading = new System.Windows.Documents.Run();
        System.Windows.Data.BindingOperations.SetBinding(reading, System.Windows.Documents.Run.TextProperty,
            new System.Windows.Data.Binding("Text") { Source = value, Mode = System.Windows.Data.BindingMode.OneWay });
        var block = new System.Windows.Controls.TextBlock();
        block.Inlines.Add(new System.Windows.Documents.Run(vietnamese)); block.Inlines.Add(new System.Windows.Documents.Run(" ")); block.Inlines.Add(reading);
        var window = new System.Windows.Window { Content = block, Width = 350, Height = 150 };
        try
        {
            window.Show(); window.UpdateLayout();
            UiText.SetLanguage("en"); UiText.Localize(block);
            value.Text = "0 / 2.417 / 4";
            block.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Assert.AreEqual(english + " 0 / 2.417 / 4", block.Text);
            Assert.IsNotNull(System.Windows.Data.BindingOperations.GetBinding(reading, System.Windows.Documents.Run.TextProperty));
            UiText.SetLanguage("vi"); UiText.Localize(block);
            value.Text = "0 / 3 / 5";
            block.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Assert.AreEqual(vietnamese + " 0 / 3 / 5", block.Text);
            Assert.HasCount(3, block.Inlines);
        }
        finally { window.Close(); UiText.SetLanguage("vi"); }
    }

    [TestMethod]
    public void LocalizationPreservesUnknownRawDataAndTemplateValues()
    {
        try
        {
            UiText.SetLanguage("en"); Assert.AreEqual("Settings", UiText.Translate("Cài đặt"));
            Assert.AreEqual("Saved · Game.exe", UiText.Translate("Đã lưu · Game.exe"));
            Assert.AreEqual(@"C:\Users\Ví dụ\Tên.txt", UiText.Translate(@"C:\Users\Ví dụ\Tên.txt"));
            Assert.AreEqual("CUSTOM-DEVICE-42", UiText.Translate("CUSTOM-DEVICE-42"));
            Assert.AreEqual("Delivery history", UiText.Translate("Lịch sử gửi"));
            UiText.SetLanguage("vi");
            Assert.AreEqual("Đã dừng theo yêu cầu", UiText.Translate("Stopped by user"));
            StringAssert.StartsWith(UiText.Translate("Historical sample 2/15 — 2026-11-29 01:02:03.000 UTC. Source quality is retained; these values are historical, not Live."), "Mẫu đã ghi 2/15");
        }
        finally { UiText.SetLanguage("vi"); }
    }
}

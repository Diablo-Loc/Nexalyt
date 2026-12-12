using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Xml.Linq;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize] // Reader fixtures share WPF dispatcher and language state.
public sealed class MaintenanceReaderTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Warning = "Đóng ứng dụng trước. Tệp không bị khóa vẫn có thể còn cần.";
    // Authored-looking names and vendor output are opaque, even when they match catalog words.
    private const string Metadata = "C:\\Fixture\\Chưa rõ dung lượng\\Temp tài khoản.tmp\r\nWindows output: Chưa rõ dung lượng · Temp tài khoản";

    private static string ReadAll(MaintenanceTextPages reader, double width, double height)
    {
        reader.Resize(width, height, 1); var result = new StringBuilder(); var pages = 0;
        do
        {
            var page = reader.Page;
            var measured = new TextBlock { Text = page, FontFamily = new System.Windows.Media.FontFamily("Segoe UI"), FontSize = 13, LineHeight = 20, TextWrapping = TextWrapping.Wrap };
            measured.Measure(new Size(width - 2, double.PositiveInfinity));
            Assert.IsTrue(measured.DesiredSize.Height <= height - 2 + .01, "Localized text overflowed its measured page.");
            result.Append(page); Assert.IsTrue(++pages < 1000, "Reader failed to advance.");
            if (!reader.HasNext) { return result.ToString(); }
            reader.Move(1);
        } while (true);
    }

    [STATestMethod]
    public void LocalizedAuthoredDisplayFitsPagesWhileSourceAndMetadataRemainExact()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        try
        {
            UiText.SetLanguage("en");
            var raw = Warning + "\n\n" + Metadata;
            var display = UiText.Translate(Warning) + "\n\n" + Metadata;
            StringAssert.Contains(display, "Close apps first.");
            foreach (var size in new[] { new Size(150, 100), new Size(390, 180) })
            {
                var reader = new MaintenanceTextPages(); reader.SetText(raw, display);
                Assert.AreEqual(display, ReadAll(reader, size.Width, size.Height));
                Assert.AreEqual(raw, reader.Source, "Copy source must retain exact original text.");
                StringAssert.Contains(reader.DisplayText, Metadata);
            }
            var opaque = new MaintenanceTextPages(); opaque.SetText(raw);
            Assert.AreEqual(raw, opaque.DisplayText, "The default reader must never translate opaque mixed source text.");
        }
        finally { UiText.SetLanguage(language); }
    }

    private static MaintenanceView CreateView(MaintenanceViewModel model)
    {
        var view = new MaintenanceView(model);
        var theme = XDocument.Load(System.IO.Path.Combine(ConfigurationValidationTests.FindRoot(), "src/Nexalyt.Desktop/Themes/Dashboard.xaml"));
        view.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(theme.ToString()));
        return view;
    }
    private static void Arrange(MaintenanceView view)
    {
        var size = new Size(425, 317);
        for (var turn = 0; turn < 4; turn++)
        {
            view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ContextIdle);
        }
    }

    [STATestMethod]
    public void OpenReaderRemeasuresLanguageChangesAndReleasesItsDisplayFactoryOnClose()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        using var model = new MaintenanceViewModel(); var view = CreateView(model); Arrange(view);
        var raw = Warning + "\n\n" + Metadata; var calls = 0;
        Func<string> display = () => { calls++; return UiText.Translate(Warning) + "\n\n" + Metadata; };
        try
        {
            UiText.SetLanguage("en");
            var pending = (Task<bool>)typeof(MaintenanceView).GetMethod("ReadInFrame", PrivateInstance)!.Invoke(view, ["Fixture review", raw, "Confirm", true, display])!;
            Arrange(view);
            var reader = (MaintenanceTextPages)typeof(MaintenanceView).GetField("_reader", PrivateInstance)!.GetValue(view)!;
            StringAssert.Contains(reader.DisplayText, "Close apps first."); Assert.AreEqual(raw, reader.Source);
            var consent = (CheckBox)view.FindName("ReviewConsent"); var accept = (Button)view.FindName("ReviewAccept");
            consent.IsChecked = true; Assert.IsTrue(accept.IsEnabled);
            UiText.SetLanguage("vi"); Arrange(view);
            Assert.AreEqual(raw, reader.DisplayText); Assert.AreEqual(raw, reader.Source);
            Assert.AreEqual(0, reader.Index); Assert.IsFalse(accept.IsEnabled, "A newly rendered review must be acknowledged again.");
            UiText.SetLanguage("en"); Arrange(view);
            StringAssert.Contains(reader.DisplayText, "Close apps first."); StringAssert.Contains(reader.DisplayText, Metadata);
            var host = (Border)view.FindName("ReviewPageHost");
            Assert.AreEqual(UiText.Translate(Warning) + "\n\n" + Metadata, ReadAll(reader, host.ActualWidth, host.ActualHeight));
            typeof(MaintenanceView).GetMethod("FinishReview", PrivateInstance)!.Invoke(view, [false]);
            Assert.IsTrue(pending.IsCompleted); Assert.IsFalse(pending.GetAwaiter().GetResult());
            var completedCalls = calls; UiText.SetLanguage("vi");
            Assert.AreEqual(completedCalls, calls, "Closed readers must not retain a language-change subscription.");
        }
        finally
        {
            typeof(MaintenanceView).GetMethod("FinishReview", PrivateInstance)!.Invoke(view, [false]);
            UiText.SetLanguage(language);
        }
    }

    [STATestMethod]
    public void ExceptionalUnicodeNoticeUsesCurrentLanguageAndKeepsOriginalSource()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        try
        {
            UiText.SetLanguage("en"); var raw = "fixture: e" + new string('\u0301', 90);
            var reader = new MaintenanceTextPages(); reader.SetText(raw);
            Assert.AreEqual(raw, reader.Source); Assert.IsTrue(reader.EncodedUnicode);
            StringAssert.StartsWith(reader.DisplayText, "Unusually long combined Unicode is shown as escapes.");
            StringAssert.Contains(reader.DisplayText, "\\u0301");
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void ReportLocalizesTypedCountsAndHeadingsWithoutTranslatingOriginalReceipts()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        try
        {
            UiText.SetLanguage("vi");
            var receipt = "Chưa xác minh dung lượng thu hồi.\n" + Metadata;
            var report = new CleanupRunReport([
                new(CleanupKind.UserTemp, "Temp tài khoản", 3),
                new(CleanupKind.UserTemp, "Temp tài khoản", 2),
                new(CleanupKind.Components, "Windows Update · thành phần cũ")
            ]);
            report.Start(0); report.FileFinished(0, new(1, 1, 1, 2048, 4096, 999999, true, "Partial", receipt));
            report.Start(2); report.ExternalFinished(2, "Partial", receipt);
            var sourceSummary = report.Summary; var sourceDetails = report.Details;
            Assert.AreEqual("Đã xóa 1 · Giữ 1 · Lỗi/chưa xác minh 1 · Có tác vụ Windows chưa xác minh · Chưa hoàn tất · Xem kết quả", report.Brief);
            UiText.SetLanguage("en");
            Assert.AreEqual("Deleted 1 · Kept 1 · Errors/unverified 1 · Windows tasks have unverified results · Incomplete · Read results", report.DisplayBrief);
            StringAssert.Contains(report.DisplaySummary, "Confirmed deleted files: 1 · 2 KiB; kept: 1; errors/unverified: 1.");
            StringAssert.Contains(report.DisplaySummary, "Groups with unprocessed work: 1.");
            StringAssert.Contains(report.DisplayDetails, "User temporary files: confirmed deleted files: 1");
            StringAssert.Contains(report.DisplayDetails, "Windows Update · superseded components: Partial result.");
            StringAssert.Contains(report.DisplayDetails, "Original journal (unchanged)");
            StringAssert.Contains(report.DisplayDetails, "• User temporary files · pending steps: 1 · previewed files: 2");
            StringAssert.Contains(report.DisplayDetails, receipt);
            Assert.AreEqual(sourceSummary, report.Summary); Assert.AreEqual(sourceDetails, report.Details);
            Assert.IsFalse(report.DisplaySummary.Contains("999999", StringComparison.Ordinal), "Whole-volume changes must not become confirmed deletion bytes.");
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void SystemOnlyBriefNeverTurnsUnknownEffectsIntoZeroDeletedFiles()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        try
        {
            UiText.SetLanguage("vi");
            var report = new CleanupRunReport([new(CleanupKind.Components, "Windows Update · thành phần cũ")]);
            Assert.AreEqual("0 nhóm Windows · Chưa xác minh dung lượng", report.Brief);
            Assert.IsFalse(report.Brief.Contains("Đã xóa", StringComparison.Ordinal));
            report.Start(0); report.ExternalFinished(0, "Partial", Metadata);
            Assert.AreEqual("1 nhóm Windows · Chưa xác minh dung lượng", report.Brief);
            UiText.SetLanguage("en");
            Assert.AreEqual("Windows groups: 1 · Reclaimed space unverified", report.DisplayBrief);
            var interrupted = new CleanupRunReport([new(CleanupKind.Delivery, "Cache phân phối cập nhật")]);
            interrupted.Start(0); interrupted.Interrupted(Metadata);
            Assert.AreEqual("Windows groups: 1 · Reclaimed space unverified · Read results", interrupted.DisplayBrief);
            Assert.IsFalse(interrupted.Brief.Contains("Đã xóa", StringComparison.Ordinal));
            var empty = new CleanupRunReport([]);
            Assert.IsFalse(empty.Brief.Contains("Đã xóa", StringComparison.Ordinal));
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void RecommendedConsentLocalizesBeforeAnyWorkAndLanguageChangeRevokesTheCheck()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        using var model = new MaintenanceViewModel(); var view = CreateView(model); Arrange(view);
        try
        {
            UiText.SetLanguage("en");
            typeof(MaintenanceView).GetMethod("StartAuto", PrivateInstance)!.Invoke(view, [view.FindName("RefreshRunSuggested"), new RoutedEventArgs()]);
            Arrange(view);
            var reader = (MaintenanceTextPages)typeof(MaintenanceView).GetField("_reader", PrivateInstance)!.GetValue(view)!;
            Assert.AreEqual(AutoMaintenance.RecommendedPreview, reader.Source);
            Assert.AreNotEqual(reader.Source, reader.DisplayText, "The recommended authored consent must have an English display.");
            var consent = (CheckBox)view.FindName("ReviewConsent"); consent.IsChecked = true;
            UiText.SetLanguage("vi"); Arrange(view);
            Assert.AreEqual(AutoMaintenance.RecommendedPreview, reader.DisplayText);
            Assert.IsFalse(consent.IsChecked == true);
            Assert.IsFalse(((Button)view.FindName("ReviewAccept")).IsEnabled);
            Assert.IsFalse(model.AutoRunning);
            typeof(MaintenanceView).GetMethod("FinishReview", PrivateInstance)!.Invoke(view, [false]);
            Arrange(view);
            Assert.IsFalse(model.AutoRunning, "Declining the preview must never start a run or write its scope.");
        }
        finally
        {
            typeof(MaintenanceView).GetMethod("FinishReview", PrivateInstance)!.Invoke(view, [false]);
            UiText.SetLanguage(language);
        }
    }
}

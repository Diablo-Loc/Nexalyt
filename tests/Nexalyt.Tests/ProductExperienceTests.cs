using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Windows.Controls;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry;
namespace Nexalyt.Tests;
[TestClass]
public sealed class ProductExperienceTests
{
    [STATestMethod]
    public void LoadedSettingsLocalizesTheActualVisualTree()
    {
        var language = UiText.Instance.Language;
        var content = new SettingsView(); var window = new System.Windows.Window { Content = content, Width = 900, Height = 700 };
        UiText.AttachRoot(window);
        try
        {
            UiText.SetLanguage("en"); // A persisted language is applied before a real window is first shown.
            window.Show(); window.UpdateLayout();
            var frame = new System.Windows.Threading.DispatcherFrame();
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
            System.Windows.Threading.Dispatcher.PushFrame(frame); UiText.SetLanguage("en");
            var blocks = Descendants(window).OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains("Settings", blocks); Assert.DoesNotContain("Cài đặt", blocks);
            Assert.Contains("Application language", blocks);
            Assert.AreEqual("Standard", ((ComboBoxItem)((ComboBox)content.FindName("ModeChoice")).SelectedItem).Content);
            UiText.SetLanguage("vi"); Assert.IsTrue(Descendants(window).OfType<TextBlock>().Any(t => t.Text == "Cài đặt"));
        }
        finally { window.Close(); UiText.SetLanguage(language); }
    }
    private static IEnumerable<System.Windows.DependencyObject> Descendants(System.Windows.DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i); yield return child;
            foreach (var nested in Descendants(child)) { yield return nested; }
        }
    }
    [STATestMethod]
    public void DisplayLanguageUpdatesBindingsAndHeadersWithoutMaskingStatusTriggers()
    {
        var priorLanguage = UiText.Instance.Language;
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        var uiCulture = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            var source = new Button { Tag = "Cài đặt" };
            var text = new TextBlock();
            System.Windows.Data.BindingOperations.SetBinding(text, TextBlock.TextProperty, new System.Windows.Data.Binding("Tag") { Source = source });
            UiText.Localize(text); UiText.SetLanguage("en"); Assert.AreEqual("Settings", text.Text);
            source.Tag = "Đã lưu · Game.exe"; Assert.AreEqual("Saved · Game.exe", text.Text);
            UiText.SetLanguage("vi"); Assert.AreEqual("Đã lưu · Game.exe", text.Text);
            var grid = new DataGrid(); grid.Columns.Add(new DataGridTextColumn { Header = "Trạng thái" });
            UiText.Localize(grid); UiText.SetLanguage("en"); Assert.AreEqual("Status", grid.Columns[0].Header);
            var style = new System.Windows.Style(typeof(TextBlock));
            style.Setters.Add(new System.Windows.Setter(TextBlock.TextProperty, "Cài đặt"));
            var trigger = new System.Windows.Trigger { Property = System.Windows.FrameworkElement.TagProperty, Value = "changed" };
            trigger.Setters.Add(new System.Windows.Setter(TextBlock.TextProperty, "Chưa xác minh")); style.Triggers.Add(trigger);
            var state = new TextBlock { Style = style }; UiText.Localize(state); state.Tag = "changed";
            Assert.AreEqual("Chưa xác minh", state.Text); // Raw status must remain live even when a trigger owns the text.
        }
        finally
        {
            UiText.SetLanguage(priorLanguage); System.Globalization.CultureInfo.CurrentCulture = culture;
            System.Globalization.CultureInfo.CurrentUICulture = uiCulture;
        }
    }
    [STATestMethod]
    public void SettingsReturnsToItsActualCallerWithoutRecreatingThePage()
    {
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        var window = new MainWindow(model);
        try
        {
            window.OpenHardwareMonitor();
            var page = (TabItem)window.FindName("HardwareTab");
            window.OpenGeminiSettings();
            Assert.IsTrue(((TabItem)window.FindName("SettingsTab")).IsSelected);
            window.ReturnFromSettings(); Assert.IsTrue(page.IsSelected);
            Assert.AreSame(page, window.FindName("HardwareTab")); Assert.AreEqual(0, model.MonitoringSamples);
        }
        finally
        {
            model.StopAsync().GetAwaiter().GetResult(); window.DataContext = null; window.Close();
            var frame = new System.Windows.Threading.DispatcherFrame();
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            model.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
    [TestMethod]
    public void DiagnosticRoutingDoesNotInventRepairForUnprovenCauses()
    {
        Assert.AreEqual(1, DiagnosticsViewModel.ToolFor("SYS-SPACE-01"));
        Assert.AreEqual(0, DiagnosticsViewModel.ToolFor("SYS-THERMAL"));
        Assert.AreEqual(-1, DiagnosticsViewModel.ToolFor("WIN-crash"));
        Assert.AreEqual(-1, DiagnosticsViewModel.ToolFor(null));
    }
}


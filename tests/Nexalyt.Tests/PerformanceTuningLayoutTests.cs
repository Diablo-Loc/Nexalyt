using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class PerformanceTuningLayoutTests
{
    private static readonly Size[] Frames = [new(425, 317), new(493, 317), new(680, 480), new(1100, 700)];
    private static T Named<T>(PerformanceTuningView view, string name) where T : class =>
        view.FindName(name) as T ?? throw new AssertFailedException("Missing tuning control: " + name);
    private static void Invoke(PerformanceTuningView view, string method, params object?[] args) =>
        view.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, args);
    private static MaintenanceViewModel SuppliedModel()
    {
        var model = new MaintenanceViewModel();
        model.SetTweakRows(WindowsTweaks.Catalog.Select(definition => new TweakRow(definition,
            new(true, definition.Options[0].Value, new string('A', 64), "Supplied state; no host lookup", definition.StringValue,
                definition.StringValue ? definition.Options[0].Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null))).ToArray());
        var active = new PowerPlanRow(Guid.NewGuid(), "Supplied active power plan");
        model.SetPowerSnapshot([active, new(Guid.NewGuid(), "Supplied inactive power plan")], active.Id);
        return model;
    }
    private static PerformanceTuningView CreateView(MaintenanceViewModel model)
    {
        var view = new PerformanceTuningView(model);
        var theme = XDocument.Load(System.IO.Path.Combine(ConfigurationValidationTests.FindRoot(), "src/Nexalyt.Desktop/Themes/Dashboard.xaml"));
        view.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(theme.ToString()));
        return view;
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        { foreach (var item in Descendants(VisualTreeHelper.GetChild(root, index))) { yield return item; } }
    }
    private static bool Presented(FrameworkElement element, FrameworkElement root)
    {
        for (DependencyObject? current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is FrameworkElement { Visibility: not Visibility.Visible }) { return false; }
            if (ReferenceEquals(current, root)) { return true; }
        }
        return false;
    }
    private static void Arrange(PerformanceTuningView view, Size frame)
    {
        for (var turn = 0; turn < 4; turn++)
        {
            view.Measure(frame); view.Arrange(new Rect(frame)); view.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ContextIdle);
        }
        Assert.IsFalse(view.IsLoaded, "The fixture must never host a Window or activate real adapter reads.");
    }
    private static void Localize(PerformanceTuningView view)
    {
        foreach (var element in Descendants(view).OfType<FrameworkElement>().Where(element => Presented(element, view))) { UiText.Localize(element); }
    }
    private static void AssertFits(PerformanceTuningView view, string scenario)
    {
        var visible = Descendants(view).OfType<FrameworkElement>().Where(element => Presented(element, view)).ToArray();
        foreach (var scroll in visible.OfType<ScrollViewer>())
        {
            Assert.IsTrue(scroll.ScrollableHeight <= .01, $"{scenario}: vertical scroll remains ({scroll.Name}, {scroll.ScrollableHeight}).");
            Assert.IsTrue(scroll.ScrollableWidth <= .01, $"{scenario}: horizontal scroll remains ({scroll.Name}, {scroll.ScrollableWidth}).");
        }
        foreach (var element in visible.Where(element => element is ButtonBase or ComboBox or TextBox or TextBlock or DataGridRow))
        {
            if (element.ActualWidth <= 0 || element.ActualHeight <= 0) { continue; }
            var bounds = element.TransformToAncestor(view).TransformBounds(new Rect(new Size(element.ActualWidth, element.ActualHeight)));
            var identity = element.Name.Length > 0 ? element.Name : element is TextBlock text ? text.Text : element.GetType().Name;
            Assert.IsTrue(bounds.Left >= -1 && bounds.Top >= -1 && bounds.Right <= view.ActualWidth + 1 && bounds.Bottom <= view.ActualHeight + 1,
                $"{scenario}: {identity} outside frame {view.ActualWidth}x{view.ActualHeight}: {bounds}.");
            if (element is TextBlock { Text.Length: > 0, Foreground: SolidColorBrush brush })
            {
                static double Channel(byte value) { var unit = value / 255d; return unit <= .04045 ? unit / 12.92 : Math.Pow((unit + .055) / 1.055, 2.4); }
                static double Luminance(Color color) => .2126 * Channel(color.R) + .7152 * Channel(color.G) + .0722 * Channel(color.B);
                var background = Luminance(Color.FromRgb(0x15, 0x1F, 0x2E));
                Assert.IsTrue((Luminance(brush.Color) + .05) / (background + .05) >= 4.5,
                    $"{scenario}: {identity} has unreadable text color {brush.Color} on the dark workspace.");
            }
        }
        var table = Named<DataGrid>(view, "TweakTable");
        if (Presented(table, view))
        {
            foreach (var row in Descendants(table).OfType<DataGridRow>().Where(row => Presented(row, view)))
            {
                var bounds = row.TransformToAncestor(table).TransformBounds(new Rect(new Size(row.ActualWidth, row.ActualHeight)));
                Assert.IsTrue(bounds.Top >= -1 && bounds.Bottom <= table.ActualHeight + 1,
                    $"{scenario}: row lies outside its paged table: {bounds}, height={table.ActualHeight}.");
            }
        }
    }
    private static void Click(Button button)
    {
        Assert.IsTrue(button.IsEnabled, "Cannot activate disabled fixture action " + button.Name);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    [STATestMethod]
    public void TuningSectionsFitSmallAndLargeFramesInVietnameseAndEnglishWithoutScrolling()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        try
        {
            foreach (var locale in new[] { "vi", "en" })
            {
                UiText.SetLanguage(locale);
                foreach (var frame in Frames)
                {
                    using var model = SuppliedModel(); var view = CreateView(model);
                    var navigation = Named<ListBox>(view, "Navigation");
                    view.ShowRecoverySection(); Assert.AreEqual(2, navigation.SelectedIndex);
                    for (var section = 0; section < 3; section++)
                    {
                        navigation.SelectedIndex = section; Arrange(view, frame); Localize(view); Arrange(view, frame);
                        Assert.AreEqual(section, Named<TabControl>(view, "TuningSections").SelectedIndex);
                        AssertFits(view, $"{locale}, {frame}, section={section}");
                        if (locale == "vi" && frame.Width == 1100)
                        {
                            var image = new System.Windows.Media.Imaging.RenderTargetBitmap(1100, 700, 96, 96, PixelFormats.Pbgra32);
                            image.Render(view);
                            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                            var root = System.IO.Path.Combine(ConfigurationValidationTests.FindRoot(), "artifacts", "tuning-ui");
                            System.IO.Directory.CreateDirectory(root);
                            using var file = System.IO.File.Create(System.IO.Path.Combine(root, $"section-{section}.png"));
                            encoder.Save(file);
                        }
                    }
                    navigation.SelectedIndex = 1; model.PowerOperation = 1;
                    model.PowerSetting = PowerPlanTools.Setting("cpu-boost-ac"); Arrange(view, frame); Localize(view); Arrange(view, frame);
                    AssertFits(view, $"{locale}, {frame}, bounded power choice");
                    Assert.AreEqual(Visibility.Visible, Named<ComboBox>(view, "PowerChoice").Visibility);
                    model.PowerSetting = PowerPlanTools.Setting("display-ac"); Arrange(view, frame);
                    AssertFits(view, $"{locale}, {frame}, numeric power target");
                    Assert.AreEqual(Visibility.Visible, Named<TextBox>(view, "PowerNumeric").Visibility);
                }
            }
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void TweakPaginationReachesEverySuppliedChoiceExactlyOnceAndFilteringClearsExcludedSelection()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        foreach (var frame in Frames)
        {
            using var model = SuppliedModel(); var view = CreateView(model); Arrange(view, frame);
            var table = Named<DataGrid>(view, "TweakTable"); var seen = new HashSet<string>(StringComparer.Ordinal); var pages = 0;
            while (true)
            {
                foreach (var row in table.Items.Cast<TweakRow>())
                { Assert.IsTrue(seen.Add(row.Definition.Id), "Paging repeated " + row.Definition.Id); }
                AssertFits(view, $"{frame}, page={pages}");
                if (!Named<Button>(view, "TweakNext").IsEnabled) { break; }
                Assert.IsTrue(++pages < 50); Click(Named<Button>(view, "TweakNext")); Arrange(view, frame);
            }
            Assert.AreEqual(WindowsTweaks.Catalog.Length, seen.Count);
            while (Named<Button>(view, "TweakBack").IsEnabled) { Click(Named<Button>(view, "TweakBack")); Arrange(view, frame); }
            table.SelectedItem = table.Items[0]; Assert.IsNotNull(model.TweakSelected);
            var chosen = model.TweakSelected!.Definition.Id;
            var query = model.TweakSelected.Definition.ValueName;
            model.TweakFilter = "no-supplied-choice-matches"; Arrange(view, frame);
            Assert.IsEmpty(table.Items); Assert.IsNull(model.TweakSelected);
            Assert.IsFalse(Named<Button>(view, "EditButton").IsEnabled);
            model.TweakFilter = query; Arrange(view, frame);
            Assert.HasCount(1, table.Items); Assert.AreEqual(chosen, ((TweakRow)table.Items[0]).Definition.Id);
            table.SelectedItem = table.Items[0]; Assert.AreEqual(chosen, model.TweakSelected?.Definition.Id);
            AssertFits(view, $"{frame}, selected filtered choice");
        }
    }

    [STATestMethod]
    public void TweakEditorAndPagedConsentStayInFrameAndChangingLanguageRequiresFreshConsent()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        try
        {
            foreach (var frame in Frames)
            {
                UiText.SetLanguage("vi");
                using var model = SuppliedModel(); var view = CreateView(model); Arrange(view, frame);
                var table = Named<DataGrid>(view, "TweakTable"); table.SelectedItem = table.Items[0];
                Click(Named<Button>(view, "EditButton")); Arrange(view, frame);
                Assert.AreEqual(Visibility.Visible, Named<FrameworkElement>(view, "TweakEditor").Visibility);
                Assert.IsFalse(Named<Grid>(view, "WorkSurface").IsEnabled); AssertFits(view, $"{frame}, tweak editor");
                const string source = "Supplied immutable raw source. No registry, file or Windows action is requested.";
                string Display() => string.Join('\n', Enumerable.Range(0, 24).Select(index =>
                    (UiText.Instance.Language == "en" ? "English" : "Tiếng Việt") + $" fixture-{index:D2}: supplied detail to review before any action."));
                var result = view.ReadInFrame("Xem trước thay đổi", source, Display, true);
                Arrange(view, frame); AssertFits(view, $"{frame}, Vietnamese consent");
                Assert.IsFalse(result.IsCompleted); Assert.IsFalse(Named<Button>(view, "ReaderAccept").IsEnabled);
                var pages = new List<string>(); var turns = 0;
                while (true)
                {
                    pages.Add(Named<TextBlock>(view, "ReaderText").Text);
                    if (!Named<Button>(view, "ReaderNext").IsEnabled) { break; }
                    Assert.IsTrue(++turns < 100); Click(Named<Button>(view, "ReaderNext")); Arrange(view, frame);
                    AssertFits(view, $"{frame}, consent page={turns}");
                }
                StringAssert.Contains(string.Join('\n', pages), "fixture-00");
                StringAssert.Contains(string.Join('\n', pages), "fixture-23");
                Named<CheckBox>(view, "ReaderConsent").IsChecked = true;
                Assert.IsTrue(Named<Button>(view, "ReaderAccept").IsEnabled);
                UiText.SetLanguage("en");
                Invoke(view, "LanguageChanged", UiText.Instance, new System.ComponentModel.PropertyChangedEventArgs(nameof(UiText.Language)));
                Arrange(view, frame); Localize(view); Arrange(view, frame);
                AssertFits(view, $"{frame}, English consent");
                Assert.AreEqual(false, Named<CheckBox>(view, "ReaderConsent").IsChecked);
                Assert.IsFalse(Named<Button>(view, "ReaderAccept").IsEnabled);
                StringAssert.Contains(Named<TextBlock>(view, "ReaderText").Text, "English");
                var reader = (MaintenanceTextPages)view.GetType().GetField("_reader", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(view)!;
                Assert.AreEqual(source, reader.Source, "Changing display language must never rewrite the approved source.");
                Assert.IsFalse(result.IsCompleted);
                Invoke(view, "CloseReader", view, new RoutedEventArgs());
                Assert.IsFalse(result.GetAwaiter().GetResult()); Assert.AreEqual(Visibility.Collapsed, Named<FrameworkElement>(view, "ReaderOverlay").Visibility);
                Assert.IsTrue(Named<FrameworkElement>(view, "TweakEditor").IsEnabled);
                Assert.IsFalse(Named<Grid>(view, "WorkSurface").IsEnabled, "Closing details must return to the editor.");
                Invoke(view, "CloseEditorCore"); Arrange(view, frame);
                Assert.IsTrue(Named<Grid>(view, "WorkSurface").IsEnabled); AssertFits(view, $"{frame}, editor closed");
            }
        }
        finally { UiText.SetLanguage(language); }
    }
}

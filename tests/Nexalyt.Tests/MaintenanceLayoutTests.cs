using System.Globalization;
using System.Reflection;
using System.Text;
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
public sealed class MaintenanceLayoutTests
{
    private static readonly Size[] Frames = [new(425, 317), new(493, 317), new(680, 480), new(1100, 700)];
    private static readonly int[] BasicConfigPages = [0, 1, 2, 5], AdvancedConfigPages = [0, 1, 2, 3, 4, 5];
    private static readonly BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    private static T Named<T>(MaintenanceView view, string name) where T : class =>
        view.FindName(name) as T ?? throw new AssertFailedException("Missing maintenance control: " + name);

    private static object? Invoke(object instance, string name, params object?[] args) =>
        instance.GetType().GetMethod(name, PrivateInstance)!.Invoke(instance, args);

    private static MaintenanceView CreateView(MaintenanceViewModel model)
    {
        var view = new MaintenanceView(model);
        // Match the actual shell's control styles without creating a Window or loading a user profile.
        var theme = XDocument.Load(System.IO.Path.Combine(ConfigurationValidationTests.FindRoot(), "src/Nexalyt.Desktop/Themes/Dashboard.xaml"));
        view.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(theme.ToString()));
        return view;
    }

    private static void Arrange(MaintenanceView view, Size size)
    {
        // Paging changes the visible item collection after size notifications; let those
        // queued presentation updates settle before checking the actual visual geometry.
        for (var turn = 0; turn < 4; turn++)
        {
            view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ContextIdle);
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        { foreach (var descendant in Descendants(VisualTreeHelper.GetChild(root, index))) { yield return descendant; } }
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

    private static void AssertFits(MaintenanceView view, string scenario)
    {
        var visuals = Descendants(view).OfType<FrameworkElement>().Where(element => Presented(element, view)).ToArray();
        foreach (var scroll in visuals.OfType<ScrollViewer>())
        {
            Assert.IsTrue(scroll.ScrollableHeight <= .01, $"{scenario}: vertical scroll remains ({scroll.Name}, {scroll.ScrollableHeight}).");
            Assert.IsTrue(scroll.ScrollableWidth <= .01, $"{scenario}: horizontal scroll remains ({scroll.Name}, {scroll.ScrollableWidth}).");
        }
        var list = Named<ListBox>(view, "CleanupGroupList");
        foreach (var row in Descendants(list).OfType<ListBoxItem>().Where(r => Presented(r, view)))
        {
            var rectangle = row.TransformToAncestor(list).TransformBounds(new Rect(new Size(row.ActualWidth, row.ActualHeight)));
            Assert.IsTrue(rectangle.Top >= -1 && rectangle.Bottom <= list.ActualHeight + 1, $"{scenario}: cleanup row overlaps its viewport: {rectangle}, host={list.ActualHeight}.");
            foreach (var label in Descendants(row).OfType<TextBlock>().Where(text => Presented(text, view)))
            {
                var textBounds = label.TransformToAncestor(row).TransformBounds(new Rect(new Size(label.ActualWidth, label.ActualHeight)));
                Assert.IsTrue(textBounds.Top >= -1 && textBounds.Bottom <= row.ActualHeight + 1,
                    $"{scenario}: cleanup row text overlaps another row: {label.Text}, {textBounds}, row={row.ActualHeight}.");
            }
        }
        var fileList = Named<ListBox>(view, "FileReviewList");
        foreach (var row in Descendants(fileList).OfType<ListBoxItem>().Where(r => Presented(r, view)))
        {
            var rectangle = row.TransformToAncestor(fileList).TransformBounds(new Rect(new Size(row.ActualWidth, row.ActualHeight)));
            Assert.IsTrue(rectangle.Top >= -1 && rectangle.Bottom <= fileList.ActualHeight + 1,
                $"{scenario}: reviewed file row overlaps its viewport: {rectangle}, host={fileList.ActualHeight}.");
        }
        var appHost = Named<Grid>(view, "AppsListHost");
        foreach (var row in Descendants(appHost).OfType<ListBoxItem>().Where(r => Presented(r, view)))
        {
            var rectangle = row.TransformToAncestor(appHost).TransformBounds(new Rect(new Size(row.ActualWidth, row.ActualHeight)));
            Assert.IsTrue(rectangle.Top >= -1 && rectangle.Bottom <= appHost.ActualHeight + 1, $"{scenario}: app row overlaps its viewport: {rectangle}, host={appHost.ActualHeight}.");
        }
        var config = Named<TabControl>(view, "ConfigPages");
        foreach (var control in Descendants(config).OfType<FrameworkElement>().Where(e => Presented(e, view) && e is CheckBox or ComboBox or Button or TextBlock))
        {
            var rectangle = control.TransformToAncestor(config).TransformBounds(new Rect(new Size(control.ActualWidth, control.ActualHeight)));
            Assert.IsTrue(rectangle.Top >= -1 && rectangle.Bottom <= config.ActualHeight + 1, $"{scenario}: config control overlaps content: {rectangle}, host={config.ActualHeight}.");
        }
        foreach (var element in visuals.Where(element => element is ButtonBase or ComboBox or TextBox or TextBlock or DataGridRow or ListBoxItem))
        {
            if (element.ActualWidth <= 0 || element.ActualHeight <= 0) { continue; }
            var bounds = element.TransformToAncestor(view).TransformBounds(new Rect(new Size(element.ActualWidth, element.ActualHeight)));
            var identity = element.Name.Length > 0 ? element.Name : element is TextBlock text ? text.Text : element.GetType().Name;
            Assert.IsTrue(bounds.Left >= -1 && bounds.Top >= -1 && bounds.Right <= view.ActualWidth + 1 && bounds.Bottom <= view.ActualHeight + 1,
                $"{scenario}: {identity} outside frame {view.ActualWidth}x{view.ActualHeight}: {bounds}.");
        }
    }

    private static void Click(Button button)
    {
        Assert.IsTrue(button.IsEnabled, "Cannot activate disabled paging control " + button.Name);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void SupplyApplications(MaintenanceViewModel model)
    {
        var startup = Enumerable.Range(0, 57).Select(index => new StartupItem($"Synthetic startup {index:D2}", "CurrentUser · Run · 64-bit",
            "fixture-only command " + new string('x', 3800), "Synthetic publisher", "Đang bật", null, false)).ToArray();
        var installed = Enumerable.Range(0, 63).Select(index => new InstalledApplication($"Synthetic app {index:D2}", "1.0", "Synthetic publisher", "fixture") { EntryId = "fixture-" + index }).ToArray();
        typeof(MaintenanceViewModel).GetProperty(nameof(model.StartupItems))!.SetValue(model, startup);
        typeof(MaintenanceViewModel).GetProperty(nameof(model.InstalledApplications))!.SetValue(model, installed);
        Invoke(model, "Changed", nameof(model.StartupItems)); Invoke(model, "Changed", nameof(model.InstalledApplications));
    }

    [STATestMethod]
    public void StartupSelectionKeepsViewportContainersAndIconsStableAcrossPresentationUpdates()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); var language = UiText.Instance.Language;
        try
        {
            foreach (var locale in new[] { "vi", "en" })
            {
                UiText.SetLanguage(locale);
                foreach (var size in new[] { new Size(425, 317), new Size(680, 419), new Size(920, 480), new Size(1100, 700) })
                {
                    using var model = new MaintenanceViewModel(); SupplyApplications(model);
                    var supplied = model.StartupItems.Select(row => row with { CanToggle = true, Command = @"C:\Supplied\App.exe", Approval = Convert.ToBase64String([2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]) }).ToArray();
                    typeof(MaintenanceViewModel).GetProperty(nameof(model.StartupItems))!.SetValue(model, supplied);
                    var view = CreateView(model); Named<TabControl>(view, "Sections").SelectedIndex = 1; Arrange(view, size);
                    var list = Named<ListBox>(view, "StartupCards"); var last = list.Items[^1];
                    var height = Named<Border>(view, "AppsActionPanel").ActualHeight;
                    list.SelectedItem = last; Arrange(view, size);
                    Assert.AreSame(last, model.SelectedStartup); Assert.AreEqual(height, Named<Border>(view, "AppsActionPanel").ActualHeight, .01);
                    var items = list.ItemsSource; var container = list.ItemContainerGenerator.ContainerFromItem(last);
                    var icons = (int)typeof(MaintenanceView).GetField("_appIconGeneration", PrivateInstance)!.GetValue(view)!;
                    var page = Named<TextBlock>(view, "AppsPagePosition").Text;
                    for (var turn = 0; turn < 12; turn++)
                    {
                        Invoke(view, "RefreshFrame");
                        foreach (var control in Descendants(view).OfType<FrameworkElement>().ToArray()) { UiText.Localize(control); }
                        Arrange(view, size);
                        Assert.AreSame(last, model.SelectedStartup, "Last-row selection must not disappear when actions appear.");
                        Assert.AreSame(items, list.ItemsSource); Assert.AreSame(container, list.ItemContainerGenerator.ContainerFromItem(last));
                        Assert.AreEqual(icons, (int)typeof(MaintenanceView).GetField("_appIconGeneration", PrivateInstance)!.GetValue(view)!);
                        Assert.AreEqual(page, Named<TextBlock>(view, "AppsPagePosition").Text); AssertFits(view, "stable " + locale + size);
                    }
                }
            }
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void ApprovedStartupGroupsKeepSourcesSeparateAndRevokeStaleSelection()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); var language = UiText.Instance.Language;
        try
        {
            foreach (var selectedLanguage in new[] { "vi", "en" })
            {
            foreach (var frame in Frames)
            {
                UiText.SetLanguage(selectedLanguage); using var model = new MaintenanceViewModel();
                var logon = new StartupItem("Supplied logon", "CurrentUser · Run · 64-bit", "Not executed", "Supplied vendor", "Đang bật", null, false);
                var once = logon with { Name = "Supplied once", Source = "CurrentUser · RunOnce · Registry64", State = "Chạy một lần · chỉ đọc" };
                var system = logon with { Name = "Supplied system", Source = "Winlogon · LocalMachine · Registry64", State = "Cấu hình · chỉ xem" };
                var unknown = logon with { Name = "Supplied unknown", Source = "Unclassified fixture" };
                ProductExperienceTests.PumpFixtureTask(model.ReadAppsCoreAsync(() => ([logon, once, system, unknown], []), startupOnly: true));
                var view = CreateView(model); Named<TabControl>(view, "Sections").SelectedIndex = 1; Arrange(view, frame);
                foreach (var control in Descendants(view).OfType<FrameworkElement>().ToArray()) { UiText.Localize(control); }
                var list = Named<ListBox>(view, "StartupCards");
                CollectionAssert.AreEqual(new[] { logon }, list.Items.Cast<StartupItem>().ToArray());
                list.SelectedItem = logon; Arrange(view, frame);
                Named<ComboBox>(view, "CompactStartupGroups").SelectedIndex = 1; Arrange(view, frame);
                Assert.IsNull(model.SelectedStartup); CollectionAssert.AreEqual(new[] { once }, list.Items.Cast<StartupItem>().ToArray());
                Assert.AreEqual(1, Named<ListBox>(view, "StartupGroups").SelectedIndex);
                Assert.AreEqual(Visibility.Collapsed, Named<ComboBox>(view, "StartupSources").Visibility);
                AssertFits(view, "run once " + selectedLanguage + frame);
                Named<ListBox>(view, "StartupGroups").SelectedIndex = 2; Arrange(view, frame);
                Assert.AreEqual(2, model.StartupItems.Count(row => MaintenanceView.MatchesStartupGroup(row, 2)));
                Assert.IsTrue(list.Items.Cast<StartupItem>().All(row => row == system || row == unknown));
                Assert.IsTrue(list.Items.Count > 0); Assert.AreEqual(2, Named<ComboBox>(view, "CompactStartupGroups").SelectedIndex);
                Assert.AreEqual(Visibility.Visible, Named<ComboBox>(view, "StartupSources").Visibility);
                Named<ComboBox>(view, "StartupSources").SelectedIndex = 2; Arrange(view, frame);
                CollectionAssert.AreEqual(new[] { system }, list.Items.Cast<StartupItem>().ToArray());
                list.SelectedItem = system; Arrange(view, frame); Assert.IsFalse(Named<Button>(view, "StartupChange").IsEnabled);
                AssertFits(view, "system source " + selectedLanguage + frame);
                Named<ComboBox>(view, "StartupSources").SelectedIndex = 11; Arrange(view, frame);
                Assert.IsNull(model.SelectedStartup); CollectionAssert.AreEqual(new[] { unknown }, list.Items.Cast<StartupItem>().ToArray());
                ProductExperienceTests.PumpFixtureTask(model.ReadAppsCoreAsync(() => throw new System.IO.InvalidDataException("Supplied failed refresh"), startupOnly: true));
                Arrange(view, frame); Assert.AreEqual(UiText.Translate("Dữ liệu cũ · chỉ xem"), Named<TextBlock>(view, "AppsSummary").Text);
                Assert.IsFalse(Named<Button>(view, "StartupChange").IsEnabled); Assert.IsFalse(Named<Button>(view, "StartupRestore").IsEnabled);
                AssertFits(view, "failed refresh " + selectedLanguage + frame);
                var gap = new StartupItem("Nguồn chưa đọc đủ", "Supplied inaccessible source", "", "—", "Supplied access denied", null, false);
                ProductExperienceTests.PumpFixtureTask(model.ReadAppsCoreAsync(() => ([unknown, gap], []), startupOnly: true));
                Arrange(view, frame); Invoke(view, "ShowStartupCoverage", view, new RoutedEventArgs()); Arrange(view, frame);
                var reader = (MaintenanceTextPages)typeof(MaintenanceView).GetField("_reader", PrivateInstance)!.GetValue(view)!;
                StringAssert.Contains(reader.Source, gap.Source); StringAssert.Contains(reader.Source, gap.State);
                AssertFits(view, "source coverage " + selectedLanguage + frame); Invoke(view, "FinishReview", false);
            }
            }
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void StartupStatesRemainVisibleAfterLocalizationAndShortPagesDoNotStretchCards()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); var language = UiText.Instance.Language;
        try
        {
            foreach (var selectedLanguage in new[] { "vi", "en" })
            {
                UiText.SetLanguage(selectedLanguage); using var model = new MaintenanceViewModel();
                var states = new[] { "Đang bật", "Đang tắt", "Windows quản lý · chưa xác minh trạng thái" };
                var rows = states.Select((state, index) => new StartupItem("Fixture " + index, "CurrentUser · Run · 64-bit", "No execution", "Supplied vendor", state, null, false)).ToArray();
                typeof(MaintenanceViewModel).GetProperty(nameof(model.StartupItems))!.SetValue(model, rows);
                var view = CreateView(model); Named<TabControl>(view, "Sections").SelectedIndex = 1;
                Arrange(view, Frames[^1]);
                foreach (var control in Descendants(view).OfType<FrameworkElement>().ToArray()) { UiText.Localize(control); }
                Arrange(view, Frames[^1]);
                var cards = Named<ListBox>(view, "StartupCards");
                Assert.IsTrue(cards.ActualHeight <= 180.1, "Three entries occupy three compact rows instead of stretching to fill the viewport.");
                foreach (var item in Descendants(cards).OfType<ListBoxItem>())
                {
                    var row = (StartupItem)item.DataContext;
                    var label = Descendants(item).OfType<TextBlock>().Single(text => text.Name == "StartupStateLabel");
                    var expected = UiText.Translate(row.State == states[2] ? "Chưa xác minh" : row.State);
                    Assert.AreEqual(expected, label.Text); Assert.IsTrue(label.ActualWidth > 20);
                    var readonlyLabel = Descendants(item).OfType<TextBlock>().Single(text => text.Name == "StartupReadonlyLabel");
                    Assert.AreEqual(selectedLanguage == "en" ? "Unverified" : "Chưa xác minh", readonlyLabel.Text);
                    var publisher = Descendants(item).OfType<TextBlock>().Single(text => text.Name == "CardPublisher");
                    Assert.AreEqual(row.Publisher, publisher.Text);
                }
                AssertFits(view, selectedLanguage + " localized startup states");
            }
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public async Task AppEntryRefreshIsVisibleOnlyCoalescedAndFreshOnReentry()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var view = CreateView(model); var calls = 0;
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task Read() { calls++; return pending.Task; }
        await view.ReadAppsForEntryAsync(false, Read); Assert.AreEqual(0, calls);
        var first = view.ReadAppsForEntryAsync(true, Read); var duplicate = view.ReadAppsForEntryAsync(true, Read);
        Assert.AreSame(first, duplicate); Assert.AreEqual(1, calls);
        pending.SetResult(); await first;
        await view.ReadAppsForEntryAsync(true, () => { calls++; return Task.CompletedTask; }); Assert.AreEqual(2, calls);
        Invoke(model, "SetBusy", true);
        await view.ReadAppsForEntryAsync(true, () => { calls++; return Task.CompletedTask; }); Assert.AreEqual(2, calls);
        Invoke(model, "SetBusy", false);
    }

    [STATestMethod]
    public void StartupWorkspaceUsesCardsAndTopSearchWithSelectedActionsBelow()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); var language = UiText.Instance.Language;
        try
        {
            UiText.SetLanguage("vi");
            using var model = new MaintenanceViewModel(); SupplyApplications(model); var view = CreateView(model);
            Named<TabControl>(view, "Sections").SelectedIndex = 1;
            Arrange(view, Frames[^1]);
            Assert.AreEqual(Visibility.Collapsed, Named<StackPanel>(view, "AppsActions").Visibility, "Do not display disabled actions before selection.");
            var navigation = Named<Grid>(view, "AppsNavigation"); var pager = Named<Border>(view, "AppsPager");
            var pagerBounds = pager.TransformToAncestor(navigation).TransformBounds(new Rect(pager.RenderSize));
            Assert.AreEqual(navigation.ActualWidth / 2, pagerBounds.Left + pagerBounds.Width / 2, 1, "Pagination stays centered independently of status and range text.");
            Assert.IsFalse(Named<TextBlock>(view, "AppsPagePosition").Text.Contains('·'));
            var grid = Named<ListBox>(view, "StartupCards"); grid.SelectedItem = grid.Items[0]; Arrange(view, Frames[^1]);
            var selected = (StartupItem)grid.SelectedItem;
            Assert.AreEqual(selected.Name, Named<TextBlock>(view, "AppsSelectionName").Text);
            var list = Named<Grid>(view, "AppsListHost"); var panel = Named<Border>(view, "AppsActionPanel");
            var listBounds = list.TransformToAncestor(view).TransformBounds(new Rect(list.RenderSize));
            var panelBounds = panel.TransformToAncestor(view).TransformBounds(new Rect(panel.RenderSize));
            Assert.IsTrue(panelBounds.Top >= listBounds.Bottom, "Sample C places selected actions below the card grid.");
            Assert.IsTrue(navigation.TransformToAncestor(view).TransformBounds(new Rect(navigation.RenderSize)).Bottom <= panelBounds.Top + 1, "Navigation is separate from selected-target actions.");
            Assert.AreEqual(Visibility.Visible, Named<StackPanel>(view, "AppsActions").Visibility);
            Assert.AreEqual(1, (int)grid.Tag); Assert.IsTrue(Descendants(grid).OfType<ListBoxItem>().Count() >= 3);
            var fallback = Descendants(grid).OfType<System.Windows.Shapes.Path>().Where(path => path.Name == "FallbackIcon").ToArray();
            Assert.AreEqual(grid.Items.Count, fallback.Length, "Unavailable app icons use a neutral application glyph, not invented initials or logos.");
            foreach (var tile in fallback.Select(path => (Border)((FrameworkElement)path.Parent).Parent))
            { Assert.AreEqual(Color.FromRgb(25, 42, 61), ((SolidColorBrush)tile.Background).Color); }
            var search = Named<Grid>(view, "AppsSearchLayout");
            Assert.IsTrue(search.TransformToAncestor(view).TransformBounds(new Rect(search.RenderSize)).Bottom <= listBounds.Top + 1);
            Assert.AreEqual(Orientation.Horizontal, Named<StackPanel>(view, "AppsActions").Orientation);
            // Offscreen, supplied-data QA only: no Window.Show, desktop capture or input automation.
            var visual = new DrawingVisual();
            using (var drawing = visual.RenderOpen())
            { drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(12, 20, 36)), null, new Rect(Frames[^1])); drawing.DrawRectangle(new VisualBrush(view), null, new Rect(Frames[^1])); }
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Frames[^1].Width, (int)Frames[^1].Height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            var previewRoot = System.IO.Path.Combine(ConfigurationValidationTests.FindRoot(), "artifacts", "apps-grid-c-ui"); System.IO.Directory.CreateDirectory(previewRoot);
            using (var preview = new System.IO.FileStream(System.IO.Path.Combine(previewRoot, Guid.NewGuid().ToString("N") + ".png"), System.IO.FileMode.CreateNew)) { encoder.Save(preview); }
            Arrange(view, Frames[0]);
            listBounds = list.TransformToAncestor(view).TransformBounds(new Rect(list.RenderSize));
            panelBounds = panel.TransformToAncestor(view).TransformBounds(new Rect(panel.RenderSize));
            Assert.IsTrue(panelBounds.Top >= listBounds.Bottom, "Compact actions move below the inventory without a second narrow column.");
            Assert.AreEqual(Orientation.Horizontal, Named<StackPanel>(view, "AppsActions").Orientation);
            AssertFits(view, "compact selected-app workspace");
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void UninstallConsentRemainsPagedInsideTheAppFrame()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        foreach (var size in Frames)
        {
            using var model = new MaintenanceViewModel(); var view = new UninstallerView(model, _ => false);
            var overlay = (Border)view.FindName("LaunchReview"); overlay.Visibility = Visibility.Visible;
            var pages = (MaintenanceTextPages)typeof(UninstallerView).GetField("_launchPages", PrivateInstance)!.GetValue(view)!;
            var source = string.Concat(Enumerable.Repeat("Supplied registered uninstaller path and arguments · cần xác nhận.\n", 100)); pages.SetText(source);
            for (var turn = 0; turn < 4; turn++) { view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout(); }
            var body = (TextBlock)view.FindName("LaunchBody");
            Assert.IsTrue(body.ActualHeight >= 20 && body.ActualWidth >= 40);
            Assert.IsTrue(pages.HasNext); var joined = new StringBuilder();
            do
            {
                joined.Append(pages.Page);
                var measured = new TextBlock { Text = pages.Page, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, LineHeight = 20, TextWrapping = TextWrapping.Wrap };
                measured.Measure(new Size(body.ActualWidth, double.PositiveInfinity));
                Assert.IsTrue(measured.DesiredSize.Height <= body.ActualHeight + 1, "Consent text must not overflow its review pane.");
                if (!pages.HasNext) { break; } pages.Move(1);
            } while (true);
            Assert.AreEqual(source, joined.ToString());
            var bounds = overlay.TransformToAncestor(view).TransformBounds(new Rect(overlay.RenderSize));
            Assert.IsTrue(bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= size.Width + 1 && bounds.Bottom <= size.Height + 1);
        }
    }

    [STATestMethod]
    public void UninstallerMainHasNoPermanentResidueTabAndPostUninstallStepsFitTheFrame()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        foreach (var size in Frames)
        {
            using var model = new MaintenanceViewModel(); var view = new UninstallerView(model, _ => false);
            Assert.IsNull(view.FindName("ResidueChoice"));
            Assert.AreEqual(Visibility.Collapsed, ((Border)view.FindName("ResiduePane")).Visibility);
            for (var step = 0; step < 4; step++)
            {
                view.OpenPostUninstall(); Invoke(view, "SetWizardStep", step);
                for (var turn = 0; turn < 3; turn++) { view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout(); Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ContextIdle); }
                var next = (Button)view.FindName("WizardNext"); var pane = (Border)view.FindName("ResiduePane");
                var bounds = pane.TransformToAncestor(view).TransformBounds(new Rect(pane.RenderSize));
                Assert.IsTrue(bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= size.Width + 1 && bounds.Bottom <= size.Height + 1);
                if (next.Visibility == Visibility.Visible) { var button = next.TransformToAncestor(view).TransformBounds(new Rect(next.RenderSize)); Assert.IsTrue(button.Bottom <= size.Height + 1 && button.Right <= size.Width + 1); }
                if (step is 1 or 2) { var height = ((TreeView)view.FindName(step == 1 ? "RegistryTable" : "UninstallerViewTable2")).ActualHeight; Assert.IsTrue(height >= 50, $"Small frames must retain a usable residue tree area: {size}, step {step}, tree {height}px."); }
                Assert.IsTrue(VirtualizingPanel.GetIsVirtualizing((TreeView)view.FindName("UninstallerViewTable2")), "Residue tree realizes bounded pages, never WPF-sorts the complete disk index.");
            }
        }
    }

    [STATestMethod]
    public void UninstallerHidesCrossModuleShortcutsAndKeepsOneLocalRecoveryAction()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var host = new DeepStorageView(model);
        host.ShowTool(1); host.Measure(new Size(1100, 700)); host.Arrange(new Rect(new Size(1100, 700))); host.UpdateLayout();
        Assert.AreEqual(Visibility.Collapsed, ((WrapPanel)host.FindName("ExpertHeaderActions")).Visibility);
        var view = (UninstallerView)((ContentControl)host.FindName("UninstallerHost")).Content;
        var recovery = (Button)view.FindName("RecoveryButton"); Assert.AreEqual("Khôi phục", recovery.Content);
        var list = (Border)view.FindName("AppListPanel");
        Assert.IsTrue(list.TransformToAncestor(view).TransformBounds(new Rect(list.RenderSize)).Top <= 1, "Do not reserve an empty toolbar row above the application list.");
        Assert.AreEqual(Visibility.Collapsed, ((System.Windows.Controls.Primitives.Popup)view.FindName("RecoveryPopup")).IsOpen ? Visibility.Visible : Visibility.Collapsed);
    }

    [STATestMethod]
    public void UninstallerSuppliedDataRendersMainAndPostUninstallWithoutLaunchingAnApplication()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var view = new UninstallerView(model, _ => false);
        var theme = XDocument.Load(System.IO.Path.Combine(ConfigurationValidationTests.FindRoot(), "src/Nexalyt.Desktop/Themes/Dashboard.xaml"));
        view.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(theme.ToString()));
        var apps = new[] { new InstalledApplication("Owned Trial Desktop", "1.0", "Owned Validation", "Desktop") { EntryId = "Owned-supplied" }, new InstalledApplication("Owned Editor", "2.1", "Owned Validation", "Desktop") { EntryId = "Owned-editor" } };
        typeof(MaintenanceViewModel).GetField("_uninstallPage", PrivateInstance)!.SetValue(model, apps); model.UninstallSelected = apps[0];
        view.DataContext = null; view.DataContext = model;
        var files = new[] { new StorageEntry(@"C:\OwnedProduct\settings.json", false, 1024, DateTimeOffset.UnixEpoch, new("Review", "Supplied before/after match", true)), new StorageEntry(@"C:\OwnedProduct\Cache\images.dat", false, 1048576, DateTimeOffset.UnixEpoch, new("Review", "Supplied before/after match", true)), new StorageEntry(@"C:\OwnedProduct\private.key", false, 512, DateTimeOffset.UnixEpoch, new("Protected", "Credential kept", false)) };
        var reg = new RegistryResidue(new AppRegistration("Owned Registry", @"C:\OwnedProduct\missing.exe") { DeepKey = @"Software\OwnedProduct", ValueName = "Executable" }, true, "Supplied reference");
        typeof(MaintenanceViewModel).GetField("_uninstallBaseline", PrivateInstance)!.SetValue(model, new UninstallBaseline(apps[0] with { InstallLocation = @"C:\OwnedProduct" }, DateTimeOffset.UtcNow, null, [reg.Registration], "Supplied fixture only"));
        typeof(MaintenanceViewModel).GetField("_uninstallReview", PrivateInstance)!.SetValue(model, new UninstallReview(true, true, true, null, files, [reg], "Supplied fixture only"));
        typeof(MaintenanceViewModel).GetField("_uninstallReviewedAt", PrivateInstance)!.SetValue(model, DateTimeOffset.UtcNow);
        typeof(MaintenanceViewModel).GetField("<UninstallFilePage>k__BackingField", PrivateInstance)!.SetValue(model, files); model.BuildUninstallFileTree();
        view.DataContext = null; view.DataContext = model;
        var folder = System.IO.Path.Combine(ConfigurationValidationTests.FindRoot(), "artifacts/uninstaller-revo-workspace-20261209/render-" + Guid.NewGuid().ToString("N")); System.IO.Directory.CreateDirectory(folder);
        foreach (var width in new[] { 425, 680, 1100 })
        {
            foreach (var step in new[] { -1, 0, 1, 2, 3 })
            {
                if (step >= 0) { view.OpenPostUninstall(); Invoke(view, "SetWizardStep", step); }
                else { ((Border)view.FindName("ResiduePane")).Visibility = Visibility.Collapsed; }
                var height = width == 425 ? 317 : 700; var size = new Size(width, height);
                for (var turn = 0; turn < 3; turn++) { view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout(); Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ContextIdle); }
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(view);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using var output = new System.IO.FileStream(System.IO.Path.Combine(folder, $"layout-{width}-{step}.png"), System.IO.FileMode.Create); encoder.Save(output);
                var list = (DataGrid)view.FindName("UninstallerViewTable1"); Assert.IsTrue(list.EnableRowVirtualization && list.EnableColumnVirtualization && !list.CanUserSortColumns);
            }
        }
    }

    [STATestMethod]
    public void MaintenanceNavigationIsConsistentLocalizedAndFitsWithoutRunningTasks()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); var language = UiText.Instance.Language;
        try
        {
            foreach (var selectedLanguage in new[] { "vi", "en" })
            {
                UiText.SetLanguage(selectedLanguage);
                using var model = new MaintenanceViewModel(); SupplyApplications(model); var view = CreateView(model);
                var selector = Named<ListBox>(view, "WideSections"); var compact = Named<ComboBox>(view, "CompactSections");
                foreach (var size in new[] { Frames[0], new Size(760, 480), Frames[^1] })
                {
                    Arrange(view, size);
                    for (var section = 0; section < 3; section++)
                    {
                        if (size.Width < 760) { compact.SelectedIndex = section; } else { selector.SelectedIndex = section; }
                        Arrange(view, size);
                        // The offscreen fixture has no Loaded event; apply the shell's
                        // localization explicitly before measuring visible labels.
                        foreach (var element in Descendants(view).OfType<FrameworkElement>().Where(element => Presented(element, view)).ToArray()) { UiText.Localize(element); }
                        view.UpdateLayout();
                        Assert.AreEqual(section, Named<TabControl>(view, "Sections").SelectedIndex);
                        Assert.AreEqual(section, selector.SelectedIndex); Assert.AreEqual(section, compact.SelectedIndex);
                        AssertFits(view, $"shared maintenance {selectedLanguage}, section={section}, {size}");
                        if (size.Width < 760) { Assert.AreEqual(Visibility.Collapsed, Named<Border>(view, "MaintenanceNavigation").Visibility); continue; }
                        var rows = Descendants(selector).OfType<ListBoxItem>().ToArray(); Assert.AreEqual(3, rows.Length);
                        Assert.IsTrue(rows[section].IsSelected);
                        var frame = Descendants(rows[section]).OfType<Border>().Single(border => border.Name == "Frame");
                        Assert.IsInstanceOfType<LinearGradientBrush>(frame.BorderBrush);
                        Assert.AreEqual(7, ((LinearGradientBrush)frame.BorderBrush).GradientStops.Count);
                        Assert.AreEqual(rows[0].ActualWidth, rows[2].ActualWidth, 1);
                        var glyphs = Descendants(selector).OfType<System.Windows.Shapes.Path>().Where(path => path.Name == "SectionGlyph").Select(path => path.Data.ToString(CultureInfo.InvariantCulture)).ToArray();
                        Assert.AreEqual(3, glyphs.Distinct().Count(), "Section icons must survive both UI languages.");
                        foreach (var label in Descendants(selector).OfType<TextBlock>())
                        {
                            Assert.IsFalse(string.IsNullOrWhiteSpace(label.Text));
                            var needed = new FormattedText(label.Text, CultureInfo.CurrentUICulture, label.FlowDirection,
                                new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch), label.FontSize, label.Foreground, VisualTreeHelper.GetDpi(label).PixelsPerDip).WidthIncludingTrailingWhitespace;
                            Assert.IsTrue(label.ActualWidth + 1 >= needed, "Section label must fit without an ellipsis: " + label.Text);
                        }
                        CollectionAssert.AreEqual(new[] { UiText.Translate("Dọn dẹp"), UiText.Translate("Khởi động"), UiText.Translate("Làm mới Windows") },
                            Descendants(selector).OfType<TextBlock>().Select(label => label.Text).ToArray());
                        if (size != Frames[^1]) { continue; }
                        // Supplied-data offscreen rendering; no desktop capture, Window.Show or input automation.
                        var visual = new DrawingVisual();
                        using (var drawing = visual.RenderOpen())
                        { drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(11, 18, 30)), null, new Rect(size)); drawing.DrawRectangle(new VisualBrush(view), null, new Rect(size)); }
                        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
                        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                        var folder = System.IO.Path.Combine(ConfigurationValidationTests.FindRoot(), "artifacts", "maintenance-spectrum-ui"); System.IO.Directory.CreateDirectory(folder);
                        using var output = new System.IO.FileStream(System.IO.Path.Combine(folder, selectedLanguage + "-section-" + section + "-" + Guid.NewGuid().ToString("N") + ".png"), System.IO.FileMode.CreateNew);
                        encoder.Save(output);
                    }
                }
            }
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void ApplicationRowsRetainReadableBackgroundsAndSelectionWithoutShellTheme()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); SupplyApplications(model);
        var view = new MaintenanceView(model); Named<TabControl>(view, "Sections").SelectedIndex = 1;
        Arrange(view, Frames[^1]);
        var grid = Named<ListBox>(view, "StartupCards");
        var rows = Descendants(grid).OfType<ListBoxItem>().ToArray(); Assert.IsTrue(rows.Length >= 2);
        foreach (var row in rows)
        {
            Assert.IsInstanceOfType<SolidColorBrush>(row.Background);
            Assert.AreEqual(Color.FromRgb(17, 31, 48), ((SolidColorBrush)row.Background).Color, "System white must never leak into startup rows.");

        }
        grid.SelectedItem = grid.Items[0]; Arrange(view, Frames[^1]);
        Assert.IsTrue(rows[0].IsSelected);
        var selectedFrame = Descendants(rows[0]).OfType<Border>().Single(border => border.Name == "Frame");
        Assert.AreEqual(Color.FromRgb(32, 59, 81), ((SolidColorBrush)selectedFrame.Background).Color);
        var selectionMark = Descendants(rows[0]).OfType<Border>().Single(border => border.Name == "SelectionMark");
        Assert.AreEqual(Color.FromRgb(128, 207, 255), ((SolidColorBrush)selectionMark.BorderBrush).Color);
    }

    [STATestMethod]
    public void StartupActionsFollowVisibleSelectionAndFitBothLanguages()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); var language = UiText.Instance.Language;
        try
        {
            foreach (var selectedLanguage in new[] { "vi", "en" })
            {
                UiText.SetLanguage(selectedLanguage);
                foreach (var frame in Frames)
                {
                    using var model = new MaintenanceViewModel(); SupplyApplications(model); var view = CreateView(model);
                    Named<TabControl>(view, "Sections").SelectedIndex = 1; Arrange(view, frame);
                    Assert.IsNull(view.FindName("AppsMode")); Assert.IsNull(view.FindName("InstalledAppCards")); Assert.IsNull(view.FindName("AppUninstall"));
                    Assert.AreEqual(12, Named<ComboBox>(view, "StartupSources").Items.Count);
                    Assert.IsInstanceOfType<System.Windows.Shapes.Path>(Named<Button>(view, "AppsReload").Content);
                    for (var mode = 0; mode < 2; mode++)
                    {
                        Named<ComboBox>(view, "StartupSources").SelectedIndex = mode; Arrange(view, frame);
                        foreach (var control in Descendants(view).OfType<FrameworkElement>().ToArray()) { UiText.Localize(control); }
                        view.Measure(frame); view.Arrange(new Rect(frame)); view.UpdateLayout();
                        AssertFits(view, $"{selectedLanguage} application mode={mode} {frame}");
                    }
                    var grid = Named<ListBox>(view, "StartupCards");
                    Assert.AreEqual(4, Named<ComboBox>(view, "AppsSort").Items.Count);
                    Named<ComboBox>(view, "AppsSort").SelectedIndex = 1; Arrange(view, frame);
                    Assert.AreEqual("Synthetic startup 56", ((StartupItem)grid.Items[0]).Name, "Descending sort must include the entire inventory before paging.");
                    Assert.IsNull(model.SelectedStartup);
                    grid.SelectedItem = grid.Items[0]; Arrange(view, frame);
                    Assert.IsNotNull(model.SelectedStartup);
                    Named<TextBox>(view, "AppsSearch").Text = "No supplied item matches this"; Arrange(view, frame);
                    Assert.IsNull(model.SelectedStartup); Assert.IsFalse(Named<Button>(view, "StartupChange").IsEnabled);
                    Assert.AreEqual(0, grid.Items.Count); AssertFits(view, $"{selectedLanguage} empty filter {frame}");
                }
            }
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void ThreeSectionsAndManualToolsKeepActionsAndVisibleDataInsideFramesWithoutScroll()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        foreach (var frame in Frames)
        {
            using var model = new MaintenanceViewModel(); SupplyApplications(model); var view = CreateView(model);
            var sections = Named<TabControl>(view, "Sections");
            foreach (var busy in new[] { false, true })
            {
                Invoke(model, "SetBusy", busy);
                for (var section = 0; section < 3; section++)
                {
                    sections.SelectedIndex = section; Arrange(view, frame);
                    AssertFits(view, $"{frame}, busy={busy}, section={section}");
                    if (section == 1)
                    { Arrange(view, frame);
                        AssertFits(view, $"{frame}, busy={busy}, installed apps");
                    }
                }
                Invoke(model, "SetBusy", false);
                Invoke(view, "ShowManualWindows", view, new RoutedEventArgs()); Arrange(view, frame);
                Invoke(model, "SetBusy", busy); Arrange(view, frame);
                AssertFits(view, $"{frame}, manual Windows tools, busy={busy}");
                Invoke(view, "CloseManualWindows", view, new RoutedEventArgs());
            }
        }
    }

    [STATestMethod]
    public void CleanupAndApplicationPagingReachesAllItemsAndPreservesCheckedCleanupChoice()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); SupplyApplications(model); var view = CreateView(model); var size = Frames[0];
        var row = model.CleanupGroups[0]; row.Ready = true; row.State = "Có thể xem trước"; row.Refresh();
        Arrange(view, size);
        var list = Named<ListBox>(view, "CleanupGroupList");
        var checkbox = Descendants(list).OfType<CheckBox>().Single(check => ReferenceEquals(check.DataContext, row));
        checkbox.IsChecked = true; Arrange(view, size); Assert.IsTrue(row.Selected);
        var seenGroups = new HashSet<CleanupGroup>();
        do
        {
            foreach (var item in list.Items.Cast<CleanupGroup>()) { seenGroups.Add(item); }
            var next = Named<Button>(view, "CleanupPageNext"); if (!next.IsEnabled) { break; }
            var previousItems = list.Items.Cast<CleanupGroup>().ToArray(); Click(next); Arrange(view, size);
            Assert.IsFalse(list.Items.Cast<CleanupGroup>().SequenceEqual(previousItems), "Next cleanup page did not change visible groups.");
            Assert.IsTrue(row.Selected, "Paging revoked a user's checked cleanup choice."); AssertFits(view, "cleanup page");
        } while (seenGroups.Count < model.CleanupGroups.Count);
        Assert.AreEqual(model.CleanupGroups.Count, seenGroups.Count);
        while (Named<Button>(view, "CleanupPageBack").IsEnabled) { Click(Named<Button>(view, "CleanupPageBack")); Arrange(view, size); }
        Assert.IsTrue(Descendants(list).OfType<CheckBox>().Single(check => ReferenceEquals(check.DataContext, row)).IsChecked);

        Named<TabControl>(view, "Sections").SelectedIndex = 1; Arrange(view, size);
        for (var mode = 0; mode < 2; mode++)
        {
            Named<ComboBox>(view, "StartupSources").SelectedIndex = mode; Arrange(view, size);
            var grid = Named<ListBox>(view, "StartupCards");
            var total = model.StartupItems.Count; var seen = new HashSet<object>();
            for (var page = 0; page < total; page++)
            {
                foreach (var item in grid.Items) { Assert.IsTrue(seen.Add(item), "An application appeared on overlapping pages."); }
                AssertFits(view, $"application mode={mode}, page={page}");
                var next = Named<Button>(view, "AppsPageNext"); if (!next.IsEnabled) { break; }
                Click(next); Arrange(view, size);
            }
            Assert.AreEqual(total, seen.Count, "Some supplied applications could not be reached without scrolling.");
        }
        Named<TextBox>(view, "AppsSearch").Text = "Synthetic startup 56"; Arrange(view, size);
        var filtered = Named<ListBox>(view, "StartupCards"); Assert.AreEqual(1, filtered.Items.Count);
        Assert.AreEqual("Synthetic startup 56", ((StartupItem)filtered.Items[0]).Name);
        Assert.IsFalse(Named<Button>(view, "AppsPageNext").IsEnabled); Assert.AreEqual(57, model.StartupItems.Count);
    }

    [STATestMethod]
    public void CleanupInspectionFollowsTheVisiblePageWithoutRevokingCheckedGroups()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var view = CreateView(model); var size = Frames[0];
        var checkedGroup = model.CleanupGroups[0]; checkedGroup.Ready = true; checkedGroup.Refresh(); Arrange(view, size);
        var list = Named<ListBox>(view, "CleanupGroupList");
        Descendants(list).OfType<CheckBox>().Single(check => ReferenceEquals(check.DataContext, checkedGroup)).IsChecked = true;
        Arrange(view, size); Assert.IsTrue(checkedGroup.Selected);
        var pages = 0;
        do
        {
            Assert.IsTrue(++pages <= model.CleanupGroups.Count);
            Assert.IsTrue(list.Items.Cast<CleanupGroup>().Contains(model.CleanupSelected), "The inspected group must belong to the currently visible page.");
            Assert.AreSame(model.CleanupSelected, list.SelectedItem);
            Assert.IsTrue(checkedGroup.Selected, "Inspecting another page must not uncheck an approved group.");
            AssertFits(view, "visible inspected cleanup page " + pages);
            var next = Named<Button>(view, "CleanupPageNext"); if (!next.IsEnabled) { break; }
            var before = model.CleanupSelected; Click(next); Arrange(view, size);
            Assert.AreNotSame(before, model.CleanupSelected);
        } while (true);
        Assert.IsTrue(pages > 1, "The compact fixture must exercise more than one group page.");
        while (Named<Button>(view, "CleanupPageBack").IsEnabled) { Click(Named<Button>(view, "CleanupPageBack")); Arrange(view, size); }
        Assert.AreSame(checkedGroup, model.CleanupSelected); Assert.IsTrue(checkedGroup.Selected);
        Assert.IsTrue(Descendants(list).OfType<CheckBox>().Single(check => ReferenceEquals(check.DataContext, checkedGroup)).IsChecked);
    }

    [STATestMethod]
    public void EveryCleanupGroupAndItsScopeFitsPagedNarrowAndWideFramesInBothLanguages()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        try
        {
            foreach (var locale in new[] { "vi", "en" })
            {
              foreach (var size in Frames)
              {
                UiText.SetLanguage(locale);
                using var model = new MaintenanceViewModel();
                foreach (var row in model.CleanupGroups)
                {
                    row.Ready = true;
                    row.State = row.Kind is CleanupKind.Components or CleanupKind.Delivery
                        ? "Đủ điều kiện dọn · chưa rõ dung lượng" : "Có thể xem trước · một phần";
                    row.Bytes = row.Kind is CleanupKind.Components or CleanupKind.Delivery ? null : 2345678901L;
                    row.Refresh();
                }
                var checkedGroup = model.CleanupGroups[0]; checkedGroup.Selected = true;
                var view = CreateView(model); Arrange(view, size);
                var list = Named<ListBox>(view, "CleanupGroupList");
                var initialVisibleCount = list.Items.Count;
                if (size.Width >= 1100 && size.Height >= 700) { Assert.AreEqual(model.CleanupGroups.Count, initialVisibleCount, "Use the available frame for all cleanup groups before adding a page."); }
                var seen = new HashSet<CleanupGroup>(); var pages = 0;
                do
                {
                    var visible = list.Items.Cast<CleanupGroup>().ToArray();
                    Assert.IsTrue(visible.Length > 0);
                    foreach (var group in visible)
                    {
                        Assert.IsTrue(seen.Add(group), "A cleanup group appeared on overlapping pages.");
                        list.SetCurrentValue(Selector.SelectedItemProperty, group); Arrange(view, size);
                        // Exercise real translated copy without showing a Window or loading a profile.
                        foreach (var element in Descendants(view).OfType<FrameworkElement>().Where(element => Presented(element, view))) { UiText.Localize(element); }
                        Arrange(view, size);
                        Assert.AreSame(group, model.CleanupSelected);
                        Assert.IsTrue(checkedGroup.Selected, "Inspecting group details must not change cleanup consent.");
                        var container = (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(group);
                        Assert.IsTrue(Descendants(container).OfType<TextBlock>().Any(text => text.Text == UiText.Translate(group.Name)), "The group name was not presented in the selected language.");
                        AssertFits(view, $"cleanup group={group.Kind}, locale={locale}, frame={size}");
                    }
                    Assert.IsTrue(++pages <= model.CleanupGroups.Count);
                    var next = Named<Button>(view, "CleanupPageNext"); if (!next.IsEnabled) { break; }
                    Click(next); Arrange(view, size);
                } while (true);
                Assert.AreEqual(model.CleanupGroups.Count, seen.Count, "Every supported group must remain reachable without scrolling.");
                Assert.AreEqual(model.CleanupGroups.Count > initialVisibleCount, pages > 1,
                    "Pagination must follow the actual viewport capacity rather than a fixed group count.");
              }
            }
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void FileReviewPagesPreserveExclusionsAndGlobalCountsAcrossSearchResizeAndLanguages()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        try
        {
            foreach (var locale in new[] { "vi", "en" })
            {
                UiText.SetLanguage(locale);
                using var model = new MaintenanceViewModel(); var view = CreateView(model); Arrange(view, Frames[0]);
                var preview = CleanupWorkflowTests.SuppliedPreview(83);
                var review = (Task<CleanupPreview?>)Invoke(view, "ReviewCleanupFiles", preview)!;
                Assert.IsFalse(review.IsCompleted); Assert.IsFalse(Named<Grid>(view, "WorkSurface").IsEnabled);
                var list = Named<ListBox>(view, "FileReviewList"); var exclusions = new HashSet<string>(StringComparer.Ordinal);
                try
                {
                    foreach (var size in Frames)
                    {
                        Arrange(view, size);
                        // Real windows apply these same authored labels when loaded.
                        // Localize explicitly here to exercise both layouts without showing a Window.
                        foreach (var element in Descendants(view).OfType<FrameworkElement>().Where(element => Presented(element, view))) { UiText.Localize(element); }
                        Arrange(view, size);
                        var seen = new Dictionary<string, CleanupFileChoice>(StringComparer.Ordinal); var page = 0;
                        do
                        {
                            var visible = list.Items.Cast<CleanupFileChoice>().ToArray(); Assert.IsTrue(visible.Length > 0);
                            foreach (var item in Descendants(list).OfType<TextBlock>().Where(text => text.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path.Path == nameof(CleanupFileChoice.Size)))
                            { Assert.AreEqual(Color.FromRgb(185, 198, 219), ((SolidColorBrush)item.Foreground).Color, "File sizes must remain readable on the dark review background."); }
                            Assert.IsTrue(visible.Contains((CleanupFileChoice)list.SelectedItem), "File details must follow the current review page.");
                            if (exclusions.Count < 2)
                            {
                                var row = visible[0];
                                Descendants(list).OfType<CheckBox>().Single(check => ReferenceEquals(check.DataContext, row)).IsChecked = false;
                                exclusions.Add(row.Name); Arrange(view, size);
                            }
                            foreach (var row in visible)
                            {
                                Assert.IsTrue(seen.TryAdd(row.Name, row), "A file appeared on overlapping review pages.");
                                Assert.AreEqual(!exclusions.Contains(row.Name), row.Selected, "A file exclusion changed while paging or resizing.");
                            }
                            AssertFits(view, $"file review {locale}, {size}, page={page}");
                            Assert.IsTrue(++page <= 83); var next = Named<Button>(view, "FileReviewNext"); if (!next.IsEnabled) { break; }
                            Click(next); Arrange(view, size);
                        } while (true);
                        Assert.AreEqual(83, seen.Count, "Some preview targets could not be reached without scrolling."); Assert.IsTrue(page > 1);
                        Assert.AreEqual(83 - exclusions.Count, seen.Values.Count(row => row.Selected));
                        var search = Named<TextBox>(view, "FileReviewSearch"); search.Text = "supplied-082.data"; Arrange(view, size);
                        Assert.AreEqual(1, list.Items.Count); Assert.IsFalse(Named<Button>(view, "FileReviewNext").IsEnabled);
                        var searched = (CleanupFileChoice)list.Items[0]; Assert.AreEqual("supplied-082.data", searched.Name);
                        Assert.AreEqual(CleanupText.F("Chọn {0} / {1} tệp để xóa", 83 - exclusions.Count, 83), Named<TextBlock>(view, "FileReviewSummary").Text,
                            "Filtering must not substitute visible-row counts for the whole review selection.");
                        if (!exclusions.Contains(searched.Name))
                        {
                            Descendants(list).OfType<CheckBox>().Single(check => ReferenceEquals(check.DataContext, searched)).IsChecked = false;
                            exclusions.Add(searched.Name); Arrange(view, size);
                        }
                        Assert.IsFalse(searched.Selected); Assert.AreEqual(3, exclusions.Count);
                        Assert.AreEqual(CleanupText.F("Chọn {0} / {1} tệp để xóa", 80, 83), Named<TextBlock>(view, "FileReviewSummary").Text);
                        search.Text = ""; Arrange(view, size); Assert.IsFalse(Named<Button>(view, "FileReviewBack").IsEnabled);
                        foreach (var row in list.Items.Cast<CleanupFileChoice>()) { Assert.AreEqual(!exclusions.Contains(row.Name), row.Selected); }
                        AssertFits(view, $"cleared file filter {locale}, {size}");
                    }
                    Invoke(view, "CloseFileReview", view, new RoutedEventArgs());
                    Assert.IsTrue(review.IsCompleted); Assert.IsNull(review.GetAwaiter().GetResult());
                    Assert.AreEqual(Visibility.Collapsed, Named<Border>(view, "FileReviewOverlay").Visibility);
                    Assert.IsTrue(Named<Grid>(view, "WorkSurface").IsEnabled);
                    Assert.AreEqual(83, preview.Files.Sum(plan => plan.Targets.Count)); Assert.IsTrue(preview.Files.All(plan => plan.Used == 0));
                    Assert.IsFalse(model.IsWorking); Assert.IsFalse(model.HasCleanupResult); Assert.IsNull(model.Snapshot); Assert.IsEmpty(model.History);
                }
                finally { if (!review.IsCompleted) { Invoke(view, "CloseFileReview", view, new RoutedEventArgs()); } }
            }
        }
        finally { UiText.SetLanguage(language); }
    }

    private static readonly string ReaderText = string.Concat(Enumerable.Range(0, 140).Select(index =>
        $"{index:D3}: Tệp thử e\u0301, tiếng Việt, 😀 và gia đình 👨‍👩‍👧‍👦. Đường dẫn không khoảng trắng: {new string('z', 90)}\r\n"));

    private static void AssertTextFits(string page, double width, double height, double dpi = 1)
    {
        var measured = new TextBlock { Text = page, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, LineHeight = 20, TextWrapping = TextWrapping.Wrap };
        measured.Measure(new Size(width, double.PositiveInfinity));
        Assert.IsTrue(measured.DesiredSize.Height <= height + .01, $"Text page needs {measured.DesiredSize.Height}, but only {height} is available.");
    }

    [STATestMethod]
    public void TextPagesPreserveEveryUnicodeElementAndFitTheAvailableSpaceAfterResize()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var pager = new MaintenanceTextPages();
        // A long text element also exercises a page's bounded look-ahead boundary.
        var original = ReaderText + " 👩🏽‍💻 end";
        var boundaries = StringInfo.ParseCombiningCharacters(original).Append(original.Length).ToHashSet();
        foreach (var size in new[] { new Size(110, 80), new Size(390, 180), new Size(710, 410) })
        {
            pager.SetText(original); pager.Resize(size.Width, size.Height, 1); var result = new StringBuilder(); var pages = 0;
            do
            {
                var page = pager.Page; Assert.IsTrue(page.Length > 0, "A non-final empty page would prevent progress.");
                AssertTextFits(page, size.Width - 2, size.Height - 2); result.Append(page);
                Assert.IsTrue(boundaries.Contains(result.Length), "Paging split a Unicode text element.");
                Assert.IsTrue(++pages <= original.Length, "Text pagination failed to make progress.");
                if (!pager.HasNext) { break; } pager.Move(1);
            } while (true);
            Assert.AreEqual(original, result.ToString()); Assert.IsTrue(pages > 1);
            pager.Move(-1); Assert.IsTrue(pager.HasNext); pager.Resize(size.Width + 31, size.Height + 20, 1);
            Assert.AreEqual(0, pager.Index); Assert.IsFalse(pager.HasPrevious); Assert.IsTrue(original.StartsWith(pager.Page, StringComparison.Ordinal));
        }
    }

    [STATestMethod]
    public void PathologicalUnicodeHasLosslessDisplayEncodingAndRetainsOriginalCopySource()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var original = "fixture: e" + new string('\u0301', 900) + " tail";
        var pager = new MaintenanceTextPages(); pager.SetText(original); pager.Resize(390, 180, 1);
        Assert.AreEqual(original, pager.Source); Assert.IsTrue(pager.EncodedUnicode);
        var cell = new MaintenanceValueText().Convert(original, typeof(string), null!, CultureInfo.InvariantCulture);
        StringAssert.Contains((string)cell, "\\u0301");
        StringAssert.Contains(pager.DisplayText, "\\u0301");
        var encoded = new StringBuilder(); var count = 0;
        do { AssertTextFits(pager.Page, 388, 178); encoded.Append(pager.Page); Assert.IsTrue(++count < 1000); if (!pager.HasNext) { break; } pager.Move(1); } while (true);
        Assert.AreEqual(pager.DisplayText, encoded.ToString());
        pager.SetText("Tiếng Việt 😀 e\u0301"); Assert.IsFalse(pager.EncodedUnicode); Assert.AreEqual(pager.Source, pager.DisplayText);
    }

    [STATestMethod]
    public void InFrameReaderPagesAllTextAndCancelReturnsFalseWithoutExecutingAnything()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var view = CreateView(model); Arrange(view, Frames[0]);
        var review = (Task<bool>)Invoke(view, "ReadInFrame", "Synthetic review", ReaderText, "Confirm synthetic scope", true, null)!;
        Assert.IsFalse(review.IsCompleted); Arrange(view, Frames[0]);
        Assert.AreEqual(Visibility.Visible, Named<Border>(view, "ReviewOverlay").Visibility);
        Assert.IsFalse(Named<Button>(view, "ReviewAccept").IsEnabled);
        foreach (var size in new[] { Frames[0], Frames[1], Frames[2] })
        {
            Arrange(view, size); var result = new StringBuilder(); var visited = 0;
            do
            {
                var text = Named<TextBlock>(view, "ReviewPageText"); var host = Named<Border>(view, "ReviewPageHost");
                AssertTextFits(text.Text, host.ActualWidth, host.ActualHeight, VisualTreeHelper.GetDpi(text).PixelsPerDip);
                result.Append(text.Text); AssertFits(view, "in-frame review " + size);
                Assert.IsTrue(++visited < ReaderText.Length, "Reader failed to advance.");
                var next = Named<Button>(view, "ReviewNext"); if (!next.IsEnabled) { break; } Click(next); Arrange(view, size);
            } while (true);
            Assert.AreEqual(ReaderText, result.ToString());
        }
        Invoke(view, "CloseReview", view, new RoutedEventArgs());
        Assert.IsTrue(review.IsCompleted); Assert.IsFalse(review.GetAwaiter().GetResult()); Assert.AreEqual(Visibility.Collapsed, Named<Border>(view, "ReviewOverlay").Visibility);
        Assert.IsTrue(Named<Grid>(view, "WorkSurface").IsEnabled); Assert.IsFalse(model.HasCleanupResult); Assert.IsFalse(model.IsWorking);
    }

    [STATestMethod]
    public void CustomSectionPresentationRetainsAccessibleSelectedContent()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var view = CreateView(model); Arrange(view, Frames[^1]);
        var sections = Named<TabControl>(view, "Sections");
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(sections)!;
        var items = peer.GetChildren(); Assert.IsNotNull(items); Assert.AreEqual(3, items.Count);
        var selected = items.Single(p => p.GetName() == "Dọn dẹp");
        var content = selected.GetChildren(); Assert.IsNotNull(content);
        Assert.IsTrue(content.Any(p => p.GetName() == "Quét"), "The selected section must expose its real controls to assistive tools.");
    }

    [STATestMethod]
    public void LeavingDuringFileDetailsReleasesBothReviewsAndDoesNotLockThePage()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var view = CreateView(model); Arrange(view, Frames[0]);
        var pending = (Task<CleanupPreview?>)Invoke(view, "ReviewCleanupFiles", CleanupWorkflowTests.SuppliedPreview(2))!;
        Arrange(view, Frames[0]); var list = Named<ListBox>(view, "FileReviewList"); list.SelectedIndex = 0;
        Invoke(view, "FileReviewDetails", view, new RoutedEventArgs()); Arrange(view, Frames[0]);
        Assert.AreEqual(Visibility.Visible, Named<Border>(view, "ReviewOverlay").Visibility);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        Arrange(view, Frames[0]);
        Assert.IsTrue(pending.IsCompleted); Assert.IsNull(pending.Result);
        Assert.IsTrue(Named<Grid>(view, "WorkSurface").IsEnabled);
        Assert.AreEqual(Visibility.Collapsed, Named<Border>(view, "FileReviewOverlay").Visibility);
        var reopened = (Task<CleanupPreview?>)Invoke(view, "ReviewCleanupFiles", CleanupWorkflowTests.SuppliedPreview(2))!;
        Arrange(view, Frames[0]); Invoke(view, "CloseFileReview", view, new RoutedEventArgs());
        Assert.IsTrue(reopened.IsCompleted); Assert.IsNull(reopened.Result); Assert.IsTrue(Named<Grid>(view, "WorkSurface").IsEnabled);
    }

    [STATestMethod]
    public void ConfigurationAndManualRepairOverlaysKeepAllControlsAndWarningsInsideFrame()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        foreach (var size in Frames)
        {
            using var model = new MaintenanceViewModel(); var view = CreateView(model); Arrange(view, size);
            foreach (var preset in new[] { 0, 3 })
            {
                model.AutoPreset = preset;
                Invoke(view, "OpenConfiguration", view, new RoutedEventArgs());
                var pages = Named<TabControl>(view, "ConfigPages");
                do
                {
                    Arrange(view, size); AssertFits(view, $"configuration preset={preset}, page={pages.SelectedIndex}, {size}");
                    if (!Named<Button>(view, "ConfigNext").IsEnabled) { break; }
                    Click(Named<Button>(view, "ConfigNext"));
                } while (true);
                Invoke(view, "CloseConfiguration", view, new RoutedEventArgs());
            }
            Invoke(view, "OpenRepairTools", view, new RoutedEventArgs()); Arrange(view, size);
            AssertFits(view, "manual repair tools " + size);
            Invoke(view, "CloseRepairTools", view, new RoutedEventArgs());
        }
    }

    [STATestMethod]
    public void OptimizationPaginatesEveryDistinctStepAndKeepsCurrentFailureVisible()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        try
        {
            foreach (var locale in new[] { "vi", "en" })
            {
            foreach (var size in Frames)
            {
                UiText.SetLanguage(locale);
                using var model = new MaintenanceViewModel();
                var supplied = new[] { "Kiểm tra", "Chọn tác vụ", "Dọn Temp", "Cấu hình hiệu năng", "Kiểm tra Windows", "Kết quả & lịch sử" };
                model.AutoSteps.Clear();
                for (var index = 0; index < supplied.Length; index++) { model.AutoSteps.Add(new(index, supplied[index], index == 4 ? "Failed" : "Completed", "supplied step")); }
                typeof(MaintenanceViewModel).GetProperty(nameof(model.AutoStatus))!.SetValue(model, "Chưa hoàn tất/xác minh. Xem lịch sử trước khi chạy lại.");
                var view = CreateView(model); Invoke(view, "OpenSavedMaintenance", view, new RoutedEventArgs()); Arrange(view, size);
                foreach (var element in Descendants(view).OfType<FrameworkElement>().Where(element => Presented(element, view))) { UiText.Localize(element); }
                Arrange(view, size);
                Assert.IsFalse(string.IsNullOrWhiteSpace(Named<TextBlock>(view, "RefreshStatus").Text));
                Assert.IsTrue(Named<TextBlock>(view, "RefreshStatus").Visibility == Visibility.Visible);
                var titles = new HashSet<string>();
                do
                {
                    foreach (var step in Named<ItemsControl>(view, "RefreshSteps").Items.Cast<AutoStep>()) { titles.Add(step.Title); }
                    AssertFits(view, $"optimization {locale}, {size}");
                    if (!Named<Button>(view, "RefreshNext").IsEnabled) { break; }
                    Click(Named<Button>(view, "RefreshNext")); Arrange(view, size);
                } while (true);
                CollectionAssert.AreEquivalent(supplied, titles.ToArray());
                Assert.IsTrue(Named<Button>(view, "RefreshRunSuggested").Visibility == Visibility.Visible);
                Assert.IsTrue(Named<Button>(view, "RefreshRunSaved").Visibility == Visibility.Visible);
                Assert.IsFalse(Named<Button>(view, "RefreshRunSaved").IsEnabled, "An unverified saved scope cannot run.");
            }
            }
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void ConfigurationSkipsInapplicableAdvancedPagesAndReviewsUnsavedChoices()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var view = CreateView(model); Arrange(view, Frames[0]);
        foreach (var preset in new[] { 0, 3 })
        {
            model.AutoPreset = preset; Invoke(view, "OpenConfiguration", Named<Button>(view, "RefreshConfigure"), new RoutedEventArgs());
            var pages = Named<TabControl>(view, "ConfigPages"); var visited = new List<int>();
            do
            {
                visited.Add(pages.SelectedIndex);
                if (!Named<Button>(view, "ConfigNext").IsEnabled) { break; }
                Click(Named<Button>(view, "ConfigNext")); Arrange(view, Frames[0]);
            } while (true);
            CollectionAssert.AreEqual(preset == 0 ? BasicConfigPages : AdvancedConfigPages, visited.ToArray());
            Invoke(view, "CloseConfiguration", view, new RoutedEventArgs());
        }
        model.AutoAllowTemp = true;
        Invoke(view, "ReviewConfigScope", view, new RoutedEventArgs()); Arrange(view, Frames[0]);
        var reader = (MaintenanceTextPages)typeof(MaintenanceView).GetField("_reader", PrivateInstance)!.GetValue(view)!;
        StringAssert.Contains(reader.Source, ".tmp/.temp");
        Assert.IsFalse(reader.Source == model.AutoProfileSummary, "A dirty draft must show actual choices rather than the save-first placeholder.");
        Invoke(view, "FinishReview", false);
    }
}

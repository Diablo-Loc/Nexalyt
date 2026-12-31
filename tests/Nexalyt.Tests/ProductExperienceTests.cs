using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Windows.Controls;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry;
namespace Nexalyt.Tests;
[TestClass]
[DoNotParallelize] // These WPF fixtures share dispatcher/resource and localization state.
public sealed class ProductExperienceTests
{
    private static void SetMaintenanceBusy(MaintenanceViewModel model, bool value) =>
        typeof(MaintenanceViewModel).GetMethod("SetBusy", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(model, [value]);

    [STATestMethod]
    public void CloseDialogDefaultsToWaitAndExplainsStopWithoutShowingAnyWindow()
    {
        using var context = new FixtureDispatcherContext();
        var dialog = ProductMessage.CreateCloseDialog(null);
        var panel = (StackPanel)dialog.Content;
        var selector = panel.Children.OfType<ComboBox>().Single();
        var description = panel.Children.OfType<TextBlock>().Single(item => item.Name == "CloseDescription");
        Assert.HasCount(2, selector.Items);
        Assert.AreEqual(0, selector.SelectedIndex);
        Assert.AreEqual(ProductCloseChoice.Wait, dialog.Tag);
        selector.SelectedIndex = 1;
        Assert.AreEqual(ProductCloseChoice.StopAndClose, dialog.Tag);
        StringAssert.Contains(description.Text, "kết thúc an toàn");
        dialog.Measure(new System.Windows.Size(360, 650));
        dialog.Arrange(new System.Windows.Rect(0, 0, 360, 650));
        Assert.IsFalse(dialog.IsVisible, "The fixture must never open a dialog on the user's desktop.");
        dialog.Close();
    }

    [STATestMethod]
    public void KeepOpenCancelsTheWaitForBusyWinUtilWithoutStoppingItsWork()
    {
        using var context = new FixtureDispatcherContext();
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        var window = new MainWindow(model);
        var maintenance = (MaintenanceViewModel)window.MaintenanceState;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = maintenance.RunEmbeddedWinUtilAsync(() => done.Task);
        var commands = 0;
        maintenance.WinUtilCloseRequest = (stop, _) => { Assert.IsFalse(stop); commands++; return Task.FromResult(0); };
        var waiting = window.RequestMaintenanceCloseAsync();
        Assert.IsTrue(window.WaitingForMaintenanceClose);
        Assert.AreEqual(1, commands);
        window.CancelMaintenanceClose(); PumpFixtureTask(waiting);
        Assert.IsFalse(window.WaitingForMaintenanceClose);
        Assert.IsTrue(maintenance.IsWorking);
        done.SetResult(); PumpFixtureTask(run);
        CloseFixtureWindow(window); PumpFixtureTask(model.DisposeAsync().AsTask());
    }

    [STATestMethod]
    [DoNotParallelize]
    public void CancellingPendingCloseKeepsMaintenanceAndWindowUsable()
    {
        using var context = new FixtureDispatcherContext();
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        var window = new MainWindow(model);
        var maintenance = (MaintenanceViewModel)window.MaintenanceState;
        SetMaintenanceBusy(maintenance, true); // Owned non-cancellable operation, no Windows servicing.
        var waiting = window.RequestMaintenanceCloseAsync();
        Assert.IsTrue(window.WaitingForMaintenanceClose); Assert.IsFalse(waiting.IsCompleted);
        Assert.IsTrue(window.IsEnabled);
        window.CancelMaintenanceClose(); PumpFixtureTask(waiting);
        Assert.IsFalse(window.WaitingForMaintenanceClose);
        SetMaintenanceBusy(maintenance, false);
        Assert.IsTrue(maintenance.CanManage, "Cancelling close must not permanently cancel the maintenance lifetime.");
        PumpFixtureTask(maintenance.LoadDeepDrivesAsync(() => [new("Z:\\", "Owned drive", 100, 50)]));
        Assert.HasCount(1, maintenance.DeepDrives);
        CloseFixtureWindow(window);
        PumpFixtureTask(model.DisposeAsync().AsTask());
    }

    [STATestMethod]
    [DoNotParallelize]
    public void PendingCloseWaitsForOwnedOperationBeforeTerminalShutdown()
    {
        using var context = new FixtureDispatcherContext();
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        var window = new MainWindow(model);
        var maintenance = (MaintenanceViewModel)window.MaintenanceState;
        var closed = false; window.Closed += (_, _) => closed = true;
        SetMaintenanceBusy(maintenance, true);
        var waiting = window.RequestMaintenanceCloseAsync();
        Assert.IsFalse(closed); Assert.IsFalse(waiting.IsCompleted);
        SetMaintenanceBusy(maintenance, false); PumpFixtureTask(waiting);
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) => frame.Continue = false;
        window.Closed += (_, _) => frame.Continue = false;
        timer.Start(); if (!closed) { System.Windows.Threading.Dispatcher.PushFrame(frame); } timer.Stop();
        Assert.IsTrue(closed, "The window must close after the owned operation drains, without force termination.");
        PumpFixtureTask(model.DisposeAsync().AsTask());
    }

    // WPF installs its DispatcherSynchronizationContext after a frame is pumped.
    [STATestMethod]
    public void WaitForBenchmarkKeepsItsLiveHardwareStreamAndKeepOpenDoesNotStopCapture()
    {
        using var context = new FixtureDispatcherContext();
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System), enableMonitoring: true, extendedSessions: true);
        var window = new MainWindow(model); var game = new GamingLabView(); var capture = new GamingLabViewModel();
        var captureStop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        // Supplied lifecycle flags only: no collector or ETW capture is started.
        typeof(MainViewModel).GetField("_monitoringPreparation", flags)!.SetValue(model, true);
        typeof(GamingLabViewModel).GetField("_captureStop", flags)!.SetValue(capture, captureStop);
        typeof(GamingLabView).GetField("_model", flags)!.SetValue(game, capture);
        typeof(MainWindow).GetField("_gamingLabPage", flags)!.SetValue(window, game);
        var waiting = window.RequestMaintenanceCloseAsync();
        try
        {
            Assert.IsTrue(window.WaitingForMaintenanceClose); Assert.IsFalse(waiting.IsCompleted);
            Assert.IsTrue(model.CanStopMonitoring, "Wait must preserve the benchmark's supporting Live stream.");
            Assert.IsTrue(game.IsCapturing); Assert.IsFalse(captureStop.Task.IsCompleted);
            window.CancelMaintenanceClose(); PumpFixtureTask(waiting);
            Assert.IsTrue(model.CanStopMonitoring); Assert.IsTrue(game.IsCapturing);
            Assert.IsFalse(captureStop.Task.IsCompleted);
        }
        finally
        {
            window.CancelMaintenanceClose(); PumpFixtureTask(waiting);
            typeof(GamingLabViewModel).GetField("_captureStop", flags)!.SetValue(capture, null);
            CloseFixtureWindow(window); PumpFixtureTask(model.DisposeAsync().AsTask());
        }
    }

    // MSTest's STA await context does not pump that dispatcher across later tests.
    // Exercise the real continuation queue with a bounded frame instead of deadlocking
    // the fixture or extending the hang timeout.
    // Product close normally persists window bounds to the signed-in user's profile.
    // Nonparallel UI fixtures must opt out before enabling the product close handler.
    internal sealed class TransientWindowPreferences : IDisposable
    {
        private readonly ProductPreferences _previous = AppPreferences.Current;
        private static readonly System.Reflection.PropertyInfo Current = typeof(AppPreferences)
            .GetProperty(nameof(AppPreferences.Current), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

        public TransientWindowPreferences() => Current.SetValue(null, _previous with { RememberWindow = false });
        public void Dispose() => Current.SetValue(null, _previous);
    }

    internal sealed class FixtureDispatcherContext : IDisposable
    {
        private readonly SynchronizationContext? _previous = SynchronizationContext.Current;
        internal FixtureDispatcherContext() => SynchronizationContext.SetSynchronizationContext(
            new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
        public void Dispose() => SynchronizationContext.SetSynchronizationContext(_previous);
    }
    internal static void PumpFixtureTask(Task task, TimeSpan? timeout = null)
    {
        if (!task.IsCompleted)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
            timer.Tick += (_, _) => { if (task.IsCompleted || elapsed.Elapsed > (timeout ?? TimeSpan.FromSeconds(3))) { frame.Continue = false; } };
            timer.Start(); System.Windows.Threading.Dispatcher.PushFrame(frame); timer.Stop();
        }
        Assert.IsTrue(task.IsCompleted, "Owned fixture continuation did not drain within its declared bound.");
        task.GetAwaiter().GetResult();
    }

    private static void CloseFixtureWindow(MainWindow window)
    {
        var closed = false; var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) => frame.Continue = false;
        window.Closed += (_, _) => { closed = true; frame.Continue = false; };
        window.Close(); timer.Start(); if (!closed) { System.Windows.Threading.Dispatcher.PushFrame(frame); } timer.Stop();
        Assert.IsTrue(closed);
    }

    [STATestMethod]
    [DoNotParallelize]
    public void StorageOpenedWhileBusyLoadsSuppliedDrivesOnceWhenReady()
    {
        using var dispatcher = new FixtureDispatcherContext();
        using var model = new MaintenanceViewModel();
        SetMaintenanceBusy(model, true);
        var reads = 0;
        var view = new DeepStorageView(model, () => { reads++; return [new("Z:\\", "Owned drive", 100, 50)]; });
        var window = new System.Windows.Window { Content = view, Width = 1100, Height = 800 };
        try
        {
            window.Show(); window.UpdateLayout();
            Assert.AreEqual(0, reads); Assert.HasCount(0, model.DeepDrives);
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            timer.Tick += (_, _) => frame.Continue = false;
            model.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(model.DeepDrives)) { frame.Continue = false; } };
            SetMaintenanceBusy(model, false); timer.Start();
            if (model.DeepDrives.Count == 0) { System.Windows.Threading.Dispatcher.PushFrame(frame); } timer.Stop();
            Assert.AreEqual(1, reads); Assert.HasCount(1, model.DeepDrives);
            Assert.IsTrue(model.DeepDrives[0].Selected); Assert.IsTrue(model.DeepDrivesLoaded);
            Assert.AreSame(model.DeepDrives[0], model.DeepDrive);
            Assert.AreSame(model.DeepDrive, ((System.Windows.Controls.ComboBox)view.FindName("StorageLandingDrive")).SelectedItem);
        }
        finally { window.Close(); }
    }

    [STATestMethod]
    [DoNotParallelize]
    public void MaintenanceAuthoredLabelsTranslateWithoutRewritingFileNames()
    {
        var language = UiText.Instance.Language;
        using var model = new MaintenanceViewModel();
        TextBlock Bound(object row, string path)
        {
            var block = new TextBlock { DataContext = row };
            block.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(path)); UiText.Localize(block); return block;
        }
        var group = Bound(model.CleanupGroups[0], "Name");
        var detail = Bound(model, "CleanupSelected.Label");
        var choice = Bound(model.RepairChecks[0], "Name");
        var step = Bound(model.AutoSteps[0], "Title");
        var file = Bound(new { Name = "Temp tài khoản" }, "Name");
        try
        {
            UiText.SetLanguage("en");
            Assert.AreEqual("User temporary files", group.Text);
            Assert.AreEqual("User temporary files", detail.Text);
            Assert.AreEqual(UiText.Translate(model.RepairChecks[0].Name), choice.Text);
            Assert.AreNotEqual(model.AutoSteps[0].Title, step.Text);
            Assert.AreEqual("Temp tài khoản", file.Text);
            UiText.SetLanguage("vi"); Assert.AreEqual("Temp tài khoản", group.Text);
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    [DoNotParallelize]
    public void LocalizedHistoricalCellsKeepTypedValuesFormatsAndLaterUpdates()
    {
        var language = UiText.Instance.Language;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var source = new Button { Tag = new DateTimeOffset(2026, 11, 29, 7, 21, 49, TimeSpan.Zero) };
        var time = new TextBlock();
        System.Windows.Data.BindingOperations.SetBinding(time, TextBlock.TextProperty,
            new System.Windows.Data.Binding("Tag") { Source = source, StringFormat = "{0:yyyy-MM-dd HH:mm:ss.fff} UTC", ConverterCulture = culture });
        var number = new TextBlock();
        var numeric = new Button { Tag = 12.345 };
        System.Windows.Data.BindingOperations.SetBinding(number, TextBlock.TextProperty,
            new System.Windows.Data.Binding("Tag") { Source = numeric, StringFormat = "{0:0.##}", TargetNullValue = "N/A", ConverterCulture = culture });
        var quality = new TextBlock();
        var state = new Button { Tag = Nexalyt.Domain.MeasurementQuality.Measured };
        System.Windows.Data.BindingOperations.SetBinding(quality, TextBlock.TextProperty,
            new System.Windows.Data.Binding("Tag") { Source = state });
        try
        {
            foreach (var item in new[] { time, number, quality }) { UiText.Localize(item); }
            foreach (var locale in new[] { "vi", "en" })
            {
                UiText.SetLanguage(locale);
                Assert.AreEqual("2026-11-29 07:21:49.000 UTC", time.Text);
                Assert.AreEqual("12.35", number.Text);
                Assert.AreEqual("Measured", quality.Text);
            }
            numeric.Tag = null; Assert.AreEqual("N/A", number.Text);
            numeric.Tag = 0; Assert.AreEqual("0", number.Text);
            state.Tag = Nexalyt.Domain.MeasurementQuality.Stale; Assert.AreEqual("Stale", quality.Text);
            source.Tag = new DateTimeOffset(2026, 11, 29, 7, 22, 0, TimeSpan.Zero);
            Assert.AreEqual("2026-11-29 07:22:00.000 UTC", time.Text);
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    [DoNotParallelize]
    public void NestedLiveSelectionDoesNotScheduleWholeShellLocalization()
    {
        using var preferences = new TransientWindowPreferences();
        using var context = new FixtureDispatcherContext();
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        var window = new MainWindow(model);
        window.EnableProductExperience();
        var tabs = (TabControl)window.FindName("DashboardTabs");
        var posted = 0;
        void Posted(object? sender, System.Windows.Threading.DispatcherHookEventArgs args)
        { if (args.Operation.Priority == System.Windows.Threading.DispatcherPriority.Loaded) { posted++; } }
        window.Dispatcher.Hooks.OperationPosted += Posted;
        try
        {
            // Real SelectionChanged is a bubbling event, including for automatic sample/selector updates.
            for (var i = 0; i < 20; i++)
            {
                tabs.RaiseEvent(new SelectionChangedEventArgs(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent,
                    Array.Empty<object>(), Array.Empty<object>()) { Source = window.FindName("HistoryGrid") });
            }
            Assert.AreEqual(0, posted, "Live item selection must not enqueue a complete window walk.");
            tabs.RaiseEvent(new SelectionChangedEventArgs(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent,
                Array.Empty<object>(), Array.Empty<object>()) { Source = tabs });
            Assert.AreEqual(1, posted, "Actual navigation must still localize newly displayed content.");
        }
        finally
        {
            window.Dispatcher.Hooks.OperationPosted -= Posted;
            PumpFixtureTask(model.StopAsync()); window.DataContext = null;
            CloseFixtureWindow(window);
            PumpFixtureTask(model.DisposeAsync().AsTask());
        }
    }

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
            ((ListBox)content.FindName("SettingsSections")).SelectedIndex = 1;
            window.UpdateLayout();
            var shown = new System.Windows.Threading.DispatcherFrame();
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => shown.Continue = false);
            System.Windows.Threading.Dispatcher.PushFrame(shown); UiText.SetLanguage("en");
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
        using var context = new FixtureDispatcherContext();
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        var window = new MainWindow(model);
        try
        {
            var page = (TabItem)window.FindName("HardwareTab");
            Assert.IsNull(page.Content);
            window.OpenHardwareMonitor();
            var sensors = (HardwareMonitorView)page.Content;
            Assert.IsTrue(sensors.Compact.IsChecked);
            Assert.AreEqual(0, sensors.Readings.Items.Count);
            Assert.AreEqual(System.Windows.Visibility.Visible, sensors.Empty.Visibility);
            Assert.AreEqual(System.Windows.Visibility.Visible, sensors.Reset.Visibility);
            sensors.Reset.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            Assert.IsTrue(sensors.All.IsChecked);
            Assert.IsTrue(sensors.Readings.Items.Count > 0);
            sensors.Search.Text = "cpu";
            window.OpenGeminiSettings();
            Assert.AreEqual(0, sensors.Readings.Items.Count);
            Assert.IsTrue(((TabItem)window.FindName("SettingsTab")).IsSelected);
            window.ReturnFromSettings(); Assert.IsTrue(page.IsSelected);
            Assert.AreSame(sensors, page.Content);
            Assert.AreEqual("cpu", sensors.Search.Text);
            Assert.IsTrue(sensors.Readings.Items.Count > 0);
            Assert.AreSame(page, window.FindName("HardwareTab")); Assert.AreEqual(0, model.MonitoringSamples);
        }
        finally
        {
            PumpFixtureTask(model.StopAsync()); window.DataContext = null;
            CloseFixtureWindow(window);
            PumpFixtureTask(model.DisposeAsync().AsTask());
        }
    }
    [STATestMethod]
    public void TopNavigationDoesNotGrowWhenAdvancedToolsAreSelected()
    {
        using var context = new FixtureDispatcherContext();
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System)) { PreferTopNavigation = true };
        var window = new MainWindow(model) { Width = 1500, Height = 860 };
        try
        {
            window.Show(); window.UpdateLayout();
            var loaded = new System.Windows.Threading.DispatcherFrame();
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => loaded.Continue = false);
            System.Windows.Threading.Dispatcher.PushFrame(loaded);
            var tabs = (TabControl)window.FindName("DashboardTabs");
            var pane = (System.Windows.FrameworkElement)tabs.Template.FindName("NavigationPane", tabs);
            var initialHeight = pane.ActualHeight;
            var expert = (TabItem)window.FindName("ExpertOptimizationTab"); expert.IsSelected = true; window.UpdateLayout();
            var menu = (System.Windows.FrameworkElement)expert.Template.FindName("ExpertMenu", expert);
            Assert.AreEqual(System.Windows.Visibility.Collapsed, menu.Visibility);
            Assert.IsTrue(pane.ActualHeight <= 66 && pane.ActualHeight <= initialHeight + 1, "The tool menu must not take space from the page.");
            model.PreferTopNavigation = false; window.UpdateLayout();
            Assert.AreEqual(System.Windows.Visibility.Visible, menu.Visibility, "Sidebar retains the original inline tool navigation.");
            window.OpenGeminiSettings();
            var settings = (SettingsView)window.FindName("ProductSettings");
            Assert.AreEqual(4, ((ListBox)settings.FindName("SettingsSections")).SelectedIndex);
            window.ReturnFromSettings(); Assert.IsTrue(expert.IsSelected);
            Assert.AreEqual(0, model.MonitoringSamples);
        }
        finally
        {
            PumpFixtureTask(model.StopAsync()); window.DataContext = null;
            CloseFixtureWindow(window);
            PumpFixtureTask(model.DisposeAsync().AsTask());
        }
    }
    [TestMethod]
    public void HomeRoutesMissingStoppedAndRecordingStatesWithoutHealthClaims()
    {
        var missing = MainWindow.DescribeHome(false, true, false, false, false, false, []);
        Assert.AreEqual("hardware", missing.Destination); Assert.AreEqual("info", missing.Tone);
        Assert.Contains("N/A", missing.Summary);
        var stopped = MainWindow.DescribeHome(true, false, false, false, false, true, []);
        Assert.AreEqual("details", stopped.Destination); Assert.AreEqual("attention", stopped.Tone);
        var recording = MainWindow.DescribeHome(false, true, true, true, false, false, []);
        Assert.AreEqual("history", recording.Destination);
        var unsaved = MainWindow.DescribeHome(false, true, true, false, true, false, []);
        Assert.AreEqual("history", unsaved.Destination);
        var noFinding = MainWindow.DescribeHome(false, true, true, false, false, false, []);
        Assert.Contains("chưa phải kiểm tra toàn diện", noFinding.Summary);
        DiagnosticFinding[] neutral = [new("SYS-EVIDENCE", "No finding", "No guarantee", "", "", "", "", "")];
        Assert.AreEqual("info", MainWindow.DescribeHome(false, true, true, false, false, false, neutral).Tone);
        DiagnosticFinding[] evidence = [new("SYS-SPACE-01", "Owned finding", "Owned summary", "Owned evidence", "", "", "", "")];
        var warning = MainWindow.DescribeHome(false, true, true, true, false, false, evidence);
        Assert.AreEqual("storage", warning.Destination); Assert.AreEqual("Owned evidence", warning.Evidence);
        Assert.AreEqual("attention", warning.Tone); // A recording must not hide an actual source warning.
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

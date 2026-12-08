using System.Collections.Specialized;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class DashboardHistoryTests
{
    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public async Task BoundedCompiledDashboardProfileAndHistorySelection(bool queryAutomation)
    {
        await using var model = new MainViewModel(new SuppliedProvider(), new ProfileClock(), enableMonitoring: true);
        var window = new MainWindow(model);
        ((Expander)((DataGrid)window.FindName("HistoryGrid")).Parent).IsExpanded = true;
        var grid = (DataGrid)window.FindName("HistoryGrid");
        var surface = (FrameworkElement)window.Content;
        var cards = (ItemsControl)window.FindName("MetricCards");
        ((Expander)window.FindName("HardwareSourceDetails")).IsExpanded = true;
        var historyResets = 0;
        var cardResets = 0;
        var frames = 0;
        object? selected = null;
        var selectionRetained = true;
        var cardNamesCorrect = true;
        long layoutBytes = 0;
        long peerQueryBytes = 0;
        var peerVisits = 0;
        var maximumPeerNameLength = 0;
        string? peerQueryError = null;
        // In-process component peers only, never UI automation against another application/window.
        void QueryPeers()
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            // Query the current logical history rows with a fresh component peer. Cached root peers
            // retain detached card-item peers in a nonshown Window and do not model a live UIA client.
            var queue = new Queue<AutomationPeer>();
            queue.Enqueue(new DataGridAutomationPeer(grid));
            var visited = new HashSet<AutomationPeer>();
            while (queue.TryDequeue(out var peer))
            {
                if (!visited.Add(peer)) { continue; }
                if (visited.Count > 4096) { throw new InvalidOperationException("BoundedFixturePeerTreeExceeded"); }
                maximumPeerNameLength = Math.Max(maximumPeerNameLength, (peer.GetName() ?? string.Empty).Length);
                if (peer.GetChildren() is { } children)
                {
                    foreach (var child in children) { queue.Enqueue(child); }
                }
            }
            peerVisits += visited.Count;
            peerQueryBytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
        }
        void HistoryChanged(object? sender, NotifyCollectionChangedEventArgs e) { if (e.Action == NotifyCollectionChangedAction.Reset) { historyResets++; } }
        void CardsChanged(object? sender, NotifyCollectionChangedEventArgs e) { if (e.Action == NotifyCollectionChangedAction.Reset) { cardResets++; } }
        void Layout()
        {
            surface.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            surface.Measure(new Size(1000, 1000));
            surface.Arrange(new Rect(0, 0, 1000, 1000));
            surface.UpdateLayout();
        }
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.State != DashboardState.Ready || model.HistoryFrameCount <= frames) { return; }
            frames = model.HistoryFrameCount;
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            ((TabItem)window.FindName("DetailsTab")).IsSelected = true;
            Layout();
            for (var index = 0; index < model.Cards.Count; index++)
            {
                var container = (FrameworkElement)cards.ItemContainerGenerator.ContainerFromIndex(index);
                cardNamesCorrect &= new FrameworkElementAutomationPeer(container).GetName() == model.Cards[index].Title;
            }
            if (queryAutomation) { ((TabItem)window.FindName("HistoryTab")).IsSelected = true; Layout(); }
            layoutBytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
            if (queryAutomation && peerQueryError is null)
            {
                try { QueryPeers(); }
                catch (Exception error) when (error is not OutOfMemoryException) { peerQueryError = error.ToString(); }
            }
            if (selected is null) { selected = grid.Items[0]; grid.SelectedItem = selected; }
            else { selectionRetained &= ReferenceEquals(selected, grid.SelectedItem); }
        }
        Layout();
        ((INotifyCollectionChanged)grid.Items).CollectionChanged += HistoryChanged;
        ((INotifyCollectionChanged)cards.Items).CollectionChanged += CardsChanged;
        model.PropertyChanged += Changed;
        var uiThread = Environment.CurrentManagedThreadId;
        var uiBytes = GC.GetAllocatedBytesForCurrentThread();
        var totalBytes = GC.GetTotalAllocatedBytes(precise: true);
        var watch = Stopwatch.StartNew();
        try
        {
            var run = model.StartMonitoringAsync();
            while (!run.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(10))
            {
                window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
                await Task.WhenAny(run, Task.Delay(2));
            }
            await run.WaitAsync(TimeSpan.FromSeconds(1));
            Assert.AreEqual(uiThread, Environment.CurrentManagedThreadId);
            ((TabItem)window.FindName("HistoryTab")).IsSelected = true;
            Layout();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                ViewScenario = queryAutomation ? "Source details/history switch each frame plus peer queries" : "Source details during capture; history inspected at end",
                ComponentProfile = "CompiledNonshownWpf_30SuppliedFrames",
                Frames = frames,
                QueryAutomation = queryAutomation,
                LayoutAllocatedBytes = layoutBytes,
                PeerQueryAllocatedBytes = peerQueryBytes,
                PeerVisits = peerVisits,
                MaximumPeerNameLength = maximumPeerNameLength,
                PeerQueryError = peerQueryError,
                UiAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - uiBytes,
                ProcessAllocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - totalBytes,
                ElapsedMs = watch.Elapsed.TotalMilliseconds,
                HistoryResets = historyResets,
                CardResets = cardResets,
                SelectionRetained = selectionRetained,
                CardNamesCorrect = cardNamesCorrect,
                IsVisible = window.IsVisible,
            }));
            Assert.IsTrue(cardNamesCorrect, "Card containers must announce the metric title after every replacement, not an internal CLR type.");
            Assert.IsNull(peerQueryError);
            Assert.AreEqual(30, frames);
            Assert.AreEqual(30, grid.Items.Count);
            Assert.AreEqual(0, historyResets, "Accepted frames must not replace the history ItemsSource.");
            Assert.AreEqual(0, cardResets, "Card values update without replacing their ItemsSource.");
            Assert.IsTrue(selectionRetained);
            Assert.ThrowsExactly<NotSupportedException>(() => ((IList<MetricCard>)model.Cards).Clear());
            Assert.IsNotNull(grid.ItemContainerGenerator.ContainerFromIndex(0), "Exercise actual generated rows, not only a bound ItemsSource.");
            Assert.IsFalse(window.IsVisible);
        }
        finally
        {
            model.PropertyChanged -= Changed;
            ((INotifyCollectionChanged)grid.Items).CollectionChanged -= HistoryChanged;
            ((INotifyCollectionChanged)cards.Items).CollectionChanged -= CardsChanged;
            await model.StopAsync();
            window.DataContext = null;
            window.Close();
            window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
        }
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task UnifiedSectionsKeepOneLiveSessionAndRecordingButtonsOperateIndependently()
    {
        var provider = new SuppliedProvider();
        await using var model = new MainViewModel(provider, new ProfileClock(), enableMonitoring: true);
        var window = new MainWindow(model);
        var tabs = (TabControl)window.FindName("DashboardTabs");
        var live = (TabItem)window.FindName("LiveTab");
        var history = (TabItem)window.FindName("HistoryTab");
        var content = (FrameworkElement)window.Content;
        Task? stop = null;
        var samples = 0;
        var closed = false;
        var closeFrame = new DispatcherFrame();
        var closeTimeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        closeTimeout.Tick += (_, _) => closeFrame.Continue = false;
        window.Closed += (_, _) => { closed = true; closeFrame.Continue = false; };
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.State != DashboardState.Ready) { return; }
            samples = model.MonitoringSamples;
            if (samples == 1)
            {
                Assert.AreSame(live, tabs.SelectedItem);
                ((Button)window.FindName("StartRecordingButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.AreSame(history, tabs.SelectedItem);
                Assert.IsTrue(model.CanStopRecording && model.CanStopMonitoring);
            }
            if (samples == 4)
            {
                ((Button)window.FindName("StopRecordingButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.AreEqual(3, model.RecordedFrameCount);
                Assert.IsFalse(model.CanStopRecording); Assert.IsTrue(model.CanStopMonitoring);
            }
            if (samples == 6) { stop = model.StopMonitoringAsync(); }
        };
        try
        {
            Assert.HasCount(12, tabs.Items); Assert.AreSame(live, tabs.SelectedItem);

            var run = model.StartMonitoringAsync();
            var deadline = Stopwatch.StartNew();
            while (!run.IsCompleted && deadline.Elapsed < TimeSpan.FromSeconds(10))
            {
                window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
                await Task.WhenAny(run, Task.Delay(2));
            }

            await run.WaitAsync(TimeSpan.FromSeconds(1)); if (stop is not null) { await stop; }
            Assert.AreEqual(6, samples); Assert.AreEqual(6, provider.NextSequence);
            Assert.AreEqual(3, model.RecordedFrameCount); Assert.IsFalse(window.IsVisible);
            foreach (var width in new[] { 560, 960 })
            {
                foreach (TabItem tab in tabs.Items)
                {
                    tab.IsSelected = true;
                    content.Measure(new Size(width, 720)); content.Arrange(new Rect(0, 0, width, 720)); content.UpdateLayout();
                    Assert.AreSame(tab.Content, tabs.SelectedContent);
                    Assert.IsTrue(tabs.ActualWidth <= width);
                    Assert.AreEqual(6, provider.NextSequence, "Changing views must not poll the provider.");
                    Assert.AreEqual(3, model.RecordedFrameCount);
                    if (tab.Name == "HardwareTab")
                    { Assert.HasCount(model.HardwareCoverage.Count, ((ItemsControl)window.FindName("HardwareCoverageItems")).Items); }
                }
            }
            Assert.IsTrue(model.ShowRecordedSession);
            Assert.AreEqual(3, model.HistoryReadings.Count);
            Assert.AreEqual(6, model.LiveTrend.Count);
            Assert.AreEqual(5L, model.LiveTrend.Read(5).Cpu!.Value.Sequence);
            model.LiveTrend.OneMinute = true;
            Assert.AreEqual(6, model.LiveTrend.Count);
            model.LiveTrend.ShowRam = false;
            Assert.IsFalse(model.LiveTrend.IsVisible(TrendSeries.Ram));
            Assert.HasCount(3, model.HistoryReadings);
            Assert.AreEqual(6, provider.NextSequence);
            Assert.IsNull(model.OverviewGpu);
            Assert.IsNull(model.OverviewDisk);
            model.HistorySelectionIndex = 0;
            Assert.AreEqual(1L, model.SelectedHistoryReading!.Sequence);
            model.ShowRecordedSession = false;
            Assert.AreEqual(6, model.HistoryReadings.Count);
        }
        finally
        {
            await model.StopAsync(); window.DataContext = null; window.Close();
            if (!closed) { closeTimeout.Start(); Dispatcher.PushFrame(closeFrame); }
            closeTimeout.Stop(); Assert.IsTrue(closed);

        }
    }

    private sealed class ProfileClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            new Timer(callback, state, TimeSpan.FromMilliseconds(1), Timeout.InfiniteTimeSpan);
    }

    [STATestMethod]
    [DoNotParallelize] // WPF markup/resources are process-shared; isolate actual control tests from parallel fixtures.
    public void RealMetricCardTemplateKeepsQualityVisibleAndTechnicalDetailsCollapsed()
    {
        // Pump the actual WPF continuation queue; MSTest STA awaits do not pump it.
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        ProductExperienceTests.PumpFixtureTask(model.LoadAsync(CancellationToken.None));
        var document = XDocument.Load(Path.Combine(ConfigurationValidationTests.FindRoot(), "src/Nexalyt.Desktop/MainWindow.xaml"));
        var fragment = document.Descendants().Single(element => element.Name.LocalName == "DataTemplate" &&
            element.Attribute("DataType")?.Value == "{x:Type local:MetricCard}");
        fragment.SetAttributeValue(XNamespace.Xmlns + "local", "clr-namespace:Nexalyt.Desktop;assembly=Nexalyt");
        fragment.SetAttributeValue(XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml");
        var view = (GroupBox)((DataTemplate)XamlReader.Parse(fragment.ToString())).LoadContent();
        var resources = XDocument.Load(Path.Combine(ConfigurationValidationTests.FindRoot(), "src/Nexalyt.Desktop/Themes/Dashboard.xaml")).Root!;
        resources.SetAttributeValue(XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml");
        view.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(resources.ToString()));
        var panel = (StackPanel)view.Content;
        var text = panel.Children.OfType<TextBlock>().ToArray();
        var advanced = panel.Children.OfType<Expander>().Single();
        var detailsHost = (ContentControl)advanced.Content;
        TextBlock[] details = [];
        var card = model.Cards[0];
        view.DataContext = card;
        view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
        try
        {
            Assert.IsFalse(advanced.IsExpanded);
            Assert.AreEqual("Unavailable", text[0].Text);
            StringAssert.Contains(text[1].Text, "Live monitoring is not enabled");
            Assert.IsFalse(text.Any(item => item.Text.Contains(card.Reason, StringComparison.Ordinal)));
            Assert.IsNull(detailsHost.Content);
            Assert.IsNull(detailsHost.ContentTemplate);
            advanced.IsExpanded = true;
            view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.AreSame(card, detailsHost.Content);
            Assert.IsNotNull(detailsHost.ContentTemplate);
            var detailsPanel = (StackPanel)detailsHost.ContentTemplate.LoadContent();
            detailsPanel.DataContext = detailsHost.Content;
            view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            details = detailsPanel.Children.OfType<TextBlock>().ToArray();
            Assert.AreEqual(card.Reason, details[0].Text);
            Assert.AreEqual(card.SourceDetails, details[1].Text);
            Assert.AreEqual(card.TimingDetails, details[2].Text);
            advanced.IsExpanded = false;
            Assert.IsNull(detailsHost.Content);
            Assert.IsNull(detailsHost.ContentTemplate);
            Assert.AreEqual(card.Observation!.SessionId.ToString("D"), model.HistoryReadings[0].SessionId.ToString("D"));
        }
        finally
        {
            foreach (var block in text.Concat(details)) { BindingOperations.ClearAllBindings(block); }
            BindingOperations.ClearAllBindings(view);
            view.DataContext = null;
            ProductExperienceTests.PumpFixtureTask(model.DisposeAsync().AsTask());
            view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
        }
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task ActualWpfRefreshPanelReflectsFailureManualRetryDrainAndStaleWithoutWindow()
    {
        var document = XDocument.Load(Path.Combine(ConfigurationValidationTests.FindRoot(), "src/Nexalyt.Desktop/MainWindow.xaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var fragment = document.Descendants().Single(element => element.Attribute(xaml + "Name")?.Value == "RefreshPanel");
        foreach (var handler in fragment.Descendants().Attributes("Click").ToArray()) { handler.Remove(); }
        var view = (StackPanel)XamlReader.Parse(fragment.ToString());
        var diagnostics = view.Children.OfType<Expander>().Single();
        Assert.IsFalse(diagnostics.IsExpanded);
        TextBlock[] text = [view.Children.OfType<TextBlock>().First(), (TextBlock)diagnostics.Content,
            view.Children.OfType<TextBlock>().Last()];
        var allButtons = view.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().ToArray();
        var buttons = allButtons.Where(button => button.Name == "RefreshButton" || button.Content as string == "_Cancel refresh").ToArray();
        Assert.AreEqual(2, buttons.Length);
        var provider = new SuppliedProvider();
        var clock = new DisplayClock();
        await using var model = new MainViewModel(provider, clock);
        view.DataContext = model;
        void PumpBindings() => view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
        try
        {
            PumpBindings();
            Assert.IsFalse(allButtons.Single(button => button.Name == "StartMonitoringButton").IsEnabled);
            Assert.IsTrue(buttons[0].IsEnabled);
            Assert.IsFalse(buttons[1].IsEnabled);
            StringAssert.Contains(text[2].Text, "Choose Refresh");
            await model.LoadAsync(CancellationToken.None);
            PumpBindings();
            StringAssert.Contains(text[1].Text, "Measured: 0; Synthetic: 1; Unavailable: 1");
            provider.BeforeRead = () => throw new IOException("private-path-and-token");
            await model.LoadAsync(CancellationToken.None);
            PumpBindings();
            StringAssert.Contains(text[0].Text, "Faulted");
            StringAssert.Contains(text[1].Text, "No current snapshot");
            StringAssert.Contains(text[2].Text, "Choose Refresh to retry manually");
            Assert.IsFalse(text.Any(item => item.Text.Contains("private-path-and-token", StringComparison.Ordinal)));
            Assert.AreEqual(1, model.HistoryFrameCount);
            Assert.IsTrue(buttons[0].IsEnabled);

            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            provider.BeforeRead = async () => { entered.SetResult(); await release.Task; };
            var retry = model.LoadAsync(CancellationToken.None);
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                PumpBindings();
                Assert.IsFalse(buttons[0].IsEnabled);
                Assert.IsTrue(buttons[1].IsEnabled);
                StringAssert.Contains(text[2].Text, "Cancel requests cancellation");
                await model.CancelRefreshAsync();
                PumpBindings();
                Assert.IsFalse(buttons[0].IsEnabled);
                Assert.IsFalse(buttons[1].IsEnabled);
                StringAssert.Contains(text[2].Text, "retry is disabled");
            }
            finally
            {
                release.TrySetResult();
                await retry.WaitAsync(TimeSpan.FromSeconds(10));
            }

            PumpBindings();
            Assert.IsTrue(buttons[0].IsEnabled);
            Assert.IsFalse(buttons[1].IsEnabled);
            StringAssert.Contains(text[2].Text, "no late result");
            Assert.AreEqual(1, model.HistoryFrameCount);
            provider.BeforeRead = null;
            await model.LoadAsync(CancellationToken.None);
            PumpBindings();
            StringAssert.Contains(text[0].Text, "Ready");
            StringAssert.Contains(text[2].Text, "Snapshot accepted");
            Assert.AreEqual(2, model.HistoryFrameCount);
            clock.Ticks += 5000;
            model.ExpireReadings();
            PumpBindings();
            StringAssert.Contains(text[1].Text, "Measured: 0; Synthetic: 0; Unavailable: 1; Invalid: 0; Stale: 1");
            StringAssert.Contains(text[2].Text, "Display freshness expired");
            await model.StopAsync();
            PumpBindings();
            Assert.IsFalse(buttons[0].IsEnabled);
            Assert.IsFalse(buttons[1].IsEnabled);
            StringAssert.Contains(text[2].Text, "cannot restart");
        }
        finally
        {
            foreach (var item in text) { BindingOperations.ClearAllBindings(item); }
            foreach (var button in allButtons) { BindingOperations.ClearAllBindings(button); }
            view.DataContext = null;
            PumpBindings();
        }
    }

    [STATestMethod]
    [DoNotParallelize]
    public void ActualWpfHistoryControlsBindSelectAndClearWithoutOpeningAWindow()
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        void Pump(Task task)
        {
            var frame = new DispatcherFrame();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(5) };
            timer.Tick += (_, _) => { if (task.IsCompleted || watch.Elapsed > TimeSpan.FromSeconds(5)) { frame.Continue = false; } };
            if (!task.IsCompleted) { timer.Start(); Dispatcher.PushFrame(frame); }
            timer.Stop(); Assert.IsTrue(task.IsCompleted); task.GetAwaiter().GetResult();
        }
        var provider = new SuppliedProvider();
        var model = new MainViewModel(provider);
        var window = new MainWindow(model);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        var panel = (StackPanel)((MetricHistoryChart)window.FindName("HistoryChart")).Parent;
        var view = (GroupBox)panel.Parent;
        var actions = panel.Children.OfType<WrapPanel>().Single(item => item.Children.OfType<ComboBox>().Any(control => control.Name == "HistoryMetricSelector"));
        var selector = actions.Children.OfType<ComboBox>().Single();
        var clear = actions.Children.OfType<Button>().Single();
        var grid = panel.Children.OfType<Expander>().Select(item => item.Content).OfType<DataGrid>().Single();
        var summary = panel.Children.OfType<TextBlock>().Single(item =>
            BindingOperations.GetBinding(item, TextBlock.TextProperty)?.Path.Path == nameof(MainViewModel.HistoryOverview));
        var statistics = panel.Children.OfType<TextBlock>().Single(item =>
            BindingOperations.GetBinding(item, TextBlock.TextProperty)?.Path.Path == nameof(MainViewModel.HistoryStatistics));
        view.DataContext = model;
        view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
        try
        {
            Pump(model.LoadAsync(CancellationToken.None));
            Assert.AreEqual(DashboardState.Ready, model.State);
            Assert.AreEqual(1, model.HistoryFrameCount);
            view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.AreSame(model, grid.DataContext);
            BindingOperations.GetBindingExpression(grid, ItemsControl.ItemsSourceProperty)!.UpdateTarget();
            BindingOperations.GetBindingExpression(clear, UIElement.IsEnabledProperty)!.UpdateTarget();
            Assert.AreEqual(1, grid.Items.Count);
            Assert.IsTrue(clear.IsEnabled);
            StringAssert.Contains(statistics.Text, "Avg (sample mean) 0 %");
            var gridPeer = new DataGridAutomationPeer(grid);
            var firstRowName = new DataGridItemAutomationPeer(grid.Items[0], gridPeer).GetName();
            StringAssert.Contains(firstRowName, "value 0 %");
            StringAssert.Contains(firstRowName, "quality Synthetic");
            Assert.IsFalse(firstRowName.Contains("SessionId", StringComparison.Ordinal));
            Assert.IsFalse(firstRowName.Contains("supplied-dashboard", StringComparison.Ordinal));
            selector.SelectedValue = "battery.remaining";
            BindingOperations.GetBindingExpression(selector, Selector.SelectedValueProperty)!.UpdateSource();
            BindingOperations.GetBindingExpression(grid, ItemsControl.ItemsSourceProperty)!.UpdateTarget();
            Assert.AreEqual("battery.remaining", model.SelectedHistoryMetric);
            Assert.IsNull(((MetricObservation)grid.Items[0]).Measurement.Value);
            var missingRowName = new DataGridItemAutomationPeer(grid.Items[0], gridPeer).GetName();
            StringAssert.Contains(missingRowName, "value N/A %");
            StringAssert.Contains(missingRowName, "quality Unavailable");
            var valueColumn = grid.Columns.OfType<DataGridTextColumn>().Single(column => column.Binding is Binding { Path.Path: "Measurement.Value" });
            Assert.AreEqual("N/A", ((Binding)valueColumn.Binding).TargetNullValue);
            var valueText = new TextBlock { DataContext = model.HistoryReadings[0] };
            BindingOperations.SetBinding(valueText, TextBlock.TextProperty, valueColumn.Binding);
            view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.AreEqual("N/A", valueText.Text);
            provider.Value = 67.123456789;
            provider.Utc = new DateTimeOffset(2026, 11, 2, 15, 4, 5, TimeSpan.FromHours(7)).AddMilliseconds(125);
            Pump(model.LoadAsync(CancellationToken.None));
            selector.SelectedValue = "cpu.utilization";
            BindingOperations.GetBindingExpression(selector, Selector.SelectedValueProperty)!.UpdateSource();
            valueText.DataContext = model.HistoryReadings[^1];
            var timeColumn = grid.Columns.OfType<DataGridTextColumn>().Single(column => column.Binding is Binding { Path.Path: "Measurement.TimestampUtc" });
            var timeText = new TextBlock { DataContext = model.HistoryReadings[^1] };
            BindingOperations.SetBinding(timeText, TextBlock.TextProperty, timeColumn.Binding);
            view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.AreEqual("67.12", valueText.Text);
            Assert.AreEqual("2026-11-02 08:04:05.125 UTC", timeText.Text);
            Assert.AreEqual(67.123456789, model.HistoryReadings[^1].Measurement.Value);
            var timeline = (Slider)window.FindName("HistoryTimeline");
            timeline.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            timeline.Value = 0;
            timeline.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.AreEqual(0, model.HistorySelectionIndex); Assert.IsFalse(model.FollowLatestHistory);
            Assert.AreSame(model.HistoryReadings[0], grid.SelectedItem);
            Assert.AreEqual(0, ((MetricHistoryChart)window.FindName("HistoryChart")).SelectedIndex);
            selector.SelectedValue = "battery.remaining";
            timeline.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.AreEqual(0L, model.SelectedHistoryReading!.Sequence);
            Assert.IsNull(model.SelectedHistoryReading.Measurement.Value);
            Assert.AreEqual(2, ((ItemsControl)window.FindName("HistorySampleCards")).Items.Count);
            model.FollowLatestHistory = true;
            selector.SelectedValue = "cpu.utilization";

            valueText.DataContext = model.HistoryReadings[0];
            view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.AreEqual("0", valueText.Text, "A real zero must not become N/A through numeric formatting.");
            BindingOperations.ClearAllBindings(valueText);
            BindingOperations.ClearAllBindings(timeText);
            valueText.DataContext = null;
            timeText.DataContext = null;
            model.ClearHistory();
            view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            BindingOperations.GetBindingExpression(grid, ItemsControl.ItemsSourceProperty)!.UpdateTarget();
            BindingOperations.GetBindingExpression(clear, UIElement.IsEnabledProperty)!.UpdateTarget();
            BindingOperations.GetBindingExpression(summary, TextBlock.TextProperty)!.UpdateTarget();
            Assert.AreEqual(0, grid.Items.Count);
            Assert.IsFalse(clear.IsEnabled);
            StringAssert.Contains(summary.Text, "History cleared");
            Assert.AreEqual("No retained numeric samples.", statistics.Text);
            var limits = panel.Children.OfType<Expander>().Single(item => item.Content is TextBlock);
            Assert.IsFalse(limits.IsExpanded);
            StringAssert.Contains(((TextBlock)limits.Content).Text, "Cleared");
        }
        finally
        {
            BindingOperations.ClearAllBindings(selector);
            BindingOperations.ClearAllBindings(grid);
            BindingOperations.ClearAllBindings(clear);
            BindingOperations.ClearAllBindings(summary);
            view.DataContext = null;
            view.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            window.Close(); Pump(closed.Task); Pump(model.DisposeAsync().AsTask());
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }

    [TestMethod]
    public async Task HistoricalTimelinePinsSourceFrameAcrossMetricsAndEvictionWithoutRetainingExpiredValues()
    {
        var provider = new SuppliedProvider();
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        await model.LoadAsync(CancellationToken.None);
        Assert.IsTrue(model.FollowLatestHistory); Assert.AreEqual(1, model.HistorySelectionIndex);
        model.HistorySelectionIndex = 0;
        var pinned = model.SelectedHistoryReading;
        Assert.IsNotNull(pinned); Assert.AreEqual(0L, pinned.Sequence); Assert.IsFalse(model.FollowLatestHistory);
        Assert.AreEqual(2, model.HistorySampleCards.Count);
        Assert.AreEqual("0", model.HistorySampleCards.Single(card => card.Capability.MetricId == "cpu.utilization").ValueText);
        var missing = model.HistorySampleCards.Single(card => card.Capability.MetricId == "battery.remaining");
        Assert.AreEqual("N/A", missing.ValueText); Assert.AreEqual(MeasurementQuality.Unavailable, missing.Quality);
        model.SelectedHistoryMetric = "battery.remaining";
        Assert.AreEqual(pinned.Sequence, model.SelectedHistoryReading!.Sequence);
        Assert.IsNull(model.SelectedHistoryReading.Measurement.Value);
        StringAssert.Contains(model.HistorySelectionStatus, "historical, not Live");
        for (var i = 0; i < 299; i++) { await model.LoadAsync(CancellationToken.None); }
        Assert.AreEqual(300, model.HistoryFrameCount);
        Assert.IsNull(model.SelectedHistoryReading); Assert.AreEqual(-1, model.HistorySelectionIndex);
        Assert.AreEqual(0, model.HistorySampleCards.Count);
        StringAssert.Contains(model.HistorySelectionStatus, "not retained");
        model.FollowLatestHistory = true;
        Assert.AreEqual(300L, model.SelectedHistoryReading!.Sequence); Assert.AreEqual(299, model.HistorySelectionIndex);
        model.ClearHistory();
        Assert.IsFalse(model.HasHistorySamples); Assert.IsNull(model.SelectedHistoryReading);
        Assert.AreEqual(0, model.HistorySampleCards.Count);
    }

    [TestMethod]
    public async Task MetricSelectionPreservesHistoricalNullZeroQualityAndSource()
    {
        var provider = new SuppliedProvider();
        await using var model = new MainViewModel(provider);
        var notifications = new List<string?>();
        model.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(1, model.HistoryFrameCount);
        Assert.AreEqual(0d, model.HistoryReadings.Single().Measurement.Value);
        Assert.AreEqual(MeasurementQuality.Synthetic, model.HistoryReadings[0].Measurement.Quality);
        model.SelectedHistoryMetric = "battery.remaining";
        var reading = model.HistoryReadings.Single();
        Assert.IsNull(reading.Measurement.Value);
        Assert.AreEqual(MeasurementQuality.Unavailable, reading.Measurement.Quality);
        Assert.AreEqual("MissingFixture", reading.Measurement.Reason);
        Assert.AreEqual(provider.Id, reading.ProviderId);
        Assert.AreEqual(provider.Session, reading.SessionId);
        StringAssert.Contains(model.HistorySummary, "Volatile RAM only");
        StringAssert.Contains(model.HistorySummary, "NOT live or saved");
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<MetricObservation>)model.HistoryReadings).Clear());
        CollectionAssert.Contains(notifications, nameof(MainViewModel.HistoryReadings));
        CollectionAssert.Contains(notifications, nameof(MainViewModel.HistorySummary));
        CollectionAssert.Contains(notifications, nameof(MainViewModel.HistoryOverview));
        CollectionAssert.Contains(notifications, nameof(MainViewModel.CanClearHistory));
        model.SelectedHistoryMetric = null;
        Assert.HasCount(0, model.HistoryReadings);
        Assert.ThrowsExactly<ArgumentException>(() => model.SelectedHistoryMetric = "undeclared");
    }

    [TestMethod]
    public async Task DisplayStaleNeverRewritesHistoricalSourceQualityOrUsesItsClockForHistoryAge()
    {
        var clock = new DisplayClock();
        await using var model = new MainViewModel(new SuppliedProvider(), clock);
        await model.LoadAsync(CancellationToken.None);
        var source = model.HistoryReadings.Single();
        clock.Ticks += 6000;
        model.ExpireReadings();
        Assert.AreEqual(MeasurementQuality.Stale, model.Cards[0].Quality);
        Assert.AreSame(source, model.HistoryReadings.Single());
        Assert.AreEqual(MeasurementQuality.Synthetic, source.Measurement.Quality);
        Assert.AreEqual(1, model.HistoryFrameCount);
    }

    [TestMethod]
    public async Task ClearAffectsOnlyRamHistoryNotCardsOrSourceReplayProtection()
    {
        var provider = new SuppliedProvider();
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        var cards = model.Cards;
        model.ClearHistory();
        Assert.AreSame(cards, model.Cards);
        Assert.HasCount(0, model.HistoryReadings);
        Assert.AreEqual(0, model.HistoryFrameCount);
        Assert.AreEqual(0, model.HistoryPayloadBytes);
        Assert.IsFalse(model.CanClearHistory);
        provider.NextSequence = 0;
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Faulted, model.State);
        Assert.AreEqual("ObservationContractViolation", model.Cards[0].Reason);
        Assert.HasCount(0, model.HistoryReadings);
        await model.LoadAsync(CancellationToken.None); // Explicit next source sequence1.
        Assert.AreEqual(DashboardState.Ready, model.State);
        Assert.AreEqual(1L, model.HistoryReadings.Single().Sequence);
    }

    [TestMethod]
    public async Task RepeatedRefreshKeepsOnly300FramesAndReportsOldestEviction()
    {
        await using var model = new MainViewModel(new SuppliedProvider());
        var projection = model.HistoryReadings;
        var resets = 0;
        var adds = 0;
        var removes = 0;
        ((INotifyCollectionChanged)projection).CollectionChanged += (_, change) =>
        {
            if (change.Action == NotifyCollectionChangedAction.Reset) { resets++; }
            if (change.Action == NotifyCollectionChangedAction.Add) { adds++; }
            if (change.Action == NotifyCollectionChangedAction.Remove) { removes++; }
            Assert.IsTrue(model.HistoryReadings.Count <= 300, "Eviction must precede append even during collection callbacks.");
        };
        for (var index = 0; index < 301; index++) { await model.LoadAsync(CancellationToken.None); }
        Assert.AreSame(projection, model.HistoryReadings);
        Assert.AreEqual(0, resets);
        Assert.AreEqual(301, adds);
        Assert.AreEqual(1, removes);
        Assert.AreEqual(300, model.HistoryFrameCount);
        Assert.HasCount(300, model.HistoryReadings);
        Assert.AreEqual(1L, model.HistoryEvictedCount);
        Assert.AreEqual(1L, model.HistoryReadings[0].Sequence);
        Assert.AreEqual(300L, model.HistoryReadings[^1].Sequence);
        Assert.IsTrue(model.HistoryPayloadBytes is > 0 and <= InMemoryHistoryBuffer.MaximumPayloadBytes);
    }

    [TestMethod]
    public async Task NewSourceFrameExpiresOldHistoryWithoutAssumingDisplayClockEpoch()
    {
        var provider = new SuppliedProvider { Step = 300001 };
        await using var model = new MainViewModel(provider, new DisplayClock { Ticks = long.MaxValue / 2 });
        await model.LoadAsync(CancellationToken.None);
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(1, model.HistoryFrameCount);
        Assert.AreEqual(1L, model.HistoryReadings.Single().Sequence);
        Assert.AreEqual(1L, model.HistoryEvictedCount);
    }

    [TestMethod]
    public async Task FrameByteRejectionDoesNotFalsifyOtherwiseValidCurrentCards()
    {
        var provider = new SuppliedProvider { LargeFrame = true };
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Ready, model.State);
        Assert.HasCount(64, model.Cards);
        Assert.AreEqual("0", model.Cards[0].ValueText);
        Assert.AreEqual("FrameTooLarge", model.HistoryStatus);
        StringAssert.Contains(model.HistoryOverview, "could not be added");
        Assert.AreEqual(0, model.HistoryFrameCount);
    }

    [TestMethod]
    public async Task LateCancelledReadCannotAppendAndClearCannotRaceAnOwnedRefresh()
    {
        var provider = new SuppliedProvider();
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        provider.BeforeRead = async () => { entered.SetResult(); await release.Task; };
        var refresh = model.LoadAsync(CancellationToken.None);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.IsFalse(model.CanClearHistory);
            Assert.ThrowsExactly<InvalidOperationException>(model.ClearHistory);
            await model.CancelRefreshAsync();
            Assert.IsFalse(refresh.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await refresh.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.AreEqual(DashboardState.Cancelled, model.State);
        Assert.AreEqual(0L, model.HistoryReadings.Single().Sequence);
        provider.BeforeRead = null;
        await model.LoadAsync(CancellationToken.None);
        CollectionAssert.AreEqual(new long[] { 0, 2 }, model.HistoryReadings.Select(item => item.Sequence).ToArray());
    }

    [TestMethod]
    public async Task StopClearsHistoryReferencesAndDoesNotAllowRestart()
    {
        await using var model = new MainViewModel(new SuppliedProvider());
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(1, model.HistoryFrameCount);
        await model.StopAsync();
        Assert.HasCount(0, model.HistoryReadings);
        Assert.AreEqual(0, model.HistoryPayloadBytes);
        Assert.AreEqual(0, model.HistoryFrameCount);
        Assert.IsFalse(model.CanClearHistory);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => model.LoadAsync(CancellationToken.None));
        await model.StopAsync();
        Assert.AreEqual(DashboardState.Stopped, model.State);
    }

    [TestMethod]
    public async Task SuppliedWindowsReaderFlowsThroughProductionAdapterDashboardAndRamHistory()
    {
        var clock = new SourceClock();
        var reader = new SuppliedReader();
        var provider = new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5));
        await using var model = new MainViewModel(provider, clock);
        await model.LoadAsync(CancellationToken.None);
        Assert.IsNull(model.HistoryReadings.Single().Measurement.Value); // CPU warmup.
        reader.Cpu = new(new CpuCounters(170, 1200, 600), 1);
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(2, model.HistoryFrameCount);
        Assert.AreEqual(230d / 3, model.HistoryReadings[^1].Measurement.Value!.Value, 1e-10);
        Assert.AreEqual(MeasurementQuality.Measured, model.HistoryReadings[^1].Measurement.Quality);
        Assert.AreEqual("GetSystemTimes", model.HistoryReadings[^1].Capability.Api);
        model.SelectedHistoryMetric = "memory.physical.used.percent";
        Assert.IsTrue(model.HistoryReadings.All(item => item.Measurement.Value == 75));
        model.SelectedHistoryMetric = "battery.remaining";
        Assert.IsTrue(model.HistoryReadings.All(item => item.Measurement.Value == 0));
        Assert.AreEqual(6, reader.Calls); // Fake methods only; no real reader instantiated/native call.
    }

    [TestMethod]
    public async Task HistoryStatisticsIncludeRealZeroSkipMissingAndFollowSelectionAndClear()
    {
        var source = new SuppliedProvider(); await using var model = new MainViewModel(source);
        foreach (var value in new double[] { 0, 50, 100 })
        { source.Value = value; await model.LoadAsync(default); }
        StringAssert.Contains(model.HistoryStatistics, "Supplied test samples");
        StringAssert.Contains(model.HistoryStatistics, "Min 0 | Max 100 | Avg (sample mean) 50 %");
        StringAssert.Contains(model.HistoryStatistics, "3/3 numeric");
        model.SelectedHistoryMetric = "battery.remaining";
        StringAssert.Contains(model.HistoryStatistics, "No retained numeric samples");
        model.SelectedHistoryMetric = "cpu.utilization";
        StringAssert.Contains(model.HistoryStatistics, "Avg (sample mean) 50");
        model.ClearHistory(); Assert.AreEqual("No retained numeric samples.", model.HistoryStatistics);
        Assert.AreEqual(100d, model.Cards[0].Observation!.Measurement.Value);
    }

    [TestMethod]
    public async Task HistoryStatisticsDoNotMixMeasuredAndTestValuesOrOverflowFiniteMeans()
    {
        var source = new SuppliedProvider { Unit = "u", Value = double.MaxValue };
        await using var model = new MainViewModel(source);
        await model.LoadAsync(default); source.Value = -double.MaxValue; await model.LoadAsync(default);
        StringAssert.Contains(model.HistoryStatistics, "Avg (sample mean) 0 u");
        Assert.IsFalse(model.HistoryStatistics.Contains("Infinity", StringComparison.Ordinal));
        source.Value = 1; source.Quality = MeasurementQuality.Measured; await model.LoadAsync(default);
        Assert.AreEqual("Statistics unavailable: measured and test values are mixed.", model.HistoryStatistics);
    }

    private sealed class SuppliedProvider : IObservationProvider
    {
        public string Id => "supplied-dashboard/v1";
        public Guid Session { get; } = Guid.NewGuid();
        public long NextSequence { get; set; }
        public long Step { get; set; } = 2;
        public bool LargeFrame { get; init; }
        public double Value { get; set; }
        public string Unit { get; init; } = "%";
        public MeasurementQuality Quality { get; set; } = MeasurementQuality.Synthetic;
        public DateTimeOffset Utc { get; set; } = new(2026, 10, 22, 0, 0, 0, TimeSpan.Zero);
        public Func<Task>? BeforeRead { get; set; }
        public IReadOnlyList<MetricCapability> Capabilities => LargeFrame
            ? Array.AsReadOnly(Enumerable.Range(0, 64).Select(index => new MetricCapability($"metric{index:D2}", "%", "SuppliedApi", "test-only")).ToArray())
            : Array.AsReadOnly<MetricCapability>([new("cpu.utilization", Unit, "SuppliedApi", "test-only"),
                new("battery.remaining", "%", "SuppliedApi", "test-only")]);

        public async ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (BeforeRead is { } callback) { await callback(); } // Intentionally allows testing an ignored cancellation.
            var sequence = NextSequence++;
            return Array.AsReadOnly(Capabilities.Select((capability, index) => new MetricObservation(
                Session, "fixture-device", "fixture/v1", capability, sequence, 10 + sequence * Step,
                11 + sequence * Step, 1000, null, 0,
                new Measurement(capability.MetricId, !LargeFrame && index == 1 ? null : Value,
                    capability.Unit, Utc, Id,
                    !LargeFrame && index == 1 ? MeasurementQuality.Unavailable : Quality,
                    LargeFrame ? new string('Đ', 512) : index == 1 ? "MissingFixture" : null))).ToArray());
        }
    }

    private sealed class DisplayClock : TimeProvider
    {
        public long Ticks { get; set; } = 1000;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Ticks;
    }

    private sealed class SourceClock : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Interlocked.Increment(ref _ticks);
        public override DateTimeOffset GetUtcNow() => new(2026, 10, 22, 0, 0, 0, TimeSpan.Zero);
    }

    private sealed class SuppliedReader : IWindowsSystemReader
    {
        public CpuSnapshot Cpu { get; set; } = new(new CpuCounters(100, 1000, 500), 1);
        public int Calls { get; private set; }
        public WindowsReadResult<CpuSnapshot> ReadCpu() { Calls++; return new(Cpu); }
        public WindowsReadResult<PhysicalMemorySnapshot> ReadPhysicalMemory() { Calls++; return new(value: new(100, 25)); }
        public WindowsReadResult<BatterySnapshot> ReadBattery() { Calls++; return new(value: new(0, 0)); }
    }
}

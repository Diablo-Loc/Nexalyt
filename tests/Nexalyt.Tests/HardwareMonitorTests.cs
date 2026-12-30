using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize] // WPF BAML member caches are shared across STA fixtures.
public sealed class HardwareMonitorTests
{
    private static SensorDisplayRow Sample(string name, string unit, int seconds, double value = 64) =>
        new(name, value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), unit,
            "41", "84", "58", "Fixture", "Fixture", DateTimeOffset.UnixEpoch.AddSeconds(seconds))
        { PlotValue = value };

    [TestMethod]
    public void PlotUsesRawNumbersOnceAndBreaksOnMissingData()
    {
        var series = new MonitorSeries();
        var end = DateTimeOffset.UnixEpoch;
        var first = Sample("Test", "V", 0, 1.23456);
        series.Append(first, end);
        series.Append(first, end);
        series.Append(first with { PlotValue = null }, end);
        series.Append(Sample("Test", "V", 1), end.AddSeconds(1));
        Assert.AreEqual(2, series.Count);
        using var values = series.GetEnumerator();
        Assert.IsTrue(values.MoveNext());
        Assert.AreEqual(1.23456, values.Current.Value);
        Assert.IsTrue(values.MoveNext());
        Assert.IsTrue(values.Current.Break);
        series.Append(first, end.AddSeconds(62));
        Assert.AreEqual(0, series.Count);
        for (var i = 0; i < 300; i++)
        {
            var utc = end.AddSeconds(63).AddMilliseconds(i);
            series.Append(first with { Timestamp = utc }, utc);
        }
        Assert.IsTrue(series.Count <= 128);
    }

    private static IEnumerable<T> Visuals<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) { yield return match; }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (var child in Visuals<T>(VisualTreeHelper.GetChild(root, i))) { yield return child; }
        }
    }

    private static HardwareMonitorView CreateView(bool compact = false)
    {
        var view = new HardwareMonitorView { FontFamily = new FontFamily("Segoe UI"), Background = new SolidColorBrush(Color.FromRgb(7, 12, 22)) };
        view.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Nexalyt;component/Themes/Dashboard.xaml", UriKind.Relative) });
        if (!compact) { view.All.IsChecked = true; }
        return view;
    }

    private static void Layout(HardwareMonitorView view, int width = 1024, int height = 630)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
    }

    [STATestMethod]
    [DataRow(1024, 630)]
    [DataRow(320, 540)]
    [DataRow(690, 270)]
    public void SuppliedReadingsVirtualizeAndKeepScrollDuringUpdates(int width, int height)
    {
        var view = CreateView();
        view.DataContext = new { LiveIndicator = "Dữ liệu thử", PortableSensorStatus = "Fixture" };
        var group = new SensorDisplayGroup("CPU");
        var gpu = new SensorDisplayGroup("GPU · Fixture");
        var cores = new SensorDisplayGroup("CPU · Từng nhân");
        cores.ReplaceRows(Enumerable.Range(1, 300).Select(i => Sample($"Nhiệt nhân {i}", "°C", 0)).ToList());
        var readings = new[] { group, gpu, cores };
        void Frame(int second)
        {
            double V(double value, int seed) => Math.Round(value + Math.Sin(second * .47 + seed) * 3 + Math.Cos(second * 1.3 + seed) * 2);
            group.ReplaceRows([Sample("Nhiệt CPU package", "°C", second, V(64, 0)), Sample("Tải CPU", "%", second, V(36, 1)),
                Sample("Xung hiệu dụng trung bình", "MHz", second, V(33, 2) * 100), Sample("Công suất CPU", "W", second, V(32, 3))]);
            gpu.ReplaceRows([Sample("Nhiệt nhân GPU", "°C", second, V(65, 4)), Sample("Nhiệt điểm nóng GPU", "°C", second, V(74, 5)),
                Sample("Nhiệt bộ nhớ GPU", "°C", second, V(79, 6)), Sample("Tải GPU", "%", second, V(75, 7))]);
            view.Present(readings);
        }
        for (var i = 0; i < 61; i++) { Frame(i); }
        Layout(view, width, height);
        var scroll = view.TableScroll;
        Assert.IsGreaterThan(10000d, scroll.ScrollableHeight);
        Assert.AreEqual(0d, scroll.ScrollableWidth);
        var panel = Visuals<VirtualizingStackPanel>(scroll).Single();
        Assert.IsTrue(panel.Children.Count is > 0 and < 60);
        Assert.AreEqual(width >= 870, view.TrendWidth > 0);
        Assert.AreEqual(width >= 680, view.StatsWidth > 0);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        scroll.ScrollToVerticalOffset(2100);
        Layout(view, width, height);
        var offset = scroll.VerticalOffset;
        Assert.IsGreaterThan(1000d, offset);
        var first = view.Readings.Items[1];
        Frame(61);
        Layout(view, width, height);
        Assert.AreSame(first, view.Readings.Items[1]);
        Assert.AreEqual(offset, scroll.VerticalOffset, 1);
        scroll.ScrollToEnd();
        Layout(view, width, height);
        Assert.AreEqual(scroll.ScrollableHeight, scroll.VerticalOffset, 1);
        view.Present([]);
        Assert.AreEqual(0, view.Readings.Items.Count);
        Frame(62);
        Layout(view, width, height);
        var reopened = (MonitorReading)view.Readings.Items[1];
        Assert.AreEqual(1, reopened.Series.Count);
        Assert.IsGreaterThan(1000d, scroll.VerticalOffset);
    }

    [STATestMethod]
    public void CompactShowsDistinctAdaptersAndSearchReachesHiddenCpuBranches()
    {
        var view = CreateView(compact: true);
        var cpu = new SensorDisplayGroup("CPU");
        var cores = new SensorDisplayGroup("CPU · Từng nhân");
        var gpuA = new SensorDisplayGroup("GPU · A");
        var gpuB = new SensorDisplayGroup("GPU · B");
        var temperature = Sample("Nhiệt CPU package", "°C", 1);
        var load = Sample("Tải toàn CPU", "%", 1) with { MetricId = "cpu.utilization" };
        var gpu = Sample("VRAM", "MiB", 1) with { MetricId = "gpu.nvidia.memory.used" };
        cpu.ReplaceRows([temperature, load, Sample("Điện áp", "V", 1)]);
        cores.ReplaceRows([Sample("Nhiệt nhân 1", "°C", 1)]);
        gpuA.ReplaceRows([gpu]);
        gpuB.ReplaceRows([gpu]);
        SensorDisplayGroup[] groups = [cpu, cores, gpuA, gpuB];
        view.Present(groups);
        Layout(view, 320, 520);
        Assert.IsTrue(view.Compact.IsChecked);
        Assert.AreEqual(4, view.Readings.Items.OfType<MonitorReading>().Count());
        gpuA.ReplaceRows([gpu with { Current = "N/A", PlotValue = null }]);
        view.Present(groups);
        Assert.AreEqual(3, view.Readings.Items.OfType<MonitorReading>().Count());
        view.Search.Text = "nhiet nhan";
        Assert.AreEqual(cores.Name, view.Readings.Items.OfType<MonitorReading>().Single().Device);
        view.All.IsChecked = true;
        Layout(view);
        Assert.AreEqual(6, view.Readings.Items.OfType<MonitorReading>().Count());
        Assert.IsTrue(view.Readings.Items.OfType<MonitorSection>().Single(x => x.Name == cores.Name).Nested);
        var header = view.Readings.Items[0];
        var sectionButton = Visuals<Button>(view.TableScroll).First(b => ReferenceEquals(b.DataContext, header));
        sectionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.IsFalse(view.Readings.Items.OfType<MonitorSection>().Any(x => x.Name == cores.Name));
        view.Compact.IsChecked = true;
        view.Devices.SelectedIndex = 1;
        Assert.IsTrue(view.All.IsChecked);
        Assert.AreEqual(3, view.Readings.Items.OfType<MonitorReading>().Count());
    }

    [STATestMethod]
    [DataRow(320)]
    [DataRow(720)]
    [DataRow(1100)]
    public void CompactHeadersSwitchOnlyTheirDeviceBetweenPrimaryAndFull(int width)
    {
        var view = CreateView(compact: true);
        view.DataContext = new { LiveIndicator = "Dữ liệu thử", PortableSensorStatus = "Fixture" };
        var cpu = new SensorDisplayGroup("CPU");
        var cores = new SensorDisplayGroup("CPU · Từng nhân");
        var threads = new SensorDisplayGroup("CPU · Từng luồng");
        var gpu = new SensorDisplayGroup("GPU · A");
        var ram = new SensorDisplayGroup("RAM");
        cpu.ReplaceRows([Sample("Điện áp", "V", 1), Sample("Nhiệt CPU package", "°C", 1)]);
        cores.ReplaceRows([Sample("Nhiệt nhân 1", "°C", 1)]);
        threads.ReplaceRows([Sample("Xung hiệu dụng 0:1", "MHz", 1, 2200)]);
        gpu.ReplaceRows([Sample("VRAM", "MiB", 1) with { MetricId = "gpu.nvidia.memory.used" }, Sample("Bus", "MHz", 1)]);
        ram.ReplaceRows([Sample("DIMM 1", "°C", 1)]);
        SensorDisplayGroup[] groups = [cpu, cores, threads, gpu, ram];
        view.Present(groups);
        void Render()
        {
            Layout(view, width, 880);
            Assert.AreEqual(0d, view.TableScroll.ScrollableWidth);
            var bitmap = new RenderTargetBitmap(width, 880, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(view);
        }
        MonitorSection Section(string name) => view.Readings.Items.OfType<MonitorSection>().Single(s => s.Name == name);
        MonitorReading[] Rows() => view.Readings.Items.OfType<MonitorReading>().ToArray();
        void Toggle(string name)
        {
            var section = Section(name);
            var button = Visuals<Button>(view.TableScroll).Single(b => ReferenceEquals(b.DataContext, section));
            Assert.IsTrue(button.IsEnabled);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Render();
        }
        Render();
        var primary = Rows();
        Assert.AreEqual(3, primary.Length);
        Assert.IsFalse(Section("CPU").Expanded);
        Assert.IsFalse(Section("RAM").CanToggle);
        Toggle("CPU");
        Assert.AreEqual(6, Rows().Length);
        Assert.AreSame(primary[0], Rows()[0]);
        Assert.IsTrue(Section(cores.Name).Nested);
        Assert.IsFalse(Section(threads.Name).CanToggle);
        Toggle(gpu.Name);
        Assert.AreEqual(7, Rows().Length);
        Toggle("CPU");
        Assert.AreEqual(4, Rows().Length);
        Assert.IsTrue(Section(gpu.Name).Expanded);
        view.Search.Text = "nhiet nhan";
        Assert.AreEqual(cores.Name, Rows().Single().Device);
        view.Search.Clear();
        Assert.IsTrue(Section(gpu.Name).Expanded);
        view.Compact.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CollectionAssert.AreEqual(primary, Rows());
        Render();
        Toggle("CPU");
        view.All.IsChecked = true;
        Assert.AreEqual(7, Rows().Length);
        view.Compact.IsChecked = true;
        CollectionAssert.AreEqual(primary, Rows());
    }

    [STATestMethod]
    public void LargeCompactExpansionKeepsPinnedCoreAndLiveScroll()
    {
        var view = CreateView(compact: true);
        var cpu = new SensorDisplayGroup("CPU");
        var cores = new SensorDisplayGroup("CPU · Từng nhân");
        cpu.ReplaceRows([Sample("Nhiệt CPU package", "°C", 1)]);
        void Frame(int second)
        {
            cores.ReplaceRows(Enumerable.Range(1, 160).Select(i => Sample($"Nhiệt nhân {i}", "°C", second)).ToList());
            view.Present([cpu, cores]);
            Layout(view);
        }
        void Click(object item)
        {
            Visuals<Button>(view.TableScroll).First(b => ReferenceEquals(b.DataContext, item))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout(view);
        }
        Frame(1);
        Click(view.Readings.Items[0]);
        Assert.AreEqual(161, view.Readings.Items.OfType<MonitorReading>().Count());
        var firstCore = (MonitorReading)view.Readings.Items[3];
        Click(firstCore);
        Assert.IsTrue(firstCore.Pinned);
        view.TableScroll.ScrollToVerticalOffset(1400);
        Layout(view);
        var offset = view.TableScroll.VerticalOffset;
        Assert.IsGreaterThan(1000d, offset);
        Frame(2);
        Assert.AreEqual(offset, view.TableScroll.VerticalOffset, 1);
        view.TableScroll.ScrollToTop();
        Layout(view);
        Click(view.Readings.Items[0]);
        Assert.AreEqual(2, view.Readings.Items.OfType<MonitorReading>().Count());
        Assert.AreSame(firstCore, view.Readings.Items[3]);
        Assert.AreEqual(2, firstCore.Series.Count);
    }

    [STATestMethod]
    public void CompactIncludesNamedThermalsOutsideBoardAndMarksManualSnapshots()
    {
        var view = CreateView(compact: true);
        var device = new SensorDisplayGroup("Cảm biến · Fixture");
        var snapshot = Sample("PCH · Intel HM770", "°C", 0) with { Source = "Intel HM770 DTS · PawnIO", PlotValue = null };
        device.ReplaceRows([snapshot, Sample("System", "°C", 0), Sample("VRM MOS", "°C", 0),
            Sample("Chipset", "°C", 0), Sample("System limit", "°C", 0), Sample("System Fan", "RPM", 0)]);
        view.Present([device]);
        var rows = view.Readings.Items.OfType<MonitorReading>().ToList();
        Assert.AreEqual(4, rows.Count);
        var pch = rows.Single(r => r.Name.Contains("HM770", StringComparison.Ordinal));
        StringAssert.Contains(pch.Name, snapshot.Timestamp!.Value.ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture));
        Assert.AreEqual(0, pch.Series.Count);
        Assert.AreEqual(Visibility.Collapsed, view.ReadAcer.Visibility);
    }

    [STATestMethod]
    public void CompactKeepsBoardAndFirmwareChannelsSeparateWithoutReadingIcons()
    {
        var view = CreateView(compact: true);
        var board = new SensorDisplayGroup("Bo mạch chủ · Fixture");
        var gpu = new SensorDisplayGroup("GPU · Fixture");
        var cpu = new SensorDisplayGroup("CPU");
        var zone = Sample("ACPI · _TZ.TZ01", "°C", 1, 55.1) with { MetricId = "thermal.acpi.zone.temperature" };
        var pch = Sample("PCH", "°C", 1);
        var unavailable = pch with { Current = "N/A", PlotValue = null };
        cpu.ReplaceRows([Sample("CPU Package", "°C", 1)]);
        gpu.ReplaceRows([Sample("Nhiệt điểm nóng GPU", "°C", 1) with { MetricId = "gpu.nvidia.hotspot.temperature" }]);
        board.ReplaceRows([zone, unavailable]);
        SensorDisplayGroup[] groups = [gpu, cpu, board];
        view.Present(groups);
        string[] BoardNames() => view.Readings.Items.OfType<MonitorReading>().Where(r => r.Device == board.Name)
            .Select(r => r.Key.Name).ToArray();
        CollectionAssert.AreEqual(new[] { zone.Name }, BoardNames());
        board.ReplaceRows([zone, pch]);
        view.Present(groups);
        CollectionAssert.AreEqual(new[] { zone.Name, "PCH" }, BoardNames());
        board.ReplaceRows([zone, pch, Sample("System Temperature", "°C", 2), Sample("System 2", "°C", 2),
            Sample("VR MOS", "°C", 2), Sample("VRM", "°C", 2), Sample("System high limit", "°C", 2)]);
        view.Present(groups);
        Layout(view, 1060, 950);
        CollectionAssert.AreEqual(new[] { zone.Name, "PCH", "System Temperature", "System 2", "VR MOS", "VRM" }, BoardNames());
        CollectionAssert.AreEqual(new[] { cpu.Name, board.Name, gpu.Name }, view.Readings.Items.OfType<MonitorSection>().Select(s => s.Name).ToArray());
        var paths = Visuals<System.Windows.Shapes.Path>(view.TableScroll).Where(p => p.DataContext is MonitorReading).ToList();
        Assert.AreEqual(8, paths.Count);
        Assert.IsTrue(paths.All(p => p.Parent is Button button && button.Content == p));
        view.All.IsChecked = true;
        CollectionAssert.Contains(BoardNames(), "System high limit");
    }

    [STATestMethod]
    public void CompactRetainsThermalsCoolingAndRatesWithoutHoverPanels()
    {
        var view = CreateView(compact: true);
        var cpu = new SensorDisplayGroup("CPU");
        cpu.ReplaceRows([Sample("CPU Package", "°C", 0), Sample("CPU Package", "W", 0),
            Sample("Xung hiệu dụng trung bình", "MHz", 0), Sample("Điện áp", "V", 0)]);
        var gpu = new SensorDisplayGroup("GPU");
        gpu.ReplaceRows([Sample("VRAM", "°C", 0) with { MetricId = "gpu.nvidia.memory.temperature" },
            Sample("Junction", "°C", 0) with { MetricId = "gpu.nvidia.memory.junction.temperature" },
            Sample("Hotspot", "°C", 0) with { MetricId = "gpu.nvidia.hotspot.temperature" },
            Sample("Power", "W", 0) with { MetricId = "gpu.nvidia.power" }]);
        var board = new SensorDisplayGroup("Bo mạch chủ");
        board.ReplaceRows([Sample("PCH", "°C", 0), Sample("Quạt 1", "RPM", 0), Sample("Quạt 2", "RPM", 0)]);
        var ram = new SensorDisplayGroup("RAM");
        ram.ReplaceRows([Sample("DIMM 1", "°C", 0), Sample("DIMM 2", "°C", 0)]);
        var disk = new SensorDisplayGroup("Ổ vật lý");
        disk.ReplaceRows([Sample("Read", "MiB/s", 0) with { MetricId = "storage.device.read.rate" },
            Sample("Write", "MiB/s", 0) with { MetricId = "storage.device.write.rate" }]);
        view.Present([cpu, gpu, ram, board, disk]);
        Layout(view);
        var rows = view.Readings.Items.OfType<MonitorReading>().ToArray();
        Assert.AreEqual(14, rows.Length);
        Assert.IsFalse(rows.Any(r => r.Key.Unit == "V"));
        var controls = Visuals<Button>(view.TableScroll).Where(b => b.DataContext is MonitorReading or MonitorSection).ToList();
        Assert.IsTrue(controls.Count > 0);
        Assert.IsTrue(controls.All(button => button.ToolTip is null));
        var pin = controls.Single(button => button.DataContext == rows[0]);
        Assert.IsInstanceOfType<System.Windows.Shapes.Path>(pin.Content);
        var data = Visuals<DockPanel>(view.TableScroll).Single(panel => panel.DataContext == rows[0] &&
            System.Windows.Automation.AutomationProperties.GetName(panel) == rows[0].Caption);
        StringAssert.Contains(System.Windows.Automation.AutomationProperties.GetHelpText(data), "Fixture");
        Assert.AreEqual(1, Visuals<MonitorPlot>(view.TableScroll).Count(plot => plot.DataContext == rows[0]));
        view.All.IsChecked = true;
        Assert.AreEqual(15, view.Readings.Items.OfType<MonitorReading>().Count());
    }

    [STATestMethod]
    public void SearchAndSourceControlsKeepAccessibleNamesWithoutHoverPopups()
    {
        var view = CreateView(compact: true);
        view.Search.Text = "CPU";
        view.Info.IsChecked = true;
        Layout(view);
        Assert.IsTrue(Visuals<FrameworkElement>(view).All(element => element.ToolTip is null));
        Assert.AreEqual("Ctrl+F", System.Windows.Automation.AutomationProperties.GetAcceleratorKey(view.Search));
        var buttons = Visuals<Button>(view).Where(button => button.Content is "×").ToList();
        Assert.AreEqual(2, buttons.Count);
        Assert.IsTrue(buttons.All(button => !string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(button))));
        view.Clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.AreEqual(string.Empty, view.Search.Text);
        buttons.Single(button => button != view.Clear).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.IsFalse(view.Info.IsChecked);
    }

    [STATestMethod]
    public void SameNameAndUnitFromDifferentSourcesDoNotShareHistoryWhenReordered()
    {
        var view = CreateView();
        var cpu = new SensorDisplayGroup("CPU");
        var a = Sample("Core", "°C", 0);
        var b = a with { Source = "Other", PlotValue = 72 };
        cpu.ReplaceRows([a, b]);
        view.Present([cpu]);
        var first = (MonitorReading)view.Readings.Items[1];
        var second = (MonitorReading)view.Readings.Items[2];
        cpu.ReplaceRows([b, a with { Timestamp = DateTimeOffset.UnixEpoch.AddSeconds(1) }]);
        view.Present([cpu]);
        Assert.AreSame(first, view.Readings.Items[2]);
        Assert.AreSame(second, view.Readings.Items[1]);
        Assert.AreEqual(2, first.Series.Count);
        Assert.AreEqual(1, second.Series.Count);
    }

    [STATestMethod]
    public void PinsAreDeviceSpecificAndFiltersSupportVietnameseWithoutAccents()
    {
        var view = CreateView();
        var cpu = new SensorDisplayGroup("CPU");
        var gpu = new SensorDisplayGroup("GPU");
        var sensor = Sample("Nhiệt độ", "°C", 0);
        cpu.ReplaceRows([sensor, Sample("Tải CPU", "%", 0)]);
        gpu.ReplaceRows([sensor]);
        view.Present([cpu, gpu]);
        Layout(view);
        var first = (MonitorReading)view.Readings.Items[1];
        void Click(object item)
        {
            var button = Visuals<Button>(view.TableScroll).Single(b => ReferenceEquals(b.DataContext, item));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout(view);
        }
        var height = view.TableScroll.ExtentHeight;
        Click(first);
        Assert.IsTrue(first.Pinned);
        Assert.AreEqual(height, view.TableScroll.ExtentHeight);
        view.Pins.IsChecked = true;
        Assert.AreEqual(2, view.Readings.Items.Count);
        view.Present([]);
        view.Present([cpu, gpu]);
        Assert.IsTrue(((MonitorReading)view.Readings.Items[1]).Pinned);
        view.All.IsChecked = true;
        view.Search.Text = "nhiet do";
        Assert.AreEqual(4, view.Readings.Items.Count);
        view.Devices.SelectedIndex = 2;
        Assert.AreEqual(2, view.Readings.Items.Count);
        Assert.IsFalse(((MonitorReading)view.Readings.Items[1]).Pinned);
        Layout(view);
        Click(view.Readings.Items[0]);
        Assert.AreEqual(1, view.Readings.Items.Count);
        Click(view.Readings.Items[0]);
        Assert.AreEqual(2, view.Readings.Items.Count);
        view.Search.Clear();
        view.Devices.SelectedIndex = 0;
        view.Heat.IsChecked = true;
        Assert.AreEqual(4, view.Readings.Items.Count);
        view.Search.Text = "none";
        Assert.AreEqual(0, view.Readings.Items.Count);
        view.Reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.AreEqual(5, view.Readings.Items.Count);
    }
}

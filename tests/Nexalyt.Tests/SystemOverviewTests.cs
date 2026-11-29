using System.Buffers.Binary;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize] // WPF XAML/resource caches are shared across the STA layout fixtures.
public sealed class SystemOverviewTests
{
    private static readonly string[] ExpectedValues = ["Windows fixture 99.1", "Arm64", "X64", ".NET fixture", "2"];
    private static readonly string[] PartialValues = ["N/A", "N/A", "X64", "N/A", "N/A"];
    private static readonly string[] HomeCardNames = ["OverviewCpuCard", "OverviewRamCard", "OverviewGpuCard"];
    private static readonly DateTimeOffset CaptureTime = new(2026, 11, 4, 7, 0, 0, TimeSpan.FromHours(7));

    [TestMethod]
    public void SnapshotReadsEachSuppliedFieldOnceWithoutParsingOrPolling()
    {
        var calls = 0;
        var overview = SystemOverview.Read(() => { calls++; return " Windows fixture 99.1 "; },
            () => { calls++; return "Arm64"; }, () => { calls++; return "X64"; },
            () => { calls++; return ".NET fixture"; }, () => { calls++; return 2; }, CaptureTime);
        Assert.AreEqual(CaptureTime.ToUniversalTime(), overview.CapturedAtUtc);
        CollectionAssert.AreEqual(ExpectedValues, overview.Entries.Select(entry => entry.Value).ToArray());
        Assert.IsTrue(overview.Entries.All(entry => entry.Status == "Reported"));
        for (var i = 0; i < 1000; i++) { Assert.HasCount(5, overview.Entries); }
        Assert.AreEqual(5, calls);
        Assert.AreSame(overview.Entries[0], overview.PlatformEntries[0]);
        Assert.AreSame(overview.Entries[1], overview.PlatformEntries[1]);
        var boundary = SystemOverview.Read(() => new string('x', 256), () => "X64", () => "X64", () => ".NET", () => -1, CaptureTime);
        Assert.AreEqual(256, boundary.Entries[0].Value.Length);
        Assert.AreEqual("N/A", boundary.Entries[^1].Value);
        StringAssert.Contains(overview.Notice, "not physical cores");
        StringAssert.Contains(overview.Entries[^1].Scope, "affinity and CPU quotas");
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<SystemOverviewEntry>)overview.Entries).Clear());
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    public void MissingAndUnsafeMetadataRemainUnavailableWhileOtherFieldsSurvive(int scenario)
    {
        string? input = scenario switch { 0 => null, 1 => "", 2 => " ", 3 => "bad\nline", 4 => "bad\u202Etext", _ => "bad\uD800text" };
        var overview = SystemOverview.Read(() => input, () => throw new UnauthorizedAccessException("private-path"),
            () => "X64", () => new string('x', 257), () => 0, CaptureTime);
        CollectionAssert.AreEqual(PartialValues, overview.Entries.Select(entry => entry.Value).ToArray());
        Assert.AreEqual("Reported", overview.Entries[2].Status);
        Assert.IsTrue(overview.Entries.Where((_, i) => i != 2).All(entry => entry.Status == "Unavailable"));
        Assert.IsFalse(string.Join("", overview.Entries).Contains("private-path", StringComparison.Ordinal));
        Assert.IsTrue(overview.Entries.All(entry => entry.Value.Length <= 256));
    }

    [STATestMethod]
    public void ActualOverviewMarkupShowsSuppliedMetadataAndDefaultIsUnavailableWithoutCapture()
    {
        // No Window.Show, hardware reader, live API, power listener or startup routine is invoked.
        var root = XElement.Load(System.IO.Path.Combine(FindRoot(), "src/Nexalyt.Desktop/MainWindow.xaml"));
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var fragment = root.Descendants(wpf + "GroupBox").Single(element => (string?)element.Attribute(x + "Name") == "SystemOverviewPanel");
        fragment.SetAttributeValue(XNamespace.Xmlns + "x", x.NamespaceName);
        fragment.SetAttributeValue(XNamespace.Xmlns + "local", "clr-namespace:Nexalyt.Desktop;assembly=Nexalyt");
        fragment.AddFirst(new XElement(wpf + "GroupBox.Resources",
            new XElement(wpf + "ResourceDictionary", new XAttribute("Source", "pack://application:,,,/Nexalyt;component/Themes/Dashboard.xaml"))));
        // The standalone card does not have the shell's layout and click handlers.
        fragment.DescendantsAndSelf().Attributes().Where(attribute => attribute.Name.LocalName is "Click" or "SizeChanged").Remove();
        var view = (GroupBox)XamlReader.Parse(fragment.ToString());
        var inventory = new WindowsOverviewInventory("Windows fixture", "Test processor",
            new(8, 16, 16L * 1024 * 1024 * 1024, "DDR5", 4800, 3600, 2), ["Adapter A", "Adapter B", "Adapter C"],
            new("C:", 512L * 1024 * 1024 * 1024, "128 GiB", "NTFS"));
        var overview = SystemOverview.Read(() => "Microsoft Windows 10.0.22631", () => "X64", () => "X64", () => ".NET fixture",
            () => 8, CaptureTime, inventory);
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System), systemOverview: overview);
        var missingModel = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        try
        {
            view.DataContext = model;
            view.Measure(new Size(480, 2000)); view.Arrange(new Rect(0, 0, 480, 2000)); view.UpdateLayout();
            var panel = (StackPanel)view.Content;
            var rows = panel.Children.OfType<DockPanel>().ToArray();
            Assert.HasCount(5, rows);
            Assert.AreEqual("Windows", ((TextBlock)rows[0].Children[1]).Text);
            Assert.AreEqual("Windows fixture · x64", ((TextBlock)rows[0].Children[2]).Text);
            Assert.AreEqual(inventory.Cpu, ((TextBlock)rows[1].Children[2]).Text);
            Assert.AreEqual(inventory.Gpu, ((TextBlock)rows[2].Children[2]).Text);
            Assert.AreEqual(inventory.Ram, ((TextBlock)rows[3].Children[2]).Text);
            Assert.AreEqual(inventory.Volume, ((TextBlock)rows[4].Children[2]).Text);
            Assert.AreEqual("Adapter A\nAdapter B\nAdapter C", model.Overview.GpuInventoryDetails);
            Assert.AreEqual("Test processor", model.OverviewCpuModel);
            Assert.AreEqual("8 nhân · 16 luồng", model.Overview.ProcessorTopology);
            Assert.AreEqual("16 GiB lắp đặt", model.Overview.InstalledMemory);
            Assert.AreEqual("DDR5 · 4800 MT/s", model.Overview.MemoryConfiguration);
            Assert.AreEqual("NTFS", model.Overview.VolumeFileSystem);
            Assert.AreEqual("128 GiB", model.Overview.VolumeFreeCapacity);
            Assert.AreEqual("N/A", model.OverviewCpuClock);
            Assert.AreEqual("4800 MT/s", model.OverviewRamSpeed);
            Assert.AreEqual(2, model.Overview.MemoryDeviceCount);
            Assert.HasCount(0, model.OverviewDimmTemperatures);
            Assert.AreEqual("Adapter A", model.OverviewGpuStatus);
            model.SelectedOverviewGpuKey = model.OverviewGpuChoices[1].Key;
            Assert.AreEqual("Adapter B", model.OverviewGpuStatus);
            Assert.IsNull(model.OverviewGpu);
            Assert.AreEqual("N/A", model.OverviewGpuMemory);
            Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.IsFalse(model.DiagnosticsEnabled);
            view.DataContext = missingModel;
            view.UpdateLayout();
            Assert.IsTrue(rows.All(row => ((TextBlock)row.Children[2]).Text == "N/A"));
            Assert.IsTrue(((MainViewModel)view.DataContext).Overview.Entries.All(entry => entry.Status == "Unavailable" && entry.Value == "N/A"));
            Assert.IsNull(((MainViewModel)view.DataContext).Overview.CapturedAtUtc);
        }
        finally { view.DataContext = null; model.DisposeAsync().AsTask().GetAwaiter().GetResult(); missingModel.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
    }

    [STATestMethod]
    [DataRow(620d, 210d, 0)]
    [DataRow(1000d, 210d, 2)]
    [DataRow(620d, 210d, 2)]
    [DataRow(620d, 210d, 1)]
    [DataRow(620d, 210d, 4)]
    public void HomeSensorCardsStayEqualAndKeepReadingsInsideAtSmallAndLargeSizes(double width, double height, int modules)
    {
        // Load the real three-card fragment, without Window.Loaded, startup work or modal close flows.
        var root = XElement.Load(System.IO.Path.Combine(FindRoot(), "src/Nexalyt.Desktop/MainWindow.xaml"));
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var fragment = root.Descendants(wpf + "UniformGrid").Single(element => (string?)element.Attribute(x + "Name") == "OverviewKpis");
        fragment.DescendantsAndSelf().Attributes().Where(attribute => attribute.Name.LocalName is "SizeChanged").Remove();
        foreach (var element in fragment.Descendants().Where(element => element.Name.NamespaceName == "clr-namespace:Nexalyt.Desktop"))
        {
            element.Name = XName.Get(element.Name.LocalName, "clr-namespace:Nexalyt.Desktop;assembly=Nexalyt");
        }
        var wrapper = new XElement(wpf + "Grid", new XAttribute(XNamespace.Xmlns + "x", x.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "local", "clr-namespace:Nexalyt.Desktop;assembly=Nexalyt"),
            new XElement(wpf + "Grid.Resources", new XElement(wpf + "ResourceDictionary",
                new XAttribute("Source", "pack://application:,,,/Nexalyt;component/Themes/Dashboard.xaml"))), fragment);
        var view = (Grid)XamlReader.Parse(wrapper.ToString(SaveOptions.DisableFormatting));
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System), privatePreview: true);
        try
        {
            if (modules > 0)
            {
                model.PresentPortableSensors(new(0, System.Diagnostics.Stopwatch.GetTimestamp(), 0, 1024, true, "Ready",
                    Enumerable.Range(0, modules).Select(i => new PortableSensorValue($"/memory/dimm/{i}", "Owned DIMM fixture",
                        "Temperature", $"DIMM #{i}", $"/memory/dimm/{i}/temperature/0", 40 + i)).ToArray()));
            }
            view.DataContext = model;
            view.Measure(new Size(width, height)); view.Arrange(new Rect(0, 0, width, height)); view.UpdateLayout();
            var kpis = (System.Windows.Controls.Primitives.UniformGrid)view.Children[0];
            var cards = HomeCardNames
                .Select(name => kpis.Children.OfType<GroupBox>().Single(card => card.Name == name)).ToArray();
            Assert.AreEqual(cards[0].ActualWidth, cards[1].ActualWidth, 1d);
            Assert.AreEqual(cards[0].ActualWidth, cards[2].ActualWidth, 1d);
            Assert.AreEqual(cards[0].ActualHeight, cards[1].ActualHeight, 1d);
            Assert.AreEqual(cards[0].ActualHeight, cards[2].ActualHeight, 1d);
            foreach (var card in cards)
            {
                Assert.IsTrue(card.ActualWidth > 150);
                Assert.IsTrue(((Grid)card.Content).ActualWidth <= card.ActualWidth);
            }
            Assert.AreEqual("RamTemperatureRows", fragment.Descendants(wpf + "ItemsControl").Single().Attribute(x + "Name")?.Value);
            StringAssert.Contains(fragment.Descendants(wpf + "ListBox").Single().Attribute("ItemsSource")!.Value, "HomeGpuChoices");
            var temperatures = (ItemsControl)LogicalTreeHelper.FindLogicalNode(view, "RamTemperatureRows");
            Assert.AreEqual(modules, temperatures.Items.Count);
            if (modules == 2)
            {
                var cpuContent = (Grid)cards[0].Content; var ramContent = (Grid)cards[1].Content;
                var cpuReadings = (System.Windows.Controls.Primitives.UniformGrid)cpuContent.Children.OfType<Border>().Single().Child;
                for (var i = 0; i < 2; i++)
                {
                    var expected = (FrameworkElement)cpuReadings.Children[i];
                    var actual = (FrameworkElement)temperatures.ItemContainerGenerator.ContainerFromIndex(i);
                    Assert.IsNotNull(actual);
                    var item = (StackPanel)System.Windows.Media.VisualTreeHelper.GetChild(actual, 0);
                    var reading = item.Children.OfType<TextBlock>().Single();
                    UiText.Localize(reading);
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.DataBind);
                    var renderedText = new System.Windows.Documents.TextRange(reading.ContentStart, reading.ContentEnd).Text;
                    Assert.AreEqual((40 + i).ToString(System.Globalization.CultureInfo.InvariantCulture) + " °C", renderedText,
                        "Temperature units must survive the application's localization pass.");
                    var cpuCenter = expected.TransformToAncestor(cpuContent).Transform(new Point(expected.ActualWidth / 2, expected.ActualHeight / 2));
                    var ramCenter = actual.TransformToAncestor(ramContent).Transform(new Point(actual.ActualWidth / 2, actual.ActualHeight / 2));
                    Assert.AreEqual(cpuCenter.X, ramCenter.X, 1d, "RAM temperatures must follow the same column centers as CPU readings.");
                    Assert.AreEqual(cpuCenter.Y, ramCenter.Y, 1d, "Supplementary readings must share the same baseline.");
                }
            }
            Assert.IsFalse(model.CanStartMonitoring); // Layout fixture never activates hardware.
        }
        finally
        {
            view.DataContext = null;
            Assert.IsTrue(model.DisposeAsync().AsTask().IsCompletedSuccessfully);
        }
    }

    [TestMethod]
    public void WindowsClientNameUsesKnownBuildWithoutRenamingServers()
    {
        Assert.AreEqual("Windows 11 Home Single Language\n23H2 · Build 22631.6199",
            WindowsOverviewInventory.FormatWindowsLabel("Windows 10 Home Single Language", "Client", "23H2", 22631, 6199));
        Assert.AreEqual("Windows Server\nBuild 26100",
            WindowsOverviewInventory.FormatWindowsLabel("Windows Server", "Server", null, 26100, null));
        Assert.IsNull(WindowsOverviewInventory.FormatWindowsLabel(null, "Client", null, 22631, null));
    }

    [TestMethod]
    public void CpuAndRamUseValidatedFirmwareRecordsAndRejectTruncatedData()
    {
        var cpu = new byte[0x30]; cpu[0] = 4; cpu[1] = 0x30; cpu[0x18] = 0x40; cpu[0x23] = 14; cpu[0x25] = 20;
        var ram = new byte[0x22]; ram[0] = 17; ram[1] = 0x22; ram[0x12] = 0x22;
        BinaryPrimitives.WriteUInt16LittleEndian(cpu.AsSpan(0x16), 3600);
        BinaryPrimitives.WriteUInt16LittleEndian(ram.AsSpan(0x0C), 8192);
        BinaryPrimitives.WriteUInt16LittleEndian(ram.AsSpan(0x20), 4800);
        var table = new byte[] { 0, 3, 4, 0, 0, 0, 0, 0 }
            .Concat(cpu).Concat(new byte[2]).Concat(ram).Concat(new byte[2]).Concat(ram)
            .Concat(new byte[] { 0, 0, 127, 4, 0, 0, 0, 0 }).ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(table.AsSpan(4), table.Length - 8);
        var decoded = WindowsOverviewInventory.DecodeFirmware(table);
        Assert.IsNotNull(decoded);
        Assert.AreEqual(14, decoded.Cores);
        Assert.AreEqual(20, decoded.Threads);
        Assert.AreEqual(16L * 1024 * 1024 * 1024, decoded.Bytes);
        Assert.AreEqual("DDR5", decoded.MemoryType);
        Assert.AreEqual(4800u, decoded.Speed);
        Assert.AreEqual((ushort)3600, decoded.BootClockMHz);
        Assert.AreEqual(2, decoded.MemoryDeviceCount);
        Assert.IsNull(WindowsOverviewInventory.DecodeFirmware(table.AsSpan(0, table.Length - 1)));
        table[9] = 3;
        Assert.IsNull(WindowsOverviewInventory.DecodeFirmware(table));
    }

    [TestMethod]
    public void BaseboardUsesOnlyTheNamedFirmwareFieldsAndRejectsAmbiguity()
    {
        byte[] record = [2, 8, 0, 0, 1, 2, 0, 3, .. "Vendor\0Model\0PrivateSerial\0\0"u8];
        byte[] header = [0, 3, 4, 0, 0, 0, 0, 0];
        byte[] singleton = [.. header, .. record, 127, 4, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32LittleEndian(singleton.AsSpan(4), singleton.Length - 8);
        Assert.AreEqual("Vendor · Model", WindowsOverviewInventory.DecodeFirmware(singleton)?.Baseboard);
        byte[] ambiguous = [.. header, .. record, .. record, 127, 4, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32LittleEndian(ambiguous.AsSpan(4), ambiguous.Length - 8);
        Assert.IsNotNull(WindowsOverviewInventory.DecodeFirmware(ambiguous));
        Assert.IsNull(WindowsOverviewInventory.DecodeFirmware(ambiguous)?.Baseboard);
    }

    [TestMethod]
    public void VideoRegistryPathCannotLeaveLocalVideoNamespace()
    {
        const string prefix = @"\Registry\Machine\System\CurrentControlSet\Control\Video\{3C516027-88C9-4CBB-AFBA-328940FB1C31}\";
        Assert.IsTrue(WindowsOverviewInventory.ValidVideoKey(prefix + "0001"));
        Assert.IsFalse(WindowsOverviewInventory.ValidVideoKey(prefix + @"..\1"));
        Assert.IsFalse(WindowsOverviewInventory.ValidVideoKey(prefix + @"0001\User"));
        Assert.IsFalse(WindowsOverviewInventory.ValidVideoKey(@"\Registry\User\Software\Other"));
    }

    private static string FindRoot()
    {
        var directory = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "Nexalyt.slnx"))) { directory = directory.Parent; }
        return directory?.FullName ?? throw new InvalidOperationException("Repository root missing");
    }
}

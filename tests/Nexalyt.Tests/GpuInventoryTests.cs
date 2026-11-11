using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class GpuInventoryTests
{
    private static readonly MetricCapability Metric = new("fixture.value", "%", "SuppliedApi", "fixture");
    private static string Fixture => System.IO.Path.Combine(AppContext.BaseDirectory, "CollectorFixture", "Nexalyt.CollectorFixture.exe");
    private static readonly Guid Session = Guid.NewGuid();
    private static readonly DateTimeOffset Utc = new(2026, 11, 4, 0, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void HybridProjectionKeepsDesktopAssociationSeparateFromActivityAndPhysicalRole()
    {
        var reader = new Reader(index => index switch { 0 => new(true, "Supplied Intel display", 5), 1 => new(true, "Supplied NVIDIA display", 0), _ => default });
        var value = GpuInventoryCapture.Read(reader, new Clock(), Session, "fixture/gpu", CancellationToken.None);
        Assert.AreEqual(3, reader.Calls); Assert.HasCount(2, value.Adapters); Assert.IsFalse(value.IsTruncated);
        Assert.IsTrue(value.Adapters[0].AttachedToDesktop && value.Adapters[0].PrimaryDesktop);
        Assert.IsFalse(value.Adapters[1].AttachedToDesktop);
        Assert.AreEqual("adapter-0", value.Adapters[0].Alias); Assert.AreEqual(Utc, value.TimestampUtc);
        foreach (var adapter in value.Adapters)
        {
            var card = new GpuAdapterCard(adapter, true);
            StringAssert.Contains(card.Activity, "Unknown"); StringAssert.Contains(card.Role, "Unknown");
            StringAssert.Contains(card.SensorStatus, "N/A"); StringAssert.Contains(card.SensorStatus, "test inventory");
        }
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<GpuAdapterInfo>)value.Adapters).Clear());
    }

    [TestMethod]
    public void EnumerationHasNineCallCeilingAndDoesNotInventNoGpuFromZeroOrPartialFailure()
    {
        var reader = new Reader(_ => new(true, "Supplied adapter", uint.MaxValue));
        var value = GpuInventoryCapture.Read(reader, new Clock(), Session, "fixture/gpu", CancellationToken.None);
        Assert.AreEqual(9, reader.Calls); Assert.HasCount(8, value.Adapters); Assert.IsTrue(value.IsTruncated);
        var none = GpuInventoryCapture.Read(new Reader(_ => default), new Clock(), Session, "fixture/gpu", CancellationToken.None);
        Assert.AreEqual(MeasurementQuality.Unavailable, none.Quality); Assert.HasCount(0, none.Adapters);
        var failed = GpuInventoryCapture.Read(new Reader(index => index == 0 ? new(true, "Supplied", 0) : throw new UnauthorizedAccessException("private-path")),
            new Clock(), Session, "fixture/gpu", CancellationToken.None);
        Assert.AreEqual(MeasurementQuality.Unavailable, failed.Quality); Assert.HasCount(0, failed.Adapters);
        var sanitized = GpuInventoryCapture.Read(new Reader(index => index == 0 ? new(true, "private\nname", 0) : default), new Clock(), Session, "fixture/gpu", CancellationToken.None);
        Assert.AreEqual("Unnamed display adapter", sanitized.Adapters[0].Name);
    }

    [TestMethod]
    public void CaptureCancellationAndClockChangesCannotPublishAnInventory()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var reader = new Reader(_ => throw new InvalidOperationException("MustNotRun"));
        Assert.ThrowsExactly<OperationCanceledException>(() => GpuInventoryCapture.Read(reader, new Clock(), Session, "fixture/gpu", cancellation.Token));
        Assert.AreEqual(0, reader.Calls);
        using var active = new CancellationTokenSource();
        Assert.ThrowsExactly<OperationCanceledException>(() => GpuInventoryCapture.Read(new Reader(_ => { active.Cancel(); return new(true, "Supplied", 0); }),
            new Clock(), Session, "fixture/gpu", active.Token));
        var clock = new Clock();
        Assert.ThrowsExactly<InvalidOperationException>(() => GpuInventoryCapture.Read(new Reader(_ => { clock.Frequency++; return default; }), clock, Session, "fixture/gpu", CancellationToken.None));
    }

    [TestMethod]
    public void SnapshotRejectsForgedBoundsCopiesCallerArrayAndDoesNotAcceptActivityFields()
    {
        var adapter = new GpuAdapterInfo("adapter-0", "Supplied", false, false, false);
        var input = new[] { adapter }; var snapshot = Inventory(input);
        input[0] = new("adapter-1", "Changed", true, true, false); Assert.AreSame(adapter, snapshot.Adapters[0]);
        Assert.ThrowsExactly<ArgumentException>(() => new GpuAdapterInfo("C:/private", "Supplied", false, false, false));
        Assert.ThrowsExactly<ArgumentException>(() => new GpuAdapterInfo("adapter-0", new string('x', 129), false, false, false));
        Assert.ThrowsExactly<ArgumentException>(() => Inventory(new GpuAdapterInfo[9]));
        Assert.ThrowsExactly<ArgumentException>(() => Inventory([adapter, adapter]));
        Assert.ThrowsExactly<ArgumentException>(() => new GpuInventorySnapshot(Session, "fixture/gpu", 1, 0, 1000, Utc, MeasurementQuality.Measured, false, [adapter]));
        Assert.ThrowsExactly<ArgumentException>(() => Inventory(Array.Empty<GpuAdapterInfo>()));
    }

    [TestMethod]
    [DataRow("schema")]
    [DataRow("api")]
    [DataRow("activity")]
    public async Task WireRejectsForgedSchemaSourceAndUnsupportedActivity(string mode)
    {
        using var wire = new System.IO.MemoryStream();
        await CollectorProtocol.WriteReplyAsync(wire, Reply(Inventory([new("adapter-0", "Supplied", false, false, false)])), CancellationToken.None);
        var node = JsonNode.Parse(Encoding.UTF8.GetString(wire.ToArray().AsSpan(4)))!;
        var inventory = node["GpuInventory"]!;
        if (mode == "schema") { inventory["SchemaVersion"] = 2; }
        else if (mode == "api") { inventory["SourceApi"] = "UnreviewedApi"; }
        else { inventory["Adapters"]![0]!["Activity"] = "Idle"; }
        using var forged = Wire(node.ToJsonString());
        if (mode == "activity") { await Assert.ThrowsExactlyAsync<System.Text.Json.JsonException>(() => CollectorProtocol.ReadReplyAsync(forged, CancellationToken.None)); }
        else { await Assert.ThrowsExactlyAsync<System.IO.InvalidDataException>(() => CollectorProtocol.ReadReplyAsync(forged, CancellationToken.None)); }
    }

    [TestMethod]
    public async Task LegacyReplyOmitsInventoryAndNewReplyRoundtripsBoundedDescriptions()
    {
        using var wire = new System.IO.MemoryStream();
        await CollectorProtocol.WriteReplyAsync(wire, Reply(null), CancellationToken.None);
        Assert.IsFalse(Encoding.UTF8.GetString(wire.ToArray()).Contains("GpuInventory", StringComparison.Ordinal));
        wire.Position = 0; Assert.IsNull((await CollectorProtocol.ReadReplyAsync(wire, CancellationToken.None)).GpuInventory);
        using var described = new System.IO.MemoryStream();
        await CollectorProtocol.WriteReplyAsync(described, Reply(Inventory([new("adapter-0", "Supplied", true, true, false)])), CancellationToken.None);
        Assert.IsTrue(described.Length < CollectorProtocol.MaximumMessageBytes);
        described.Position = 0;
        var reply = await CollectorProtocol.ReadReplyAsync(described, CancellationToken.None);
        Assert.AreEqual("Supplied", reply.GpuInventory!.Adapters[0].Name);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    public async Task OwnedGpuFixtureReachesActualWpfBindingsKeepsCachedInventoryAndClearsOnStop()
    {
        await using var provider = Create("gpu", true);
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        Assert.HasCount(7, model.Cards); Assert.HasCount(2, model.GpuAdapters);
        StringAssert.Contains(model.GpuSummary, "test display inventory");
        var original = provider.GpuInventory; var cards = model.GpuAdapters; var groups = model.GpuDescriptionGroups;
        Assert.HasCount(2, groups);
        Assert.AreEqual(MeasurementQuality.Synthetic, original!.Quality);
        var view = CreateInventoryView();
        try
        {
            view.DataContext = model; view.Measure(new Size(480, 1600)); view.Arrange(new Rect(0, 0, 480, 1600)); view.UpdateLayout();
            var panel = (StackPanel)view.Content; var items = (ItemsControl)panel.Children[1]; Assert.HasCount(2, items.Items);
            var presenter = (ContentPresenter)items.ItemContainerGenerator.ContainerFromIndex(1); presenter.ApplyTemplate();
            Assert.AreEqual("Supplied discrete display", new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(presenter).GetName());
            var card = (GroupBox)System.Windows.Media.VisualTreeHelper.GetChild(presenter, 0);
            Assert.AreEqual("Supplied discrete display", card.Header);
            var content = (StackPanel)card.Content; StringAssert.Contains(((TextBlock)content.Children[0]).Text, "Unknown");
            var sourceDetails = (Expander)content.Children[2]; Assert.IsFalse(sourceDetails.IsExpanded);
            sourceDetails.IsExpanded = true; view.UpdateLayout();
            var rawRecords = (ItemsControl)((StackPanel)sourceDetails.Content).Children[1]; Assert.HasCount(1, rawRecords.Items);
            Assert.AreSame(groups[1].Records[0], rawRecords.Items[0]);
            await model.LoadAsync(CancellationToken.None); Assert.AreSame(original, provider.GpuInventory); Assert.AreSame(cards, model.GpuAdapters); Assert.AreSame(groups, model.GpuDescriptionGroups);
            await model.StopAsync(); model.FlushGpuPresentation(); view.UpdateLayout(); Assert.HasCount(0, items.Items); Assert.HasCount(0, model.GpuAdapters); Assert.HasCount(0, model.GpuDescriptionGroups); Assert.IsNull(provider.GpuInventory);
            Assert.AreEqual(0, provider.LastExitCode); Assert.IsFalse(provider.CleanupPending);
        }
        finally { view.DataContext = null; }
    }

    [TestMethod]
    public async Task ParentRejectsUnexpectedInventoryWithoutOptInAndGpuHangIsContained()
    {
        await using (var provider = Create("gpu", false))
        {
            await Assert.ThrowsExactlyAsync<System.IO.IOException>(async () => await provider.ReadAsync(CancellationToken.None));
            Assert.IsTrue(provider.IsRetired); Assert.IsNull(provider.GpuInventory); Assert.IsFalse(provider.CleanupPending);
        }
        await using var hung = Create("gpu-hang", true);
        await Assert.ThrowsExactlyAsync<System.IO.IOException>(async () => await hung.ReadAsync(CancellationToken.None));
        Assert.AreEqual(CollectorWorker.DeadlineExitCode, hung.LastExitCode); Assert.IsFalse(hung.CleanupPending); Assert.IsNull(hung.GpuInventory);
    }

    [TestMethod]
    public async Task ParentRejectsInventoryFromDifferentSourceSession()
    {
        await using var provider = Create("gpu-forged", true);
        await Assert.ThrowsExactlyAsync<System.IO.IOException>(async () => await provider.ReadAsync(CancellationToken.None));
        Assert.IsTrue(provider.IsRetired); Assert.IsNull(provider.GpuInventory); Assert.IsFalse(provider.CleanupPending);
        Assert.AreEqual("ReplyValidation", provider.LastReadFailure!.Value.Stage);
    }

    [TestMethod]
    [DataRow(nameof(MainViewModel.GpuAdapters))]
    [DataRow(nameof(MainViewModel.GpuDescriptionGroups))]
    public async Task ProviderCapturesOnceAndGpuPresentationObserversCannotBlockStop(string observedProperty)
    {
        var reader = new Reader(index => index == 0 ? new(true, "Supplied", 0) : default);
        var source = new WindowsObservationProvider(new SystemReader(), new Clock(), Guid.NewGuid(), TimeSpan.FromSeconds(5), includeBattery: false, gpuReader: reader);
        Assert.AreEqual(0, reader.Calls); await source.ReadAsync(CancellationToken.None);
        var first = source.GpuInventory; Assert.AreEqual(2, reader.Calls);
        await source.ReadAsync(CancellationToken.None); Assert.AreSame(first, source.GpuInventory); Assert.AreEqual(2, reader.Calls);
        await using var provider = Create("gpu", true); await using var model = new MainViewModel(provider);
        model.PropertyChanged += (_, args) => { if (args.PropertyName == observedProperty) { throw new InvalidOperationException("private-error"); } };
        await model.LoadAsync(CancellationToken.None); model.FlushGpuPresentation();
        Assert.HasCount(0, model.GpuAdapters); Assert.HasCount(0, model.GpuDescriptionGroups); await model.LoadAsync(CancellationToken.None);
        Assert.HasCount(0, model.GpuAdapters); Assert.HasCount(0, model.GpuDescriptionGroups); StringAssert.Contains(model.GpuSummary, "presentation is unavailable"); await model.StopAsync();
        Assert.AreEqual(DashboardState.Stopped, model.State); Assert.AreEqual(0, provider.LastExitCode); Assert.IsFalse(provider.CleanupPending);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    public async Task EightRepeatedDisplayReportsProduceTwoDescriptionGroupsWithoutMergingFlagsOrIdentity()
    {
        // Supplied flags/names only;this provider invokes no actual Windows reader.
        var reader = new Reader(index => new(true, index < 4 ? "Supplied integrated description" : "Supplied discrete description",
            (index % 4) switch { 0 => 5u, 1 => 0u, 2 => 8u, _ => 1u }));
        var clock = new Clock(); var source = new WindowsObservationProvider(new SystemReader(), clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includeBattery: false, gpuReader: reader);
        await using var model = new MainViewModel(source, clock);
        await model.LoadAsync(default); model.FlushGpuPresentation();
        var original = source.GpuInventory!; var records = model.GpuAdapters; var groups = model.GpuDescriptionGroups;
        Assert.AreEqual(9, reader.Calls); Assert.HasCount(8, records); Assert.HasCount(2, groups);
        Assert.AreEqual("Supplied integrated description", groups[0].Name); Assert.AreEqual("Supplied discrete description", groups[1].Name);
        Assert.AreEqual(8, groups.Sum(group => group.RecordCount));
        for (var index = 0; index < 8; index++)
        {
            Assert.AreEqual("adapter-" + index, records[index].Alias);
            Assert.AreSame(records[index], groups[index / 4].Records[index % 4]);
            Assert.AreEqual(original.Adapters[index].Name, records[index].Name);
        }
        StringAssert.Contains(groups[0].Records[0].DesktopAssociation, "Attached");
        Assert.AreEqual("Not attached to desktop", groups[0].Records[1].DesktopAssociation);
        StringAssert.Contains(groups[0].Records[2].Role, "mirroring");
        foreach (var group in groups) { StringAssert.Contains(group.Activity, "Unknown"); StringAssert.Contains(group.SensorStatus, "N/A"); }
        StringAssert.Contains(model.GpuSummary, "not physical GPU identity or count"); StringAssert.Contains(model.GpuSummary, "Inventory is limited");
        StringAssert.Contains(model.GpuDetails, "retained display records: 8; description groups: 2");
        var view = CreateInventoryView();
        try
        {
            view.DataContext = model; Layout();
            var items = (ItemsControl)((StackPanel)view.Content).Children[1]; Assert.HasCount(2, items.Items);
            // A nonshown supplied-data render only,not a desktop/hardware/DPI qualification.
            var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Nexalyt-gpu-groups-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(directory);
            var path = System.IO.Path.Combine(directory, "supplied-groups-480.png");
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(480, (int)Math.Ceiling(view.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var drawing = new System.Windows.Media.DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new Rect(0, 0, 480, view.ActualHeight));
                dc.DrawRectangle(new System.Windows.Media.VisualBrush(view), null, new Rect(0, 0, 480, view.ActualHeight));
            }
            bitmap.Render(drawing);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using (var output = new System.IO.FileStream(path, System.IO.FileMode.CreateNew)) { encoder.Save(output); }
            Console.WriteLine("Nonshown supplied-data group render: " + path);
            for (var groupIndex = 0; groupIndex < items.Items.Count; groupIndex++)
            {
                var presenter = (ContentPresenter)items.ItemContainerGenerator.ContainerFromIndex(groupIndex); presenter.ApplyTemplate();
                var card = (GroupBox)System.Windows.Media.VisualTreeHelper.GetChild(presenter, 0);
                var bounds = card.TransformToAncestor(view).TransformBounds(new Rect(card.RenderSize));
                Assert.IsTrue(bounds.Left >= 0 && bounds.Right <= view.ActualWidth + 1);
                var details = (Expander)((StackPanel)card.Content).Children[2]; Assert.IsFalse(details.IsExpanded);
                details.IsExpanded = true; Layout();
                var raw = (ItemsControl)((StackPanel)details.Content).Children[1]; Assert.HasCount(4, raw.Items);
                for (var index = 0; index < raw.Items.Count; index++)
                {
                    Assert.AreSame(groups[groupIndex].Records[index], raw.Items[index]);
                    var row = (ContentPresenter)raw.ItemContainerGenerator.ContainerFromIndex(index); row.ApplyTemplate();
                    var fields = (StackPanel)System.Windows.Media.VisualTreeHelper.GetChild(row, 0);
                    Assert.AreEqual(groups[groupIndex].Records[index].Alias, ((TextBlock)fields.Children[1]).Text);
                    Assert.AreEqual(groups[groupIndex].Records[index].DesktopAssociation, ((TextBlock)fields.Children[3]).Text);
                }
            }
            void Layout() { view.Measure(new Size(480, double.PositiveInfinity)); view.Arrange(new Rect(0, 0, 480, view.DesiredSize.Height)); view.UpdateLayout(); }
        }
        finally { view.DataContext = null; }
        for (var frame = 0; frame < 20; frame++)
        {
            await model.LoadAsync(default); Assert.AreSame(original, source.GpuInventory);
            Assert.AreSame(records, model.GpuAdapters); Assert.AreSame(groups, model.GpuDescriptionGroups);
        }
        Assert.AreEqual(9, reader.Calls); // Grouping is not per-frame discovery/reallocation.
        await model.StopAsync(); model.FlushGpuPresentation();
        Assert.HasCount(0, model.GpuAdapters); Assert.HasCount(0, model.GpuDescriptionGroups);
    }

    [TestMethod]
    public async Task EmptyInventoryStaysUnavailableAndDifferentReportedCaseDoesNotMerge()
    {
        var clock = new Clock(); var reader = new Reader(index => index switch
        { 0 => new(true, "Supplied Name", 0), 1 => new(true, "supplied name", 0), _ => default });
        await using (var model = new MainViewModel(new WindowsObservationProvider(new SystemReader(), clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includeBattery: false, gpuReader: reader), clock))
        {
            await model.LoadAsync(default); Assert.HasCount(2, model.GpuDescriptionGroups);
            Assert.AreEqual("Supplied Name", model.GpuDescriptionGroups[0].Name); Assert.AreEqual("supplied name", model.GpuDescriptionGroups[1].Name);
        }
        await using var empty = new MainViewModel(new WindowsObservationProvider(new SystemReader(), clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includeBattery: false,
            gpuReader: new Reader(_ => default)), clock);
        await empty.LoadAsync(default); Assert.HasCount(0, empty.GpuDescriptionGroups); Assert.HasCount(0, empty.GpuAdapters);
        StringAssert.Contains(empty.GpuSummary, "does not prove that no GPU exists");
    }

    [TestMethod]
    public void DescriptionGroupsOwnTheirBoundedRecordsAndPreserveSyntheticLabels()
    {
        var first = new GpuAdapterCard(new("adapter-0", "Supplied", true, true, false), true);
        var second = new GpuAdapterCard(new("adapter-1", "Supplied", false, false, true), true);
        var input = new[] { first, second }; var group = new GpuDescriptionGroup(input);
        input[0] = second; Assert.AreSame(first, group.Records[0]);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<GpuAdapterCard>)group.Records).Clear());
        StringAssert.Contains(group.SensorStatus, "test inventory"); StringAssert.Contains(group.Activity, "Unknown");
        Assert.ThrowsExactly<ArgumentException>(() => new GpuDescriptionGroup([]));
        Assert.ThrowsExactly<ArgumentException>(() => new GpuDescriptionGroup(Enumerable.Repeat(first, 9).ToArray()));
        Assert.ThrowsExactly<ArgumentException>(() => new GpuDescriptionGroup([first, new(new("adapter-2", "Different", false, false, false), true)]));
        Assert.ThrowsExactly<ArgumentException>(() => new GpuDescriptionGroup([first, new(new("adapter-2", "Supplied", false, false, false), false)]));
    }

    private sealed class SystemReader : IWindowsSystemReader
    {
        public WindowsReadResult<CpuSnapshot> ReadCpu() => new(value: new(new CpuCounters(100, 1000, 500), 1));
        public WindowsReadResult<PhysicalMemorySnapshot> ReadPhysicalMemory() => new(value: new(100, 25));
        public WindowsReadResult<BatterySnapshot> ReadBattery() => throw new InvalidOperationException("NotEnabled");
    }
    private static IsolatedObservationProvider Create(string mode, bool enabled) => new(Fixture,
        Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(Fixture))), "fixture/" + mode,
        WindowsObservationProvider.CpuMemoryPowerCapabilities.Concat(WindowsObservationProvider.VolumeSpaceCapabilities).ToArray(), TimeSpan.FromSeconds(5), enableGpuInventory: enabled);
    private static GpuInventorySnapshot Inventory(IReadOnlyList<GpuAdapterInfo> adapters) => new(Session, "fixture/gpu", 10, 20, 1000, Utc, MeasurementQuality.Synthetic, false, adapters);
    private static CollectorProtocol.Reply Reply(GpuInventorySnapshot? inventory) => new(1, Guid.NewGuid(), [new(Session, "fixture", "1", Metric, 0, 10, 20, 1000, null, 0,
        new(Metric.MetricId, 0, Metric.Unit, Utc, "fixture/gpu", MeasurementQuality.Synthetic))], inventory);
    private static System.IO.MemoryStream Wire(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json); var wire = new System.IO.MemoryStream();
        var header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length); wire.Write(header); wire.Write(bytes); wire.Position = 0; return wire;
    }
    private static GroupBox CreateInventoryView()
    {
        var root = XElement.Load(System.IO.Path.Combine(FindRoot(), "src/Nexalyt.Desktop/MainWindow.xaml"));
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation", x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var fragment = root.Descendants(wpf + "GroupBox").Single(item => (string?)item.Attribute(x + "Name") == "GpuInventoryPanel");
        fragment.SetAttributeValue(XNamespace.Xmlns + "x", x.NamespaceName);
        fragment.SetAttributeValue(XNamespace.Xmlns + "local", "clr-namespace:Nexalyt.Desktop;assembly=Nexalyt");
        var view = (GroupBox)XamlReader.Parse(fragment.ToString());
        view.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(System.IO.Path.Combine(FindRoot(), "src/Nexalyt.Desktop/Themes/Dashboard.xaml"), UriKind.Absolute) });
        return view;
    }

    private static string FindRoot()
    {
        var directory = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "Nexalyt.slnx"))) { directory = directory.Parent; }
        return directory?.FullName ?? throw new InvalidOperationException("Repository root missing");
    }
    private sealed class Reader(Func<uint, DisplayAdapterRead> read) : IDisplayAdapterReader
    {
        public int Calls { get; private set; }
        public DisplayAdapterRead Read(uint index) { Calls++; return read(index); }
    }
    private sealed class Clock : TimeProvider
    {
        public long Frequency { get; set; } = 1000;
        public override long TimestampFrequency => Frequency;
        public override long GetTimestamp() => 10;
        public override DateTimeOffset GetUtcNow() => Utc;
    }
}

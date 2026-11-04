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
        var original = provider.GpuInventory; var cards = model.GpuAdapters;
        Assert.AreEqual(MeasurementQuality.Synthetic, original!.Quality);
        var root = XElement.Load(System.IO.Path.Combine(FindRoot(), "src/Nexalyt.Desktop/MainWindow.xaml"));
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation", x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var fragment = root.Descendants(wpf + "GroupBox").Single(item => (string?)item.Attribute(x + "Name") == "GpuInventoryPanel");
        fragment.SetAttributeValue(XNamespace.Xmlns + "x", x.NamespaceName);
        fragment.SetAttributeValue(XNamespace.Xmlns + "local", "clr-namespace:Nexalyt.Desktop;assembly=Nexalyt");
        var view = (GroupBox)XamlReader.Parse(fragment.ToString());
        try
        {
            view.DataContext = model; view.Measure(new Size(480, 1600)); view.Arrange(new Rect(0, 0, 480, 1600)); view.UpdateLayout();
            var panel = (StackPanel)view.Content; var items = (ItemsControl)panel.Children[1]; Assert.HasCount(2, items.Items);
            var presenter = (ContentPresenter)items.ItemContainerGenerator.ContainerFromIndex(1); presenter.ApplyTemplate();
            Assert.AreEqual("Supplied discrete display", new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(presenter).GetName());
            var card = (GroupBox)System.Windows.Media.VisualTreeHelper.GetChild(presenter, 0);
            Assert.AreEqual("Supplied discrete display", card.Header);
            var content = (StackPanel)card.Content; StringAssert.Contains(((TextBlock)content.Children[0]).Text, "Unknown");
            Assert.IsFalse(((Expander)content.Children[2]).IsExpanded);
            await model.LoadAsync(CancellationToken.None); Assert.AreSame(original, provider.GpuInventory); Assert.AreSame(cards, model.GpuAdapters);
            await model.StopAsync(); model.FlushGpuPresentation(); view.UpdateLayout(); Assert.HasCount(0, items.Items); Assert.HasCount(0, model.GpuAdapters); Assert.IsNull(provider.GpuInventory);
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
    public async Task ProviderCapturesOnceAndGpuPresentationObserversCannotBlockStop()
    {
        var reader = new Reader(index => index == 0 ? new(true, "Supplied", 0) : default);
        var source = new WindowsObservationProvider(new SystemReader(), new Clock(), Guid.NewGuid(), TimeSpan.FromSeconds(5), includeBattery: false, gpuReader: reader);
        Assert.AreEqual(0, reader.Calls); await source.ReadAsync(CancellationToken.None);
        var first = source.GpuInventory; Assert.AreEqual(2, reader.Calls);
        await source.ReadAsync(CancellationToken.None); Assert.AreSame(first, source.GpuInventory); Assert.AreEqual(2, reader.Calls);
        await using var provider = Create("gpu", true); await using var model = new MainViewModel(provider);
        model.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(MainViewModel.GpuAdapters)) { throw new InvalidOperationException("private-error"); } };
        await model.LoadAsync(CancellationToken.None); model.FlushGpuPresentation();
        Assert.HasCount(0, model.GpuAdapters); await model.LoadAsync(CancellationToken.None);
        Assert.HasCount(0, model.GpuAdapters); StringAssert.Contains(model.GpuSummary, "presentation is unavailable"); await model.StopAsync();
        Assert.AreEqual(DashboardState.Stopped, model.State); Assert.AreEqual(0, provider.LastExitCode); Assert.IsFalse(provider.CleanupPending);
    }

    [TestMethod]
    public void ProposedBlittableEnumDisplayDeviceLayoutMatchesMicrosoftWithoutDeclaringOrCallingNewImport()
    {
        Assert.AreEqual(840, System.Runtime.InteropServices.Marshal.SizeOf<ProposedDisplayDevice>());
        Assert.AreEqual(new IntPtr(4), System.Runtime.InteropServices.Marshal.OffsetOf<ProposedDisplayDevice>(nameof(ProposedDisplayDevice.DeviceName)));
        Assert.AreEqual(new IntPtr(68), System.Runtime.InteropServices.Marshal.OffsetOf<ProposedDisplayDevice>(nameof(ProposedDisplayDevice.Description)));
        Assert.AreEqual(new IntPtr(324), System.Runtime.InteropServices.Marshal.OffsetOf<ProposedDisplayDevice>(nameof(ProposedDisplayDevice.Flags)));
        Assert.AreEqual(new IntPtr(328), System.Runtime.InteropServices.Marshal.OffsetOf<ProposedDisplayDevice>(nameof(ProposedDisplayDevice.Ignored)));
    }

    private sealed class SystemReader : IWindowsSystemReader
    {
        public WindowsReadResult<CpuSnapshot> ReadCpu() => new(value: new(new CpuCounters(100, 1000, 500), 1));
        public WindowsReadResult<PhysicalMemorySnapshot> ReadPhysicalMemory() => new(value: new(100, 25));
        public WindowsReadResult<BatterySnapshot> ReadBattery() => throw new InvalidOperationException("NotEnabled");
    }
    [System.Runtime.CompilerServices.InlineArray(32)] private struct Words32 { private ushort _element; }
    [System.Runtime.CompilerServices.InlineArray(128)] private struct Words128 { private ushort _element; }
    [System.Runtime.CompilerServices.InlineArray(256)] private struct Words256 { private ushort _element; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct ProposedDisplayDevice
    {
        public uint Size;
        public Words32 DeviceName;
        public Words128 Description;
        public uint Flags;
        public Words256 Ignored;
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

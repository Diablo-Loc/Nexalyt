using System.Buffers.Binary;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class NvmeHealthTests
{
    [TestMethod]
    public void WireOffsetsLittleEndianAndFullWidthCountersDoNotRetainInput()
    {
        var bytes = Payload(); var wide = ((UInt128)1 << 100) + 123;
        BinaryPrimitives.WriteUInt128LittleEndian(bytes.AsSpan(160, 16), wide);
        var snapshot = NvmeHealthDecoder.Decode(bytes);
        Assert.AreEqual((ushort)310, snapshot.TemperatureKelvin); Assert.AreEqual((byte)7, snapshot.CriticalWarning);
        Assert.AreEqual((byte)99, snapshot.AvailableSpare); Assert.AreEqual((byte)10, snapshot.AvailableSpareThreshold);
        Assert.AreEqual((byte)101, snapshot.PercentageUsed); Assert.AreEqual((UInt128)1234, snapshot.PowerOnHours);
        Assert.AreEqual((UInt128)2, snapshot.UnsafeShutdowns); Assert.AreEqual(wide, snapshot.MediaErrors);
        Array.Fill(bytes, (byte)255);
        Assert.AreEqual((ushort)310, snapshot.TemperatureKelvin); Assert.AreEqual(wide, snapshot.MediaErrors);
        Assert.IsFalse(JsonSerializer.Serialize(snapshot).Contains("PrivateSentinel", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(511)]
    [DataRow(513)]
    [DataRow(65536)]
    public void OnlyOneCompleteWirePageIsAccepted(int size) =>
        Assert.ThrowsExactly<ArgumentException>(() => NvmeHealthDecoder.Decode(new byte[size]));

    [TestMethod]
    public void ProjectionPreservesIdentityUnitsQualityAndRealZeroWithoutChangingGenericPercentRules()
    {
        var snapshot = NvmeHealthDecoder.Decode(Payload()) with { CriticalWarning = 0, UnsafeShutdowns = 0, PercentageUsed = 101 };
        var session = Guid.NewGuid(); var utc = DateTimeOffset.UnixEpoch;
        var rows = NvmeHealthDecoder.Project(snapshot, session, "nvme-00", 3, 10, 20, 1000, utc, MeasurementQuality.Synthetic);
        Assert.HasCount(8, rows); Assert.AreEqual(36.85, rows[0].Measurement.Value!.Value, 0.000001);
        Assert.AreEqual(101d, rows[3].Measurement.Value); Assert.AreEqual("% rated", rows[3].Measurement.Unit);
        Assert.AreEqual(0d, rows[4].Measurement.Value); Assert.AreEqual(0d, rows[6].Measurement.Value);
        Assert.IsTrue(rows.All(item => item.SessionId == session && item.Sequence == 3 && item.DeviceAlias == "nvme-00" &&
            item.ProviderId == NvmeHealthDecoder.ProviderId && item.CaptureStarted == 10 && item.CaptureCompleted == 20 &&
            item.TimestampFrequency == 1000 && item.Measurement.TimestampUtc == utc && item.Measurement.Quality == MeasurementQuality.Synthetic));
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<MetricObservation>)rows).Clear());
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(rows, NvmeHealthDecoder.Capabilities, out var frame));
        Assert.HasCount(8, frame!.Observations);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NvmeHealthDecoder.Project(snapshot, session, "nvme-00", 3, 10, 20, 1000, utc, MeasurementQuality.Unavailable));
    }

    [TestMethod]
    public void InvalidOrUnrepresentableFieldsRemainIndependentAndRawSaturationIsPreserved()
    {
        var raw = NvmeHealthDecoder.Decode(Payload()) with
        {
            TemperatureKelvin = 0,
            AvailableSpare = 101,
            AvailableSpareThreshold = 255,
            PercentageUsed = 255,
            PowerOnHours = UInt128.MaxValue,
            UnsafeShutdowns = 9_007_199_254_740_992UL,
            MediaErrors = 0,
            CriticalWarning = 255
        };
        var rows = Project(raw);
        Assert.IsNull(rows[0].Measurement.Value); Assert.AreEqual(MeasurementQuality.Unavailable, rows[0].Measurement.Quality);
        Assert.AreEqual(MeasurementQuality.Invalid, rows[1].Measurement.Quality); Assert.AreEqual(MeasurementQuality.Invalid, rows[2].Measurement.Quality);
        Assert.AreEqual("NvmeEnduranceEstimateSaturated", rows[3].Measurement.Reason); Assert.IsNull(rows[3].Measurement.Value);
        Assert.AreEqual("NvmeCounterOutsideExactRange", rows[5].Measurement.Reason); Assert.IsNull(rows[5].Measurement.Value);
        Assert.IsNull(rows[6].Measurement.Value); Assert.AreEqual(0d, rows[7].Measurement.Value);
        Assert.AreEqual(255d, rows[4].Measurement.Value); Assert.AreEqual((byte)255, raw.PercentageUsed);
        Assert.AreEqual(UInt128.MaxValue, raw.PowerOnHours);
        StringAssert.Contains(MetricCard.FromObservation(rows[3]).StatusText, "more than 254%");
        StringAssert.Contains(MetricCard.FromObservation(rows[4]).SourceDetails, "0xFF");
        StringAssert.Contains(MetricCard.FromObservation(rows[4]).SourceDetails, "bits5..7 remain uninterpreted");
        Assert.AreEqual("Warning reported", MetricCard.FromObservation(rows[4]).ValueText);
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(rows, NvmeHealthDecoder.Capabilities, out _));
        var exact = Project(raw with { PowerOnHours = 9_007_199_254_740_991UL });
        Assert.AreEqual(9_007_199_254_740_991d, exact[5].Measurement.Value);
    }

    [TestMethod]
    public void TemperaturePlausibilityAndEnduranceBoundariesNeverClampOrPredictFailure()
    {
        var raw = NvmeHealthDecoder.Decode(Payload());
        foreach (var kelvin in new ushort[] { 1, 173, 574, 65535 })
        {
            var value = Project(raw with { TemperatureKelvin = kelvin })[0].Measurement;
            Assert.AreEqual(MeasurementQuality.Invalid, value.Quality); Assert.IsNull(value.Value);
        }
        foreach (var kelvin in new ushort[] { 174, 273, 573 })
        { Assert.AreEqual(kelvin - 273.15, Project(raw with { TemperatureKelvin = kelvin })[0].Measurement.Value!.Value, 0.000001); }
        foreach (var percent in new byte[] { 0, 100, 101, 254 })
        { Assert.AreEqual((double)percent, Project(raw with { PercentageUsed = percent })[3].Measurement.Value); }
        var noWarning = MetricCard.FromObservation(Project(raw with { CriticalWarning = 0 })[4]);
        Assert.AreEqual("No warning reported", noWarning.ValueText); Assert.IsFalse(noWarning.ValueText.Contains("Healthy", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("storage.nvme.endurance.used", "%", 101d)]
    [DataRow("storage.nvme.endurance.used", "% rated", 255d)]
    [DataRow("storage.nvme.spare.available", "%", 101d)]
    [DataRow("storage.nvme.power.on.hours", "h", 1.5d)]
    [DataRow("storage.nvme.media.errors", "count", -1d)]
    [DataRow("storage.nvme.critical.warning", "bitmask", 256d)]
    [DataRow("storage.nvme.temperature", "°C", 301d)]
    public void SharedAdmissionRejectsForgedHealthMeasurements(string id, string unit, double value)
    {
        var capability = new MetricCapability(id, unit, "Supplied", "fixture");
        Assert.Throws<ArgumentException>(() => new MetricObservation(Guid.NewGuid(), "nvme-00", "v1", capability, 0, 0, 1, 1000, null, 0,
            new(id, value, unit, DateTimeOffset.UnixEpoch, NvmeHealthDecoder.ProviderId, MeasurementQuality.Synthetic)));
    }

    [STATestMethod]
    [DoNotParallelize]
    public void DecodedHealthRoundtripsExistingIpcAndReachesCompiledCardsAndRamHistory()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var clock = new Clock(); var source = new SuppliedSource(clock);
        var model = new MainViewModel(source, clock);
        ProductExperienceTests.PumpFixtureTask(model.LoadAsync(default));
        Assert.AreEqual(DashboardState.Ready, model.State); Assert.HasCount(8, model.Cards);
        Assert.AreEqual("NVMe controller temperature", model.Cards[0].Title); Assert.AreEqual("36.85", model.Cards[0].ValueText);
        Assert.AreEqual("101", model.Cards[3].ValueText); Assert.AreEqual("% rated", model.Cards[3].Unit);
        model.SelectedHistoryMetric = "storage.nvme.endurance.used";
        Assert.HasCount(1, model.HistoryReadings); Assert.AreEqual(101d, model.HistoryReadings[0].Measurement.Value);
        var original = model.Cards.Select(item => item.Observation!).ToArray();
        using var stream = new MemoryStream();
        ProductExperienceTests.PumpFixtureTask(CollectorProtocol.WriteReplyAsync(stream, new(CollectorProtocol.Version, Guid.NewGuid(), original), default));
        Assert.IsTrue(stream.Length <= CollectorProtocol.MaximumMessageBytes + 4); stream.Position = 0;
        var replyTask = CollectorProtocol.ReadReplyAsync(stream, default);
        ProductExperienceTests.PumpFixtureTask(replyTask); var reply = replyTask.Result;
        Assert.HasCount(8, reply.Observations); Assert.AreEqual(101d, reply.Observations[3].Measurement.Value);
        Assert.AreEqual(MeasurementQuality.Synthetic, reply.Observations[3].Measurement.Quality);
        var window = new MainWindow(model); var closed = false; var frame = new DispatcherFrame();
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timeout.Tick += (_, _) => frame.Continue = false;
        window.Closed += (_, _) => { closed = true; frame.Continue = false; };
        try
        {
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(960, 1800)); content.Arrange(new Rect(0, 0, 960, 1800)); content.UpdateLayout();
            Assert.IsFalse(window.IsVisible);
            Assert.AreEqual(8, ((ItemsControl)window.FindName("MetricCards")).Items.Count);
            var statistics = (TextBlock)window.FindName("HistoryStatisticsText");
            StringAssert.Contains(statistics.Text, "Supplied test samples");
            Assert.AreEqual(statistics.Text, new System.Windows.Automation.Peers.TextBlockAutomationPeer(statistics).GetName());
            model.SelectedHistoryMetric = "storage.nvme.critical.warning";
            Assert.AreEqual("Statistics are not calculated for status/bitmask readings.", model.HistoryStatistics);
        }
        finally
        {
            window.DataContext = null; window.Close();
            if (!closed) { timeout.Start(); Dispatcher.PushFrame(frame); }
            timeout.Stop(); Assert.IsTrue(closed);
            ProductExperienceTests.PumpFixtureTask(model.DisposeAsync().AsTask());
        }
    }

    private static IReadOnlyList<MetricObservation> Project(NvmeHealthSnapshot raw) =>
        NvmeHealthDecoder.Project(raw, Guid.NewGuid(), "nvme-00", 0, 0, 1, 1000, DateTimeOffset.UnixEpoch, MeasurementQuality.Synthetic);
    private static byte[] Payload()
    {
        var bytes = new byte[NvmeHealthDecoder.PayloadBytes];
        bytes[0] = 7; BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(1, 2), 310);
        bytes[3] = 99; bytes[4] = 10; bytes[5] = 101;
        BinaryPrimitives.WriteUInt128LittleEndian(bytes.AsSpan(128, 16), 1234);
        BinaryPrimitives.WriteUInt128LittleEndian(bytes.AsSpan(144, 16), 2);
        BinaryPrimitives.WriteUInt128LittleEndian(bytes.AsSpan(160, 16), 3);
        System.Text.Encoding.ASCII.GetBytes("PrivateSentinel").CopyTo(bytes, 300);
        return bytes;
    }
    private sealed class Clock : TimeProvider
    {
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => 10000;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
    }
    private sealed class SuppliedSource(Clock clock) : IObservationProvider
    {
        public string Id => NvmeHealthDecoder.ProviderId;
        public IReadOnlyList<MetricCapability> Capabilities => NvmeHealthDecoder.Capabilities;
        public ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult(NvmeHealthDecoder.Project(NvmeHealthDecoder.Decode(Payload()), Guid.NewGuid(), "nvme-00", 0,
                clock.GetTimestamp() - 1, clock.GetTimestamp(), clock.TimestampFrequency, clock.GetUtcNow(), MeasurementQuality.Synthetic));
        }
    }
}

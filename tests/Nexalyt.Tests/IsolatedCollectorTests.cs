using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize] // Bound actual child-process load; overlap races are exercised explicitly inside the tests.
public sealed class IsolatedCollectorTests
{
    private static readonly MetricCapability Capability = new("fixture.value", "%", "supplied-only", "test-only");
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "CollectorFixture", "Nexalyt.CollectorFixture.exe");

    private static IsolatedObservationProvider Create(string mode, TimeSpan? timeout = null) =>
        new(Fixture, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Fixture))), "fixture/" + mode,
            [Capability], timeout ?? TimeSpan.FromSeconds(3));

    [TestMethod]
    [DataRow("normal", MeasurementQuality.Synthetic)]
    [DataRow("missing", MeasurementQuality.Unavailable)]
    [DataRow("stderr", MeasurementQuality.Synthetic)]
    public async Task OwnedChildRoundtripPreservesIdentityNullAndZeroWithoutStderrBackpressure(string mode, MeasurementQuality quality)
    {
        await using var provider = Create(mode);
        var first = (await provider.ReadAsync(CancellationToken.None)).Single();
        var second = (await provider.ReadAsync(CancellationToken.None)).Single();
        Assert.AreEqual(first.SessionId, second.SessionId);
        Assert.AreEqual(1, second.Sequence);
        Assert.AreEqual(quality, first.Measurement.Quality);
        Assert.AreEqual(quality == MeasurementQuality.Synthetic ? 0d : (double?)null, first.Measurement.Value);
        Assert.IsFalse(provider.IsRetired);
        Assert.IsTrue(provider.CleanupPending);
        await provider.StopAsync();
        Assert.IsFalse(provider.CleanupPending, "Actual exit and pipe drain must be confirmed.");
        await provider.StopAsync();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await provider.ReadAsync(CancellationToken.None));
    }

    [TestMethod]
    [DataRow("crash")]
    [DataRow("oversize")]
    [DataRow("negative")]
    [DataRow("truncated")]
    [DataRow("json")]
    [DataRow("correlation")]
    public async Task BrokenWorkerFailsClosedRetiresAndConfirmsOwnedExit(string mode)
    {
        await using var provider = Create(mode);
        var error = await Assert.ThrowsExactlyAsync<IOException>(async () => await provider.ReadAsync(CancellationToken.None));
        Assert.IsFalse(error.Message.Contains(Fixture, StringComparison.Ordinal));
        Assert.IsTrue(provider.IsRetired);
        Assert.IsFalse(provider.CleanupPending);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await provider.ReadAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task ReplayIsRejectedWithoutRestartingOrReidentifyingSource()
    {
        await using var provider = Create("replay");
        await provider.ReadAsync(CancellationToken.None);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await provider.ReadAsync(CancellationToken.None));
        Assert.IsTrue(provider.IsRetired);
        Assert.IsFalse(provider.CleanupPending);
    }

    [TestMethod]
    public async Task TimeoutTerminatesAnActualUncooperativeChildNotJustTheAwait()
    {
        await using var provider = Create("late", TimeSpan.FromSeconds(3));
        await provider.ReadAsync(CancellationToken.None); // Confirm this exact child works before its next request hangs.
        Assert.IsTrue(provider.CleanupPending);
        var watch = Stopwatch.StartNew();
        var read = provider.ReadAsync(CancellationToken.None).AsTask();
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => read);
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10));
        Assert.IsTrue(provider.IsRetired);
        Assert.IsFalse(provider.CleanupPending, "A Task timeout without confirmed process/pipe cleanup is NOT a pass.");
    }

    [TestMethod]
    public async Task CancelStopOverlapAndPrecancellationNeverSpawnReplacementWorkers()
    {
        await using var provider = Create("hang", TimeSpan.FromSeconds(10));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await provider.ReadAsync(cancelled.Token));
        Assert.IsFalse(provider.CleanupPending);
        Assert.IsFalse(provider.IsRetired);
        using var request = new CancellationTokenSource();
        var read = provider.ReadAsync(request.Token).AsTask();
        await WaitStartedAsync(provider);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await provider.ReadAsync(CancellationToken.None));
        await request.CancelAsync();
        var stop = provider.StopAsync();
        Assert.AreSame(stop, provider.StopAsync());
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => read);
        await stop.WaitAsync(TimeSpan.FromSeconds(8));
        Assert.IsTrue(provider.IsRetired);
        Assert.IsFalse(provider.CleanupPending);
    }

    [TestMethod]
    public async Task DashboardUsesOwnedWorkerTransportAndDrainsStopWithNoLateHistory()
    {
        await using var provider = Create("late", TimeSpan.FromSeconds(10));
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None); // First response succeeds; worker ignores the next read forever.
        Assert.AreEqual(1, model.HistoryFrameCount);
        var read = model.LoadAsync(CancellationToken.None);
        var stop = model.StopAsync();
        await Task.WhenAll(read, stop).WaitAsync(TimeSpan.FromSeconds(8));
        Assert.AreEqual(DashboardState.Stopped, model.State);
        Assert.AreEqual(0, model.HistoryFrameCount);
        Assert.IsTrue(model.Cards.All(item => item.ValueText == "N/A"));
        Assert.IsFalse(provider.CleanupPending);
    }

    [TestMethod]
    public async Task DashboardTimeoutDisablesRetryButRetainsInspectableClearableHistory()
    {
        await using var provider = Create("late");
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Faulted, model.State);
        Assert.AreEqual("CollectorReadTimedOut", model.Cards[0].Reason);
        StringAssert.Contains(model.Cards[0].StatusText, "deadline expired");
        StringAssert.Contains(model.RefreshGuidance, "Refresh cannot restart it");
        Assert.IsFalse(model.CanRefresh);
        Assert.AreEqual(1, model.HistoryFrameCount);
        Assert.IsTrue(model.CanClearHistory);
        model.ClearHistory();
        Assert.AreEqual(0, model.HistoryFrameCount);
        Assert.IsFalse(provider.CleanupPending);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => model.LoadAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task HashMismatchDoesNotStartAProcessAndConstructorBoundsCannotExpandLimits()
    {
        await using var provider = new IsolatedObservationProvider(Fixture, new string('0', 64), "fixture/normal", [Capability], TimeSpan.FromSeconds(1));
        await Assert.ThrowsExactlyAsync<IOException>(async () => await provider.ReadAsync(CancellationToken.None));
        Assert.IsFalse(provider.CleanupPending);
        Assert.ThrowsExactly<ArgumentException>(() => new IsolatedObservationProvider("relative.exe", new string('0', 64), "fixture", [Capability], TimeSpan.FromSeconds(1)));
        Assert.ThrowsExactly<ArgumentException>(() => new IsolatedObservationProvider(Fixture, new string('0', 64), "fixture", [Capability], TimeSpan.FromSeconds(31)));
        Assert.ThrowsExactly<ArgumentException>(() => new IsolatedObservationProvider(Fixture, new string('0', 4096), "fixture", [Capability], TimeSpan.FromSeconds(1)));
        await using var bounded = new IsolatedObservationProvider(Fixture, new string('0', 64), "fixture", new IndexedCatalog(), TimeSpan.FromSeconds(1));
        Assert.AreEqual(1, bounded.Capabilities.Count);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(CollectorProtocol.MaximumMessageBytes + 1)]
    public async Task WireLengthIsRejectedBeforePayloadReadOrAllocation(int length)
    {
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, length);
        using var stream = new MemoryStream(header);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => CollectorProtocol.ReadReplyAsync(stream, CancellationToken.None));
    }

    [TestMethod]
    [DataRow("schema")]
    [DataRow("provider")]
    [DataRow("duplicate")]
    public async Task DerivedPropertiesAndDuplicateFieldsCannotBypassWireValidation(string mode)
    {
        var measurement = new Measurement(Capability.MetricId, 0, "%", DateTimeOffset.UnixEpoch, "fixture/normal", MeasurementQuality.Synthetic);
        var observation = new MetricObservation(Guid.NewGuid(), "fixture", "1", Capability, 0, 0, 0, 1000, null, 0, measurement);
        using var original = new MemoryStream();
        await CollectorProtocol.WriteReplyAsync(original, new(1, Guid.NewGuid(), [observation]), CancellationToken.None);
        var json = Encoding.UTF8.GetString(original.ToArray().AsSpan(4));
        json = mode switch
        {
            "schema" => json.Replace("\"SchemaVersion\":1", "\"SchemaVersion\":2", StringComparison.Ordinal),
            "provider" => json.Replace("\"ProviderId\":\"fixture/normal\"", "\"ProviderId\":\"forged\"", StringComparison.Ordinal),
            _ => json.Replace("\"Version\":1", "\"Version\":1,\"Version\":1", StringComparison.Ordinal),
        };
        var bytes = Encoding.UTF8.GetBytes(json);
        using var wire = new MemoryStream();
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        wire.Write(header);
        wire.Write(bytes);
        wire.Position = 0;
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => CollectorProtocol.ReadReplyAsync(wire, CancellationToken.None));
    }

    private static async Task WaitStartedAsync(IsolatedObservationProvider provider)
    {
        for (var attempt = 0; attempt < 250 && !provider.CleanupPending; attempt++) { await Task.Delay(20); }
        Assert.IsTrue(provider.CleanupPending, "Owned test child must actually start.");
    }

    private sealed class IndexedCatalog : IReadOnlyList<MetricCapability>
    {
        public int Count => 1;
        public MetricCapability this[int index] => index == 0 ? Capability : throw new ArgumentOutOfRangeException(nameof(index));
        public IEnumerator<MetricCapability> GetEnumerator() => throw new InvalidOperationException("Do not enumerate caller-owned input.");
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

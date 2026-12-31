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
    public async Task PreparedContractGraphIsBoundedAndDecodeStageStartsOnlyAfterCompleteWireFrame()
    {
        var count = CollectorProtocol.PrepareContracts(); Assert.IsTrue(count is > 3 and <= 128); Assert.AreEqual(count, CollectorProtocol.PrepareContracts());
        using var completeInvalid = new MemoryStream();
        var bytes = System.Text.Encoding.UTF8.GetBytes("{}"); await CollectorProtocol.WriteAsync(completeInvalid, bytes, 1024, CancellationToken.None); completeInvalid.Position = 0;
        var callbacks = 0;
        await Assert.ThrowsAsync<System.Text.Json.JsonException>(async () => await CollectorProtocol.ReadReplyCoreAsync(completeInvalid, CancellationToken.None, () => callbacks++));
        Assert.AreEqual(1, callbacks);
        using var truncated = new MemoryStream(new byte[] { 4, 0, 0, 0, 123 }); callbacks = 0;
        await Assert.ThrowsAsync<EndOfStreamException>(async () => await CollectorProtocol.ReadReplyCoreAsync(truncated, CancellationToken.None, () => callbacks++));
        Assert.AreEqual(0, callbacks);
    }
    [TestMethod]
    public async Task WorkerPhaseDrainDiscardsUnboundedNoiseAndAcceptsOnlyFixedCorrelatedCodes()
    {
        var request = Guid.NewGuid();
        var observed = new List<(Guid, WorkerReadStage)>();
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(new string('x', 20000) +
            $"NXR:{request:N}:1\nNXR:{Guid.Empty:N}:1\nNXR:{request:N}:13\nNXR:{request:N}:4\r\nNXR:{request:N}:8\nNXR:{request:N}:12\n"));
        await IsolatedObservationProvider.DrainWorkerStagesAsync(stream, (id, stage) => observed.Add((id, stage)), CancellationToken.None);
        CollectionAssert.AreEqual(new[] { (request, WorkerReadStage.StorageMapping), (request, WorkerReadStage.Publish), (request, WorkerReadStage.Battery) }, observed.ToArray());
    }

    [TestMethod]
    public async Task ResponsiveShutdownLongerThanOldGraceExitsNormallyWithinExistingCleanupBudget()
    {
        await using var provider = Create("slow-close", TimeSpan.FromSeconds(2));
        await provider.ReadAsync(CancellationToken.None);
        var watch = Stopwatch.StartNew(); await provider.StopAsync();
        Assert.AreEqual(0, provider.LastExitCode, "A responsive 900 ms shutdown must not be killed at 500 ms.");
        Assert.IsFalse(provider.CleanupPending); Assert.IsTrue(provider.IsRetired);
        Assert.IsTrue(watch.Elapsed >= TimeSpan.FromMilliseconds(800) && watch.Elapsed < TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public async Task FiveMetricPowerFixtureSharesOneOwnedWorkerAndPreservesHistoryAndCleanup()
    {
        await using var provider = new IsolatedObservationProvider(Fixture,
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Fixture))), "fixture/power",
            WindowsObservationProvider.CpuMemoryPowerCapabilities, TimeSpan.FromSeconds(3));
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        Assert.HasCount(5, model.Cards); Assert.AreEqual(1, model.HistoryFrameCount);
        var first = model.Cards.Single(card => card.Capability.MetricId == "power.ac");
        Assert.AreEqual("Connected", first.ValueText); Assert.AreEqual(MeasurementQuality.Synthetic, first.Quality);
        var session = first.Observation!.SessionId;
        await model.LoadAsync(CancellationToken.None);
        var second = model.Cards.Single(card => card.Capability.MetricId == "power.ac");
        Assert.AreEqual("Disconnected", second.ValueText); Assert.AreEqual(session, second.Observation!.SessionId);
        Assert.AreEqual(1L, second.Observation.Sequence); Assert.AreEqual(2, model.HistoryFrameCount);
        model.SelectedHistoryMetric = "battery.charging";
        Assert.AreEqual(1d, model.HistoryReadings[0].Measurement.Value);
        Assert.AreEqual(0d, model.HistoryReadings[1].Measurement.Value);
        await model.StopAsync();
        Assert.IsFalse(provider.CleanupPending); Assert.AreEqual(0, provider.LastExitCode);
    }

    [TestMethod]
    public async Task StorageAndPowerShareOneFixtureWorkerSevenCardsAndBoundedHistory()
    {
        var catalog = WindowsObservationProvider.CpuMemoryPowerCapabilities.Concat(WindowsObservationProvider.VolumeSpaceCapabilities).ToArray();
        await using var provider = new IsolatedObservationProvider(Fixture,
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Fixture))), "fixture/storage", catalog, TimeSpan.FromSeconds(3));
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None); Assert.HasCount(7, model.Cards);
        Assert.AreEqual("Connected", model.Cards.Single(card => card.Capability.MetricId == "power.ac").ValueText);
        var capacity = model.Cards.Single(card => card.Capability.MetricId == "storage.volume.capacity");
        Assert.AreEqual("1024", capacity.ValueText); Assert.AreEqual(MeasurementQuality.Synthetic, capacity.Quality);
        await model.LoadAsync(CancellationToken.None); model.SelectedHistoryMetric = "storage.volume.available";
        Assert.AreEqual(2, model.HistoryFrameCount); Assert.AreEqual(256d, model.HistoryReadings[0].Measurement.Value);
        Assert.AreEqual(128d, model.HistoryReadings[1].Measurement.Value);
        Assert.AreEqual(model.HistoryReadings[0].SessionId, model.HistoryReadings[1].SessionId);
        Assert.AreEqual(1L, model.HistoryReadings[1].Sequence);
        await model.StopAsync(); Assert.IsFalse(provider.CleanupPending); Assert.AreEqual(0, provider.LastExitCode);
    }

    [TestMethod]
    public async Task BlockedVolumeReadIsContainedByWorkerDeadlineWithoutPublishingPartialSevenMetricFrame()
    {
        var catalog = WindowsObservationProvider.CpuMemoryPowerCapabilities.Concat(WindowsObservationProvider.VolumeSpaceCapabilities).ToArray();
        await using var provider = new IsolatedObservationProvider(Fixture,
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Fixture))), "fixture/storage-hang", catalog, TimeSpan.FromSeconds(5));
        await Assert.ThrowsExactlyAsync<IOException>(async () => await provider.ReadAsync(CancellationToken.None));
        Assert.AreEqual(CollectorWorker.DeadlineExitCode, provider.LastExitCode); // Child250ms watchdog, not parent5s timeout.
        Assert.IsTrue(provider.IsRetired); Assert.IsFalse(provider.CleanupPending);
    }

    [TestMethod]
    public async Task MonitoringWaitsForPowerReadinessAndCannotReviveRetiredTransport()
    {
        await using var provider = Create("normal");
        await using var model = new MainViewModel(provider, enableMonitoring: true);
        Assert.IsFalse(model.CanStartMonitoring);
        StringAssert.Contains(model.RefreshGuidance, "Preparing power lifecycle protection");
        Assert.ThrowsExactly<InvalidOperationException>(() => model.StartMonitoringAsync());
        Assert.IsNull(provider.LastExitCode);
        Assert.IsFalse(provider.CleanupPending);
        model.ConfirmPowerNotificationsReady(); // Simulated successful registration; never subscribes to OS events.
        Assert.IsTrue(model.CanStartMonitoring);
        await provider.StopAsync();
        Assert.IsFalse(model.CanStartMonitoring);
        model.ConfirmPowerNotificationsReady();
        Assert.IsFalse(model.CanStartMonitoring);
        StringAssert.Contains(model.RefreshGuidance, "Collector session retired");
        Assert.ThrowsExactly<InvalidOperationException>(() => model.StartMonitoringAsync());
        Assert.IsNull(provider.LastExitCode, "No read/child was admitted by readiness checks.");
        Assert.AreEqual(0, model.HistoryFrameCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RetirementBetweenStartAndFirstReadStopsWithoutUiExceptionOrPublication(bool powerTransition)
    {
        await Task.Run(() =>
        {
            using var context = new DashboardTests.FixtureUiContext();
            context.Run(async () =>
            {
                await using var provider = Create("normal");
                await using var model = new MainViewModel(provider, enableMonitoring: true);
                model.ConfirmPowerNotificationsReady();
                Task? retired = null;
                model.PropertyChanged += (_, args) =>
                {
                    if (retired is null && args.PropertyName == nameof(MainViewModel.CanStopMonitoring) && model.CanStopMonitoring)
                    {
                        retired = powerTransition ? model.RetireForPowerTransition() : provider.StopAsync();
                    }
                };
                await model.StartMonitoringAsync();
                Assert.IsNotNull(retired);
                await retired;
                Assert.AreEqual(DashboardState.Stopped, model.State);
                Assert.IsFalse(model.CanStartMonitoring);
                Assert.IsFalse(model.CanStopMonitoring);
                Assert.AreEqual(0, model.MonitoringSamples);
                Assert.AreEqual(0, model.HistoryFrameCount);
                Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A" && card.Reason ==
                    (powerTransition ? "PowerLifecycleRequiresNewSession" : "CollectorSessionRetired")));
                Assert.IsNull(provider.LastExitCode);
                Assert.IsFalse(provider.CleanupPending);
            });
        }).WaitAsync(TimeSpan.FromSeconds(10));
    }

    [TestMethod]
    [DataRow("normal", MeasurementQuality.Synthetic)]
    [DataRow("missing", MeasurementQuality.Unavailable)]
    [DataRow("stderr", MeasurementQuality.Synthetic)]
    public async Task OwnedChildRoundtripPreservesIdentityNullAndZeroWithoutStderrBackpressure(string mode, MeasurementQuality quality)
    {
        await using var provider = Create(mode);
        Assert.IsNull(provider.LastReadFailure);
        var first = (await provider.ReadAsync(CancellationToken.None)).Single();
        Assert.IsNull(provider.LastReadFailure);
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
        var failure = provider.LastReadFailure!.Value;
        Assert.AreEqual("RequestExchange", failure.Stage);
        Assert.AreEqual("DeadlineExceeded", failure.Cause);
        Assert.IsTrue(double.IsFinite(failure.ElapsedMilliseconds) && failure.ElapsedMilliseconds >= 0);
        Assert.IsNull(failure.NativeErrorCode);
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
    public async Task CancellationDiscardsAdmittedReplyAndLetsResponsiveChildExitNormally()
    {
        await using var provider = Create("cancel-drain");
        await provider.ReadAsync(CancellationToken.None);
        using var cancel = new CancellationTokenSource();
        var read = provider.ReadAsync(cancel.Token).AsTask();
        await Task.Delay(50);
        await cancel.CancelAsync();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => read);
        await provider.StopAsync();
        Assert.AreEqual("Cancelled", provider.LastReadFailure?.Cause);
        Assert.IsTrue(provider.IsRetired);
        Assert.IsFalse(provider.CleanupPending);
        Assert.AreEqual(0, provider.LastExitCode);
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

    [TestMethod]
    public async Task ManagedWorkerProcessesRepeatedRequestsAndStopsWithoutAnOrphan()
    {
        await using var provider = Create("managed");
        Guid? session = null;
        for (var index = 0; index < 25; index++)
        {
            var item = (await provider.ReadAsync(CancellationToken.None)).Single();
            session ??= item.SessionId;
            Assert.AreEqual(session, item.SessionId);
            Assert.AreEqual(index, item.Sequence);
        }
        await provider.StopAsync();
        Assert.IsFalse(provider.CleanupPending);
    }

    [TestMethod]
    public async Task WorkerDeadlineExitsEvenWhenItsProviderBlocksASynchronousThread()
    {
        // Parent deadline is deliberately later: this failure must come from the child watchdog, not parent Kill.
        await using var provider = Create("managed-hang", TimeSpan.FromSeconds(5));
        var watch = Stopwatch.StartNew();
        await Assert.ThrowsExactlyAsync<IOException>(async () => await provider.ReadAsync(CancellationToken.None));
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(5));
        Assert.AreEqual(CollectorWorker.DeadlineExitCode, provider.LastExitCode,
            "A bootstrap/protocol crash cannot count as a watchdog success.");
        Assert.IsTrue(provider.IsRetired);
        Assert.IsFalse(provider.CleanupPending);
    }

    [TestMethod]
    public async Task ActualParentCrashClosesPipeAndChildExitsWhileProviderIsBlocked()
    {
        var started = DateTime.UtcNow;
        var capability = new MetricCapability("fixture.pid", "count", "supplied-only", "test-only");
        await using var supervisor = new IsolatedObservationProvider(Fixture,
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Fixture))), "fixture/supervisor", [capability], TimeSpan.FromSeconds(15));
        var marker = (await supervisor.ReadAsync(CancellationToken.None)).Single();
        using var child = Process.GetProcessById(checked((int)marker.Measurement.Value!.Value));
        Assert.IsTrue(string.Equals(Path.GetFullPath(child.MainModule!.FileName), Fixture, StringComparison.OrdinalIgnoreCase));
        Assert.IsTrue(child.StartTime.ToUniversalTime() >= started.AddSeconds(-1));
        _ = child.SafeHandle; // Observe this verified fixture via its held handle; never terminate/discover unrelated processes.
        try
        {
            await Assert.ThrowsExactlyAsync<IOException>(async () => await supervisor.ReadAsync(CancellationToken.None));
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(CollectorWorker.ParentLostExitCode, child.ExitCode,
                "Must be active-provider EOF containment, not the deadline/failsafe or parent cleanup.");
            Assert.AreEqual(31, supervisor.LastExitCode);
            Assert.IsFalse(supervisor.CleanupPending);
        }
        finally
        {
            // No tree/PID kill fallback: the test child's own30s failsafe bounds a broken fixture.
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(35));
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ProductWakeOnlyRenewsCleanCurrentGenerationAndRemembersOperatorIntent(bool live)
    {
        await using var provider = Create("missing");
        var renewals = 0;
        await using var model = new MainViewModel(provider, enableMonitoring: true, extendedSessions: true,
            privatePreview: true, continuousMonitoring: true, newSession: () => { renewals++; return Create("missing"); });
        model.ConfirmPowerNotificationsReady();
        var run = model.StartMonitoringAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (model.MonitoringSamples == 0 && !run.IsCompleted) { await Task.Delay(10, deadline.Token); }
        Assert.IsGreaterThan(0, model.MonitoringSamples);
        if (!live) { model.MarkOperatorPause(); await model.StopMonitoringAsync(); }
        var suspend = model.RetireForPowerTransition();
        var old = model.PowerEpoch;
        await model.DrainProductPowerAsync();
        await Task.WhenAll(suspend, run, model.RetireForPowerTransition());
        Assert.AreEqual(live, model.WasLiveAtSuspend);
        Assert.IsFalse(model.FinishProductPowerTransition(old));
        Assert.IsTrue(model.FinishProductPowerTransition(model.PowerEpoch));
        Assert.IsFalse(model.FinishProductPowerTransition(model.PowerEpoch));
        Assert.IsTrue(model.CanResumePreview);
        Assert.AreEqual(0, renewals);
        Assert.IsTrue(provider.IsRetired && !provider.CleanupPending);
        await model.PrepareMonitoringGuardAsync(CancellationToken.None);
        Assert.AreEqual(1, renewals);
        Assert.AreNotSame(provider, model.IsolatedCollector);
        model.CompleteMonitoringGuard();
    }

    [TestMethod]
    [DataRow("hang", true)]
    [DataRow("crash", false)]
    public async Task ProductCanExplicitlyRenewAConfirmedTimeoutButNeverAnUnknownExit(string mode, bool renewable)
    {
        await using var provider = Create(mode, TimeSpan.FromSeconds(2));
        await using var model = new MainViewModel(provider, enableMonitoring: true, extendedSessions: true,
            privatePreview: true, continuousMonitoring: true, newSession: () => Create(mode));
        model.ConfirmPowerNotificationsReady();
        await model.StartMonitoringAsync().WaitAsync(TimeSpan.FromSeconds(12));
        Assert.IsTrue(provider.IsRetired && !provider.CleanupPending);
        Assert.AreEqual(renewable, model.CanResumePreview, $"{provider.LastExitCode} {provider.LastReadFailure} {model.Cards[0].Reason}");
        Assert.AreEqual(renewable, MainWindow.LiveRecoveryHome(model, false)?.Destination == "resume");
    }

    [TestMethod]
    public async Task PowerRetirementFencesAResultAlreadyQueuedForUiPublication()
    {
        await Task.Run(() =>
        {
            using var context = new DashboardTests.FixtureUiContext();
            context.Run(async () =>
            {
                await using var provider = Create("managed");
                await using var model = new MainViewModel(provider);
                Task? retirement = null;
                context.BeforeDispatch = () =>
                {
                    context.BeforeDispatch = null;
                    retirement = model.RetireForPowerTransition();
                };
                await model.LoadAsync(CancellationToken.None);
                Assert.IsNotNull(retirement);
                Assert.AreEqual(0, model.HistoryFrameCount, "An old queued result must not cross the power fence.");
                Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
                await retirement;
                await model.StopForPowerTransitionAsync();
                Assert.IsFalse(provider.CleanupPending);
            });
        }).WaitAsync(TimeSpan.FromSeconds(15));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task PowerTransitionRetiresIdleOrBusySessionAndNeverResumes(bool busy)
    {
        await using var provider = Create(busy ? "late" : "managed", TimeSpan.FromSeconds(10));
        await using var model = new MainViewModel(provider);
        Assert.IsTrue(model.RequiresPowerNotifications);
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(1, model.HistoryFrameCount);
        var read = busy ? model.LoadAsync(CancellationToken.None) : Task.CompletedTask;
        // Same thread-safe entry point used by the OS notification BEFORE Dispatcher completion.
        await Task.Run(model.RetireForPowerTransition);
        Assert.IsFalse(model.CanRefresh);
        await read;
        await model.StopForPowerTransitionAsync();
        await model.StopForPowerTransitionAsync(); // Duplicate Suspend/Resume must be idempotent.
        Assert.AreEqual(DashboardState.Stopped, model.State);
        Assert.AreEqual(0, model.HistoryFrameCount);
        Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A" && card.Reason == "PowerLifecycleRequiresNewSession"));
        StringAssert.Contains(model.RefreshGuidance, "no automatic resume");
        Assert.IsFalse(provider.CleanupPending);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => model.LoadAsync(CancellationToken.None));
    }

    private sealed class IndexedCatalog : IReadOnlyList<MetricCapability>
    {
        public int Count => 1;
        public MetricCapability this[int index] => index == 0 ? Capability : throw new ArgumentOutOfRangeException(nameof(index));
        public IEnumerator<MetricCapability> GetEnumerator() => throw new InvalidOperationException("Do not enumerate caller-owned input.");
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

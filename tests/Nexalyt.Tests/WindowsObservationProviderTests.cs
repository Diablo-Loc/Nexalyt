using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class WindowsObservationProviderTests
{
    [TestMethod]
    public async Task GoldenReadsCarrySessionSourceScopeAndActualCpuInterval()
    {
        var (provider, reader, clock) = Create();
        var first = await provider.ReadAsync(CancellationToken.None);
        Assert.AreEqual("CpuWarmupRequired", first[0].Measurement.Reason);
        Assert.IsNull(first[0].IntervalTicks);
        clock.Advance(TimeSpan.FromSeconds(2));
        reader.Cpu = new(new CpuCounters(170, 1200, 600), 1);
        var readings = await provider.ReadAsync(CancellationToken.None);
        Assert.AreEqual(3, readings.Count);
        Assert.AreEqual(100.0 * 230 / 300, readings[0].Measurement.Value!.Value, 1e-10);
        Assert.AreEqual(2000L, readings[0].IntervalTicks);
        Assert.AreEqual(75.0, readings[1].Measurement.Value);
        Assert.AreEqual(50.0, readings[2].Measurement.Value);
        foreach (var observation in readings)
        {
            Assert.AreEqual(1, observation.SchemaVersion);
            Assert.AreEqual(provider.Id, observation.ProviderId);
            Assert.AreEqual("0.1.0-dev", observation.ProviderVersion);
            Assert.AreEqual("local-system", observation.DeviceAlias);
            Assert.AreNotEqual(Guid.Empty, observation.SessionId);
            Assert.AreEqual(first[0].SessionId, observation.SessionId);
            Assert.AreEqual(1L, observation.Sequence);
            Assert.AreEqual(0L, observation.DiscardedReadCount);
            Assert.AreEqual(1000L, observation.TimestampFrequency);
            Assert.AreEqual(clock.GetTimestamp(), observation.CaptureCompleted);
            Assert.AreEqual(clock.GetUtcNow(), observation.Measurement.TimestampUtc);
            Assert.AreEqual(MeasurementQuality.Measured, observation.Measurement.Quality);
            Assert.AreEqual(observation.Capability.MetricId, observation.Measurement.MetricId);
        }

        Assert.IsNull(readings[1].IntervalTicks);
        Assert.IsNull(readings[2].IntervalTicks);
        Assert.AreEqual("GetSystemTimes", readings[0].Capability.Api);
        Assert.AreEqual("system-single-processor-group", readings[0].Capability.Scope);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<MetricObservation>)readings).Clear());
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<MetricCapability>)provider.Capabilities).Clear());
    }

    [TestMethod]
    public async Task PerMetricCaptureWindowIncludesReadDurationNotTimerCadence()
    {
        var (provider, reader, clock) = Create();
        reader.BeforeRead = _ => clock.Advance(TimeSpan.FromMilliseconds(100));
        var observations = await provider.ReadAsync(CancellationToken.None);
        Assert.AreEqual(100L, observations[0].CaptureCompleted - observations[0].CaptureStarted);
        Assert.AreEqual(100L, observations[1].CaptureCompleted - observations[1].CaptureStarted);
        Assert.AreEqual(100L, observations[2].CaptureCompleted - observations[2].CaptureStarted);
        Assert.IsTrue(observations[0].CaptureCompleted <= observations[1].CaptureStarted);
        Assert.IsTrue(observations[1].CaptureCompleted <= observations[2].CaptureStarted);
    }

    [TestMethod]
    public async Task FailureIsPerMetricAndCpuMustWarmUpAgain()
    {
        var (provider, reader, clock) = Create();
        await provider.ReadAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(1));
        reader.CpuFailure = "Win32Error5";
        var failed = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(failed[0], MeasurementQuality.Unavailable, "Win32Error5");
        Assert.AreEqual(75.0, failed[1].Measurement.Value);
        reader.CpuFailure = null;
        clock.Advance(TimeSpan.FromSeconds(1));
        var recovered = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(recovered[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
    }

    [TestMethod]
    public async Task SnapshotFailuresPreserveUnknownNotZero()
    {
        var (provider, reader, _) = Create();
        reader.MemoryRead = () => new WindowsReadResult<PhysicalMemorySnapshot>("NativeCallFailed");
        reader.BatteryRead = () => new WindowsReadResult<BatterySnapshot>("Win32Error5");
        var failed = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(failed[1], MeasurementQuality.Unavailable, "NativeCallFailed");
        AssertMissing(failed[2], MeasurementQuality.Unavailable, "Win32Error5");
    }

    [TestMethod]
    [DataRow("library", "NativeLibraryUnavailable")]
    [DataRow("entry", "NativeEntryPointUnavailable")]
    [DataRow("architecture", "NativeArchitectureMismatch")]
    [DataRow("permission", "AccessDenied")]
    public async Task ExpectedBoundaryExceptionsDoNotLeakMessagesOrElevate(string failure, string reason)
    {
        var (provider, reader, _) = Create();
        reader.MemoryRead = () => throw failure switch
        {
            "library" => new DllNotFoundException("sensitive path"),
            "entry" => new EntryPointNotFoundException("sensitive path"),
            "architecture" => new BadImageFormatException("sensitive path"),
            _ => new UnauthorizedAccessException("sensitive path"),
        };
        var readings = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(readings[1], MeasurementQuality.Unavailable, reason);
        Assert.AreEqual(50.0, readings[2].Measurement.Value);
        Assert.AreEqual(3, reader.Calls);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public async Task AmbiguousCpuScopeNeverBecomesWholeMachineValue(int groups)
    {
        var (provider, reader, clock) = Create();
        await provider.ReadAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(1));
        reader.Cpu = reader.Cpu with { ProcessorGroupCount = groups };
        var readings = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(readings[0], MeasurementQuality.Unavailable, "ProcessorGroupScopeUnsupported");
        reader.Cpu = reader.Cpu with { ProcessorGroupCount = 1 };
        clock.Advance(TimeSpan.FromSeconds(1));
        AssertMissing((await provider.ReadAsync(CancellationToken.None))[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
    }

    [TestMethod]
    public async Task InvalidCountersAreNotRetainedAsBaseline()
    {
        var (provider, reader, clock) = Create();
        await provider.ReadAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(1));
        reader.Cpu = new(new CpuCounters(1, 2, 3), 1);
        AssertMissing((await provider.ReadAsync(CancellationToken.None))[0], MeasurementQuality.Invalid, "CpuCounterReset");
        clock.Advance(TimeSpan.FromSeconds(1));
        reader.Cpu = new(new CpuCounters(100, 1000, 500), 1);
        AssertMissing((await provider.ReadAsync(CancellationToken.None))[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
    }

    [TestMethod]
    public async Task LongGapStartsANewCpuSegmentWithoutInventingLostSampleCount()
    {
        var (provider, _, clock) = Create();
        await provider.ReadAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(6));
        var readings = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(readings[0], MeasurementQuality.Unavailable, "CpuSamplingGap");
        Assert.IsNull(readings[0].IntervalTicks);
        // Pull provider has no scheduler: missed timer ticks/events are not known.
        Assert.AreEqual(0L, readings[0].DiscardedReadCount);
    }

    [TestMethod]
    public async Task BackwardUtcStartsANewSegmentButCannotCreateANegativeRate()
    {
        var (provider, _, clock) = Create();
        await provider.ReadAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(1));
        clock.Utc -= TimeSpan.FromMinutes(1);
        AssertMissing((await provider.ReadAsync(CancellationToken.None))[0], MeasurementQuality.Unavailable, "CpuClockDiscontinuity");
    }

    [TestMethod]
    public async Task NonProgressingMonotonicEndpointDoesNotProduceACpuValue()
    {
        var (provider, _, _) = Create();
        await provider.ReadAsync(CancellationToken.None);
        AssertMissing((await provider.ReadAsync(CancellationToken.None))[0], MeasurementQuality.Unavailable, "CpuClockDiscontinuity");
    }

    [TestMethod]
    public async Task ForwardUtcJumpDoesNotBecomeAnElapsedTimeDenominator()
    {
        var (provider, _, clock) = Create();
        await provider.ReadAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(1));
        clock.Utc += TimeSpan.FromHours(1);
        AssertMissing((await provider.ReadAsync(CancellationToken.None))[0], MeasurementQuality.Unavailable, "CpuClockDiscontinuity");
    }

    [TestMethod]
    public async Task FrequencyChangeRejectsCrossClockPairingAndResetsBaseline()
    {
        var (provider, _, clock) = Create();
        await provider.ReadAsync(CancellationToken.None);
        clock.Frequency = 2000;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await provider.ReadAsync(CancellationToken.None));
        clock.Frequency = 1000;
        clock.Advance(TimeSpan.FromSeconds(1));
        AssertMissing((await provider.ReadAsync(CancellationToken.None))[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
    }

    [TestMethod]
    public async Task MidCallFrequencyChangeCannotProduceAMislabeledCapture()
    {
        var (provider, reader, clock) = Create();
        reader.BeforeRead = _ => clock.Frequency = 2000;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await provider.ReadAsync(CancellationToken.None));
        Assert.AreEqual(1, reader.Calls);
        reader.BeforeRead = null;
        clock.Frequency = 1000;
        clock.Advance(TimeSpan.FromSeconds(1));
        var readings = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(readings[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
        Assert.AreEqual(1L, readings[0].DiscardedReadCount);
    }

    [TestMethod]
    public async Task BadSnapshotsAreIsolatedAndRealBatteryZeroRemainsZero()
    {
        var (provider, reader, _) = Create();
        reader.MemoryRead = () => new WindowsReadResult<PhysicalMemorySnapshot>(value: new(0, 1));
        reader.BatteryRead = () => new WindowsReadResult<BatterySnapshot>(value: new(4, 0));
        var readings = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(readings[1], MeasurementQuality.Invalid, "InvalidPhysicalMemorySnapshot");
        Assert.AreEqual(0.0, readings[2].Measurement.Value);
        Assert.AreEqual(MeasurementQuality.Measured, readings[2].Measurement.Quality);
    }

    [TestMethod]
    public async Task PreCancelledReadNeverCallsReaderOrConsumesSequence()
    {
        var (provider, reader, _) = Create();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await provider.ReadAsync(cancellation.Token));
        Assert.AreEqual(0, reader.Calls);
        Assert.AreEqual(0L, (await provider.ReadAsync(CancellationToken.None))[0].Sequence);
    }

    [TestMethod]
    public async Task MidReadCancellationDiscardsWholeAttemptAndResetsCpu()
    {
        var (provider, reader, clock) = Create();
        await provider.ReadAsync(CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        reader.BeforeRead = api =>
        {
            if (api == "memory")
            {
                cancellation.Cancel();
            }
        };
        clock.Advance(TimeSpan.FromSeconds(1));
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await provider.ReadAsync(cancellation.Token));
        Assert.AreEqual(5, reader.Calls); // initial 3 + CPU + memory, no battery/retry
        reader.BeforeRead = null;
        clock.Advance(TimeSpan.FromSeconds(1));
        var readings = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(readings[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
        Assert.IsTrue(readings.All(reading => reading.Sequence == 2 && reading.DiscardedReadCount == 1));
    }

    [TestMethod]
    public async Task OverlappingReadIsRejectedWithoutQueueOrExtraReaderCall()
    {
        var (provider, reader, _) = Create();
        reader.BeforeRead = _ => Assert.ThrowsExactly<InvalidOperationException>(
            () => provider.ReadAsync(CancellationToken.None).AsTask().GetAwaiter().GetResult());
        await provider.ReadAsync(CancellationToken.None);
        Assert.AreEqual(3, reader.Calls);
    }

    [TestMethod]
    public async Task UnexpectedFailureIsNotFalselyReportedAsSuccessfulReading()
    {
        var (provider, reader, clock) = Create();
        reader.MemoryRead = () => throw new InvalidOperationException("fixture failure");
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await provider.ReadAsync(CancellationToken.None));
        reader.MemoryRead = () => new WindowsReadResult<PhysicalMemorySnapshot>(value: new(100, 25));
        clock.Advance(TimeSpan.FromSeconds(1));
        var readings = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(readings[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
        Assert.AreEqual(1L, readings[0].DiscardedReadCount);
    }

    [TestMethod]
    public async Task InvalidMonotonicCaptureFailsWithoutClampingAndReleasesAdmission()
    {
        var (provider, reader, clock) = Create();
        reader.BeforeRead = _ => clock.Ticks--;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await provider.ReadAsync(CancellationToken.None));
        reader.BeforeRead = null;
        clock.Advance(TimeSpan.FromSeconds(1));
        AssertMissing((await provider.ReadAsync(CancellationToken.None))[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
    }

    [TestMethod]
    public void ConstructorRejectsInvalidSessionAndGapBudget()
    {
        var (_, reader, clock) = Create();
        Assert.ThrowsExactly<ArgumentException>(() => new WindowsObservationProvider(reader, clock, Guid.Empty, TimeSpan.FromSeconds(5)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.Zero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromMinutes(2)));
        Assert.ThrowsExactly<ArgumentException>(() => new WindowsReadResult<BatterySnapshot>(" "));
    }

    [TestMethod]
    public async Task CpuMemoryProfileNeverInvokesBatteryAndKeepsRealQualitySemantics()
    {
        var (_, reader, clock) = Create();
        reader.BatteryRead = () => throw new InvalidOperationException("BatteryMustNotBeRead");
        var provider = new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includeBattery: false);
        var warmup = await provider.ReadAsync(CancellationToken.None);
        Assert.AreEqual(2, warmup.Count);
        Assert.AreEqual(2, provider.Capabilities.Count);
        CollectionAssert.AreEqual(WindowsObservationProvider.CpuMemoryCapabilities.ToArray(), provider.Capabilities.ToArray());
        AssertMissing(warmup[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
        Assert.AreEqual(75d, warmup[1].Measurement.Value);
        clock.Advance(TimeSpan.FromSeconds(1));
        reader.Cpu = new(new CpuCounters(200, 1200, 600), 1);
        var next = await provider.ReadAsync(CancellationToken.None);
        Assert.AreEqual(4, reader.Calls);
        Assert.AreEqual(MeasurementQuality.Measured, next[0].Measurement.Quality);
        Assert.IsFalse(next.Any(item => item.Measurement.Quality == MeasurementQuality.Synthetic));
    }

    [TestMethod]
    public async Task PowerProfileReadsOnceAndSharesActualCaptureWindowForAllPowerValues()
    {
        var (_, reader, clock) = Create();
        reader.BeforeRead = _ => clock.Advance(TimeSpan.FromMilliseconds(100));
        reader.BatteryRead = () => new(value: new(8, 255, 1)); // Percentage unknown, charging and AC remain independently valid.
        var provider = new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includePower: true);
        var values = await provider.ReadAsync(CancellationToken.None);
        Assert.AreEqual(3, reader.Calls); Assert.HasCount(5, values);
        CollectionAssert.AreEqual(WindowsObservationProvider.CpuMemoryPowerCapabilities.ToArray(), provider.Capabilities.ToArray());
        var battery = values[2]; AssertMissing(battery, MeasurementQuality.Unavailable, "BatteryPercentageUnknown");
        foreach (var power in values.Skip(2))
        {
            Assert.AreEqual(battery.CaptureStarted, power.CaptureStarted);
            Assert.AreEqual(battery.CaptureCompleted, power.CaptureCompleted);
            Assert.AreEqual(100L, power.CaptureCompleted - power.CaptureStarted);
            Assert.AreEqual(battery.Measurement.TimestampUtc, power.Measurement.TimestampUtc);
            Assert.AreEqual(battery.SessionId, power.SessionId); Assert.AreEqual(battery.Sequence, power.Sequence);
            Assert.AreEqual(battery.DiscardedReadCount, power.DiscardedReadCount);
            Assert.AreEqual("GetSystemPowerStatus", power.Capability.Api);
            Assert.IsNull(power.IntervalTicks);
        }
        Assert.AreEqual(1d, values[3].Measurement.Value); Assert.AreEqual("bool", values[3].Measurement.Unit);
        Assert.AreEqual(1d, values[4].Measurement.Value);
        Assert.AreEqual("Connected", Nexalyt.Desktop.MetricCard.FromObservation(values[3]).ValueText);
        Assert.AreEqual("Charging", Nexalyt.Desktop.MetricCard.FromObservation(values[4]).ValueText);
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(values, provider.Capabilities, out _));
        Assert.ThrowsExactly<ArgumentException>(() => new WindowsObservationProvider(reader, clock, Guid.NewGuid(),
            TimeSpan.FromSeconds(5), includeBattery: false, includePower: true));
        Assert.AreEqual(byte.MaxValue, new BatterySnapshot(0, 50).AcLineStatus); // Legacy supplied readers cannot invent AC offline.
    }

    [TestMethod]
    public async Task MissingBatteryAndUnknownAcDoNotEraseValidRamOrFabricateZero()
    {
        var (_, reader, clock) = Create();
        reader.BatteryRead = () => new(value: new(128, 0));
        var provider = new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includePower: true);
        var values = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(values[2], MeasurementQuality.Unavailable, "BatteryAbsent");
        AssertMissing(values[3], MeasurementQuality.Unavailable, "AcStatusUnknown");
        AssertMissing(values[4], MeasurementQuality.Unavailable, "BatteryAbsent");
        Assert.AreEqual(75d, values[1].Measurement.Value);
        reader.BatteryRead = () => throw new UnauthorizedAccessException("private-path");
        values = await provider.ReadAsync(CancellationToken.None);
        foreach (var power in values.Skip(2)) { AssertMissing(power, MeasurementQuality.Unavailable, "AccessDenied"); }
        Assert.AreEqual(75d, values[1].Measurement.Value);
        reader.BatteryRead = () => new(value: new(0, 50, 0));
        values = await provider.ReadAsync(CancellationToken.None);
        var ac = Nexalyt.Desktop.MetricCard.FromObservation(values[3]);
        var charging = Nexalyt.Desktop.MetricCard.FromObservation(values[4]);
        Assert.AreEqual("Disconnected", ac.ValueText); Assert.AreEqual("Not charging", charging.ValueText);
        Assert.AreEqual(string.Empty, ac.Unit); Assert.AreEqual(0d, values[3].Measurement.Value);
        Assert.AreEqual("N/A", ac.AsStale().ValueText); Assert.AreEqual("DisplayFreshnessExpired", charging.AsStale().Reason);
    }

    [TestMethod]
    public async Task CancellationDuringPowerReadDiscardsAllFiveAndStartsCpuBaselineAgain()
    {
        var (_, reader, clock) = Create();
        var provider = new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includePower: true);
        await provider.ReadAsync(CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        reader.BatteryRead = () => { cancellation.Cancel(); return new(value: new(8, 50, 1)); };
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await provider.ReadAsync(cancellation.Token));
        reader.BatteryRead = () => new(value: new(0, 49, 0));
        clock.Advance(TimeSpan.FromSeconds(1)); reader.Cpu = new(new CpuCounters(200, 1200, 600), 1);
        var values = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(values[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
        Assert.IsTrue(values.All(value => value.DiscardedReadCount == 1 && value.Sequence == 2));
        Assert.AreEqual(0d, values[3].Measurement.Value); Assert.AreEqual(0d, values[4].Measurement.Value);
    }

    [TestMethod]
    public async Task VolumeSnapshotFeedsTwoGiBValuesWithOneReadAndSharedTiming()
    {
        var (_, reader, clock) = Create();
        var volume = new SuppliedVolume { Callback = () => { clock.Advance(TimeSpan.FromMilliseconds(200)); return new(value: new(1L << 40, 256L << 30)); } };
        var provider = new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includePower: true, volumeReader: volume);
        Assert.AreEqual(0, volume.Calls); Assert.HasCount(7, provider.Capabilities); // No construction/background I/O.
        var values = await provider.ReadAsync(CancellationToken.None);
        Assert.AreEqual(1, volume.Calls); Assert.AreEqual(3, reader.Calls); Assert.HasCount(7, values);
        var capacity = values[5]; var available = values[6];
        Assert.AreEqual(1024d, capacity.Measurement.Value); Assert.AreEqual(256d, available.Measurement.Value);
        Assert.AreEqual("GiB", available.Measurement.Unit);
        Assert.AreEqual(200L, capacity.CaptureCompleted - capacity.CaptureStarted);
        Assert.AreEqual(capacity.CaptureStarted, available.CaptureStarted); Assert.AreEqual(capacity.CaptureCompleted, available.CaptureCompleted);
        Assert.AreEqual(capacity.Measurement.TimestampUtc, available.Measurement.TimestampUtc);
        Assert.AreEqual(capacity.SessionId, available.SessionId); Assert.AreEqual(capacity.Sequence, available.Sequence);
        Assert.IsNull(available.IntervalTicks); Assert.IsTrue(available.Capability.Scope.Contains("caller-available", StringComparison.Ordinal));
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(values, provider.Capabilities, out _));
        var card = Nexalyt.Desktop.MetricCard.FromObservation(available);
        StringAssert.Contains(card.Title, "available to Nexalyt"); StringAssert.Contains(card.StatusText, "quotas");
        StringAssert.Contains(card.StatusText, "does not identify an SSD"); Assert.AreEqual("N/A", card.AsStale().ValueText);
    }

    [TestMethod]
    public async Task VolumeFailureDoesNotEraseCpuRamPowerAndCancellationDiscardsWholeAttempt()
    {
        var (_, reader, clock) = Create();
        var volume = new SuppliedVolume { Callback = () => throw new System.IO.IOException("private-path") };
        var provider = new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includePower: true, volumeReader: volume);
        var values = await provider.ReadAsync(CancellationToken.None);
        Assert.AreEqual(75d, values[1].Measurement.Value); Assert.AreEqual(50d, values[2].Measurement.Value);
        foreach (var item in values.Skip(5)) { AssertMissing(item, MeasurementQuality.Unavailable, "VolumeReadFailed"); }
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(values, provider.Capabilities, out _));
        volume.Callback = () => new("VolumeNotReady"); values = await provider.ReadAsync(CancellationToken.None);
        foreach (var item in values.Skip(5)) { AssertMissing(item, MeasurementQuality.Unavailable, "VolumeNotReady"); }
        volume.Callback = () => throw new UnauthorizedAccessException("private-name"); values = await provider.ReadAsync(CancellationToken.None);
        foreach (var item in values.Skip(5)) { AssertMissing(item, MeasurementQuality.Unavailable, "AccessDenied"); }
        using var cancellation = new CancellationTokenSource();
        volume.Callback = () => { cancellation.Cancel(); return new(value: new(100, 0)); };
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await provider.ReadAsync(cancellation.Token));
        volume.Callback = () => new(value: new(100, 0)); clock.Advance(TimeSpan.FromSeconds(1));
        values = await provider.ReadAsync(CancellationToken.None);
        AssertMissing(values[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
        Assert.IsTrue(values.All(item => item.DiscardedReadCount == 1 && item.Sequence == 4));
        Assert.AreEqual(0d, values[6].Measurement.Value);
        Assert.AreEqual("0", Nexalyt.Desktop.MetricCard.FromObservation(values[6]).ValueText);
        Assert.AreEqual("< 0.01", Nexalyt.Desktop.MetricCard.FromObservation(values[5]).ValueText);
    }

    [TestMethod]
    [DataRow("C:")]
    [DataRow("C:/")]
    [DataRow("C:\\folder")]
    [DataRow("\\\\server\\share")]
    [DataRow("\\\\?\\C:\\")]
    [DataRow("C:\\:stream")]
    [DataRow("C:\\ ")]
    [DataRow("1:\\")]
    public void RealVolumeReaderRejectsNonRootPathsBeforeAnyIo(string root)
    {
        var type = typeof(WindowsObservationProvider).Assembly.GetType("Nexalyt.Modules.Telemetry.DriveVolumeReader", throwOnError: true)!;
        var error = Assert.ThrowsExactly<System.Reflection.TargetInvocationException>(() => Activator.CreateInstance(type, root));
        Assert.IsInstanceOfType<ArgumentException>(error.InnerException);
    }

    [TestMethod]
    public void RealVolumeReaderConstructionOnlyNormalizesRootWithoutIo()
    {
        var type = typeof(WindowsObservationProvider).Assembly.GetType("Nexalyt.Modules.Telemetry.DriveVolumeReader", throwOnError: true)!;
        Assert.IsFalse(type.IsPublic); Assert.IsNull(type.TypeInitializer);
        var instance = Activator.CreateInstance(type, "z:\\"); // Pure syntax validation, no method Read invocation.
        Assert.IsInstanceOfType<IVolumeSpaceReader>(instance);
        Assert.AreEqual("Z:\\", type.GetField("_root", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(instance));
    }

    [TestMethod]
    public async Task PhysicalMemoryDetailsUseOneReadAndShareProvenanceWithoutChangingLegacyCatalogs()
    {
        var (_, reader, clock) = Create(); var memoryCalls = 0;
        reader.BeforeRead = _ => clock.Advance(TimeSpan.FromMilliseconds(100));
        reader.MemoryRead = () => new(value: new(32UL << 30, (ulong)++memoryCalls * (8UL << 30)));
        var provider = new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5),
            includeBattery: false, includeMemoryDetails: true);
        Assert.AreEqual(0, reader.Calls); Assert.HasCount(5, provider.Capabilities);
        var first = await provider.ReadAsync(default);
        Assert.AreEqual(2, reader.Calls); Assert.AreEqual(1, memoryCalls);
        var percent = first[1]; Assert.AreEqual(75d, percent.Measurement.Value);
        var details = first.Skip(2).ToArray(); Assert.HasCount(3, details);
        Assert.AreEqual(32d, details[0].Measurement.Value); Assert.AreEqual(8d, details[1].Measurement.Value); Assert.AreEqual(24d, details[2].Measurement.Value);
        foreach (var item in details)
        {
            Assert.AreEqual("GiB", item.Measurement.Unit); Assert.AreEqual(MeasurementQuality.Measured, item.Measurement.Quality);
            Assert.AreEqual(percent.CaptureStarted, item.CaptureStarted); Assert.AreEqual(percent.CaptureCompleted, item.CaptureCompleted);
            Assert.AreEqual(percent.Measurement.TimestampUtc, item.Measurement.TimestampUtc); Assert.IsNull(item.IntervalTicks);
            Assert.AreEqual(percent.SessionId, item.SessionId); Assert.AreEqual(percent.Sequence, item.Sequence);
            Assert.AreEqual(percent.ProviderId, item.ProviderId); Assert.AreEqual(percent.Capability.Api, item.Capability.Api);
            Assert.AreEqual(percent.Capability.Scope, item.Capability.Scope); Assert.AreEqual(100L, item.CaptureCompleted - item.CaptureStarted);
            var card = Nexalyt.Desktop.MetricCard.FromObservation(item);
            Assert.AreEqual("GiB", card.Unit); Assert.AreEqual("N/A", card.AsStale().ValueText);
        }
        Assert.AreEqual("Physical RAM available", Nexalyt.Desktop.MetricCard.FromObservation(details[1]).Title);
        StringAssert.Contains(Nexalyt.Desktop.MetricCard.FromObservation(details[1]).StatusText, "standby");
        StringAssert.Contains(Nexalyt.Desktop.MetricCard.FromObservation(details[2]).StatusText, "not process memory");
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(first, provider.Capabilities, out _));
        var second = await provider.ReadAsync(default);
        Assert.AreEqual(2, memoryCalls); Assert.AreEqual(16d, second[3].Measurement.Value); Assert.AreEqual(16d, second[4].Measurement.Value);
        Assert.AreEqual(24d, first[4].Measurement.Value); // Prior immutable snapshot remains unchanged.
        Assert.HasCount(2, new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includeBattery: false).Capabilities);
        Assert.HasCount(3, new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5)).Capabilities);
    }

    [TestMethod]
    [DataRow("failure", MeasurementQuality.Unavailable, "NativeCallFailed")]
    [DataRow("denied", MeasurementQuality.Unavailable, "AccessDenied")]
    [DataRow("zero-total", MeasurementQuality.Invalid, "InvalidPhysicalMemorySnapshot")]
    [DataRow("over-total", MeasurementQuality.Invalid, "InvalidPhysicalMemorySnapshot")]
    public async Task PhysicalMemoryDetailsPropagateFailureAndRecoverWithoutInventingZeros(string fault, MeasurementQuality quality, string reason)
    {
        var (_, reader, clock) = Create();
        reader.MemoryRead = () => fault switch
        {
            "failure" => new("NativeCallFailed"),
            "denied" => throw new UnauthorizedAccessException("private data must not escape"),
            "zero-total" => new(value: new(0, 0)),
            _ => new(value: new(10, 11)),
        };
        var provider = new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includeMemoryDetails: true);
        var failed = await provider.ReadAsync(default);
        foreach (var item in failed.Where(item => item.Capability.MetricId.StartsWith("memory.physical.", StringComparison.Ordinal)))
        { AssertMissing(item, quality, reason); Assert.AreEqual("N/A", Nexalyt.Desktop.MetricCard.FromObservation(item).ValueText); }
        Assert.AreEqual(50d, failed[2].Measurement.Value); Assert.AreEqual(3, reader.Calls);
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(failed, provider.Capabilities, out _));
        reader.MemoryRead = () => new(value: new(16UL << 30, 0));
        var recovered = await provider.ReadAsync(default);
        Assert.AreEqual(0d, recovered[4].Measurement.Value); Assert.AreEqual(16d, recovered[5].Measurement.Value);
        Assert.AreEqual("0", Nexalyt.Desktop.MetricCard.FromObservation(recovered[4]).ValueText);
        reader.MemoryRead = () => new(value: new(100, 99));
        var tiny = await provider.ReadAsync(default);
        Assert.AreEqual("< 0.01", Nexalyt.Desktop.MetricCard.FromObservation(tiny[5]).ValueText);
    }

    [TestMethod]
    public async Task PhysicalMemoryDetailCancellationDiscardsWholeAttemptAndDoesNotBridgeCpu()
    {
        var (_, reader, clock) = Create(); using var cancellation = new CancellationTokenSource();
        reader.MemoryRead = () => { cancellation.Cancel(); return new(value: new(32UL << 30, 8UL << 30)); };
        var provider = new WindowsObservationProvider(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5), includeMemoryDetails: true);
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await provider.ReadAsync(cancellation.Token));
        Assert.AreEqual(2, reader.Calls); // No partial frame/power read follows cancellation.
        reader.MemoryRead = () => new(value: new(32UL << 30, 8UL << 30)); clock.Advance(TimeSpan.FromSeconds(1));
        var recovered = await provider.ReadAsync(default);
        AssertMissing(recovered[0], MeasurementQuality.Unavailable, "CpuWarmupRequired");
        Assert.IsTrue(recovered.All(item => item.Sequence == 1 && item.DiscardedReadCount == 1));
        Assert.AreEqual(24d, recovered[5].Measurement.Value);
    }

    [TestMethod]
    public async Task TenMetricFramesRemainInsideExistingHistoryLimitsAcrossSixHundredSuppliedReads()
    {
        var (_, reader, clock) = Create(); var session = Guid.NewGuid();
        reader.MemoryRead = () => new(value: new(32UL << 30, 8UL << 30));
        var volume = new SuppliedVolume { Callback = () => new(value: new(1L << 40, 256L << 30)) };
        var provider = new WindowsObservationProvider(reader, clock, session, TimeSpan.FromSeconds(5),
            includePower: true, volumeReader: volume, includeMemoryDetails: true);
        var history = new InMemoryHistoryBuffer(); var largestFrameBytes = 0;
        for (var index = 0; index < 600; index++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(250));
            var values = await provider.ReadAsync(default); Assert.HasCount(10, values);
            Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(values, provider.Capabilities, out var frame));
            largestFrameBytes = Math.Max(largestFrameBytes, frame!.PayloadBytes);
            Assert.AreEqual(HistoryResult.Accepted, history.TryAppend(frame));
        }
        Assert.AreEqual(1800, reader.Calls); Assert.AreEqual(600, volume.Calls);
        Assert.AreEqual(HistoryResult.Accepted, history.TryGetSnapshot(session, clock.Ticks, clock.TimestampFrequency, out var snapshot));
        Assert.HasCount(300, snapshot!.Frames); Assert.AreEqual(600L, snapshot.AcceptedCount); Assert.AreEqual(300L, snapshot.EvictedCount);
        Assert.IsTrue(snapshot.PayloadBytes <= InMemoryHistoryBuffer.MaximumPayloadBytes);
        Assert.IsTrue(largestFrameBytes <= HistoryFrame.MaximumPayloadBytes);
        Assert.IsTrue(snapshot.Frames.All(frame => frame.Observations.Count == 10 &&
            frame.Observations.Single(item => item.Capability.MetricId == "memory.physical.used").Measurement.Value == 24));
        Console.WriteLine($"Supplied data only:600 reads/10 metrics; retained={snapshot.Frames.Count}; largestFrameBytes={largestFrameBytes}; retainedPayloadBytes={snapshot.PayloadBytes}. Serialized payload accounting, not measured heap/endurance.");
    }

    private sealed class SuppliedVolume : IVolumeSpaceReader
    {
        public int Calls { get; private set; }
        public required Func<WindowsReadResult<VolumeSpaceSnapshot>> Callback { get; set; }
        public WindowsReadResult<VolumeSpaceSnapshot> Read() { Calls++; return Callback(); }
    }

    private static void AssertMissing(MetricObservation observation, MeasurementQuality quality, string reason)
    {
        Assert.IsNull(observation.Measurement.Value);
        Assert.AreEqual(quality, observation.Measurement.Quality);
        Assert.AreEqual(reason, observation.Measurement.Reason);
    }

    private static (WindowsObservationProvider Provider, FakeReader Reader, FixtureClock Clock) Create()
    {
        var reader = new FakeReader();
        var clock = new FixtureClock();
        return (new(reader, clock, Guid.NewGuid(), TimeSpan.FromSeconds(5)), reader, clock);
    }

    private sealed class FakeReader : IWindowsSystemReader
    {
        public CpuSnapshot Cpu { get; set; } = new(new CpuCounters(100, 1000, 500), 1);
        public string? CpuFailure { get; set; }
        public int Calls { get; private set; }
        public Action<string>? BeforeRead { get; set; }
        public Func<WindowsReadResult<PhysicalMemorySnapshot>> MemoryRead { get; set; } =
            () => new WindowsReadResult<PhysicalMemorySnapshot>(value: new(100, 25));
        public Func<WindowsReadResult<BatterySnapshot>> BatteryRead { get; set; } =
            () => new WindowsReadResult<BatterySnapshot>(value: new(0, 50));

        public WindowsReadResult<CpuSnapshot> ReadCpu()
        {
            Calls++;
            BeforeRead?.Invoke("cpu");
            return CpuFailure is null ? new WindowsReadResult<CpuSnapshot>(Cpu)
                : new WindowsReadResult<CpuSnapshot>(CpuFailure);
        }

        public WindowsReadResult<PhysicalMemorySnapshot> ReadPhysicalMemory()
        {
            Calls++;
            BeforeRead?.Invoke("memory");
            return MemoryRead();
        }

        public WindowsReadResult<BatterySnapshot> ReadBattery()
        {
            Calls++;
            BeforeRead?.Invoke("battery");
            return BatteryRead();
        }
    }

    private sealed class FixtureClock : TimeProvider
    {
        public long Ticks { get; set; } = 1000;
        public DateTimeOffset Utc { get; set; } = new(2026, 10, 21, 0, 0, 0, TimeSpan.Zero);
        public long Frequency { get; set; } = 1000;
        public override long TimestampFrequency => Frequency;
        public override long GetTimestamp() => Ticks;
        public override DateTimeOffset GetUtcNow() => Utc;

        public void Advance(TimeSpan duration)
        {
            Ticks += (long)duration.TotalMilliseconds;
            Utc += duration;
        }
    }
}

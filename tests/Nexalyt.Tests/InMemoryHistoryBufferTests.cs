using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class InMemoryHistoryBufferTests
{
    private static readonly Guid Session = new("a18f6c4d-5547-4475-9e49-a1c54601acef");
    private static readonly DateTimeOffset Utc = new(2026, 10, 21, 0, 0, 0, TimeSpan.Zero);

    [TestMethod]
    [DataRow(MeasurementQuality.Measured, 0.0, null)]
    [DataRow(MeasurementQuality.Synthetic, 100.0, "Fixture")]
    [DataRow(MeasurementQuality.Unavailable, null, "Missing")]
    [DataRow(MeasurementQuality.Invalid, null, "CounterReset")]
    [DataRow(MeasurementQuality.Stale, null, "SourceStale")]
    public void ExactSourceQualityValueReasonAndProvenanceSurvive(MeasurementQuality quality, double? value, string? reason)
    {
        var observation = Observation(quality: quality, value: value, reason: reason, interval: 100);
        var buffer = new InMemoryHistoryBuffer();
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(observation)));
        var snapshot = Snapshot(buffer);
        Assert.AreEqual(observation, snapshot.Frames[0].Observations[0]);
        Assert.AreEqual(value, snapshot.Frames[0].Observations[0].Measurement.Value);
        Assert.AreEqual(quality, snapshot.Frames[0].Observations[0].Measurement.Quality);
        Assert.AreEqual(reason, snapshot.Frames[0].Observations[0].Measurement.Reason);
        Assert.AreEqual(100L, snapshot.Frames[0].Observations[0].IntervalTicks);
        Assert.AreEqual(0L, snapshot.SourceDiscardedReadCount);
        Assert.IsFalse(snapshot.HistoryTruncated);
    }

    [TestMethod]
    public void OwnsSortedImmutableCopyWithoutRetainingCallerLists()
    {
        var a = Observation(metric: "a");
        var z = Observation(metric: "z");
        var input = new List<MetricObservation> { z, a };
        var catalog = input.Select(item => item.Capability).ToList();
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(input, catalog, out var frame));
        input.Clear();
        catalog.Clear();
        Assert.IsNotNull(frame);
        Assert.AreEqual(a, frame.Observations[0]);
        Assert.AreEqual(z, frame.Observations[1]);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<MetricObservation>)frame.Observations).Clear());
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate([a, z], [z.Capability, a.Capability], out var reordered));
        var buffer = new InMemoryHistoryBuffer();
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(frame));
        Assert.AreEqual(HistoryResult.Duplicate, buffer.TryAppend(reordered!));
    }

    [TestMethod]
    [DataRow("empty")]
    [DataRow("65")]
    [DataRow("missing")]
    [DataRow("duplicate-reading")]
    [DataRow("duplicate-catalog")]
    [DataRow("null-reading")]
    [DataRow("null-capability")]
    [DataRow("catalog-unit")]
    [DataRow("catalog-api")]
    [DataRow("catalog-scope")]
    [DataRow("range-low")]
    [DataRow("range-high")]
    [DataRow("metric-length")]
    [DataRow("unit-length")]
    [DataRow("api-length")]
    [DataRow("scope-length")]
    [DataRow("provider-length")]
    [DataRow("version-length")]
    [DataRow("reason-length")]
    public void InvalidWholeFramesAreRejectedBeforeAdmission(string fault)
    {
        var a = Observation();
        MetricObservation[] observations = [a];
        MetricCapability[] catalog = [a.Capability];
        switch (fault)
        {
            case "empty": observations = []; catalog = []; break;
            case "65":
                observations = Enumerable.Range(0, 65).Select(index => Observation(metric: $"m{index:D2}")).ToArray();
                catalog = observations.Select(item => item.Capability).ToArray();
                break;
            case "missing": catalog = [a.Capability, Observation(metric: "other").Capability]; break;
            case "duplicate-reading": observations = [a, a]; catalog = [a.Capability, Observation(metric: "other").Capability]; break;
            case "duplicate-catalog": observations = [a, Observation(metric: "other")]; catalog = [a.Capability, a.Capability]; break;
            case "null-reading": observations = [null!]; break;
            case "null-capability": catalog = [null!]; break;
            case "catalog-unit": catalog = [new(a.Capability.MetricId, "bytes", "FixtureApi", "fixture")]; break;
            case "catalog-api": catalog = [new(a.Capability.MetricId, "%", "OtherApi", "fixture")]; break;
            case "catalog-scope": catalog = [new(a.Capability.MetricId, "%", "FixtureApi", "other")]; break;
            default:
                observations = [Observation(
                    metric: fault == "metric-length" ? new string('m', 129) : "cpu.utilization",
                    unit: fault == "unit-length" ? new string('u', 33) : "%",
                    api: fault == "api-length" ? new string('a', 129) : "FixtureApi",
                    scope: fault == "scope-length" ? new string('s', 129) : "fixture",
                    provider: fault == "provider-length" ? new string('p', 129) : "fixture/v1",
                    version: fault == "version-length" ? new string('v', 129) : "1.0",
                    value: fault == "range-low" ? -0.01 : fault == "range-high" ? 100.01 : 0,
                    reason: fault == "reason-length" ? new string('r', 513) : null)];
                catalog = [observations[0].Capability];
                break;
        }

        Assert.AreEqual(HistoryResult.InvalidFrame, HistoryFrame.TryCreate(observations, catalog, out var frame));
        Assert.IsNull(frame);
    }

    [TestMethod]
    [DataRow("session")]
    [DataRow("provider")]
    [DataRow("alias")]
    [DataRow("version")]
    [DataRow("sequence")]
    [DataRow("frequency")]
    [DataRow("discarded")]
    public void MixedFrameIdentityCannotPartiallyEnterHistory(string fault)
    {
        var a = Observation(metric: "a");
        var b = Observation(metric: "b", session: fault == "session" ? Guid.NewGuid() : Session,
            provider: fault == "provider" ? "other" : "fixture/v1", alias: fault == "alias" ? "device-2" : "device-1",
            version: fault == "version" ? "2.0" : "1.0", sequence: fault == "sequence" ? 2 : 0,
            frequency: fault == "frequency" ? 2000 : 1000, discarded: fault == "discarded" ? 1 : 0);
        Assert.AreEqual(HistoryResult.InvalidFrame, HistoryFrame.TryCreate([a, b], [a.Capability, b.Capability], out var frame));
        Assert.IsNull(frame);
    }

    [TestMethod]
    public void AccountingMatchesIndependentJsonProjectionIncludingUtf8EscapingAndNulls()
    {
        MetricObservation[] input = [Observation(metric: "z", value: null, quality: MeasurementQuality.Invalid,
            reason: "Độ nóng \"quoted\" \\ path \n 🧪", interval: 10), Observation(metric: "a", value: 0)];
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(input, input.Select(item => item.Capability).ToArray(), out var frame));
        Assert.IsNotNull(frame);
        Assert.AreEqual(IndependentByteCount(input), frame.PayloadBytes);
        Assert.IsTrue(frame.PayloadBytes > 0);
    }

    [TestMethod]
    [DataRow(-1, HistoryResult.Accepted)]
    [DataRow(0, HistoryResult.Accepted)]
    [DataRow(1, HistoryResult.FrameTooLarge)]
    public void Exact64KiBUtf8BoundaryIsEnforcedWithoutCallerCharges(int offset, HistoryResult expected)
    {
        var input = SizedInput(HistoryFrame.MaximumPayloadBytes + offset);
        Assert.AreEqual(HistoryFrame.MaximumPayloadBytes + offset, IndependentByteCount(input));
        var result = HistoryFrame.TryCreate(input, input.Select(item => item.Capability).ToArray(), out var frame);
        Assert.AreEqual(expected, result);
        if (expected == HistoryResult.Accepted)
        {
            Assert.IsNotNull(frame);
            Assert.AreEqual(HistoryFrame.MaximumPayloadBytes + offset, frame.PayloadBytes);
            Assert.AreEqual(64, frame.Observations.Count);
        }
        else { Assert.IsNull(frame); }
    }

    [TestMethod]
    public void CountBoundWrapsAndEvictsOnlyWholeFramesWithExactMetadata()
    {
        var buffer = new InMemoryHistoryBuffer(capacity: 3);
        for (var sequence = 0; sequence < 1000; sequence++)
        {
            var frame = Frame(Observation(sequence: sequence, started: sequence * 2, completed: sequence * 2 + 1));
            Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(frame));
            var snapshot = Snapshot(buffer, sequence * 2 + 1);
            Assert.AreEqual(Math.Min(sequence + 1, 3), snapshot.Frames.Count);
            Assert.AreEqual(Math.Max(0, sequence - 2), snapshot.FirstRetainedSequence);
            Assert.AreEqual(Math.Max(0, sequence - 2), snapshot.EvictedCount);
            Assert.AreEqual(sequence + 1L, snapshot.AcceptedCount);
            Assert.AreEqual(snapshot.Frames.Sum(item => item.PayloadBytes), snapshot.PayloadBytes);
            Assert.AreEqual(sequence, snapshot.Frames[^1].Sequence);
        }
    }

    [TestMethod]
    public void ExactByteBudgetFitsThenEvictsOldestWithoutPartialMetricRetention()
    {
        var first = Frame(Observation(sequence: 0, started: 0, completed: 1));
        var second = Frame(Observation(sequence: 1, started: 2, completed: 3));
        var third = Frame(Observation(sequence: 2, started: 4, completed: 5));
        var budget = first.PayloadBytes + second.PayloadBytes;
        var buffer = new InMemoryHistoryBuffer(payloadByteLimit: budget);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(first));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(second));
        Assert.AreEqual(budget, Snapshot(buffer, 3).PayloadBytes);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(third));
        var snapshot = Snapshot(buffer, 5);
        Assert.AreEqual(2, snapshot.Frames.Count);
        Assert.AreEqual(1L, snapshot.FirstRetainedSequence);
        Assert.AreEqual(1L, snapshot.EvictedCount);
        Assert.AreEqual(0L, snapshot.ExpiredCount);
        Assert.IsTrue(snapshot.HistoryTruncated);
        Assert.AreSame(second, snapshot.Frames[0]);
        Assert.AreSame(third, snapshot.Frames[1]);
    }

    [TestMethod]
    public void Default8MiBBudgetIsReachedAndNeverExceeded()
    {
        var template = SizedInput(HistoryFrame.MaximumPayloadBytes);
        var buffer = new InMemoryHistoryBuffer();
        for (var index = 0; index < 129; index++)
        {
            // Keep digit widths fixed so every frame has the same independently checked charge.
            var input = template.Select(item => Copy(item, sequence: 1000 + index,
                started: 10000 + index * 2, completed: 10001 + index * 2)).ToArray();
            // Template has these same digit widths.
            var frame = MakeFrame(input);
            Assert.AreEqual(HistoryFrame.MaximumPayloadBytes, frame.PayloadBytes);
            Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(frame));
        }

        var snapshot = Snapshot(buffer, 10257);
        Assert.AreEqual(128, snapshot.Frames.Count);
        Assert.AreEqual(InMemoryHistoryBuffer.MaximumPayloadBytes, snapshot.PayloadBytes);
        Assert.AreEqual(1L, snapshot.EvictedCount);
    }

    [TestMethod]
    public void OversizedForConfiguredRingRejectsNewestWithoutEvictingExistingHistory()
    {
        var small = Frame(Observation());
        var large = Frame(Observation(sequence: 1, started: 30, completed: 40, reason: new string('r', 512)));
        var buffer = new InMemoryHistoryBuffer(payloadByteLimit: small.PayloadBytes);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(small));
        Assert.AreEqual(HistoryResult.FrameTooLarge, buffer.TryAppend(large));
        var snapshot = Snapshot(buffer);
        Assert.AreSame(small, snapshot.Frames.Single());
        Assert.AreEqual(1L, snapshot.RejectedCount);
        Assert.AreEqual(0L, snapshot.EvictedCount);
    }

    [TestMethod]
    public void MonotonicAgeExpiresAtExactBoundaryWithoutNewSamplesOrWallClockDependence()
    {
        var buffer = new InMemoryHistoryBuffer(maximumAge: TimeSpan.FromSeconds(1));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation(completed: 20))));
        Assert.AreEqual(1, Snapshot(buffer, 1019).Frames.Count);
        var expired = Snapshot(buffer, 1020);
        Assert.AreEqual(0, expired.Frames.Count);
        Assert.IsNull(expired.FirstRetainedSequence);
        Assert.AreEqual(1L, expired.EvictedCount);
        Assert.AreEqual(1L, expired.ExpiredCount);
        Assert.AreEqual(0, expired.PayloadBytes);
        Assert.AreEqual(HistoryResult.Replay, buffer.TryAppend(Frame(Observation())));
        Assert.AreEqual(HistoryResult.ClockRegression, buffer.TryAppend(Frame(Observation(sequence: 1, started: 30, completed: 40))));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation(sequence: 2, started: 1020, completed: 1021))));
    }

    [TestMethod]
    public void VariableCadenceAndUtcReversalDoNotTurnFrameCountIntoDuration()
    {
        var buffer = new InMemoryHistoryBuffer(maximumAge: TimeSpan.FromSeconds(1));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation(sequence: 0, started: 0, completed: 10))));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation(sequence: 3, started: 20, completed: 30, utc: Utc.AddDays(-1)))));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation(sequence: 8, started: 1000, completed: 1010, utc: Utc.AddDays(1)))));
        var snapshot = Snapshot(buffer, 1010);
        CollectionAssert.AreEqual(new long[] { 3, 8 }, snapshot.Frames.Select(frame => frame.Sequence).ToArray());
        Assert.AreEqual(1L, snapshot.ExpiredCount);
        Assert.AreEqual(0L, snapshot.SourceDiscardedReadCount); // Sequence gaps are not guessed event loss.
    }

    [TestMethod]
    public void LongMaxMonotonicTicksAndFrequencyDoNotOverflowAgeArithmetic()
    {
        var buffer = new InMemoryHistoryBuffer();
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation(started: 0, completed: 1, frequency: long.MaxValue))));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryGetSnapshot(Session, long.MaxValue, long.MaxValue, out var snapshot));
        Assert.IsNotNull(snapshot);
        Assert.AreEqual(1, snapshot.Frames.Count); // Less than one second, not five minutes.
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryReset());
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation(started: 0, completed: 1, frequency: 1))));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryGetSnapshot(Session, long.MaxValue, 1, out snapshot));
        Assert.AreEqual(0, snapshot!.Frames.Count);
    }

    [TestMethod]
    [DataRow("session")]
    [DataRow("provider")]
    [DataRow("alias")]
    [DataRow("version")]
    [DataRow("frequency")]
    [DataRow("scope")]
    [DataRow("api")]
    [DataRow("catalog")]
    public void SourceChangesRequireExplicitReset(string changed)
    {
        var buffer = new InMemoryHistoryBuffer();
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation())));
        var next = Frame(Observation(sequence: 1, started: 30, completed: 40,
            session: changed == "session" ? Guid.NewGuid() : Session,
            provider: changed == "provider" ? "other" : "fixture/v1",
            alias: changed == "alias" ? "device-2" : "device-1",
            version: changed == "version" ? "2" : "1.0", frequency: changed == "frequency" ? 2000 : 1000,
            scope: changed == "scope" ? "other" : "fixture", api: changed == "api" ? "OtherApi" : "FixtureApi",
            metric: changed == "catalog" ? "other" : "cpu.utilization"));
        Assert.AreEqual(HistoryResult.SourceMismatch, buffer.TryAppend(next));
        Assert.AreEqual(1, Snapshot(buffer).Frames.Count);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryReset());
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(next));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryGetSnapshot(next.Observations[0].SessionId, 40,
            next.Observations[0].TimestampFrequency, out var snapshot));
        Assert.AreEqual(1L, snapshot!.Generation);
        Assert.AreEqual(1L, snapshot.AcceptedCount);
        Assert.AreEqual(0L, snapshot.RejectedCount);
    }

    [TestMethod]
    public void DuplicateConflictReplayClockAndSourceLossCountersAreDistinct()
    {
        var buffer = new InMemoryHistoryBuffer();
        var first = Frame(Observation(sequence: 3, discarded: 2));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(first));
        Assert.AreEqual(HistoryResult.Duplicate, buffer.TryAppend(Frame(Observation(sequence: 3, discarded: 2))));
        Assert.AreEqual(HistoryResult.Conflict, buffer.TryAppend(Frame(Observation(sequence: 3, discarded: 2, value: 10))));
        Assert.AreEqual(HistoryResult.Replay, buffer.TryAppend(Frame(Observation(sequence: 2))));
        Assert.AreEqual(HistoryResult.ClockRegression, buffer.TryAppend(Frame(Observation(sequence: 4, started: 19, completed: 25, discarded: 2))));
        Assert.AreEqual(HistoryResult.ClockRegression, buffer.TryAppend(Frame(Observation(sequence: 4, started: 30, completed: 40, discarded: 1))));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation(sequence: 5, started: 30, completed: 40,
            discarded: 8, value: null, quality: MeasurementQuality.Invalid, reason: "CounterReset"))));
        var snapshot = Snapshot(buffer, 40);
        Assert.AreEqual(2L, snapshot.AcceptedCount);
        Assert.AreEqual(4L, snapshot.RejectedCount);
        Assert.AreEqual(1L, snapshot.DuplicateCount);
        Assert.AreEqual(8L, snapshot.SourceDiscardedReadCount);
        Assert.AreEqual(0L, snapshot.EvictedCount);
        Assert.IsNull(snapshot.Frames[1].Observations[0].Measurement.Value);
    }

    [TestMethod]
    public void DuplicateCheckDoesNotConflatePositiveAndNegativeZeroPayloads()
    {
        var buffer = new InMemoryHistoryBuffer();
        var positive = Frame(Observation(value: 0));
        var negative = Frame(Observation(value: BitConverter.Int64BitsToDouble(long.MinValue)));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(positive));
        Assert.AreEqual(HistoryResult.Conflict, buffer.TryAppend(negative));
        Assert.AreEqual(HistoryResult.Duplicate, buffer.TryAppend(Frame(Observation(value: 0))));
        Assert.AreSame(positive, Snapshot(buffer).Frames.Single());
    }

    [TestMethod]
    public void EscapedUnicodeCannotBypassFrameByteLimitEvenWithinAllCharacterBounds()
    {
        var input = Enumerable.Range(0, 64).Select(index => Observation(metric: $"m{index:D2}",
            reason: new string('Đ', 512))).ToArray();
        Assert.IsTrue(IndependentByteCount(input) > HistoryFrame.MaximumPayloadBytes);
        Assert.AreEqual(HistoryResult.FrameTooLarge,
            HistoryFrame.TryCreate(input, input.Select(item => item.Capability).ToArray(), out var frame));
        Assert.IsNull(frame);
    }

    [TestMethod]
    public void SnapshotClockMustMatchSegmentAndCannotMoveBackwards()
    {
        var buffer = new InMemoryHistoryBuffer();
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation())));
        Assert.AreEqual(HistoryResult.SourceMismatch, buffer.TryGetSnapshot(Guid.NewGuid(), 20, 1000, out var failed));
        Assert.IsNull(failed);
        Assert.AreEqual(HistoryResult.SourceMismatch, buffer.TryGetSnapshot(Session, 20, 2000, out failed));
        Assert.IsNull(failed);
        Assert.AreEqual(HistoryResult.ClockRegression, buffer.TryGetSnapshot(Session, 19, 1000, out failed));
        Assert.IsNull(failed);
        Assert.AreEqual(1, Snapshot(buffer).Frames.Count);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryReset());
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryGetSnapshot(Guid.Empty, 0, 1000, out var empty));
        Assert.AreEqual(0, empty!.Frames.Count);
        Assert.AreEqual(HistoryResult.SourceMismatch, buffer.TryGetSnapshot(Session, 0, 1000, out failed));
    }

    [TestMethod]
    public void SnapshotsStayImmutableAcrossEvictionAndResetButAreOwnedByConsumer()
    {
        var buffer = new InMemoryHistoryBuffer(capacity: 1);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation())));
        var old = Snapshot(buffer);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation(sequence: 1, started: 30, completed: 40))));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryReset());
        Assert.AreEqual(0L, old.Frames.Single().Sequence);
        Assert.AreEqual(0L, old.Generation);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<HistoryFrame>)old.Frames).Clear());
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryGetSnapshot(Guid.Empty, 0, 1000, out var empty));
        Assert.AreEqual(1L, empty!.Generation);
        Assert.AreEqual(0, empty.Frames.Count);
        Assert.AreEqual(0, empty.PayloadBytes);
    }

    [TestMethod]
    public void PrecancellationDoesNotMutateAnyState()
    {
        var buffer = new InMemoryHistoryBuffer(capacity: 1);
        var first = Frame(Observation());
        var next = Frame(Observation(sequence: 1, started: 30, completed: 40));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(first));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => buffer.TryAppend(next, cancellation.Token));
        Assert.ThrowsExactly<OperationCanceledException>(() => buffer.TryGetSnapshot(Session, 400000, 1000, out _, cancellation.Token));
        Assert.ThrowsExactly<OperationCanceledException>(() => buffer.TryReset(cancellation.Token));
        var snapshot = Snapshot(buffer);
        Assert.AreSame(first, snapshot.Frames.Single());
        Assert.AreEqual(0L, snapshot.Generation);
        Assert.AreEqual(0L, snapshot.EvictedCount);
        Assert.AreEqual(0L, snapshot.RejectedCount);
    }

    [TestMethod]
    public async Task ContentionReturnsBusyBeforeAnotherThreadReleasesGate()
    {
        var buffer = new InMemoryHistoryBuffer();
        var frame = Frame(Observation());
        var gate = Field("_gate").GetValue(buffer)!;
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = Task.Run(() =>
        {
            lock (gate)
            {
                entered.Set();
                Assert.IsTrue(release.Wait(TimeSpan.FromSeconds(30)));
            }
        });
        try
        {
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(10)));
            await Task.Run(() =>
            {
                Assert.AreEqual(HistoryResult.Busy, buffer.TryAppend(frame));
                Assert.AreEqual(HistoryResult.Busy, buffer.TryGetSnapshot(Guid.Empty, 0, 1000, out var snapshot));
                Assert.IsNull(snapshot);
                Assert.AreEqual(HistoryResult.Busy, buffer.TryReset());
            }).WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { release.Set(); await holder.WaitAsync(TimeSpan.FromSeconds(10)); }
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(frame));
        Assert.AreEqual(0L, Snapshot(buffer).RejectedCount); // Busy was never admitted, no hidden retry/queue.
    }

    [TestMethod]
    public async Task ConcurrentProducersReadersAndResettersPreserveCoherentBoundedSnapshots()
    {
        var buffer = new InMemoryHistoryBuffer(capacity: 7, payloadByteLimit: 4096);
        long attempts = 0;
        long reported = 0;
        var tasks = Enumerable.Range(0, 6).Select(worker => Task.Run(() =>
        {
            for (var index = 0; index < 500; index++)
            {
                Interlocked.Increment(ref attempts);
                HistoryResult result;
                if (worker < 3)
                {
                    result = buffer.TryAppend(Frame(Observation(sequence: index, started: index * 2, completed: index * 2 + 1)));
                }
                else if (worker == 3) { result = buffer.TryReset(); }
                else
                {
                    result = buffer.TryGetSnapshot(Session, index * 2 + 1, 1000, out var snapshot);
                    if (result == HistoryResult.Accepted)
                    {
                        Assert.IsNotNull(snapshot);
                        Assert.IsTrue(snapshot.Frames.Count <= 7);
                        Assert.IsTrue(snapshot.PayloadBytes <= 4096);
                        Assert.AreEqual(snapshot.Frames.Sum(frame => frame.PayloadBytes), snapshot.PayloadBytes);
                        for (var item = 1; item < snapshot.Frames.Count; item++)
                        {
                            Assert.IsTrue(snapshot.Frames[item].Sequence > snapshot.Frames[item - 1].Sequence);
                        }

                        Assert.IsTrue(snapshot.Frames.All(frame => frame.Observations[0].SessionId == Session));
                    }
                }

                Assert.IsTrue(worker < 3
                    ? result is HistoryResult.Accepted or HistoryResult.Busy or HistoryResult.Duplicate or HistoryResult.Replay or HistoryResult.ClockRegression
                    : worker == 3
                        ? result is HistoryResult.Accepted or HistoryResult.Busy
                        : result is HistoryResult.Accepted or HistoryResult.Busy or HistoryResult.SourceMismatch or HistoryResult.ClockRegression);
                Interlocked.Increment(ref reported);
            }
        })).ToArray();
        await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.AreEqual(3000L, attempts);
        Assert.AreEqual(attempts, reported); // Every call has a result; no abandoned worker/retry queue.
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryReset());
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryGetSnapshot(Guid.Empty, 0, 1000, out var empty));
        Assert.AreEqual(0, empty!.Frames.Count);
    }

    [TestMethod]
    [DataRow("eviction")]
    [DataRow("expiry")]
    [DataRow("reset")]
    public void RemovedFramesAndMeasurementsBecomeCollectible(string removal)
    {
        var buffer = new InMemoryHistoryBuffer(capacity: 1);
        var references = AddCollectible(buffer);
        if (removal == "eviction")
        {
            Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation(sequence: 1, started: 30, completed: 40))));
        }
        else if (removal == "expiry") { ExpireWithoutRetainingSnapshot(buffer); }
        else { Assert.AreEqual(HistoryResult.Accepted, buffer.TryReset()); }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(references.Frame.IsAlive);
        Assert.IsFalse(references.Measurement.IsAlive);
        GC.KeepAlive(buffer);
    }

    [TestMethod]
    [DataRow("_accepted")]
    [DataRow("_evicted")]
    [DataRow("_expired")]
    [DataRow("_rejected")]
    [DataRow("_duplicates")]
    [DataRow("_generation")]
    public void CounterOverflowFaultInjectionFailsClosedWithoutWrappingOrPartialEffects(string counter)
    {
        var buffer = new InMemoryHistoryBuffer(capacity: 1);
        var first = Frame(Observation());
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(first));
        Field(counter).SetValue(buffer, long.MaxValue);
        var result = counter switch
        {
            "_generation" => buffer.TryReset(),
            "_duplicates" => buffer.TryAppend(first),
            "_rejected" => buffer.TryAppend(Frame(Observation(sequence: 0, value: 10))),
            "_expired" => buffer.TryGetSnapshot(Session, 400000, 1000, out _),
            _ => buffer.TryAppend(Frame(Observation(sequence: 1, started: 30, completed: 40))),
        };
        Assert.AreEqual(HistoryResult.CounterOverflow, result);
        Assert.AreEqual(long.MaxValue, Field(counter).GetValue(buffer));
        Assert.AreSame(first, Snapshot(buffer).Frames.Single());
    }

    [TestMethod]
    public void MaximumMetadataBoundsAndRealZerosRemainValid()
    {
        var item = Observation(metric: new string('m', 128), unit: new string('u', 32),
            api: new string('a', 128), scope: new string('s', 128), provider: new string('p', 128),
            version: new string('v', 128), alias: new string('d', 64), reason: new string('r', 512));
        var frame = Frame(item);
        Assert.AreEqual(item, frame.Observations.Single());
        Assert.AreEqual(IndependentByteCount([item]), frame.PayloadBytes);
    }

    [TestMethod]
    public void DefaultCountLimitAndFiveMinuteAgeBoundaryAreBothEffective()
    {
        var buffer = new InMemoryHistoryBuffer();
        for (var index = 0; index < 301; index++)
        {
            Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(Frame(Observation(sequence: index,
                started: index * 2, completed: index * 2 + 1))));
        }

        var full = Snapshot(buffer, 601);
        Assert.AreEqual(300, full.Frames.Count);
        Assert.AreEqual(1L, full.FirstRetainedSequence);
        Assert.AreEqual(1L, full.EvictedCount);
        Assert.AreEqual(300, Snapshot(buffer, 300002).Frames.Count);
        var expired = Snapshot(buffer, 300003);
        Assert.AreEqual(299, expired.Frames.Count);
        Assert.AreEqual(2L, expired.FirstRetainedSequence);
        Assert.AreEqual(2L, expired.EvictedCount);
        Assert.AreEqual(1L, expired.ExpiredCount);
    }

    [TestMethod]
    public void CompleteMultiMetricFramesUseWholeCaptureWindowAndRetainGaps()
    {
        var buffer = new InMemoryHistoryBuffer(capacity: 1);
        var a = Observation(metric: "a", started: 10, completed: 20, value: 0);
        var b = Observation(metric: "b", started: 20, completed: 30, value: null,
            quality: MeasurementQuality.Unavailable, reason: "Missing");
        var first = MakeFrame([b, a]);
        Assert.AreEqual(10L, first.CaptureStarted);
        Assert.AreEqual(30L, first.CaptureCompleted);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(first));
        var overlap = MakeFrame([Copy(a, 1, 25, 35), Copy(b, 1, 35, 45)]);
        Assert.AreEqual(HistoryResult.ClockRegression, buffer.TryAppend(overlap));
        var next = MakeFrame([Copy(a, 2, 30, 40), Copy(b, 2, 40, 50)]);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(next));
        var snapshot = Snapshot(buffer, 50);
        Assert.AreEqual(1L, snapshot.EvictedCount);
        Assert.AreSame(next, snapshot.Frames.Single());
        Assert.AreEqual(2, snapshot.Frames.Single().Observations.Count);
        Assert.IsNull(snapshot.Frames.Single().Observations[1].Measurement.Value);
    }

    [TestMethod]
    public void ConstructorAndArgumentBoundsCannotExpandHardLimits()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InMemoryHistoryBuffer(capacity: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InMemoryHistoryBuffer(capacity: 301));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InMemoryHistoryBuffer(payloadByteLimit: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InMemoryHistoryBuffer(payloadByteLimit: InMemoryHistoryBuffer.MaximumPayloadBytes + 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InMemoryHistoryBuffer(maximumAge: TimeSpan.Zero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new InMemoryHistoryBuffer(maximumAge: TimeSpan.FromMinutes(5).Add(TimeSpan.FromTicks(1))));
        Assert.ThrowsExactly<ArgumentNullException>(() => HistoryFrame.TryCreate(null!, [], out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => HistoryFrame.TryCreate([], null!, out _));
        var buffer = new InMemoryHistoryBuffer();
        Assert.ThrowsExactly<ArgumentNullException>(() => buffer.TryAppend(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.TryGetSnapshot(Guid.Empty, -1, 1000, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.TryGetSnapshot(Guid.Empty, 0, 0, out _));
    }

    private static MetricObservation Observation(long sequence = 0, long started = 10, long completed = 20,
        string metric = "cpu.utilization", string unit = "%", string api = "FixtureApi", string scope = "fixture",
        Guid? session = null, string provider = "fixture/v1", string version = "1.0", string alias = "device-1",
        long frequency = 1000, long discarded = 0, double? value = 0,
        MeasurementQuality quality = MeasurementQuality.Synthetic, string? reason = null, long? interval = null,
        DateTimeOffset? utc = null) => new(session ?? Session, alias, version, new(metric, unit, api, scope),
            sequence, started, completed, frequency, interval, discarded,
            new(metric, value, unit, utc ?? Utc, provider, quality, reason));

    private static HistoryFrame Frame(MetricObservation item) => MakeFrame([item]);

    private static HistoryFrame MakeFrame(MetricObservation[] input)
    {
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(input, input.Select(item => item.Capability).ToArray(), out var frame));
        Assert.IsNotNull(frame);
        return frame;
    }

    private static HistorySnapshot Snapshot(InMemoryHistoryBuffer buffer, long timestamp = 20)
    {
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryGetSnapshot(Session, timestamp, 1000, out var snapshot));
        Assert.IsNotNull(snapshot);
        return snapshot;
    }

    private static MetricObservation Copy(MetricObservation item, long sequence, long started, long completed, string? reason = null) =>
        new(item.SessionId, item.DeviceAlias, item.ProviderVersion, item.Capability, sequence, started, completed,
            item.TimestampFrequency, item.IntervalTicks, item.DiscardedReadCount,
            new(item.Measurement.MetricId, item.Measurement.Value, item.Measurement.Unit, item.Measurement.TimestampUtc,
                item.Measurement.Source, item.Measurement.Quality, reason ?? item.Measurement.Reason));

    private static int IndependentByteCount(IEnumerable<MetricObservation> input) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        accountingSchema = 1,
        observations = input.OrderBy(item => item.Capability.MetricId, StringComparer.Ordinal).Select(item => new
        {
            schema = item.SchemaVersion,
            session = item.SessionId,
            alias = item.DeviceAlias,
            provider = item.ProviderId,
            version = item.ProviderVersion,
            metric = item.Capability.MetricId,
            unit = item.Capability.Unit,
            api = item.Capability.Api,
            scope = item.Capability.Scope,
            sequence = item.Sequence,
            started = item.CaptureStarted,
            completed = item.CaptureCompleted,
            frequency = item.TimestampFrequency,
            interval = item.IntervalTicks,
            discarded = item.DiscardedReadCount,
            utc = item.Measurement.TimestampUtc,
            value = item.Measurement.Value,
            quality = (int)item.Measurement.Quality,
            reason = item.Measurement.Reason,
        }),
    }).Length;

    private static MetricObservation[] SizedInput(int bytes)
    {
        var input = Enumerable.Range(0, 64).Select(index => Observation(metric: $"m{index:D2}",
            sequence: 1000, started: 10000, completed: 10001, api: new string('a', 96), scope: new string('s', 96),
            value: null, quality: MeasurementQuality.Unavailable, reason: "r")).ToArray();
        var remaining = bytes - IndependentByteCount(input);
        Assert.IsTrue(remaining >= 0);
        for (var index = 0; index < input.Length && remaining > 0; index++)
        {
            var add = Math.Min(remaining, 511);
            input[index] = Copy(input[index], 1000, 10000, 10001, new string('r', 1 + add));
            remaining -= add;
        }

        Assert.AreEqual(0, remaining);
        return input;
    }

    private static FieldInfo Field(string name) => typeof(InMemoryHistoryBuffer).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Frame, WeakReference Measurement) AddCollectible(InMemoryHistoryBuffer buffer)
    {
        var observation = Observation(reason: new string('r', 512));
        var frame = Frame(observation);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(frame));
        return (new WeakReference(frame), new WeakReference(observation.Measurement));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ExpireWithoutRetainingSnapshot(InMemoryHistoryBuffer buffer) =>
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryGetSnapshot(Session, 400000, 1000, out _));
}

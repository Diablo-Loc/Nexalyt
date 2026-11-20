using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class RecordingWriterTests
{
    private const string Root = @"C:\Lab\Recordings";
    private static readonly Guid Id = new("7558ef97-8841-478b-aeeb-ac5418dc1474");
    private static readonly Guid Consent = new("072588f6-8abb-4d47-bf0b-8685988cc4ea");
    private static HistoryFrame Frame(long sequence, double value = 0) => RecordingArchiveTests.Frame(sequence, value);
    private static RecordingWriter Writer(RecordingFileBoundaryTests.FakeApi api, RecordingArchiveTests.MemoryIo io) =>
        new(api, io, Root, CollectorProfile.CpuRamName, Frame(0), Id, Consent);
    private static RecordingAdmission Offer(RecordingWriter writer, HistoryFrame frame)
    {
        var result = RecordingAdmission.Busy;
        Assert.IsTrue(SpinWait.SpinUntil(() => (result = writer.TryAppend(frame)) != RecordingAdmission.Busy, TimeSpan.FromSeconds(5)));
        return result;
    }

    [TestMethod]
    [DataRow(1023, true)]
    [DataRow(1024, false)]
    public async Task EntryCapacityReservesTheNewPartialBeforeWriterReadiness(int count, bool canCreate)
    {
        var api = new RecordingFileBoundaryTests.FakeApi { CacheDirectories = true }; var io = new RecordingArchiveTests.MemoryIo(api);
        for (var index = 0; index < count; index++)
        { var node = api.SeedFinal(Guid.NewGuid()); io.ExtraNames.Add(node.Name); }
        await using var writer = Writer(api, io);
        Assert.AreEqual(canCreate, await writer.Ready.WaitAsync(TimeSpan.FromSeconds(5)));
        if (canCreate) { Assert.AreEqual(RecordingAdmission.Accepted, Offer(writer, Frame(1))); }
        var result = await writer.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(canCreate ? RecordingWriterState.SavedVerified : RecordingWriterState.Failed, result.State);
        if (!canCreate) { Assert.AreEqual("RecordingQuotaExceeded", result.Reason); }
        Assert.HasCount(canCreate ? 1 : 0, api.CreatedObjects);
        Assert.AreEqual(0, api.DeleteCalls); Assert.AreEqual(0, api.OpenHandleCount); Assert.IsFalse(io.AdmissionHeld);
    }

    [TestMethod]
    public async Task FlushAcknowledgementPrecedesVerifiedPublicationAndReadablePlayback()
    {
        var api = new RecordingFileBoundaryTests.FakeApi();
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var io = new RecordingArchiveTests.MemoryIo(api) { FlushEntered = entered, FlushRelease = release };
        await using var writer = Writer(api, io);
        try
        {
            Assert.IsTrue(await writer.Ready.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.AreEqual(RecordingAdmission.Accepted, Offer(writer, Frame(1, 0)));
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(5)));
            Assert.IsNull(writer.LastAcknowledgedSequence); Assert.AreEqual(1, writer.OutstandingFrames);
            var stop = writer.StopAsync(); Assert.IsFalse(stop.IsCompleted); Assert.IsTrue(writer.PendingDrain);
            Assert.AreEqual(0, api.RenameCalls);
            release.Set(); var result = await stop.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(RecordingWriterState.SavedVerified, result.State);
            Assert.AreEqual(1L, result.LastAcknowledgedSequence); Assert.AreEqual(1, result.CommittedFrames);
            Assert.AreEqual(0L, result.Uncommitted); Assert.IsFalse(result.PartialMayExist);
            Assert.AreEqual(2, io.Flushes); Assert.AreEqual(0, writer.OutstandingFrames); Assert.AreEqual(0, writer.OutstandingBytes);
            Assert.AreEqual(0, api.OpenHandleCount); Assert.IsFalse(io.AdmissionHeld);
            await using var archive = new RecordingArchive(api, Root, io);
            var read = await archive.ReadAsync(Id, partial: false);
            Assert.AreEqual(RecordingReadState.VerifiedInMemory, read.State);
            Assert.HasCount(1, read.Content!.Frames); Assert.AreEqual(0d, read.Content.Frames[0].Observations[0].Measurement.Value);
            Assert.IsFalse(System.Text.Encoding.UTF8.GetString(io.Bytes(api.FindFinal(Id))).Contains("CANARY", StringComparison.Ordinal));
            await writer.DisposeAsync(); await writer.DisposeAsync();
        }
        finally { release.Set(); }
    }

    [TestMethod]
    public async Task BlockedSinkIncludesInflightInQueueBoundAndKeepsLossCountersOutsideQueue()
    {
        var api = new RecordingFileBoundaryTests.FakeApi();
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var io = new RecordingArchiveTests.MemoryIo(api) { FlushEntered = entered, FlushRelease = release };
        await using var writer = Writer(api, io);
        try
        {
            Assert.IsTrue(await writer.Ready.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.AreEqual(RecordingAdmission.Accepted, Offer(writer, Frame(1)));
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(5)));
            for (var index = 2; index <= RecordingWriter.MaximumOutstandingFrames; index++)
            { Assert.AreEqual(RecordingAdmission.Accepted, Offer(writer, Frame(index))); }
            Assert.AreEqual(32, writer.OutstandingFrames);
            Assert.IsTrue(writer.OutstandingBytes <= RecordingWriter.MaximumOutstandingBytes);
            Assert.AreEqual(RecordingAdmission.QueueFull, Offer(writer, Frame(33)));
            Assert.AreEqual(RecordingAdmission.Invalid, Offer(writer, null!));
            var stop = writer.StopAsync(); release.Set();
            Assert.AreEqual(RecordingWriterState.SavedVerified, (await stop.WaitAsync(TimeSpan.FromSeconds(5))).State);
            await using var archive = new RecordingArchive(api, Root, io);
            var read = await archive.ReadAsync(Id, partial: false);
            Assert.AreEqual(RecordingReadState.VerifiedInMemory, read.State); Assert.HasCount(32, read.Content!.Frames);
            Assert.AreEqual(new RecordingLossCounters(1, 1, 0), read.Content.Losses);
        }
        finally { release.Set(); }
    }

    [TestMethod]
    public async Task DuplicateConflictReplayAndSourceResetDoNotCreateStoredDuplicates()
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new RecordingArchiveTests.MemoryIo(api);
        await using var writer = Writer(api, io);
        Assert.IsTrue(await writer.Ready.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.AreEqual(RecordingAdmission.Accepted, Offer(writer, Frame(1)));
        Assert.AreEqual(RecordingAdmission.Duplicate, Offer(writer, Frame(1)));
        Assert.AreEqual(RecordingAdmission.Conflict, Offer(writer, Frame(1, 2)));
        Assert.AreEqual(RecordingAdmission.Replay, Offer(writer, Frame(0)));
        var source = Frame(2);
        var session = Guid.NewGuid();
        var otherSession = source.Observations.Select(o => new MetricObservation(session, o.DeviceAlias, o.ProviderVersion,
            o.Capability, o.Sequence, o.CaptureStarted, o.CaptureCompleted, o.TimestampFrequency, o.IntervalTicks,
            o.DiscardedReadCount, o.Measurement)).ToArray();
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(otherSession, WindowsObservationProvider.CpuMemoryCapabilities, out var changed));
        Assert.AreEqual(RecordingAdmission.Invalid, Offer(writer, changed!));
        Assert.AreEqual(RecordingAdmission.Accepted, Offer(writer, Frame(2)));
        Assert.AreEqual(RecordingWriterState.SavedVerified, (await writer.StopAsync().WaitAsync(TimeSpan.FromSeconds(5))).State);
        await using var archive = new RecordingArchive(api, Root, io);
        var read = await archive.ReadAsync(Id, partial: false);
        Assert.HasCount(2, read.Content!.Frames); Assert.AreEqual(new RecordingLossCounters(3, 0, 0), read.Content.Losses);
    }

    [TestMethod]
    [DataRow("write", false)]
    [DataRow("flush", false)]
    [DataRow("alias", false)]
    [DataRow("readback", true)]
    [DataRow("rename", true)]
    public async Task FaultsPreservePartialAndLastAcknowledgedRange(string fault, bool acknowledged)
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new RecordingArchiveTests.MemoryIo(api);
        await using var writer = Writer(api, io);
        Assert.IsTrue(await writer.Ready.WaitAsync(TimeSpan.FromSeconds(5)));
        io.Fault = fault;
        if (fault == "rename") { api.OnRename = () => throw new IOException("CANARY-private"); }
        Assert.AreEqual(RecordingAdmission.Accepted, Offer(writer, Frame(1)));
        var result = await writer.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(RecordingWriterState.Failed, result.State); Assert.IsTrue(result.PartialMayExist);
        Assert.AreEqual(acknowledged ? 1L : null, result.LastAcknowledgedSequence);
        Assert.AreEqual(acknowledged ? 0L : 1L, result.Uncommitted);
        Assert.IsFalse(result.ToString().Contains("CANARY", StringComparison.Ordinal));
        Assert.HasCount(1, api.CreatedObjects); Assert.IsTrue(api.CreatedObjects[0].Name.EndsWith(".partial", StringComparison.Ordinal));
        Assert.IsGreaterThan(0, io.Bytes(api.CreatedObjects[0]).Length);
        Assert.AreEqual(0, api.OpenHandleCount); Assert.IsFalse(io.AdmissionHeld);
    }

    [TestMethod]
    public async Task CancelDoesNotAbandonBlockedFlushOrClaimItsUnacknowledgedTail()
    {
        var api = new RecordingFileBoundaryTests.FakeApi();
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var io = new RecordingArchiveTests.MemoryIo(api) { FlushEntered = entered, FlushRelease = release };
        var writer = Writer(api, io);
        try
        {
            Assert.IsTrue(await writer.Ready.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.AreEqual(RecordingAdmission.Accepted, Offer(writer, Frame(1)));
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(5)));
            var dispose = writer.DisposeAsync().AsTask(); var second = writer.DisposeAsync().AsTask();
            Assert.IsFalse(dispose.IsCompleted); Assert.IsTrue(writer.PendingDrain); Assert.IsNull(writer.LastAcknowledgedSequence);
            release.Set(); await Task.WhenAll(dispose, second).WaitAsync(TimeSpan.FromSeconds(5));
            var result = await writer.Completion;
            Assert.AreEqual(RecordingWriterState.Cancelled, result.State); Assert.AreEqual(1L, result.Uncommitted);
            Assert.IsNull(result.LastAcknowledgedSequence); Assert.AreEqual(0, api.RenameCalls); Assert.AreEqual(0, api.OpenHandleCount);
            Assert.AreEqual(RecordingAdmission.Closed, Offer(writer, Frame(2)));
        }
        finally { release.Set(); await writer.DisposeAsync(); }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ExistingIdentityOrQuotaRejectsBeforeCreateAndPreservesExistingFile(bool quota)
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new RecordingArchiveTests.MemoryIo(api);
        var prior = api.SeedFinal(quota ? Guid.NewGuid() : Id);
        prior.Facts = prior.Facts with { Length = quota ? RecordingArchive.MaximumRootBytes : 17 };
        io.ExtraNames.Add(prior.Name);
        await using var writer = Writer(api, io);
        Assert.IsFalse(await writer.Ready.WaitAsync(TimeSpan.FromSeconds(5)));
        var result = await writer.Completion;
        Assert.AreEqual(RecordingWriterState.Failed, result.State);
        Assert.AreEqual(quota ? "RecordingQuotaExceeded" : "RecordingConflict", result.Reason);
        Assert.IsFalse(result.PartialMayExist); Assert.HasCount(0, api.CreatedObjects); Assert.AreEqual(0, api.OpenHandleCount);
        Assert.AreEqual(quota ? RecordingArchive.MaximumRootBytes : 17L, prior.Facts.Length);
    }

    [TestMethod]
    public async Task StopDuringStartingNeverPublishesLateReadinessOrAbandonsIo()
    {
        var api = new RecordingFileBoundaryTests.FakeApi();
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var io = new RecordingArchiveTests.MemoryIo(api) { Entered = entered, Release = release };
        await using var writer = Writer(api, io);
        try
        {
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(5)));
            var stop = writer.StopAsync(); Assert.IsFalse(stop.IsCompleted); Assert.IsTrue(writer.PendingDrain);
            Assert.AreEqual(RecordingAdmission.Closed, Offer(writer, Frame(1)));
            release.Set(); var result = await stop.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.IsFalse(await writer.Ready); Assert.AreEqual(RecordingWriterState.Cancelled, result.State);
            Assert.IsNull(result.LastAcknowledgedSequence); Assert.IsTrue(result.PartialMayExist);
            Assert.AreEqual(0, api.RenameCalls); Assert.AreEqual(0, api.OpenHandleCount);
        }
        finally { release.Set(); }
    }

    [TestMethod]
    public async Task FrameLimitFinalizesWithoutRestartAndDurationLimitStopsNewAdmission()
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new RecordingArchiveTests.MemoryIo(api);
        await using (var writer = Writer(api, io))
        {
            Assert.IsTrue(await writer.Ready.WaitAsync(TimeSpan.FromSeconds(5)));
            for (var index = 1; index <= InMemoryHistoryBuffer.MaximumFrames; index++)
            {
                Assert.AreEqual(RecordingAdmission.Accepted, Offer(writer, Frame(index)));
                var sequence = index;
                Assert.IsTrue(SpinWait.SpinUntil(() => writer.LastAcknowledgedSequence == sequence, TimeSpan.FromSeconds(5)));
            }
            var result = await writer.Completion.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(RecordingWriterState.SavedVerified, result.State); Assert.AreEqual(300, result.CommittedFrames);
            Assert.AreEqual(RecordingAdmission.Closed, Offer(writer, Frame(301)));
        }
        api = new(); io = new(api);
        await using var duration = Writer(api, io);
        Assert.IsTrue(await duration.Ready.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.AreEqual(RecordingAdmission.Accepted, Offer(duration, Frame(1)));
        Assert.AreEqual(RecordingAdmission.LimitReached, Offer(duration, Frame(3001)));
        var limited = await duration.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(RecordingWriterState.SavedVerified, limited.State); Assert.AreEqual(1, limited.CommittedFrames);
    }

    [TestMethod]
    public async Task ConcurrentProducersNeverDuplicateReorderOrEscapeBounds()
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new RecordingArchiveTests.MemoryIo(api);
        await using var writer = Writer(api, io);
        Assert.IsTrue(await writer.Ready.WaitAsync(TimeSpan.FromSeconds(5)));
        var results = await Task.WhenAll(Enumerable.Range(1, 64).Select(sequence => Task.Run(() => writer.TryAppend(Frame(sequence)))));
        var accepted = results.Count(result => result == RecordingAdmission.Accepted);
        Assert.IsGreaterThan(0, accepted);
        Assert.IsTrue(results.All(result => result is RecordingAdmission.Accepted or RecordingAdmission.Busy or RecordingAdmission.Replay or RecordingAdmission.QueueFull));
        Assert.IsTrue(writer.OutstandingFrames <= RecordingWriter.MaximumOutstandingFrames);
        Assert.IsTrue(writer.OutstandingBytes <= RecordingWriter.MaximumOutstandingBytes);
        var saved = await writer.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(RecordingWriterState.SavedVerified, saved.State); Assert.AreEqual(accepted, saved.CommittedFrames);
        await using var archive = new RecordingArchive(api, Root, io);
        var read = await archive.ReadAsync(Id, partial: false);
        var sequences = read.Content!.Frames.Select(frame => frame.Sequence).ToArray();
        Assert.HasCount(accepted, sequences); CollectionAssert.AreEqual(sequences.Order().Distinct().ToArray(), sequences);
    }

    [TestMethod]
    public async Task EmptyStopKeepsUnpublishedPartialAndNeverClaimsSaved()
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new RecordingArchiveTests.MemoryIo(api);
        await using var writer = Writer(api, io);
        Assert.IsTrue(await writer.Ready.WaitAsync(TimeSpan.FromSeconds(5)));
        var result = await writer.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(RecordingWriterState.Failed, result.State); Assert.AreEqual("RecordingEmpty", result.Reason);
        Assert.IsTrue(result.PartialMayExist); Assert.AreEqual(0, result.CommittedFrames); Assert.AreEqual(0, api.RenameCalls);
    }
}

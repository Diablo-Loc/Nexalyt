using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class RecordingBackendTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CompleteSyntheticWorkflowUsesProductionBackendAndNoActualFilesystem(bool includeSources)
    {
        var api = new RecordingFileBoundaryTests.FakeApi { CacheDirectories = true };
        var io = new RecordingArchiveTests.MemoryIo(api);
        using var backend = new RecordingStoreBackend(api, io, @"C:\Lab\Recordings");
        var id = Guid.NewGuid(); var source = RecordingArchiveTests.Frame(0, 0); var sourcePoint = source.Observations[0];
        RecordingCodec.Project(CollectorProfile.CpuRamName, source, out var initial);
        RecordingProtocol.Reply Execute(RecordingProtocol.Command command)
        { var reply = backend.Execute(command); Assert.AreEqual(RecordingStoreError.None, reply.Error); Assert.AreEqual(command.RequestId, reply.RequestId); return reply; }
        Assert.AreEqual(RecordingWriterState.Recording, Execute(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Begin, id, Guid.NewGuid(), CollectorProfile.CpuRamName,
            sourcePoint.SessionId, sourcePoint.TimestampFrequency, initial)).WriterState);
        for (var sequence = 1; sequence <= 2; sequence++)
        {
            RecordingCodec.Project(CollectorProfile.CpuRamName, (includeSources ? HistorySourcesTests.FrameWithSources(sequence) : RecordingArchiveTests.Frame(sequence, sequence)), out var payload);
            Assert.AreEqual((long)sequence, Execute(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Append, id, Frame: payload, Losses: new(1, 2, 0))).Acknowledged);
        }
        var finished = Execute(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Finish, id, Losses: new(2, 3, 0)));
        Assert.AreEqual(RecordingWriterState.SavedVerified, finished.WriterState); Assert.AreEqual(2, finished.Committed);
        var files = Execute(new(1, Guid.NewGuid(), RecordingProtocol.Operation.List)); Assert.HasCount(1, files.Items!); Assert.IsFalse(files.More);
        var selected = files.Items![0];
        var opened = Execute(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Open, Selected: selected));
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, opened.ReadState); Assert.AreEqual(2, opened.FrameCount);
        Assert.AreEqual(new RecordingLossCounters(2, 3, 0), opened.Losses);
        for (var index = 0; index < opened.FrameCount; index++)
        {
            var row = Execute(new(1, Guid.NewGuid(), RecordingProtocol.Operation.ReadNext));
            var frame = RecordingCodec.DecodeFrame(row.Frame!, opened.Profile!, opened.SessionId, opened.Frequency);
            Assert.AreEqual(includeSources, frame.Sources is not null);
            Assert.AreEqual(index + 1L, frame.Sequence); Assert.AreEqual(index + 1 < opened.FrameCount, row.More);
        }
        var deletion = Execute(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Delete, Consent: Guid.NewGuid(), Selected: selected));
        Assert.AreEqual(RecordingDeleteState.Deleted, deletion.DeleteState);
        Assert.HasCount(0, Execute(new(1, Guid.NewGuid(), RecordingProtocol.Operation.List)).Items!);
        Assert.AreEqual(0, api.OpenHandleCount); Assert.IsFalse(io.AdmissionHeld);
    }

    [TestMethod]
    public void ProtocolRejectsUnexpectedEffectsAndMalformedConsentBeforeBackend()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => RecordingProtocol.Validate(new(1, Guid.NewGuid(), RecordingProtocol.Operation.List, Consent: Guid.NewGuid())));
        Assert.ThrowsExactly<InvalidDataException>(() => RecordingProtocol.Validate(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Delete,
            Selected: new(Guid.NewGuid(), false, 1, new string('A', 64)))));
        Assert.ThrowsExactly<InvalidDataException>(() => RecordingProtocol.Validate(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Append,
            Guid.NewGuid(), Frame: new byte[RecordingCodec.MaximumPayload + 1], Losses: new(0, 0, 0))));
        Assert.ThrowsExactly<InvalidDataException>(() => RecordingProtocol.Validate(new(1, Guid.NewGuid(), (RecordingProtocol.Operation)999)));
    }
}

using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32.SafeHandles;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class RecordingArchiveTests
{
    private static readonly Guid Recording = new("12e584c7-04e0-4b75-944f-0243d1a29b9c");
    private static readonly Guid Session = new("fb73004b-ed76-4ddd-b1c6-32cd9ebdc7d5");
    private static readonly Guid Consent = new("3510c641-0059-4b34-be08-904fd9339966");
    private const string Root = @"C:\Lab\Recordings";

    [TestMethod]
    [DataRow(1023, true)]
    [DataRow(1024, false)]
    public async Task EntryCapacityReservesTheNewPartialBeforeAnyCreate(int count, bool canCreate)
    {
        var api = new RecordingFileBoundaryTests.FakeApi { CacheDirectories = true }; var io = new MemoryIo(api);
        for (var index = 0; index < count; index++)
        { var node = api.SeedFinal(Guid.NewGuid()); io.ExtraNames.Add(node.Name); }
        await using var archive = new RecordingArchive(api, Root, io);
        Assert.AreEqual(canCreate ? RecordingSaveState.SavedVerified : RecordingSaveState.QuotaExceeded, (await Save(archive)).State);
        Assert.HasCount(canCreate ? 1 : 0, api.CreatedObjects);
        var inventory = await archive.ListSelectionsAsync();
        Assert.HasCount(canCreate ? 1024 : count, inventory);
        Assert.AreEqual(0, api.DeleteCalls); Assert.AreEqual(0, api.OpenHandleCount);
        Assert.IsFalse(io.AdmissionHeld);
    }

    [TestMethod]
    public async Task SaveRoundTripPublishesOnlyVerifiedBytesAndPreservesSourceAndPrivacy()
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new MemoryIo(api);
        await using var archive = new RecordingArchive(api, Root, io);
        var saved = await Save(archive);
        Assert.AreEqual(RecordingSaveState.SavedVerified, saved.State); Assert.IsFalse(saved.PowerLossDurabilityProven);
        Assert.AreEqual(1, api.RenameCalls); Assert.AreEqual(1, io.Flushes); Assert.IsFalse(archive.PendingDrain);
        var inventory = await archive.ListAsync(); Assert.HasCount(1, inventory); Assert.IsFalse(inventory[0].Partial);
        var read = await archive.ReadAsync(Recording, partial: false);
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, read.State); Assert.IsFalse(read.SealedUnpublished);
        Assert.HasCount(2, read.Content!.Frames); Assert.AreEqual(0d, read.Content.Frames[0].Observations[0].Measurement.Value);
        Assert.AreEqual(MeasurementQuality.Synthetic, read.Content.Frames[1].Observations[0].Measurement.Quality);
        var bytes = io.Bytes(api.FindFinal(Recording));
        Assert.IsFalse(System.Text.Encoding.UTF8.GetString(bytes).Contains("CANARY", StringComparison.Ordinal));
        Assert.AreEqual(0, api.OpenHandleCount); Assert.IsFalse(io.AdmissionHeld);
    }

    [TestMethod]
    [DataRow("write", nameof(RecordingSaveState.IoFailure))]
    [DataRow("flush", nameof(RecordingSaveState.IoFailure))]
    [DataRow("readback", nameof(RecordingSaveState.IoFailure))]
    [DataRow("rename", nameof(RecordingSaveState.PublicationUncertain))]
    [DataRow("alias", nameof(RecordingSaveState.BoundaryRejected))]
    public async Task FaultPreservesPartialAndNeverClaimsSaved(string fault, string expected)
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new MemoryIo(api) { Fault = fault };
        if (fault == "rename") { api.OnRename = () => throw new IOException("private-CANARY"); }
        await using var archive = new RecordingArchive(api, Root, io);
        var result = await Save(archive);
        Assert.AreEqual(expected, result.State.ToString()); Assert.IsTrue(result.PartialMayExist);
        Assert.HasCount(1, api.CreatedObjects); Assert.IsTrue(api.CreatedObjects[0].Name.EndsWith(".partial", StringComparison.Ordinal));
        Assert.IsGreaterThan(0, io.Bytes(api.CreatedObjects[0]).Length); Assert.AreEqual(0, api.OpenHandleCount);
        Assert.IsFalse(io.AdmissionHeld); Assert.IsFalse(result.ToString().Contains("CANARY", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task FailedFlushCanBeReadAsSealedUnpublishedButIsNeverSaved()
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new MemoryIo(api) { Fault = "flush" };
        await using var archive = new RecordingArchive(api, Root, io);
        Assert.AreEqual(RecordingSaveState.IoFailure, (await Save(archive)).State);
        io.Fault = null;
        var read = await archive.ReadAsync(Recording, partial: true);
        Assert.IsTrue(read.SealedUnpublished); Assert.AreEqual(RecordingReadState.VerifiedInMemory, read.State);
        Assert.AreEqual(0, api.RenameCalls); Assert.AreEqual(0, api.OpenHandleCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ExistingFinalOrPartialIsChargedToQuotaAndNeverPurgedOrReplaced(bool partial)
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new MemoryIo(api);
        var prior = partial ? api.SeedPartial(Guid.NewGuid()) : api.SeedFinal(Guid.NewGuid()); prior.Facts = prior.Facts with { Length = RecordingArchive.MaximumRootBytes };
        io.ExtraNames.Add(prior.Name);
        await using var archive = new RecordingArchive(api, Root, io);
        Assert.AreEqual(RecordingSaveState.QuotaExceeded, (await Save(archive)).State);
        Assert.HasCount(0, api.CreatedObjects); Assert.AreEqual(0, api.RenameCalls); Assert.AreEqual(0, io.Flushes);
        Assert.AreEqual(RecordingArchive.MaximumRootBytes, prior.Facts.Length); Assert.AreEqual(0, api.OpenHandleCount);
    }

    [TestMethod]
    [DataRow("unknown")]
    [DataRow("duplicate")]
    [DataRow("too-many")]
    public async Task AmbiguousOrUnboundedInventoryStopsBeforeCreate(string mode)
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new MemoryIo(api);
        if (mode == "unknown") { io.ExtraNames.Add("../private-CANARY"); }
        else if (mode == "duplicate")
        {
            var node = api.SeedFinal(Guid.NewGuid()); io.ExtraNames.Add(node.Name); io.ExtraNames.Add(node.Name);
        }
        else
        {
            for (var i = 0; i <= RecordingArchive.MaximumEntries; i++)
            { var node = api.SeedFinal(Guid.NewGuid()); io.ExtraNames.Add(node.Name); }
        }
        await using var archive = new RecordingArchive(api, Root, io);
        Assert.AreEqual(RecordingSaveState.InventoryUnsupported, (await Save(archive)).State);
        Assert.HasCount(0, api.CreatedObjects); Assert.AreEqual(0, api.RenameCalls); Assert.AreEqual(0, api.OpenHandleCount);
    }

    [TestMethod]
    public async Task DuplicateIdAndReadCorruptionPreserveOriginalBytes()
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new MemoryIo(api);
        await using var archive = new RecordingArchive(api, Root, io);
        Assert.AreEqual(RecordingSaveState.SavedVerified, (await Save(archive)).State);
        var node = api.FindFinal(Recording); var before = io.Bytes(node); var digest = SHA256.HashData(before);
        Assert.AreEqual(RecordingSaveState.Conflict, (await Save(archive)).State);
        CollectionAssert.AreEqual(digest, SHA256.HashData(io.Bytes(node))); Assert.AreEqual(1, api.RenameCalls);
        io.CorruptStored(node); var corrupt = io.Bytes(node);
        Assert.AreEqual(RecordingReadState.Corrupt, (await archive.ReadAsync(Recording, partial: false)).State);
        CollectionAssert.AreEqual(corrupt, io.Bytes(node)); Assert.AreEqual(0, api.OpenHandleCount);
    }

    [TestMethod]
    public async Task InvalidInputAndPreCancellationHaveNoFileEffects()
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); var io = new MemoryIo(api);
        await using var archive = new RecordingArchive(api, Root, io);
        Assert.AreEqual(RecordingSaveState.InvalidInput, (await archive.SaveAsync([], CollectorProfile.CpuRamName, Recording, Consent, new(0, 0, 0))).State);
        Assert.AreEqual(RecordingSaveState.InvalidInput, (await archive.SaveAsync([Frame(0, 1)], "unreviewed", Recording, Consent, new(0, 0, 0))).State);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.AreEqual(RecordingSaveState.Cancelled, (await Save(archive, cancellation.Token)).State);
        Assert.AreEqual(0, api.Handles.Count); Assert.AreEqual(0, api.CreatedObjects.Count);
    }

    [TestMethod]
    public async Task BusyAndDisposeKeepOwnershipUntilBlockedIoReturns()
    {
        var api = new RecordingFileBoundaryTests.FakeApi(); using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var io = new MemoryIo(api) { Entered = entered, Release = release }; var archive = new RecordingArchive(api, Root, io);
        var save = Save(archive);
        try
        {
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(5))); Assert.IsTrue(archive.PendingDrain);
            Assert.ThrowsExactly<InvalidOperationException>(() => Save(archive));
            var disposing = archive.DisposeAsync().AsTask(); Assert.IsFalse(disposing.IsCompleted); Assert.IsTrue(archive.PendingDrain);
            release.Set(); await disposing.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(RecordingSaveState.Cancelled, (await save).State);
            Assert.IsFalse(archive.PendingDrain); Assert.AreEqual(0, api.OpenHandleCount);
            Assert.ThrowsExactly<ObjectDisposedException>(() => Save(archive));
        }
        finally { release.Set(); await archive.DisposeAsync(); }
    }

    [TestMethod]
    public async Task SelectedDeleteRequiresFreshIdentityAndConsentAndPreservesUnselectedRecording()
    {
        var api = new RecordingFileBoundaryTests.FakeApi { CacheDirectories = true }; var io = new MemoryIo(api);
        await using var archive = new RecordingArchive(api, Root, io);
        Assert.AreEqual(RecordingSaveState.SavedVerified, (await Save(archive)).State);
        var other = Guid.NewGuid();
        Assert.AreEqual(RecordingSaveState.SavedVerified, (await archive.SaveAsync([Frame(0, 1)], CollectorProfile.CpuRamName, other, Consent, new(0, 0, 0))).State);
        var untouched = io.Bytes(api.FindFinal(other));
        var selection = (await archive.ListSelectionsAsync()).Single(item => item.RecordingId == Recording);
        Assert.ThrowsExactly<ArgumentException>(() => archive.DeleteAsync(selection, Guid.Empty)); Assert.AreEqual(0, api.DeleteCalls);
        var changed = selection with { SelectionToken = new string('0', 64) };
        Assert.AreEqual(RecordingDeleteState.SelectionChanged, (await archive.DeleteAsync(changed, Consent)).State); Assert.AreEqual(0, api.DeleteCalls);
        var result = await archive.DeleteAsync(selection, Consent);
        Assert.AreEqual(RecordingDeleteState.Deleted, result.State); Assert.AreEqual(1, api.DeleteCalls);
        Assert.HasCount(1, await archive.ListSelectionsAsync()); CollectionAssert.AreEqual(untouched, io.Bytes(api.FindFinal(other)));
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, (await archive.ReadAsync(other, partial: false)).State);
        Assert.AreEqual(0, api.OpenHandleCount); Assert.IsFalse(io.AdmissionHeld);
    }

    [TestMethod]
    public async Task OverQuotaInventoryCanBeReviewedAndExplicitlyReducedWithoutAutomaticPurge()
    {
        var api = new RecordingFileBoundaryTests.FakeApi { CacheDirectories = true }; var io = new MemoryIo(api);
        var first = api.SeedFinal(Recording); var second = api.SeedPartial(Guid.NewGuid());
        first.Facts = first.Facts with { Length = 300L * 1024 * 1024 }; second.Facts = second.Facts with { Length = 300L * 1024 * 1024 };
        io.ExtraNames.Add(first.Name); io.ExtraNames.Add(second.Name);
        await using var archive = new RecordingArchive(api, Root, io);
        var selections = await archive.ListSelectionsAsync(); Assert.HasCount(2, selections); Assert.AreEqual(0, api.DeleteCalls);
        Assert.AreEqual(RecordingSaveState.QuotaExceeded, (await Save(archive)).State); Assert.HasCount(0, api.CreatedObjects);
        Assert.AreEqual(RecordingDeleteState.Deleted, (await archive.DeleteAsync(selections.Single(item => !item.Partial), Consent)).State);
        Assert.AreEqual(1, api.DeleteCalls); Assert.AreEqual(300L * 1024 * 1024, second.Facts.Length);
    }

    [TestMethod]
    public async Task SelectedDeleteFaultPreservesUncertainOutcomeAndNeverRetries()
    {
        var api = new RecordingFileBoundaryTests.FakeApi { CacheDirectories = true }; var io = new MemoryIo(api);
        await using var archive = new RecordingArchive(api, Root, io); Assert.AreEqual(RecordingSaveState.SavedVerified, (await Save(archive)).State);
        var selection = (await archive.ListSelectionsAsync()).Single();
        api.OnDelete = () => throw new IOException("CANARY-private-fault");
        var result = await archive.DeleteAsync(selection, Consent);
        Assert.AreEqual(RecordingDeleteState.Uncertain, result.State); Assert.IsTrue(result.EffectMayHaveOccurred); Assert.AreEqual(1, api.DeleteCalls);
        Assert.IsFalse(result.ToString().Contains("CANARY", StringComparison.Ordinal)); Assert.AreEqual(0, api.OpenHandleCount);
    }

    private static Task<RecordingSaveResult> Save(RecordingArchive archive, CancellationToken token = default) =>
        archive.SaveAsync([Frame(0, 0), Frame(1, 25)], CollectorProfile.CpuRamName, Recording, Consent, new(0, 0, 0), token);
    internal static HistoryFrame Frame(long sequence, double value)
    {
        var catalog = WindowsObservationProvider.CpuMemoryCapabilities;
        var observations = catalog.Select(cap => new MetricObservation(Session, "CANARY-private-alias", "0.1.0-dev", cap, sequence,
            sequence * 100, sequence * 100 + 10, 1000, 100, 0,
            new(cap.MetricId, value, cap.Unit, new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.Zero).AddSeconds(sequence),
                WindowsObservationProvider.ProviderId, MeasurementQuality.Synthetic, "CANARY-private-reason"))).ToArray();
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(observations, catalog, out var frame)); return frame!;
    }

    internal sealed class MemoryIo : IRecordingArchiveIo
    {
        private readonly RecordingFileBoundaryTests.FakeApi _api;
        private readonly Dictionary<RecordingFileBoundaryTests.FakeApi.Node, MemoryStream> _content = [];
        public readonly List<string> ExtraNames = [];
        public string? Fault;
        public int Flushes;
        public bool AdmissionHeld;
        public ManualResetEventSlim? Entered, Release, FlushEntered, FlushRelease;
        public MemoryIo(RecordingFileBoundaryTests.FakeApi api)
        {
            _api = api;
            api.OnQuery = node => { if (_content.TryGetValue(node, out var data)) { node.Facts = node.Facts with { Length = data.Length }; } };
        }
        public IEnumerable<string> Names(string root) => ExtraNames.Concat(_api.CreatedObjects.Select(n => n.Name));
        public IDisposable Acquire(RecordingFileIdentity root)
        {
            if (AdmissionHeld) { throw new IOException("FixtureBusy"); }
            AdmissionHeld = true; return new Gate(this);
        }
        private sealed class Gate(MemoryIo io) : IDisposable { public void Dispose() => io.AdmissionHeld = false; }
        public Stream Open(SafeFileHandle handle, bool write)
        {
            var node = _api.Handles.Single(h => ReferenceEquals(h.Handle, handle)).Node;
            if (!_content.TryGetValue(node, out var data)) { data = new MemoryStream(); _content.Add(node, data); }
            data.Position = 0; return new View(this, node, data);
        }
        public void FlushToDisk(Stream stream)
        {
            Flushes++; FlushEntered?.Set(); FlushRelease?.Wait();
            if (Fault == "flush") { throw new IOException("CANARY-flush"); }
            if (Fault == "alias") { _api.CreatedObjects[^1].Facts = _api.CreatedObjects[^1].Facts with { Links = 2 }; }
        }
        public byte[] Bytes(RecordingFileBoundaryTests.FakeApi.Node node) => _content[node].ToArray();
        public void CorruptStored(RecordingFileBoundaryTests.FakeApi.Node node) { var data = _content[node]; data.Position = 20; data.WriteByte(255); }
        private sealed class View(MemoryIo io, RecordingFileBoundaryTests.FakeApi.Node node, MemoryStream data) : Stream
        {
            public override bool CanRead => true;
            public override bool CanWrite => true;
            public override bool CanSeek => true;
            public override long Length => data.Length;
            public override long Position { get => data.Position; set => data.Position = value; }
            public override void Flush() => data.Flush();
            public override int Read(byte[] buffer, int offset, int count)
            {
                var n = data.Read(buffer, offset, count);
                if (io.Fault == "readback" && n > 0) { buffer[offset] ^= 1; }
                return n;
            }
            public override long Seek(long offset, SeekOrigin origin) => data.Seek(offset, origin);
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count)
            {
                io.Entered?.Set(); io.Release?.Wait();
                if (io.Fault == "write") { data.Write(buffer, offset, Math.Min(10, count)); throw new IOException("CANARY-write"); }
                data.Write(buffer, offset, count); node.Facts = node.Facts with { Length = data.Length };
            }
        }
    }
}

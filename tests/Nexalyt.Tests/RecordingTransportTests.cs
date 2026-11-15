using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class RecordingTransportTests
{
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "CollectorFixture", "Nexalyt.CollectorFixture.exe");
    private static RecordingStore Store(string mode = "normal") => new(Fixture, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Fixture))), @"C:\Lab\Recordings", mode);
    private static HistoryFrame Frame(long sequence) => RecordingArchiveTests.Frame(sequence, 0);
    private static RecordingAdmission Offer(RecordingStore store, HistoryFrame frame)
    {
        var result = RecordingAdmission.Busy;
        Assert.IsTrue(SpinWait.SpinUntil(() => (result = store.TryAppend(frame)) != RecordingAdmission.Busy, TimeSpan.FromSeconds(5)));
        return result;
    }
    [TestMethod]
    public async Task NormalFixtureCaptureAcknowledgesDrainsAndLeavesNoWorkerWhileIdle()
    {
        await using var store = Store(); Assert.IsFalse(store.Status.CleanupPending);
        await store.BeginAsync(Frame(0), CollectorProfile.CpuRamName, Guid.NewGuid());
        Assert.AreEqual(RecordingAdmission.Accepted, Offer(store, Frame(1)));
        Assert.AreEqual(RecordingAdmission.Duplicate, Offer(store, Frame(1)));
        Assert.AreEqual(RecordingAdmission.Accepted, Offer(store, Frame(2)));
        await store.FinishAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(RecordingFileState.SavedVerified, store.Status.State); Assert.AreEqual(2, store.Status.CommittedFrames);
        Assert.AreEqual(2L, store.Status.LastAcknowledgedSequence); Assert.AreEqual(0, store.Status.UnacknowledgedFrames); Assert.IsFalse(store.Status.CleanupPending);
        Assert.HasCount(0, await store.ListAsync()); Assert.IsFalse(store.Status.CleanupPending);
    }
    [TestMethod]
    [DataRow("blocked")]
    [DataRow("wrong-ack")]
    public async Task BadOrBlockedFixtureStopsOnlyOwnedWorkerAndNeverClaimsSaved(string mode)
    {
        await using var store = Store(mode);
        await store.BeginAsync(Frame(0), CollectorProfile.CpuRamName, Guid.NewGuid());
        Assert.AreEqual(RecordingAdmission.Accepted, Offer(store, Frame(1)));
        await store.FinishAsync().WaitAsync(TimeSpan.FromSeconds(12));
        Assert.AreEqual(RecordingFileState.Failed, store.Status.State); Assert.IsNull(store.Status.LastAcknowledgedSequence);
        Assert.AreEqual(1, store.Status.UnacknowledgedFrames); Assert.IsFalse(store.Status.CleanupPending);
    }
    [TestMethod]
    public async Task BlockedChildDisposalIsContainedAndNotAReportedNormalSave()
    {
        await using var store = Store("close-blocked");
        await store.BeginAsync(Frame(0), CollectorProfile.CpuRamName, Guid.NewGuid());
        Assert.AreEqual(RecordingAdmission.Accepted, Offer(store, Frame(1)));
        await store.FinishAsync().WaitAsync(TimeSpan.FromSeconds(15));
        Assert.AreEqual(RecordingFileState.Failed, store.Status.State); Assert.IsFalse(store.Status.CleanupPending);
    }
    [TestMethod]
    public async Task StopDuringStartingCannotPublishLateReadinessOrRetainAChild()
    {
        await using var store = Store("begin-blocked");
        var start = store.BeginAsync(Frame(0), CollectorProfile.CpuRamName, Guid.NewGuid());
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (store.Resources is not { PrivateBytes: > 0 } && deadline.Elapsed < TimeSpan.FromSeconds(5)) { await Task.Delay(10); }
        await store.FinishAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.ThrowsExactlyAsync<IOException>(() => start);
        Assert.AreEqual(RecordingFileState.Failed, store.Status.State); Assert.IsFalse(store.Status.CleanupPending);
        Assert.AreEqual(RecordingAdmission.Closed, Offer(store, Frame(1))); Assert.IsNull(store.Status.LastAcknowledgedSequence);
    }

    [TestMethod]
    public async Task ParentEofDuringActiveStorageWorkTriggersChildParentLossExit()
    {
        var start = new System.Diagnostics.ProcessStartInfo(Fixture)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        var nonce = Guid.NewGuid(); start.Environment[CollectorWorker.StartupEnvironmentVariable] = nonce.ToString("N");
        start.Environment["NEXALYT_RECORDING_FIXTURE"] = "parentloss";
        using var child = System.Diagnostics.Process.Start(start)!; _ = child.SafeHandle;
        try
        {
            var hello = new CollectorProtocol.Startup(1, nonce, RecordingProtocol.Provider);
            await CollectorProtocol.WriteStartupAsync(child.StandardInput.BaseStream, hello, default);
            Assert.AreEqual(hello, await CollectorProtocol.ReadStartupAsync(child.StandardOutput.BaseStream, default).WaitAsync(TimeSpan.FromSeconds(5)));
            var id = Guid.NewGuid(); var source = Frame(0); RecordingCodec.Project(CollectorProfile.CpuRamName, source, out var bytes);
            await RecordingProtocol.WriteCommandAsync(child.StandardInput.BaseStream, new(1, Guid.NewGuid(), RecordingProtocol.Operation.Begin,
                id, Guid.NewGuid(), CollectorProfile.CpuRamName, source.Observations[0].SessionId, source.Observations[0].TimestampFrequency, bytes), default);
            Assert.AreEqual(RecordingWriterState.Recording, (await RecordingProtocol.ReadReplyAsync(child.StandardOutput.BaseStream, default)).WriterState);
            RecordingCodec.Project(CollectorProfile.CpuRamName, Frame(1), out bytes);
            await RecordingProtocol.WriteCommandAsync(child.StandardInput.BaseStream, new(1, Guid.NewGuid(), RecordingProtocol.Operation.Append, id,
                Frame: bytes, Losses: new(0, 0, 0)), default);
            var entered = new byte[1]; await child.StandardOutput.BaseStream.ReadExactlyAsync(entered).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(0xEE, entered[0]); // Supplied-data marker proves active admission before EOF.
            child.StandardInput.Close(); await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(RecordingWorker.ParentLossExit, child.ExitCode);
        }
        finally { if (!child.HasExited) { child.Kill(entireProcessTree: false); await child.WaitForExitAsync(); } }
    }

    [TestMethod]
    public void ResourceGuardIncludesStorageAlongsideUiAndCollector()
    {
        var memory = new Nexalyt.Desktop.DevelopmentLab.ResourceBudget(1);
        memory.Add(0, new(0, 0, 100 * 1048576L, 1), new(0, 0, 100 * 1048576L, 1), storageWorker: new(0, 0, 151 * 1048576L, 1));
        Assert.AreEqual("PrivateMemoryBudgetExceeded", memory.FailureCode);
        var cpu = new Nexalyt.Desktop.DevelopmentLab.ResourceBudget(1);
        for (var index = 0; index < 4; index++)
        { cpu.Add(index * 1000, new(0, 0, 1, 1), null, storageWorker: new(index * 100, 0, 1, 1)); }
        Assert.AreEqual("CpuBudgetExceeded", cpu.FailureCode); Assert.IsNotNull(cpu.Points[^1].StorageWorker);
    }

    [TestMethod]
    public async Task CancellationDuringBlockedWriteDrainsOwnedProcessBeforeDisposeCompletes()
    {
        var store = Store("blocked");
        await store.BeginAsync(Frame(0), CollectorProfile.CpuRamName, Guid.NewGuid());
        Assert.AreEqual(RecordingAdmission.Accepted, Offer(store, Frame(1)));
        await store.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsFalse(store.Status.CleanupPending); Assert.AreEqual(RecordingFileState.Failed, store.Status.State);
        await store.DisposeAsync(); Assert.AreEqual(RecordingAdmission.Closed, Offer(store, Frame(2)));
    }
}

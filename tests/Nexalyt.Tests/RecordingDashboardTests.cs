using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class RecordingDashboardTests
{
    [TestMethod]
    public async Task FileLibraryPlaybackAndSelectedDeleteUseExistingHistoryAndPreserveOtherRows()
    {
        var store = new MemoryStore(); await using var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System), recordingStore: store);
        Assert.IsFalse(model.SaveRecordingToDisk); Assert.IsTrue(model.CanUseFileLibrary);
        await model.RefreshSavedFilesAsync(); Assert.HasCount(2, model.SavedFiles); Assert.AreEqual(1, store.ListCalls);
        model.SelectedFile = model.SavedFiles[0]; var first = model.SelectedFile;
        await model.OpenSelectedFileAsync(); Assert.AreEqual(1, store.OpenCalls);
        Assert.HasCount(2, model.HistoryReadings); Assert.AreEqual(2, model.HistoryMetricChoices.Count);
        Assert.AreEqual(1L, model.SelectedHistoryReading!.Sequence); StringAssert.Contains(model.HistoryChartCaption, "File session");
        model.SelectedFile = model.SavedFiles[1];
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => model.DeleteSelectedFileAsync(first!, Guid.NewGuid()));
        Assert.AreEqual(0, store.Deleted.Count);
        var second = model.SelectedFile!;
        await model.DeleteSelectedFileAsync(second, Guid.NewGuid()); Assert.HasCount(1, model.SavedFiles);
        Assert.AreSame(first, model.SavedFiles[0]); Assert.HasCount(1, store.Deleted); Assert.AreEqual(second.RecordingId, store.Deleted[0]);
        Assert.HasCount(2, model.HistoryReadings); // Deleting another recording does not replace the open historical view.
        model.ShowRecordedSession = false; Assert.HasCount(0, model.HistoryReadings); Assert.AreEqual(0, model.HistoryFrameCount);
    }

    [TestMethod]
    public async Task IncompletePlaybackKeepsUnknownTailAndNeverClaimsCompleteSavedSession()
    {
        var store = new MemoryStore { Incomplete = true };
        await using var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System), recordingStore: store);
        await model.RefreshSavedFilesAsync(); model.SelectedFile = model.SavedFiles[0];
        await model.OpenSelectedFileAsync(); Assert.HasCount(2, model.HistoryReadings);
        StringAssert.Contains(model.HistoryChartCaption, "incomplete"); StringAssert.Contains(model.HistorySummary, "Crash-tail loss counts unknown");
        Assert.AreEqual(Nexalyt.Domain.MeasurementQuality.Synthetic, model.HistoryReadings[0].Measurement.Quality);
    }

    [TestMethod]
    public async Task DefaultStorageIsInactiveAndHasNoHiddenFileWork()
    {
        await using var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        Assert.IsFalse(model.CanChooseFileRecording); Assert.IsFalse(model.CanUseFileLibrary);
        model.SaveRecordingToDisk = true; Assert.IsFalse(model.SaveRecordingToDisk);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(model.RefreshSavedFilesAsync);
        Assert.IsFalse(model.CanDeleteFile);
    }

    [TestMethod]
    public async Task ApprovedStorageBannersDescribeExplicitChoiceWithoutClaimingRecordingAlreadySaved()
    {
        var store = new MemoryStore();
        await using var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System), enableMonitoring: true,
            extendedSessions: true, privatePreview: true, recordingStore: store);
        Assert.IsFalse(model.SaveRecordingToDisk);
        Assert.IsFalse(model.RecordingStatus.Contains("unavailable", StringComparison.OrdinalIgnoreCase));
        StringAssert.Contains(model.RecordingStatus, "No disk recording has been requested");
        StringAssert.Contains(model.MonitoringNotice, "starts only when selected explicitly");
        Assert.AreEqual(0, store.ListCalls); Assert.HasCount(0, store.Captured);
    }

    [TestMethod]
    public async Task FileReplaySelectsCounterChartsAndOriginalStartupContextWithoutStartingLive()
    {
        var store = new MemoryStore { IncludeSources = true };
        await using var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System), recordingStore: store);
        await model.RefreshSavedFilesAsync(); model.SelectedFile = model.SavedFiles[0]; await model.OpenSelectedFileAsync();
        Assert.HasCount(5, model.HistoryMetricChoices); Assert.HasCount(3, model.HistoryCounterRows); Assert.HasCount(8, model.HistoryStorageCards);
        model.SelectedHistoryMetric = "counter/0/engine-instance-000";
        Assert.HasCount(2, model.HistoryReadings); Assert.AreEqual("%", model.HistoryMetricUnit);
        Assert.AreEqual(0d, model.HistoryReadings[0].Measurement.Value); StringAssert.Contains(model.HistoryStatistics, "Min 0");
        model.HistorySelectionIndex = 0; Assert.AreEqual(1L, model.SelectedHistoryReading!.Sequence);
        StringAssert.Contains(model.HistorySourceDetails, "Display descriptions are omitted");
        StringAssert.Contains(model.HistorySourceSummary, "not Live");
        model.SelectedHistoryMetric = "counter/0/engine-instance-001";
        Assert.IsTrue(model.HistoryReadings.All(r => r.Measurement.Value is null));
        StringAssert.Contains(model.HistoryStatistics, "No retained numeric samples");
        model.ShowRecordedSession = false;
        Assert.HasCount(0, model.HistoryReadings); Assert.HasCount(0, model.HistoryCounterRows); Assert.HasCount(0, model.HistoryStorageCards);
        Assert.HasCount(0, store.Captured); Assert.AreEqual(1, store.OpenCalls);
    }

    [TestMethod]
    public void RecordingMetricSelectionKeepsFileFormatAndOmitsExcludedValuesAndSources()
    {
        var source = HistorySourcesTests.FrameWithSources(1);
        var catalog = source.Observations.Select(item => item.Capability).ToArray();
        var projected = MainViewModel.ProjectRecordingFrame(source, MainViewModel.RecordingMetrics.Cpu, catalog);
        Assert.IsNotNull(projected);
        var decoded = RecordingCodec.Project(CollectorProfile.CpuRamName, projected, out _);
        Assert.AreEqual(source.Observations[0].Measurement.Value, decoded.Observations[0].Measurement.Value);
        Assert.IsNull(decoded.Observations[1].Measurement.Value);
        Assert.IsNull(decoded.Sources?.Inventory);
        Assert.IsNull(decoded.Sources?.Counters);
        Assert.IsNull(decoded.Sources?.Storage);
        Assert.IsNotNull(source.Observations[1].Measurement.Value);
        Assert.IsNotNull(source.Sources?.Counters);
    }

    [TestMethod]
    public async Task MissingCounterFramesStayMissingRatherThanCarryingTheLastValue()
    {
        var store = new MemoryStore { PlaybackFrames = [HistorySourcesTests.FrameWithSources(1), RecordingArchiveTests.Frame(2, 25)] };
        await using var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System), recordingStore: store);
        await model.RefreshSavedFilesAsync(); model.SelectedFile = model.SavedFiles[0]; await model.OpenSelectedFileAsync();
        model.SelectedHistoryMetric = "counter/0/engine-instance-000";
        Assert.HasCount(2, model.HistoryReadings); Assert.AreEqual(0d, model.HistoryReadings[0].Measurement.Value);
        Assert.IsNull(model.HistoryReadings[1].Measurement.Value);
        Assert.AreEqual(Nexalyt.Domain.MeasurementQuality.Unavailable, model.HistoryReadings[1].Measurement.Quality);
        StringAssert.Contains(model.HistoryStatistics, "1/2 numeric");
        model.HistorySelectionIndex = 1; Assert.HasCount(0, model.HistoryCounterRows);
        model.HistorySelectionIndex = 0; Assert.HasCount(3, model.HistoryCounterRows);
    }

    internal sealed class MemoryStore : IRecordingSessionStore
    {
        internal int ListCalls, OpenCalls;
        internal bool Incomplete;
        internal bool IncludeSources;
        internal IReadOnlyList<HistoryFrame>? PlaybackFrames;
        internal Task? FinishGate;
        internal int RejectAfter = int.MaxValue;
        private bool _aborted;
        internal readonly List<HistoryFrame> Captured = [];
        private RecordingFileStatus _status = new(RecordingFileState.Inactive, Guid.Empty, 0, 0, null, 0, 0, false, RecordingStoreError.None);
        internal readonly List<Guid> Deleted = [];
        private readonly RecordingFileSelection[] _files = [new(Guid.NewGuid(), false, 2048, new string('A', 64)), new(Guid.NewGuid(), false, 2048, new string('B', 64))];
        public RecordingFileStatus Status => _status;
        public void Retire() { _aborted = true; }
        public void AbortCapture(Guid recordingId) { if (recordingId == _status.RecordingId) { _aborted = true; _status = _status with { State = RecordingFileState.Failed, Error = RecordingStoreError.Cancelled }; } }
        public Task BeginAsync(HistoryFrame source, string profile, Guid consent, CancellationToken token = default)
        { _status = _status with { State = RecordingFileState.Recording, RecordingId = Guid.NewGuid() }; return Task.CompletedTask; }
        public RecordingAdmission TryAppend(HistoryFrame frame)
        {
            if (Captured.Count >= RejectAfter) { _status = _status with { Error = RecordingStoreError.CommitUnconfirmed, QueueLost = 1 }; return RecordingAdmission.QueueFull; }
            Captured.Add(frame); _status = _status with { AcceptedFrames = Captured.Count, CommittedFrames = Captured.Count, LastAcknowledgedSequence = frame.Sequence };
            return RecordingAdmission.Accepted;
        }
        public async Task FinishAsync(CancellationToken token = default)
        { if (FinishGate is { } gate) { await gate.WaitAsync(token); } _status = _status with { State = Captured.Count > 0 && !_aborted ? RecordingFileState.SavedVerified : RecordingFileState.Failed }; }
        public Task<IReadOnlyList<RecordingFileSelection>> ListAsync(CancellationToken token = default)
        { ListCalls++; return Task.FromResult((IReadOnlyList<RecordingFileSelection>)_files); }
        public Task<RecordingPlayback> OpenAsync(RecordingFileSelection selected, CancellationToken token = default)
        {
            OpenCalls++;
            return Task.FromResult(new RecordingPlayback(selected.RecordingId, Incomplete ? RecordingReadState.Incomplete : RecordingReadState.VerifiedInMemory,
                PlaybackFrames ?? Array.AsReadOnly(IncludeSources ? new[] { HistorySourcesTests.FrameWithSources(1), HistorySourcesTests.FrameWithSources(2) } : new[] { RecordingArchiveTests.Frame(0, 0), RecordingArchiveTests.Frame(1, 1) }), Incomplete ? null : new(0, 0, 0), false));
        }
        public Task<RecordingDeleteResult> DeleteAsync(RecordingFileSelection selected, Guid consent, CancellationToken token = default)
        { if (consent == Guid.Empty) { throw new InvalidOperationException(); } Deleted.Add(selected.RecordingId); return Task.FromResult(new RecordingDeleteResult(RecordingDeleteState.Deleted, selected.RecordingId, true)); }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

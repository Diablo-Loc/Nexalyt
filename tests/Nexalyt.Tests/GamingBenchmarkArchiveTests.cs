using System.Diagnostics;
using System.IO;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Tests;

[TestClass]
public sealed class GamingBenchmarkArchiveTests
{
    private static GamingBenchmarkFile Snapshot()
    {
        var frames = Enumerable.Range(0, 1200).Select(i => new GameFrame(100000 + i * Stopwatch.Frequency / 60, i == 750 ? 125 : 16.667, false)).ToArray();
        var stream = new GameFrameSeries("game.exe", 42, 99, frames, 0, 0, 0, 0);
        var trace = new GamingTrace([stream], 1201, 0, 0, null, false) { HasPreStopEtwSnapshot = true };
        return new(1, Stopwatch.Frequency, "game.exe", "Live ETW", DateTimeOffset.UtcNow, 100000, 20.2, "Stop",
            trace, [new(2, 30, 45, 78, 67, 20, 60, 40) { GpuSource = "fixture verified adapter", GpuIdentityVerified = true, RamUsed = 7.2, RamTotal = 16 }],
            [new(2, [new("background", 1, 123456, 2, 1)])]);
    }

    [TestMethod]
    public async Task ThermalChannelsRoundTripAndInvalidOrUnattributedHeatIsRejected()
    {
        var original = Snapshot();
        var point = original.Hardware[0] with
        {
            GpuAdapterKey = "test", GpuHeat = new(72, 90, null, 8000, 1500),
            SystemHeat = new(89, 66, 42, 55, 47, 56, 40, null, .3, null)
        };
        var file = original with { Schema = 2, Hardware = [point] };
        using var buffer = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(buffer, file, CancellationToken.None);
        var replay = await GamingBenchmarkArchive.ReadAsync(buffer, CancellationToken.None);
        Assert.AreEqual(point.GpuHeat, replay.Hardware[0].GpuHeat);
        Assert.AreEqual(point.SystemHeat, replay.Hardware[0].SystemHeat);
        Assert.IsNull(original.Hardware[0].GpuHeat);
        foreach (var bad in new[] { point with { GpuIdentityVerified = false },
            point with { GpuHeat = point.GpuHeat! with { Junction = 200 } },
            point with { SystemHeat = point.SystemHeat! with { Pch = double.NaN } },
            point with { SystemHeat = point.SystemHeat! with { PortableAgeSeconds = 8 } } })
        { Assert.ThrowsExactly<InvalidDataException>(() => (file with { Hardware = [bad] }).Validate()); }
    }

    [TestMethod]
    public async Task DriverInventoryRoundTripsWithoutGuessingHistoricalConfiguration()
    {
        var setup = GamingMachine.Snapshot(SystemOverview.Unavailable, 22631,
            [new("Intel UHD Graphics", "30.1"), new("Intel UHD Graphics", "30.1"),
             new("GeForce RTX 3060 Laptop GPU", "31.2"), new("GeForce RTX 3060 Laptop GPU", "31.3")]);
        Assert.IsTrue(setup.Valid);
        Assert.AreEqual(2, setup.Graphics.Length);
        Assert.AreEqual("30.1", setup.Graphics[0].Version);
        Assert.IsNull(setup.Graphics[1].Version);
        var file = Snapshot();
        Assert.IsNull(file.ToSession("old.nxbench").Machine);
        var session = file.ToSession("new.nxbench") with { Machine = setup };
        using var buffer = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(buffer, GamingBenchmarkFile.From(session), CancellationToken.None);
        var archive = await GamingBenchmarkArchive.ReadAsync(buffer, CancellationToken.None);
        var replay = archive.ToSession("copy.nxbench");
        Assert.AreEqual(setup.Description, replay.SetupDescription);
        Assert.IsNull(replay.DriverVersion);
        Assert.ThrowsExactly<InvalidDataException>(() =>
            (archive with { Machine = setup with { Graphics = [new("Adapter", "unsafe")] } }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() =>
            (archive with { Machine = setup with { Graphics = [new("one", "1"), new("ONE", "2")] } }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() =>
            (archive with { Machine = setup with { Cpu = "private\ninput" } }).Validate());
    }

    [TestMethod]
    public void ComparisonSeparatesDriverChangeFromMachineChangeAndPrivateNames()
    {
        var file = Snapshot();
        var setup = new GamingMachine("Intel Core i5-13500HX private", 14, 20, 32L << 30, "DDR5", 4800, 22631,
            [new("NVIDIA GeForce RTX 4060 Laptop GPU private", "32.0.11111"), new("Intel UHD Graphics", "31.0.1234")]);
        var other = setup with { Graphics = [setup.Graphics[1], setup.Graphics[0] with { Version = "32.0.22222" }] };
        Assert.IsFalse(setup.DiffersFrom(other));
        Assert.AreEqual(1, setup.Changes(other).Length);
        var model = new GamingLabViewModel { Session = file.ToSession("a") with { Machine = setup },
            Comparison = file.ToSession("b") with { Machine = other } };
        Assert.IsFalse(model.LegacyDriverA);
        Assert.IsFalse(model.LegacyDriverB);
        StringAssert.Contains(model.Pair!.Scope, "32.0.11111");
        StringAssert.Contains(model.Pair.Scope, "32.0.22222");
        var data = GamingDiagnosis.SelectedEvidence(model.Session!, model.Stream!, null, model.Pair);
        StringAssert.Contains(data, "matched_model_driver_changes=1");
        Assert.IsFalse(data.Contains("private", StringComparison.Ordinal) || data.Contains("32.0.11111", StringComparison.Ordinal));
        var preview = GamingDiagnosis.MachineEvidence(setup, other);
        StringAssert.Contains(preview, "32.0.11111");
        StringAssert.Contains(preview, "i5-13500HX");
        StringAssert.Contains(preview, "RTX 4060 Laptop");
        Assert.IsFalse(preview.Contains("private", StringComparison.Ordinal));
        Assert.AreEqual("", GamingDiagnosis.MachineEvidence(null, null));
        model.Comparison = file.ToSession("c") with { Machine = other with { Cpu = "AMD Ryzen 9 7950X" } };
        model.ComparisonConditionsConfirmed = true;
        StringAssert.Contains(model.Pair!.Note, "Khác cấu hình");
        StringAssert.Contains(model.Pair.Evidence!, "rank_allowed=False");
    }

    [TestMethod]
    public void SwitchingReferencePublishesOneCoherentComparisonAndDropsOldStream()
    {
        var file = Snapshot();
        var original = file.Trace.Streams[0];
        var series = original with
        {
            RangeFrames = original.Frames.Select((frame, i) => new GamingTimedFrame(i / 60d, frame, false)).ToArray()
        };
        file = file with { Trace = file.Trace with { Streams = [series] } };
        var first = file.ToSession("a.nxbench");
        var second = file.ToSession("b.nxbench");
        var third = file.ToSession("c.nxbench");
        var model = new GamingLabViewModel { Session = first, Comparison = second };
        Assert.IsNull(model.SetComparisonScopes(1, 12, 2, 15));
        var oldRows = model.ComparisonRows;
        var previous = model.Pair;
        var pairUpdates = 0;
        var rowUpdates = 0;
        model.PropertyChanged += (_, args) =>
        {
            if (ReferenceEquals(model.Comparison, third))
            {
                Assert.AreSame(third.Streams[0], model.ComparisonAnalysisStream);
                Assert.AreNotSame(previous, model.Pair);
                Assert.AreNotSame(oldRows, model.ComparisonRows);
            }
            if (args.PropertyName == nameof(model.Pair)) { pairUpdates++; }
            if (args.PropertyName == nameof(model.ComparisonRows)) { rowUpdates++; }
        };
        model.Comparison = third;
        var activeRows = model.ComparisonRows;
        model.OtherStream = second.Streams[0];
        model.OtherStream = null;
        Assert.AreSame(third.Streams[0], model.OtherStream);
        Assert.AreSame(activeRows, model.ComparisonRows);
        Assert.AreEqual(1, pairUpdates);
        Assert.AreEqual(1, rowUpdates);
        model.Session = third;
        Assert.IsNull(model.Comparison);
        Assert.IsNull(model.Pair);
        Assert.AreSame(third.Streams[0], model.AnalysisStream);
        Assert.IsTrue(model.ComparisonRows.All(row => row.Delta == "—"));
        model.Comparison = first;
        model.Session = null;
        Assert.IsFalse(model.HasComparison);
        Assert.IsNull(model.ComparisonAnalysisStream);
        model.Comparison = second;
        Assert.IsFalse(model.HasComparison);
    }

    [TestMethod]
    public async Task DriverPairBalancesSpeedAndStutterWithoutSendingLabels()
    {
        var file = Snapshot() with { Trace = Snapshot().Trace with { OverflowedPresents = 0 } };
        var first = file.ToSession("private-a.nxbench");
        var stream = first.Streams[0];
        var fast = stream with { Metrics = new(100, 45, 20, 11, 2000, 20) };
        var smooth = stream with { Metrics = new(90, 18, 70, 2, 1800, 20) };
        var model = new GamingLabViewModel { Session = first with { Streams = [fast] },
            Comparison = first with { Streams = [smooth] }, CurrentDriver = "31.0.12345", ReferenceDriver = "33.4.99999" };
        Assert.IsNotNull(model.Pair);
        StringAssert.Contains(model.Pair.Title, "Chỉ tham khảo");
        model.ComparisonConditionsConfirmed = true;
        CollectionAssert.AreEqual(new[] { 1, -1, -1, -1 }, model.ComparisonRows.Take(4).Select(r => r.Trend).ToArray());
        Assert.AreEqual(1, model.Pair.Rows.Single(r => r.Label == "FPS trung bình").Direction);
        Assert.AreEqual(-1, model.Pair.Rows.Single(r => r.Label == "P99 · ms").Direction);
        Assert.AreEqual(-1, model.Pair.Rows.Single(r => r.Label == "1% Low · FPS").Direction);
        Assert.IsTrue(model.Pair.Rows.Where(r => r.IsHeading).All(r => r.Direction == 0));
        StringAssert.Contains(model.Pair.Title, "A (31.0.12345) cao hơn 10 FPS");
        StringAssert.Contains(model.Pair.Title, "B (33.4.99999) mượt hơn");
        StringAssert.Contains(model.Pair.Evidence!, "1% Low: A=20, B=70 · cao hơn tốt hơn · B tốt hơn");
        Assert.IsNotNull(GamingDiagnosis.PairConflict(model.Pair, "Phiên A lại có chỉ số 1% Low tốt hơn với 20 so với 70."));
        Assert.IsNotNull(GamingDiagnosis.PairConflict(model.Pair, "P99 của phiên A thấp hơn."));
        Assert.IsNotNull(GamingDiagnosis.PairConflict(model.Pair, "Session B has the average FPS higher."));
        Assert.IsNull(GamingDiagnosis.PairConflict(model.Pair, "A có FPS trung bình cao hơn, nhưng 1% Low của B tốt hơn và P99 của A cao hơn."));
        Assert.IsNull(GamingDiagnosis.PairConflict(model.Pair, "P99 thấp hơn tốt hơn."));
        model.SwapSessions();
        CollectionAssert.AreEqual(new[] { -1, 1, 1, 1 }, model.ComparisonRows.Take(4).Select(r => r.Trend).ToArray());
        model.SwapSessions();
        Assert.IsTrue(model.Pair.Rows.Any(row => row.Label == "1% Low · FPS" && row.Delta == "-50"));
        var projection = GamingDiagnosis.SelectedEvidence(model.Session!, fast, null, model.Pair);
        StringAssert.Contains(projection, "comparison_included=true");
        StringAssert.Contains(projection, "fps=100/90");
        Assert.IsFalse(projection.Contains("12345", StringComparison.Ordinal) || projection.Contains("private-", StringComparison.Ordinal));
        Assert.IsTrue(System.Text.Encoding.UTF8.GetByteCount(projection) <= 24 * 1024);
        using var buffer = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(buffer, GamingBenchmarkFile.From(model.Session!), CancellationToken.None);
        var restored = await GamingBenchmarkArchive.ReadAsync(buffer, CancellationToken.None);
        Assert.AreEqual("31.0.12345", restored.ToSession("new.nxbench").DriverVersion);
        Assert.ThrowsExactly<InvalidDataException>(() => (restored with { DriverVersion = "invalid-label" }).Validate());
        model.Comparison = null;
        Assert.IsNull(model.Pair);
        var device = new GamingAdapterSample("A", "Sample model", 60, 72, 46, 1600, 2, 4);
        GamingSessionView WithDevice(string key, int load) => first with
        {
            Hardware = new(1, null, null, null)
            {
                Timeline = [new(1, null, null, null, null, null, null, null)
                    { SeparateAdapters = [device with { Key = key, Load = load }] }]
            }
        };
        model.Session = WithDevice("private-adapter", 45);
        model.Comparison = WithDevice("other-adapter", 60);
        Assert.IsTrue(model.Pair!.Rows.Any(row => row.Label == "Tải · %" && row.Delta == "-15"));
        Assert.IsFalse(model.Pair.Evidence!.Contains("Sample model", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task MultipleAdaptersStaySeparateAfterSavingAndReopening()
    {
        var intel = new GamingAdapterSample("1", "Intel", 9, null, null, null, null, null);
        var gpu = new GamingAdapterSample("2", "RTX", 80, 72, 41, 1500, 4, 8);
        var point = new GamingHardwarePoint(2, 40, 50, null, 70, 15, null, null) { SeparateAdapters = [intel, gpu] };
        var file = Snapshot() with { Hardware = [point] };
        using var data = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(data, file, TestContext.CancellationToken);
        var loaded = (await GamingBenchmarkArchive.ReadAsync(data, TestContext.CancellationToken)).ToSession("test.nxbench");
        var sample = loaded.Hardware.Timeline.Single();
        Assert.AreEqual(gpu, sample.SeparateAdapters![1]);
        var single = point with { SeparateAdapters = null, Gpu = 11, GpuIdentityVerified = true, GpuAdapterKey = "1" };
        Assert.IsFalse(GamingHardwareSummary.CoversAdapter([single, single with { Seconds = 3 }, point], p => p.Gpu));
        Assert.ThrowsExactly<InvalidDataException>(() => (file with { DurationSeconds = double.MaxValue }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (file with { CaptureStart = -1 }).Validate());
        Assert.IsNull(sample.Gpu);
        StringAssert.Contains(loaded.Hardware.GpuDetails, "RTX");
        var view = new GamingLabViewModel { Session = loaded };
        Assert.AreEqual("Nhiều GPU", view.GameGpuLabel);
        StringAssert.Contains(view.GameGpuDetails, "RTX");
        StringAssert.Contains(view.GameGpuDetails, "Intel");
        StringAssert.Contains(sample.AdapterBreakdown, "72°C");
        foreach (var bad in new[] { point with { Gpu = 90 }, point with { SeparateAdapters = [intel, intel] },
            point with { SeparateAdapters = [gpu with { Load = 101 }] } })
        { Assert.ThrowsExactly<InvalidDataException>(() => (file with { Hardware = [bad] }).Validate()); }
    }

    private static string OwnedCsv() => "Application,ProcessID,SwapChainAddress,CPUStartQPC,FrameTime,FrameType,DisplayedTime\n" +
        string.Join('\n', Enumerable.Range(1, 2401).Select(i => $"owned.exe,42,0xA,{Stopwatch.Frequency + (long)i * Stopwatch.Frequency / 60},16.667,Application,1"));

    [TestMethod]
    public async Task GpuCoverageAndFrameTimingRoundTripWithoutInventingMissingPairs()
    {
        var csv = OwnedCsv().Split('\n');
        csv[0] += ",GPUBusy,GPUWait";
        for (int i = 1; i < csv.Length; i++) { csv[i] += i == 100 ? ",NA,1" : ",8,0"; }
        using var reader = new StringReader(string.Join('\n', csv));
        var trace = (await GamingTraceReader.ReadAsync(reader, 42, null, TestContext.CancellationToken, Stopwatch.Frequency))
            with { GpuTrackingRequested = true };
        var snapshot = Snapshot() with { Schema = 2, Trace = trace, Hardware = [], Processes = [], CaptureStart = Stopwatch.Frequency, DurationSeconds = 41 };
        using var bytes = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(bytes, snapshot, TestContext.CancellationToken);
        var loaded = await GamingBenchmarkArchive.ReadAsync(bytes, TestContext.CancellationToken);
        var stream = loaded.Trace.Streams.Single();
        Assert.IsTrue(loaded.Trace.GpuTrackingRequested);
        Assert.AreEqual(stream.IntervalCount - 1, stream.Timeline.Sum(p => p.GpuPairs));
        Assert.AreEqual(8d, stream.Timeline[0].Timing.GpuBusy);
        Assert.AreEqual(0d, stream.Timeline[0].Timing.GpuWait);
        var altered = stream.Timeline.ToArray();
        altered[0] = altered[0] with { GpuPairs = altered[0].Intervals + 1 };
        Assert.ThrowsExactly<InvalidDataException>(() => (loaded with { Trace = trace with { Streams = [stream with { Timeline = altered }] } }).Validate());
    }

    [TestMethod]
    public async Task ReaderProducedFractionalBucketsSaveAndReopenWithoutChangingMetrics()
    {
        using var reader = new StringReader(OwnedCsv());
        var trace = await GamingTraceReader.ReadAsync(reader, 42, null, TestContext.CancellationToken, Stopwatch.Frequency);
        var snapshot = Snapshot() with { Trace = trace, Hardware = [], Processes = [], CaptureStart = Stopwatch.Frequency, DurationSeconds = 41 };
        using var bytes = new MemoryStream(); await GamingBenchmarkArchive.WriteAsync(bytes, snapshot, TestContext.CancellationToken);
        var loaded = await GamingBenchmarkArchive.ReadAsync(bytes, TestContext.CancellationToken);
        Assert.AreEqual(trace.Streams[0].Calculate()!.AverageFps, loaded.Trace.Streams[0].Calculate()!.AverageFps);
        Assert.IsTrue(loaded.Trace.Streams[0].Timeline.All(p => p.MinimumMilliseconds <= p.MeanMilliseconds && p.MeanMilliseconds <= p.MaximumMilliseconds));
        var series = trace.Streams[0];
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Trace = trace with { Streams = [series with { Summary = series.Calculate()! with { AverageFps = 9999 } }] } }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Trace = trace with { Streams = [series with { RangeFrames = series.RangeFrames.Reverse().ToArray() }] } }).Validate());
        var changed = series.Timeline.ToArray(); changed[0] = changed[0] with { Intervals = changed[0].Intervals + 1 };
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Trace = trace with { Streams = [series with { Timeline = changed }] } }).Validate());
    }

    [TestMethod]
    public void AdjacentRangesDoNotCountBoundaryFrameTwiceAndRawPrefixIncludesItsEnd()
    {
        var frames = Enumerable.Range(1, 10).Select(i => new GameFrame(i * Stopwatch.Frequency, 1000, false)).ToArray();
        var series = new GameFrameSeries("owned.exe", 42, 1, frames, 0, 0, 0, 0)
        { RangeFrames = frames.Select((f, i) => new GamingTimedFrame(i + 1, f, false)).ToArray() };
        Assert.AreEqual(4, series.SelectRange(1, 5, 0)!.IntervalCount);
        Assert.AreEqual(5, series.SelectRange(5, 10, 0)!.IntervalCount);
        Assert.AreEqual(1, series.SelectRange(10, 11, 0)!.IntervalCount);
        Assert.AreEqual(6, series.SelectRange(5, 11, 0)!.IntervalCount);
        var prefix = series with { RangeFrames = series.RangeFrames.Take(5).ToArray() };
        var selected = prefix.SelectRange(1, 5, 0)!;
        Assert.IsTrue(selected.Calculate()!.HasPercentiles); Assert.AreEqual(4, selected.IntervalCount);
    }

    [TestMethod]
    public void RedirectedAndMissingBenchmarkFoldersFallBackWithoutThrowing()
    {
        Assert.IsFalse(GamingLabViewModel.IsAvailableBenchmarkFolder(@"\\example.invalid\benchmarks"));
        Assert.IsFalse(GamingLabViewModel.IsAvailableBenchmarkFolder(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
        Assert.IsTrue(GamingLabViewModel.IsAvailableBenchmarkFolder(Path.GetTempPath()));
    }

    [TestMethod]
    public async Task LosingSavedFileAfterAdmissionKeepsOriginalSessionsAndFlagsUnsavedData()
    {
        var directory = Directory.CreateTempSubdirectory("Nexalyt-Benchmark-").FullName;
        var archive = Path.Combine(directory, "owned.nxbench");
        var csv = Path.Combine(directory, "owned.csv");
        var model = new GamingLabViewModel();
        try
        {
            Assert.IsFalse(model.HasUnsavedSessions);
            await File.WriteAllTextAsync(csv, OwnedCsv(), TestContext.CancellationToken);
            await model.ImportAsync(csv);
            Assert.IsTrue(model.HasUnsavedSessions);
            await model.SaveSessionAsync(archive);
            for (var i = 0; i < 3; i++) { await model.ImportAsync(archive); }
            Assert.AreEqual(4, model.Sessions.Count);
            Assert.IsFalse(model.HasUnsavedSessions);
            var oldest = model.Sessions[^1];
            var selected = model.Session;
            // BeginAsync changes CanOperate after admission, before the new trace is read.
            model.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(model.CanOperate) && !model.CanOperate) { File.Delete(archive); }
            };
            await model.ImportAsync(csv);
            Assert.IsTrue(model.HasUnsavedSessions);
            Assert.AreEqual(4, model.Sessions.Count);
            Assert.AreSame(oldest, model.Sessions[^1]);
            Assert.AreSame(selected, model.Session);
            StringAssert.Contains(model.SessionStorage, "RAM");
        }
        finally
        {
            await model.CloseAsync();
            File.Delete(csv);
            File.Delete(archive);
            Directory.Delete(directory);
        }
    }

    [TestMethod]
    public async Task ExplicitFileDestinationsReloadAndSwapWithoutLosingTheOtherSide()
    {
        var directory = Directory.CreateTempSubdirectory("Nexalyt-Pair-").FullName;
        var files = Enumerable.Range(0, 5).Select(i => Path.Combine(directory, $"session{i}.nxbench")).ToArray();
        var model = new GamingLabViewModel();
        try
        {
            foreach (var path in files)
            {
                await using var stream = File.Create(path);
                await GamingBenchmarkArchive.WriteAsync(stream, Snapshot(), TestContext.CancellationToken);
            }
            await model.LoadTraceFolderAsync(directory);
            Assert.IsTrue(model.HasTraceFolder);
            model.SelectedTrace = model.FolderTraces[2];
            await model.RefreshFolderAsync();
            Assert.AreEqual(files[2], model.SelectedTrace?.Path);
            await model.ImportAsync(files[0], false);
            var original = model.Session;
            Assert.IsNotNull(original);
            Assert.IsNull(model.Comparison);
            await model.ImportAsync(files[1], true);
            var other = model.Comparison;
            Assert.IsNotNull(other);
            Assert.IsTrue(model.CanReloadA && model.CanReloadB);
            await model.ImportAsync(files[0], true);
            Assert.AreSame(other, model.Comparison);
            await model.ImportAsync(files[1], true);
            Assert.AreNotSame(other, model.Comparison);
            Assert.AreEqual(2, model.Sessions.Count);
            foreach (var path in files.Skip(2)) { await model.ImportAsync(path, true); }
            Assert.AreEqual(4, model.Sessions.Count);
            Assert.AreSame(original, model.Session);
            Assert.AreEqual(files[4], model.Comparison?.ReloadPath);
            model.SwapSessions();
            Assert.AreSame(original, model.Comparison);
            var selected = model.Session;
            await File.WriteAllTextAsync(files[4], "broken", TestContext.CancellationToken);
            await model.ImportAsync(files[4], false);
            Assert.AreSame(selected, model.Session);
            Assert.AreSame(original, model.Comparison);
            await model.ImportAsync(files[2], false);
            Assert.AreEqual(files[2], model.Session?.ReloadPath);
            Assert.AreSame(original, model.Comparison);
            Assert.AreEqual(4, model.Sessions.Count);
        }
        finally
        {
            await model.CloseAsync();
            foreach (var path in files) { File.Delete(path); }
            Directory.Delete(directory);
        }
    }

    [TestMethod]
    public async Task UnsavedFifthSessionNeedsSpecificConsentAndSavedOldestCanBeRestored()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Nexalyt-Gaming-Retention-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory); var csv = Path.Combine(directory, "owned.csv"); var archive = Path.Combine(directory, "owned.nxbench");
        await File.WriteAllTextAsync(csv, OwnedCsv(), TestContext.CancellationToken);
        var model = new GamingLabViewModel();
        try
        {
            for (var i = 0; i < 4; i++) { await model.ImportAsync(csv); }
            var first = model.Sessions[^1]; var current = model.Session;
            await model.ImportAsync(csv);
            Assert.AreEqual(4, model.Sessions.Count); Assert.AreSame(first, model.Sessions[^1]); Assert.AreSame(current, model.Session);
            model.ConfirmUnsavedEviction = old => { Assert.AreSame(first, old); return Task.FromResult(false); };
            await model.ImportAsync(csv); Assert.AreSame(first, model.Sessions[^1]);
            model.ConfirmUnsavedEviction = async old =>
            {
                Assert.AreSame(first, old); await model.SaveSessionAsync(archive, old);
                Assert.AreSame(current, model.Session, "Saving the old session must not switch the visible session or analysis range.");
                return old.SavedPath is not null;
            };
            await model.ImportAsync(csv); Assert.AreEqual(4, model.Sessions.Count); Assert.IsFalse(model.Sessions.Contains(first));
            Assert.IsTrue(File.Exists(archive));
            var reopened = new GamingLabViewModel();
            try { await reopened.ImportAsync(archive); Assert.AreEqual(first.Streams[0].Metrics!.AverageFps, reopened.Session!.Streams[0].Metrics!.AverageFps); }
            finally { await reopened.CloseAsync(); }
            var nextOldest = model.Sessions[^1]; model.ConfirmUnsavedEviction = old => { Assert.AreSame(nextOldest, old); return Task.FromResult(true); };
            await model.ImportAsync(csv); Assert.IsFalse(model.Sessions.Contains(nextOldest)); Assert.AreEqual(4, model.Sessions.Count);
            Assert.AreEqual(OwnedCsv(), await File.ReadAllTextAsync(csv, TestContext.CancellationToken));
        }
        finally
        {
            await model.CloseAsync();
            foreach (var file in new[] { csv, archive }) { if (File.Exists(file)) { File.Delete(file); } }
            Directory.Delete(directory);
        }
    }

    [TestMethod]
    public async Task ConsistentChecksumDoesNotAuthorizeInconsistentImportedStatistics()
    {
        var snapshot = Snapshot(); var series = snapshot.Trace.Streams[0];
        snapshot = snapshot with { Trace = snapshot.Trace with { Streams = [series with { Summary = series.Calculate()! }] } };
        using var bytes = new MemoryStream(); await GamingBenchmarkArchive.WriteAsync(bytes, snapshot, TestContext.CancellationToken);
        var magic = System.Text.Encoding.ASCII.GetBytes("NEXALYT-BENCH/1\n");
        var json = System.Text.Json.Nodes.JsonNode.Parse(bytes.ToArray().AsSpan(magic.Length + 32))!;
        json["Trace"]!["Streams"]![0]!["Summary"]!["AverageFps"] = 9999;
        var payload = System.Text.Encoding.UTF8.GetBytes(json.ToJsonString());
        using var forged = new MemoryStream(); forged.Write(magic); forged.Write(System.Security.Cryptography.SHA256.HashData(payload)); forged.Write(payload);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => GamingBenchmarkArchive.ReadAsync(forged, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task LegacyGpuSamplesRemainUnattributedAndApproximationCannotHideLoss()
    {
        var original = Snapshot();
        var legacy = original with { Hardware = [original.Hardware[0] with { GpuIdentityVerified = false }] };
        using var bytes = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(bytes, legacy);
        var loaded = await GamingBenchmarkArchive.ReadAsync(bytes);
        Assert.AreEqual(78d, loaded.Hardware[0].Gpu, "Raw stored evidence is preserved on disk.");
        Assert.IsNull(loaded.ToSession("legacy").Hardware.Timeline[0].Gpu, "Unknown attribution is not silently upgraded.");
        Assert.AreEqual(78d, GamingBenchmarkFile.From(loaded.ToSession("legacy")).Hardware[0].Gpu, "Re-export preserves original source evidence, not just its qualified view.");
        var series = original.Trace.Streams[0];
        var approximate = series with { Summary = series.Calculate()! with { PercentilesAreApproximate = true } };
        var loss = (original with { Trace = original.Trace with { Streams = [approximate], EventsLost = 5 } }).ToSession("loss");
        var model = new GamingLabViewModel { Session = loss, Comparison = original.ToSession("reference") };
        StringAssert.Contains(model.ComparisonSummary, "thiếu dữ liệu");
        StringAssert.Contains(model.ComparisonSummary, "xấp xỉ");
        Assert.IsTrue(model.ComparisonRows.All(row => row.Delta == "—"));
    }

    [TestMethod]
    public void SensorContextRejectsNonFiniteOutOfRangeAndUnorderedArchives()
    {
        var snapshot = Snapshot(); var point = snapshot.Hardware[0];
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Hardware = [point with { Cpu = 101 }] }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Hardware = [point with { CpuEffectiveMhz = double.NaN }] }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Hardware = [point, point] }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Hardware = [null!] }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Processes = [snapshot.Processes[0], snapshot.Processes[0]] }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Processes = [new(2, [new("fixture", 1, 12, 150, 1)])] }).Validate());
    }

    [TestMethod]
    public async Task TwoGameplayRangesRemainIndependentAndDoNotClaimPerformanceImprovement()
    {
        const string header = "Application,ProcessID,SwapChainAddress,CPUStartQPC,FrameTime,FrameType,DisplayedTime,EtwEventsLost\n";
        var start = Stopwatch.Frequency;
        using var reader = new StringReader(header + string.Join('\n', Enumerable.Range(1, 2401).Select(i =>
            $"game.exe,42,0xA,{start + i * Stopwatch.Frequency / 60},16.667,Application,1,0")));
        var trace = (await GamingTraceReader.ReadAsync(reader, 42, null, TestContext.CancellationToken, start)) with
        { EventsLost = 0, BuffersLost = 0, OverflowedPresents = 0 };
        var series = trace.Streams[0]; var stream = new GamingStreamView(series, series.Calculate(), false);
        var points = Enumerable.Range(0, 40).Select(i => new GamingHardwarePoint(i, i, 45, null, null, null, null, null)).ToArray();
        var session = new GamingSessionView("game.exe", "fixture", trace, [stream], new(points.Length, 20, 45, null) { Timeline = points }, DateTimeOffset.UtcNow)
        { CaptureStart = start, DurationSeconds = 40 };
        var reference = session with { Name = "reference" };
        var mixed = new GamingLabViewModel { Session = session,
            Comparison = reference with { Trace = trace with { GpuTrackingRequested = true } } };
        StringAssert.Contains(mixed.ComparisonAssessment, "Khác chế độ GPU");
        Assert.IsNull(mixed.ChartReference);
        StringAssert.Contains(mixed.Pair!.Title, "Chỉ tham khảo");
        Assert.IsNull(mixed.ResourceComparison);
        StringAssert.Contains(mixed.ComparisonAssessment, "tắt / bật");
        StringAssert.Contains(mixed.ComparisonCaption, "tham khảo");
        Assert.IsTrue(mixed.ComparisonRows.All(row => row.Trend == 0 && row.Direction == 0 && row.Delta != "—"));
        mixed.ComparisonConditionsConfirmed = true;
        Assert.IsTrue(mixed.Pair.Rows.All(row => row.Direction == 0));
        var missing = stream with { UnlocatedLoss = true };
        mixed.Comparison = reference with { Streams = [missing] };
        Assert.IsNull(mixed.Pair!.Evidence);
        Assert.IsTrue(mixed.ComparisonRows.All(row => row.Delta == "—"));
        Assert.IsFalse(mixed.ComparisonSummary.Contains("FPS chênh", StringComparison.Ordinal));
        var model = new GamingLabViewModel { Session = session, Comparison = reference };
        Assert.IsNull(model.SetComparisonScopes(5, 25, 10, 30));
        Assert.AreEqual(5d, model.AnalysisStream!.Stream.AnalysisStartSeconds);
        Assert.AreEqual(10d, model.ComparisonAnalysisStream!.Stream.AnalysisStartSeconds);
        Assert.AreEqual(-5d, model.ComparisonTimeOffset);
        model.SwapSessions();
        Assert.AreEqual(5d, model.ComparisonTimeOffset);
        Assert.AreEqual(10d, model.AnalysisStream!.Stream.AnalysisStartSeconds);
        Assert.AreEqual(5d, model.ComparisonAnalysisStream!.Stream.AnalysisStartSeconds);
        model.SwapSessions();
        Assert.AreEqual(10d, model.ResourceComparison!.Timeline[0].Seconds);
        Assert.AreSame(session, model.Session); Assert.AreSame(reference, model.Comparison);
        StringAssert.Contains(model.ComparisonAssessment, "Chưa xác nhận");
        var rangeNotifications = 0;
        model.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(GamingLabViewModel.ComparisonAnalysisStream)) { rangeNotifications++; } };
        model.ComparisonConditionsConfirmed = true;
        Assert.AreEqual(0, rangeNotifications, "Confirming conditions must not reset draft range inputs through a fake scope-change notification.");
        StringAssert.Contains(model.ComparisonAssessment, "chưa chứng minh");
        Assert.IsTrue(model.ComparisonRows.All(row => row.Direction == 0));
        var selection = model.AnalysisStream;
        Assert.IsNotNull(model.SetComparisonScopes(1, 5, 80, 90));
        Assert.AreSame(selection, model.AnalysisStream, "Invalid reference must not partially apply the current range.");
        Assert.IsNull(model.SetComparisonRange(10, 35));
        Assert.IsFalse(model.ComparisonConditionsConfirmed);
        model.ComparisonConditionsConfirmed = true;
        StringAssert.Contains(model.ComparisonAssessment, "Thời lượng");
        StringAssert.Contains(model.ComparisonRows[3].Delta, "lần/phút");
        model.ClearAnalysisRange(); Assert.AreSame(stream, model.AnalysisStream);
        Assert.AreEqual(10d, model.ComparisonAnalysisStream.Stream.AnalysisStartSeconds);
        model.ClearComparisonRange(); Assert.AreSame(stream, model.ComparisonAnalysisStream);
        Assert.AreEqual("0 lần", model.ComparisonRows[3].Delta);
        model.Comparison = reference with { Trace = trace with { OverflowedPresents = null } };
        StringAssert.Contains(model.ComparisonAssessment, "Thiếu bộ đếm");
        model.Comparison = reference with { Trace = trace with { EventsLost = 2 } };
        Assert.IsNull(model.ChartReference); Assert.IsTrue(model.ComparisonRows.All(row => row.Delta == "—"));
        await model.CloseAsync(); Assert.IsNotNull(model.SetComparisonRange(1, 3));
    }

    [TestMethod]
    public async Task LateRangesKeepMissingPercentilesInsteadOfComparingZeroP99()
    {
        const string header = "Application,ProcessID,SwapChainAddress,CPUStartQPC,FrameTime,FrameType,DisplayedTime,EtwEventsLost\n";
        using var reader = new StringReader(header + string.Join('\n', Enumerable.Range(1, 140001).Select(i =>
            $"game.exe,42,0xA,{i},0.5,Application,1,0")));
        var trace = (await GamingTraceReader.ReadAsync(reader, 42, null, TestContext.CancellationToken)) with
        { EventsLost = 0, BuffersLost = 0, OverflowedPresents = 0 };
        var series = trace.Streams[0]; var stream = new GamingStreamView(series, series.Calculate(), false);
        var session = new GamingSessionView("game.exe", "fixture", trace, [stream], new(0, null, null, null), DateTimeOffset.UtcNow);
        var model = new GamingLabViewModel { Session = session, Comparison = session with { Name = "reference" } };
        Assert.IsNull(model.SetComparisonScopes(66, 69, 10, 13));
        Assert.IsFalse(model.AnalysisStream!.Metrics!.HasPercentiles);
        Assert.AreEqual("N/A", model.ComparisonRows[2].Current);
        Assert.AreEqual("—", model.ComparisonRows[2].Delta);
        StringAssert.Contains(model.ComparisonSummary, "Không có phân vị");
        Assert.IsGreaterThan(0d, model.AnalysisStream.Metrics.AverageFps);
        await model.CloseAsync();
    }

    [TestMethod]
    public void CaptureClockRejectsMissingLateOrJumpedWallClockAnchors()
    {
        var utc = DateTimeOffset.UtcNow;
        var start = Stopwatch.Frequency;
        var clock = (Qpc: start, Utc: utc, Error: .25);
        var mapped = GamingLabViewModel.MapCaptureClock(start, clock, start + 10 * Stopwatch.Frequency, utc.AddSeconds(10));
        Assert.AreEqual(utc, mapped.Utc); Assert.AreEqual(1.25, mapped.Error);
        Assert.IsNull(GamingLabViewModel.MapCaptureClock(start, null, start, utc).Utc);
        Assert.IsNull(GamingLabViewModel.MapCaptureClock(start, clock, start + 10 * Stopwatch.Frequency, utc.AddSeconds(15)).Utc);
        Assert.IsNull(GamingLabViewModel.MapCaptureClock(start, (start + Stopwatch.Frequency, utc, .25), start + 2 * Stopwatch.Frequency, utc.AddSeconds(1)).Utc);
    }

    [TestMethod]
    public async Task VersionTwoKeepsOptionalClockAndLegacyArchivesHaveNoInferredClock()
    {
        var snapshot = Snapshot();
        Assert.IsNull(snapshot.ToSession("legacy").CaptureStartUtc);
        var upgraded = snapshot with { Schema = 2, CaptureStartUtc = DateTimeOffset.UtcNow.AddSeconds(-20), ClockUncertaintySeconds = 1.25 };
        using var bytes = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(bytes, upgraded);
        var reopened = (await GamingBenchmarkArchive.ReadAsync(bytes)).ToSession("new");
        Assert.AreEqual(upgraded.CaptureStartUtc, reopened.CaptureStartUtc);
        Assert.AreEqual(1.25, reopened.ClockUncertaintySeconds);
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { CaptureStartUtc = DateTimeOffset.UtcNow, ClockUncertaintySeconds = 1 }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (upgraded with { ClockUncertaintySeconds = double.NaN }).Validate());
    }

    [TestMethod]
    public async Task RoundTripKeepsMetricsSensorsProcessesAndUnknownLoss()
    {
        var snapshot = Snapshot();
        using var bytes = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(bytes, snapshot);
        var loaded = await GamingBenchmarkArchive.ReadAsync(bytes);
        var session = loaded.ToSession("saved.nxbench");
        var expected = snapshot.Trace.Streams[0].Calculate()!;
        var measured = session.Streams[0].Metrics!;
        Assert.AreEqual(expected.AverageFps, measured.AverageFps);
        Assert.AreEqual(expected.OnePercentLow, measured.OnePercentLow);
        Assert.AreEqual(expected.P99Milliseconds, measured.P99Milliseconds);
        Assert.AreEqual(expected.StutterCandidates, measured.StutterCandidates);
        CollectionAssert.AreEqual(snapshot.Trace.Streams[0].Frames, session.Trace.Streams[0].Frames);
        Assert.AreEqual(snapshot.Hardware[0], session.Hardware.Timeline[0]);
        Assert.AreEqual(snapshot.Processes[0].Rows[0], session.Processes[0].Rows[0]);
        Assert.IsNull(session.Trace.OverflowedPresents);
        Assert.IsTrue(session.Trace.HasPreStopEtwSnapshot);
        Assert.AreEqual(snapshot.CaptureStart, session.CaptureStart);
        Assert.AreEqual(snapshot.DurationSeconds, session.DurationSeconds);
    }

    [TestMethod]
    public async Task SharedHardwareClockPowerCapacityAndIoSurviveArchiveAndAnalysis()
    {
        var original = Snapshot();
        var point = original.Hardware[0] with { Seconds = 12.5, RamUsed = 12, RamTotal = 32, VramUsed = 5, VramTotal = 8,
            CpuEffectiveMhz = 2300, CpuReportedMhz = 3900, GpuClockMhz = 1450, IntelOffset = .25,
            DiskReadBytesPerSecond = 10000000, DiskWriteBytesPerSecond = 2000000 };
        using var bytes = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(bytes, original with { Hardware = [point] }, TestContext.CancellationToken);
        var loaded = await GamingBenchmarkArchive.ReadAsync(bytes, TestContext.CancellationToken);
        var session = loaded.ToSession("owned hardware");
        Assert.AreEqual(point, session.Hardware.Timeline[0], "All admitted per-point fields must survive save/reopen, not just the display summary.");
        var evidence = GamingDiagnosis.Evidence(session, session.Streams[0]);
        foreach (var field in new[] { "mean_cpu_effective_mhz=2300.00", "mean_cpu_reported_mhz=3900.00", "mean_gpu_source_mhz=1450.00",
            "mean_ram_used_GiB=12.00", "mean_vram_used_GiB=5.00", "mean_system_disk_read_Bps=10000000.00", "mean_system_disk_write_Bps=2000000.00",
            "throttling_flags=not_collected", "gpu_effective_clock=not_collected" })
        { StringAssert.Contains(evidence, field); }
    }

    [TestMethod]
    public async Task ChangedAndTruncatedFilesAreRejected()
    {
        using var original = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(original, Snapshot());
        var data = original.ToArray();
        data[^10] ^= 1;
        using var changed = new MemoryStream(data);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => GamingBenchmarkArchive.ReadAsync(changed));
        using var truncated = new MemoryStream(data[..^8]);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => GamingBenchmarkArchive.ReadAsync(truncated));
    }

    [TestMethod]
    public async Task UnknownSchemaAndNonFiniteSensorTimesAreRejectedBeforeWriting()
    {
        using var bytes = new MemoryStream();
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => GamingBenchmarkArchive.WriteAsync(bytes, Snapshot() with { Schema = 99 }));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => GamingBenchmarkArchive.WriteAsync(bytes, Snapshot() with { Hardware = [new(double.NaN, null, null, null, null, null, null, null)] }));
        Assert.AreEqual(0, bytes.Length);
    }

    [TestMethod]
    public async Task FileSaveReopenAndDuplicateNamePreserveOriginal()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Nexalyt-Benchmark-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "session.nxbench");
        var model = new GamingLabViewModel { Session = Snapshot().ToSession("capture") };
        await model.SaveSessionAsync(path);
        Assert.IsTrue(File.Exists(path), model.Status);
        var original = await File.ReadAllBytesAsync(path);
        await model.SaveSessionAsync(path);
        CollectionAssert.AreEqual(original, await File.ReadAllBytesAsync(path));
        var reopened = new GamingLabViewModel();
        await reopened.ImportAsync(path);
        Assert.IsNotNull(reopened.Session, reopened.Status);
        Assert.AreEqual(model.Session.Streams[0].Metrics?.AverageFps, reopened.Session.Streams[0].Metrics?.AverageFps);
        Assert.AreEqual(1, reopened.Session.Hardware.Count);
        Assert.AreEqual(path, reopened.Session.SavedPath);
        File.Delete(path);
        Directory.Delete(directory);
    }

    [TestMethod]
    public void LongManualSensorSnapshotsStayBoundedAndSpanTheSession()
    {
        var samples = new List<int>();
        var stride = 1;
        for (var second = 0; second < 86400; second++)
        {
            if (second % stride != 0) { continue; }
            GamingLabViewModel.CompactSamples(samples, 3602, ref stride);
            samples.Add(second);
            Assert.IsLessThanOrEqualTo(3602, samples.Count);
        }
        Assert.AreEqual(0, samples[0]);
        Assert.IsGreaterThan(86000, samples[^1]);
        Assert.IsGreaterThan(1, stride);
    }

    [TestMethod]
    public void ManualDurationIsExplicitAndRetainsBoundedSensorSamples()
    {
        Assert.IsTrue(GamingCapture.IsValidDuration(0));
        var model = new GamingLabViewModel { CaptureDuration = 0 };
        Assert.AreEqual("Dừng thủ công", model.DurationLabel);
    }

    public TestContext TestContext { get; set; } = null!;
}

using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class PdhReaderTests
{
    [TestMethod]
    public void OverviewWildcardArrayKeepsMeasuredZeroAndUsesBusiestEngineWithoutSumming()
    {
        const ulong address = 0x100000;
        var buffer = new byte[640];
        WriteItem(0, 96, "pid_120_luid_0x0_0x12_phys_0_eng_0_engtype_3D", 0, 30);
        WriteItem(1, 224, "pid_120_luid_0x0_0x14_phys_0_eng_1_engtype_3D", 1, 52);
        WriteItem(2, 352, "pid_345_luid_0x0_0x12_phys_0_eng_0_engtype_3D", 0, 0);
        WriteItem(3, 480, "pid_999_luid_0x0_0x12_phys_0_eng_0_engtype_3D", 2, 11);
        var adapters = new Dictionary<int, HashSet<ulong>?>();
        Assert.IsTrue(OverviewPdhReader.TryReadGpuPeaks(buffer, 4, address, out var values, processAdapters: adapters));
        CollectionAssert.AreEquivalent(new ulong[] { 0x12, 0x14 }, adapters[120]!.ToArray());
        Assert.IsFalse(adapters.ContainsKey(345), "Zero utilization does not identify the active adapter.");
        Assert.IsNull(adapters[999]);
        WriteItem(1, 224, "pid_120_luid_0x0_0x12_phys_0_eng_1_engtype_3D", 1, 52);
        adapters.Clear();
        Assert.IsTrue(OverviewPdhReader.TryReadGpuPeaks(buffer, 4, address, out _, processAdapters: adapters));
        CollectionAssert.AreEqual(new ulong[] { 0x12 }, adapters[120]!.ToArray());
        Assert.AreEqual(52d, values[120]);
        Assert.AreEqual(0d, values[345]);
        Assert.IsNull(values[999]);
        Assert.IsFalse(OverviewPdhReader.TryReadGpuPeaks(buffer, 2049, address, out _));
        BinaryPrimitives.WriteUInt64LittleEndian(buffer, address - 1);
        Assert.IsFalse(OverviewPdhReader.TryReadGpuPeaks(buffer, 4, address, out _));

        void WriteItem(int index, int offset, string name, uint status, double value)
        {
            var item = buffer.AsSpan(index * 24, 24);
            BinaryPrimitives.WriteUInt64LittleEndian(item, address + (uint)offset);
            BinaryPrimitives.WriteUInt32LittleEndian(item[8..], status);
            BinaryPrimitives.WriteDoubleLittleEndian(item[16..], value);
            Encoding.Unicode.GetBytes(name + "\0", buffer.AsSpan(offset));
        }
    }
    [TestMethod]
    public void HybridRenderingMappingDoesNotConfuseTheDisplayCopyEngine()
    {
        const ulong address = 0x100000;
        var buffer = new byte[768];
        void Item(int index, int offset, string name)
        {
            var item = buffer.AsSpan(index * 24, 24);
            BinaryPrimitives.WriteUInt64LittleEndian(item, address + (uint)offset);
            BinaryPrimitives.WriteDoubleLittleEndian(item[16..], 20);
            Encoding.Unicode.GetBytes(name + "\0", buffer.AsSpan(offset));
        }
        Item(0, 64, "pid_42_luid_0x00000000_0x00000012_phys_0_eng_0_engtype_3d");
        Item(1, 256, "pid_42_luid_0x0_0x14_phys_0_eng_1_engtype_Copy");
        var mapping = new Dictionary<int, HashSet<ulong>?>();
        Assert.IsTrue(OverviewPdhReader.TryReadGpuPeaks(buffer, 2, address, out _, processAdapters: mapping));
        CollectionAssert.AreEqual(new ulong[] { 0x12 }, mapping[42]!.ToArray());
        Item(1, 256, "pid_42_luid_0x0_0x14_phys_0_eng_1_engtype_3D");
        mapping.Clear();
        Assert.IsTrue(OverviewPdhReader.TryReadGpuPeaks(buffer, 2, address, out _, processAdapters: mapping));
        CollectionAssert.AreEquivalent(new ulong[] { 0x12, 0x14 }, mapping[42]!.ToArray());
    }

    [TestMethod]
    [DataRow("0x0_0x12_phys_0_eng_0_engtype_Copy", "Copy")]
    [DataRow("0x0_0x12_phys_0_eng_0", "Copy")]
    [DataRow("0x0_0x12_phys_1_eng_0_engtype_3D", "Copy")]
    [DataRow("0x0_0xZZ_phys_0_eng_0_engtype_3D", "3D")]
    [DataRow("0x0_0x12_phys_0_eng_bad_engtype_3D", "3D")]
    public void MissingRenderIdentityPreservesProcessPeak(string first, string secondEngine)
    {
        const ulong address = 0x100000;
        var buffer = new byte[512];
        void Item(int index, int offset, string name, double load)
        {
            var item = buffer.AsSpan(index * 24, 24);
            BinaryPrimitives.WriteUInt64LittleEndian(item, address + (uint)offset);
            BinaryPrimitives.WriteDoubleLittleEndian(item[16..], load);
            Encoding.Unicode.GetBytes(name + "\0", buffer.AsSpan(offset));
        }
        Item(0, 64, "pid_42_luid_" + first, 31);
        Item(1, 256, "pid_42_luid_0x0_0x12_phys_0_eng_1_engtype_" + secondEngine, 72);
        var mapping = new Dictionary<int, HashSet<ulong>?>();
        Assert.IsTrue(OverviewPdhReader.TryReadGpuPeaks(buffer, 2, address, out var peaks, processAdapters: mapping));
        Assert.IsNull(mapping.GetValueOrDefault(42));
        Assert.AreEqual(72d, peaks[42]);
    }

    [TestMethod]
    [DataRow("0,17", true, 0, 17, false)]
    [DataRow("1,3", true, 1, 3, false)]
    [DataRow("_Total", true, 0, 0, true)]
    [DataRow("2,_Total", true, 2, 0, true)]
    [DataRow("0,64", false, 0, 64, false)]
    public void LogicalCpuCounterPreservesProcessorGroup(string instance, bool valid, int group, int processor, bool aggregate)
    {
        Assert.AreEqual(valid, OverviewPdhReader.TryLogicalProcessor(instance, out var actualGroup, out var actualProcessor, out var actualAggregate));
        Assert.AreEqual(group, actualGroup);
        Assert.AreEqual(processor, actualProcessor);
        Assert.AreEqual(aggregate, actualAggregate);
    }

    [TestMethod]
    public void AdapterGpuPdhCorrelatesWindowsLuidAndRejectsAmbiguity()
    {
        Assert.IsTrue(OverviewPdhReader.TryReadAdapter("luid_0x00000004_0x0000192a_phys_0_eng_1_engtype_3D", out var id, out var suffix));
        Assert.AreEqual(0x000000040000192Aul, id);
        Assert.IsTrue(suffix.SequenceEqual("_eng_1_engtype_3D"));
        Assert.IsFalse(OverviewPdhReader.TryReadAdapter("luid_0x0_0x192a_phys_01", out _, out _));

        var engines = new Dictionary<(ulong, int), double?> { [(id, 1)] = 44, [(id, 2)] = 20, [(2, 1)] = 90 };
        Assert.AreEqual(44d, OverviewPdhReader.ReadAdapterEnginePeak(engines, id));
        Assert.IsNull(OverviewPdhReader.ReadAdapterEnginePeak(engines, 3));
        engines[(id, 3)] = 101;
        Assert.IsNull(OverviewPdhReader.ReadAdapterEnginePeak(engines, id));
    }

    [TestMethod]
    [DataRow("template")]
    [DataRow("both")]
    [DataRow("case")]
    [DataRow("prefixed-machine")]
    [DataRow("machine-unqualified")]
    [DataRow("machine-unqualified-both")]
    public void LocalCounterMetadataNeverBecomesARemoteApiPath(string mode)
    {
        var api = new FakeApi { Qualification = mode }; var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.DiskReadWrite);
        Assert.HasCount(2, reader.Read(default).Readings);
        clock.Advance(1); var current = reader.Read(default);
        Assert.HasCount(2, current.Readings);
        Assert.IsTrue(current.Readings.All(item => item.Measurement.Quality == MeasurementQuality.Measured && item.Measurement.Value == 0));
        Assert.AreEqual(0, api.QualifiedApiInputs); Assert.AreEqual(0, api.GpuCalls);
        Assert.AreEqual(1, api.Opens); Assert.AreEqual(2, api.Adds);
        Assert.IsFalse(JsonSerializer.Serialize(current).Contains("SuppliedHost", StringComparison.OrdinalIgnoreCase));
        reader.Dispose(); Assert.AreEqual(1, api.Closes); Assert.IsFalse(reader.CleanupPending);
    }

    [TestMethod]
    [DataRow("missing-machine", "PdhMachinePathMismatch")]
    [DataRow("mismatch-template", "PdhMachinePathMismatch")]
    [DataRow("foreign-expansion", "PdhMachinePathMismatch")]
    [DataRow("prefix-extension", "PdhMachinePathMismatch")]
    [DataRow("unanchored-expansion", "PdhMachinePathMismatch")]
    [DataRow("machine-pointer", "PdhInfoPointerInvalid")]
    [DataRow("machine-control", "PdhMachineNameInvalid")]
    [DataRow("machine-empty", "PdhMachineNameEmpty")]
    [DataRow("machine-long", "PdhMachineNameInvalid")]
    [DataRow("machine-unqualified-foreign", "PdhMachinePathMismatch")]
    public void UnanchoredOrContradictoryQualifiedMetadataFailsClosed(string mode, string reason)
    {
        var api = new FakeApi { Qualification = mode };
        using var reader = new PdhReader(api, new Clock(), PdhChannels.DiskReadWrite);
        var snapshot = reader.Read(default);
        Assert.HasCount(0, snapshot.Readings); Assert.AreEqual(reason, snapshot.Channels[1].Reason);
        Assert.AreEqual(0, api.QualifiedApiInputs); Assert.AreEqual(0, api.Collects);
        Assert.AreEqual(1, api.Closes); Assert.IsFalse(reader.CleanupPending);
        Assert.AreEqual(reason, reader.Capture(Guid.NewGuid(), "fixture/path", 1, default).Reason); Assert.AreEqual(1, api.Opens);
    }

    [TestMethod]
    public void ConstructionWarmupCadenceZeroAndReadOnlySnapshotsUseOnlyFakeApi()
    {
        var api = new FakeApi(); var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuAndDiskReadWrite);
        Assert.AreEqual(0, api.Opens);
        var warmup = reader.Read(default);
        Assert.IsTrue(warmup.Readings.All(item => item.Measurement.Value is null && item.Measurement.Reason == "PdhWarmup"));
        Assert.AreEqual(3, reader.CounterCount); Assert.AreEqual(1, api.Collects); Assert.AreEqual(0, api.ValueCalls);
        clock.Advance(.5);
        Assert.IsTrue(reader.Read(default).Readings.All(item => item.Measurement.Reason == "PdhIntervalTooShort"));
        Assert.AreEqual(1, api.Collects);
        clock.Advance(.5);
        var current = reader.Read(default);
        Assert.HasCount(3, current.Readings); Assert.HasCount(3, current.Channels);
        Assert.IsTrue(current.Readings.All(item => item.Measurement.Value == 0 && item.Measurement.Quality == MeasurementQuality.Measured));
        Assert.AreEqual(current.Readings[1].Alias, current.Readings[2].Alias);
        Assert.AreEqual("B/s", current.Readings[1].Measurement.Unit); Assert.AreEqual("%", current.Readings[0].Measurement.Unit);
        Assert.IsTrue(current.CaptureCompleted >= current.CaptureStarted); Assert.AreEqual(clock.TimestampFrequency, current.TimestampFrequency);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<PdhCounterReading>)current.Readings).Clear());
        var serialized = JsonSerializer.Serialize(current);
        Assert.IsFalse(serialized.Contains("pid_", StringComparison.Ordinal)); Assert.IsFalse(serialized.Contains("PrivateVolume", StringComparison.Ordinal));
        Assert.IsFalse(serialized.Contains("Motor", StringComparison.Ordinal)); Assert.IsTrue(serialized.Contains("engine-instance-", StringComparison.Ordinal));
        Assert.IsTrue(api.Buffers.All(buffer => ReferenceEquals(buffer, api.Buffers[0])));
        Assert.IsTrue(api.Buffers.All(buffer => buffer.Length == PdhReader.MaximumBufferBytes));
        clock.Advance(6); Assert.IsTrue(reader.Read(default).Readings.All(item => item.Measurement.Reason == "PdhWarmup"));
        Assert.AreEqual(3, api.ValueCalls);
    }

    [TestMethod]
    public void RepeatedManagedReadsKeepCounterAndQueryCountsBoundedAndOldSnapshotsImmutable()
    {
        var api = new FakeApi(); var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuAndDiskReadWrite);
        var old = reader.Read(default); var adds = api.Adds;
        for (var i = 0; i < 200; i++)
        {
            clock.Advance(1); api.NumericValue = i;
            var snapshot = reader.Read(default);
            Assert.AreEqual(3, reader.CounterCount);
            Assert.AreEqual(3, snapshot.Readings.Count); // GPU >100 becomes unavailable,not clamped or re-registered.
        }
        Assert.AreEqual(1, api.Opens); Assert.AreEqual(adds, api.Adds);
        Assert.AreEqual(3, api.TemplateRemovals); Assert.IsTrue(old.Readings.All(item => item.Measurement.Value is null));
        reader.Dispose(); Assert.IsFalse(reader.CleanupPending); Assert.AreEqual(1, api.Closes);
        Assert.AreEqual(0, reader.CounterCount);
        Assert.AreEqual("PdhSessionRetired", reader.Read(default).Channels[0].Reason);
        Assert.AreEqual(1, api.Opens);
    }

    [TestMethod]
    public void AbsentGpuCategoryAndTotalDiskAreNotFabricatedOrDoubleCounted()
    {
        var api = new FakeApi { MissingGpu = true, IncludeTotal = true }; var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuAndDiskReadWrite);
        var first = reader.Read(default);
        Assert.AreEqual("PdhCounterUnavailable", first.Channels[0].Reason); Assert.HasCount(2, first.Readings);
        clock.Advance(1); var second = reader.Read(default);
        Assert.IsTrue(second.Readings.All(item => item.Kind != PdhMetricKind.GpuEngineInstance));
        Assert.AreEqual(2, api.Adds);
    }

    [TestMethod]
    [DataRow(177)]
    [DataRow(257)]
    public void EngineInstanceOverflowDropsWholeEngineChannelButPreservesDiskAndMemory(int engines)
    {
        var api = new FakeApi { GpuInstances = engines }; var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuMemoryAndDiskReadWrite);
        var initial = reader.Read(default);
        Assert.AreEqual("PdhGpuEngineLimit", initial.Channels[0].Reason); Assert.HasCount(4, initial.Readings);
        Assert.IsTrue(initial.Readings.All(r => r.Kind != PdhMetricKind.GpuEngineInstance));
        clock.Advance(1); var current = reader.Capture(Guid.NewGuid(), "fixture/overflow", 1, default);
        Assert.AreEqual("PdhGpuEngineLimit", current.Reason); Assert.HasCount(4, current.Readings);
        Assert.AreEqual(MeasurementQuality.Measured, current.SourceQuality);
        Assert.IsTrue(current.Readings.All(r => r.Measurement.Quality == MeasurementQuality.Measured));
        Assert.AreEqual(4, reader.CounterCount); Assert.IsTrue(api.PeakHandles <= PdhReader.MaximumCounters);
        Assert.AreEqual(0, api.Closes); reader.Dispose(); Assert.AreEqual(0, api.ActiveHandles);
    }

    [TestMethod]
    public void EmptyCatalogRetiresWithoutCollectOrAutoDiscoveryRetry()
    {
        var api = new FakeApi { MissingAll = true };
        using var reader = new PdhReader(api, new Clock(), PdhChannels.GpuAndDiskReadWrite);
        var result = reader.Read(default);
        Assert.IsTrue(result.Channels.All(channel => channel.Reason == "PdhCounterUnavailable"));
        Assert.AreEqual(0, api.Collects); Assert.AreEqual(1, api.Closes); Assert.IsFalse(reader.CleanupPending);
        _ = reader.Read(default); Assert.AreEqual(1, api.Opens);
    }

    [TestMethod]
    [DataRow("info-size", "PdhInfoSizeInvalid")]
    [DataRow("expand-size", "PdhExpansionSizeInvalid")]
    [DataRow("info-churn", "PdhBufferChanged")]
    [DataRow("expand-churn", "PdhBufferChanged")]
    [DataRow("bad-pointer", "PdhInfoPointerInvalid")]
    [DataRow("remote", "PdhMachinePathMismatch")]
    [DataRow("wrong-path", "PdhExpandedPathMismatch")]
    [DataRow("template-wildcard", "PdhTemplateWildcardInvalid")]
    [DataRow("instance-syntax", "PdhInstanceNameInvalid")]
    [DataRow("duplicate", "PdhDuplicateInstance")]
    [DataRow("unterminated", "PdhStringUnterminated")]
    [DataRow("multi-tail", "PdhMultiStringInvalid")]
    [DataRow("disk-limit", "PdhDiskLimit")]
    [DataRow("add", "PdhCounterAddFailed")]
    [DataRow("remove", "PdhCounterRemoveFailed")]
    public void InitializationFaultsReleaseWholeQueryWithoutPartialValuesOrUnboundedRetries(string mode, string reason)
    {
        var api = new FakeApi { Fault = mode };
        using var reader = new PdhReader(api, new Clock(), PdhChannels.GpuAndDiskReadWrite);
        var result = reader.Read(default);
        Assert.AreEqual(reason, result.Channels[0].Reason);
        Assert.HasCount(0, result.Readings); Assert.AreEqual(1, api.Closes); Assert.IsFalse(reader.CleanupPending);
        Assert.IsTrue(api.InfoProbes <= 6); Assert.IsTrue(api.ExpandProbes <= 6);
        Assert.IsTrue(api.Adds <= PdhReader.MaximumCounters);
        Assert.AreEqual(reason, reader.Capture(Guid.NewGuid(), "fixture/path", 1, default).Reason);
        Assert.AreEqual(1, api.Opens); Assert.AreEqual(1, api.Closes);
    }

    [TestMethod]
    public void OneChangedFillRestartsSizingFromZeroAndThenSucceeds()
    {
        var api = new FakeApi { ChangeInfoOnce = true, ChangeExpansionOnce = true };
        using var reader = new PdhReader(api, new Clock(), PdhChannels.GpuAndDiskReadWrite);
        var result = reader.Read(default);
        Assert.HasCount(3, result.Readings);
        Assert.AreEqual(4, api.InfoProbes); Assert.AreEqual(4, api.ExpandProbes);
        Assert.AreEqual(0, api.Closes);
    }

    [TestMethod]
    [DataRow("info-grow")]
    [DataRow("expand-grow")]
    public void DocumentedInvalidArgumentOnFillRecoversOnlyWithLargerFreshProbe(string fault)
    {
        var api = new FakeApi { SizingFault = fault }; var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.DiskReadWrite);
        var first = reader.Read(default);
        Assert.HasCount(2, first.Readings); Assert.AreEqual(0, api.GpuCalls); Assert.AreEqual(1, api.Opens);
        Assert.AreEqual(fault == "info-grow" ? 3 : 2, api.InfoProbes);
        Assert.AreEqual(fault == "expand-grow" ? 3 : 2, api.ExpandProbes);
        Assert.IsTrue(api.Buffers.All(buffer => ReferenceEquals(buffer, api.Buffers[0]) && buffer.Length == PdhReader.MaximumBufferBytes));
        clock.Advance(1); var second = reader.Read(default);
        Assert.IsTrue(second.Readings.All(item => item.Measurement.Quality == MeasurementQuality.Measured && item.Measurement.Value == 0));
        reader.Dispose(); Assert.AreEqual(1, api.Closes); Assert.AreEqual(0, api.ActiveHandles);
    }

    [TestMethod]
    [DataRow("info-unchanged", "PdhCounterInfoFailed", 1)]
    [DataRow("expand-unchanged", "PdhExpansionFailed", 1)]
    [DataRow("info-overlimit", "PdhInfoSizeInvalid", 1)]
    [DataRow("expand-overlimit", "PdhExpansionSizeInvalid", 1)]
    [DataRow("info-invalid-twice", "PdhCounterInfoFailed", 2)]
    [DataRow("expand-invalid-twice", "PdhExpansionFailed", 2)]
    public void InvalidArgumentWithoutProvenBoundedGrowthOrWithRepeatedFailureStopsWithoutMoreFills(string fault, string expected, int fills)
    {
        var api = new FakeApi { SizingFault = fault }; var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.DiskReadWrite);
        var first = reader.Capture(Guid.NewGuid(), "fixture/sizing", 0, default);
        Assert.AreEqual(expected, first.Reason); Assert.HasCount(0, first.Readings);
        Assert.AreEqual(1, api.Closes); Assert.IsFalse(reader.CleanupPending);
        Assert.AreEqual(fills, fault.StartsWith("info", StringComparison.Ordinal) ? api.InfoFills : api.ExpandFills);
        var probes = api.InfoProbes + api.ExpandProbes;
        _ = reader.Read(default); Assert.AreEqual(probes, api.InfoProbes + api.ExpandProbes); Assert.AreEqual(1, api.Opens);
        Assert.IsTrue(api.Buffers.All(buffer => buffer.Length == PdhReader.MaximumBufferBytes));
    }

    [TestMethod]
    [DataRow("status")]
    [DataRow("cstatus")]
    [DataRow("type")]
    [DataRow("nan")]
    [DataRow("infinity")]
    [DataRow("negative")]
    [DataRow("over100")]
    public void CounterErrorsNeverTurnIntoZeroOrSilentlyRecoverSameInstance(string mode)
    {
        var api = new FakeApi(); var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuAndDiskReadWrite);
        _ = reader.Read(default); api.ValueFault = mode; clock.Advance(1);
        var bad = reader.Read(default);
        Assert.IsNull(bad.Readings[0].Measurement.Value);
        Assert.AreNotEqual(MeasurementQuality.Measured, bad.Readings[0].Measurement.Quality);
        Assert.AreEqual("PdhPartialUnavailable", bad.Channels[0].Reason);
        api.ValueFault = null; clock.Advance(1);
        var again = reader.Read(default);
        Assert.IsNull(again.Readings[0].Measurement.Value);
        Assert.AreEqual(bad.Readings[0].Measurement.Reason, again.Readings[0].Measurement.Reason);
        Assert.AreEqual(1, api.Opens);
    }

    [TestMethod]
    [DataRow("open", "PdhQueryOpenFailed")]
    [DataRow("denied", "AccessDenied")]
    [DataRow("collect", "PdhCollectionFailed")]
    [DataRow("dll", "PdhApiUnavailable")]
    [DataRow("exception", "PdhReadFailed")]
    public void ApiFaultsArePrivateSafeAndDoNotRenewSession(string mode, string expected)
    {
        var api = new FakeApi { Fault = mode };
        using var reader = new PdhReader(api, new Clock(), PdhChannels.GpuAndDiskReadWrite);
        var result = reader.Read(default);
        Assert.AreEqual(expected, result.Channels[0].Reason);
        Assert.IsFalse(JsonSerializer.Serialize(result).Contains("private-sentinel", StringComparison.Ordinal));
        Assert.IsFalse(reader.CleanupPending);
        _ = reader.Read(default); Assert.AreEqual(1, api.Opens);
    }

    [TestMethod]
    [DataRow("before")]
    [DataRow("info")]
    [DataRow("info-probe")]
    [DataRow("expand-probe")]
    [DataRow("collect")]
    public void CancellationDoesNotPublishPartialDataAndClosesOwnedQuery(string stage)
    {
        using var cancellation = new CancellationTokenSource();
        var api = new FakeApi { CancelStage = stage, Cancellation = cancellation };
        using var reader = new PdhReader(api, new Clock(), PdhChannels.GpuAndDiskReadWrite);
        if (stage == "before") { cancellation.Cancel(); }
        Assert.Throws<OperationCanceledException>(() => reader.Read(cancellation.Token));
        Assert.AreEqual(stage == "before" ? 0 : 1, api.Opens);
        Assert.AreEqual(stage == "before" ? 0 : 1, api.Closes);
        Assert.IsFalse(reader.CleanupPending); Assert.AreEqual(0, api.ValueCalls);
        if (stage.EndsWith("-probe", StringComparison.Ordinal))
        {
            Assert.AreEqual(0, stage == "info-probe" ? api.InfoFills : api.ExpandFills);
            Assert.AreEqual(0, api.Adds); Assert.AreEqual(0, api.Collects);
        }
    }

    [TestMethod]
    public async Task ConcurrentReadAndDisposeRejectImmediatelyInsteadOfClosingActiveHandle()
    {
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var api = new FakeApi { CollectEntered = entered, CollectRelease = release };
        var reader = new PdhReader(api, new Clock(), PdhChannels.GpuAndDiskReadWrite);
        var task = Task.Run(() => reader.Read(default));
        try
        {
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(3)));
            Assert.ThrowsExactly<InvalidOperationException>(() => reader.Read(default));
            Assert.ThrowsExactly<InvalidOperationException>(() => reader.Dispose());
            Assert.AreEqual(0, api.Closes);
        }
        finally { release.Set(); await task.WaitAsync(TimeSpan.FromSeconds(3)); reader.Dispose(); }
        Assert.AreEqual(1, api.Closes); Assert.IsFalse(reader.CleanupPending);
    }

    [TestMethod]
    public void FailedCloseIsNotReportedAsCleanedAndIsNotRetriedImplicitly()
    {
        var api = new FakeApi { CloseFails = true };
        var reader = new PdhReader(api, new Clock(), PdhChannels.GpuAndDiskReadWrite);
        _ = reader.Read(default);
        Assert.ThrowsExactly<IOException>(() => reader.Dispose());
        Assert.IsTrue(reader.CleanupPending); Assert.AreEqual(1, api.Closes);
        Assert.ThrowsExactly<IOException>(() => reader.Dispose());
        Assert.AreEqual(1, api.Closes);
        Assert.AreEqual("PdhSessionRetired", reader.Read(default).Channels[0].Reason);
    }

    [TestMethod]
    [DataRow("below")]
    [DataRow("outside")]
    [DataRow("odd")]
    [DataRow("header")]
    [DataRow("length")]
    [DataRow("short")]
    [DataRow("surrogate")]
    public void SuppliedCounterInfoPointersAreOffsetsOnlyAndNeverDereferenced(string fault)
    {
        var bytes = FakeApi.InfoBytes(@"\Motor(*)\Uso", 4096);
        switch (fault)
        {
            case "below": BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(40), 4095); break;
            case "outside": BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(40), ulong.MaxValue); break;
            case "odd": BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(40), 4201); break;
            case "header": BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(40), 4100); break;
            case "length": BinaryPrimitives.WriteUInt32LittleEndian(bytes, uint.MaxValue); break;
            case "short": bytes = bytes[..50]; break;
            case "surrogate": bytes[104] = 0; bytes[105] = 0xD8; break;
        }
        Assert.Throws<Exception>(() => PdhReader.DecodeLocalizedPath(bytes, 4096));
    }

    [TestMethod]
    public void PdhAbiMatchesApprovedX64ProposalWithoutConstructingNativeApi()
    {
        Assert.AreEqual(16, Marshal.SizeOf<PdhFormattedValue>());
        Assert.AreEqual(0, Marshal.OffsetOf<PdhFormattedValue>(nameof(PdhFormattedValue.Status)).ToInt32());
        Assert.AreEqual(8, Marshal.OffsetOf<PdhFormattedValue>(nameof(PdhFormattedValue.Value)).ToInt32());
        var api = typeof(WindowsPdhApi);
        var methods = api.GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
            .Where(method => method.GetCustomAttribute<DllImportAttribute>() is not null).ToArray();
        Assert.HasCount(10, methods); Assert.IsNull(api.TypeInitializer); Assert.IsFalse(api.IsPublic);
        foreach (var method in methods)
        {
            var import = method.GetCustomAttribute<DllImportAttribute>()!;
            Assert.AreEqual("pdh.dll", import.Value); Assert.IsFalse(import.SetLastError);
            Assert.IsTrue(import.ExactSpelling); Assert.AreEqual(method.Name, import.EntryPoint);
            Assert.AreEqual(typeof(uint), method.ReturnType);
            Assert.AreEqual(DllImportSearchPath.System32, method.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>()!.Paths);
        }
        var pointer = typeof(nint); var size = typeof(uint); var sizeRef = size.MakeByRefType(); var handleRef = pointer.MakeByRefType();
        var signatures = new Dictionary<string, Type[]>
        {
            ["PdhOpenQueryW"] = [pointer, typeof(nuint), handleRef],
            ["PdhAddEnglishCounterW"] = [pointer, typeof(string), typeof(nuint), handleRef],
            ["PdhGetCounterInfoW"] = [pointer, typeof(byte), sizeRef, pointer],
            ["PdhExpandWildCardPathW"] = [pointer, typeof(string), pointer, sizeRef, size],
            ["PdhAddCounterW"] = [pointer, typeof(string), typeof(nuint), handleRef],
            ["PdhRemoveCounter"] = [pointer],
            ["PdhCollectQueryData"] = [pointer],
            ["PdhGetFormattedCounterValue"] = [pointer, size, sizeRef, typeof(PdhFormattedValue).MakeByRefType()],
            ["PdhGetFormattedCounterArrayW"] = [pointer, size, sizeRef, sizeRef, pointer],
            ["PdhCloseQuery"] = [pointer],
        };
        foreach (var method in methods)
        {
            CollectionAssert.AreEqual(signatures[method.Name], method.GetParameters().Select(p => p.ParameterType).ToArray());
            if (method.GetParameters().Any(p => p.ParameterType == typeof(string)))
            { Assert.AreEqual(CharSet.Unicode, method.GetCustomAttribute<DllImportAttribute>()!.CharSet); }
        }
    }

    [TestMethod]
    public void Maximum256IncludesTemporaryLocalizationHandlesAndDataStatusesRemainIndependent()
    {
        var api = new FakeApi { GpuInstances = 192, DiskInstanceCount = 32, DataStatus = 1 }; var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuAndDiskReadWrite);
        Assert.HasCount(256, reader.Read(default).Readings);
        Assert.IsTrue(api.PeakHandles <= 256);
        clock.Advance(1); var current = reader.Read(default);
        Assert.IsTrue(current.Readings.All(item => item.Measurement.Quality == MeasurementQuality.Measured));
        Assert.AreEqual(256, reader.CounterCount);
        Assert.IsTrue(api.PeakHandles <= 256);
    }

    [TestMethod]
    public void ClockResetRetiresAndClosesBeforeAnyFurtherCollection()
    {
        var api = new FakeApi(); var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuAndDiskReadWrite);
        _ = reader.Read(default); clock.Advance(1); _ = reader.Read(default);
        clock.Advance(-.5);
        var result = reader.Read(default);
        Assert.AreEqual("PdhClockChanged", result.Channels[0].Reason);
        Assert.AreEqual(2, api.Collects); Assert.AreEqual(1, api.Closes); Assert.IsFalse(reader.CleanupPending);
    }

    [TestMethod]
    public void CancellationDuringCollectionPreservesCleanupFailureWithoutPublishing()
    {
        using var cancellation = new CancellationTokenSource();
        var api = new FakeApi { CancelStage = "collect", Cancellation = cancellation, CloseFails = true };
        var reader = new PdhReader(api, new Clock(), PdhChannels.GpuAndDiskReadWrite);
        Assert.Throws<OperationCanceledException>(() => reader.Read(cancellation.Token));
        Assert.IsTrue(reader.CleanupPending); Assert.AreEqual(0, api.ValueCalls);
        Assert.ThrowsExactly<IOException>(() => reader.Dispose());
        Assert.AreEqual(1, api.Closes); // Failure remains explicit;never report kernel/native cleanup from fake evidence.
    }


    [TestMethod]
    public void PartialInitializationAndFailedCloseKeepResourceOwnershipVisible()
    {
        var api = new FakeApi { GpuInstances = 193, FailEngineRetirement = true, CloseFails = true };
        var reader = new PdhReader(api, new Clock(), PdhChannels.GpuAndDiskReadWrite);
        var snapshot = reader.Read(default);
        Assert.AreEqual("PdhCounterRemoveFailed", snapshot.Channels[0].Reason);
        Assert.IsTrue(snapshot.Readings.All(item => item.Measurement.Value is null));
        Assert.AreEqual(192, reader.CounterCount); Assert.IsTrue(reader.CleanupPending);
        Assert.AreEqual(192, api.ActiveHandles); Assert.IsTrue(api.PeakHandles <= 256);
        Assert.ThrowsExactly<IOException>(() => reader.Dispose()); Assert.AreEqual(1, api.Closes);
    }


    [TestMethod]
    public void CaptureBridgePreservesRedactedSourceValuesAndRejectsBadIdentityBeforeReading()
    {
        var api = new FakeApi(); var clock = new Clock(); var session = Guid.NewGuid();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuAndDiskReadWrite);
        Assert.Throws<ArgumentException>(() => reader.Capture(Guid.Empty, "fixture", 0, default));
        Assert.Throws<ArgumentException>(() => reader.Capture(session, @"C:\private", 0, default));
        Assert.AreEqual(0, api.Opens);
        var first = reader.Capture(session, "fixture/counters", 0, default);
        Assert.AreEqual(Nexalyt.Domain.MeasurementQuality.Unavailable, first.SourceQuality);
        clock.Advance(1);
        var second = reader.Capture(session, "fixture/counters", 1, default);
        Assert.AreEqual(session, second.SessionId); Assert.AreEqual(1, second.Sequence); Assert.AreEqual("fixture/counters", second.ProviderId);
        Assert.AreEqual(Nexalyt.Domain.MeasurementQuality.Measured, second.SourceQuality);
        Assert.AreEqual(3, second.Readings.Count); Assert.AreEqual(0, second.Readings[0].Measurement.Value);
        Assert.IsFalse(JsonSerializer.Serialize(second).Contains("pid_", StringComparison.Ordinal));
    }


    [TestMethod]
    [DataRow("info-size", "PdhInfoSizeInvalid")]
    [DataRow("expand-size", "PdhExpansionSizeInvalid")]
    [DataRow("collect", "PdhCollectionFailed")]
    [DataRow("denied", "AccessDenied")]
    [DataRow("exception", "PdhReadFailed")]
    public void FirstFatalReasonSurvivesRetirementAndMissingGpuCannotMaskIt(string fault, string expected)
    {
        var api = new FakeApi { MissingGpu = true, Fault = fault }; var clock = new Clock(); var session = Guid.NewGuid();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuAndDiskReadWrite);
        var first = reader.Capture(session, "fixture/diagnostic", 0, default);
        Assert.AreEqual(expected, first.Reason); Assert.HasCount(0, first.Readings);
        var opens = api.Opens; var collects = api.Collects; var closes = api.Closes;
        for (var index = 1; index <= 3; index++)
        {
            clock.Advance(1); var retired = reader.Capture(session, "fixture/diagnostic", index, default);
            Assert.AreEqual(expected, retired.Reason); Assert.HasCount(0, retired.Readings);
            Assert.AreEqual(MeasurementQuality.Unavailable, retired.SourceQuality);
            Assert.IsFalse(JsonSerializer.Serialize(retired).Contains("private-sentinel", StringComparison.Ordinal));
        }
        Assert.AreEqual(opens, api.Opens); Assert.AreEqual(collects, api.Collects); Assert.AreEqual(closes, api.Closes);
    }

    [TestMethod]
    public void DiskOnlyModeNeverSetsUpOrReadsGpuAndInvalidModeDoesNoApiWork()
    {
        var api = new FakeApi(); var clock = new Clock();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdhReader(api, clock, (PdhChannels)99));
        Assert.AreEqual(0, api.Opens);
        using var reader = new PdhReader(api, clock, PdhChannels.DiskReadWrite);
        Assert.HasCount(2, reader.Read(default).Readings); clock.Advance(1);
        var current = reader.Read(default);
        Assert.IsTrue(current.Readings.All(item => item.Kind != PdhMetricKind.GpuEngineInstance && item.Measurement.Value == 0));
        Assert.AreEqual(0, api.GpuCalls); Assert.AreEqual(2, api.TemplateRemovals); Assert.AreEqual(2, api.ValueCalls);
    }

    [TestMethod]
    public async Task ConcreteCompositionKeepsNumericOwnerWarmupAndClosesExactlyOnce()
    {
        var api = new FakeApi(); var clock = new Clock(); var session = Guid.NewGuid();
        var source = CollectorProfile.CpuRam.Compose(new SuppliedSystem(), clock, session);
        var provider = new PdhObservationProvider(source, new(api, clock, PdhChannels.DiskReadWrite));
        Assert.AreEqual(0, api.Opens); Assert.IsNull(provider.PerformanceCounters);
        var first = await provider.ReadAsync(default); Assert.HasCount(2, first);
        Assert.AreEqual("PdhWarmup", provider.PerformanceCounters!.Reason);
        clock.Advance(1); var second = await provider.ReadAsync(default); var counters = provider.PerformanceCounters!;
        Assert.AreEqual(session, counters.SessionId); Assert.AreEqual(provider.Id, counters.ProviderId);
        Assert.AreEqual(second[0].Sequence, counters.Sequence); Assert.AreEqual(second[0].TimestampFrequency, counters.TimestampFrequency);
        Assert.IsTrue(counters.CaptureStarted >= second[0].CaptureStarted);
        Assert.IsTrue(counters.Readings.All(item => item.Measurement.Quality == MeasurementQuality.Measured));
        var calls = api.Collects; Assert.AreSame(counters, provider.PerformanceCounters); Assert.AreEqual(calls, api.Collects);
        provider.Dispose(); provider.Dispose();
        Assert.AreEqual(1, api.Closes); Assert.IsNull(provider.PerformanceCounters);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await provider.ReadAsync(default));
    }

    [TestMethod]
    public async Task OptionalCounterFailurePreservesNumericDataAndFailedCloseIsNeverHiddenOrRetried()
    {
        var api = new FakeApi { Fault = "collect", CloseFails = true }; var clock = new Clock();
        var provider = new PdhObservationProvider(CollectorProfile.CpuRam.Compose(new SuppliedSystem(), clock, Guid.NewGuid()),
            new(api, clock, PdhChannels.DiskReadWrite));
        var numeric = await provider.ReadAsync(default);
        Assert.HasCount(2, numeric); Assert.AreEqual("PdhCollectionFailed", provider.PerformanceCounters!.Reason);
        Assert.IsTrue(provider.PerformanceCounters.Readings.All(item => item.Measurement.Value is null));
        Assert.ThrowsExactly<IOException>(() => provider.Dispose()); Assert.IsNull(provider.PerformanceCounters);
        Assert.ThrowsExactly<IOException>(() => provider.Dispose()); Assert.AreEqual(1, api.Closes);
    }

    [TestMethod]
    public async Task CompositionRejectsConcurrentDisposeAndCancellationCannotPublishPartialSnapshot()
    {
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        using var cancel = new CancellationTokenSource();
        var api = new FakeApi { CollectEntered = entered, CollectRelease = release }; var clock = new Clock();
        using var provider = new PdhObservationProvider(CollectorProfile.CpuRam.Compose(new SuppliedSystem(), clock, Guid.NewGuid()),
            new(api, clock, PdhChannels.DiskReadWrite));
        // This fixture deliberately blocks inside a synchronous read; do not compete with
        // the test runner's shared pool while the caller waits for its entry barrier.
        var read = Task.Factory.StartNew(async () => await provider.ReadAsync(cancel.Token),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        try
        {
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(2)));
            Assert.ThrowsExactly<InvalidOperationException>(() => provider.Dispose());
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await provider.ReadAsync(default));
            Assert.AreEqual(0, api.Closes); cancel.Cancel();
        }
        finally { release.Set(); }
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await read);
        Assert.IsNull(provider.PerformanceCounters); Assert.AreEqual(1, api.Closes);
    }

    [TestMethod]
    public void AdapterMemoryIsOptInAndPairsOnlyMatchingRedactedInstances()
    {
        foreach (var mode in new[] { PdhChannels.DiskReadWrite, PdhChannels.GpuAndDiskReadWrite })
        {
            var oldApi = new FakeApi();
            using var oldReader = new PdhReader(oldApi, new Clock(), mode);
            _ = oldReader.Read(default); Assert.AreEqual(0, oldApi.MemoryCalls);
        }
        var api = new FakeApi { MemoryInstances = 2, ReverseSharedMemory = true }; var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuMemoryAndDiskReadWrite);
        Assert.AreEqual(0, api.Opens);
        var warmup = reader.Read(default); Assert.HasCount(7, warmup.Readings);
        Assert.IsTrue(warmup.Readings.All(item => item.Measurement.Value is null));
        clock.Advance(1); var snapshot = reader.Capture(Guid.NewGuid(), "fixture/memory", 1, default);
        var dedicated = snapshot.Readings.Where(item => item.Kind == Nexalyt.Contracts.PerformanceCounterKind.GpuDedicatedBytes).ToArray();
        var shared = snapshot.Readings.Where(item => item.Kind == Nexalyt.Contracts.PerformanceCounterKind.GpuSharedBytes).ToArray();
        Assert.HasCount(2, dedicated); Assert.HasCount(2, shared);
        Assert.AreEqual(dedicated[0].Alias, shared[1].Alias); Assert.AreEqual(dedicated[1].Alias, shared[0].Alias);
        Assert.AreEqual("gpu-memory-00", dedicated[0].Alias);
        Assert.AreEqual(1048576d, dedicated[0].Measurement.Value); Assert.AreEqual(2097152d, shared[0].Measurement.Value);
        Assert.AreEqual("B", dedicated[0].Measurement.Unit); Assert.AreEqual(MeasurementQuality.Measured, dedicated[0].Measurement.Quality);
        Assert.IsFalse(JsonSerializer.Serialize(snapshot).Contains("private_adapter", StringComparison.Ordinal));
        var adds = api.Adds;
        for (var i = 0; i < 300; i++) { clock.Advance(1); _ = reader.Read(default); }
        Assert.AreEqual(adds, api.Adds); Assert.AreEqual(7, reader.CounterCount); Assert.IsTrue(api.PeakHandles <= 256);
        reader.Dispose(); Assert.AreEqual(1, api.Closes); Assert.IsFalse(reader.CleanupPending);
        Assert.AreEqual(1048576d, dedicated[0].Measurement.Value);
    }

    [TestMethod]
    [DataRow(8, false)]
    [DataRow(9, true)]
    public void AdapterMemoryLimitIsBoundedAndOverflowRetiresWithoutRetry(int adapters, bool overflow)
    {
        var api = new FakeApi { MemoryInstances = adapters };
        using var reader = new PdhReader(api, new Clock(), PdhChannels.GpuMemoryAndDiskReadWrite);
        var snapshot = reader.Read(default);
        if (overflow)
        {
            Assert.HasCount(0, snapshot.Readings); Assert.AreEqual("PdhGpuMemoryLimit", snapshot.Channels[3].Reason);
            Assert.AreEqual(1, api.Closes); Assert.IsFalse(reader.CleanupPending);
            _ = reader.Read(default); Assert.AreEqual(1, api.Opens);
        }
        else { Assert.HasCount(19, snapshot.Readings); Assert.IsTrue(snapshot.Readings.Any(item => item.Alias == "gpu-memory-07")); }
        Assert.IsTrue(api.PeakHandles <= PdhReader.MaximumCounters);
    }

    [TestMethod]
    [DataRow("type", MeasurementQuality.Invalid)]
    [DataRow("nan", MeasurementQuality.Invalid)]
    [DataRow("negative", MeasurementQuality.Invalid)]
    [DataRow("fractional", MeasurementQuality.Invalid)]
    [DataRow("oversize", MeasurementQuality.Invalid)]
    [DataRow("status", MeasurementQuality.Unavailable)]
    [DataRow("zero", MeasurementQuality.Measured)]
    public void AdapterMemoryRejectsBadBytesWithoutPoisoningOtherSources(string fault, MeasurementQuality quality)
    {
        var api = new FakeApi { MemoryFault = fault }; var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuMemoryAndDiskReadWrite);
        _ = reader.Read(default); clock.Advance(1); var snapshot = reader.Read(default);
        var memory = snapshot.Readings.Single(item => item.Kind == PdhMetricKind.GpuDedicatedBytes);
        Assert.AreEqual(quality, memory.Measurement.Quality);
        if (fault == "zero") { Assert.AreEqual(0d, memory.Measurement.Value); }
        else { Assert.IsNull(memory.Measurement.Value); Assert.IsNotNull(memory.Measurement.Reason); }
        Assert.IsTrue(snapshot.Readings.Where(item => item.Kind != PdhMetricKind.GpuDedicatedBytes).All(item => item.Measurement.Quality == MeasurementQuality.Measured));
    }

    [TestMethod]
    public void MissingAdapterMemoryAndCancellationRemainExplicitAndOwned()
    {
        var api = new FakeApi { MissingMemory = true }; var clock = new Clock();
        using var reader = new PdhReader(api, clock, PdhChannels.GpuMemoryAndDiskReadWrite);
        _ = reader.Read(default); clock.Advance(1); var snapshot = reader.Read(default);
        Assert.HasCount(3, snapshot.Readings); Assert.AreEqual("PdhCounterUnavailable", snapshot.Channels[3].Reason);
        Assert.AreEqual("PdhCounterUnavailable", snapshot.Channels[4].Reason);
        Assert.IsTrue(snapshot.Readings.All(item => item.Measurement.Quality == MeasurementQuality.Measured));
        using var cancel = new CancellationTokenSource();
        var cancelledApi = new FakeApi { Cancellation = cancel, CancelStage = "memory-add" };
        using var cancelled = new PdhReader(cancelledApi, clock, PdhChannels.GpuMemoryAndDiskReadWrite);
        Assert.Throws<OperationCanceledException>(() => cancelled.Read(cancel.Token));
        Assert.AreEqual(1, cancelledApi.Closes); Assert.IsFalse(cancelled.CleanupPending); Assert.AreEqual(0, cancelledApi.Collects);
    }

    private sealed class SuppliedSystem : IWindowsSystemReader
    {
        public WindowsReadResult<CpuSnapshot> ReadCpu() => new(value: new(new CpuCounters(10, 100, 50), 1));
        public WindowsReadResult<PhysicalMemorySnapshot> ReadPhysicalMemory() => new(value: new(100, 25));
        public WindowsReadResult<BatterySnapshot> ReadBattery() => new(value: new(0, 50, 1));
    }
    [TestMethod]
    [DataRow(false, 64.1)]
    [DataRow(true, 64.0)]
    public void ThermalZonePdhUsesFirmwareIdentityAndRejectsInvalidReadings(bool wholeKelvin, double expected)
    {
        var clock = new Clock();
        using var reader = new OverviewPdhReader(new ThermalApi(wholeKelvin), clock);
        var session = Guid.NewGuid();
        reader.Capture(session, "fixture", 0, null, default);
        clock.Advance(1);
        var readings = reader.Capture(session, "fixture", 1, null, default).Readings;
        Assert.HasCount(2, readings.Where(item => item.Kind == PerformanceCounterKind.AcpiThermalZoneTemperature).ToArray());
        var zone = readings.Single(item => item.Alias == "acpi-_TZ.TZ01");
        Assert.AreEqual(PerformanceCounterKind.AcpiThermalZoneTemperature, zone.Kind);
        Assert.AreEqual(expected, zone.Measurement.Value!.Value, .001d);
        Assert.AreEqual("°C", zone.Measurement.Unit);
        Assert.IsNull(readings.Single(item => item.Alias == "acpi-_TZ.TZ02").Measurement.Value);
    }

    [TestMethod]
    public void PhysicalDiskCountersKeepSeparateDiskNumbersAndRejectDuplicateIdentity()
    {
        var clock = new Clock();
        using var reader = new OverviewPdhReader(new PhysicalDiskApi(), clock);
        var session = Guid.NewGuid();
        reader.Capture(session, "fixture", 0, null, default);
        clock.Advance(1);
        var readings = reader.Capture(session, "fixture", 1, null, default).Readings;
        Assert.HasCount(3, readings.Where(item => item.Kind == PerformanceCounterKind.PhysicalDiskRead).ToArray());
        Assert.IsTrue(readings.Where(item => item.Kind != PerformanceCounterKind.PhysicalDiskRead).All(item => item.Measurement.Value is null));
        Assert.AreEqual(0d, readings.Single(item => item.Alias == "disk-rate-000").Measurement.Value);
        Assert.IsNull(readings.Single(item => item.Alias == "disk-rate-001").Measurement.Value);
        Assert.AreEqual(786_432d, readings.Single(item => item.Alias == "disk-rate-002").Measurement.Value);
    }

    [TestMethod]
    public void OverviewDiskRatesDistinguishZeroInvalidAndMissingThenRecoverWithoutRestart()
    {
        var clock = new Clock(); var api = new OverviewRateApi();
        using var reader = new OverviewPdhReader(api, clock);
        var session = Guid.NewGuid(); reader.Capture(session, "fixture", 0, null, default);
        var sequence = 1L;
        foreach (var fault in new[] { "zero", "access", "status", "type", "nan", "zero" })
        {
            api.Fault = fault; clock.Advance(1);
            var snapshot = reader.Capture(session, "fixture", sequence++, null, default);
            var rate = snapshot.Readings.Single(item => item.Kind == PerformanceCounterKind.OverviewDiskRead).Measurement;
            if (fault == "zero")
            { Assert.AreEqual(0d, rate.Value); Assert.AreEqual(MeasurementQuality.Measured, snapshot.SourceQuality); }
            else
            {
                Assert.IsNull(rate.Value); Assert.AreEqual(MeasurementQuality.Unavailable, snapshot.SourceQuality);
                Assert.AreEqual(fault switch { "access" => "AccessDenied", "status" => "PdhStatusC0000BC6", "type" => "PdhCounterTypeUnsupported", _ => "PdhCounterValueInvalid" }, rate.Reason);
            }
        }
        Assert.IsFalse(PerformanceCounterSnapshot.IsSafeReason("PdhStatusC:\\secret"));
        Assert.IsFalse(PerformanceCounterSnapshot.IsSafeReason("PdhStatusc0000bc6"));
    }

    private sealed class OverviewRateApi : IPdhArrayApi
    {
        internal string Fault { get; set; } = "zero";
        public uint Open(out nint query) { query = 1; return 0; }
        public uint Close(nint query) => 0;
        public uint AddEnglish(nint query, string path, out nint counter)
        { counter = path.Contains("(_Total)", StringComparison.Ordinal) ? 2 : 0; return counter == 0 ? 1u : 0; }
        public uint Add(nint query, string path, out nint counter) => AddEnglish(query, path, out counter);
        public uint Collect(nint query) => 0;
        public uint Value(nint counter, out uint type, out PdhFormattedValue value)
        { type = Fault == "type" ? 0u : 0x10410500u; value = new() { Status = Fault == "status" ? 0xC0000BC6u : 0, Value = Fault == "nan" ? double.NaN : 0 }; return Fault == "access" ? 5u : 0; }
        public uint Info(nint counter, byte[]? buffer, ref uint bytes, out nuint address) { address = 0; return 1; }
        public uint Expand(string path, byte[]? buffer, ref uint characters) => 1;
        public uint Remove(nint counter) => 0;
        public uint ReadArray(nint counter, byte[] buffer, ref uint bytes, out uint count, out ulong address) { count = 0; address = 0; return 1; }
    }

    [TestMethod]
    [DataRow(64)]
    [DataRow(65)]
    [DataRow(96)]
    [DataRow(128)]
    public void MonitorRetainsEveryProcessorGroupAndIndependentDevices(int logical)
    {
        var api = new MonitorApi { Logical = logical, Disks = 16, Zones = 16 };
        var sample = MonitorSample(api);
        var rows = sample.Readings;
        Assert.AreEqual(logical, rows.Count(r => r.Kind == PerformanceCounterKind.LogicalProcessorUtilization));
        Assert.AreEqual(16, rows.Count(r => r.Kind == PerformanceCounterKind.PhysicalDiskRead));
        Assert.AreEqual(16, rows.Count(r => r.Kind == PerformanceCounterKind.PhysicalDiskWrite));
        Assert.AreEqual(16, rows.Count(r => r.Kind == PerformanceCounterKind.AcpiThermalZoneTemperature));
        Assert.AreEqual(0d, rows.Single(r => r.Alias == "cpu-000-00").Measurement.Value);
        if (logical > 64) { Assert.AreEqual(64d, rows.Single(r => r.Alias == "cpu-001-00").Measurement.Value); }
        Assert.AreEqual(2000d + logical - 1, rows.Single(r => r.Kind == PerformanceCounterKind.WindowsPdhReportedFrequency).Measurement.Value);
    }

    [TestMethod]
    public void MonitorCpuOverflowAndDuplicateDoNotPublishPartialCpuOrLoseOtherDevices()
    {
        var api = new MonitorApi { Logical = 129, Disks = 1, Zones = 1 };
        var clock = new Clock();
        using var reader = new OverviewPdhReader(api, clock, true);
        var session = Guid.NewGuid();
        PerformanceCounterSnapshot Next(int seq)
        {
            clock.Advance(1);
            return reader.Capture(session, "fixture", seq, null, default);
        }
        Assert.AreEqual("PdhWarmup", Next(0).Reason);
        var overflow = Next(1);
        Assert.AreEqual("PdhLogicalCpuLimit", overflow.Reason);
        api.Logical = 96;
        api.DuplicateCpu = true;
        var duplicate = Next(2);
        Assert.AreEqual("PdhLogicalCpuUnavailable", duplicate.Reason);
        foreach (var sample in new[] { overflow, duplicate })
        {
            Assert.IsFalse(sample.Readings.Any(r => r.Kind is PerformanceCounterKind.LogicalProcessorUtilization or PerformanceCounterKind.WindowsPdhReportedFrequency));
            Assert.IsTrue(sample.Readings.Any(r => r.Kind == PerformanceCounterKind.PhysicalDiskRead));
            Assert.IsTrue(sample.Readings.Any(r => r.Kind == PerformanceCounterKind.AcpiThermalZoneTemperature));
        }
        api.DuplicateCpu = false;
        Assert.AreEqual(96, Next(3).Readings.Count(r => r.Kind == PerformanceCounterKind.LogicalProcessorUtilization));
    }

    [TestMethod]
    public void MonitorDeviceLimitsAreExplicitAndLeaveOtherChannelsAvailable()
    {
        var disks = MonitorSample(new MonitorApi { Logical = 4, Disks = 17, Zones = 3 });
        Assert.AreEqual("PdhDiskLimit", disks.Reason);
        Assert.IsFalse(disks.Readings.Any(r => PerformanceCounterReading.IsPhysicalDiskRate(r.Kind)));
        Assert.AreEqual(3, disks.Readings.Count(r => r.Kind == PerformanceCounterKind.AcpiThermalZoneTemperature));
        var zones = MonitorSample(new MonitorApi { Logical = 4, Disks = 4, Zones = 17 });
        Assert.AreEqual("PdhCounterLimit", zones.Reason);
        Assert.IsFalse(zones.Readings.Any(r => r.Kind == PerformanceCounterKind.AcpiThermalZoneTemperature));
        Assert.AreEqual(8, zones.Readings.Count(r => PerformanceCounterReading.IsPhysicalDiskRate(r.Kind)));
        var duplicate = MonitorSample(new MonitorApi { Logical = 4, Zones = 3, DuplicateZone = true });
        Assert.AreEqual("PdhPartialUnavailable", duplicate.Reason);
        Assert.IsNull(duplicate.Readings.Single(r => r.Alias == "acpi-_TZ.TZ00").Measurement.Value);
        Assert.IsNotNull(duplicate.Readings.Single(r => r.Alias == "acpi-_TZ.TZ01").Measurement.Value);
    }

    [TestMethod]
    public void MonitorPreservesCompleteGpuLoadWhenProcessChannelOverflows()
    {
        var sample = MonitorSample(new MonitorApi { Logical = 4, Processes = 97 });
        Assert.AreEqual("PdhCounterLimit", sample.Reason);
        Assert.AreEqual(48.5d, sample.Readings.Single(r => r.Kind == PerformanceCounterKind.OverviewAdapterGpuLoad).Measurement.Value);
        Assert.IsFalse(sample.Readings.Any(r => r.Kind == PerformanceCounterKind.OverviewProcessGpu));
        Assert.AreEqual(4, sample.Readings.Count(r => r.Kind == PerformanceCounterKind.LogicalProcessorUtilization));
    }

    [TestMethod]
    public void MonitorReadsAdapterMemoryEvenWhenEngineAndDiskCountersAreUnavailable()
    {
        var sample = MonitorSample(new MonitorApi { OnlyMemory = true });
        Assert.AreEqual(4096d, sample.Readings.Single(r => r.Kind == PerformanceCounterKind.OverviewAdapterDedicatedBytes).Measurement.Value);
        Assert.IsFalse(sample.Readings.Any(r => r.Kind is PerformanceCounterKind.OverviewAdapterGpuLoad or PerformanceCounterKind.OverviewProcessGpu));
    }

    private static PerformanceCounterSnapshot MonitorSample(MonitorApi api)
    {
        var clock = new Clock();
        using var reader = new OverviewPdhReader(api, clock, true);
        var session = Guid.NewGuid();
        var aliases = new Dictionary<ulong, string> { [0x12] = "dxcore-gpu-00" };
        reader.Capture(session, "fixture", 0, aliases, default);
        clock.Advance(1);
        return reader.Capture(session, "fixture", 1, aliases, default);
    }

    private sealed class MonitorApi : FakeApi, IPdhArrayApi
    {
        public int Logical, Disks, Zones, Processes;
        public bool DuplicateCpu, OnlyMemory, DuplicateZone;
        public override uint AddEnglish(nint query, string path, out nint counter)
        {
            counter = path switch
            {
                @"\GPU Adapter Memory(*)\Dedicated Usage" => 7,
                _ when OnlyMemory => 0,
                @"\Processor Information(*)\% Processor Time" => 1,
                @"\Processor Information(*)\Processor Frequency" => 2,
                @"\PhysicalDisk(*)\Disk Read Bytes/sec" => 3,
                @"\PhysicalDisk(*)\Disk Write Bytes/sec" => 4,
                @"\Thermal Zone Information(*)\High Precision Temperature" => 5,
                @"\GPU Engine(*)\Utilization Percentage" => 6,
                _ => 0,
            };
            return counter == 0 ? 1u : 0;
        }

        public uint ReadArray(nint counter, byte[] buffer, ref uint bytes, out uint count, out ulong baseAddress)
        {
            baseAddress = 0x100000;
            count = (uint)(counter switch { 1 or 2 => Logical + 2, 3 or 4 => Disks, 5 => Zones, 6 => Processes, _ => 1 });
            var offset = checked((int)count * 24);
            for (var i = 0; i < count; i++)
            {
                var cpu = DuplicateCpu && i == Logical - 1 ? 0 : i;
                var name = counter switch
                {
                    1 or 2 => i == Logical ? "_Total" : i > Logical ? "0,_Total" : FormattableString.Invariant($"{cpu / 64},{cpu % 64}"),
                    3 or 4 => FormattableString.Invariant($"{i} C:"),
                    5 => FormattableString.Invariant($"\\_TZ.TZ{(DuplicateZone && i == Zones - 1 ? 0 : i):D2}"),
                    6 => FormattableString.Invariant($"pid_{i + 1}_luid_0x0_0x12_phys_0_eng_0_engtype_3D"),
                    _ => "luid_0x0_0x12_phys_0",
                };
                var item = buffer.AsSpan(i * 24, 24);
                item.Clear();
                BinaryPrimitives.WriteUInt64LittleEndian(item, baseAddress + (uint)offset);
                BinaryPrimitives.WriteDoubleLittleEndian(item[16..], counter switch
                {
                    1 => i % 100, 2 => 2000 + i, 5 => 3120, 6 => 0.5, 7 => 4096, _ => 1024,
                });
                offset += Encoding.Unicode.GetBytes(name + "\0", buffer.AsSpan(offset));
            }
            bytes = (uint)offset;
            return 0;
        }
    }

    private sealed class PhysicalDiskApi : FakeApi, IPdhArrayApi
    {
        public override uint AddEnglish(nint query, string path, out nint counter)
        {
            counter = path == @"\PhysicalDisk(*)\Disk Read Bytes/sec" ? 1 : 0;
            return counter == 0 ? 1u : 0;
        }

        public uint ReadArray(nint counter, byte[] buffer, ref uint bytes, out uint count, out ulong baseAddress)
        {
            baseAddress = 0x100000;
            count = 5;
            bytes = 240;
            Write(0, "0 C:", 0);
            Write(1, "1 D:", 512);
            Write(2, "1 E:", 768);
            Write(3, "2", 786_432);
            Write(4, "_Total", 787_712);
            return 0;

            void Write(int index, string name, double value)
            {
                var offset = 120 + index * 24;
                var row = buffer.AsSpan(index * 24, 24);
                BinaryPrimitives.WriteUInt64LittleEndian(row, 0x100000ul + (uint)offset);
                BinaryPrimitives.WriteDoubleLittleEndian(row[16..], value);
                Encoding.Unicode.GetBytes(name + "\0", buffer.AsSpan(offset));
            }
        }
    }

    private sealed class ThermalApi(bool wholeKelvin) : FakeApi, IPdhArrayApi
    {
        public override uint AddEnglish(nint query, string path, out nint counter)
        {
            var expected = wholeKelvin ? @"\Thermal Zone Information(*)\Temperature"
                : @"\Thermal Zone Information(*)\High Precision Temperature";
            counter = path == expected ? 1 : 0;
            return counter == 0 ? 1u : 0;
        }

        public uint ReadArray(nint counter, byte[] buffer, ref uint bytes, out uint count, out ulong baseAddress)
        {
            baseAddress = 0x100000;
            count = 3;
            bytes = 224;
            Put(0, 72, @"\_tz.tz01", wholeKelvin ? 337 : 3372);
            Put(1, 120, @"\_tz.tz02", 0);
            Put(2, 168, @"\\PC\unsafe", 3372);
            return 0;

            void Put(int index, int offset, string name, double value)
            {
                var row = buffer.AsSpan(index * 24, 24);
                BinaryPrimitives.WriteUInt64LittleEndian(row, 0x100000ul + (uint)offset);
                BinaryPrimitives.WriteDoubleLittleEndian(row[16..], value);
                Encoding.Unicode.GetBytes(name + "\0", buffer.AsSpan(offset));
            }
        }
    }

    private sealed class Clock : TimeProvider
    {
        private long _tick;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => _tick;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddMilliseconds(_tick);
        public void Advance(double seconds) => _tick += (long)(seconds * 1000);
    }

    private class FakeApi : IPdhApi
    {
        private readonly Dictionary<nint, int> _templates = new();
        private readonly Dictionary<nint, int> _kinds = new();
        private int _next = 10;
        public int Opens, Collects, Closes, Adds, ValueCalls, TemplateRemovals, InfoProbes, ExpandProbes, PeakHandles, GpuCalls;
        private readonly HashSet<nint> _active = new();
        public int ActiveHandles => _active.Count;
        public int GpuInstances = 1, MemoryInstances = 1, MemoryCalls, DiskInstanceCount = 1; public bool FailEngineRetirement; public uint DataStatus;
        public bool MissingMemory, ReverseSharedMemory; public string? MemoryFault;
        public bool MissingGpu, MissingAll, IncludeTotal, ChangeInfoOnce, ChangeExpansionOnce, CloseFails;
        public string? Fault, ValueFault, CancelStage, SizingFault, Qualification;
        public int QualifiedApiInputs;
        public int InfoFills, ExpandFills;
        public CancellationTokenSource? Cancellation;
        public ManualResetEventSlim? CollectEntered, CollectRelease;
        public double NumericValue;
        public List<byte[]> Buffers { get; } = new();
        public uint Open(out nint query)
        {
            Opens++; query = 1;
            if (Fault == "dll") { throw new EntryPointNotFoundException("private-sentinel"); }
            if (Fault == "exception") { throw new IOException("private-sentinel"); }
            return Fault == "open" ? 123u : Fault == "denied" ? 5u : 0u;
        }
        public virtual uint AddEnglish(nint query, string path, out nint counter)
        {
            if (path.StartsWith(@"\\", StringComparison.Ordinal)) { QualifiedApiInputs++; }
            var kind = Kind(path); if (kind >= 3) { MemoryCalls++; }
            counter = 0; if (kind == 0) { GpuCalls++; }
            if (MissingAll || (kind == 0 && MissingGpu) || (kind >= 3 && MissingMemory)) { return 0xC0000BB8; }
            counter = _next++; _templates.Add(counter, kind); _active.Add(counter); PeakHandles = Math.Max(PeakHandles, _active.Count); return 0;
        }
        private static int Kind(string path) => path.Contains("Dedicated", StringComparison.Ordinal) || path.Contains("Dedicada", StringComparison.Ordinal) ? 3
            : path.Contains("Shared", StringComparison.Ordinal) || path.Contains("Compartida", StringComparison.Ordinal) ? 4
            : path.Contains("GPU", StringComparison.Ordinal) ? 0
            : path.Contains("Read", StringComparison.Ordinal) || path.Contains("Lectura", StringComparison.Ordinal) ? 1 : 2;
        private static string Localized(int kind) => kind switch
        {
            0 => @"\Motor GPU(*)\Uso",
            1 => @"\Disco fÃ­sico(*)\Lectura",
            2 => @"\Disco fÃ­sico(*)\Escritura",
            3 => @"\Memoria GPU(*)\Dedicada",
            _ => @"\Memoria GPU(*)\Compartida"
        };
        public static byte[] InfoBytes(string path, nuint address, string? machine = null)
        {
            var pathBytes = Encoding.Unicode.GetBytes(path + "\0");
            var machineBytes = machine is null ? Array.Empty<byte>() : Encoding.Unicode.GetBytes(machine + "\0");
            var data = new byte[104 + pathBytes.Length + machineBytes.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)data.Length);
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(40), address + 104);
            pathBytes.CopyTo(data, 104);
            if (machine is not null) { BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(48), address + (uint)(104 + pathBytes.Length)); machineBytes.CopyTo(data, 104 + pathBytes.Length); }
            return data;
        }
        public uint Info(nint counter, byte[]? buffer, ref uint bytes, out nuint baseAddress)
        {
            if (_templates[counter] == 0) { GpuCalls++; }
            baseAddress = 4096; var path = Fault == "remote" ? @"\\remote\Motor(*)\Uso" : Localized(_templates[counter]);
            string? machine = null;
            if (Qualification is not null && Qualification != "unanchored-expansion")
            {
                machine = Qualification == "missing-machine" ? null : Qualification == "machine-control" ? "SuppliedHost\n" : Qualification == "prefixed-machine" ? @"\\SuppliedHost" : "SuppliedHost";
                if (Qualification == "machine-empty") { machine = ""; }
                if (Qualification == "machine-long") { machine = new string('x', 256); }
                if (Qualification is not ("machine-unqualified" or "machine-unqualified-both" or "machine-unqualified-foreign")) { path = @"\\" + (Qualification == "mismatch-template" ? "other" : "SuppliedHost") + path; }
            }
            if (Fault == "template-wildcard") { path = path.Replace("(*)", "(supplied)", StringComparison.Ordinal); }
            var data = InfoBytes(path, baseAddress, machine);
            if (Qualification == "machine-pointer") { BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(48), 1); }
            var grow = InfoFills > 0 && SizingFault is "info-grow" or "info-invalid-twice";
            if (grow)
            {
                Array.Resize(ref data, data.Length + 16);
                BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)data.Length);
            }
            if (buffer is null)
            {
                InfoProbes++;
                bytes = Fault == "info-size" ? uint.MaxValue : SizingFault == "info-overlimit" && InfoFills > 0
                    ? (uint)PdhReader.MaximumBufferBytes + 1 : (uint)data.Length;
                if (CancelStage == "info-probe") { Cancellation!.Cancel(); }
                return PdhReader.MoreData;
            }
            Buffers.Add(buffer); InfoFills++;
            if ((SizingFault is "info-grow" or "info-unchanged" or "info-overlimit" && InfoFills == 1) ||
                (SizingFault == "info-invalid-twice" && InfoFills <= 2))
            { bytes = uint.MaxValue; return 0xC0000BBD; } // Failed fill size is deliberately unusable.
            if (Fault == "info-churn" || ChangeInfoOnce)
            { ChangeInfoOnce = false; bytes = uint.MaxValue; return PdhReader.MoreData; }
            data.CopyTo(buffer, 0); bytes = (uint)data.Length;
            if (Fault == "bad-pointer") { BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(40), 1); }
            if (CancelStage == "info") { Cancellation!.Cancel(); }
            return 0;
        }
        public uint Expand(string path, byte[]? buffer, ref uint characters)
        {
            if (path.StartsWith(@"\\", StringComparison.Ordinal)) { QualifiedApiInputs++; }
            var kind = Kind(path);
            if (kind == 0) { GpuCalls++; }
            var instances = Fault == "counter-limit" && kind == 0 ? Enumerable.Range(0, 257).Select(i => "pid_" + i) :
                Fault == "disk-limit" && kind != 0 ? Enumerable.Range(0, 33).Select(i => "PrivateVolume" + i) :
                kind >= 3 ? Enumerable.Range(0, MemoryInstances).Select(i => "private_adapter_" + i) :
                kind == 0 ? Enumerable.Range(0, GpuInstances).Select(i => "pid_999_private_gpu_luid_" + i) : Enumerable.Range(0, DiskInstanceCount).Select(i => i + " PrivateVolume");
            if (kind == 4 && ReverseSharedMemory) { instances = instances.Reverse(); }
            if (IncludeTotal) { instances = instances.Prepend("_Total"); }
            if (Fault == "duplicate") { instances = new[] { "same", "same" }; }
            var paths = instances.Select(instance => path.Replace("*", instance, StringComparison.Ordinal));
            if (Qualification is "both" or "case" or "foreign-expansion" or "unanchored-expansion" or "prefix-extension" or "machine-unqualified-both" or "machine-unqualified-foreign")
            {
                var machine = Qualification is "foreign-expansion" or "machine-unqualified-foreign" ? "other" : Qualification == "prefix-extension" ? "SuppliedHostExtra" : Qualification == "case" ? "suppliedHOST" : "SuppliedHost";
                paths = paths.Select(item => @"\\" + machine + item);
            }
            var text = string.Join('\0', paths) + "\0\0";
            if (Fault == "wrong-path") { text = @"\other(1)\counter" + "\0\0"; }
            if (Fault == "instance-syntax") { text = path.Replace("*", "bad(instance)", StringComparison.Ordinal) + "\0\0"; }
            if (Fault == "unterminated") { text = new string('x', 2049); }
            if (Fault == "multi-tail") { text += "trailing"; }
            if (ExpandFills > 0 && SizingFault is "expand-grow" or "expand-invalid-twice") { text += new string('\0', 16); }
            if (buffer is null)
            {
                ExpandProbes++;
                characters = Fault == "expand-size" ? uint.MaxValue : SizingFault == "expand-overlimit" && ExpandFills > 0
                    ? (uint)PdhReader.MaximumBufferBytes / 2 + 1 : (uint)text.Length;
                if (CancelStage == "expand-probe") { Cancellation!.Cancel(); }
                return PdhReader.MoreData;
            }
            Buffers.Add(buffer); ExpandFills++;
            if ((SizingFault is "expand-grow" or "expand-unchanged" or "expand-overlimit" && ExpandFills == 1) ||
                (SizingFault == "expand-invalid-twice" && ExpandFills <= 2))
            { characters = uint.MaxValue; return 0xC0000BBD; }
            if (Fault == "expand-churn" || ChangeExpansionOnce)
            { ChangeExpansionOnce = false; characters = uint.MaxValue; return PdhReader.MoreData; }
            Encoding.Unicode.GetBytes(text).CopyTo(buffer, 0); characters = (uint)text.Length; return 0;
        }
        public uint Add(nint query, string path, out nint counter)
        {
            if (path.StartsWith(@"\\", StringComparison.Ordinal)) { QualifiedApiInputs++; }
            if (path.Contains("GPU", StringComparison.Ordinal)) { GpuCalls++; }
            counter = _next++; Adds++; _active.Add(counter); PeakHandles = Math.Max(PeakHandles, _active.Count);
            var kind = Kind(path); _kinds.Add(counter, kind);
            if (kind >= 3 && CancelStage == "memory-add") { Cancellation!.Cancel(); }
            return Fault == "add" ? 123u : 0u;
        }
        public uint Remove(nint counter)
        {
            TemplateRemovals++;
            if (FailEngineRetirement && _kinds.TryGetValue(counter, out var kind) && kind == 0) { return 123; }
            _active.Remove(counter); return Fault == "remove" ? 123u : 0u;
        }
        public uint Collect(nint query)
        {
            Collects++; CollectEntered?.Set(); CollectRelease?.Wait(TimeSpan.FromSeconds(4));
            if (CancelStage == "collect") { Cancellation!.Cancel(); }
            return Fault == "collect" ? 123u : 0u;
        }
        public uint Value(nint counter, out uint type, out PdhFormattedValue value)
        {
            ValueCalls++; var gpu = _kinds[counter] == 0; if (gpu) { GpuCalls++; }
            var kind = _kinds[counter];
            type = gpu ? 0x20510500u : kind >= 3 ? 0x00010100u : 0x10410500u;
            value = new() { Status = DataStatus, Value = gpu ? Math.Min(NumericValue, 99) : kind == 3 ? 1048576 : kind == 4 ? 2097152 : NumericValue };
            if (kind == 3)
            {
                switch (MemoryFault)
                {
                    case "type": type = 0x10410500; break;
                    case "nan": value.Value = double.NaN; break;
                    case "negative": value.Value = -1; break;
                    case "fractional": value.Value = 1.5; break;
                    case "oversize": value.Value = 9_007_199_254_740_992d; break;
                    case "status": value.Status = 3; break;
                    case "zero": value.Value = 0; break;
                }
            }
            if (!gpu) { return 0; }
            switch (ValueFault)
            {
                case "status": return 0x800007D1;
                case "cstatus": value.Status = 3; break;
                case "type": type = 0; break;
                case "nan": value.Value = double.NaN; break;
                case "infinity": value.Value = double.PositiveInfinity; break;
                case "negative": value.Value = -1; break;
                case "over100": value.Value = 101; break;
            }
            return 0;
        }
        public uint Close(nint query) { Closes++; if (CloseFails) { return 123; } _active.Clear(); return 0; }
    }
}

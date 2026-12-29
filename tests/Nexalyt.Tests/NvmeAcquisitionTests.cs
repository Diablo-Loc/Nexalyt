using System.Buffers.Binary;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32.SafeHandles;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class NvmeAcquisitionTests
{
    [TestMethod]
    [DataRow(17u, true)]
    [DataRow(8u, false)]
    [DataRow(11u, false)]
    [DataRow(0u, false)]
    public void DeviceScopedHealthChecksTransportBeforeUsingTheNamespaceRequest(uint bus, bool exposed)
    {
        using var api = new FakeApi { DeviceBus = bus };
        var reader = new WindowsNvmeHealthReader(0, api, MeasurementQuality.Synthetic, deviceScoped: true);
        var result = reader.ReadOnce(default);
        if (exposed) { Assert.AreEqual((ushort)310, result.Value!.Value.TemperatureKelvin); }
        else { Assert.IsNull(result.Value); Assert.AreEqual("NvmeTransportNotExposed", result.Reason); }
        CollectionAssert.AreEqual(exposed ? new uint[] { 0, 50 } : new uint[] { 0 }, api.Properties.ToArray());
        Assert.AreEqual(1, api.Opens); Assert.IsTrue(api.Handle!.IsClosed);
        Assert.IsTrue(api.Buffers.All(buffer => buffer.All(value => value == 0)));
        Assert.AreEqual("NvmeReadAlreadyAttempted", reader.ReadOnce(default).Reason);
    }

    [TestMethod]
    [DataRow(5, "StorageDescriptorAccessDenied")]
    [DataRow(1, "StorageDescriptorQueryUnavailable")]
    public void DeviceCapabilityFailureDoesNotSendAHealthRequestOrRetry(int error, string expected)
    {
        using var api = new FakeApi { QueryError = error };
        var reader = new WindowsNvmeHealthReader(0, api, MeasurementQuality.Synthetic, deviceScoped: true);
        Assert.AreEqual(expected, reader.ReadOnce(default).Reason);
        CollectionAssert.AreEqual(new uint[] { 0 }, api.Properties.ToArray());
        Assert.IsTrue(api.Handle!.IsClosed); Assert.IsTrue(api.Buffers.All(buffer => buffer.All(value => value == 0)));
    }

    [TestMethod]
    public void DeviceScopedTemplatesKeepRetainEventFlagAndRejectMalformedCapabilityBounds()
    {
        var legacy = WindowsNvmeHealthReader.BuildQuery();
        var device = WindowsNvmeHealthReader.BuildQuery(deviceScoped: true);
        Assert.AreEqual(50u, BinaryPrimitives.ReadUInt32LittleEndian(device));
        Assert.IsTrue(legacy.AsSpan(4).SequenceEqual(device.AsSpan(4)));
        Assert.AreEqual(1u, BinaryPrimitives.ReadUInt32LittleEndian(device.AsSpan(44)));
        var query = WindowsNvmeHealthReader.BuildDeviceDescriptorQuery();
        Assert.AreEqual(12, query.Length); Assert.IsTrue(query.All(value => value == 0));
        var descriptor = new byte[40];
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor, 40);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(4), 40);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(28), 17);
        Assert.IsTrue(WindowsNvmeHealthReader.DeviceDescriptorExposesNvme(descriptor, 40));
        foreach (var field in new[] { 0, 4, 32 })
        {
            var bad = (byte[])descriptor.Clone(); BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(field), uint.MaxValue);
            Assert.ThrowsExactly<ArgumentException>(() => WindowsNvmeHealthReader.DeviceDescriptorExposesNvme(bad, 40));
        }
        Assert.ThrowsExactly<ArgumentException>(() => WindowsNvmeHealthReader.DeviceDescriptorExposesNvme(descriptor, 35));
        Assert.ThrowsExactly<ArgumentException>(() => WindowsNvmeHealthReader.DeviceDescriptorExposesNvme(descriptor, 41));
    }

    [TestMethod]
    public void FixedRequestRetainsEventsAndHasNoDiscoveryOrWriteCommand()
    {
        var query = WindowsNvmeHealthReader.BuildQuery();
        Assert.AreEqual(560, query.Length);
        uint[] expected = [49, 0, 3, 2, 2, 0, 40, 512, 0, 0, 0, 1];
        for (var i = 0; i < expected.Length; i++) { Assert.AreEqual(expected[i], BinaryPrimitives.ReadUInt32LittleEndian(query.AsSpan(i * 4))); }
        Assert.IsTrue(query.AsSpan(48).IndexOfAnyExcept((byte)0) < 0);
        Assert.IsFalse(typeof(WindowsNvmeApi).IsPublic); Assert.IsNull(typeof(WindowsNvmeApi).TypeInitializer);
        var methods = typeof(WindowsNvmeApi).GetMethods(BindingFlags.Static | BindingFlags.NonPublic);
        var open = methods.Single(m => m.Name == "CreateFileW"); var ioctl = methods.Single(m => m.Name == "DeviceIoControl");
        Assert.AreEqual(CharSet.Unicode, open.GetCustomAttribute<DllImportAttribute>()!.CharSet);
        CollectionAssert.AreEqual(new[] { typeof(string), typeof(uint), typeof(uint), typeof(nint), typeof(uint), typeof(uint), typeof(nint) },
            open.GetParameters().Select(p => p.ParameterType).ToArray());
        CollectionAssert.AreEqual(new[] { typeof(SafeFileHandle), typeof(uint), typeof(byte[]), typeof(uint), typeof(byte[]), typeof(uint), typeof(uint).MakeByRefType(), typeof(nint) },
            ioctl.GetParameters().Select(p => p.ParameterType).ToArray());
        Assert.IsTrue(ioctl.GetParameters()[2].IsIn); Assert.IsTrue(ioctl.GetParameters()[4].IsOut);
    }

    [TestMethod]
    public void SuccessfulReadUsesOneSelectedSlotClearsBuffersAndDisposesBeforePublication()
    {
        using var api = new FakeApi(); var reader = Reader(api, 7);
        var result = reader.ReadOnce(default);
        Assert.AreEqual((ushort)310, result.Value!.Value.TemperatureKelvin);
        Assert.AreEqual(7, api.Slot); Assert.AreEqual("nvme-slot-7", reader.Alias);
        Assert.IsTrue(api.Handle!.IsClosed); Assert.AreEqual(1, api.Opens); Assert.AreEqual(1, api.Queries);
        Assert.IsTrue(api.Input!.All(b => b == 0)); Assert.IsTrue(api.Output!.All(b => b == 0));
        Assert.AreEqual("NvmeReadAlreadyAttempted", reader.ReadOnce(default).Reason);
        Assert.AreEqual(1, api.Opens); Assert.AreEqual(1, api.Queries);
    }

    [TestMethod]
    [DataRow(5, "NvmeOpenAccessDenied")]
    [DataRow(2, "NvmeSelectedSlotUnavailable")]
    [DataRow(21, "NvmeSelectedSlotUnavailable")]
    [DataRow(1, "NvmeOpenInvalidFunction")]
    [DataRow(50, "NvmeOpenNotSupported")]
    [DataRow(87, "NvmeOpenInvalidParameter")]
    [DataRow(1234, "NvmeOpenFailed")]
    public void DeniedOpenNeverQueriesRetriesOrElevates(int code, string reason)
    {
        using var api = new FakeApi { OpenError = code }; var reader = Reader(api);
        Assert.AreEqual(reason, reader.ReadOnce(default).Reason); Assert.IsTrue(api.Handle!.IsClosed);
        reader.ReadOnce(default); Assert.AreEqual(1, api.Opens); Assert.AreEqual(0, api.Queries);
    }

    [TestMethod]
    [DataRow(5, "NvmeQueryAccessDenied")]
    [DataRow(21, "NvmeQueryNotReady")]
    [DataRow(1234, "NvmeQueryFailed")]
    [DataRow(1, "NvmeQueryInvalidFunction")]
    [DataRow(50, "NvmeQueryNotSupported")]
    [DataRow(87, "NvmeQueryInvalidParameter")]
    public void QueryFailureKeepsFixedNativeCauseWithoutFallbackOrRetainedBuffers(int code, string reason)
    {
        using var api = new FakeApi { QueryError = code }; var reader = Reader(api);
        Assert.AreEqual(reason, reader.ReadOnce(default).Reason);
        Assert.IsTrue(api.Handle!.IsClosed); Assert.AreEqual(1, api.Opens); Assert.AreEqual(1, api.Queries);
        Assert.IsTrue(api.Input!.All(b => b == 0)); Assert.IsTrue(api.Output!.All(b => b == 0));
        Assert.AreEqual("NvmeReadAlreadyAttempted", reader.ReadOnce(default).Reason);
        Assert.AreEqual(1, api.Opens); Assert.AreEqual(1, api.Queries);
    }

    [TestMethod]
    [DataRow("query-error")]
    [DataRow("corrupt")]
    [DataRow("cancel-open")]
    [DataRow("cancel-query")]
    public void MidReadErrorsAndCancellationAlwaysCloseAndCannotRetry(string fault)
    {
        using var cancel = new CancellationTokenSource();
        using var api = new FakeApi { QueryError = fault == "query-error" ? 5 : 0, Corrupt = fault == "corrupt" };
        if (fault == "cancel-open") { api.OnOpen = cancel.Cancel; }
        if (fault == "cancel-query") { api.OnQuery = cancel.Cancel; }
        var reader = Reader(api);
        if (fault.StartsWith("cancel", StringComparison.Ordinal)) { Assert.ThrowsExactly<OperationCanceledException>(() => reader.ReadOnce(cancel.Token)); }
        else { Assert.AreEqual(fault == "corrupt" ? "NvmeResponseInvalid" : "NvmeQueryAccessDenied", reader.ReadOnce(default).Reason); }
        Assert.IsTrue(api.Handle!.IsClosed);
        if (api.Input is not null) { Assert.IsTrue(api.Input.All(b => b == 0)); Assert.IsTrue(api.Output!.All(b => b == 0)); }
        Assert.AreEqual("NvmeReadAlreadyAttempted", reader.ReadOnce(default).Reason); Assert.AreEqual(1, api.Opens);
    }

    [TestMethod]
    public async Task PreCancellationAndConcurrentCallsDoNotLeakOrCreateAnotherOpen()
    {
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        using var api = new FakeApi { OnQuery = () => { entered.Set(); if (!release.Wait(TimeSpan.FromSeconds(5))) { throw new TimeoutException(); } } };
        var reader = Reader(api); using var cancel = new CancellationTokenSource(); cancel.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => reader.ReadOnce(cancel.Token)); Assert.AreEqual(0, api.Opens);
        var read = Task.Run(() => reader.ReadOnce(default));
        try
        {
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(5)));
            Assert.AreEqual("NvmeReadAlreadyAttempted", reader.ReadOnce(default).Reason); Assert.IsFalse(api.Handle!.IsClosed);
        }
        finally { release.Set(); }
        Assert.IsNotNull((await read).Value); Assert.IsTrue(api.Handle!.IsClosed); Assert.AreEqual(1, api.Opens);
    }

    [TestMethod]
    [DataRow(0u, 560u, true)]
    [DataRow(64u, 584u, true)]
    [DataRow(39u, 560u, false)]
    [DataRow(4294967280u, 560u, false)]
    [DataRow(40u, 559u, false)]
    [DataRow(40u, 4097u, false)]
    public void ActualCompiledDescriptorValidationHandlesRelocationBoundsAndOverflow(uint offset, uint returned, bool valid)
    {
        var bytes = ReplyBytes(); if (offset != 0) { BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), offset); }
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(32), 123); // Not a generic error status.
        if (valid) { Assert.AreEqual(512, WindowsNvmeHealthReader.ValidatedPayload(bytes, returned).Length); }
        else { Assert.ThrowsExactly<ArgumentException>(() => WindowsNvmeHealthReader.ValidatedPayload(bytes, returned).ToArray()); }
        foreach (var field in new[] { 0, 4, 8, 12, 28 })
        {
            var bad = ReplyBytes(); BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(field), 0);
            Assert.ThrowsExactly<ArgumentException>(() => WindowsNvmeHealthReader.ValidatedPayload(bad, 560).ToArray());
        }
        Assert.ThrowsExactly<ArgumentException>(() => WindowsNvmeHealthReader.ValidatedPayload([], 0).ToArray());
    }

    [TestMethod]
    public async Task SourceSnapshotIsCapturedOnceWithoutRestampingOrEnteringLiveHistory()
    {
        using var api = new FakeApi(); var source = Source(Reader(api));
        await using var model = new MainViewModel(source);
        await model.LoadAsync(default); model.FlushGpuPresentation();
        Assert.AreEqual(DashboardState.Ready, model.State); Assert.HasCount(8, model.StorageHealthCards);
        var snapshot = source.StorageHealth; var cards = model.StorageHealthCards;
        StringAssert.Contains(model.StorageHealthSummary, "Startup snapshot - not Live");
        StringAssert.Contains(model.StorageHealthSummary, "Supplied test data");
        for (var i = 0; i < 20; i++) { await model.LoadAsync(default); }
        Assert.AreSame(snapshot, source.StorageHealth); Assert.AreSame(cards, model.StorageHealthCards);
        Assert.AreEqual(1, api.Opens); Assert.AreEqual(1, api.Queries); Assert.AreEqual(21, model.HistoryFrameCount);
        Assert.IsFalse(model.HistoryMetrics.Any(id => id.StartsWith("storage.nvme.", StringComparison.Ordinal)));
        Assert.AreEqual(0L, cards[0].Observation!.Sequence);
        await model.StopAsync(); model.FlushGpuPresentation(); Assert.HasCount(0, model.StorageHealthCards);
    }

    [TestMethod]
    [DataRow(0, "NotProvided", 8)]
    [DataRow(1, "NvmeQueryInvalidFunction", 0)]
    [DataRow(50, "NvmeQueryNotSupported", 0)]
    [DataRow(87, "NvmeQueryInvalidParameter", 0)]
    public async Task StorageDiagnosticSurvivesSafetyStopWithoutKeepingSensorValues(int error, string reason, int available)
    {
        using var api = new FakeApi { QueryError = error };
        // The retained ISO timestamp can itself contain "36.85" seconds.
        // Fix only UTC in this fixture and still inspect the entire diagnostic for leaked values.
        var clock = new DiagnosticClock();
        var model = new MainViewModel(Source(Reader(api), clock), clock);
        try
        {
            Assert.AreEqual("No accepted storage health diagnostic.", model.StorageHealthDetails);
            await model.LoadAsync(default); model.FlushGpuPresentation();
            StringAssert.Contains(model.StorageHealthDetails, "Startup source diagnostic; not Live.");
            var changed = new List<string?>();
            model.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
            await model.StopForMonitoringGuardAsync("CpuBudgetExceeded"); model.FlushGpuPresentation();
            var terminal = model.StorageHealthDetails;
            StringAssert.Contains(terminal, "Historical diagnostic only; no current storage values or saved session.");
            StringAssert.Contains(terminal, $"available {available}; N/A {8 - available}");
            StringAssert.Contains(terminal, $"reason {reason}");
            Assert.HasCount(0, model.StorageHealthCards);
            Assert.IsFalse(terminal.Contains("nvme-slot-", StringComparison.Ordinal));
            Assert.IsFalse(terminal.Contains("36.85", StringComparison.Ordinal));
            Assert.IsTrue(terminal.Length < 768);
            Assert.IsTrue(changed.Contains(nameof(MainViewModel.StorageHealthDetails)));
            await model.StopAsync(); Assert.AreEqual(terminal, model.StorageHealthDetails);
            Assert.AreEqual(1, api.Opens); Assert.AreEqual(1, api.Queries);
        }
        finally { await model.DisposeAsync(); }
        Assert.AreEqual("No accepted storage health diagnostic.", model.StorageHealthDetails);
    }

    [TestMethod]
    public async Task DeferredStorageSnapshotUsesSecondRealFrameAndDoesNotRetryOrInventHealth()
    {
        using var api = new FakeApi(); var source = Source(Reader(api));
        source.DeferInitialStorageHealth = true;
        var first = await source.ReadAsync(default);
        Assert.AreEqual(0L, first[0].Sequence); Assert.IsNull(source.StorageHealth); Assert.AreEqual(0, api.Opens);
        var second = await source.ReadAsync(default);
        var health = source.StorageHealth!;
        Assert.AreEqual(1L, second[0].Sequence); Assert.AreEqual(1L, health.Sequence);
        Assert.IsTrue(health.Observations.All(row => row.CaptureStarted >= second.Min(item => item.CaptureStarted)));
        using var wire = new MemoryStream();
        await CollectorProtocol.WriteReplyAsync(wire, new(1, Guid.NewGuid(), second.ToArray(), StorageHealth: health), default);
        wire.Position = 0; Assert.IsNotNull((await CollectorProtocol.ReadReplyAsync(wire, default)).StorageHealth);
        await source.ReadAsync(default); Assert.AreSame(health, source.StorageHealth); Assert.AreEqual(1, api.Opens);
    }

    [TestMethod]
    public async Task AccessDeniedProducesEightExplicitMissingValuesWithoutBlockingCpuRam()
    {
        using var api = new FakeApi { OpenError = 5 }; var source = Source(Reader(api));
        Assert.HasCount(2, await source.ReadAsync(default));
        Assert.IsTrue(source.StorageHealth!.Observations.All(o => o.Measurement.Value is null && o.Measurement.Reason == "NvmeOpenAccessDenied"));
        await source.ReadAsync(default); Assert.AreEqual(1, api.Opens); Assert.AreEqual(0, api.Queries);
    }

    [TestMethod]
    public void ProfilesRequireAnExplicitBoundedSlotAndPreserveLegacyDefaults()
    {
        foreach (var name in new[] { CollectorProfile.CpuRamName, CollectorProfile.CombinedName, CollectorProfile.PdhDiskName, CollectorProfile.PdhGpuDiskName })
        { Assert.ThrowsExactly<ArgumentException>(() => CollectorProfile.Parse(name, name == CollectorProfile.CpuRamName ? null : @"C:\", 0)); }
        foreach (var slot in new int?[] { null, -1, 8, int.MaxValue })
        { Assert.ThrowsExactly<ArgumentException>(() => CollectorProfile.Parse(CollectorProfile.HealthName, @"C:\", slot)); }
        var health = CollectorProfile.Parse(CollectorProfile.HealthName, @"C:\", 0);
        var hardware = CollectorProfile.Parse(CollectorProfile.HardwareName, @"C:\", 7);
        Assert.IsTrue(health.IncludesStorageHealth); Assert.IsFalse(health.IncludesPerformanceCounters);
        Assert.IsTrue(hardware.IncludesGpuMemory); Assert.IsTrue(hardware.IncludesGpuPerformanceCounters);
        Assert.AreSame(CollectorProfile.CpuRam, CollectorProfile.Parse(null, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Reader(new FakeApi(), 8));
    }

    [TestMethod]
    public async Task FullBoundedCounterInventoryAndHealthReplyFitsAndKeepsOriginalProvenance()
    {
        using var api = new FakeApi(); var frame = await Source(Reader(api)).ReadAsync(default);
        var first = frame[0]; var now = Stopwatch.GetTimestamp(); var utc = DateTimeOffset.UtcNow;
        var values = CollectorProfile.Parse(CollectorProfile.CombinedName, @"C:\").Capabilities.Select(cap => new MetricObservation(first.SessionId,
            "local-system", "0.1.0-dev", cap, 0, first.CaptureStarted, first.CaptureCompleted, first.TimestampFrequency, null, 0,
            new(cap.MetricId, 0, cap.Unit, utc, first.ProviderId, MeasurementQuality.Synthetic))).ToArray();
        var health = Health(first, now, utc);
        var counters = Enumerable.Range(0, 256).Select(i => new PerformanceCounterReading(PerformanceCounterKind.GpuEngineInstance,
            $"engine-instance-{i:000}", new("gpu.engine.instance.utilization", 0, "%", utc, "Windows.PDH/v1", MeasurementQuality.Synthetic))).ToArray();
        var inventory = new GpuInventorySnapshot(first.SessionId, first.ProviderId, now, now, Stopwatch.Frequency, utc,
            MeasurementQuality.Synthetic, true, Enumerable.Range(0, 8).Select(i => new GpuAdapterInfo($"adapter-{i}", new string('x', 128), false, false, false)).ToArray());
        var reply = new CollectorProtocol.Reply(1, Guid.NewGuid(), values, inventory,
            new(first.SessionId, first.ProviderId, 0, now, now, Stopwatch.Frequency, utc, MeasurementQuality.Synthetic, counters), health);
        using var wire = new MemoryStream(); await CollectorProtocol.WriteReplyAsync(wire, reply, default);
        Assert.IsTrue(wire.Length <= CollectorProtocol.MaximumMessageBytes + 4); Console.WriteLine($"Maximum supplied combined payload bytes={wire.Length - 4}");
        wire.Position = 0; var actual = (await CollectorProtocol.ReadReplyAsync(wire, default)).StorageHealth!;
        Assert.AreEqual(utc, actual.Observations[0].Measurement.TimestampUtc); Assert.AreEqual(0L, actual.Sequence);
        Assert.AreEqual(MeasurementQuality.Synthetic, actual.SourceQuality); Assert.HasCount(8, actual.Observations);
    }

    [TestMethod]
    [DataRow("schema")]
    [DataRow("extra-value")]
    [DataRow("owner")]
    [DataRow("alias")]
    [DataRow("observation-schema")]
    [DataRow("private-field")]
    public async Task WireRejectsCorruptHealthInsteadOfPublishingIt(string fault)
    {
        using var api = new FakeApi(); var source = Source(Reader(api)); var frame = (await source.ReadAsync(default)).ToArray();
        var reply = new CollectorProtocol.Reply(1, Guid.NewGuid(), frame, StorageHealth: source.StorageHealth);
        var root = JsonSerializer.SerializeToNode(reply)!; var health = root["StorageHealth"]!;
        switch (fault)
        {
            case "schema": health["SchemaVersion"] = 2; break;
            case "extra-value": health["Observations"]!.AsArray().Add(health["Observations"]![0]!.DeepClone()); break;
            case "owner": health["SessionId"] = Guid.NewGuid(); break;
            case "alias": health["Observations"]![0]!["DeviceAlias"] = "private-host"; break;
            case "observation-schema": health["Observations"]![0]!["SchemaVersion"] = 2; break;
            case "private-field": health["PrivatePath"] = "private-data"; break;
        }
        var bytes = Encoding.UTF8.GetBytes(root.ToJsonString()); using var wire = new MemoryStream();
        var size = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(size, bytes.Length); wire.Write(size); wire.Write(bytes); wire.Position = 0;
        if (fault is "schema" or "extra-value" or "observation-schema")
        { await Assert.ThrowsExactlyAsync<InvalidDataException>(async () => await CollectorProtocol.ReadReplyAsync(wire, default)); }
        else if (fault == "private-field")
        { await Assert.ThrowsExactlyAsync<JsonException>(async () => await CollectorProtocol.ReadReplyAsync(wire, default)); }
        else { await Assert.ThrowsAsync<ArgumentException>(async () => await CollectorProtocol.ReadReplyAsync(wire, default)); }
    }

    [TestMethod]
    public async Task OwnedFixtureSendsHealthOnceRetainsOriginalInstanceAndClearsOnConfirmedStop()
    {
        await using var source = Isolated("health"); await using var model = new MainViewModel(source);
        await model.LoadAsync(default); var first = source.StorageHealth; Assert.IsNotNull(first);
        await model.LoadAsync(default); Assert.AreSame(first, source.StorageHealth);
        Assert.HasCount(8, model.StorageHealthCards); Assert.AreEqual(2, model.HistoryFrameCount);
        await model.StopAsync(); Assert.IsNull(source.StorageHealth); Assert.HasCount(0, model.StorageHealthCards);
        Assert.IsFalse(source.CleanupPending); Assert.AreEqual(0, source.LastExitCode);
    }

    [TestMethod]
    public async Task OptOutAndGetterHangRejectPublicationAndConfirmOnlyOwnedWorkerExit()
    {
        await using (var source = Isolated("health", false))
        { await Assert.ThrowsExactlyAsync<IOException>(async () => await source.ReadAsync(default)); Assert.IsFalse(source.CleanupPending); Assert.IsNull(source.StorageHealth); }
        await using (var source = Isolated("health-getter-hang"))
        {
            await Assert.ThrowsExactlyAsync<IOException>(async () => await source.ReadAsync(default));
            Assert.AreEqual(CollectorWorker.DeadlineExitCode, source.LastExitCode); Assert.IsFalse(source.CleanupPending); Assert.IsNull(source.StorageHealth);
        }
    }

    [TestMethod]
    public async Task CompiledStoragePanelBindsRealCardsAndOriginalTimestampWithoutShowingWindow()
    {
        // A single WPF pump owns load, layout, deferred close and disposal.
        // A watchdog on the same dispatcher cannot detect a blocked STA.
        var stage = "start";
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                var check = dispatcher.InvokeAsync(async () =>
                {
                    try { await CheckStoragePanelAsync(value => Volatile.Write(ref stage, value)); }
                    finally { dispatcher.BeginInvokeShutdown(System.Windows.Threading.DispatcherPriority.Background); }
                }).Task.Unwrap();
                System.Windows.Threading.Dispatcher.Run();
                check.GetAwaiter().GetResult();
                completion.TrySetResult();
            }
            catch (Exception error) { completion.TrySetException(error); }
        }) { IsBackground = true, Name = "Storage panel WPF test" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        try { await completion.Task.WaitAsync(TimeSpan.FromSeconds(15)); }
        catch (TimeoutException) { Assert.Fail($"Storage panel timed out during {Volatile.Read(ref stage)}."); }
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(2)));
    }

    private static async Task CheckStoragePanelAsync(Action<string> stage)
    {
        stage("fixture load");
        using var api = new FakeApi(); await using var model = new MainViewModel(Source(Reader(api)));
        await model.LoadAsync(default); model.FlushGpuPresentation();
        stage("construct window");
        var window = new MainWindow(model);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        try
        {
            var content = (System.Windows.FrameworkElement)window.Content;
            foreach (var width in new[] { 560, 960 })
            {
                stage($"layout and bindings at {width}");
                content.Measure(new System.Windows.Size(width, 1800)); content.Arrange(new System.Windows.Rect(0, 0, width, 1800)); content.UpdateLayout();
                Assert.IsFalse(window.IsVisible);
                var items = (System.Windows.Controls.ItemsControl)window.FindName("StorageHealthItems");
                Assert.AreEqual(8, items.Items.Count); Assert.AreSame(model.StorageHealthCards[0], items.Items[0]);
                var text = (System.Windows.Controls.TextBlock)window.FindName("StorageHealthSummaryText");
                Assert.AreEqual(model.StorageHealthSummary, text.Text);
                var details = (System.Windows.Controls.TextBlock)window.FindName("StorageHealthDetailsText");
                Assert.AreEqual(model.StorageHealthDetails, details.Text);
                StringAssert.Contains(text.Text, "Startup snapshot - not Live");
                Assert.AreEqual(text.Text, new System.Windows.Automation.Peers.TextBlockAutomationPeer(text).GetName());
            }
        }
        finally
        {
            stage("request close");
            window.DataContext = null; window.Close();
            stage("await Closed");
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            stage("dispose and shut down dispatcher");
        }
    }

    private static StorageHealthSnapshot Health(MetricObservation first, long at, DateTimeOffset utc) => new(first.SessionId, first.ProviderId,
        first.Sequence, MeasurementQuality.Synthetic, NvmeHealthDecoder.Project(new(0, 310, 90, 10, 2, 100, 0, 0), first.SessionId,
            "nvme-slot-0", first.Sequence, at, at, first.TimestampFrequency, utc, MeasurementQuality.Synthetic));
    private static WindowsNvmeHealthReader Reader(FakeApi api, int slot = 0) => new(slot, api, MeasurementQuality.Synthetic);
    private sealed class DiagnosticClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 13, 1, 2, 3, TimeSpan.Zero);
    }
    private static WindowsObservationProvider Source(WindowsNvmeHealthReader reader, TimeProvider? time = null) => new(new SystemReader(), time ?? TimeProvider.System, Guid.NewGuid(),
        TimeSpan.FromSeconds(5), includeBattery: false)
    { NvmeReader = reader };
    private static IsolatedObservationProvider Isolated(string mode, bool enabled = true)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "CollectorFixture", "Nexalyt.CollectorFixture.exe");
        return new(path, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))), "fixture/" + mode,
            WindowsObservationProvider.CpuMemoryPowerCapabilities, TimeSpan.FromSeconds(5), enableStorageHealth: enabled);
    }
    private static byte[] ReplyBytes()
    {
        var bytes = new byte[4096];
        foreach (var (offset, value) in new (int, uint)[] { (0, 48), (4, 48), (8, 3), (12, 2), (24, 40), (28, 512) })
        { BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), value); }
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(49), 310); bytes[51] = 90; bytes[52] = 10;
        return bytes;
    }
    private sealed class FakeApi : IWindowsNvmeApi, IDisposable
    {
        public int Opens, Queries, Slot;
        public uint DeviceBus = 17;
        public readonly List<uint> Properties = [];
        public readonly List<byte[]> Buffers = [];
        public int OpenError, QueryError;
        public bool Corrupt;
        public Action? OnOpen, OnQuery;
        public SafeFileHandle? Handle;
        public void Dispose() => Handle?.Dispose();
        public byte[]? Input, Output;
        public SafeFileHandle Open(int selectedSlot, out int error)
        { Opens++; Slot = selectedSlot; error = OpenError; Handle = new((nint)(error == 0 ? 123 : -1), ownsHandle: false); OnOpen?.Invoke(); return Handle; }
        public int Query(SafeFileHandle handle, byte[] input, byte[] output, out uint returned, out int error)
        {
            Assert.AreSame(Handle, handle); Assert.IsFalse(handle.IsClosed); Queries++; Input = input; Output = output;
            Buffers.Add(input); Buffers.Add(output);
            var property = BinaryPrimitives.ReadUInt32LittleEndian(input); Properties.Add(property);
            if (property == 0)
            {
                Assert.AreEqual(12, input.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(output, 40);
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(4), 40);
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(28), DeviceBus);
                OnQuery?.Invoke(); returned = 40; error = QueryError; return error == 0 ? 1 : 0;
            }
            Assert.AreEqual(1u, BinaryPrimitives.ReadUInt32LittleEndian(input.AsSpan(44))); ReplyBytes().CopyTo(output, 0);
            if (Corrupt) { output[0] = 0; }
            OnQuery?.Invoke(); returned = 560; error = QueryError; return error == 0 ? 1 : 0;
        }
    }
    [TestMethod]
    [DataRow(1u, false, false, null, 1)]
    [DataRow(9u, false, false, null, 1)]
    [DataRow(9u, true, false, "NvmeVolumeMappingUnconfirmed", 0)]
    [DataRow(9u, false, true, "NvmeDeviceIdentityChanged", 1)]
    public void MappedNvmeUsesTheResolvedDiskAndFencesRemapping(uint number, bool ambiguous, bool changed, string? reason, int queries)
    {
        var api = new MappedApi(number, ambiguous, changed);
        var reader = new WindowsNvmeHealthReader(@"C:\", api, MeasurementQuality.Synthetic);
        var result = reader.ReadOnce(default, number, new("Fixture Disk", 100_000, 17));
        Assert.AreEqual(reason, result.Reason);
        Assert.AreEqual(queries, api.SmartQueries);
        Assert.AreEqual(ambiguous ? (uint?)null : number, api.OpenedNumber);
        Assert.IsTrue(api.Volume.IsClosed);
        Assert.AreEqual(!ambiguous, api.Disk.IsClosed);
        Assert.AreEqual("NvmeReadAlreadyAttempted", reader.ReadOnce(default).Reason);
    }

    [TestMethod]
    public void SecondaryNvmeRequiresItsOwnIdentityAndMatchingDescriptor()
    {
        var api = new MappedApi(1, false, false);
        var reader = new WindowsNvmeHealthReader(@"C:\", api, MeasurementQuality.Synthetic);
        var result = reader.ReadIdentifiedDisk(new(1, 17, 0, 100_000, "Fixture Disk"), default);
        Assert.IsNull(result.Reason);
        Assert.AreEqual(1u, api.OpenedNumber);
        Assert.AreEqual(1, api.SmartQueries);
        Assert.IsFalse(api.Volume.IsClosed);
        Assert.IsTrue(api.Disk.IsClosed);

        var wrong = new MappedApi(2, false, false);
        var other = new WindowsNvmeHealthReader(@"C:\", wrong, MeasurementQuality.Synthetic);
        Assert.AreEqual("NvmeDeviceIdentityUnconfirmed",
            other.ReadIdentifiedDisk(new(1, 17, 0, 100_000, "Fixture Disk"), default).Reason);
        Assert.AreEqual(0, wrong.SmartQueries);
    }

    private sealed class MappedApi(uint number, bool ambiguous, bool changed) : IWindowsNvmeMappingApi
    {
        internal SafeFileHandle Volume { get; } = new(77, ownsHandle: false);
        internal SafeFileHandle Disk { get; } = new(78, ownsHandle: false);
        internal uint? OpenedNumber { get; private set; }
        internal int SmartQueries { get; private set; }
        private int _extents;
        public SafeFileHandle Open(int selectedSlot, out int error) => throw new AssertFailedException("Unexpected slot fallback");
        public SafeFileHandle OpenVolume(string root, out int error) { Assert.AreEqual(@"C:\", root); error = 0; return Volume; }
        public SafeFileHandle OpenMappedDisk(uint selected, out int error)
        { Assert.IsFalse(Volume.IsClosed); OpenedNumber = selected; error = 0; return Disk; }
        public int ReadIdentity(SafeFileHandle handle, uint request, byte[] output, out uint returned)
        {
            if (request == WindowsNvmeApi.VolumeExtentsIoctl)
            {
                Assert.AreSame(Volume, handle);
                BinaryPrimitives.WriteUInt32LittleEndian(output, ambiguous ? 2u : 1u);
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(8), ++_extents > 1 && changed ? number + 1 : number);
                BinaryPrimitives.WriteInt64LittleEndian(output.AsSpan(16), 4096);
                BinaryPrimitives.WriteInt64LittleEndian(output.AsSpan(24), 8192);
                returned = 32;
            }
            else
            {
                Assert.AreEqual(WindowsNvmeApi.DeviceNumberIoctl, request);
                Assert.AreSame(Disk, handle);
                BinaryPrimitives.WriteUInt32LittleEndian(output, 7);
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(4), number);
                returned = 12;
            }
            return 1;
        }
        public int Query(SafeFileHandle handle, byte[] input, byte[] output, out uint returned, out int error)
        {
            Assert.AreSame(Disk, handle);
            Assert.IsFalse(Volume.IsClosed);
            error = 0;
            if (BinaryPrimitives.ReadUInt32LittleEndian(input) == 0)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(output, 40);
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(4), 64);
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(16), 40);
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(28), 17);
                "Fixture Disk\0"u8.CopyTo(output.AsSpan(40));
                returned = 64;
            }
            else
            {
                Assert.AreEqual(50u, BinaryPrimitives.ReadUInt32LittleEndian(input));
                Assert.AreEqual(1u, BinaryPrimitives.ReadUInt32LittleEndian(input.AsSpan(44)));
                SmartQueries++;
                ReplyBytes().CopyTo(output, 0);
                returned = 560;
            }
            return 1;
        }
    }

    private sealed class SystemReader : IWindowsSystemReader
    {
        public WindowsReadResult<CpuSnapshot> ReadCpu() => new(value: new(new(100, 1000, 500), 1));
        public WindowsReadResult<PhysicalMemorySnapshot> ReadPhysicalMemory() => new(value: new(100, 25));
        public WindowsReadResult<BatterySnapshot> ReadBattery() => new(value: new(0, 50, 1));
    }
}

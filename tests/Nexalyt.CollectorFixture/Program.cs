using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests.CollectorFixture;

// Test executable ONLY. No Windows reader, native imports, hardware, file writes, network or descendants.
internal static class Program
{
    public static async Task<int> Main()
    {
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        if (Guid.TryParseExact(Environment.GetEnvironmentVariable(CollectorWorker.StartupEnvironmentVariable), "N", out var nonce))
        {
            if (Environment.GetEnvironmentVariable("NEXALYT_RECORDING_FIXTURE") is { } storageMode)
            {
                long? acknowledged = null; var committed = 0;
                return RecordingWorker.RunHost(() => (command =>
                {
                    if (command.Op == RecordingProtocol.Operation.Begin && storageMode == "begin-blocked") { Thread.Sleep(Timeout.Infinite); }
                    if (command.Op == RecordingProtocol.Operation.Append && storageMode == "parentloss")
                    { output.WriteByte(0xEE); output.Flush(); Thread.Sleep(Timeout.Infinite); }
                    if (command.Op == RecordingProtocol.Operation.Append && storageMode == "blocked") { Thread.Sleep(Timeout.Infinite); }
                    var reply = new RecordingProtocol.Reply(1, command.RequestId);
                    return command.Op switch
                    {
                        RecordingProtocol.Operation.Begin => reply with { WriterState = RecordingWriterState.Recording },
                        RecordingProtocol.Operation.Append => Acknowledge(command, reply),
                        RecordingProtocol.Operation.Finish => reply with { WriterState = RecordingWriterState.SavedVerified, Acknowledged = acknowledged, Committed = committed },
                        RecordingProtocol.Operation.List => reply with { Items = [] },
                        _ => reply with { Error = RecordingStoreError.InvalidOperation },
                    };
                    RecordingProtocol.Reply Acknowledge(RecordingProtocol.Command value, RecordingProtocol.Reply response)
                    {
                        using var data = JsonDocument.Parse(value.Frame!); acknowledged = data.RootElement.GetProperty("sequence").GetInt64(); committed++;
                        return response with { Acknowledged = storageMode == "wrong-ack" ? acknowledged + 1 : acknowledged };
                    }
                }, new RecordingFixtureOwner(storageMode)), input, output, nonce);
            }
            if (Environment.GetEnvironmentVariable("NEXALYT_FIXTURE_FACTORY") is "one-thread" or "one-thread-hang")
            {
                // This dedicated test child only; never change the parent/testhost or OS pool settings.
                if (!ThreadPool.SetMinThreads(1, 1) || !ThreadPool.SetMaxThreads(1, 1)) { return 98; }
                var read = input.GetType().GetMethod(nameof(Stream.ReadAsync), [typeof(Memory<byte>), typeof(CancellationToken)]);
                Console.Error.WriteLine("StdinReadAsync=" + read?.DeclaringType?.FullName);
            }
            if (Environment.GetEnvironmentVariable(CollectorProfile.ProfileEnvironmentVariable) is { } selected)
            {
                var profile = CollectorProfile.Parse(selected, Environment.GetEnvironmentVariable(CollectorProfile.VolumeEnvironmentVariable),
                    Environment.GetEnvironmentVariable(CollectorProfile.NvmeSlotEnvironmentVariable) is { Length: 1 } slot && slot[0] is >= '0' and <= '7' ? slot[0] - '0' : null);
                // Test-only slow bootstrap BEFORE worker/watchdog startup;no volume is opened.
                if (profile.VolumeRoot == @"Y:\") { await Task.Delay(TimeSpan.FromSeconds(3)); }
                var source = new PowerProvider("profile", profile);
                if (profile.VolumeRoot == @"Z:\")
                {
                    // Untrusted supplied-data peer:prove the PARENT read deadline independently ofchild watchdog.
                    var hello = await CollectorProtocol.ReadStartupAsync(input, default);
                    if (hello.Nonce != nonce || hello.ProviderId != source.Id) { return CollectorWorker.ProtocolExitCode; }
                    await CollectorProtocol.WriteStartupAsync(output, hello, default);
                    var request = await CollectorProtocol.ReadRequestAsync(input, default);
                    await Task.Delay(TimeSpan.FromSeconds(5));
                    var values = await source.ReadAsync(default);
                    await CollectorProtocol.WriteReplyAsync(output, new(1, request.RequestId, values.ToArray()), default);
                    source.Dispose();
                    return 0;
                }
                var result = await CollectorWorker.RunHostAsync(() => source, WindowsObservationProvider.ProviderId, input, output,
                    nonce, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10));
                return source.Disposals == 1 ? result : 96;
            }
            var publication = Environment.GetEnvironmentVariable("NEXALYT_FIXTURE_FACTORY");
            Stream workerOutput = publication is "publication-startup" or "publication-read"
                ? new HeldPublicationStream(output, publication == "publication-startup" ? 1 : 2) : output;
            ManagedProvider? created = null;
            var code = await CollectorWorker.RunHostAsync(() => created = CreateBootstrapProvider(output), "fixture/bootstrap", input, workerOutput,
                nonce, Environment.GetEnvironmentVariable("NEXALYT_FIXTURE_FACTORY") == "dispose-hang"
                    ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(500));
            return created?.Disposals == 1 ? code : 96;
        }
        var session = Guid.NewGuid();
        long sequence = 0;
        var slowClose = false;
        try
        {
            while (true)
            {
                var request = await CollectorProtocol.ReadRequestAsync(input, CancellationToken.None);
                var mode = request.ProviderId["fixture/".Length..];
                slowClose = mode == "slow-close";
                if (IntelCpuAdvancedSensors.IsFixtureSource(request.ProviderId))
                {
                    var provider = new IntelAdvancedFixture(request.ProviderId);
                    return await CollectorWorker.RunAsync(provider, input, output, request, TimeSpan.FromSeconds(2));
                }
                if (mode.StartsWith("health", StringComparison.Ordinal))
                {
                    using var healthProvider = new HealthProvider(mode);
                    return await CollectorWorker.RunAsync(healthProvider, input, output, request,
                        mode == "health-getter-hang" ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(3));
                }
                if (mode.StartsWith("counter", StringComparison.Ordinal))
                {
                    var provider = new CounterProvider(mode);
                    if (mode.StartsWith("counter-forged-", StringComparison.Ordinal))
                    {
                        // Intentionally bypass the writer's owner validation: exercise the parent trust boundary.
                        while (true)
                        {
                            var observations = (await provider.ReadAsync(CancellationToken.None)).ToArray();
                            var bytes = JsonSerializer.SerializeToUtf8Bytes(new CollectorProtocol.Reply(1, request.RequestId,
                                observations, PerformanceCounters: provider.PerformanceCounters));
                            var header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
                            await output.WriteAsync(header); await output.WriteAsync(bytes); await output.FlushAsync();
                            request = await CollectorProtocol.ReadRequestAsync(input, CancellationToken.None);
                        }
                    }
                    return await CollectorWorker.RunAsync(provider, input, output, request,
                        mode == "counter-getter-hang" ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(3));
                }
                if (mode is "power" or "storage" or "storage-hang" or "gpu" or "gpu-hang" or "gpu-forged")
                {
                    return await CollectorWorker.RunAsync(new PowerProvider(mode), input, output, request,
                    mode is "storage-hang" or "gpu-hang" ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(3));
                }
                if (mode is "managed" or "managed-hang" or "managed-caller-owned" or "parent-loss")
                {
                    // Test-only last-resort self-exit: even a failing parent-loss assertion must not leave a fixture forever.
                    using var failsafe = new Timer(_ => Environment.Exit(99), null, TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan);
                    using var source = new ManagedProvider(request, output);
                    var result = await CollectorWorker.RunAsync(source, input, output, request,
                        mode == "managed-hang" ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(10));
                    return source.Disposals == 0 ? result : 96; // RunAsync retains caller ownership.
                }
                if (mode == "supervisor") { return await RunSupervisorAsync(request, input, output); }
                if (mode == "hang") { await Task.Delay(Timeout.Infinite); }
                if (mode == "crash") { return 17; }
                if (mode == "stderr") { await Console.Error.WriteAsync(new string('x', 256 * 1024)); await Console.Error.FlushAsync(); }
                if (mode is "oversize" or "negative" or "truncated" or "json")
                {
                    var header = new byte[4];
                    BinaryPrimitives.WriteInt32LittleEndian(header, mode switch
                    {
                        "oversize" => CollectorProtocol.MaximumMessageBytes + 1,
                        "negative" => -1,
                        "truncated" => 10,
                        _ => 1,
                    });
                    await output.WriteAsync(header);
                    if (mode is "truncated" or "json") { await output.WriteAsync(Encoding.UTF8.GetBytes("{")); }
                    await output.FlushAsync();
                    if (mode == "oversize") { await Task.Delay(Timeout.Infinite); }
                    return 0;
                }

                var capability = new MetricCapability("fixture.value", "%", "supplied-only", "test-only");
                var current = mode == "replay" ? 0 : sequence++;
                if (mode == "cancel-drain" && current > 0) { await Task.Delay(250); }
                var measurement = new Measurement(capability.MetricId, mode == "missing" ? null : 0, "%", DateTimeOffset.UtcNow,
                    request.ProviderId, mode == "missing" ? MeasurementQuality.Unavailable : MeasurementQuality.Synthetic,
                    mode == "missing" ? "FixtureMissing" : "FixtureOnly");
                var observation = new MetricObservation(session, "fixture", "1", capability, current, current, current,
                    1000, null, 0, measurement);
                var reply = new CollectorProtocol.Reply(CollectorProtocol.Version,
                    mode == "correlation" ? Guid.NewGuid() : request.RequestId, [observation]);
                await CollectorProtocol.WriteReplyAsync(output, reply, CancellationToken.None);
                if (mode == "late") { await Task.Delay(Timeout.Infinite); }
            }
        }
        catch (EndOfStreamException) { if (slowClose) { await Task.Delay(900); } return 0; }
    }

    private sealed class IntelAdvancedFixture(string id) : IObservationProvider
    {
        private readonly Guid _session = Guid.NewGuid();
        private long _sequence;

        public string Id => id;
        public IReadOnlyList<MetricCapability> Capabilities { get; } = IntelCpuAdvancedSensors.CreateCatalog(2, 3);

        public async ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken token)
        {
            var sequence = _sequence++;
            if (id.EndsWith("/hang", StringComparison.Ordinal) && sequence > 0)
            { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
            if (id.EndsWith("/fault", StringComparison.Ordinal) && sequence > 0)
            { throw new IOException("FixtureFault"); }

            var tick = Stopwatch.GetTimestamp();
            var utc = DateTimeOffset.UtcNow;
            var quality = id.EndsWith("/forged", StringComparison.Ordinal)
                ? MeasurementQuality.Measured : MeasurementQuality.Synthetic;
            return Capabilities.Select(metric =>
            {
                var warmup = sequence == 0 && metric.Unit == "MHz";
                return new MetricObservation(_session, "cpu-package-00", "fixture-v1", metric, sequence, tick, tick,
                    Stopwatch.Frequency, warmup || metric.Unit == "°C" ? null : Stopwatch.Frequency, 0,
                    new Measurement(metric.MetricId, warmup ? null : metric.Unit switch { "°C" => 51d, "W" => 13d, _ => 830d },
                        metric.Unit, utc, Id, warmup ? MeasurementQuality.Unavailable : quality, IntelCpuAdvancedSensors.FixtureMarker));
            }).ToArray();
        }
    }

    private static ManagedProvider CreateBootstrapProvider(Stream output)
    {
        switch (Environment.GetEnvironmentVariable("NEXALYT_FIXTURE_FACTORY"))
        {
            case "forbidden": Environment.Exit(97); break; // A rejected handshake must never reach this marker.
            case "throw": throw new IOException("FixtureFactoryFault");
            case "hang":
            case "one-thread-hang":
                Console.Error.WriteLine("FactoryEntered");
                Thread.Sleep(Timeout.Infinite);
                break;
        }
        return new ManagedProvider(new(1, Guid.NewGuid(), "fixture/bootstrap"), output);
    }

    // A test parent, NOT a collector. It creates exactly one fixture then crashes itself on the next request.
    private static async Task<int> RunSupervisorAsync(CollectorProtocol.Request request, Stream input, Stream output)
    {
        var executable = Environment.ProcessPath!;
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable)));
        await using var child = new IsolatedObservationProvider(executable, hash, "fixture/parent-loss", [PidCapability], TimeSpan.FromSeconds(20));
        var marker = (await child.ReadAsync(CancellationToken.None)).Single();
        var measurement = new Measurement(PidCapability.MetricId, marker.Measurement.Value, PidCapability.Unit,
            DateTimeOffset.UtcNow, request.ProviderId, MeasurementQuality.Synthetic, "OwnedFixturePid");
        var observation = new MetricObservation(Guid.NewGuid(), "fixture", "1", PidCapability, 0, 0, 0, 1000, null, 0, measurement);
        await CollectorProtocol.WriteReplyAsync(output, new(1, request.RequestId, [observation]), CancellationToken.None);
        await CollectorProtocol.ReadRequestAsync(input, CancellationToken.None);
        Environment.Exit(31); // Deliberately bypasses child.DisposeAsync: proves the child's own EOF containment.
        return 31;
    }

    private static readonly MetricCapability PidCapability = new("fixture.pid", "count", "supplied-only", "test-only");

    private sealed class RecordingFixtureOwner(string mode) : IDisposable
    { public void Dispose() { if (mode == "close-blocked") { Thread.Sleep(Timeout.Infinite); } } }

    private sealed class ManagedProvider(CollectorProtocol.Request first, Stream output) : IObservationProvider, IDisposable
    {
        private readonly Guid _session = Guid.NewGuid();
        private long _sequence;
        public int Disposals { get; private set; }
        public void Dispose()
        {
            Disposals++;
            if (Environment.GetEnvironmentVariable("NEXALYT_FIXTURE_FACTORY") == "dispose-hang") { Thread.Sleep(Timeout.Infinite); }
            if (Environment.GetEnvironmentVariable("NEXALYT_FIXTURE_FACTORY") == "dispose-throw") { throw new IOException("FixtureCloseFailed"); }
        }
        public string Id => first.ProviderId;
        public IReadOnlyList<MetricCapability> Capabilities { get; } = [first.ProviderId == "fixture/parent-loss"
            ? PidCapability : new("fixture.value", "%", "supplied-only", "test-only")];

        public async ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var capability = Capabilities[0];
            var measurement = new Measurement(capability.MetricId, Id == "fixture/parent-loss" ? Environment.ProcessId : 0,
                capability.Unit, DateTimeOffset.UtcNow, Id, MeasurementQuality.Synthetic, "ManagedFixtureOnly");
            var sequence = _sequence++;
            var observation = new MetricObservation(_session, "fixture", "1", capability, sequence, sequence, sequence, 1000, null, 0, measurement);
            if (Id == "fixture/parent-loss")
            {
                // Controlled fault injection: observable marker BEFORE this provider blocks inside the real worker.
                await CollectorProtocol.WriteReplyAsync(output, new(1, first.RequestId, [observation]), CancellationToken.None);
                Thread.Sleep(Timeout.Infinite);
            }
            if (Id == "fixture/managed-hang") { Thread.Sleep(Timeout.Infinite); }
            return Array.AsReadOnly<MetricObservation>([observation]);
        }
    }

    // Supplied-data source ONLY. No Windows/Pdh reader or native API is constructed.
    private sealed class CounterProvider(string mode) : IObservationProvider, IPerformanceCounterSnapshotProvider
    {
        private readonly long _origin = Stopwatch.GetTimestamp();
        private readonly Guid _session = Guid.NewGuid();
        private long _sequence;
        private PerformanceCounterSnapshot? _snapshot;
        public string Id => "fixture/" + mode;
        public IReadOnlyList<MetricCapability> Capabilities { get; } = [new("fixture.value", "%", "supplied-only", "test-only")];
        public PerformanceCounterSnapshot? PerformanceCounters
        {
            get
            {
                if (mode == "counter-getter-hang" || (mode == "counter-second-hang" && _sequence > 1)) { Thread.Sleep(Timeout.Infinite); }
                return _snapshot;
            }
        }
        public ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var sequence = _sequence++;
            var started = mode == "counter-forged-overlap" ? _origin : Stopwatch.GetTimestamp(); var utc = DateTimeOffset.UtcNow;
            var observation = new MetricObservation(_session, "fixture", "1", Capabilities[0], sequence, started, started,
                Stopwatch.Frequency, null, 0, new("fixture.value", 0, "%", utc, Id, MeasurementQuality.Synthetic, "FixtureOnly"));
            var measuredAt = mode == "counter-forged-old-value" ? utc.AddSeconds(-10) : utc;
            var readings = Enumerable.Range(0, mode == "counter-max" ? 256 : 1).Select(index =>
                new PerformanceCounterReading(PerformanceCounterKind.GpuEngineInstance, $"engine-instance-{index:000}",
                    new("gpu.engine.instance.utilization", index == 0 ? 0 : 1, "%", measuredAt, "Windows.PDH/v1", MeasurementQuality.Synthetic))).ToArray();
            _snapshot = mode is "counter-missing" or "counter-forged-overlap" && sequence == 1 ? null : new(
                mode == "counter-forged-session" ? Guid.NewGuid() : _session,
                mode == "counter-forged-provider" ? "fixture/other" : Id,
                mode == "counter-forged-sequence" ? sequence + 1 : sequence,
                started, mode == "counter-forged-future" ? started + Stopwatch.Frequency * 30 : Stopwatch.GetTimestamp(),
                mode == "counter-forged-frequency" ? 1000 : Stopwatch.Frequency,
                mode == "counter-forged-old-utc" ? utc.AddSeconds(-10) : utc,
                MeasurementQuality.Synthetic, mode == "counter-forged-old-utc" ? [] : readings);
            return ValueTask.FromResult<IReadOnlyList<MetricObservation>>(Array.AsReadOnly<MetricObservation>([observation]));
        }
    }
    // Controlled fault: bytes are visible to parent but the selected FlushAsync never completes.
    // Only this dedicated fixture child uses the stream; the existing watchdog must bound it.
    private sealed class HeldPublicationStream(Stream inner, int heldFlush) : Stream
    {
        private int _flushes;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override async Task FlushAsync(CancellationToken cancellationToken)
        {
            await inner.FlushAsync(cancellationToken);
            if (++_flushes == heldFlush) { await Task.Delay(Timeout.Infinite, cancellationToken); }
        }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => inner.WriteAsync(buffer, cancellationToken);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private sealed class PowerProvider(string mode = "power", CollectorProfile? profile = null) : IObservationProvider, IGpuInventoryProvider, IPerformanceCounterSnapshotProvider, IStorageHealthSnapshotProvider, IDisposable
    {
        private readonly WindowsObservationProvider _source = profile is not null
            ? (profile.IncludesStorageHealth ? CollectorProfile.Parse(CollectorProfile.CombinedName, profile.VolumeRoot) : profile).Compose(new PowerReader(), TimeProvider.System, Guid.NewGuid(), profile.IsCombined ? new VolumeReader() : null,
                profile.IsCombined ? new DisplayReader(false) : null)
            : new(new PowerReader(), TimeProvider.System,
            Guid.NewGuid(), TimeSpan.FromSeconds(5), includePower: true, volumeReader: mode == "power" ? null : new VolumeReader(mode == "storage-hang"),
            gpuReader: mode.StartsWith("gpu", StringComparison.Ordinal) ? new DisplayReader(mode == "gpu-hang") : null);
        public int Disposals { get; private set; }
        public PerformanceCounterSnapshot? PerformanceCounters { get; private set; }
        public StorageHealthSnapshot? StorageHealth { get; private set; }
        public void Dispose()
        {
            Disposals++; PerformanceCounters = null; StorageHealth = null;
            // Controlled supplied-data fault selection only;this executable never opens a volume/query.
            if (profile?.IncludesPerformanceCounters == true && profile.VolumeRoot == @"X:\") { throw new IOException("FixtureCloseFailed"); }
        }
        public string Id => profile is not null ? WindowsObservationProvider.ProviderId : "fixture/" + mode;
        public GpuInventorySnapshot? GpuInventory => _source.GpuInventory is not { } source ? null : new(mode == "gpu-forged" ? Guid.NewGuid() : source.SessionId, Id,
            source.CaptureStarted, source.CaptureCompleted, source.TimestampFrequency, source.TimestampUtc,
            source.Quality == MeasurementQuality.Measured ? MeasurementQuality.Synthetic : source.Quality, source.IsTruncated, source.Adapters);
        public IReadOnlyList<MetricCapability> Capabilities => _source.Capabilities;
        public async ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken token)
        {
            //3s bootstrap plus1.2s supplied read must succeed with a fresh2s read allowance.
            if (profile?.VolumeRoot == @"Y:\") { await Task.Delay(TimeSpan.FromMilliseconds(1200), token); }
            var values = await _source.ReadAsync(token);
            var result = values.Select(value => new MetricObservation(value.SessionId, "fixture", "1",
                value.Capability, value.Sequence, value.CaptureStarted, value.CaptureCompleted, value.TimestampFrequency,
                value.IntervalTicks, value.DiscardedReadCount,
                new Measurement(value.Capability.MetricId, value.Measurement.Value, value.Capability.Unit,
                    value.Measurement.TimestampUtc, Id, value.Measurement.Quality == MeasurementQuality.Measured
                        ? MeasurementQuality.Synthetic : value.Measurement.Quality, value.Measurement.Reason ?? "SuppliedPowerOnly"))).ToArray();
            if (profile?.IncludesStorageHealth == true && StorageHealth is null)
            {
                var first = result[0]; var at = Stopwatch.GetTimestamp(); var utc = DateTimeOffset.UtcNow;
                StorageHealth = new(first.SessionId, Id, first.Sequence, MeasurementQuality.Synthetic,
                    StorageHealthSnapshot.Capabilities.Select(cap => new MetricObservation(first.SessionId, "nvme-slot-" + profile.NvmeSlot,
                        "decoder-v1", cap, first.Sequence, at, at, Stopwatch.Frequency, null, 0,
                        new(cap.MetricId, 0, cap.Unit, utc, "nvme-health/v1", MeasurementQuality.Synthetic, "FixtureOnly"))).ToArray());
            }
            if (profile?.IncludesPerformanceCounters == true)
            {
                // Supplied contract ONLY,not PdhReader/native/accuracy evidence. Real reader covered by managed FakeApi unit tests.
                var first = result[0]; var utc = DateTimeOffset.UtcNow; var started = Stopwatch.GetTimestamp();
                var readings = new List<PerformanceCounterReading> {
                    new(PerformanceCounterKind.DiskReadBytesPerSecond, "disk-00", new("storage.physical.read.rate", 1024, "B/s", utc, "Windows.PDH/v1", MeasurementQuality.Synthetic)),
                    new(PerformanceCounterKind.DiskWriteBytesPerSecond, "disk-00", new("storage.physical.write.rate", 0, "B/s", utc, "Windows.PDH/v1", MeasurementQuality.Synthetic)) };
                if (profile.IncludesGpuPerformanceCounters)
                { readings.Add(new(PerformanceCounterKind.GpuEngineInstance, "engine-instance-000", new("gpu.engine.instance.utilization", 0, "%", utc, "Windows.PDH/v1", MeasurementQuality.Synthetic))); }
                if (profile.IncludesGpuMemory)
                {
                    readings.Add(new(PerformanceCounterKind.GpuDedicatedBytes, "gpu-memory-00", new("gpu.adapter.memory.dedicated.usage", 0, "B", utc, "Windows.PDH/v1", MeasurementQuality.Synthetic)));
                    readings.Add(new(PerformanceCounterKind.GpuSharedBytes, "gpu-memory-00", new("gpu.adapter.memory.shared.usage", 0, "B", utc, "Windows.PDH/v1", MeasurementQuality.Synthetic)));
                }
                PerformanceCounters = new(first.SessionId, Id, first.Sequence, started, Stopwatch.GetTimestamp(), Stopwatch.Frequency,
                    utc, MeasurementQuality.Synthetic, readings);
            }
            return Array.AsReadOnly(result);
        }
    }

    private sealed class HealthProvider(string mode) : IObservationProvider, IStorageHealthSnapshotProvider, IDisposable
    {
        private readonly PowerProvider _source = new("power");
        private StorageHealthSnapshot? _health;
        public void Dispose() { _health = null; _source.Dispose(); }
        public string Id => "fixture/" + mode;
        public IReadOnlyList<MetricCapability> Capabilities => _source.Capabilities;
        public StorageHealthSnapshot? StorageHealth
        {
            get { if (mode == "health-getter-hang") { Thread.Sleep(Timeout.Infinite); } return _health; }
        }
        public async ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken token)
        {
            var values = await _source.ReadAsync(token);
            var frame = values.Select(item => new MetricObservation(item.SessionId, item.DeviceAlias, item.ProviderVersion,
                item.Capability, item.Sequence, item.CaptureStarted, item.CaptureCompleted, item.TimestampFrequency,
                item.IntervalTicks, item.DiscardedReadCount, new(item.Capability.MetricId, item.Measurement.Value,
                    item.Capability.Unit, item.Measurement.TimestampUtc, Id, item.Measurement.Quality, item.Measurement.Reason))).ToArray();
            if (_health is null)
            {
                var first = frame[0]; var started = Stopwatch.GetTimestamp(); var utc = DateTimeOffset.UtcNow;
                var health = StorageHealthSnapshot.Capabilities.Select(cap => new MetricObservation(first.SessionId,
                    "nvme-slot-0", "decoder-v1", cap, first.Sequence, started, started, Stopwatch.Frequency, null, 0,
                    new(cap.MetricId, 0, cap.Unit, utc, "nvme-health/v1", MeasurementQuality.Synthetic, "FixtureOnly"))).ToArray();
                _health = new(first.SessionId, Id, first.Sequence, MeasurementQuality.Synthetic, health);
            }
            return Array.AsReadOnly(frame);
        }
    }

    private sealed class PowerReader : IWindowsSystemReader
    {
        private int _reads;
        public WindowsReadResult<CpuSnapshot> ReadCpu() => new(value: new(new CpuCounters(100, 1000, 500), 1));
        public WindowsReadResult<PhysicalMemorySnapshot> ReadPhysicalMemory() => new(value: new(100, 25));
        public WindowsReadResult<BatterySnapshot> ReadBattery() => new(value: ++_reads == 1 ? new(8, 50, 1) : new(0, 49, 0));
    }

    private sealed class VolumeReader(bool hang = false) : IVolumeSpaceReader
    {
        private int _reads;
        public WindowsReadResult<VolumeSpaceSnapshot> Read()
        {
            if (hang) { Thread.Sleep(Timeout.Infinite); }
            return new(value: new(1L << 40, ++_reads == 1 ? 256L << 30 : 128L << 30));
        }
    }

    private sealed class DisplayReader(bool hang) : IDisplayAdapterReader
    {
        public DisplayAdapterRead Read(uint index)
        {
            if (hang) { Thread.Sleep(Timeout.Infinite); }
            return index switch { 0 => new(true, "Supplied integrated display", 5), 1 => new(true, "Supplied discrete display", 0), _ => default };
        }
    }

}

using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class CollectorStartupTests
{
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "CollectorFixture", "Nexalyt.CollectorFixture.exe");
    private static readonly MetricCapability Capability = new("fixture.value", "%", "supplied-only", "test-only");
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void MemoryAndDiskProfileUsesExistingCountersWithoutNvmeSelectionOrProbe()
    {
        var profile = CollectorProfile.Parse(CollectorProfile.PdhMemoryName, @"C:\");
        Assert.IsTrue(profile.IsCombined); Assert.IsTrue(profile.IncludesPerformanceCounters); Assert.IsTrue(profile.IncludesGpuMemory);
        Assert.IsFalse(profile.IncludesStorageHealth); Assert.IsNull(profile.NvmeSlot);
        Assert.ThrowsExactly<ArgumentException>(() => CollectorProfile.Parse(CollectorProfile.PdhMemoryName, @"C:\", 0));
        CollectionAssert.AreEqual(CollectorProfile.Parse(CollectorProfile.CombinedName, @"C:\").Capabilities.ToArray(), profile.Capabilities.ToArray());
    }

    [TestMethod]
    public async Task CompleteDeploymentHandshakeRoundtripLocksArtifactsUntilConfirmedStop()
    {
        var (deployment, hashes) = CopyDeployment();
        await using var provider = new IsolatedObservationProvider(deployment, "fixture/bootstrap", [Capability], TimeSpan.FromSeconds(5));
        Assert.IsFalse(provider.CleanupPending);
        var completedReads = 0;
        var readWatch = new Stopwatch();
        double? firstReadMs = null;
        double? maximumReadMs = null;
        try
        {
            for (; completedReads < 25; completedReads++)
            {
                readWatch.Restart();
                var item = (await provider.ReadAsync(CancellationToken.None)).Single();
                readWatch.Stop();
                if (completedReads == 0) { firstReadMs = readWatch.Elapsed.TotalMilliseconds; }
                maximumReadMs = Math.Max(maximumReadMs ?? 0, readWatch.Elapsed.TotalMilliseconds);
                Assert.AreEqual(completedReads, item.Sequence);
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            TestContext.WriteLine($"Fixture roundtrip failed: completedReads={completedReads}; attemptMs={readWatch.Elapsed.TotalMilliseconds:F1}; " +
                $"firstReadMs={firstReadMs?.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"}; " +
                $"maxCompletedReadMs={maximumReadMs?.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"}; error={error.GetType().Name}; " +
                $"stage={provider.LastReadFailure?.Stage ?? "unknown"}; cause={provider.LastReadFailure?.Cause ?? "unknown"}; " +
                $"readMs={provider.LastReadFailure?.ElapsedMilliseconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"}; " +
                $"retired={provider.IsRetired}; cleanupPending={provider.CleanupPending}; exitCode={provider.LastExitCode?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"}. " +
                "Attempt time includes failure cleanup; fixture only, not native evidence.");
            throw;
        }
        TestContext.WriteLine($"Fixture roundtrip:25 reads; firstReadMs={firstReadMs:F1}; maxReadMs={maximumReadMs:F1}. Diagnostic, not a native startup qualification.");
        // Observe the real owned handles: image-file availability alone also depends on OS/filter readers.
        var artifacts = (FileStream[])typeof(IsolatedObservationProvider).GetField("_artifacts",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(provider)!;
        Assert.AreEqual(7, artifacts.Length);
        var handles = artifacts.Select(file => file.SafeFileHandle).ToArray();
        var child = (Process)typeof(IsolatedObservationProvider).GetField("_process",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(provider)!;
        var processHandle = child.SafeHandle;
        var pipeHandles = new[] { child.StandardInput.BaseStream, child.StandardOutput.BaseStream, child.StandardError.BaseStream }
            .Cast<FileStream>().Select(pipe => pipe.SafeFileHandle).ToArray();
        foreach (var name in hashes.Keys)
        {
            var path = Path.Combine(Path.GetDirectoryName(deployment.Executable)!, name);
            Assert.ThrowsExactly<IOException>(() => { using var write = OpenWriteProbe(path); });
            Assert.ThrowsExactly<IOException>(() => File.Move(path, path + ".moved"));
        }
        await provider.StopAsync();
        Assert.IsFalse(provider.CleanupPending);
        Assert.AreEqual(0, provider.LastExitCode);
        Assert.IsTrue(handles.All(handle => handle.IsClosed), "Every owned deployment handle must actually close.");
        Assert.IsTrue(processHandle.IsClosed, "Owned process handle must close after confirmed exit.");
        Assert.IsTrue(pipeHandles.All(handle => handle.IsClosed), "All three accessed stdio handles must close without waiting for GC.");
        foreach (var name in hashes.Keys)
        {
            using var write = OpenWriteProbe(Path.Combine(Path.GetDirectoryName(deployment.Executable)!, name));
        }
    }

    [TestMethod]
    [DataRow("Nexalyt.CollectorFixture.dll", false)]
    [DataRow("Nexalyt.CollectorFixture.runtimeconfig.json", false)]
    [DataRow("Nexalyt.CollectorFixture.deps.json", true)]
    [DataRow("Nexalyt.Modules.Telemetry.dll", false)]
    public async Task SidecarTamperingOrMissingFileRejectsBeforeLaunchAndReleasesLocks(string name, bool missing)
    {
        var (deployment, hashes) = CopyDeployment();
        var path = Path.Combine(Path.GetDirectoryName(deployment.Executable)!, name);
        if (missing) { File.Move(path, path + ".held"); }
        else { await File.AppendAllTextAsync(path, "tampered"); }
        await using var provider = new IsolatedObservationProvider(deployment, "fixture/bootstrap", [Capability], TimeSpan.FromSeconds(5));
        await Assert.ThrowsExactlyAsync<IOException>(async () => await provider.ReadAsync(CancellationToken.None));
        Assert.IsTrue(provider.IsRetired);
        Assert.IsFalse(provider.CleanupPending);
        Assert.IsNull(provider.LastExitCode, "Rejected deployment must not start a worker.");
        Assert.AreEqual("ArtifactVerification", provider.LastReadFailure!.Value.Stage);
        Assert.IsTrue(double.IsFinite(provider.LastReadFailure.Value.ElapsedMilliseconds));
        foreach (var file in hashes.Keys.Where(file => File.Exists(Path.Combine(Path.GetDirectoryName(path)!, file))))
        {
            using var write = OpenWriteProbe(Path.Combine(Path.GetDirectoryName(path)!, file));
        }
    }

    [TestMethod]
    public async Task RejectedHandshakeRetainsBoundedFailureDiagnosticAfterCleanup()
    {
        var (deployment, _) = CopyDeployment();
        await using var provider = new IsolatedObservationProvider(deployment, "fixture/wrong", [Capability], TimeSpan.FromSeconds(5));
        await Assert.ThrowsExactlyAsync<IOException>(async () => await provider.ReadAsync(CancellationToken.None));
        var failure = provider.LastReadFailure!.Value;
        Assert.AreEqual("StartupHandshake", failure.Stage);
        Assert.AreEqual("IoFailure", failure.Cause);
        Assert.IsTrue(double.IsFinite(failure.ElapsedMilliseconds) && failure.ElapsedMilliseconds >= 0);
        Assert.IsNull(failure.NativeErrorCode);
        Assert.IsFalse(provider.CleanupPending);
        Assert.AreEqual(CollectorWorker.ProtocolExitCode, provider.LastExitCode);
        await provider.StopAsync();
        Assert.AreEqual(failure, provider.LastReadFailure.Value);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await provider.ReadAsync(CancellationToken.None));
    }

    [TestMethod]
    [DataRow("Nexalyt.CollectorFixture.runtimeconfig.dev.json")]
    [DataRow("hostfxr.dll")]
    public async Task UnexpectedRuntimeInputsAreRejectedBeforeLaunch(string name)
    {
        var (deployment, _) = CopyDeployment();
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(deployment.Executable)!, name), "fixture-only");
        await using var provider = new IsolatedObservationProvider(deployment, "fixture/bootstrap", [Capability], TimeSpan.FromSeconds(5));
        await Assert.ThrowsExactlyAsync<IOException>(async () => await provider.ReadAsync(CancellationToken.None));
        Assert.IsNull(provider.LastExitCode);
        Assert.IsFalse(provider.CleanupPending);
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(16L * 1024 * 1024 + 1)]
    public async Task ArtifactSizeBoundsRejectBeforeLaunch(long size)
    {
        var (deployment, _) = CopyDeployment();
        using (var file = OpenWriteProbe(Path.Combine(Path.GetDirectoryName(deployment.Executable)!, "Nexalyt.Domain.dll")))
        {
            file.SetLength(size); // Fault injection into this test's NEW copy, never existing/user data.
        }
        await using var provider = new IsolatedObservationProvider(deployment, "fixture/bootstrap", [Capability], TimeSpan.FromSeconds(5));
        await Assert.ThrowsExactlyAsync<IOException>(async () => await provider.ReadAsync(CancellationToken.None));
        Assert.IsNull(provider.LastExitCode);
        Assert.IsFalse(provider.CleanupPending);
        using var write = OpenWriteProbe(deployment.Executable);
    }

    [TestMethod]
    public void PartialManifestAndNativeExeOnlyDowngradeAreRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new CollectorDeployment(Fixture, new Dictionary<string, string>()));
        var collidingNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in new[] { "Nexalyt.Modules.Telemetry.exe", "Nexalyt.Modules.Telemetry.dll",
            "Nexalyt.Modules.Telemetry.deps.json", "Nexalyt.Modules.Telemetry.runtimeconfig.json",
            "Nexalyt.Contracts.dll", "Nexalyt.Domain.dll", "unreviewed.dll" })
        {
            collidingNames.Add(name, new string('0', 64));
        }
        Assert.ThrowsExactly<ArgumentException>(() => new CollectorDeployment(
            Path.Combine(Path.GetDirectoryName(Fixture)!, "Nexalyt.Modules.Telemetry.exe"), collidingNames));
        Assert.ThrowsExactly<ArgumentException>(() => new IsolatedObservationProvider(
            Path.Combine(Path.GetDirectoryName(Fixture)!, "Nexalyt.CollectorHost.exe"), new string('0', 64),
            "windows-system/v1", [Capability], TimeSpan.FromSeconds(2)));
    }

    [TestMethod]
    [DataRow(@"\\uncontacted.invalid\share\host.exe")]
    [DataRow(@"\\?\D:\host.exe")]
    [DataRow(@"\\.\D:\host.exe")]
    [DataRow(@"D:\host.exe:stream.exe")]
    [DataRow(@"D:\ambiguous.\host.exe")]
    [DataRow(@"D:\ambiguous \host.exe")]
    public void NonlocalNamespacesAndAmbiguousPathsRejectWithoutFilesystemAccess(string path)
    {
        var deploymentError = Assert.ThrowsExactly<ArgumentException>(() => new CollectorDeployment(path,
            new Dictionary<string, string>()));
        Assert.AreEqual("executable", deploymentError.ParamName, "Path must reject before manifest or I/O.");
        var transportError = Assert.ThrowsExactly<ArgumentException>(() => new IsolatedObservationProvider(path,
            new string('0', 64), "fixture/bootstrap", [Capability], TimeSpan.FromSeconds(2)));
        Assert.AreEqual("executable", transportError.ParamName);
    }

    [TestMethod]
    public async Task StartupSourceMismatchConfirmsChildExitAndReleasesDeployment()
    {
        var (deployment, _) = CopyDeployment();
        await using var provider = new IsolatedObservationProvider(deployment, "fixture/wrong", [Capability], TimeSpan.FromSeconds(5));
        await Assert.ThrowsExactlyAsync<IOException>(async () => await provider.ReadAsync(CancellationToken.None));
        Assert.AreEqual(CollectorWorker.ProtocolExitCode, provider.LastExitCode);
        Assert.IsFalse(provider.CleanupPending);
        await provider.StopAsync(); // Complete the owner's lifecycle even for an already-retired read.
        using var executableWrite = OpenWriteProbe(deployment.Executable);
        foreach (var suffix in new[] { ".runtimeconfig.json", ".deps.json" })
        {
            // These are not image sections; a retained Nexalyt FileShare.Read handle must still reject writes.
            using var write = OpenWriteProbe(Path.ChangeExtension(deployment.Executable, null) + suffix);
        }
    }

    [TestMethod]
    [DataRow("wrong-nonce", CollectorWorker.ProtocolExitCode)]
    [DataRow("wrong-provider", CollectorWorker.ProtocolExitCode)]
    [DataRow("no-startup", CollectorWorker.DeadlineExitCode)]
    [DataRow("eof", CollectorWorker.ParentLostExitCode)]
    public async Task StartupRejectsBeforeFactoryRuns(string fault, int exitCode)
    {
        var nonce = Guid.NewGuid();
        using var child = StartFixture(nonce, "forbidden");
        try
        {
            if (fault == "eof") { child.StandardInput.Close(); }
            else if (fault != "no-startup")
            {
                await CollectorProtocol.WriteStartupAsync(child.StandardInput.BaseStream, new(1,
                    fault == "wrong-nonce" ? Guid.NewGuid() : nonce,
                    fault == "wrong-provider" ? "wrong" : "fixture/bootstrap"), CancellationToken.None);
            }
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(7));
            Assert.AreEqual(exitCode, child.ExitCode, "Factory marker97 must never be reached.");
        }
        finally { await EndOwnedFixtureAsync(child); }
    }

    [TestMethod]
    [DataRow("throw", false, CollectorWorker.ProtocolExitCode)]
    [DataRow("hang", false, CollectorWorker.DeadlineExitCode)]
    [DataRow("hang", true, CollectorWorker.ParentLostExitCode)]
    public async Task FactoryFailureHangAndParentLossAreInsideGuard(string fault, bool closeParent, int exitCode)
    {
        var nonce = Guid.NewGuid();
        using var child = StartFixture(nonce, fault);
        try
        {
            await CollectorProtocol.WriteStartupAsync(child.StandardInput.BaseStream, new(1, nonce, "fixture/bootstrap"), CancellationToken.None);
            if (fault == "hang")
            {
                Assert.AreEqual("FactoryEntered", await child.StandardError.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
                if (closeParent) { child.StandardInput.Close(); }
            }
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(7));
            Assert.AreEqual(exitCode, child.ExitCode);
        }
        finally { await EndOwnedFixtureAsync(child); }
    }

    [TestMethod]
    public async Task ReadyChildDoesNotSampleWithoutRequestsAndIdleDeadlineEndsIt()
    {
        var nonce = Guid.NewGuid();
        using var child = StartFixture(nonce, "normal");
        try
        {
            var hello = new CollectorProtocol.Startup(1, nonce, "fixture/bootstrap");
            await CollectorProtocol.WriteStartupAsync(child.StandardInput.BaseStream, hello, CancellationToken.None);
            Assert.AreEqual(hello, await CollectorProtocol.ReadStartupAsync(child.StandardOutput.BaseStream, CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(5)));
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(CollectorWorker.IdleExitCode, child.ExitCode);
            Assert.AreEqual(-1, child.StandardOutput.BaseStream.ReadByte(),
                "No measurement is emitted without an explicit read.");
        }
        finally { await EndOwnedFixtureAsync(child); }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SinglePoolThreadCannotStarveStartupOrParentLoss(bool hangFactory)
    {
        var nonce = Guid.NewGuid();
        using var child = StartFixture(nonce, hangFactory ? "one-thread-hang" : "one-thread");
        try
        {
            var declaration = await child.StandardError.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
            TestContext.WriteLine($"Installed runtime stdin dispatch: {declaration}; child ThreadPool max1; no native reader.");
            Assert.AreEqual("StdinReadAsync=System.IO.Stream", declaration);
            var hello = new CollectorProtocol.Startup(1, nonce, "fixture/bootstrap");
            await CollectorProtocol.WriteStartupAsync(child.StandardInput.BaseStream, hello, CancellationToken.None);
            if (hangFactory)
            {
                Assert.AreEqual("FactoryEntered", await child.StandardError.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
            }
            else
            {
                Assert.AreEqual(hello, await CollectorProtocol.ReadStartupAsync(child.StandardOutput.BaseStream, CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(5)));
                var request = new CollectorProtocol.Request(1, Guid.NewGuid(), "fixture/bootstrap");
                await CollectorProtocol.WriteRequestAsync(child.StandardInput.BaseStream, request, CancellationToken.None);
                var reply = await CollectorProtocol.ReadReplyAsync(child.StandardOutput.BaseStream, CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(5));
                Assert.AreEqual(request.RequestId, reply.RequestId);
                Assert.AreEqual(MeasurementQuality.Synthetic, reply.Observations.Single().Measurement.Quality);
            }
            child.StandardInput.Close();
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(hangFactory ? CollectorWorker.ParentLostExitCode : 0, child.ExitCode);
            Assert.IsTrue(child.WaitForExit(0), "Confirm owned kernel exit,not only pipe closure.");
        }
        finally { await EndOwnedFixtureAsync(child); }
    }

    [TestMethod]
    [DataRow("zero", CollectorWorker.ProtocolExitCode)]
    [DataRow("oversize", CollectorWorker.ProtocolExitCode)]
    [DataRow("duplicate", CollectorWorker.ProtocolExitCode)]
    [DataRow("unknown", CollectorWorker.ProtocolExitCode)]
    [DataRow("truncated-header", CollectorWorker.ParentLostExitCode)]
    [DataRow("truncated-body", CollectorWorker.ParentLostExitCode)]
    public async Task DedicatedInputRejectsMalformedStartupWithoutFactoryOrReply(string fault, int expectedExit)
    {
        var nonce = Guid.NewGuid();
        using var child = StartFixture(nonce, "forbidden");
        try
        {
            var json = fault == "duplicate"
                ? $"{{\"Version\":1,\"Version\":1,\"Nonce\":\"{nonce:D}\",\"ProviderId\":\"fixture/bootstrap\"}}"
                : $"{{\"Version\":1,\"Nonce\":\"{nonce:D}\",\"ProviderId\":\"fixture/bootstrap\",\"Unexpected\":true}}";
            var payload = System.Text.Encoding.UTF8.GetBytes(json);
            var header = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(header, fault switch
            {
                "zero" => 0,
                "oversize" => 1025,
                "truncated-body" => payload.Length + 1,
                _ => payload.Length,
            });
            await child.StandardInput.BaseStream.WriteAsync(header.AsMemory(0, fault == "truncated-header" ? 2 : 4));
            if (fault is "duplicate" or "unknown" or "truncated-body") { await child.StandardInput.BaseStream.WriteAsync(payload); }
            child.StandardInput.Close();
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(7));
            Assert.AreEqual(expectedExit, child.ExitCode, "Factory marker97 must not be reached.");
            Assert.AreEqual(-1, child.StandardOutput.BaseStream.ReadByte(), "Rejected startup must not publish Ready or a sample.");
        }
        finally { await EndOwnedFixtureAsync(child); }
    }

    [TestMethod]
    public async Task FixtureResourceSampleUsesBoundedSequentialReadsAndConfirmsExit()
    {
        var nonce = Guid.NewGuid();
        using var child = StartFixture(nonce, "normal");
        // The fixture emits fixed stage markers just like the production worker.
        // Drain this redirected pipe too: 220 replies otherwise fill stderr and
        // correctly trigger the unchanged worker deadline instead of testing reads.
        var stderr = child.StandardError.ReadToEndAsync();
        try
        {
            var hello = new CollectorProtocol.Startup(1, nonce, "fixture/bootstrap");
            await CollectorProtocol.WriteStartupAsync(child.StandardInput.BaseStream, hello, CancellationToken.None);
            Assert.AreEqual(hello, await CollectorProtocol.ReadStartupAsync(child.StandardOutput.BaseStream, CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(5)));
            async Task Read(int index)
            {
                var request = new CollectorProtocol.Request(1, Guid.NewGuid(), "fixture/bootstrap");
                await CollectorProtocol.WriteRequestAsync(child.StandardInput.BaseStream, request, CancellationToken.None);
                var reply = await CollectorProtocol.ReadReplyAsync(child.StandardOutput.BaseStream, CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(5));
                Assert.AreEqual(request.RequestId, reply.RequestId);
                Assert.AreEqual(index, reply.Observations.Single().Sequence);
            }
            for (var index = 0; index < 20; index++) { await Read(index); }
            child.Refresh();
            var before = child.PrivateMemorySize64;
            var handles = child.HandleCount;
            var cpu = child.TotalProcessorTime;
            var watch = Stopwatch.StartNew();
            for (var index = 20; index < 220; index++) { await Read(index); }
            child.Refresh();
            TestContext.WriteLine($"Fixture only:200 reads; elapsedMs={watch.Elapsed.TotalMilliseconds:F1}; cpuMs={(child.TotalProcessorTime - cpu).TotalMilliseconds:F1}; privateBytes={before}->{child.PrivateMemorySize64}; handles={handles}->{child.HandleCount}. Diagnostic, not native/heap/endurance PASS.");
            child.StandardInput.Close();
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(0, child.ExitCode);
            var stages = await stderr.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.IsTrue(stages.Length < 32768); StringAssert.Contains(stages, "NXR:");
        }
        finally { await EndOwnedFixtureAsync(child); }
    }

    [TestMethod]
    [DataRow(CollectorProfile.CpuRamName)]
    [DataRow(CollectorProfile.CombinedName)]
    [DataRow(CollectorProfile.PdhDiskName)]
    [DataRow(CollectorProfile.PdhGpuDiskName)]
    [DataRow(CollectorProfile.HealthName)]
    [DataRow(CollectorProfile.HardwareName)]
    [DataRow(CollectorProfile.PdhMemoryName)]
    public async Task ExplicitProfileTravelsThroughVerifiedBootstrapWithExactCatalogAndNoNativeSources(string name)
    {
        var profile = CollectorProfile.Parse(name, name == CollectorProfile.CpuRamName ? null : @"c:\",
            name is CollectorProfile.HealthName or CollectorProfile.HardwareName ? 7 : null);
        var combined = profile.IsCombined;
        var (deployment, _) = CopyDeployment();
        await using var provider = new IsolatedObservationProvider(deployment, WindowsObservationProvider.ProviderId, profile.Capabilities,
            TimeSpan.FromSeconds(5), enableGpuInventory: combined, profile: profile, enablePerformanceCounters: profile.IncludesPerformanceCounters, enableStorageHealth: profile.IncludesStorageHealth);
        Assert.IsFalse(provider.CleanupPending); Assert.IsNull(provider.GpuInventory);
        var first = await provider.ReadAsync(CancellationToken.None);
        Assert.HasCount(combined ? 10 : 2, first);
        Assert.IsTrue(first.All(item => item.Measurement.Quality is MeasurementQuality.Synthetic or MeasurementQuality.Unavailable));
        if (combined)
        {
            var memory = first.Single(item => item.Capability.MetricId == "memory.physical.used.percent");
            var quantities = first.Where(item => item.Capability.Unit == "GiB" && item.Capability.MetricId.StartsWith("memory.physical.", StringComparison.Ordinal)).ToArray();
            Assert.HasCount(3, quantities);
            Assert.AreEqual(75 / 1073741824d, quantities.Single(item => item.Capability.MetricId == "memory.physical.used").Measurement.Value);
            Assert.IsTrue(quantities.All(item => item.Measurement.Quality == MeasurementQuality.Synthetic &&
                item.CaptureStarted == memory.CaptureStarted && item.CaptureCompleted == memory.CaptureCompleted &&
                item.Measurement.TimestampUtc == memory.Measurement.TimestampUtc));
        }
        Assert.AreEqual(combined, provider.GpuInventory is not null);
        var health = provider.StorageHealth;
        Assert.AreEqual(profile.IncludesStorageHealth, health is not null);
        if (health is not null) { Assert.AreEqual("nvme-slot-7", health.Observations[0].DeviceAlias); Assert.AreEqual(0L, health.Sequence); }
        var inventory = provider.GpuInventory;
        var second = await provider.ReadAsync(CancellationToken.None);
        Assert.AreEqual(first[0].SessionId, second[0].SessionId); Assert.AreEqual(1L, second[0].Sequence);
        Assert.AreSame(inventory, provider.GpuInventory);
        Assert.AreSame(health, provider.StorageHealth);
        Assert.AreEqual(profile.IncludesPerformanceCounters, provider.PerformanceCounters is not null);
        if (provider.PerformanceCounters is { } counters)
        {
            Assert.HasCount(profile.IncludesGpuMemory ? 5 : profile.IncludesGpuPerformanceCounters ? 3 : 2, counters.Readings);
            Assert.AreEqual(second[0].Sequence, counters.Sequence); Assert.AreEqual(second[0].SessionId, counters.SessionId);
            Assert.IsTrue(counters.Readings.All(item => item.Measurement.Quality == MeasurementQuality.Synthetic));
            Assert.AreEqual(profile.IncludesGpuPerformanceCounters, counters.Readings.Any(item => item.Kind == PerformanceCounterKind.GpuEngineInstance));
        }
        await provider.StopAsync(); Assert.AreEqual(0, provider.LastExitCode); Assert.IsFalse(provider.CleanupPending);
        Assert.ThrowsExactly<ArgumentException>(() => new IsolatedObservationProvider(deployment, WindowsObservationProvider.ProviderId,
            combined ? WindowsObservationProvider.CpuMemoryCapabilities : CollectorProfile.Parse(CollectorProfile.CombinedName, "C:\\").Capabilities,
            TimeSpan.FromSeconds(5), enableGpuInventory: combined, profile: profile));
    }

    [TestMethod]
    [DataRow("normal", false, 0)]
    [DataRow("normal", true, 0)]
    [DataRow("dispose-throw", true, CollectorWorker.ProtocolExitCode)]
    [DataRow("dispose-hang", true, CollectorWorker.DeadlineExitCode)]
    public async Task FactoryOwnsDisposalAtIdleEofAndExistingWatchdogContainsCloseFaults(string factory, bool read, int exit)
    {
        var nonce = Guid.NewGuid(); using var child = StartFixture(nonce, factory);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var stderr = child.StandardError.ReadToEndAsync();
        try
        {
            var hello = new CollectorProtocol.Startup(1, nonce, "fixture/bootstrap");
            await CollectorProtocol.WriteStartupAsync(child.StandardInput.BaseStream, hello, deadline.Token);
            Assert.AreEqual(hello, await CollectorProtocol.ReadStartupAsync(child.StandardOutput.BaseStream, deadline.Token));
            if (read)
            {
                await CollectorProtocol.WriteRequestAsync(child.StandardInput.BaseStream, new(1, Guid.NewGuid(), "fixture/bootstrap"), deadline.Token);
                _ = await CollectorProtocol.ReadReplyAsync(child.StandardOutput.BaseStream, deadline.Token);
            }
            child.StandardInput.Close();
            Assert.IsTrue(child.WaitForExit(5000)); Assert.AreEqual(exit, child.ExitCode);
            await stderr;
            // Fixture returns96 if factory result was not disposed exactly once on a normal return.
        }
        finally { await EndOwnedFixtureAsync(child); }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task EofDuringPublishedOutputKeepsReadDeadlineInsteadOfMisclassifyingCompletedProviderWork(bool read)
    {
        var nonce = Guid.NewGuid(); using var child = StartFixture(nonce, read ? "publication-read" : "publication-startup");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var stderr = child.StandardError.ReadToEndAsync();
        try
        {
            var hello = new CollectorProtocol.Startup(1, nonce, "fixture/bootstrap");
            await CollectorProtocol.WriteStartupAsync(child.StandardInput.BaseStream, hello, deadline.Token);
            Assert.AreEqual(hello, await CollectorProtocol.ReadStartupAsync(child.StandardOutput.BaseStream, deadline.Token));
            if (read)
            {
                await CollectorProtocol.WriteRequestAsync(child.StandardInput.BaseStream, new(1, Guid.NewGuid(), "fixture/bootstrap"), deadline.Token);
                _ = await CollectorProtocol.ReadReplyAsync(child.StandardOutput.BaseStream, deadline.Token);
            }
            // Exact controlled boundary: parent has the bytes, child is held inside FlushAsync.
            child.StandardInput.Close();
            Assert.IsTrue(child.WaitForExit(5000)); Assert.AreEqual(CollectorWorker.DeadlineExitCode, child.ExitCode);
            await stderr; // Fatal timeout is NOT normal provider disposal/cleanup qualification.
        }
        finally { await EndOwnedFixtureAsync(child); }
    }

    [TestMethod]
    public async Task SuppliedProviderRunAsyncRetainsCallerOwnership()
    {
        await using var source = new IsolatedObservationProvider(Fixture, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Fixture))),
            "fixture/managed-caller-owned", [Capability], TimeSpan.FromSeconds(5));
        _ = await source.ReadAsync(default); await source.StopAsync();
        Assert.AreEqual(0, source.LastExitCode); Assert.IsFalse(source.CleanupPending);
        // Child returns96 if worker disposed its caller-owned provider;the caller disposes it after RunAsync returns.
    }

    [TestMethod]
    public async Task CounterProfileRequiresMatchingOptInAndQueryCloseFailureCannotCountAsGracefulStop()
    {
        var (deployment, _) = CopyDeployment(); var profile = CollectorProfile.Parse(CollectorProfile.PdhDiskName, @"X:\");
        Assert.ThrowsExactly<ArgumentException>(() => new IsolatedObservationProvider(deployment, WindowsObservationProvider.ProviderId,
            profile.Capabilities, TimeSpan.FromSeconds(5), enableGpuInventory: true, profile: profile));
        var source = new IsolatedObservationProvider(deployment, WindowsObservationProvider.ProviderId,
            profile.Capabilities, TimeSpan.FromSeconds(5), enableGpuInventory: true, profile: profile, enablePerformanceCounters: true);
        _ = await source.ReadAsync(default); Assert.IsNotNull(source.PerformanceCounters);
        await Assert.ThrowsExactlyAsync<IOException>(() => source.StopAsync());
        Assert.IsNull(source.PerformanceCounters); Assert.AreEqual(CollectorWorker.ProtocolExitCode, source.LastExitCode);
        Assert.IsFalse(source.CleanupPending, "Process/pipe exit confirmed,not successful query disposal.");
        // The failed query close still rejects a normal Stop. Terminal window Close
        // can finish after the actual process and pipe ownership has been released.
        var dashboard = new Nexalyt.Desktop.MainViewModel(source);
        await dashboard.StopAsync();
        Assert.AreEqual(CollectorWorker.ProtocolExitCode, source.LastExitCode);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await source.DisposeAsync());
    }
    [TestMethod]
    public async Task SeparateBootstrapBudgetAllowsSlowBootstrapThenAFreshTwoSecondRead()
    {
        var (deployment, _) = CopyDeployment(); var profile = CollectorProfile.Parse(CollectorProfile.CombinedName, @"Y:\");
        await using var provider = new IsolatedObservationProvider(deployment, WindowsObservationProvider.ProviderId,
            profile.Capabilities, TimeSpan.FromSeconds(2), enableGpuInventory: true, profile: profile, startupTimeout: TimeSpan.FromSeconds(10));
        var clock = Stopwatch.StartNew();
        Assert.HasCount(10, await provider.ReadAsync(default));
        Assert.IsTrue(clock.Elapsed >= TimeSpan.FromSeconds(4), "Supplied3s bootstrap+1.2s read must exceed the old shared2s allowance.");
        Assert.IsTrue(provider.CleanupPending); Assert.IsNull(provider.LastReadFailure);
        Assert.HasCount(10, await provider.ReadAsync(default));
        await provider.StopAsync(); Assert.IsFalse(provider.CleanupPending); Assert.AreEqual(0, provider.LastExitCode);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task LegacySharedDeadlineAndExplicitExpiredBootstrapCannotAdmitLateReady(bool explicitBudget)
    {
        var (deployment, _) = CopyDeployment(); var profile = CollectorProfile.Parse(CollectorProfile.CombinedName, @"Y:\");
        await using var provider = new IsolatedObservationProvider(deployment, WindowsObservationProvider.ProviderId,
            profile.Capabilities, TimeSpan.FromSeconds(2), enableGpuInventory: true, profile: profile,
            startupTimeout: explicitBudget ? TimeSpan.FromSeconds(1) : null);
        await Assert.ThrowsExactlyAsync<TimeoutException>(async () => await provider.ReadAsync(default));
        Assert.IsTrue(provider.IsRetired); Assert.IsFalse(provider.CleanupPending); Assert.IsNotNull(provider.LastExitCode);
        Assert.AreEqual("StartupHandshake", provider.LastReadFailure!.Value.Stage);
        Assert.AreEqual("DeadlineExceeded", provider.LastReadFailure.Value.Cause); Assert.IsNull(provider.GpuInventory);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await provider.ReadAsync(default));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CallerCancellationOrStopDuringBootstrapCannotRestartOrLeaveOwnedWorker(bool stop)
    {
        var (deployment, _) = CopyDeployment(); var profile = CollectorProfile.Parse(CollectorProfile.CombinedName, @"Y:\");
        await using var provider = new IsolatedObservationProvider(deployment, WindowsObservationProvider.ProviderId,
            profile.Capabilities, TimeSpan.FromSeconds(2), enableGpuInventory: true, profile: profile, startupTimeout: TimeSpan.FromSeconds(10));
        using var cancel = new CancellationTokenSource(); var read = provider.ReadAsync(cancel.Token).AsTask();
        var wait = Stopwatch.StartNew();
        while (!provider.CleanupPending && !read.IsCompleted && wait.Elapsed < TimeSpan.FromSeconds(5)) { await Task.Delay(10); }
        Assert.IsTrue(provider.CleanupPending, "Exercise cancellation after the exact owned process starts.");
        if (stop) { await provider.StopAsync(); } else { await cancel.CancelAsync(); }
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await read);
        Assert.IsFalse(provider.CleanupPending); Assert.IsTrue(provider.IsRetired); Assert.IsNotNull(provider.LastExitCode);
        Assert.AreEqual("Cancelled", provider.LastReadFailure!.Value.Cause); Assert.IsNull(provider.GpuInventory);
    }

    [TestMethod]
    public async Task BootstrapOptInDoesNotExtendTheParentMeasurementDeadline()
    {
        var (deployment, _) = CopyDeployment(); var profile = CollectorProfile.Parse(CollectorProfile.CombinedName, @"Z:\");
        await using var provider = new IsolatedObservationProvider(deployment, WindowsObservationProvider.ProviderId,
            profile.Capabilities, TimeSpan.FromSeconds(2), enableGpuInventory: true, profile: profile, startupTimeout: TimeSpan.FromSeconds(10));
        await Assert.ThrowsExactlyAsync<TimeoutException>(async () => await provider.ReadAsync(default));
        Assert.AreEqual("RequestExchange", provider.LastReadFailure!.Value.Stage);
        Assert.AreEqual("DeadlineExceeded", provider.LastReadFailure.Value.Cause);
        Assert.IsTrue(provider.LastReadFailure.Value.ElapsedMilliseconds < 5000, "Peer delays5s;parent mustnot wait forbootstrap10s orpublishit.");
        Assert.IsFalse(provider.CleanupPending); Assert.IsNotNull(provider.LastExitCode); Assert.IsNull(provider.GpuInventory);
    }

    [TestMethod]
    public async Task ElapsedBootstrapExpiryRejectsEvenWhenTheTimerCallbackHasNotFired()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var began = Stopwatch.GetTimestamp() - Stopwatch.Frequency * 11;
        Assert.IsFalse(timeout.IsCancellationRequested); // Simulated delayed callback,without changing OS clock or threadpool.
        await Assert.ThrowsAsync<OperationCanceledException>(() => IsolatedObservationProvider.BeginMeasurementDeadlineAsync(
            timeout, began, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), linked.Token));
        Assert.IsTrue(timeout.IsCancellationRequested); Assert.IsTrue(linked.IsCancellationRequested);
    }

    [TestMethod]
    public async Task CancelledBootstrapTransitionCannotReviveTheReadToken()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var caller = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, caller.Token);
        caller.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => IsolatedObservationProvider.BeginMeasurementDeadlineAsync(
            timeout, Stopwatch.GetTimestamp(), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), linked.Token));
        Assert.IsTrue(linked.IsCancellationRequested); Assert.IsFalse(timeout.IsCancellationRequested);
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(-1L)]
    [DataRow(100000001L)]
    public void InvalidBootstrapOptInIsRejectedBeforeAnyLaunch(long ticks)
    {
        var error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IsolatedObservationProvider(Fixture, new string('A', 64),
            "fixture/bootstrap", [Capability], TimeSpan.FromSeconds(2), startupTimeout: TimeSpan.FromTicks(ticks)));
        Assert.AreEqual("startupTimeout", error.ParamName);
    }

    private static (CollectorDeployment Deployment, Dictionary<string, string> Hashes) CopyDeployment()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Nexalyt-collector-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory); // Owned test scratch only; never AppData or user files.
        string[] names = ["Nexalyt.CollectorFixture.exe", "Nexalyt.CollectorFixture.dll", "Nexalyt.CollectorFixture.deps.json",
            "Nexalyt.CollectorFixture.runtimeconfig.json", "Nexalyt.Modules.Telemetry.dll", "Nexalyt.Contracts.dll", "Nexalyt.Domain.dll"];
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            var target = Path.Combine(directory, name);
            File.Copy(Path.Combine(Path.GetDirectoryName(Fixture)!, name), target, overwrite: false);
            hashes.Add(name, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(target))));
        }
        return (new(Path.Combine(directory, names[0]), hashes), hashes);
    }

    private static Process StartFixture(Guid nonce, string factory)
    {
        var start = new ProcessStartInfo(Fixture)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(Fixture)!,
        };
        start.Environment.Clear();
        foreach (var name in new[] { "SystemRoot", "WINDIR", "TEMP", "TMP", "DOTNET_ROOT", "DOTNET_ROOT_X64" })
        {
            if (Environment.GetEnvironmentVariable(name) is { } value) { start.Environment[name] = value; }
        }
        start.Environment[CollectorWorker.StartupEnvironmentVariable] = nonce.ToString("N");
        start.Environment["NEXALYT_FIXTURE_FACTORY"] = factory;
        return Process.Start(start) ?? throw new IOException("FixtureStartFailed");
    }

    private static Task EndOwnedFixtureAsync(Process child)
    {
        if (!child.WaitForExit(0)) { child.Kill(entireProcessTree: false); }
        if (!child.WaitForExit(5000)) { throw new TimeoutException("OwnedFixtureExitUnconfirmed"); }
        try { child.StandardInput.Dispose(); }
        finally
        {
            try { child.StandardOutput.Dispose(); }
            finally { child.StandardError.Dispose(); }
        }
        return Task.CompletedTask;
    }

    // A held FileShare.Read guard denies this write even though this probe permits unrelated readers.
    // Requiring FileShare.None would additionally test transient OS/antimalware readers, outside our ownership.
    private static FileStream OpenWriteProbe(string path) =>
        new(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
}

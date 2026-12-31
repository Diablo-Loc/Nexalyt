using System.IO;
using System.Security.Cryptography;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize] // Both tests launch deadline-bound workers. Keep the real two-second budget independent of suite contention.
public sealed class IntelCpuAdvancedSessionTests
{
    private static IsolatedObservationProvider Worker(string suffix = "")
    {
        var path = Path.Combine(AppContext.BaseDirectory, "CollectorFixture", "Nexalyt.CollectorFixture.exe");
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        return new(path, hash, IntelCpuAdvancedSensors.FixtureSource + suffix,
            IntelCpuAdvancedSensors.CreateCatalog(2, 3), TimeSpan.FromSeconds(2), startupTimeout: TimeSpan.FromSeconds(10));
    }

    [TestMethod]
    public async Task DisabledDoesNotStartAndResumeAfterPauseHasNewIdentity()
    {
        var workers = new List<IsolatedObservationProvider>();
        await using var advanced = new IntelCpuAdvancedSession(() => { var worker = Worker(); workers.Add(worker); return worker; });
        Assert.IsNull(await advanced.SampleAsync(default));
        Assert.HasCount(0, workers);

        Assert.IsTrue(await advanced.ResumeAsync());
        var first = await advanced.SampleAsync(default);
        Assert.IsNotNull(first);
        Assert.HasCount(7, first.Observations);
        Assert.HasCount(3, first.Observations.Where(item => item.Measurement.Quality == MeasurementQuality.Unavailable).ToArray());
        var second = await advanced.SampleAsync(default);
        Assert.IsNotNull(second);
        Assert.IsTrue(second.Observations.All(item => item.Measurement.Quality == MeasurementQuality.Synthetic));
        Assert.AreEqual(830d, second.Observations.Single(item => item.Capability.MetricId == "cpu.intel.logical.02.effective-clock").Measurement.Value);

        await advanced.PauseAsync();
        Assert.IsTrue(workers[0].IsRetired);
        Assert.IsFalse(workers[0].CleanupPending);
        Assert.AreEqual(0, workers[0].LastExitCode);
        Assert.IsNull(await advanced.SampleAsync(default));

        Assert.IsTrue(await advanced.ResumeAsync());
        var resumed = await advanced.SampleAsync(default);
        Assert.IsNotNull(resumed);
        Assert.AreNotEqual(first.Observations[0].SessionId, resumed.Observations[0].SessionId);
    }

    [TestMethod]
    [DataRow("/fault")]
    [DataRow("/hang")]
    [DataRow("/forged")]
    public async Task OptionalFaultCannotStopStandardOrPublishFixtureAsMeasured(string mode)
    {
        var created = 0;
        var worker = Worker(mode);
        await using var advanced = new IntelCpuAdvancedSession(() => { created++; return worker; });
        using var standard = new StandardFixture();
        Assert.IsTrue(await advanced.ResumeAsync());
        if (mode != "/forged")
        {
            var warmup = await advanced.SampleAsync(default);
            Assert.IsNotNull(warmup, $"Warmup failed before injection. Exit {worker.LastExitCode}, read {worker.LastReadFailure}");
            Assert.IsTrue(warmup.Observations.All(row => row.Measurement.Quality != MeasurementQuality.Measured));
        }

        var pending = advanced.SampleAsync(default);
        var standardFrame = await standard.ReadAsync(default);
        Assert.AreEqual("cpu.utilization", standardFrame.Single().Capability.MetricId);
        Assert.IsNull(await pending);
        if (mode == "/fault") { Assert.AreEqual(CollectorWorker.ProtocolExitCode, worker.LastExitCode); }
        if (mode == "/hang")
        {
            Assert.IsTrue(worker.LastExitCode == CollectorWorker.DeadlineExitCode || worker.LastReadFailure?.Cause == "DeadlineExceeded",
                $"Expected a worker or parent deadline. Exit {worker.LastExitCode}, read {worker.LastReadFailure}");
        }
        Assert.IsTrue(worker.IsRetired);
        Assert.IsFalse(worker.CleanupPending);
        Assert.IsNull(await advanced.SampleAsync(default));
        Assert.AreEqual(1, created);
        Assert.AreEqual(2L, (await standard.ReadAsync(default)).Single().Sequence);
    }

    private sealed class StandardFixture : IDisposable, IObservationProvider
    {
        private readonly Guid _session = Guid.NewGuid();
        private long _reads;
        public string Id => "fixture/standard";
        public IReadOnlyList<MetricCapability> Capabilities { get; } = [new("cpu.utilization", "%", "fixture", "system")];

        public ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var sequence = ++_reads;
            return ValueTask.FromResult<IReadOnlyList<MetricObservation>>(
                [new(_session, "system", "fixture-v1", Capabilities[0], sequence, sequence, sequence, 1000, null, 0,
                    new("cpu.utilization", 20, "%", DateTimeOffset.UtcNow, Id, MeasurementQuality.Synthetic, "FixtureOnly"))]);
        }

        public void Dispose() { }
    }
}

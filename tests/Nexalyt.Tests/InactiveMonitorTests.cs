using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class InactiveMonitorTests
{
    [TestMethod]
    public async Task InactiveProviderNeverReturnsDemoNumbers()
    {
        var provider = new InactiveMeasurementProvider(TimeProvider.System);
        var readings = await provider.ReadAsync(CancellationToken.None);
        Assert.HasCount(3, readings);
        Assert.IsTrue(readings.All(reading => reading.Value is null &&
            reading.Quality == MeasurementQuality.Unavailable && reading.Source == provider.Id &&
            reading.Reason == "LiveAdapterNotActivated"));
        Assert.AreEqual(3, readings.Select(reading => reading.MetricId).Distinct().Count());
    }

    [TestMethod]
    public async Task InactiveProviderHonorsPreCancellation()
    {
        var provider = new InactiveMeasurementProvider(TimeProvider.System);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () =>
            await provider.ReadAsync(cancellation.Token));
    }

    [TestMethod]
    public async Task ViewModelShowsMissingAndReasonInsteadOfInventedZero()
    {
        await using var viewModel = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        Assert.IsFalse(viewModel.RequiresPowerNotifications);
        await viewModel.RetireForPowerTransition(); // Default inactive startup never registers a power listener.
        Assert.IsTrue(viewModel.CanRefresh);
        await viewModel.LoadAsync(CancellationToken.None);
        StringAssert.Contains(viewModel.ReadingsText, "N/A % [Unavailable]");
        StringAssert.Contains(viewModel.ReadingsText, "LiveAdapterNotActivated");
        Assert.IsFalse(viewModel.ReadingsText.Contains("12.5", StringComparison.Ordinal));
        Assert.IsFalse(viewModel.ReadingsText.Contains("Synthetic", StringComparison.Ordinal));
    }
}

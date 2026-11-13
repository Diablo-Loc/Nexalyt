using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Tests.Fixtures;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace Nexalyt.Tests;

[TestClass]
public sealed class SyntheticAndViewModelTests
{
    [TestMethod]
    public async Task ProviderLabelsEveryFixtureAsSynthetic()
    {
        var provider = new SyntheticMeasurementProvider(new FixedTime());
        var readings = await provider.ReadAsync(CancellationToken.None);
        Assert.HasCount(1, readings);
        Assert.AreEqual(MeasurementQuality.Synthetic, readings[0].Quality);
        Assert.AreEqual(DateTimeOffset.UnixEpoch, readings[0].TimestampUtc);
        Assert.AreEqual("synthetic/v1", readings[0].Source);
    }

    [TestMethod]
    public async Task CancelledRequestReturnsNoReading()
    {
        var provider = new SyntheticMeasurementProvider(new FixedTime());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () =>
            await provider.ReadAsync(cancellation.Token));
    }

    [TestMethod]
    public async Task ViewModelNotifiesAndShowsSyntheticLabel()
    {
        await using var viewModel = new MainViewModel(new SyntheticMeasurementProvider(new FixedTime()));
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.AreEqual("Nexalyt — System Performance Suite", viewModel.Title);
        StringAssert.Contains(viewModel.ReadingsText, "Synthetic");
        CollectionAssert.Contains(changed, nameof(MainViewModel.ReadingsText));
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
    }
}

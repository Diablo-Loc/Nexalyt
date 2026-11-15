using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class ArchitectureTests
{
    private static readonly string[] ProviderMethods = ["get_Id", "ReadAsync"];
    private static readonly string[] CollectorFriends = ["Nexalyt.CollectorHost", "Nexalyt.Tests", "Nexalyt.CollectorFixture"];

    [TestMethod]
    public void DomainDoesNotReferenceApplicationAssemblies()
    {
        var references = typeof(Measurement).Assembly.GetReferencedAssemblies();
        Assert.IsFalse(references.Any(item => item.Name?.StartsWith("Nexalyt", StringComparison.Ordinal) == true));
    }

    [TestMethod]
    public void TelemetryDoesNotReferenceDesktopOrOtherModules()
    {
        var references = typeof(InactiveMeasurementProvider).Assembly.GetReferencedAssemblies();
        Assert.IsFalse(references.Any(item => item.Name is "Nexalyt" ||
            (item.Name?.StartsWith("Nexalyt.Modules.", StringComparison.Ordinal) == true)));
    }

    [TestMethod]
    public void ProviderContractHasNoSystemMutationSurface()
    {
        var methods = typeof(IMeasurementProvider).GetMethods();
        CollectionAssert.AreEquivalent(ProviderMethods, methods.Select(item => item.Name).ToArray());
    }

    [TestMethod]
    public void ApplicationTelemetryAssemblyDoesNotContainSyntheticProvider()
    {
        var types = typeof(InactiveMeasurementProvider).Assembly.GetTypes();
        Assert.IsFalse(types.Any(type => type.Name == "SyntheticMeasurementProvider"));
        Assert.IsTrue(types.All(type => type.Namespace?.StartsWith("Nexalyt.Tests", StringComparison.Ordinal) != true));
    }

    [TestMethod]
    public void OnlyReviewedChildHostAndFixturesHaveInternalVisibilityWithoutPublicNativeFactory()
    {
        var friends = typeof(InactiveMeasurementProvider).Assembly
            .GetCustomAttributes(typeof(System.Runtime.CompilerServices.InternalsVisibleToAttribute), false)
            .Cast<System.Runtime.CompilerServices.InternalsVisibleToAttribute>().Select(item => item.AssemblyName).ToArray();
        CollectionAssert.AreEqual(CollectorFriends, friends);
    }
}

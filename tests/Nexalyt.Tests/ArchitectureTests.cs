using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class ArchitectureTests
{
    private static readonly string[] ProviderMethods = ["get_Id", "ReadAsync"];

    [TestMethod]
    public void DomainDoesNotReferenceApplicationAssemblies()
    {
        var references = typeof(Measurement).Assembly.GetReferencedAssemblies();
        Assert.IsFalse(references.Any(item => item.Name?.StartsWith("Nexalyt", StringComparison.Ordinal) == true));
    }

    [TestMethod]
    public void TelemetryDoesNotReferenceDesktopOrOtherModules()
    {
        var references = typeof(SyntheticMeasurementProvider).Assembly.GetReferencedAssemblies();
        Assert.IsFalse(references.Any(item => item.Name is "Nexalyt" ||
            (item.Name?.StartsWith("Nexalyt.Modules.", StringComparison.Ordinal) == true)));
    }

    [TestMethod]
    public void ProviderContractHasNoSystemMutationSurface()
    {
        var methods = typeof(IMeasurementProvider).GetMethods();
        CollectionAssert.AreEquivalent(ProviderMethods, methods.Select(item => item.Name).ToArray());
    }
}

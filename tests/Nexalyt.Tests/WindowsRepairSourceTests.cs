using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class WindowsRepairSourceTests
{
    private static readonly string[] ExpectedMetadataArguments = ["/English", "/Get-ImageInfo", @"/ImageFile:R:\sources\install.wim", "/Index:6"];
    private static readonly string[] ExpectedRepairArguments = ["/Online", "/Cleanup-Image", "/RestoreHealth", @"/Source:WIM:R:\sources\install.wim:6", "/LimitAccess"];
    private static RepairImageIdentity Host => new(new Version(10, 0, 22631, 5000), "x64", "Professional", ["en-US", "vi-VN"]);
    private const string Metadata = "Index : 6\nArchitecture : x64\nVersion : 10.0.22631.1\nServicePack Build : 5000\nEdition : Professional\nInstallation : Client\nLanguages :\n en-US (Default)\n vi-VN\n";

    [TestMethod]
    public void MatchingSourceIdentityIsAcceptedWithoutReadingTheHostOrRunningDism()
    {
        var image = WindowsRepairSource.Parse(Metadata, 0, 6);
        WindowsRepairSource.Match(Host, image);
        Assert.AreEqual(5000, image.Version.Revision);
        var choice = new RepairSourceChoice(@"R:\sources\install.wim", 6);
        CollectionAssert.AreEqual(ExpectedMetadataArguments, WindowsRepairSource.MetadataArguments(choice));
        CollectionAssert.AreEqual(ExpectedRepairArguments, WindowsRepairSource.RepairArguments(choice));
    }

    [TestMethod]
    public void MismatchOlderSourceAndMissingLanguagesNeverBecomeRepairAuthority()
    {
        foreach (var image in new[] { Host with { Version = new(10, 0, 22621, 5000) }, Host with { Version = new(10, 0, 22631, 4999) },
            Host with { Architecture = "arm64" }, Host with { Edition = "Core" }, Host with { Languages = ["en-US"] } })
        { Assert.ThrowsExactly<IOException>(() => WindowsRepairSource.Match(Host, image)); }
        WindowsRepairSource.Match(Host, Host with { Version = new(10, 0, 22631, 5001) });
    }

    [TestMethod]
    public void UnknownDuplicateFailedOrWrongIndexMetadataIsRejected()
    {
        foreach (var output in new[] { "", "Unknown localized output", Metadata + "Edition : Core\n", Metadata.Replace("Installation : Client", "Installation : Server", StringComparison.Ordinal), Metadata.Replace("Languages", "Unknown", StringComparison.Ordinal).Replace("en-US", "unknown", StringComparison.Ordinal).Replace("vi-VN", "unknown", StringComparison.Ordinal) })
        { Assert.ThrowsExactly<IOException>(() => WindowsRepairSource.Parse(output, 0, 6)); }
        Assert.ThrowsExactly<IOException>(() => WindowsRepairSource.Parse(Metadata, 5, 6));
        Assert.ThrowsExactly<IOException>(() => WindowsRepairSource.Parse(Metadata, 0, 7));
        var spoofedDescription = Metadata.Replace(" vi-VN\n", "", StringComparison.Ordinal).Replace("Languages :", "Description :\n vi-VN\nLanguages :", StringComparison.Ordinal);
        Assert.ThrowsExactly<IOException>(() => WindowsRepairSource.Match(Host, WindowsRepairSource.Parse(spoofedDescription, 0, 6)));
    }

    [TestMethod]
    public async Task AutomaticEditionSelectionIsBoundedAndCancellationPreventsFurtherInspection()
    {
        var indices = WindowsRepairSource.Indices("Index : 1\nName : Windows Home\nIndex : 6\nName : Windows Pro\n", 0);
        var calls = new List<int>();
        Task<RepairResult> Inspect(int index)
        {
            calls.Add(index);
            var output = Metadata.Replace("Index : 6", "Index : " + index.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
            if (index == 1) { output = output.Replace("Professional", "Core", StringComparison.Ordinal); }
            return Task.FromResult(new RepairResult("Unverified", "Supplied image metadata only", 0, false, output));
        }
        var selected = await WindowsRepairSource.FindCompatibleAsync(Host, indices, Inspect, () => true);
        Assert.AreEqual(6, selected.Index); CollectionAssert.AreEqual(indices, calls);
        calls.Clear();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => WindowsRepairSource.FindCompatibleAsync(Host, indices, Inspect, () => calls.Count == 0));
        Assert.HasCount(1, calls);
        Assert.ThrowsExactly<IOException>(() => WindowsRepairSource.Indices("Index : 1\nIndex : 1\n", 0));
        Assert.ThrowsExactly<IOException>(() => WindowsRepairSource.Indices(string.Join('\n', Enumerable.Range(1, 17).Select(index => "Index : " + index.ToString(System.Globalization.CultureInfo.InvariantCulture))), 0));
    }

    [TestMethod]
    public void SourceArgumentsCannotAddressNetworkDeviceAlternateStreamsOrArbitraryCommands()
    {
        foreach (var path in new[] { @"\\server\sources\install.wim", @"\\?\R:\sources\install.wim", @"R:\sources\install.wim:other", @"R:\sources\..\install.wim", @"R:\sources\install.esd", @"R:\other.wim", "R:\\sources\\install.wim\n/Online", "" })
        { Assert.ThrowsExactly<IOException>(() => WindowsRepairSource.RepairArguments(new(path, 1))); }
        Assert.ThrowsExactly<IOException>(() => WindowsRepairSource.RepairArguments(new(@"R:\sources\install.wim", 0)));
        Assert.ThrowsExactly<IOException>(() => WindowsRepairSource.RepairArguments(new(@"R:\sources\install.wim", 65)));
    }
}

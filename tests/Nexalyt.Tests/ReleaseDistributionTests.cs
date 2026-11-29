using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;
namespace Nexalyt.Tests;
[TestClass]
public sealed class ReleaseDistributionTests
{
    [TestMethod]
    public void ActualUiRuntimeDisablesTierPromotionWithoutChangingSensorHostPolicy()
    {
        using var ui = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Nexalyt.runtimeconfig.json")));
        var options = ui.RootElement.GetProperty("runtimeOptions");
        Assert.IsFalse(options.GetProperty("configProperties").GetProperty("System.Runtime.TieredCompilation").GetBoolean());
        Assert.AreEqual("Disable", options.GetProperty("rollForward").GetString());
        Assert.IsFalse(options.GetProperty("configProperties").TryGetProperty("System.Runtime.ReadyToRun", out var r2r) && !r2r.GetBoolean(),
            "Precompiled framework code must stay available; this is not disabling JIT or framework ReadyToRun.");
        using var sensor = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Nexalyt.SensorHost.runtimeconfig.json")));
        var properties = sensor.RootElement.GetProperty("runtimeOptions").GetProperty("configProperties");
        Assert.IsFalse(properties.TryGetProperty("System.Runtime.TieredCompilation", out var tiered) && !tiered.GetBoolean(),
            "The measured fix is scoped to the UI process, not applied to hardware/capture helpers.");
    }

    [TestMethod]
    public void ProductUsesThePublicSupportMailboxAndForwardMovingRcVersion()
    {
        Assert.AreEqual("nexalyt.support@gmail.com", ReleaseDistribution.Contact.Email);
        Assert.AreEqual("Diablo-Loc/Nexalyt-Releases", ReleaseDistribution.Contact.Repository);
        Assert.IsTrue(ReleaseDistribution.IsNewer(ReleaseDistribution.CurrentVersion, "1.0.0-rc.2"));
    }
    private static readonly DistributionContact Owned = new("Owned fixture", "owned-fixture/distribution", "fixture@example.com");
    [TestMethod]
    public void ProductVersionOrderingNeverTreatsPhaseTagsAsUpdates()
    {
        Assert.IsNotNull(ReleaseDistribution.ParseVersion(ReleaseDistribution.CurrentVersion), "Display and reporting use the actual product version, not a Preview label.");
        Assert.IsTrue(ReleaseDistribution.IsNewer("v1.0.0", "1.0.0-rc.1"));
        Assert.IsTrue(ReleaseDistribution.IsNewer("1.0.0-rc.2", "1.0.0-rc.1"));
        Assert.IsFalse(ReleaseDistribution.IsNewer("1.0.0-rc.9", "1.0.0"));
        Assert.IsFalse(ReleaseDistribution.IsNewer("1.0.0", "1.0.0"));
        Assert.IsFalse(ReleaseDistribution.IsNewer("1.0.0", "1.1.0"));
        Assert.IsNull(ReleaseDistribution.ParseVersion("phase06-product-experience-v1-conditional-complete"));
        Assert.IsNull(ReleaseDistribution.ParseVersion("1.0.0/../../download"));
    }
    [TestMethod]
    public void ReleaseResponseRequiresConfiguredRepositoryAndStableProductTag()
    {
        static byte[] Response(string tag = "v1.0.0", string? page = null, bool draft = false, bool prerelease = false) => JsonSerializer.SerializeToUtf8Bytes(new
        { tag_name = tag, html_url = page ?? "https://github.com/owned-fixture/distribution/releases/tag/" + tag, draft, prerelease, body = new string('a', 3000) });
        var valid = ReleaseDistribution.ParseRelease(Response(), Owned);
        Assert.AreEqual("1.0.0", valid.Version); Assert.AreEqual(2400, valid.Notes.Length);
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(page: "https://evil.example/setup.exe"), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(draft: true), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(prerelease: true), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(tag: "phase05-conditional-complete"), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(tag: "v1.0.0-rc.2"), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Encoding.UTF8.GetBytes("{}"), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(), Owned with { Repository = "" }));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(new byte[262145], Owned));
    }
    [TestMethod]
    public void ContactRoutesCannotInjectArgumentsOrAnotherHost()
    {
        Assert.IsTrue(Owned.HasEmail); Assert.IsTrue(Owned.HasRepository);
        Assert.IsFalse((Owned with { Email = "fixture@example.com?body=private" }).HasEmail);
        Assert.IsFalse((Owned with { Repository = "owned/repo/releases/evil" }).HasRepository);
        Assert.IsFalse((Owned with { Repository = "https://github.com/owned/repo" }).HasRepository);
        Assert.AreEqual("mailto", Owned.Mail!.Scheme);
        Assert.ThrowsExactly<InvalidOperationException>(() => ReleaseDistribution.Open(new Uri("file:///C:/Windows/System32/cmd.exe")));
    }
}

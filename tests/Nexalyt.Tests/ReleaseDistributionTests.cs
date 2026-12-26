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
    public void SecondLaunchSignalsOriginalAndReleasesOnExit()
    {
        var name = @"Local\Nexalyt.Owned.Test." + Guid.NewGuid().ToString("N");
        using (var first = App.ClaimDesktop(name))
        {
            Assert.IsNotNull(first);
            using var duplicate = App.ClaimDesktop(name);
            Assert.IsNull(duplicate);
            Assert.IsTrue(first.WaitOne(0));
            Assert.IsFalse(first.WaitOne(0));
        }
        using var reopened = App.ClaimDesktop(name);
        Assert.IsNotNull(reopened);
    }

    [TestMethod]
    public void CancelWinsEvenWhenUpdateHelperIsReady()
    {
        using var ready = new ManualResetEvent(true);
        Assert.IsFalse(StartupUpdate.WaitForHandoff(ready, new CancellationToken(true)));
        Assert.IsTrue(StartupUpdate.WaitForHandoff(ready, CancellationToken.None));
    }

    [TestMethod]
    public void RollbackKeepsFuturePreferenceFieldsAndDoesNotReplaceWithUnreadableSettings()
    {
        var folder = Directory.CreateTempSubdirectory("nx-owned-rollback-");
        var path = Path.Combine(folder.FullName, "product-v1.json");
        try
        {
            File.WriteAllText(path, """{"CheckUpdatesAutomatically":false,"FutureSetting":{"Value":42}}""");
            var prefs = AppPreferences.Read(folder.FullName);
            AppPreferences.Write(folder.FullName, prefs with { Width = 1100 });
            var saved = AppPreferences.Read(folder.FullName);
            Assert.IsFalse(saved.CheckUpdatesAutomatically);
            Assert.AreEqual(1100d, saved.Width);
            Assert.AreEqual(42, saved.AdditionalSettings!["FutureSetting"].GetProperty("Value").GetInt32());
            var before = File.ReadAllText(path);
            saved.AdditionalSettings["Oversized"] = JsonSerializer.SerializeToElement(new string('x', 8192));
            Assert.ThrowsExactly<IOException>(() => AppPreferences.Write(folder.FullName, saved));
            Assert.AreEqual(before, File.ReadAllText(path));
        }
        finally { File.Delete(path); folder.Delete(); }
    }

    [TestMethod]
    public void StableProductRejectsDeveloperTrialsButKeepsNormalProductHelpers()
    {
        string[] trial = ["--owned-refresh-trial", "--owned-deep-recovery-trial", "--owned-uninstall-fixture-admin", "--storage-read-c-trial", "--real-gpu-hklm-effect-trial", "--service-maintenance-trial", "--cpu-ram-lab"];
        foreach (var option in trial)
        {
            Assert.IsTrue(App.RejectDeveloperTrial([option, "fixture"], true, "1.0.1"), option);
            Assert.IsFalse(App.RejectDeveloperTrial([option, "fixture"], true, "1.0.1-rc.47"), "Explicit development qualification remains available in RC source.");
            Assert.IsFalse(App.RejectDeveloperTrial([option, "fixture"], false, "1.0.1"));
        }
        string[] helpers = ["--hardware-diagnostic-worker", "--administration-session", "--install-sensor-component", "--windows-repair-helper", "--uninstall-file-helper", "--overview-live"];
        foreach (var option in helpers) { Assert.IsFalse(App.RejectDeveloperTrial([option], true, "1.0.1"), option); }
        Assert.IsFalse(App.RejectDeveloperTrial([], true, "1.0.1"));
    }

    [TestMethod]
    public void HardwareTestVolumeUsesChosenDriveOrActualWindowsRootNeverImplicitC()
    {
        Assert.IsNull(HardwareDiagnosticsWindow.ResolveVolume(HardwareComponent.Disk, null, @"W:\Windows\System32"));
        Assert.IsNull(HardwareDiagnosticsWindow.ResolveVolume(HardwareComponent.Disk, @"C:\not-a-root", @"W:\Windows\System32"));
        Assert.AreEqual(@"D:\", HardwareDiagnosticsWindow.ResolveVolume(HardwareComponent.Disk, @"d:\", @"W:\Windows\System32"));
        Assert.AreEqual(@"W:\", HardwareDiagnosticsWindow.ResolveVolume(HardwareComponent.Cpu, null, @"W:\Windows\System32"));
        Assert.IsFalse(App.SupportsIntelCpu("i5-13500HXYZ"));
        Assert.IsFalse(App.SupportsIntelCpu("AMD Ryzen 9"));
        Assert.IsTrue(App.SupportsIntelCpu("13th Gen Intel(R) Core(TM) i5-13500HX"));
    }
    [TestMethod]
    public void AutomaticUpdateChecksRespectOptOutThrottleAndClockChanges()
    {
        var now = new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);
        var defaults = new ProductPreferences();
        Assert.IsTrue(ReleaseDistribution.ShouldCheckAutomatically(defaults, now));
        Assert.IsFalse(ReleaseDistribution.ShouldCheckAutomatically(defaults with { CheckUpdatesAutomatically = false }, now));
        Assert.IsFalse(ReleaseDistribution.ShouldCheckAutomatically(defaults with { LastUpdateAttemptUtc = now.AddHours(-11) }, now));
        Assert.IsTrue(ReleaseDistribution.ShouldCheckAutomatically(defaults with { LastUpdateAttemptUtc = now.AddHours(-12) }, now));
        Assert.IsTrue(ReleaseDistribution.ShouldCheckAutomatically(defaults with { LastUpdateAttemptUtc = now.AddHours(2) }, now));
    }

    [TestMethod]
    public void RollbackBlocksOnlyThatReleaseAndPostponementExpires()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        Assert.IsFalse(StartupUpdate.CanAttempt("1.0.5", "1.0.5|10", null, now));
        Assert.IsFalse(StartupUpdate.CanAttempt("1.0.5", "1.0.5|12", now.AddDays(-2), now));
        Assert.IsTrue(StartupUpdate.CanAttempt("1.0.6", "1.0.5|12", null, now));
        Assert.IsTrue(StartupUpdate.CanAttempt("1.0.6", "1.0.5|10", null, now));
        Assert.IsFalse(StartupUpdate.CanAttempt("1.0.5", "1.0.5|11", now.AddMinutes(-1), now));
        Assert.IsTrue(StartupUpdate.CanAttempt("1.0.5", "1.0.5|11", now.AddHours(-12), now));
        Assert.IsFalse(StartupUpdate.CanAttempt("1.0.5", "", now, now));
    }

    [STATestMethod]
    [DoNotParallelize]
    public void VerifiedNewReleaseShowsAnActionWithoutInstallingAnything()
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var model = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        var window = new MainWindow(model);
        window.PresentProductUpdate(new("99.0.0", "Owned release fixture", ReleaseDistribution.Contact.Releases!));
        StringAssert.Contains(window.ProductUpdateLabel, "99.0.0");
        var button = (System.Windows.Controls.Button)window.FindName("ProductUpdateButton");
        button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.IsTrue(((System.Windows.Controls.TabItem)window.FindName("AboutTab")).IsSelected);
        window.PresentProductUpdate(null); Assert.AreEqual("", window.ProductUpdateLabel);
        ProductExperienceTests.PumpFixtureTask(model.StopAsync()); window.DataContext = null;
        var closed = false; var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) => frame.Continue = false;
        window.Closed += (_, _) => { closed = true; frame.Continue = false; };
        window.Close(); timer.Start(); if (!closed) { System.Windows.Threading.Dispatcher.PushFrame(frame); } timer.Stop();
        Assert.IsTrue(closed); ProductExperienceTests.PumpFixtureTask(model.DisposeAsync().AsTask());
    }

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
        { tag_name = tag, html_url = page ?? "https://github.com/owned-fixture/distribution/releases/tag/" + tag, draft, prerelease, body = new string('a', 3000),
            assets = new[] { "Nexalyt-" + tag.TrimStart('v') + "-win-x64-setup.exe", "SHA256SUMS.txt" }.Select(name => new
            { name, state = "uploaded", size = 100, browser_download_url = "https://github.com/owned-fixture/distribution/releases/download/" + tag + "/" + name }) });
        foreach (var tag in new[] { "v1.0.01", "v1.0.1\n", "v1.0.1-rc.0", "v1.0.1?file" })
        { Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(tag), Owned)); }
        var malformed = System.Text.Json.Nodes.JsonNode.Parse(Response())!;
        malformed["body"] = false;
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(JsonSerializer.SerializeToUtf8Bytes(malformed), Owned));
        malformed["body"] = null;
        Assert.AreEqual("", ReleaseDistribution.ParseRelease(JsonSerializer.SerializeToUtf8Bytes(malformed), Owned).Notes);
        var valid = ReleaseDistribution.ParseRelease(Response(), Owned);
        Assert.IsFalse(valid.SignedAssetListed);
        var signed = System.Text.Json.Nodes.JsonNode.Parse(Response())!;
        signed["assets"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject
        {
            ["name"] = "Nexalyt.update", ["state"] = "uploaded", ["size"] = 722,
            ["browser_download_url"] = "https://github.com/owned-fixture/distribution/releases/download/v1.0.0/Nexalyt.update"
        });
        Assert.IsTrue(ReleaseDistribution.ParseRelease(JsonSerializer.SerializeToUtf8Bytes(signed), Owned).SignedAssetListed);
        signed["assets"]![2]!["state"] = "pending";
        Assert.IsFalse(ReleaseDistribution.ParseRelease(JsonSerializer.SerializeToUtf8Bytes(signed), Owned).SignedAssetListed);
        Assert.AreEqual("1.0.0", valid.Version); Assert.AreEqual(2400, valid.Notes.Length);
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(page: "https://evil.example/setup.exe"), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(draft: true), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(prerelease: true), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(tag: "phase05-conditional-complete"), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(tag: "v1.0.0-rc.2"), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Encoding.UTF8.GetBytes("{}"), Owned));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Response(), Owned with { Repository = "" }));
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(new byte[262145], Owned));
        var missingInstaller = Encoding.UTF8.GetString(Response()).Replace("-setup.exe", "-symbols.pdb", StringComparison.Ordinal);
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Encoding.UTF8.GetBytes(missingInstaller), Owned));
        var foreignAsset = Encoding.UTF8.GetString(Response()).Replace("/releases/download/", "/foreign/download/", StringComparison.Ordinal);
        Assert.ThrowsExactly<InvalidDataException>(() => ReleaseDistribution.ParseRelease(Encoding.UTF8.GetBytes(foreignAsset), Owned));
    }
    [TestMethod]
    public void UpdateCannotFollowAnArbitraryRedirectOrAcceptASubstituteKey()
    {
        Assert.IsTrue(StartupUpdate.TrustedRedirect(new("https://release-assets.githubusercontent.com/github-production-release-asset/1/xyz?sig=test")));
        foreach (var url in new[] { "http://release-assets.githubusercontent.com/github-production-release-asset/a",
            "https://release-assets.githubusercontent.com.example.org/github-production-release-asset/a",
            "https://other@release-assets.githubusercontent.com/github-production-release-asset/a",
            "https://release-assets.githubusercontent.com:8443/github-production-release-asset/a",
            "https://release-assets.githubusercontent.com/other" })
        { Assert.IsFalse(StartupUpdate.TrustedRedirect(new(url)), url); }
        using var fake = System.Security.Cryptography.RSA.Create(3072);
        var content = Encoding.ASCII.GetBytes("Nexalyt-win-x64-stable-v1|1.0.5|" + new string('0', 64) + "|" + new string('1', 64) + "|60000000");
        var signature = fake.SignData(content, System.Security.Cryptography.HashAlgorithmName.SHA256,
            System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        Assert.ThrowsExactly<InvalidDataException>(() => UpdateTicket.Verify(Convert.ToBase64String(content) + "." + Convert.ToBase64String(signature)));
        Assert.ThrowsExactly<InvalidDataException>(() => UpdateTicket.Verify(new string('a', 1025)));
    }

    [TestMethod]
    public async Task UpdateRequiresCompleteUnchangedPayloadAndHonorsCancellation()
    {
        var data = new byte[180000];
        data[^1] = 1;
        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
        async Task Copy(long size, CancellationToken token = default)
        {
            using var input = new MemoryStream(data);
            using var output = new MemoryStream();
            await StartupUpdate.CopyVerifiedAsync(input, output, size, digest, new Progress<int>(), token);
            CollectionAssert.AreEqual(data, output.ToArray());
        }
        await Copy(data.Length);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => Copy(data.Length - 1));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => Copy(data.Length + 1));
        await Assert.ThrowsAsync<OperationCanceledException>(() => Copy(data.Length, new CancellationToken(true)));
        data[0]++;
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => Copy(data.Length));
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

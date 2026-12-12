using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

// Supplied registration data only. No real registry writes, uninstaller or Process.Start.
[TestClass]
public sealed class UninstallLaunchTests
{
    private static InstalledApplication App(string key = "OwnedTrial") => new("Owned Trial", "1", "Fixture", "Supplied") { EntryId = "CurrentUser|Registry64|" + key };
    private static string Vendor => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OwnedTrial", "Uninstall.exe");
    private static UninstallLaunch.Registration Registration(string command) => new(App(), command, false, false);

    [TestMethod]
    public void MsiUsesExactProductCodeWithInteractiveUiAndNoRestart()
    {
        var code = Guid.NewGuid();
        var command = UninstallLaunch.Command(new(App(code.ToString("B")), "cmd /c malicious-ignored", true, false));
        Assert.AreEqual(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), command.File);
        Assert.AreEqual("/x " + code.ToString("B") + " /norestart", command.Arguments);
        Assert.ThrowsExactly<IOException>(() => UninstallLaunch.Command(new(App("not-a-product-code"), "", true, false)));
    }
    [TestMethod]
    public void RegisteredVendorCommandRetainsExactInteractiveArguments()
    {
        var command = UninstallLaunch.Command(Registration('"' + Vendor + "\" /uninstall /product=OwnedTrial"));
        Assert.AreEqual(Vendor, command.File); Assert.AreEqual("/uninstall /product=OwnedTrial", command.Arguments);
        var gameRoot = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "Games", "OwnedTrial");
        var gameUninstaller = Path.Combine(gameRoot, "unins000.exe");
        command = UninstallLaunch.Command(new(App() with { InstallLocation = gameRoot }, '"' + gameUninstaller + '"', false, false));
        Assert.AreEqual(gameUninstaller, command.File, "Registered application roots work independently of Program Files or the developer machine.");
    }
    [TestMethod]
    public void UnsupportedSilentShellAndRemoteCommandsFailClosed()
    {
        foreach (var command in new[] { "cmd.exe /c uninstall", "https://example.invalid/uninstall", @"\\server\share\uninstall.exe", '"' + Vendor + "\" /S", '"' + Vendor + "\" /quiet", '"' + Vendor + "\" /force", '"' + Vendor + "\" /restart", '"' + Vendor + "\" /uninstall\nnext", '"' + Vendor + "\"/uninstall", Path.Combine(Environment.SystemDirectory, "rundll32.exe") + " setup.dll,Uninstall", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "cmd.exe") + " /c anything" })
        { Assert.ThrowsExactly<IOException>(() => UninstallLaunch.Command(Registration(command)), command); }
    }
    [TestMethod]
    public void ProtectedEntriesAndMalformedSourcesAreRejected()
    {
        foreach (var app in new[] { App() with { Name = "Nexalyt" }, App() with { Name = "Endpoint Security Update" } })
        { Assert.ThrowsExactly<IOException>(() => UninstallLaunch.Command(new(app, Vendor, false, false))); }
        Assert.ThrowsExactly<IOException>(() => UninstallLaunch.Command(new(App(), Vendor, false, true)));
        foreach (var id in new[] { "CurrentUser|Registry64|", "CurrentUser|Registry64|a\\b", "Users|Registry64|a", "LocalMachine|0|a", "CurrentUser|Registry32|x|y" })
        { Assert.ThrowsExactly<IOException>(() => UninstallLaunch.Entry(id)); }
    }
    [TestMethod]
    public void ChangedRegistrationOrBinaryCannotConsumeReviewAndSuccessfulClaimIsOneUse()
    {
        var registration = Registration(Vendor); var plan = new UninstallLaunch.Plan(registration, Vendor, "", "HASH");
        Assert.ThrowsExactly<IOException>(() => plan.Claim(registration with { Command = Vendor + " /changed" }, "HASH"));
        Assert.ThrowsExactly<IOException>(() => plan.Claim(registration, "DIFFERENT"));
        plan.Claim(registration, "HASH");
        Assert.ThrowsExactly<IOException>(() => plan.Claim(registration, "HASH"));
    }
    [TestMethod]
    public void UninstallAdmissionRequiresMatchingFreshSelectionAndVerifiedJournal()
    {
        using var model = new MaintenanceViewModel();
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var app = App();
        typeof(MaintenanceViewModel).GetField("_journalAvailable", flags)!.SetValue(model, true);
        var baseline = new UninstallBaseline(app, DateTimeOffset.UtcNow, null, [], "Supplied fixture");
        typeof(MaintenanceViewModel).GetField("_uninstallBaseline", flags)!.SetValue(model, baseline);
        model.UninstallSelected = app; Assert.IsTrue(model.CanUninstallOpen);
        model.UninstallSelected = app with { EntryId = "CurrentUser|Registry32|OwnedTrial" }; Assert.IsFalse(model.CanUninstallOpen);
        model.UninstallSelected = app;
        typeof(MaintenanceViewModel).GetField("_uninstallBaseline", flags)!.SetValue(model, baseline with { At = DateTimeOffset.UtcNow.AddMinutes(-31) });
        Assert.IsFalse(model.CanUninstallOpen);
        typeof(MaintenanceViewModel).GetField("_journalAvailable", flags)!.SetValue(model, false);
        Assert.IsFalse(model.CanUninstallPrepare);
    }
}

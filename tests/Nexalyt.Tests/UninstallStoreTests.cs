using System.IO;
using System.Text.Json;
using System.Text;
using System.Diagnostics;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

// Supplied package/response evidence only. Never invokes Appx, PowerShell or an uninstaller.
[TestClass]
public sealed class UninstallStoreTests
{
    private static StorePackage Package => new("Fixture.App", "Fixture.App_1.0.0.0_x64__abcdefghijklm", "Fixture.App_abcdefghijklm", "1.0.0.0", "CN=Fixture", @"C:\Program Files\WindowsApps\Fixture.App", false, false, false, false, "Store");
    private static string Wire(StorePackage[] packages, bool removed = false) => JsonSerializer.Serialize(new UninstallStore.Reply(1, "nonce", "user", true, removed, packages));

    [TestMethod]
    public void ExactPackageIdentitySurvivesInventoryAndVersionChangeDoesNotImplyUninstall()
    {
        var reply = UninstallStore.Parse(Wire([Package]), "nonce", "user", false);
        var app = UninstallStore.Application(reply.Packages[0]);
        var updated = UninstallStore.Application(Package with { Version = "2.0.0.0", FullName = "Fixture.App_2.0.0.0_x64__abcdefghijklm" });
        Assert.AreEqual(app.EntryId, updated.EntryId);
        Assert.IsFalse(UninstallAnalysis.SameEntry(app, updated));
        Assert.IsFalse(UninstallAnalysis.Absent(app, [updated]));
        Assert.IsTrue(UninstallStore.CanRemove(Package));
        Assert.IsTrue(UninstallAnalysis.SameEntry(app, UninstallStore.Application(Package)));
    }

    [TestMethod]
    public void FailedStoreSourceIsNotAnEmptySuccessfulInventoryAndDoesNotPoisonWin32Coverage()
    {
        var app = UninstallStore.Application(Package);
        var win32 = new InstalledApplication("Fixture", "1", "Fixture", "Supplied") { EntryId = "CurrentUser|Registry64|Fixture" };
        var storeGap = new InstalledApplication("Unverified", "", "", "Store") { StoreInventoryGap = true };
        var win32Gap = new InstalledApplication("Unverified", "", "", "Win32");
        Assert.IsFalse(UninstallAnalysis.Absent(app, [storeGap]));
        Assert.IsTrue(UninstallAnalysis.CompleteFor(win32, [win32, storeGap]));
        Assert.IsFalse(UninstallAnalysis.CompleteFor(win32, [win32Gap, app]));
        Assert.IsTrue(UninstallAnalysis.CompleteFor(app, [win32Gap, app]));
    }

    [TestMethod]
    public void MissingFlagsWrongPeerAndAmbiguousFamiliesAreRejected()
    {
        var valid = Wire([Package]);
        foreach (var bad in new[] { valid.Replace("\"NonRemovable\":false,", "", StringComparison.Ordinal), valid.Replace("\"Complete\":true", "\"Complete\":false", StringComparison.Ordinal), valid.Replace("\"Schema\":1", "\"Schema\":2", StringComparison.Ordinal), Wire([Package, Package]), Wire([Package with { FullName = "Fixture.App;Remove-Item" }]), "{}", "null" })
        { Assert.ThrowsExactly<IOException>(() => UninstallStore.Parse(bad, "nonce", "user", false)); }
        Assert.ThrowsExactly<IOException>(() => UninstallStore.Parse(valid, "other", "user", false));
        Assert.ThrowsExactly<IOException>(() => UninstallStore.Parse(valid, "nonce", "other", false));
        Assert.ThrowsExactly<IOException>(() => UninstallStore.Parse(Wire([], true), "nonce", "user", false));
        Assert.AreEqual(0, UninstallStore.Parse(Wire([]), "nonce", "user", false).Packages.Length);
    }

    [TestMethod]
    public void ProtectedAndSharedPackagesCannotBePreparedForRemoval()
    {
        foreach (var package in new[] { Package with { Framework = true }, Package with { Resource = true }, Package with { NonRemovable = true }, Package with { Signature = "System" }, Package with { Location = @"C:\Windows\SystemApps\Fixture" } })
        { Assert.IsFalse(UninstallStore.CanRemove(package)); }
        foreach (var name in new[] { "Microsoft.WindowsStore", "Microsoft.DesktopAppInstaller", "Microsoft.SecHealthUI" })
        {
            var protectedPackage = Package with { Name = name, Family = name + "_abcdefghijklm", FullName = name + "_1.0.0.0_x64__abcdefghijklm" };
            Assert.IsFalse(UninstallStore.CanRemove(protectedPackage));
        }
    }

    [TestMethod]
    public async Task StoreBaselineAndVerificationNeverOfferRawPackageFilesOrRegistryCleanup()
    {
        var app = UninstallStore.Application(Package);
        var baseline = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None);
        Assert.IsNull(baseline.Before); Assert.AreEqual(0, baseline.Registrations.Count);
        Assert.AreEqual(0, UninstallAnalysis.EvidenceRoots(app).Length);
        Assert.IsNull(UninstallAnalysis.InstallRoot(app));
        Assert.IsFalse(UninstallAnalysis.ConfirmedAbsent(app, []));
        await Assert.ThrowsExactlyAsync<IOException>(() => UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, dataRoots: [@"C:\Users\Fixture\AppData\Local\Fixture"]));
        var stillInstalled = await UninstallAnalysis.ReviewAsync(baseline, [app], CancellationToken.None);
        Assert.IsFalse(stillInstalled.RegistrationMissing);
        var absent = await UninstallAnalysis.ReviewAsync(baseline, [], CancellationToken.None);
        Assert.IsTrue(absent.RegistrationMissing); Assert.IsTrue(absent.CoverageComplete);
        Assert.IsFalse(absent.ExclusiveScope); Assert.AreEqual(0, absent.Files.Count); Assert.AreEqual(0, absent.Registrations.Count);
        var gap = new InstalledApplication("Unverified", "", "", "") { StoreInventoryGap = true };
        Assert.IsFalse((await UninstallAnalysis.ReviewAsync(baseline, [gap], CancellationToken.None)).RegistrationMissing);
    }

    [TestMethod]
    public void RawWin32RegistrationCannotClaimPackageManagementFolders()
    {
        foreach (var root in new[] { @"C:\Program Files\WindowsApps\Fixture", @"D:\WpSystem\Fixture", @"D:\SystemApps\Fixture" })
        { Assert.IsNull(UninstallAnalysis.InstallRoot(new("Fixture", "1", "", "") { InstallLocation = root })); }
    }

    [TestMethod]
    public async Task FriendlyStoreCheckpointRoundTripsWithoutWeakeningPackageIdentity()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var app = UninstallStore.Decorate(Package, new(Package.Family, "Friendly fixture app", "Fixture Company", "Assets\\App.png"));
            var baseline = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None);
            UninstallCheckpoints.Save(baseline, root);
            var loaded = UninstallCheckpoints.Load(root)!;
            Assert.AreEqual(app.Name, loaded.App.Name);
            Assert.AreEqual(app.Publisher, loaded.App.Publisher);
            Assert.AreEqual(Package, loaded.App.Store);
            foreach (var changed in new[] { app with { EntryId = "Store|CurrentUser|Other_abcdefghijklm" }, app with { Version = "9.0" }, app with { InstallLocation = @"C:\Other" } })
            { Assert.ThrowsExactly<IOException>(() => UninstallCheckpoints.Save(baseline with { App = changed }, root)); }
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task PackagePreviewFailureReturnsToUsableStateWithoutStartingRemoval(bool timeout)
    {
        using var model = new MaintenanceViewModel();
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var app = UninstallStore.Application(Package);
        typeof(MaintenanceViewModel).GetField("_journalAvailable", flags)!.SetValue(model, true);
        typeof(MaintenanceViewModel).GetField("_uninstallBaseline", flags)!.SetValue(model, new UninstallBaseline(app, DateTimeOffset.UtcNow, null, [], "Supplied"));
        model.UninstallSelected = app;
        Assert.IsTrue(model.CanUninstallOpen);
        var attempts = 0;
        var plan = await model.PreviewUninstallLaunchAsync(_ => { attempts++; throw timeout ? new TimeoutException("Supplied private detail") : new InvalidOperationException("Supplied private detail"); });
        Assert.IsNull(plan); Assert.AreEqual(1, attempts); Assert.IsFalse(model.IsWorking);
        Assert.IsTrue(model.CanUninstallOpen);
        Assert.IsFalse(model.UninstallStatus.Contains("Supplied private detail", StringComparison.Ordinal));
        StringAssert.Contains(model.UninstallStatus, "Không chạy lệnh");
    }

    [TestMethod]
    [DataRow(0, "hoàn tất")]
    [DataRow(1602, "đã hủy")]
    [DataRow(1605, "không tìm thấy")]
    [DataRow(1618, "khác đang chạy")]
    [DataRow(1641, "đã khởi động quy trình")]
    [DataRow(3010, "yêu cầu khởi động lại")]
    [DataRow(1603, "báo lỗi 1603")]
    public void MsiResultCodesAreInterpretedOnlyForMsiAndNeverProveResidueIsClean(int code, string expected)
    {
        var app = new InstalledApplication("Fixture", "1", "", "Supplied");
        var msi = UninstallLaunch.ExitSummary(new(app, "", true, false), code);
        StringAssert.Contains(msi, expected); StringAssert.Contains(msi, "Chưa kết luận đã gỡ sạch");
        var vendor = UninstallLaunch.ExitSummary(new(app, "", false, false), code);
        StringAssert.Contains(vendor, "mã " + code); StringAssert.Contains(vendor, "chưa kết luận gỡ thành công");
        Assert.IsFalse(vendor.Contains("Windows Installer", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("List")]
    [DataRow("ListRaw")]
    [DataRow("Remove")]
    [DataRow("NoChange")]
    [DataRow("Protected")]
    [DataRow("Changed")]
    [DataRow("MissingFlag")]
    [DataRow("Bundle")]
    public async Task FixedPowerShellWorkflowUsesOnlySuppliedAppxModule(string scenario)
    {
        // Execute the real fixed workflow against a process-local mock module. The only
        // import line is replaced before execution; no host Appx module may be imported.
        const string import = "Import-Module -Name $module -ErrorAction Stop";
        Assert.AreEqual(1, UninstallStore.Script.Split(import, StringSplitOptions.None).Length - 1);
        var workflow = UninstallStore.Script.Replace(import, "# Supplied Appx module already imported", StringComparison.Ordinal);
        workflow = workflow.Replace("Import-Module -Name $startModule -ErrorAction Stop", "# Supplied StartLayout module already imported", StringComparison.Ordinal);
        var harness = """
            $global:fixtureScenario = '__SCENARIO__'
            $global:fixtureRemoved = $false
            New-Module -Name StartLayout -ScriptBlock {
                function Get-StartApps { [CmdletBinding()] param() [pscustomobject]@{ Name='Friendly fixture app'; AppID='Fixture.App_abcdefghijklm!App' } }
                Export-ModuleMember -Function Get-StartApps
            } | Microsoft.PowerShell.Core\Import-Module -Force
            New-Module -Name Appx -ScriptBlock {
                function Get-AppxPackageManifest {
                    [CmdletBinding()] param([string]$Package)
                    [xml]'<Package><Properties><DisplayName>ms-resource:AppName</DisplayName><PublisherDisplayName>Fixture Company</PublisherDisplayName></Properties><Applications><Application><VisualElements Square44x44Logo="Assets\App.png"/></Application></Applications></Package>'
                }
                function Get-AppxPackage {
                    [CmdletBinding()] param($PackageTypeFilter)
                    if ($global:fixtureRemoved) { return }
                    $p = [pscustomobject]@{ Name='Fixture.App'; PackageFullName='Fixture.App_1.0.0.0_x64__abcdefghijklm'; PackageFamilyName='Fixture.App_abcdefghijklm'; Version='1.0.0.0'; Publisher='CN=Fixture'; InstallLocation='C:\Program Files\WindowsApps\Fixture.App'; IsFramework=$false; IsResourcePackage=$false; NonRemovable=$false; IsBundle=$false; SignatureKind='Store' }
                    if ($global:fixtureScenario -eq 'Protected') { $p.NonRemovable = $true }
                    if ($global:fixtureScenario -eq 'Changed') { $p.Publisher = 'CN=Changed' }
                    if ($global:fixtureScenario -eq 'MissingFlag') { $p.PSObject.Properties.Remove('NonRemovable') }
                    $p
                    if ($global:fixtureScenario -eq 'Bundle') {
                        $b = $p.PSObject.Copy(); $b.IsBundle = $true; $b.PackageFullName = 'Fixture.App_1.0.0.0_neutral_~_abcdefghijklm'; $b
                    }
                }
                function Remove-AppxPackage {
                    [CmdletBinding(SupportsShouldProcess=$true)] param([string]$Package)
                    if ($Package -cne 'Fixture.App_1.0.0.0_x64__abcdefghijklm') { throw 'WrongPackage' }
                    if ($global:fixtureScenario -ne 'NoChange') { $global:fixtureRemoved = $true }
                }
                Export-ModuleMember -Function Get-AppxPackage,Remove-AppxPackage,Get-AppxPackageManifest
            } | Microsoft.PowerShell.Core\Import-Module -Force
            """;
        harness = harness.Replace("__SCENARIO__", scenario, StringComparison.Ordinal);
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        var user = identity.User!.Value;
        var remove = scenario is not ("List" or "ListRaw" or "Bundle" or "MissingFlag");
        var request = JsonSerializer.Serialize(new { Schema = 1, Nonce = "fixture-nonce", User = user, Operation = remove ? "Remove" : "List", Package, IncludePresentation = scenario != "ListRaw" });
        var start = new ProcessStartInfo(UninstallStore.Tool)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(harness + "\n" + workflow)) }) { start.ArgumentList.Add(arg); }
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteLineAsync(request); process.StandardInput.Close();
        if (!await Task.Run(() => process.WaitForExit(15000)))
        {
            process.Kill(entireProcessTree: false);
            Assert.IsTrue(process.WaitForExit(3000), "Owned supplied-data fixture must exit.");
            Assert.Fail("Supplied-data PowerShell workflow timed out.");
        }
        await Task.WhenAll(output, errors);
        if (scenario is "Protected" or "Changed" or "MissingFlag")
        {
            Assert.AreEqual(1, process.ExitCode); Assert.AreEqual("StoreOperationUnverified", await errors);
            Assert.AreEqual("", await output); return;
        }
        Assert.AreEqual(0, process.ExitCode, await errors); Assert.AreEqual("", await errors);
        var reply = UninstallStore.Parse(await output, "fixture-nonce", user, remove);
        Assert.AreEqual(scenario == "Remove", reply.Removed);
        Assert.AreEqual(scenario == "Remove" ? 0 : 1, reply.Packages.Length);
        if (scenario == "Bundle") { Assert.IsTrue(reply.Packages[0].Bundle); }
        if (scenario == "ListRaw") { Assert.AreEqual(0, reply.Presentations!.Length); }
        if (!remove && scenario is not ("MissingFlag" or "ListRaw"))
        { Assert.AreEqual("Friendly fixture app", reply.Presentations!.Single().DisplayName); Assert.AreEqual("Assets\\App.png", reply.Presentations!.Single().Logo); }
    }

    [TestMethod]
    public void FriendlyNamesAndLogosNeverReplaceExactPackageIdentityOrProtection()
    {
        var display = new UninstallStore.Presentation(Package.Family, "Calculator", "Fixture Company", @"Assets\App.png");
        var decorated = UninstallStore.Decorate(Package, display);
        Assert.AreEqual("Calculator", decorated.Name); Assert.AreEqual("Fixture Company", decorated.Publisher);
        Assert.AreEqual(Package, decorated.Store); Assert.AreEqual(UninstallStore.Application(Package).EntryId, decorated.EntryId);
        Assert.AreEqual(Path.Combine(Package.Location, @"Assets\App.png"), decorated.DisplayIcon);
        Assert.IsNull(UninstallStore.LogoPath(Package.Location, @"..\outside.png"));
        Assert.IsNull(UninstallStore.LogoPath(Package.Location, @"C:\outside.png"));
        Assert.IsNull(UninstallStore.LogoPath(Package.Location, "https://host/icon.png"));
        var unresolved = UninstallStore.Decorate(Package, display with { DisplayName = "ms-resource:AppName", Publisher = "CN=Unknown" });
        Assert.IsFalse(unresolved.Name.StartsWith("ms-resource:", StringComparison.Ordinal)); Assert.AreEqual("Microsoft Store", unresolved.Publisher);
        var protectedApp = UninstallStore.Decorate(Package with { NonRemovable = true }, display);
        Assert.IsFalse(UninstallStore.CanRemove(protectedApp.Store!));
        var apps = new[] { decorated, protectedApp with { EntryId = "protected" } };
        Assert.AreEqual(1, MaintenanceViewModel.QueryApplications(apps, "", "Tất cả", "Tên A–Z", 0, CancellationToken.None).Count);
        Assert.AreEqual("protected", MaintenanceViewModel.QueryApplications(apps, "", "Thành phần hệ thống", "Tên A–Z", 0, CancellationToken.None).Page.Single().EntryId);
    }
}

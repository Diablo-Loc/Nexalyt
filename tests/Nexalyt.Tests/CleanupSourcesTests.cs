using System.IO;
using Microsoft.Win32;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class CleanupSourcesTests
{
    private const string WindowsRoot = @"W:\Windows";
    private const string ProfileRoot = @"P:\Users\SuppliedAccount";
    private static readonly string[] ProtectedTrees = [@"D:\Program Files", @"D:\Program Files (x86)", @"D:\ProgramData", @"P:\Users\SuppliedAccount\Documents",
        @"P:\Users\SuppliedAccount\Desktop", @"P:\Users\SuppliedAccount\Pictures", @"P:\Users\SuppliedAccount\Music", @"P:\Users\SuppliedAccount\Videos", @"D:\Downloads"];
    private static readonly string[] AcceptedRoots = [@"D:\Temp", @"D:\Scratch\Tmp", @"P:\Users\SuppliedAccount\AppData\Local\Temp", @"P:\Users\SuppliedAccount\Temp", @"D:\Scratch\Temp\123", @"D:\Scratch\Tmp\0"];
    private static readonly string[] RejectedRoots = [@"Temp", @".\Temp", @"D:Temp", @"\Temp", @"D:\", @"\\server\share\Temp", @"\\?\D:\Temp", @"D:\Cache", @"D:\Scratch\Temp\abc",
        @"D:\Scratch\Temp\12345678901", @"D:\Scratch\Temp\123\456", @"D:\Scratch\Temp\١", @"D:\MOVEDD~1\Tmp"];
    private static readonly string[] ProtectedRoots = [@"W:\Windows\Temp", @"w:\windows\System32\Tmp", @"D:\Program Files\Vendor\Temp", @"D:\Program Files (x86)\Vendor\Tmp", @"D:\ProgramData\App\Temp",
        @"P:\Users\SuppliedAccount\Documents\Temp", @"P:\Users\SuppliedAccount\Desktop\Tmp", @"P:\Users\SuppliedAccount\Pictures\Temp", @"P:\Users\SuppliedAccount\Music\Temp",
        @"P:\Users\SuppliedAccount\Videos\Tmp", @"D:\Downloads\Temp"];
    private static readonly string[] DumpNames = ["app.exe.123.dmp", "old.DMP", "game-2026-01-01-12-00-00.dxdmp", "game.dxdmp_preview"];
    private static readonly string[] OtherNames = ["", "app.exe", "report.wer", "dump.dmp.tmp", "dump.mdmp", "dump.hdmp", "dump.dmp:stream", "..\\dump.dmp", "sub\\dump.dmp", "sub/dump.dmp", "dump\n.dmp", "dump.dmp "];
    private static readonly string[] InvalidDownloads = ["", "Downloads", @"D:Downloads", @"\Downloads", @"\\server\share\Downloads", @"\\?\D:\Downloads", @"D:\MOVEDD~1", @"%UNKNOWN%\Downloads",
        @"%USERPROFILE%Other\Downloads", "D:\\Private\nDownloads", @"D:\Downloads:stream", @"D:\""Downloads"""];
    private static readonly RegistryValueKind[] InvalidDownloadsKinds = [RegistryValueKind.Binary, RegistryValueKind.DWord, RegistryValueKind.MultiString, RegistryValueKind.None];
    private static readonly string[] MovedDownloadsLocations = [ProfileRoot + @"\Downloads", @"D:\MovedDownloads"];
    private static readonly string[] AliasedProtection = [@"D:\MOVEDD~1"];

    // All paths are supplied strings. These tests never resolve a configured host
    // TEMP, enumerate a profile, create files or invoke a cleanup executor.
    [TestMethod]
    public void ConfiguredTempDoesNotDuplicateAnyExistingRootOrItsSessionSubdirectories()
    {
        Assert.IsFalse(CleanupSources.SeparateTempSource(@"P:\Users\Fixture\Temp\1", @"P:\Users\Fixture\Temp", @"W:\Windows\Temp"));
        Assert.IsFalse(CleanupSources.SeparateTempSource(@"P:\Users\Fixture\TEMP\", @"P:\Users\Fixture\Temp", @"W:\Windows\Temp"));
        Assert.IsFalse(CleanupSources.SeparateTempSource(@"W:\Windows\Temp\4", @"P:\Users\Fixture\Temp", @"W:\Windows\Temp"));
        Assert.IsFalse(CleanupSources.SeparateTempSource(@"P:\Users\Fixture", @"P:\Users\Fixture\Temp", @"W:\Windows\Temp"));
        Assert.IsTrue(CleanupSources.SeparateTempSource(@"D:\Tmp", @"P:\Users\Fixture\Temp", @"W:\Windows\Temp"));
        Assert.IsTrue(CleanupSources.SeparateTempSource(@"P:\Users\Fixture\Temp2", @"P:\Users\Fixture\Temp", @"W:\Windows\Temp"));
        Assert.ThrowsExactly<IOException>(() => CleanupSources.SeparateTempSource(@"D:\MOVEDD~1\Tmp", @"P:\Users\Fixture\Temp", @"W:\Windows\Temp"));
    }
    [TestMethod]
    public void ConfiguredTempAcceptsRecognizedDedicatedRootsAndNumericSessionDirectories()
    {
        foreach (var path in AcceptedRoots)
        { Assert.AreEqual(path, CleanupSources.ValidateConfiguredTemp(path, WindowsRoot, ProfileRoot, ProtectedTrees)); }
        Assert.AreEqual(@"D:\Scratch\Tmp", CleanupSources.ValidateConfiguredTemp(@"D:\Scratch\Temp\..\Tmp\", WindowsRoot, ProfileRoot, ProtectedTrees));
        Assert.IsTrue(CleanupSources.ValidateConfiguredTemp(@"D:\Scratch\tMp", WindowsRoot, ProfileRoot, ProtectedTrees).EndsWith(@"\tMp", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ConfiguredTempRejectsRelativeNetworkDeviceRootsUnknownNamesAndNestedSessions()
    {
        foreach (var path in RejectedRoots)
        { Assert.ThrowsExactly<IOException>(() => CleanupSources.ValidateConfiguredTemp(path, WindowsRoot, ProfileRoot, ProtectedTrees), path); }
    }

    [TestMethod]
    public void ProtectedTreesAndTheProfileRootCannotBecomeConfiguredTemp()
    {
        foreach (var path in ProtectedRoots)
        { Assert.ThrowsExactly<IOException>(() => CleanupSources.ValidateConfiguredTemp(path, WindowsRoot, ProfileRoot, ProtectedTrees), path); }
        Assert.ThrowsExactly<IOException>(() => CleanupSources.ValidateConfiguredTemp(@"D:\Nexalyt\Tmp", WindowsRoot, ProfileRoot, ProtectedTrees));
        Assert.ThrowsExactly<IOException>(() => CleanupSources.ValidateConfiguredTemp(@"D:\Project\.git\Temp", WindowsRoot, ProfileRoot, ProtectedTrees));
        Assert.ThrowsExactly<IOException>(() => CleanupSources.ValidateConfiguredTemp(@"D:\Private\.ssh\Temp", WindowsRoot, ProfileRoot, ProtectedTrees));
        Assert.ThrowsExactly<IOException>(() => CleanupSources.ValidateConfiguredTemp(@"P:\Users\Temp", WindowsRoot, @"P:\Users\Temp", ProtectedTrees));
        Assert.AreEqual(@"D:\Downloads2\Temp", CleanupSources.ValidateConfiguredTemp(@"D:\Downloads2\Temp", WindowsRoot, ProfileRoot, ProtectedTrees), "Containment must respect a directory boundary.");
        Assert.AreEqual(@"W:\WindowsOther\Temp", CleanupSources.ValidateConfiguredTemp(@"W:\WindowsOther\Temp", WindowsRoot, ProfileRoot, ProtectedTrees));
    }

    [TestMethod]
    public void CrashDumpCandidatesAreOldSupportedDirectLeavesAndNeverOtherDiagnosticOrProfileData()
    {
        var now = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        foreach (var name in DumpNames)
        {
            StringAssert.StartsWith(CleanupSources.Eligibility(CleanupSources.CrashDumps, name, now.AddDays(-30), now), "Có thể");
            Assert.IsFalse(CleanupSources.Eligibility(CleanupSources.CrashDumps, name, now.AddDays(-29), now).StartsWith("Có thể", StringComparison.Ordinal));
            Assert.IsFalse(CleanupSources.Eligibility(CleanupSources.CrashDumps, name, now.AddMinutes(1), now).StartsWith("Có thể", StringComparison.Ordinal));
        }
        foreach (var name in OtherNames)
        { Assert.IsFalse(CleanupSources.Eligibility(CleanupSources.CrashDumps, name, now.AddDays(-90), now).StartsWith("Có thể", StringComparison.Ordinal), name); }
        Assert.IsFalse(SafeCleaner.Eligibility(CleanupSources.CrashDumps, "Nexalyt.exe.123.dmp", now.AddDays(-90), now).StartsWith("Có thể", StringComparison.Ordinal), "The existing application-file exclusion still applies before category-specific eligibility.");
    }

    [TestMethod]
    public void NewManualSourcesDoNotInheritAutomaticTempAuthority()
    {
        var now = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        Assert.IsTrue(CleanupSources.IsGroup(CleanupSources.ConfiguredTemp)); Assert.IsTrue(CleanupSources.IsGroup(CleanupSources.CrashDumps));
        Assert.IsFalse(CleanupSources.IsGroup("Unknown cleanup source"));
        Assert.IsFalse(CleanupSources.Eligibility("Unknown cleanup source", "old.dmp", now.AddDays(-90), now).StartsWith("Có thể", StringComparison.Ordinal));
        Assert.IsFalse(AutoMaintenance.Candidate(CleanupSources.ConfiguredTemp, "old.tmp", 100, now.AddDays(-90), now, true));
        Assert.IsFalse(AutoMaintenance.Candidate(CleanupSources.CrashDumps, "old.dmp", 100, now.AddDays(-90), now, true));
    }

    [TestMethod]
    public void RegisteredDownloadsAddsDefaultAndMovedProtectionWithoutCreatingACleanupSource()
    {
        var inspected = new List<string>();
        var locations = CleanupSources.DownloadsProtection(@"D:\MovedDownloads", RegistryValueKind.String, ProfileRoot, inspected.Add);
        CollectionAssert.AreEqual(MovedDownloadsLocations, locations.ToArray()); CollectionAssert.AreEqual(MovedDownloadsLocations, inspected.ToArray());
        var protections = ProtectedTrees.Concat(locations).ToArray();
        Assert.ThrowsExactly<IOException>(() => CleanupSources.ValidateConfiguredTemp(@"D:\MovedDownloads\Tmp", WindowsRoot, ProfileRoot, protections));
        Assert.ThrowsExactly<IOException>(() => CleanupSources.ValidateConfiguredTemp(@"d:\moveddownloads\Temp", WindowsRoot, ProfileRoot, protections));
        Assert.ThrowsExactly<IOException>(() => CleanupSources.ValidateConfiguredTemp(ProfileRoot + @"\Downloads\Tmp", WindowsRoot, ProfileRoot, protections));
        Assert.AreEqual(@"D:\MovedDownloads2\Tmp", CleanupSources.ValidateConfiguredTemp(@"D:\MovedDownloads2\Tmp", WindowsRoot, ProfileRoot, protections));
        Assert.IsFalse(CleanupSources.IsGroup(@"D:\MovedDownloads"), "The registry path only adds protection, never deletion authority.");
        var driveRoot = CleanupSources.DownloadsProtection(@"D:\", RegistryValueKind.String, ProfileRoot, _ => { });
        Assert.ThrowsExactly<IOException>(() => CleanupSources.ValidateConfiguredTemp(@"D:\Tmp", WindowsRoot, ProfileRoot, driveRoot));
        Assert.AreEqual(@"E:\Tmp", CleanupSources.ValidateConfiguredTemp(@"E:\Tmp", WindowsRoot, ProfileRoot, driveRoot));
    }

    [TestMethod]
    public void DownloadsExpansionUsesOnlyTheSuppliedProfileAndDeduplicatesItsDefaultLocation()
    {
        var inspected = new List<string>();
        var locations = CleanupSources.DownloadsProtection(@"%userprofile%\Downloads", RegistryValueKind.ExpandString, ProfileRoot, inspected.Add);
        Assert.HasCount(1, locations); Assert.AreEqual(ProfileRoot + @"\Downloads", locations[0]); CollectionAssert.AreEqual(locations.ToArray(), inspected.ToArray());
        var moved = CleanupSources.DownloadsProtection(@"D:\MovedDownloads\", RegistryValueKind.ExpandString, ProfileRoot, _ => { });
        CollectionAssert.AreEqual(MovedDownloadsLocations, moved.ToArray());
        Assert.ThrowsExactly<IOException>(() => CleanupSources.DownloadsProtection(@"%USERPROFILE%\Downloads", RegistryValueKind.String, ProfileRoot, _ => throw new AssertFailedException("A literal registry string must not invoke environment expansion.")));
    }

    [TestMethod]
    public void MissingMalformedOrAmbiguousDownloadsNeverReachProtectionMetadataOrAuthorizeExtras()
    {
        void UnexpectedProbe(string _) => throw new AssertFailedException("An unrecognized value must fail before metadata checks or short-name expansion.");
        foreach (var value in InvalidDownloads)
        {
            var error = Assert.ThrowsExactly<IOException>(() => CleanupSources.DownloadsProtection(value, RegistryValueKind.ExpandString, ProfileRoot, UnexpectedProbe), value);
            Assert.AreEqual("ConfiguredTempProtectionUnavailable", error.Message);
        }
        foreach (var kind in InvalidDownloadsKinds)
        { Assert.ThrowsExactly<IOException>(() => CleanupSources.DownloadsProtection(@"D:\MovedDownloads", kind, ProfileRoot, UnexpectedProbe)); }
        Assert.ThrowsExactly<IOException>(() => CleanupSources.DownloadsProtection(null, RegistryValueKind.String, ProfileRoot, UnexpectedProbe));
        Assert.ThrowsExactly<IOException>(() => CleanupSources.DownloadsProtection(123, RegistryValueKind.String, ProfileRoot, UnexpectedProbe));
        Assert.ThrowsExactly<IOException>(() => CleanupSources.DownloadsProtection(@"D:\MovedDownloads", RegistryValueKind.String, @"P:\Users\SUPPLI~1", UnexpectedProbe));
        Assert.ThrowsExactly<IOException>(() => CleanupSources.ValidateConfiguredTemp(@"D:\Tmp", WindowsRoot, ProfileRoot, AliasedProtection));
    }

    [TestMethod]
    public void DownloadsMetadataDenialOrRedirectionBlocksOnlyConfiguredExtraScope()
    {
        var probes = 0;
        var denied = Assert.ThrowsExactly<IOException>(() => CleanupSources.DownloadsProtection(@"D:\MovedDownloads", RegistryValueKind.String, ProfileRoot, _ =>
        { probes++; throw new UnauthorizedAccessException("supplied private diagnostic"); }));
        Assert.AreEqual("ConfiguredTempProtectionUnavailable", denied.Message); Assert.AreEqual(1, probes);
        var redirected = Assert.ThrowsExactly<IOException>(() => CleanupSources.DownloadsProtection(@"D:\MovedDownloads", RegistryValueKind.String, ProfileRoot, _ => throw new IOException("Đường dẫn chuyển hướng hoặc ngoại tuyến.")));
        Assert.AreEqual("ConfiguredTempProtectionUnavailable", redirected.Message);
        var now = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        StringAssert.StartsWith(SafeCleaner.Eligibility(SafeCleaner.ManualTempGroup, "supplied-recent.bin", now, now), "Có thể");
        StringAssert.StartsWith(SafeCleaner.Eligibility(SafeCleaner.WindowsTempGroup, "supplied-recent.bin", now, now), "Có thể");
    }
}

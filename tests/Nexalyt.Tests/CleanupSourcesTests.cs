using System.IO;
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
        @"D:\Scratch\Temp\12345678901", @"D:\Scratch\Temp\123\456", @"D:\Scratch\Temp\١"];
    private static readonly string[] ProtectedRoots = [@"W:\Windows\Temp", @"w:\windows\System32\Tmp", @"D:\Program Files\Vendor\Temp", @"D:\Program Files (x86)\Vendor\Tmp", @"D:\ProgramData\App\Temp",
        @"P:\Users\SuppliedAccount\Documents\Temp", @"P:\Users\SuppliedAccount\Desktop\Tmp", @"P:\Users\SuppliedAccount\Pictures\Temp", @"P:\Users\SuppliedAccount\Music\Temp",
        @"P:\Users\SuppliedAccount\Videos\Tmp", @"D:\Downloads\Temp"];
    private static readonly string[] DumpNames = ["app.exe.123.dmp", "old.DMP", "game-2026-01-01-12-00-00.dxdmp", "game.dxdmp_preview"];
    private static readonly string[] OtherNames = ["", "app.exe", "report.wer", "dump.dmp.tmp", "dump.mdmp", "dump.hdmp", "dump.dmp:stream", "..\\dump.dmp", "sub\\dump.dmp", "sub/dump.dmp", "dump\n.dmp", "dump.dmp "];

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
}

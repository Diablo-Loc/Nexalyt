using System.IO;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class SafeCleanerTests
{
    internal static string CreateFixture()
    {
        var root = Path.Combine(SafeCleaner.Root("Temp tài khoản"), "NXC-Fixture-" + Guid.NewGuid().ToString("N"));
        using var identity = WindowsIdentity.GetCurrent();
        var security = new DirectorySecurity(); security.SetAccessRuleProtection(true, false); security.SetOwner(identity.User!);
        foreach (var sid in new[] { identity.User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
        { security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); }
        new DirectoryInfo(root).Create(security); return root;
    }
    internal static MaintenanceFile Row(string root, string name, int size = 8192)
    {
        var path = Path.Combine(root, name); File.WriteAllBytes(path, Enumerable.Repeat((byte)71, size).ToArray()); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-10));
        var info = new FileInfo(path);
        return new("Temp tài khoản", Path.GetRelativePath(SafeCleaner.Root("Temp tài khoản"), path), info.Length, new DateTimeOffset(info.LastWriteTimeUtc));
    }
    internal static void RemoveFixture(string root)
    {
        var resolved = Path.GetFullPath(root); var expected = Path.GetFullPath(SafeCleaner.Root("Temp tài khoản")) + Path.DirectorySeparatorChar;
        Assert.IsTrue(resolved.StartsWith(expected, StringComparison.OrdinalIgnoreCase)); Assert.IsTrue(Path.GetFileName(resolved).StartsWith("NXC-Fixture-", StringComparison.Ordinal));
        foreach (var path in Directory.EnumerateFiles(resolved, "*", SearchOption.AllDirectories)) { File.SetAttributes(path, FileAttributes.Normal); }
        Directory.Delete(resolved, true);
    }
    [TestMethod]
    public void DeletesOnlyConfirmedSyntheticLeafAndReopensProtectedHistory()
    {
        var root = CreateFixture();
        try
        {
            var selected = Row(root, "selected.tmp"); var keep = Row(root, "keep.tmp"); var before = SHA256.HashData(File.ReadAllBytes(Path.Combine(root, "keep.tmp")));
            using (var boundary = new CleanerFileAccess(root))
            { using var leaf = boundary.Leaf("selected.tmp", false); Assert.IsTrue(SafeCleaner.Regular(CleanerFileAccess.Query(leaf.Handle))); }
            var plan = SafeCleaner.Preview([selected], false); Assert.AreEqual(1, plan.Targets.Count);
            Assert.IsTrue(File.Exists(Path.Combine(root, "selected.tmp"))); // Preview has no effect.
            var journal = Path.Combine(root, "ledger");
            var result = SafeCleaner.Execute(plan, journal, CancellationToken.None);
            Assert.AreEqual("Completed", result.State, result.Summary + result.Details); Assert.AreEqual(1, result.Deleted); Assert.AreEqual(selected.Bytes, result.LogicalBytes);
            Assert.IsTrue(result.JournalVerified); Assert.IsTrue(result.AllocatedBytes >= result.LogicalBytes);
            Assert.IsFalse(File.Exists(Path.Combine(root, "selected.tmp"))); Assert.IsTrue(File.Exists(Path.Combine(root, "keep.tmp")));
            CollectionAssert.AreEqual(before, SHA256.HashData(File.ReadAllBytes(Path.Combine(root, "keep.tmp"))));
            var history = MaintenanceJournal.Read(journal); Assert.AreEqual(1, history.Count); Assert.AreEqual("Completed", history[0].State);
            var raw = File.ReadAllText(Directory.EnumerateFiles(journal, "*.nxmaint").Single()); Assert.IsFalse(raw.Contains("selected.tmp", StringComparison.Ordinal));
            Assert.ThrowsExactly<IOException>(() => SafeCleaner.Execute(plan, journal, CancellationToken.None));
            Assert.IsTrue(keep.Bytes > 0);
        }
        finally { RemoveFixture(root); }
    }
    [TestMethod]
    public void ChangedLockedReadonlyAndRecentLeavesArePreserved()
    {
        var root = CreateFixture();
        try
        {
            var changed = Row(root, "changed.tmp"); var locked = Row(root, "locked.tmp"); var readOnly = Row(root, "readonly.tmp"); var recent = Row(root, "recent.tmp");
            File.SetAttributes(Path.Combine(root, "readonly.tmp"), FileAttributes.ReadOnly); File.SetLastWriteTimeUtc(Path.Combine(root, "recent.tmp"), DateTime.UtcNow);
            var plan = SafeCleaner.Preview([changed, locked, readOnly, recent], false); Assert.AreEqual(2, plan.Targets.Count); Assert.AreEqual(2, plan.Skipped.Count);
            File.AppendAllText(Path.Combine(root, "changed.tmp"), "changed after preview");
            using var lease = new FileStream(Path.Combine(root, "locked.tmp"), FileMode.Open, FileAccess.Read, FileShare.None);
            var result = SafeCleaner.Execute(plan, Path.Combine(root, "ledger"), CancellationToken.None);
            Assert.AreEqual(0, result.Deleted); Assert.AreEqual(4, result.Skipped); Assert.AreEqual("Partial", result.State);
            foreach (var name in new[] { "changed.tmp", "locked.tmp", "readonly.tmp", "recent.tmp" }) { Assert.IsTrue(File.Exists(Path.Combine(root, name))); }
        }
        finally { RemoveFixture(root); }
    }
    [TestMethod]
    public void CancelJournalFailureAndInterruptedHistoryNeverClaimCleanupSuccess()
    {
        var root = CreateFixture();
        try
        {
            var row = Row(root, "keep.tmp"); var plan = SafeCleaner.Preview([row], false);
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            var result = SafeCleaner.Execute(plan, Path.Combine(root, "cancel-journal"), cancelled.Token);
            Assert.AreEqual("Cancelled", result.State); Assert.AreEqual(0, result.Deleted); Assert.IsTrue(File.Exists(Path.Combine(root, "keep.tmp")));
            var blocked = Path.Combine(root, "not-a-directory"); File.WriteAllText(blocked, "fixture");
            var next = SafeCleaner.Preview([row], false);
            Assert.Throws<IOException>(() => SafeCleaner.Execute(next, blocked, CancellationToken.None));
            Assert.IsTrue(File.Exists(Path.Combine(root, "keep.tmp")));
            var interrupted = Path.Combine(root, "interrupted");
            using (var journal = new MaintenanceJournal(interrupted, Guid.NewGuid(), "Synthetic maintenance", new string('A', 64))) { journal.Append("Started", "No deletion performed; simulated interruption"); }
            Assert.AreEqual("Cần kiểm tra · chưa xác nhận hoàn tất", MaintenanceJournal.Read(interrupted).Single().State);
            var path = Directory.EnumerateFiles(interrupted, "*.nxmaint").Single(); File.AppendAllText(path, "torn");
            Assert.AreEqual("Cần kiểm tra · chưa xác nhận hoàn tất", MaintenanceJournal.Read(interrupted).Single().State);
        }
        finally { RemoveFixture(root); }
    }
    [TestMethod]
    public void CleanerRejectsTraversalWrongSourceAndUntrustedLeafAndPinsNativeShape()
    {
        var root = CreateFixture();
        try
        {
            var row = Row(root, "private.tmp"); var path = Path.Combine(root, "private.tmp");
            var security = new FileInfo(path).GetAccessControl();
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), FileSystemRights.Modify, AccessControlType.Allow));
            new FileInfo(path).SetAccessControl(security);
            Assert.AreEqual(0, SafeCleaner.Preview([row], false).Targets.Count);
            Assert.AreEqual(0, SafeCleaner.Preview([row], true).Targets.Count);
            Assert.ThrowsExactly<IOException>(() => SafeCleaner.Root("C:\\Windows"));
            using var boundary = new CleanerFileAccess(root);
            using var journalOnly = new CleanerFileAccess(root, journalOnly: true);
            Assert.ThrowsExactly<IOException>(() => journalOnly.Leaf("private.tmp", true));
            Assert.ThrowsExactly<IOException>(() => journalOnly.File("gemini-v1.bin", create: true));
            Assert.ThrowsExactly<IOException>(() => boundary.Leaf("..\\outside.tmp", true));
            Assert.IsTrue(File.Exists(path));
            Assert.AreEqual(24, System.Runtime.InteropServices.Marshal.SizeOf<RecycleBinAccess.QueryInfo>());
            Assert.ThrowsExactly<IOException>(() => RecycleBinAccess.ValidateDrive("C:\\Users\\"));
            foreach (var type in new[] { typeof(CleanerFileAccess), typeof(RecycleBinAccess) })
            {
                var imports = type.GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                    .Where(m => m.GetCustomAttributes(typeof(System.Runtime.InteropServices.DllImportAttribute), false).Length != 0).ToArray();
                Assert.AreEqual(type == typeof(CleanerFileAccess) ? 5 : 2, imports.Length);
                foreach (var method in imports)
                {
                    Assert.IsTrue(method.IsPrivate);
                    var paths = (System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute)method.GetCustomAttributes(typeof(System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute), false).Single();
                    Assert.AreEqual(System.Runtime.InteropServices.DllImportSearchPath.System32, paths.Paths);
                }
            }
        }
        finally { RemoveFixture(root); }
    }
}

using System.IO;
using System.Reflection;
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
            Assert.AreEqual(CleanerPreEffectRejectionReason.AlreadyUsed,
                Assert.ThrowsExactly<CleanerPreEffectRejectionException>(() => SafeCleaner.Execute(plan, journal, CancellationToken.None)).Reason);
            Assert.IsTrue(keep.Bytes > 0);
        }
        finally { RemoveFixture(root); }
    }
    [TestMethod]
    public void ReadOnlySharedCleanupTargetsCanPreviewAndDeleteWhileJournalStaysPrivate()
    {
        var root = CreateFixture();
        try
        {
            var read = Row(root, "reader.tmp"); var execute = Row(root, "reader-execute.tmp");
            var reader = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
            foreach (var (name, rights) in new[] { ("reader.tmp", FileSystemRights.Read), ("reader-execute.tmp", FileSystemRights.ReadAndExecute) })
            {
                var file = new FileInfo(Path.Combine(root, name)); var acl = file.GetAccessControl();
                acl.AddAccessRule(new FileSystemAccessRule(reader, rights, AccessControlType.Allow)); file.SetAccessControl(acl);
            }
            var plan = SafeCleaner.Preview([read, execute], false);
            Assert.AreEqual(2, plan.Targets.Count, "Read-only sharing is not permission to mutate a cleanup target. " + string.Join('\n', plan.Skipped));
            Assert.AreEqual(0, plan.Skipped.Count);
            var ledger = Path.Combine(root, "private-ledger");
            var result = SafeCleaner.Execute(plan, ledger, CancellationToken.None);
            Assert.AreEqual("Completed", result.State, result.Summary + result.Details); Assert.AreEqual(2, result.Deleted);
            Assert.IsTrue(result.JournalVerified); Assert.AreEqual(read.Bytes + execute.Bytes, result.LogicalBytes);
            Assert.IsFalse(File.Exists(Path.Combine(root, "reader.tmp"))); Assert.IsFalse(File.Exists(Path.Combine(root, "reader-execute.tmp")));
            Assert.AreEqual("Completed", MaintenanceJournal.Read(ledger).Single().State);
            // The privacy rule for journal payloads remains stronger than the
            // mutation rule for ordinary cleanup targets.
            var journalFile = new FileInfo(Directory.EnumerateFiles(ledger, "*.nxmaint").Single()); var journalAcl = journalFile.GetAccessControl();
            journalAcl.AddAccessRule(new FileSystemAccessRule(reader, FileSystemRights.Read, AccessControlType.Allow)); journalFile.SetAccessControl(journalAcl);
            using var boundary = new CleanerFileAccess(ledger, journalOnly: true); boundary.ValidatePrivateRoot();
            Assert.AreEqual("UntrustedWriter", Assert.ThrowsExactly<IOException>(() => { using var file = boundary.File(journalFile.Name); }).Message);
            Assert.AreEqual("Cần kiểm tra · chưa xác nhận hoàn tất", MaintenanceJournal.Read(ledger).Single().State);
        }
        finally { RemoveFixture(root); }
    }
    private static CleanerTarget SuppliedPreflightTarget(string group = "Temp tài khoản") => new(group, "supplied.tmp", "never-opened-root",
        new CleanerFileAccess.Facts(1, 1, 0, 8192, 8192, 100, 101, 0x20, 1, false, false));
    private static void AssertPreflightHasNoIo(CleanerPlan plan, CleanerPreEffectRejectionReason expected)
    {
        var resolved = 0; var sourceChecks = 0;
        string InvalidSource(string _) { resolved++; return "supplied\0invalid-root"; }
        var error = Assert.ThrowsExactly<CleanerPreEffectRejectionException>(() => SafeCleaner.ExecuteCore(plan, "supplied\0invalid-journal", InvalidSource,
            CancellationToken.None, sourceBusy: _ => { sourceChecks++; return false; }));
        Assert.AreEqual(expected, error.Reason);
        Assert.AreEqual(0, resolved, "Preflight rejection must precede source resolution and all target access.");
        Assert.AreEqual(0, sourceChecks, "Preflight rejection must precede any source-state query.");
        Assert.AreEqual(1, plan.Used, "A rejected execution attempt cannot silently retain executable authority.");
    }
    [TestMethod]
    public void InvalidCurrentPlansAreTypedRejectionsBeforeAnyRootOrJournalAccess()
    {
        var manual = SuppliedPreflightTarget(SafeCleaner.ManualTempGroup);
        CleanerPlan[] invalid =
        [
            new([], [], false),
            new(Enumerable.Repeat(SuppliedPreflightTarget(), SafeCleaner.MaximumSelected + 1).ToArray(), [], false),
            new([manual], [], true, manualTemp: true),
            new([manual], [], false, recoverFiles: true, manualTemp: true),
            new([manual], [], false, authority: "AutoTemp", manualTemp: true),
            new([SuppliedPreflightTarget()], [], false, manualTemp: true),
            new([manual], [], false)
        ];
        foreach (var plan in invalid) { AssertPreflightHasNoIo(plan, CleanerPreEffectRejectionReason.InvalidPlan); }
    }
    [TestMethod]
    public void UsedExpiredAndFuturePlansAreTypedRejectionsBeforeAnyRootOrJournalAccess()
    {
        var used = new CleanerPlan([SuppliedPreflightTarget()], [], false) { Used = 1 };
        AssertPreflightHasNoIo(used, CleanerPreEffectRejectionReason.AlreadyUsed);
        var timestamp = typeof(CleanerPlan).GetProperty(nameof(CleanerPlan.At), BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var at in new[] { DateTimeOffset.UtcNow.AddMinutes(-6), DateTimeOffset.UtcNow.AddMinutes(1) })
        {
            var plan = new CleanerPlan([SuppliedPreflightTarget()], [], false);
            timestamp.SetValue(plan, at); // Supplied clock fixture; no filesystem interaction.
            AssertPreflightHasNoIo(plan, CleanerPreEffectRejectionReason.Expired);
            Assert.AreEqual(at, plan.At);
        }
    }
    [TestMethod]
    public void ManualTempAcceptsOnlyMatchingInheritedModifyForOwnedItems()
    {
        var user = new SecurityIdentifier("S-1-5-21-100-200-300-1001");
        var other = new SecurityIdentifier("S-1-5-21-100-200-300-1002");
        const int modify = (int)(FileSystemRights.Modify | FileSystemRights.Synchronize);
        RawSecurityDescriptor Descriptor(AceFlags flags, SecurityIdentifier principal, int rights, SecurityIdentifier owner)
        {
            var sd = AclFixture(owner, user);
            sd.DiscretionaryAcl!.InsertAce(1, new CommonAce(flags, AceQualifier.AccessAllowed, rights, principal, false, null));
            return sd;
        }
        const AceFlags both = AceFlags.ObjectInherit | AceFlags.ContainerInherit;
        var source = Descriptor(both, other, modify, user);
        var target = Descriptor(AceFlags.Inherited, other, modify, user);
        const CleanerFileAccess.SecurityPurpose cleanup = CleanerFileAccess.SecurityPurpose.CleanupTarget;
        CleanerFileAccess.ValidateSecurityDescriptor(target, user, cleanup, source);
        Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(target, user, cleanup));
        Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(target, user, CleanerFileAccess.SecurityPurpose.PrivateData, source));
        Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(source, user, cleanup, source));
        Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(target, user, cleanup, AclFixture(user, user)));
        Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(Descriptor(AceFlags.Inherited, other, modify | 0x40000, user), user, cleanup, source));
        Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(Descriptor(AceFlags.Inherited, other, modify, other), user, cleanup, source));
        var everyone = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
        Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(Descriptor(AceFlags.Inherited, everyone, modify, user), user, cleanup, Descriptor(both, everyone, modify, user)));
    }

    [TestMethod]
    public void WindowsTempCreateOnlyRuleIsDirectoryScopedAndBoundToTrustedParent()
    {
        var user = new SecurityIdentifier("S-1-5-21-100-200-300-1001");
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        const AceFlags inherited = AceFlags.Inherited | AceFlags.ContainerInherit;
        RawSecurityDescriptor Descriptor(SecurityIdentifier owner, AceFlags flags, int mask = 0x100026, SecurityIdentifier? principal = null)
        {
            var sd = AclFixture(owner, user);
            sd.DiscretionaryAcl!.InsertAce(1, new CommonAce(flags, AceQualifier.AccessAllowed, mask, principal ?? users, false, null));
            return sd;
        }
        var root = Descriptor(system, AceFlags.ContainerInherit);
        var directory = Descriptor(user, inherited);
        const CleanerFileAccess.SecurityPurpose cleanup = CleanerFileAccess.SecurityPurpose.CleanupTarget;
        CleanerFileAccess.ValidateSecurityDescriptor(directory, user, cleanup, systemTempDirectory: root);
        Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(directory, user, cleanup));
        Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(directory, user, CleanerFileAccess.SecurityPurpose.PrivateData, systemTempDirectory: root));
        foreach (var denied in new[] { Descriptor(system, inherited), Descriptor(user, AceFlags.ContainerInherit),
            Descriptor(user, inherited | AceFlags.ObjectInherit), Descriptor(user, inherited, 0x100066),
            Descriptor(user, inherited, 0x110026), Descriptor(user, inherited, 0x140026),
            Descriptor(user, inherited, principal: new SecurityIdentifier(WellKnownSidType.WorldSid, null)) })
        { Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(denied, user, cleanup, systemTempDirectory: root)); }
        foreach (var invalid in new[] { Descriptor(user, AceFlags.ContainerInherit), Descriptor(system, AceFlags.None),
            Descriptor(system, AceFlags.ContainerInherit, 0x100066), AclFixture(system, user) })
        { Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(directory, user, cleanup, systemTempDirectory: invalid)); }
    }

    [TestMethod]
    public void ManualTempIncludesHiddenAndCompressedButKeepsProtectedObjects()
    {
        var file = new CleanerFileAccess.Facts(1, 2, 3, 1024, 512, 1, 1, (uint)(FileAttributes.Hidden | FileAttributes.Compressed), 1, false, false);
        Assert.IsTrue(SafeCleaner.Regular(file, temp: true));
        Assert.IsFalse(SafeCleaner.Regular(file));
        foreach (var flag in new[] { FileAttributes.System, FileAttributes.ReparsePoint, FileAttributes.Offline, FileAttributes.ReadOnly })
        { Assert.IsFalse(SafeCleaner.Regular(file with { Attributes = file.Attributes | (uint)flag }, temp: true)); }
        Assert.IsFalse(SafeCleaner.Regular(file with { Links = 2 }, temp: true));
    }

    private static RawSecurityDescriptor AclFixture(SecurityIdentifier owner, SecurityIdentifier user, uint otherAccess = 0)
    {
        var acl = new RawAcl(GenericAcl.AclRevision, 2);
        acl.InsertAce(0, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, (int)FileSystemRights.FullControl, user, false, null));
        if (otherAccess != 0)
        { acl.InsertAce(1, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, unchecked((int)otherAccess), new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), false, null)); }
        return new(ControlFlags.DiscretionaryAclPresent | ControlFlags.SelfRelative, owner, user, null, acl);
    }
    [TestMethod]
    public void CleanupAclPolicyRejectsEachMutationRightAndAcceptsOnlyReadOnlySharing()
    {
        var user = new SecurityIdentifier("S-1-5-21-100-200-300-1001");
        // Independent access-right cases: generic all/write, delete, change ACL,
        // take owner, file write/append/EA/attributes and delete-child.
        uint[] mutations = [0x10000000, 0x40000000, 0x00010000, 0x00040000, 0x00080000, 0x00000002, 0x00000004, 0x00000010, 0x00000100, 0x00000040];
        foreach (var access in mutations)
        {
            var error = Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(AclFixture(user, user, access), user, CleanerFileAccess.SecurityPurpose.CleanupTarget));
            Assert.AreEqual("UntrustedWriter", error.Message, $"Mutation right 0x{access:X8} must remain blocked.");
        }
        // Generic read/execute, file read/data/EA/attributes, execute, read-control
        // and synchronize cannot authorize mutation of the held cleanup target.
        uint[] readers = [0x80000000, 0x20000000, 0x00000001, 0x00000008, 0x00000080, 0x00000020, 0x00020000, 0x00100000,
            (uint)FileSystemRights.Read, (uint)FileSystemRights.ReadAndExecute];
        foreach (var access in readers)
        { CleanerFileAccess.ValidateSecurityDescriptor(AclFixture(user, user, access), user, CleanerFileAccess.SecurityPurpose.CleanupTarget); }
        foreach (var access in new uint[] { 0x80000000, 0x20000000, 0x00000001, 0x00000008, (uint)FileSystemRights.Read, (uint)FileSystemRights.ReadAndExecute })
        { Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(AclFixture(user, user, access), user, CleanerFileAccess.SecurityPurpose.PrivateData)); }
    }
    [TestMethod]
    public void CleanupAndPrivateDataKeepTheSameOwnerTrustAndRejectUnsupportedPermissions()
    {
        var user = new SecurityIdentifier("S-1-5-21-100-200-300-1001");
        var owners = new[] { user, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) };
        var rejected = new[] { new SecurityIdentifier("S-1-5-21-100-200-300-1002"), new SecurityIdentifier("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464") };
        foreach (var purpose in new[] { CleanerFileAccess.SecurityPurpose.CleanupTarget, CleanerFileAccess.SecurityPurpose.PrivateData })
        {
            foreach (var owner in owners) { CleanerFileAccess.ValidateSecurityDescriptor(AclFixture(owner, user), user, purpose); }
            foreach (var owner in rejected)
            { Assert.AreEqual("UntrustedSecurity", Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(AclFixture(owner, user), user, purpose)).Message); }
            var missingAcl = new RawSecurityDescriptor(ControlFlags.SelfRelative, user, user, null, null);
            Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(missingAcl, user, purpose));
            var callbackAcl = AclFixture(user, user);
            callbackAcl.DiscretionaryAcl!.InsertAce(1, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, (int)FileSystemRights.Read, new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), true, []));
            Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(callbackAcl, user, purpose));
        }
        Assert.ThrowsExactly<IOException>(() => CleanerFileAccess.ValidateSecurityDescriptor(AclFixture(user, user), user, (CleanerFileAccess.SecurityPurpose)99));
    }
    [TestMethod]
    public void PrivateJournalRootsAndRecoveryPayloadsContinueRejectingSharedReaders()
    {
        var root = CreateFixture();
        try
        {
            Row(root, "recovery.tmp"); var file = new FileInfo(Path.Combine(root, "recovery.tmp"));
            var before = SHA256.HashData(File.ReadAllBytes(file.FullName)); var reader = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
            var acl = file.GetAccessControl(); acl.AddAccessRule(new FileSystemAccessRule(reader, FileSystemRights.Read, AccessControlType.Allow)); file.SetAccessControl(acl);
            using (var boundary = new CleanerFileAccess(root))
            {
                using (var cleanup = boundary.Leaf(file.Name, false)) { Assert.IsTrue(SafeCleaner.Regular(CleanerFileAccess.Query(cleanup.Handle))); }
                Assert.AreEqual("UntrustedWriter", Assert.ThrowsExactly<IOException>(() => { using var payload = boundary.RecoveryFile(file.Name, create: false); }).Message);
            }
            var directory = new DirectoryInfo(Path.Combine(root, "private-records")); directory.Create();
            var directoryAcl = directory.GetAccessControl(); directoryAcl.AddAccessRule(new FileSystemAccessRule(reader, FileSystemRights.Read, AccessControlType.Allow)); directory.SetAccessControl(directoryAcl);
            using (var journalBoundary = new CleanerFileAccess(directory.FullName, journalOnly: true))
            { Assert.AreEqual("UntrustedWriter", Assert.ThrowsExactly<IOException>(journalBoundary.ValidatePrivateRoot).Message); }
            Assert.AreEqual("UntrustedWriter", Assert.ThrowsExactly<IOException>(() => { using var journal = new MaintenanceJournal(directory.FullName, Guid.NewGuid(), "Owned privacy fixture", new string('A', 64)); }).Message);
            Assert.IsFalse(Directory.EnumerateFileSystemEntries(directory.FullName).Any());
            CollectionAssert.AreEqual(before, SHA256.HashData(File.ReadAllBytes(file.FullName)));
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
                Assert.AreEqual(type == typeof(CleanerFileAccess) ? 6 : 2, imports.Length);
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

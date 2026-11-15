using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32.SafeHandles;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class RecordingFileBoundaryTests
{
    private static readonly Guid Recording = new("9d15bf0b-66d4-4351-b26f-bb517d1179b2");
    private static readonly SecurityIdentifier User = new("S-1-5-21-100-200-300-1001");
    private const string Root = @"C:\Lab\Recordings";

    [TestMethod]
    public void HoldsAncestorChainAndValidatesDestinationIdentityWithoutDataIo()
    {
        var api = new FakeApi();
        using (var root = RecordingFileBoundary.Open(api, Root))
        {
            using var file = root.CreateNew(Recording);
            Assert.AreEqual(4, api.OpenHandleCount);
            var result = root.RenamePartial(file);
            Assert.IsTrue(result.NamespaceIdentityVerified); Assert.IsFalse(result.CancellationObserved);
            Assert.AreEqual(1, api.RenameCalls);
            Assert.AreEqual(RecordingOpenPurpose.PublicationInspect, api.Opens[^1].Purpose);
            Assert.AreEqual(RecordingFileBoundary.Leaf(Recording, false), api.Opens[^1].Name);
            Assert.AreEqual(5, api.MaximumOpenHandles); //3ancestor+2data, no OS handles created.
            Assert.IsFalse(file.Handle.IsClosed);
            Assert.ThrowsExactly<RecordingBoundaryException>(() => root.RenamePartial(file));
        }
        Assert.IsTrue(api.Handles.All(item => item.Handle.IsClosed));
    }

    [TestMethod]
    [DataRow(@"C:\Lab\..\Recordings")]
    [DataRow(@"C:\Lab\Recordings.")]
    [DataRow(@"C:\Lab\Recordings ")]
    [DataRow(@"C:\Lab\\Recordings")]
    [DataRow(@"C:\Lab\NUL")]
    [DataRow(@"C:\Lab\COM1.txt")]
    [DataRow(@"C:\Lab\record:ads")]
    [DataRow(@"C:\Lab/Recordings")]
    [DataRow(@"\\server\share\Recordings")]
    [DataRow(@"\\?\C:\Lab\Recordings")]
    [DataRow(@"C:Recordings")]
    [DataRow(@"C:\")]
    public void InvalidRootIsRejectedBeforeAnyApiCall(string path)
    {
        var api = new FakeApi();
        var error = Assert.ThrowsExactly<RecordingBoundaryException>(() => RecordingFileBoundary.Open(api, path));
        Assert.AreEqual(RecordingBoundaryCode.InvalidPath, error.Code); Assert.AreEqual(0, api.Handles.Count);
    }

    [TestMethod]
    [DataRow("metadata")]
    [DataRow("acl")]
    [DataRow("root-recheck")]
    [DataRow("open")]
    [DataRow("late-cancel")]
    public void FailedRootAcquisitionClosesEveryAcquiredHandle(string fault)
    {
        var api = new FakeApi(); using var cancel = new CancellationTokenSource();
        if (fault == "metadata") { api.OnQuery = node => { if (node.Name == "Lab") { throw new IOException("private-CANARY"); } }; }
        if (fault == "acl") { api.OnSecurity = node => node.Name == "Lab" ? [] : null; }
        if (fault == "root-recheck") { api.OnQuery = node => { if (node.Name == "C:" && node.Queries == 2) { node.Facts = node.Facts with { Identity = new(1, 999, 0) }; } }; }
        if (fault == "open") { api.BeforeOpen = (_, name, _) => { if (name == "Recordings") { throw new IOException("private-CANARY"); } }; }
        if (fault == "late-cancel") { api.OnQuery = node => { if (node.Name == "Recordings" && node.Queries == 2) { cancel.Cancel(); } }; }
        if (fault == "late-cancel") { Assert.ThrowsExactly<OperationCanceledException>(() => RecordingFileBoundary.Open(api, Root, cancel.Token)); }
        else
        {
            var error = Assert.ThrowsExactly<RecordingBoundaryException>(() => RecordingFileBoundary.Open(api, Root));
            Assert.IsFalse(error.ToString().Contains("CANARY", StringComparison.Ordinal));
        }
        Assert.IsTrue(api.Handles.Count > 0); Assert.IsTrue(api.Handles.All(item => item.Handle.IsClosed));
    }

    [TestMethod]
    [DataRow("reparse")]
    [DataRow("tag")]
    [DataRow("directory")]
    [DataRow("links")]
    [DataRow("zero-links")]
    [DataRow("volume")]
    [DataRow("zero-id")]
    [DataRow("delete-pending")]
    [DataRow("negative-length")]
    [DataRow("oversize")]
    [DataRow("security")]
    public void UntrustedNewFileIsClosedAndPreservedWithoutRetryOrFallback(string fault)
    {
        var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, Root);
        api.OnQuery = node =>
        {
            if (node.Facts.Directory) { return; }
            node.Facts = fault switch
            {
                "reparse" => node.Facts with { Attributes = 0x400 },
                "tag" => node.Facts with { ReparseTag = 1 },
                "directory" => node.Facts with { Directory = true, Attributes = 0x10 },
                "links" => node.Facts with { Links = 2 },
                "zero-links" => node.Facts with { Links = 0 },
                "volume" => node.Facts with { Identity = new(2, 77, 0) },
                "zero-id" => node.Facts with { Identity = new(1, 0, 0) },
                "delete-pending" => node.Facts with { DeletePending = true },
                "negative-length" => node.Facts with { Length = -1 },
                "oversize" => node.Facts with { Length = 500L * 1024 * 1024 + 1 },
                _ => node.Facts,
            };
        };
        if (fault == "security") { api.OnSecurity = node => !node.Facts.Directory ? [] : null; }
        Assert.ThrowsExactly<RecordingBoundaryException>(() => root.CreateNew(Recording));
        Assert.HasCount(1, api.CreatedObjects); Assert.AreEqual(1, api.Opens.Count(item => item.Purpose == RecordingOpenPurpose.CreatePartial));
        Assert.IsTrue(api.Handles.Where(item => !item.Node.Facts.Directory || item.Node.Name.EndsWith(".partial", StringComparison.Ordinal)).All(item => item.Handle.IsClosed));
        Assert.AreEqual(0, api.RenameCalls);
    }

    [TestMethod]
    [DataRow("root-id")]
    [DataRow("root-tag")]
    [DataRow("root-acl")]
    public void RootChangeIsRejectedBeforeCreatingAnyFile(string fault)
    {
        var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, Root);
        var node = api.Handles.Single(item => item.Node.Name == "Recordings").Node;
        if (fault == "root-id") { node.Facts = node.Facts with { Identity = new(1, 991, 0) }; }
        if (fault == "root-tag") { node.Facts = node.Facts with { ReparseTag = 123 }; }
        if (fault == "root-acl") { api.OnSecurity = item => item == node ? Security("S-1-1-0", 0x10000) : null; }
        Assert.ThrowsExactly<RecordingBoundaryException>(() => root.CreateNew(Recording)); Assert.HasCount(0, api.CreatedObjects);
    }

    [TestMethod]
    [DataRow("rename-fail")]
    [DataRow("target-denied")]
    [DataRow("target-id")]
    [DataRow("target-links")]
    [DataRow("root-postchange")]
    public void AmbiguousPublicationIsTerminalAndNeverBecomesCompleted(string fault)
    {
        var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, Root); using var file = root.CreateNew(Recording);
        if (fault == "rename-fail") { api.OnRename = () => throw new IOException("private-CANARY"); }
        if (fault == "target-denied") { api.BeforeOpen = (_, _, purpose) => { if (purpose == RecordingOpenPurpose.PublicationInspect) { throw new IOException("private-CANARY"); } }; }
        api.OnQuery = node =>
        {
            if (fault == "target-id" && api.LastPurpose == RecordingOpenPurpose.PublicationInspect && !node.Facts.Directory)
            { node.Facts = node.Facts with { Identity = new(1, 900, 0) }; }
            if (fault == "target-links" && api.LastPurpose == RecordingOpenPurpose.PublicationInspect && !node.Facts.Directory)
            { node.Facts = node.Facts with { Links = 2 }; }
            if (fault == "root-postchange" && api.RenameCalls > 0 && node.Name == "Recordings")
            { node.Facts = node.Facts with { Identity = new(1, 800, 0) }; }
        };
        var error = Assert.ThrowsExactly<RecordingBoundaryException>(() => root.RenamePartial(file));
        Assert.AreEqual(RecordingBoundaryCode.PublicationUncertain, error.Code);
        Assert.IsFalse(error.ToString().Contains("CANARY", StringComparison.Ordinal)); Assert.IsTrue(file.RenameAttempted);
        Assert.ThrowsExactly<RecordingBoundaryException>(() => root.RenamePartial(file)); Assert.AreEqual(1, api.RenameCalls);
        Assert.AreEqual(4, api.OpenHandleCount); //Metadata temporary is always closed; roots/file retained until explicit dispose.
    }

    [TestMethod]
    public void ExistingFinalObjectIsPreservedOnPublicationCollision()
    {
        var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, Root); using var file = root.CreateNew(Recording);
        var target = api.SeedFinal(Recording); var identity = target.Facts.Identity;
        var error = Assert.ThrowsExactly<RecordingBoundaryException>(() => root.RenamePartial(file));
        Assert.AreEqual(RecordingBoundaryCode.PublicationUncertain, error.Code);
        Assert.AreEqual(identity, target.Facts.Identity); Assert.AreSame(target, api.FindFinal(Recording));
        Assert.AreEqual(RecordingFileBoundary.Leaf(Recording, true), api.CreatedObjects[0].Name);
        Assert.AreEqual(1, api.RenameCalls); Assert.IsFalse(file.Handle.IsClosed);
    }

    [TestMethod]
    [DataRow(32u)]
    [DataRow(0x103u)] // STATUS_PENDING must never become a publication acknowledgement.
    [DataRow(0xC000000Du)]
    [DataRow(0xC0000022u)]
    public void PublicationFailureKeepsFixedStageAndNumericCauseWithoutRawExceptions(uint nativeStatus)
    {
        var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, Root); using var file = root.CreateNew(Recording);
        api.OnRename = () => throw new RecordingBoundaryException(RecordingBoundaryCode.OpenFailed, RecordingBoundaryStage.Rename, nativeStatus);
        var error = Assert.ThrowsExactly<RecordingBoundaryException>(() => root.RenamePartial(file));
        Assert.AreEqual(RecordingBoundaryCode.PublicationUncertain, error.Code);
        Assert.AreEqual(RecordingBoundaryStage.Rename, error.Stage); Assert.AreEqual(nativeStatus, error.NativeStatus);
        Assert.IsNull(error.InnerException);
        Assert.AreEqual(RecordingBoundaryCode.InvalidRecord, Assert.ThrowsExactly<RecordingBoundaryException>(() => root.RenamePartial(file)).Code);
        Assert.AreEqual(1, api.RenameCalls); Assert.IsFalse(file.Handle.IsClosed);
    }

    [TestMethod]
    public void CancellationAfterRenameStillVerifiesIdentityAndReportsItsActualOutcome()
    {
        var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, Root); using var file = root.CreateNew(Recording);
        using var cancel = new CancellationTokenSource(); api.OnRename = cancel.Cancel;
        var result = root.RenamePartial(file, cancel.Token);
        Assert.IsTrue(result.NamespaceIdentityVerified); Assert.IsTrue(result.CancellationObserved);
        Assert.AreEqual(RecordingOpenPurpose.PublicationInspect, api.Opens[^1].Purpose);
    }

    [TestMethod]
    public void BoundsForeignOwnershipRecoveryAndPrecancellationAreEnforcedBeforeEffects()
    {
        var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, Root);
        using var first = root.CreateNew(Recording); using var second = root.CreateNew(Guid.NewGuid()); var calls = api.Opens.Count;
        Assert.AreEqual(RecordingBoundaryCode.Capacity, Assert.ThrowsExactly<RecordingBoundaryException>(() => root.CreateNew(Guid.NewGuid())).Code);
        Assert.AreEqual(RecordingBoundaryCode.Capacity, Assert.ThrowsExactly<RecordingBoundaryException>(() => root.RenamePartial(first)).Code);
        Assert.AreEqual(calls, api.Opens.Count); second.Dispose();
        using var other = RecordingFileBoundary.Open(new FakeApi(), Root);
        Assert.ThrowsExactly<RecordingBoundaryException>(() => other.RenamePartial(first));
        using var canceled = new CancellationTokenSource(); canceled.Cancel(); calls = api.Opens.Count;
        Assert.ThrowsExactly<OperationCanceledException>(() => root.CreateNew(Guid.NewGuid(), canceled.Token)); Assert.AreEqual(calls, api.Opens.Count);
        first.Dispose();
        using var recovery = root.OpenRecovery(Recording, partial: true);
        Assert.AreEqual(RecordingOpenPurpose.RecoveryRead, api.Opens[^1].Purpose);
        Assert.ThrowsExactly<RecordingBoundaryException>(() => root.RenamePartial(recovery)); Assert.AreEqual(0, api.RenameCalls);
        Assert.ThrowsExactly<RecordingBoundaryException>(() => root.CreateNew(Guid.Empty));
    }

    [TestMethod]
    public void UnicodeParentComponentsRemainLiteralWhileInvalidUtf16AndDosNamesAreRejected()
    {
        foreach (var path in new[] { @"C:\Users\Nguyễn\Recordings", @"C:\Lab\余\Nexalyt", "C:\\Lab\\\U0001F4C1\\Recordings" })
        {
            var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, path);
            CollectionAssert.AreEqual(path[3..].Split('\\'), api.Opens.Select(item => item.Name).ToArray());
        }
        foreach (var component in new[] { "COM¹.txt", "LPT²", "CON .txt", "CONIN$", new string((char)0xD800, 1), "bad\0name", "bad*name" })
        {
            var api = new FakeApi();
            Assert.ThrowsExactly<RecordingBoundaryException>(() => RecordingFileBoundary.Open(api, "C:\\Lab\\" + component));
            Assert.HasCount(0, api.Handles);
        }
    }

    [TestMethod]
    public void DirectoryDepthHasAFiniteBoundWithoutOpeningAnOversizedChain()
    {
        var api = new FakeApi();
        Assert.ThrowsExactly<RecordingBoundaryException>(() => RecordingFileBoundary.Open(api, "C:\\" + string.Join('\\', Enumerable.Repeat("d", 32))));
        Assert.HasCount(0, api.Handles);
        using var root = RecordingFileBoundary.Open(api, "C:\\" + string.Join('\\', Enumerable.Range(0, 31).Select(i => "d" + i)));
        Assert.AreEqual(32, api.OpenHandleCount);
    }

    [TestMethod]
    [DataRow("owner")]
    [DataRow("null-dacl")]
    [DataRow("write")]
    [DataRow("read")]
    [DataRow("inherit-only")]
    [DataRow("callback")]
    [DataRow("large")]
    public void SameHandleSecurityRejectsUnprovenOwnerOrPrivateRootAccess(string fault)
    {
        var api = new FakeApi();
        api.OnSecurity = node => node.Name != "Recordings" ? null : fault switch
        {
            "owner" => Security(owner: "S-1-1-0"),
            "null-dacl" => Security(nullDacl: true),
            "write" => Security("S-1-1-0", 0x2),
            "read" => Security("S-1-1-0", 0x1),
            "inherit-only" => Security("S-1-1-0", 0x2, AceFlags.InheritOnly | AceFlags.ObjectInherit),
            "callback" => Security("S-1-1-0", 0x2, callback: true),
            "large" => new byte[65537],
            _ => null,
        };
        Assert.ThrowsExactly<RecordingBoundaryException>(() => RecordingFileBoundary.Open(api, Root));
        Assert.IsTrue(api.Handles.All(item => item.Handle.IsClosed));
    }

    [TestMethod]
    public async Task ConcurrentCallsDoNotQueueAndDisposeDoesNotPretendPendingWorkWasClosed()
    {
        var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, Root);
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        api.BeforeOpen = (_, _, purpose) => { if (purpose == RecordingOpenPurpose.CreatePartial) { entered.Set(); release.Wait(); } };
        var work = Task.Run(() => root.CreateNew(Recording));
        try
        {
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(5)));
            Assert.AreEqual(RecordingBoundaryCode.Busy, Assert.ThrowsExactly<RecordingBoundaryException>(() => root.CreateNew(Guid.NewGuid())).Code);
            Assert.AreEqual(RecordingBoundaryCode.Busy, Assert.ThrowsExactly<RecordingBoundaryException>(root.Dispose).Code);
            Assert.AreEqual(3, api.OpenHandleCount);
        }
        finally { release.Set(); }
        using var file = await work;
        file.Dispose(); root.Dispose();
        Assert.IsTrue(api.Handles.All(item => item.Handle.IsClosed));
    }

    [TestMethod]
    public void SameThreadReentrancyIsBusyRatherThanBypassingTheHandleBound()
    {
        var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, Root);
        api.BeforeOpen = (_, _, purpose) =>
        {
            if (purpose == RecordingOpenPurpose.CreatePartial)
            { Assert.AreEqual(RecordingBoundaryCode.Busy, Assert.ThrowsExactly<RecordingBoundaryException>(() => root.CreateNew(Guid.NewGuid())).Code); }
        };
        using var file = root.CreateNew(Recording); Assert.HasCount(1, api.CreatedObjects);
    }

    [TestMethod]
    public void LateCreateCancellationClosesTheHandleAndPreservesTheUnwrittenPartial()
    {
        var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, Root); using var canceled = new CancellationTokenSource();
        api.OnQuery = node => { if (!node.Facts.Directory) { canceled.Cancel(); } };
        Assert.ThrowsExactly<OperationCanceledException>(() => root.CreateNew(Recording, canceled.Token));
        Assert.HasCount(1, api.CreatedObjects); Assert.AreEqual(3, api.OpenHandleCount); Assert.AreEqual(0, api.RenameCalls);
    }

    [TestMethod]
    public void ExistingPartialIsNotReopenedOrOverwrittenByDuplicateCreate()
    {
        var api = new FakeApi(); using var root = RecordingFileBoundary.Open(api, Root); using var file = root.CreateNew(Recording);
        var original = api.CreatedObjects[0];
        Assert.ThrowsExactly<RecordingBoundaryException>(() => root.CreateNew(Recording));
        Assert.HasCount(1, api.CreatedObjects); Assert.AreSame(original, api.CreatedObjects[0]); Assert.IsFalse(file.Handle.IsClosed);
        Assert.AreEqual(4, api.OpenHandleCount); Assert.AreEqual(0, api.RenameCalls);
    }

    [TestMethod]
    public void NativeParametersAndX64LayoutAreVerifiedWithoutCallingAnyImportedMethod()
    {
        Assert.AreEqual(16, Marshal.SizeOf<WindowsRecordingFileApi.UnicodeString>());
        Assert.AreEqual(48, Marshal.SizeOf<WindowsRecordingFileApi.ObjectAttributes>());
        Assert.AreEqual(16, Marshal.SizeOf<WindowsRecordingFileApi.IoStatusBlock>());
        Assert.AreEqual(0, Marshal.OffsetOf<WindowsRecordingFileApi.IoStatusBlock>("Status").ToInt32());
        Assert.AreEqual(8, Marshal.OffsetOf<WindowsRecordingFileApi.IoStatusBlock>("Information").ToInt32());
        Assert.AreEqual(8, Marshal.OffsetOf<WindowsRecordingFileApi.UnicodeString>("Buffer").ToInt32());
        Assert.AreEqual(8, Marshal.OffsetOf<WindowsRecordingFileApi.ObjectAttributes>("RootDirectory").ToInt32());
        Assert.AreEqual(16, Marshal.OffsetOf<WindowsRecordingFileApi.ObjectAttributes>("ObjectName").ToInt32());
        Assert.AreEqual(24, Marshal.OffsetOf<WindowsRecordingFileApi.ObjectAttributes>("Attributes").ToInt32());
        Assert.AreEqual(32, Marshal.OffsetOf<WindowsRecordingFileApi.ObjectAttributes>("SecurityDescriptor").ToInt32());
        Assert.AreEqual(40, Marshal.OffsetOf<WindowsRecordingFileApi.ObjectAttributes>("SecurityQualityOfService").ToInt32());
        var partial = RecordingFileBoundary.Leaf(Recording, true); var final = RecordingFileBoundary.Leaf(Recording, false);
        var create = WindowsRecordingFileApi.Parameters(partial, RecordingOpenPurpose.CreatePartial);
        Assert.AreEqual(0u, create.Share); Assert.AreEqual(2u, create.Disposition); Assert.AreEqual(0x00130083u, create.Access);
        Assert.AreEqual(0x00200060u, create.Options);
        var inspect = WindowsRecordingFileApi.Parameters(final, RecordingOpenPurpose.PublicationInspect);
        Assert.AreEqual(0x00120080u, inspect.Access); Assert.AreEqual(7u, inspect.Share); Assert.AreEqual(1u, inspect.Disposition);
        Assert.AreEqual(0x00120081u, WindowsRecordingFileApi.Parameters(partial, RecordingOpenPurpose.RecoveryRead).Access);
        var delete = WindowsRecordingFileApi.Parameters(final, RecordingOpenPurpose.SelectedDelete);
        Assert.AreEqual(0x00130081u, delete.Access); Assert.AreEqual(0u, delete.Share); Assert.AreEqual(1u, delete.Disposition);
        Assert.AreEqual(0u, delete.Access & 2u); Assert.AreEqual(0u, delete.Options & 0x1000u); //No WRITE_DATA/DeleteOnClose.
        var bytes = WindowsRecordingFileApi.RenameBuffer(12345, final);
        // WDK FILE_RENAME_INFORMATION requires sizeof(struct) + filename bytes, including x64 tail alignment.
        Assert.AreEqual(24, Marshal.SizeOf<NativeRenameHeader>());
        Assert.IsTrue(bytes.Length >= Marshal.SizeOf<NativeRenameHeader>() + Encoding.Unicode.GetByteCount(final), "Rename buffer must include the aligned SDK structure size, not just the filename offset and NUL.");
        Assert.IsTrue(bytes.AsSpan(0, 8).ToArray().All(item => item == 0)); //No replace/POSIX flag.
        Assert.AreEqual(12345L, BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(8)));
        Assert.AreEqual((uint)final.Length * 2, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16)));
        Assert.AreEqual(final, Encoding.Unicode.GetString(bytes, 20, final.Length * 2));
        Assert.AreEqual((byte)0, bytes[^1]); Assert.AreEqual((byte)0, bytes[^2]);
        Assert.ThrowsExactly<RecordingBoundaryException>(() => WindowsRecordingFileApi.Parameters(@"..\bad", RecordingOpenPurpose.CreatePartial));
        Assert.ThrowsExactly<RecordingBoundaryException>(() => WindowsRecordingFileApi.RenameBuffer(123, partial));
        var rename = typeof(WindowsRecordingFileApi).GetMethod("NtSetInformationFile", BindingFlags.NonPublic | BindingFlags.Static)!;
        var arguments = rename.GetParameters();
        Assert.HasCount(5, arguments);
        Assert.AreEqual(typeof(SafeFileHandle), arguments[0].ParameterType);
        Assert.AreEqual(typeof(WindowsRecordingFileApi.IoStatusBlock).MakeByRefType(), arguments[1].ParameterType); Assert.IsTrue(arguments[1].IsOut);
        Assert.AreEqual(typeof(byte[]), arguments[2].ParameterType); Assert.IsTrue(arguments[2].IsIn);
        Assert.AreEqual(typeof(uint), arguments[3].ParameterType); Assert.AreEqual(typeof(int), arguments[4].ParameterType);
        Assert.IsNull(typeof(WindowsRecordingFileApi).TypeInitializer); //No static activation side effect.
        Assert.AreEqual(5, typeof(WindowsRecordingFileApi).GetMethods(BindingFlags.NonPublic | BindingFlags.Static).Count(method => method.GetCustomAttribute<DllImportAttribute>() is not null));
    }

    [TestMethod]
    public void SuppliedMetadataBytesHaveDocumentedOffsetsAndStrictBooleanFields()
    {
        var identity = new byte[24]; var attributes = new byte[8]; var standard = new byte[24];
        BinaryPrimitives.WriteUInt64LittleEndian(identity, 11); BinaryPrimitives.WriteUInt64LittleEndian(identity.AsSpan(8), 22); BinaryPrimitives.WriteUInt64LittleEndian(identity.AsSpan(16), 33);
        BinaryPrimitives.WriteInt64LittleEndian(standard, 4096); BinaryPrimitives.WriteInt64LittleEndian(standard.AsSpan(8), 123);
        BinaryPrimitives.WriteUInt32LittleEndian(standard.AsSpan(16), 1);
        var facts = WindowsRecordingFileApi.DecodeMetadata(identity, attributes, standard);
        Assert.AreEqual(new RecordingFileIdentity(11, 22, 33), facts.Identity); Assert.AreEqual(123L, facts.Length); Assert.AreEqual(1u, facts.Links);
        standard[20] = 2;
        Assert.ThrowsExactly<RecordingBoundaryException>(() => WindowsRecordingFileApi.DecodeMetadata(identity, attributes, standard));
    }

    private static byte[] Security(string? extraSid = null, int access = 0, AceFlags flags = AceFlags.None, string? owner = null, bool nullDacl = false, bool callback = false)
    {
        var acl = nullDacl ? null : new RawAcl(2, extraSid is null ? 1 : 2);
        acl?.InsertAce(0, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, 0x1F01FF, User, false, null));
        if (extraSid is not null) { acl?.InsertAce(1, new CommonAce(flags, AceQualifier.AccessAllowed, access, new(extraSid), callback, null)); }
        var descriptor = new RawSecurityDescriptor(ControlFlags.DiscretionaryAclPresent | ControlFlags.SelfRelative, owner is null ? User : new(owner), User, null, acl);
        var bytes = new byte[descriptor.BinaryLength]; descriptor.GetBinaryForm(bytes, 0); return bytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeRenameHeader(uint Flags, nint RootDirectory, uint FileNameLength, ushort FirstCharacter);

    internal sealed class FakeApi : IRecordingFileApi
    {
        internal sealed class Node(string name, RecordingFileFacts facts) { internal string Name = name; internal RecordingFileFacts Facts = facts; internal int Queries; }
        internal readonly List<(SafeFileHandle Handle, Node Node)> Handles = [];
        internal readonly List<(string Name, RecordingOpenPurpose Purpose)> Opens = [];
        internal readonly List<Node> CreatedObjects = [];
        private readonly Dictionary<string, Node> _names = new(StringComparer.Ordinal);
        internal Action<SafeFileHandle, string, RecordingOpenPurpose>? BeforeOpen;
        internal Action<Node>? OnQuery;
        internal Func<Node, byte[]?>? OnSecurity;
        internal Action? OnRename;
        internal int RenameCalls, MaximumOpenHandles, DeleteCalls;
        internal bool CacheDirectories;
        internal readonly Dictionary<(RecordingFileIdentity, string), Node> Directories = [];
        internal Action? OnDelete;
        internal RecordingOpenPurpose LastPurpose;
        public SecurityIdentifier ExpectedUser => User;
        internal int OpenHandleCount => Handles.Count(item => !item.Handle.IsClosed);
        internal Node SeedFinal(Guid recording) => Seed(recording, partial: false);
        internal Node SeedPartial(Guid recording) => Seed(recording, partial: true);
        private Node Seed(Guid recording, bool partial)
        {
            var name = RecordingFileBoundary.Leaf(recording, partial);
            var node = new Node(name, new(new(1, 99999, 0), false, 0, 0, 1, 1234, false));
            _names.Add(name, node); return node;
        }
        internal Node FindFinal(Guid recording) => _names[RecordingFileBoundary.Leaf(recording, false)];
        public SafeFileHandle OpenVolume(char drive) => New(new(drive + ":", new(new(1, 1, 0), true, 0x10, 0, 1, 0, false)));
        public SafeFileHandle OpenRelative(SafeFileHandle directory, string child, RecordingOpenPurpose purpose)
        {
            BeforeOpen?.Invoke(directory, child, purpose); LastPurpose = purpose; Opens.Add((child, purpose));
            Node node;
            if (purpose is RecordingOpenPurpose.PublicationInspect or RecordingOpenPurpose.RecoveryRead or RecordingOpenPurpose.SelectedDelete)
            { if (!_names.TryGetValue(child, out node!)) { throw new RecordingBoundaryException(RecordingBoundaryCode.OpenFailed, RecordingBoundaryStage.RecoveryOpen, 0xC0000034); } }
            else
            {
                var folder = purpose == RecordingOpenPurpose.Directory;
                var parent = Handles.Single(h => ReferenceEquals(h.Handle, directory)).Node.Facts.Identity;
                if (folder && CacheDirectories && Directories.TryGetValue((parent, child), out node!)) { return New(node); }
                node = new(child, new(new(1, (ulong)Handles.Count + 1, 0), folder, folder ? 0x10u : 0, 0, 1, 0, false));
                if (folder && CacheDirectories) { Directories.Add((parent, child), node); }
                if (purpose == RecordingOpenPurpose.CreatePartial)
                {
                    if (!_names.TryAdd(child, node)) { throw new IOException("CollisionFixture"); }
                    CreatedObjects.Add(node);
                }
            }
            return New(node);
        }
        private SafeFileHandle New(Node node)
        {
            //Synthetic integers with ownsHandle=false. Dispose does NOT call Windows CloseHandle.
            var handle = new SafeFileHandle((nint)(1000 + Handles.Count), ownsHandle: false);
            Handles.Add((handle, node)); MaximumOpenHandles = Math.Max(MaximumOpenHandles, OpenHandleCount); return handle;
        }
        public RecordingFileFacts Query(SafeFileHandle handle)
        { var node = Handles.Single(item => ReferenceEquals(item.Handle, handle)).Node; node.Queries++; OnQuery?.Invoke(node); return node.Facts; }
        public byte[] ReadSecurity(SafeFileHandle handle)
        { var node = Handles.Single(item => ReferenceEquals(item.Handle, handle)).Node; return OnSecurity?.Invoke(node) ?? Security(); }
        public void MarkSelectedDelete(SafeFileHandle file)
        {
            DeleteCalls++; OnDelete?.Invoke();
            var node = Handles.Single(h => ReferenceEquals(h.Handle, file)).Node;
            _names.Remove(node.Name); CreatedObjects.Remove(node);
        }
        public void Rename(SafeFileHandle file, SafeFileHandle directory, string finalChild)
        {
            RenameCalls++; OnRename?.Invoke(); var node = Handles.Single(item => ReferenceEquals(item.Handle, file)).Node;
            if (_names.ContainsKey(finalChild)) { throw new IOException("CollisionFixture"); }
            _names.Add(finalChild, node); _names.Remove(node.Name); node.Name = finalChild;
        }
    }
}

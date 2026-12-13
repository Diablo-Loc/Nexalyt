using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Nexalyt.Desktop;

// Fixed-source maintenance only. No pathname Delete/recursive deletion or control-register access.
internal sealed class CleanerFileAccess : IDisposable
{
    internal const int MaximumManualComponents = 65;
    internal enum SecurityPurpose { CleanupTarget, PrivateData }
    private const uint PrivateAccessMask = 0xF00D011F;
    // Generic write/all, DELETE, WRITE_DAC/OWNER, file data/append/EA/attributes,
    // and conservative DELETE_CHILD. A reader cannot mutate a cleanup target.
    private const uint CleanupMutationMask = 0x500D0156;
    internal sealed record Facts(ulong Volume, ulong Low, ulong High, long Length, long Allocation,
        long Written, long Changed, uint Attributes, uint Links, bool Directory, bool Pending);
    private readonly List<SafeFileHandle> _parents = [];
    private readonly SecurityIdentifier _user;
    private readonly bool _journalOnly;
    private readonly bool _administrative;
    internal string Path { get; }
    internal string Identity { get; }
    internal SafeFileHandle Root => _parents[^1];
    internal CleanerFileAccess(string path, bool journalOnly = false, bool administrative = false)
    {
        _journalOnly = journalOnly;
        _administrative = administrative;
        using var identity = WindowsIdentity.GetCurrent();
        _user = identity.User ?? throw new IOException("AccountUnavailable");
        var elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        if (identity.IsSystem || identity.IsAnonymous || identity.ImpersonationLevel != TokenImpersonationLevel.None || elevated != administrative) { throw new IOException(administrative ? "AdministrativeFileRoleRequired" : "NormalAccountRequired"); }
        Path = System.IO.Path.GetFullPath(path);
        if (Path.Length > 2048 || Path.Length < 3 || !char.IsAsciiLetter(Path[0]) || Path[1..3] != ":\\") { throw new IOException("LocalPathRequired"); }
        var drive = new DriveInfo(Path[..3]);
        if (!drive.IsReady || drive.DriveType != DriveType.Fixed || drive.DriveFormat != "NTFS") { throw new IOException("LocalNtfsRequired"); }
        try
        {
            var volume = CreateFileW(Path[..3], 0x1200A0, 3, 0, 3, 0x02200000, 0);
            if (volume.IsInvalid) { volume.Dispose(); throw new IOException("VolumeOpenFailed"); }
            _parents.Add(volume); ValidateDirectory(volume);
            foreach (var part in Path[3..].TrimEnd('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries))
            { var child = Open(Root, part, 0x1200A0, 3, 1, true, _journalOnly ? 0x40u : 0x1040u); _parents.Add(child); ValidateDirectory(child); }
            Identity = string.Join("/", _parents.Select(h => { var f = Query(h); return $"{f.Volume:X16}:{f.Low:X16}:{f.High:X16}"; }));
        }
        catch { Dispose(); throw; }
    }
    internal SafeFileHandle File(string name, bool create = false)
    {
        if (!_journalOnly || name.Length != 40 || !name.EndsWith(".nxmaint", StringComparison.Ordinal) || !Guid.TryParseExact(name[..32], "N", out _)) { throw new IOException("JournalLeafRequired"); }
        // Owner-approved journal-only compatibility: no DELETE access, CreateNew only,
        // FILE_OPEN_REPARSE_POINT and mandatory tag/identity/ACL checks on the held handle.
        var file = Open(Root, name, create ? 0x120196u : 0x120081u, create ? 0u : 7u, create ? 2u : 1u, false, 0x40);
        try
        {
            Validate(file, SecurityPurpose.PrivateData); var facts = Query(file);
            if (facts.Directory || facts.Links != 1 || facts.Pending || (facts.Attributes & ~0x21A0u) != 0 || create && facts.Length != 0) { throw new IOException("JournalFileRejected"); }
            return file;
        }
        catch { file.Dispose(); throw; }
    }
    internal LeafLease Leaf(string relative, bool delete, bool readData = false, bool manualCleanup = false, bool accountTemp = false)
    {
        if (_journalOnly) { throw new IOException("JournalCannotOpenCleanupTarget"); }
        var parts = relative.Split('\\');
        if (parts.Length < 1 || parts.Length > (manualCleanup ? MaximumManualComponents : 5) || relative.Length > 1500 || parts.Any(p => !Component(p))) { throw new IOException("InvalidRelativeTarget"); }
        var held = new List<SafeFileHandle>(); var parent = Root;
        try
        {
            foreach (var part in parts[..^1]) { var dir = Open(parent, part, 0x1200A0, 3, 1, true); held.Add(dir); ValidateDirectory(dir); parent = dir; }
            var file = Open(parent, parts[^1], (delete ? 0x130080u : 0x120080u) | (readData ? 1u : 0u), delete ? 0u : 7u, 1, false);
            held.Add(file); ValidateTarget(file, accountTemp && manualCleanup && !readData); return new(file, parent, parts[^1], held);
        }
        catch { foreach (var h in held.AsEnumerable().Reverse()) { h.Dispose(); } throw; }
    }
    // Explicit disk-manager target. Ancestors remain held without SHARE_DELETE;
    // this exact leaf permits Shell rename/recycle and never follows a reparse point.
    internal LeafLease StorageNode(string name, bool directory, bool delete = false)
    {
        if (_journalOnly || !Component(name)) { throw new IOException("InvalidRelativeTarget"); }
        var access = directory ? 0x1200A1u : 0x120080u;
        if (delete) { access |= 0x10000; }
        var file = Open(Root, name, access, 7, 1, directory);
        try
        {
            Validate(file, SecurityPurpose.CleanupTarget);
            var facts = Query(file);
            if (facts.Directory != directory || facts.Pending || (facts.Attributes & 0x401404) != 0) { throw new IOException("StorageTargetRejected"); }
            return new(file, Root, name, [file]);
        }
        catch { file.Dispose(); throw; }
    }
    // Recovery uses held-relative CreateNew only; no overwrite/pathname fallback or directory creation.
    internal SafeFileHandle RecoveryFile(string name, bool create)
    {
        if (!Component(name) || _journalOnly && (name.Length != 40 || !name.EndsWith(".nxmaint", StringComparison.Ordinal) || !Guid.TryParseExact(name[..32], "N", out _))) { throw new IOException("RecoveryLeafRejected"); }
        var file = Open(Root, name, create ? 0x12019Fu : 0x120081u, 0, create ? 2u : 1u, false, _journalOnly ? 0x40u : 0x1040u);
        try
        {
            Validate(file, create && !_journalOnly ? SecurityPurpose.CleanupTarget : SecurityPurpose.PrivateData); var facts = Query(file);
            if (!SafeCleaner.Regular(facts) || create && facts.Length != 0) { throw new IOException("RecoveryFileRejected"); }
            return file;
        }
        catch { file.Dispose(); throw; }
    }
    // Empty-folder recovery: held-relative FILE_CREATE, never adopt/overwrite an
    // existing directory. The original owner/DACL is supplied only at creation.
    internal SafeFileHandle RecoveryDirectory(string name, string security)
    {
        if (_journalOnly || !Component(name) || security.Length is 0 or > 1200) { throw new IOException("DirectoryRecoveryRejected"); }
        var descriptor = new RawSecurityDescriptor(security);
        ValidateSecurityDescriptor(descriptor, _user, SecurityPurpose.CleanupTarget);
        var bytes = new byte[descriptor.BinaryLength]; descriptor.GetBinaryForm(bytes, 0);
        var file = Open(Root, name, 0x160183, 0, 2, true, security: bytes);
        try
        {
            Validate(file, SecurityPurpose.CleanupTarget);
            // Owner-approved 10Dec: this handle exists only after FILE_CREATE
            // succeeded and remains exclusive. Never accept an existing object.
            if (Security(file) != security)
            {
                var dacl = descriptor.DiscretionaryAcl ?? throw new IOException("DirectoryRecoveryDaclRequired");
                var acl = new byte[dacl.BinaryLength]; dacl.GetBinaryForm(acl, 0);
                var protection = (descriptor.ControlFlags & ControlFlags.DiscretionaryAclProtected) != 0 ? 0x80000000u : 0x20000000u;
                if (SetSecurityInfo(file, 1, 4 | protection, 0, 0, acl, 0) != 0) { throw new IOException("DirectoryRecoverySecurityRejected"); }
            }
            Validate(file, SecurityPurpose.CleanupTarget);
            if (Security(file) != security) { throw new IOException("DirectoryRecoverySecurityChanged"); }
            return file;
        }
        catch { file.Dispose(); throw; }
    }
    internal static string Security(SafeFileHandle handle)
    {
        _ = GetKernelObjectSecurity(handle, 5, null, 0, out var needed);
        if (Marshal.GetLastPInvokeError() != 122 || needed is < 20 or > 16384) { throw new IOException("SecurityUnavailable"); }
        var bytes = new byte[needed];
        if (GetKernelObjectSecurity(handle, 5, bytes, needed, out var actual) == 0 || actual != needed) { throw new IOException("SecurityUnavailable"); }
        return new RawSecurityDescriptor(bytes, 0).GetSddlForm(AccessControlSections.Owner | AccessControlSections.Access);
    }
    internal LeafLease EmptyDirectory(string name, bool delete, bool accountTemp = false, bool systemTemp = false)
    {
        if (_journalOnly || !Component(name)) { throw new IOException("DirectoryTargetRejected"); }
        var file = Open(Root, name, delete ? 0x130081u : 0x120081u, delete ? 0u : 7u, 1, true);
        try
        {
            if (systemTemp)
            {
                // Only the Windows Temp directory branch of the installed helper.
                // Never inherit this rule for files, journals or uninstall recovery.
                var root = SafeCleaner.Root(SafeCleaner.WindowsTempGroup);
                var index = root.Count(c => c == '\\');
                if (!_administrative || accountTemp || index >= _parents.Count ||
                    !(Path.Equals(root, StringComparison.OrdinalIgnoreCase) || Path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)))
                { throw new IOException("SystemTempScopeRequired"); }
                ValidateSecurityDescriptor(Descriptor(file), _user, SecurityPurpose.CleanupTarget, systemTempDirectory: Descriptor(_parents[index]));
            }
            else { ValidateTarget(file, accountTemp); }
            var facts = Query(file);
            if (!facts.Directory || facts.Pending || (facts.Attributes & ~(accountTemp ? 0x2832u : 0x2030u)) != 0) { throw new IOException("DirectoryTargetRejected"); }
            var streams = new byte[65536];
            if (GetFileInformationByHandleEx(file, 7, streams, (uint)streams.Length) == 0)
            { if (Marshal.GetLastPInvokeError() != 38) { throw new IOException("DirectoryStreamsUnverified"); } }
            else if (BinaryPrimitives.ReadUInt32LittleEndian(streams) != 0 || BinaryPrimitives.ReadUInt32LittleEndian(streams.AsSpan(4)) != 0)
            { throw new IOException("DirectoryStreamsPreserved"); }
            return new(file, Root, name, [file], true);
        }
        catch { file.Dispose(); throw; }
    }
    internal static void RequireDefaultStream(SafeFileHandle file)
    {
        var data = new byte[65536];
        if (GetFileInformationByHandleEx(file, 7, data, (uint)data.Length) == 0 || BinaryPrimitives.ReadUInt32LittleEndian(data) != 0 || BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)) != 14 || System.Text.Encoding.Unicode.GetString(data, 24, 14) != "::$DATA")
        { throw new IOException("NamedOrUnknownStreamsPreserved"); }
    }
    internal sealed class LeafLease(SafeFileHandle file, SafeFileHandle parent, string name, List<SafeFileHandle> held, bool directory = false) : IDisposable
    {
        internal SafeFileHandle Handle => file;
        internal bool Absent()
        {
            try { using var probe = Open(parent, name, 0x120080, 7, 1, directory); return false; }
            catch (CleanerOpenException error) when (error.Status is 0xC0000034 or 0xC000003A) { return true; }
        }
        internal void CloseFile() => file.Dispose();
        public void Dispose() { foreach (var h in held.AsEnumerable().Reverse()) { h.Dispose(); } }
    }
    internal void ValidatePrivateRoot() => Validate(Root, SecurityPurpose.PrivateData);
    internal SafeFileHandle Lock()
    {
        if (!_journalOnly) { throw new IOException("JournalOnlyLock"); }
        var file = Open(Root, ".lock", 0x120080, 0, 3, false, 0x40);
        try { Validate(file, SecurityPurpose.PrivateData); var facts = Query(file); if (facts.Directory || facts.Links != 1 || facts.Length != 0 || facts.Pending || (facts.Attributes & 0x401604) != 0) { throw new IOException("JournalLockRejected"); } return file; }
        catch { file.Dispose(); throw; }
    }
    private static void ValidateDirectory(SafeFileHandle handle)
    {
        var facts = Query(handle);
        if (!facts.Directory || facts.Pending || (facts.Attributes & 0x401400) != 0) { throw new IOException("DirectoryRejected"); }
        // Every ancestor is held without FILE_SHARE_DELETE. A broader ancestor ACL is not
        // inherited trust: the leaf (and journal root) must pass its own restrictive ACL check.
    }
    private void Validate(SafeFileHandle handle, SecurityPurpose purpose) =>
        ValidateSecurityDescriptor(Descriptor(handle), _user, purpose);

    private void ValidateTarget(SafeFileHandle handle, bool accountTemp)
    {
        var target = Descriptor(handle);
        RawSecurityDescriptor? source = null;
        if (accountTemp && target.Owner == _user)
        {
            // Resolve only the fixed account Temp ancestor from the already held handle chain.
            // Never use a child-selected ACL or a configured, shared or elevated source as authority.
            var root = SafeCleaner.Root(SafeCleaner.ManualTempGroup);
            if (Path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                Path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
            {
                var index = root.Count(c => c == '\\');
                if (index < _parents.Count) { source = Descriptor(_parents[index]); }
            }
        }
        ValidateSecurityDescriptor(target, _user, SecurityPurpose.CleanupTarget, source);
    }

    private static RawSecurityDescriptor Descriptor(SafeFileHandle handle)
    {
        _ = GetKernelObjectSecurity(handle, 5, null, 0, out var needed);
        if (Marshal.GetLastPInvokeError() != 122 || needed is < 20 or > 16384) { throw new IOException("SecurityUnavailable"); }
        var bytes = new byte[needed];
        if (GetKernelObjectSecurity(handle, 5, bytes, needed, out var actual) == 0 || actual != needed) { throw new IOException("SecurityUnavailable"); }
        return new RawSecurityDescriptor(bytes, 0);
    }
    // Pure fixture seam; production always supplies the descriptor of the held
    // handle and the SID from its verified normal account token.
    internal static void ValidateSecurityDescriptor(RawSecurityDescriptor sd, SecurityIdentifier user, SecurityPurpose purpose, RawSecurityDescriptor? accountTemp = null, RawSecurityDescriptor? systemTempDirectory = null)
    {
        if (purpose is not (SecurityPurpose.CleanupTarget or SecurityPurpose.PrivateData)) { throw new IOException("UntrustedSecurity"); }
        bool Trusted(SecurityIdentifier sid) => sid.Equals(user) || sid.Value is "S-1-5-18" or "S-1-5-32-544";
        if (sd.Owner is null || !Trusted(sd.Owner) || sd.DiscretionaryAcl is null || (sd.ControlFlags & ControlFlags.DiscretionaryAclPresent) == 0) { throw new IOException("UntrustedSecurity"); }
        var disallowedAccess = purpose == SecurityPurpose.PrivateData ? PrivateAccessMask : CleanupMutationMask;
        foreach (var entry in sd.DiscretionaryAcl)
        {
            if (entry is not CommonAce ace || ace.IsCallback) { throw new IOException("UntrustedSecurity"); }
            if ((ace.AceFlags & AceFlags.InheritOnly) != 0) { continue; }
            if (ace.AceQualifier == AceQualifier.AccessAllowed && (unchecked((uint)ace.AccessMask) & disallowedAccess) != 0 && !Trusted(ace.SecurityIdentifier))
            {
                if (purpose == SecurityPurpose.CleanupTarget && sd.Owner.Equals(user) &&
                    accountTemp?.Owner is { } owner && Trusted(owner) && InheritedTempModify(ace, accountTemp)) { continue; }
                if (purpose == SecurityPurpose.CleanupTarget && sd.Owner.Equals(user) && accountTemp is null &&
                    systemTempDirectory is not null && InheritedTempCreate(ace, systemTempDirectory)) { continue; }
                throw new IOException("UntrustedWriter");
            }
        }
    }
    // On a directory these two bits grant creation of children. They grant
    // neither DELETE_CHILD nor writes to existing contents. The kernel still
    // rejects nonempty directories at disposition, including racing creators.
    private static bool InheritedTempCreate(CommonAce ace, RawSecurityDescriptor root)
    {
        const int create = (int)(FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories |
            FileSystemRights.Traverse | FileSystemRights.Synchronize);
        if (root.Owner?.Value is not ("S-1-5-18" or "S-1-5-32-544") ||
            root.DiscretionaryAcl is not { } acl || ace.SecurityIdentifier.Value != "S-1-5-32-545" ||
            ace.AceFlags != (AceFlags.ContainerInherit | AceFlags.Inherited) || ace.AccessMask != create)
        { return false; }
        foreach (var entry in acl)
        {
            if (entry is CommonAce { IsCallback: false, AceQualifier: AceQualifier.AccessAllowed,
                AceFlags: AceFlags.ContainerInherit, AccessMask: create } grant &&
                grant.SecurityIdentifier.Equals(ace.SecurityIdentifier)) { return true; }
        }
        return false;
    }

    // Some desktop tools grant a specific local account Modify on Temp. Accept only
    // that inherited grant on the caller's own reviewed entry. Explicit grants,
    // broad groups, ownership/ACL rights and all private stores remain blocked.
    private static bool InheritedTempModify(CommonAce ace, RawSecurityDescriptor source)
    {
        const int modify = (int)(FileSystemRights.Modify | FileSystemRights.Synchronize);
        const AceFlags both = AceFlags.ContainerInherit | AceFlags.ObjectInherit;
        if (!ace.IsInherited || !ace.SecurityIdentifier.IsAccountSid() || ace.AccessMask != modify ||
            source.DiscretionaryAcl is not { } acl) { return false; }
        foreach (var rule in acl)
        {
            if (rule is CommonAce { IsCallback: false, AceQualifier: AceQualifier.AccessAllowed } grant &&
                grant.SecurityIdentifier.Equals(ace.SecurityIdentifier) && grant.AccessMask == modify &&
                (grant.AceFlags & (both | AceFlags.NoPropagateInherit)) == both) { return true; }
        }
        return false;
    }

    internal static bool Component(string part) => part.Length is > 0 and <= 255 && part is not "." and not ".." &&
        part[^1] is not '.' and not ' ' && !part.Any(c => char.IsControl(c) || "<>:\"/\\|?*".Contains(c));
    internal static Facts Query(SafeFileHandle file)
    {
        static byte[] Read(SafeFileHandle h, int kind, int length)
        { var bytes = new byte[length]; if (GetFileInformationByHandleEx(h, kind, bytes, (uint)length) == 0) { throw new IOException("MetadataUnavailable"); } return bytes; }
        var id = Read(file, 18, 24); var standard = Read(file, 1, 24); var basic = Read(file, 0, 40); var tag = Read(file, 9, 8);
        if (BinaryPrimitives.ReadUInt32LittleEndian(tag.AsSpan(4)) != 0) { throw new IOException("ReparseRejected"); }
        return new(BinaryPrimitives.ReadUInt64LittleEndian(id), BinaryPrimitives.ReadUInt64LittleEndian(id.AsSpan(8)), BinaryPrimitives.ReadUInt64LittleEndian(id.AsSpan(16)),
            BinaryPrimitives.ReadInt64LittleEndian(standard.AsSpan(8)), BinaryPrimitives.ReadInt64LittleEndian(standard),
            BinaryPrimitives.ReadInt64LittleEndian(basic.AsSpan(16)), BinaryPrimitives.ReadInt64LittleEndian(basic.AsSpan(24)),
            BinaryPrimitives.ReadUInt32LittleEndian(tag), BinaryPrimitives.ReadUInt32LittleEndian(standard.AsSpan(16)), standard[21] != 0, standard[20] != 0);
    }
    internal static void DeleteHeld(SafeFileHandle file)
    {
        var status = NtSetInformationFile(file, out var io, [1], 1, 13);
        if (status != 0 || io.Status != 0) { throw new IOException("DeleteRejected"); }
    }
    internal static bool DeleteEmptyHeldDirectory(SafeFileHandle directory)
    {
        if (!Query(directory).Directory) { throw new IOException("DirectoryTargetRequired"); }
        var status = NtSetInformationFile(directory, out var io, [1], 1, 13);
        var result = unchecked((uint)(status != 0 ? status : io.Status));
        if (result == 0xC0000101) { return false; } // STATUS_DIRECTORY_NOT_EMPTY
        if (result != 0) { throw new IOException("DirectoryDeleteRejected"); }
        return true;
    }
    private sealed class CleanerOpenException(uint status) : IOException("TargetUnavailable") { internal uint Status => status; }
    internal static bool IsSharingConflict(Exception error) => error is CleanerOpenException { Status: 0xC0000043 or 0xC0000054 or 0xC0000055 };
    internal static bool IsAccessDenied(Exception error) => error is UnauthorizedAccessException or CleanerOpenException { Status: 0xC0000022 };
    internal static bool IsMissing(Exception error) => error is CleanerOpenException { Status: 0xC0000034 or 0xC000003A };
    private static SafeFileHandle Open(SafeFileHandle root, string name, uint access, uint share, uint disposition, bool directory, uint objectFlags = 0x1040, byte[]? security = null)
    {
        if (!Component(name)) { throw new IOException("InvalidComponent"); }
        var buffer = Marshal.StringToHGlobalUni(name); var unicodePointer = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>()); var pinned = false; var descriptor = nint.Zero;
        try
        {
            root.DangerousAddRef(ref pinned);
            var unicode = new UnicodeString { Length = checked((ushort)(name.Length * 2)), MaximumLength = checked((ushort)((name.Length + 1) * 2)), Buffer = buffer };
            Marshal.StructureToPtr(unicode, unicodePointer, false);
            if (security is not null) { descriptor = Marshal.AllocHGlobal(security.Length); Marshal.Copy(security, 0, descriptor, security.Length); }
            var attributes = new ObjectAttributes { Length = (uint)Marshal.SizeOf<ObjectAttributes>(), RootDirectory = root.DangerousGetHandle(), ObjectName = unicodePointer, Attributes = objectFlags, SecurityDescriptor = descriptor };
            var status = NtCreateFile(out var file, access, ref attributes, out var io, 0, 0x80, share, disposition, directory ? 0x200021u : 0x200060u, 0, 0);
            if (status != 0 || io.Status != 0 || file.IsInvalid) { file.Dispose(); throw new CleanerOpenException(unchecked((uint)(status != 0 ? status : io.Status))); }
            return file;
        }
        finally { if (pinned) { root.DangerousRelease(); } Marshal.FreeHGlobal(descriptor); Marshal.FreeHGlobal(unicodePointer); Marshal.FreeHGlobal(buffer); }
    }
    public void Dispose() { foreach (var parent in _parents.AsEnumerable().Reverse()) { parent.Dispose(); } _parents.Clear(); }
    [StructLayout(LayoutKind.Sequential)] private struct UnicodeString { internal ushort Length; internal ushort MaximumLength; internal nint Buffer; }
    [StructLayout(LayoutKind.Sequential)] private struct ObjectAttributes { internal uint Length; internal nint RootDirectory; internal nint ObjectName; internal uint Attributes; internal nint SecurityDescriptor; internal nint SecurityQualityOfService; }
    [StructLayout(LayoutKind.Sequential)] private struct IoStatusBlock { internal int Status; internal nuint Information; }
    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint securityAttributes, uint creation, uint flags, nint template);
    [DllImport("ntdll.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int NtCreateFile(out SafeFileHandle handle, uint access, ref ObjectAttributes attributes, out IoStatusBlock status, nint allocationSize, uint fileAttributes, uint share, uint disposition, uint options, nint extendedAttributes, uint extendedAttributesLength);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetFileInformationByHandleEx(SafeFileHandle file, int informationClass, [Out] byte[] information, uint bytes);
    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetKernelObjectSecurity(SafeFileHandle handle, uint information, [Out] byte[]? securityDescriptor, uint bytes, out uint needed);
    [DllImport("advapi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint SetSecurityInfo(SafeFileHandle handle, int objectType, uint information, nint owner, nint group, [In] byte[] dacl, nint sacl);
    [DllImport("ntdll.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int NtSetInformationFile(SafeFileHandle file, out IoStatusBlock status, [In] byte[] information, uint bytes, int informationClass);
}

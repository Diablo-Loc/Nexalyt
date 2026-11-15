using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Nexalyt.Modules.Telemetry;

// Owner15Nov CODE/FIXTURE:fixed namespace/read and explicit selected-delete operations only. Host storage role is opt-in,not runtime approval.
[SupportedOSPlatform("windows")]
internal sealed class WindowsRecordingFileApi(SecurityIdentifier expectedUser) : IRecordingFileApi
{
    internal const uint DirectoryAccess = 0x001200A0; // READ_CONTROL, SYNCHRONIZE, READ_ATTRIBUTES, TRAVERSE.
    internal const uint CreateAccess = 0x00130083; // Additionally READ_DATA, WRITE_DATA and DELETE for nonreplacing rename.
    internal const uint RecoveryAccess = 0x00120081;
    internal const uint DeleteAccess = 0x00130081; // READ_DATA/READ_ATTRIBUTES/READ_CONTROL/SYNCHRONIZE/DELETE;no WRITE_DATA.
    internal const uint InspectAccess = 0x00120080; // Metadata only; NOT READ_DATA or EXECUTE.
    internal const uint ObjectFlags = 0x1040; // CASE_INSENSITIVE | DONT_REPARSE; never INHERIT/OPENIF.
    internal const uint DirectoryOptions = 0x00200021;
    internal const uint FileOptions = 0x00200060; // OPEN_REPARSE_POINT | SYNCHRONOUS_IO_NONALERT | NON_DIRECTORY_FILE.
    internal const uint RootWin32Flags = 0x02200000; // BACKUP_SEMANTICS | OPEN_REPARSE_POINT, no delete/preallocation.
    public SecurityIdentifier ExpectedUser { get; } = expectedUser ?? throw new ArgumentNullException(nameof(expectedUser));

    public SafeFileHandle OpenVolume(char drive)
    {
        if (drive is < 'A' or > 'Z') { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidPath); }
        EnsureContext();
        var root = drive + ":\\";
        var volume = new DriveInfo(root);
        if (volume.DriveType != DriveType.Fixed || volume.DriveFormat != "NTFS")
        { throw new RecordingBoundaryException(RecordingBoundaryCode.Unsupported); }
        var handle = CreateFileW(root, DirectoryAccess, 3, 0, 3, RootWin32Flags, 0);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError(); handle.Dispose();
            throw new RecordingBoundaryException(RecordingBoundaryCode.OpenFailed, RecordingBoundaryStage.VolumeOpen, unchecked((uint)error));
        }
        return handle;
    }

    internal static (uint Access, uint Share, uint Disposition, uint Options) Parameters(string child, RecordingOpenPurpose purpose)
    {
        if (purpose == RecordingOpenPurpose.Directory ? !RecordingFileBoundary.DirectoryComponent(child) : !RecordingFileBoundary.ValidLeaf(child))
        { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidPath); }
        if (purpose == RecordingOpenPurpose.CreatePartial && !child.EndsWith(".partial", StringComparison.Ordinal))
        { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidPath); }
        if (purpose == RecordingOpenPurpose.PublicationInspect && !child.EndsWith(".nxlrec", StringComparison.Ordinal))
        { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidPath); }
        return purpose switch
        {
            RecordingOpenPurpose.Directory => (DirectoryAccess, 3, 1, DirectoryOptions),
            RecordingOpenPurpose.CreatePartial => (CreateAccess, 0, 2, FileOptions),
            RecordingOpenPurpose.RecoveryRead => (RecoveryAccess, 0, 1, FileOptions),
            RecordingOpenPurpose.SelectedDelete => (DeleteAccess, 0, 1, FileOptions),
            RecordingOpenPurpose.PublicationInspect => (InspectAccess, 7, 1, FileOptions),
            _ => throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidPath),
        };
    }

    public SafeFileHandle OpenRelative(SafeFileHandle directory, string child, RecordingOpenPurpose purpose)
    {
        var parameters = Parameters(child, purpose);
        EnsureContext();
        nint nameBuffer = 0, unicodeBuffer = 0;
        var pinned = false;
        SafeFileHandle? opened = null;
        try
        {
            directory.DangerousAddRef(ref pinned);
            nameBuffer = Marshal.StringToHGlobalUni(child);
            var name = new UnicodeString { Length = checked((ushort)(child.Length * 2)), MaximumLength = checked((ushort)((child.Length + 1) * 2)), Buffer = nameBuffer };
            unicodeBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
            Marshal.StructureToPtr(name, unicodeBuffer, false);
            var attributes = new ObjectAttributes { Length = (uint)Marshal.SizeOf<ObjectAttributes>(), RootDirectory = directory.DangerousGetHandle(), ObjectName = unicodeBuffer, Attributes = ObjectFlags };
            var status = NtCreateFile(out opened, parameters.Access, ref attributes, out var io, 0,
                purpose == RecordingOpenPurpose.CreatePartial ? 0x80u : 0, parameters.Share, parameters.Disposition, parameters.Options, 0, 0);
            if (status != 0 || io.Status != 0 || io.Information != (purpose == RecordingOpenPurpose.CreatePartial ? 2u : 1u) || opened.IsInvalid)
            {
                var stage = purpose switch
                {
                    RecordingOpenPurpose.Directory => RecordingBoundaryStage.DirectoryOpen,
                    RecordingOpenPurpose.CreatePartial => RecordingBoundaryStage.PartialCreate,
                    RecordingOpenPurpose.RecoveryRead => RecordingBoundaryStage.RecoveryOpen,
                    _ => RecordingBoundaryStage.PublicationOpen,
                };
                throw new RecordingBoundaryException(RecordingBoundaryCode.OpenFailed, stage,
                    unchecked((uint)(status != 0 ? status : io.Status)), (ulong)io.Information);
            }
            var result = opened; opened = null; return result;
        }
        finally
        {
            opened?.Dispose(); // No DeleteOnClose; an uncertain created object is preserved, not repaired.
            if (unicodeBuffer != 0) { Marshal.FreeHGlobal(unicodeBuffer); }
            if (nameBuffer != 0) { Marshal.FreeHGlobal(nameBuffer); }
            if (pinned) { directory.DangerousRelease(); }
        }
    }

    public RecordingFileFacts Query(SafeFileHandle handle)
    {
        EnsureContext();
        var identity = GetInformation(handle, 18, 24); // FILE_ID_INFO.
        var attributes = GetInformation(handle, 9, 8); // FILE_ATTRIBUTE_TAG_INFO.
        var standard = GetInformation(handle, 1, 24); // FILE_STANDARD_INFO.
        return DecodeMetadata(identity, attributes, standard);
    }

    private static byte[] GetInformation(SafeFileHandle handle, int informationClass, int bytes)
    {
        var buffer = new byte[bytes];
        if (GetFileInformationByHandleEx(handle, informationClass, buffer, (uint)buffer.Length) == 0)
        {
            var error = Marshal.GetLastPInvokeError();
            var stage = informationClass == 18 ? RecordingBoundaryStage.FileIdentity : informationClass == 9 ? RecordingBoundaryStage.FileAttributes : RecordingBoundaryStage.FileStandard;
            throw new RecordingBoundaryException(RecordingBoundaryCode.MetadataRejected, stage, unchecked((uint)error));
        }
        return buffer;
    }

    internal static RecordingFileFacts DecodeMetadata(ReadOnlySpan<byte> identity, ReadOnlySpan<byte> attributes, ReadOnlySpan<byte> standard)
    {
        if (identity.Length != 24 || attributes.Length != 8 || standard.Length != 24 || standard[20] > 1 || standard[21] > 1 || BinaryPrimitives.ReadInt64LittleEndian(standard) < 0)
        { throw new RecordingBoundaryException(RecordingBoundaryCode.MetadataRejected); }
        return new(new(BinaryPrimitives.ReadUInt64LittleEndian(identity), BinaryPrimitives.ReadUInt64LittleEndian(identity[8..]), BinaryPrimitives.ReadUInt64LittleEndian(identity[16..])),
            standard[21] == 1, BinaryPrimitives.ReadUInt32LittleEndian(attributes), BinaryPrimitives.ReadUInt32LittleEndian(attributes[4..]),
            BinaryPrimitives.ReadUInt32LittleEndian(standard[16..]), BinaryPrimitives.ReadInt64LittleEndian(standard[8..]), standard[20] == 1);
    }

    public byte[] ReadSecurity(SafeFileHandle handle)
    {
        EnsureContext();
        const uint ownerAndDacl = 5; // No SACL or privilege request, and no ACL write surface.
        var probe = GetKernelObjectSecurity(handle, ownerAndDacl, null, 0, out var needed);
        var error = Marshal.GetLastPInvokeError();
        if (probe != 0 || error != 122 || needed is < 20 or > RecordingFileBoundary.MaximumSecurityBytes)
        { throw new RecordingBoundaryException(RecordingBoundaryCode.UntrustedSecurity, RecordingBoundaryStage.SecurityProbe, probe == 0 ? unchecked((uint)error) : null, needed); }
        var bytes = new byte[needed];
        var filled = GetKernelObjectSecurity(handle, ownerAndDacl, bytes, (uint)bytes.Length, out var actual);
        if (filled == 0 || actual != needed)
        { throw new RecordingBoundaryException(RecordingBoundaryCode.UntrustedSecurity, RecordingBoundaryStage.SecurityRead, filled == 0 ? unchecked((uint)Marshal.GetLastPInvokeError()) : null, actual); }
        return bytes; // One probe/fill; no size-growth retry or raw descriptor logging/retention.
    }

    public void Rename(SafeFileHandle file, SafeFileHandle directory, string finalChild)
    {
        if (!RecordingFileBoundary.ValidLeaf(finalChild) || !finalChild.EndsWith(".nxlrec", StringComparison.Ordinal))
        { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidPath); }
        EnsureContext();
        var pinned = false;
        try
        {
            directory.DangerousAddRef(ref pinned);
            var bytes = RenameBuffer(directory.DangerousGetHandle(), finalChild);
            // Native FileRenameInformation (10), not Win32 FileRenameInfo (3). Same held file/directory and no replacement.
            var status = NtSetInformationFile(file, out var io, bytes, (uint)bytes.Length, 10);
            if (status != 0 || io.Status != 0)
            { throw new RecordingBoundaryException(RecordingBoundaryCode.PublicationUncertain, RecordingBoundaryStage.Rename, unchecked((uint)(status != 0 ? status : io.Status))); }
        }
        finally { if (pinned) { directory.DangerousRelease(); } }
    }

    internal static byte[] RenameBuffer(nint directory, string child)
    {
        if (!Environment.Is64BitProcess || directory == 0 || directory == -1 || !RecordingFileBoundary.ValidLeaf(child) || !child.EndsWith(".nxlrec", StringComparison.Ordinal))
        { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidPath); }
        var name = Encoding.Unicode.GetBytes(child);
        // Reserve the aligned x64 structure size (24) plus the UTF-16 payload, not just offset20 + NUL.
        // FILE_RENAME_INFORMATION sizing: https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/ns-ntifs-_file_rename_information
        // Filename starts at20;the remaining zero padding includes its terminator. Layout alone does not qualify publication.
        var bytes = new byte[24 + name.Length];
        // bytes0..7 zero: ReplaceIfExists=false, no extended/POSIX flags.
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(8), directory);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), (uint)name.Length);
        name.CopyTo(bytes, 20); return bytes;
    }

    private void EnsureContext()
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
        { throw new RecordingBoundaryException(RecordingBoundaryCode.Unsupported); }
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User is not { } user || !ExpectedUser.Equals(user) || identity.IsSystem || identity.IsAnonymous || identity.ImpersonationLevel != TokenImpersonationLevel.None ||
            new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
        { throw new RecordingBoundaryException(RecordingBoundaryCode.UntrustedSecurity); }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct UnicodeString { internal ushort Length; internal ushort MaximumLength; internal nint Buffer; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct ObjectAttributes { internal uint Length; internal nint RootDirectory; internal nint ObjectName; internal uint Attributes; internal nint SecurityDescriptor; internal nint SecurityQualityOfService; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct IoStatusBlock { internal int Status; internal nuint Information; }

    // Explicit selected-file deletion ONLY;caller validates the same held file and consent before entry.
    // After successful FileDispositionInformation the caller only closes this handle,never queries/writes it.
    public void MarkSelectedDelete(SafeFileHandle file)
    {
        EnsureContext();
        var status = NtSetInformationFile(file, out var io, [1], 1, 13);
        if (status != 0 || io.Status != 0)
        {
            throw new RecordingBoundaryException(RecordingBoundaryCode.PublicationUncertain, RecordingBoundaryStage.SelectedDelete,
            unchecked((uint)(status != 0 ? status : io.Status)));
        }
    }

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint securityAttributes, uint creation, uint flags, nint template);
    [DllImport("ntdll.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int NtCreateFile(out SafeFileHandle handle, uint access, ref ObjectAttributes attributes, out IoStatusBlock status,
        nint allocationSize, uint fileAttributes, uint share, uint disposition, uint options, nint extendedAttributes, uint extendedAttributesLength);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetFileInformationByHandleEx(SafeFileHandle file, int informationClass, [Out] byte[] information, uint bytes);
    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetKernelObjectSecurity(SafeFileHandle handle, uint information, [Out] byte[]? securityDescriptor, uint bytes, out uint needed);
    [DllImport("ntdll.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int NtSetInformationFile(SafeFileHandle file, out IoStatusBlock status, [In] byte[] information, uint bytes, int informationClass);
}

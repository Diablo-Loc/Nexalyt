using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Nexalyt.Modules.Telemetry;

internal enum RecordingOpenPurpose { Directory, CreatePartial, RecoveryRead, PublicationInspect, SelectedDelete }
internal enum RecordingBoundaryCode { InvalidPath, InvalidRecord, Busy, Capacity, Closed, OpenFailed, MetadataRejected, IdentityMismatch, UntrustedSecurity, RootChanged, PublicationUncertain, Unsupported }
internal enum RecordingBoundaryStage { Policy, VolumeOpen, DirectoryOpen, PartialCreate, RecoveryOpen, PublicationOpen, FileIdentity, FileAttributes, FileStandard, SecurityProbe, SecurityRead, Rename, SelectedDelete }
internal sealed class RecordingBoundaryException(RecordingBoundaryCode code, RecordingBoundaryStage stage = RecordingBoundaryStage.Policy,
    uint? nativeStatus = null, ulong? nativeInformation = null) : IOException("RecordingBoundary" + code + "/" + stage)
{
    internal RecordingBoundaryCode Code { get; } = code;
    internal RecordingBoundaryStage Stage { get; } = stage;
    internal uint? NativeStatus { get; } = nativeStatus;
    internal ulong? NativeInformation { get; } = nativeInformation;
}
// Ephemeral security metadata only, never recording provenance or a persisted device fingerprint.
internal readonly record struct RecordingFileIdentity(ulong Volume, ulong Low, ulong High);
internal readonly record struct RecordingFileFacts(RecordingFileIdentity Identity, bool Directory, uint Attributes,
    uint ReparseTag, uint Links, long Length, bool DeletePending);
internal readonly record struct RecordingRenameResult(bool NamespaceIdentityVerified, bool CancellationObserved);

[SupportedOSPlatform("windows")]
internal interface IRecordingFileApi
{
    SecurityIdentifier ExpectedUser { get; }
    SafeFileHandle OpenVolume(char drive);
    SafeFileHandle OpenRelative(SafeFileHandle directory, string child, RecordingOpenPurpose purpose);
    RecordingFileFacts Query(SafeFileHandle handle);
    byte[] ReadSecurity(SafeFileHandle handle);
    void Rename(SafeFileHandle file, SafeFileHandle directory, string finalChild);
    void MarkSelectedDelete(SafeFileHandle file);
}

// Dormant namespace/security primitive, NOT a file writer or permission to run native code.
// Synchronous calls belong to the future owned non-UI worker. Native cancellation/hang containment is unproven.
[SupportedOSPlatform("windows")]
internal sealed class RecordingFileBoundary : IDisposable
{
    internal const int MaximumDirectories = 32;
    internal const int MaximumDataHandles = 2;
    internal const int MaximumSecurityBytes = 65536;
    private readonly object _gate = new();
    private readonly IRecordingFileApi _api;
    private readonly List<(SafeFileHandle Handle, RecordingFileIdentity Identity)> _directories;
    private readonly List<FileLease> _files = new(MaximumDataHandles);
    private bool _disposed;

    private RecordingFileBoundary(IRecordingFileApi api, List<(SafeFileHandle, RecordingFileIdentity)> directories)
    { _api = api; _directories = directories; }

    internal static RecordingFileBoundary Open(IRecordingFileApi api, string root, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(api);
        token.ThrowIfCancellationRequested();
        var components = ParseRoot(root); // Entire path is checked before any API call.
        var directories = new List<(SafeFileHandle Handle, RecordingFileIdentity Identity)>(components.Length + 1);
        SafeFileHandle? pending = null;
        var transferred = false;
        try
        {
            pending = api.OpenVolume(char.ToUpperInvariant(root[0]));
            AddDirectory(pending, privateRoot: false); pending = null;
            foreach (var component in components)
            {
                token.ThrowIfCancellationRequested();
                pending = api.OpenRelative(directories[^1].Handle, component, RecordingOpenPurpose.Directory);
                AddDirectory(pending, privateRoot: directories.Count == components.Length); pending = null;
            }
            token.ThrowIfCancellationRequested();
            var boundary = new RecordingFileBoundary(api, directories);
            boundary.ValidateRoots(); // Detect changes during acquisition before exposing authority.
            token.ThrowIfCancellationRequested();
            transferred = true; return boundary;
        }
        catch (OperationCanceledException) { throw; }
        catch (RecordingBoundaryException) { throw; }
        catch (Exception error) when (error is not OutOfMemoryException)
        { throw new RecordingBoundaryException(RecordingBoundaryCode.OpenFailed); }
        finally
        {
            pending?.Dispose();
            // Ownership transfers only after successful validation.
            if (!transferred)
            { foreach (var node in directories.AsEnumerable().Reverse()) { node.Handle.Dispose(); } }
        }

        void AddDirectory(SafeFileHandle handle, bool privateRoot)
        {
            RequireHandle(handle);
            var facts = api.Query(handle);
            ValidateFacts(facts, directory: true);
            if (directories.Count > 0 && facts.Identity.Volume != directories[0].Identity.Volume)
            { throw new RecordingBoundaryException(RecordingBoundaryCode.IdentityMismatch); }
            CheckSecurity(api.ReadSecurity(handle), api.ExpectedUser, privateRoot);
            token.ThrowIfCancellationRequested();
            directories.Add((handle, facts.Identity));
        }
    }

    internal FileLease CreateNew(Guid recording, CancellationToken token = default) => OpenFile(recording, partial: true, create: true, token);
    internal FileLease OpenRecovery(Guid recording, bool partial, CancellationToken token = default) => OpenFile(recording, partial, create: false, token);

    internal FileLease OpenSelectedDelete(Guid recording, bool partial, CancellationToken token = default) =>
        OpenFile(recording, partial, create: false, token, RecordingOpenPurpose.SelectedDelete);

    private FileLease OpenFile(Guid recording, bool partial, bool create, CancellationToken token, RecordingOpenPurpose? purpose = null)
    {
        token.ThrowIfCancellationRequested();
        var name = Leaf(recording, partial);
        Enter();
        SafeFileHandle? pending = null;
        try
        {
            RequireOpen();
            if (_files.Count == MaximumDataHandles) { throw new RecordingBoundaryException(RecordingBoundaryCode.Capacity); }
            ValidateRoots(); token.ThrowIfCancellationRequested();
            pending = _api.OpenRelative(_directories[^1].Handle, name, purpose ?? (create ? RecordingOpenPurpose.CreatePartial : RecordingOpenPurpose.RecoveryRead));
            RequireHandle(pending); token.ThrowIfCancellationRequested();
            var facts = InspectFile(pending);
            ValidateRoots(); token.ThrowIfCancellationRequested();
            var lease = new FileLease(this, pending, facts.Identity, recording, create) { Partial = partial, SelectedDelete = purpose == RecordingOpenPurpose.SelectedDelete };
            _files.Add(lease); pending = null;
            return lease;
        }
        catch (OperationCanceledException) { throw; }
        catch (RecordingBoundaryException) { throw; }
        catch (Exception error) when (error is not OutOfMemoryException)
        { throw new RecordingBoundaryException(RecordingBoundaryCode.OpenFailed); }
        finally { pending?.Dispose(); Monitor.Exit(_gate); } // Never delete/truncate a failed new partial.
    }

    // Account-bound checks detect observed changes; share0 does NOT prevent concurrent hardlinks.
    // Caller must keep this lease owned through all data I/O and treat uncertainty as terminal.
    internal RecordingFileFacts VerifyForContent(FileLease file, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested(); Enter();
        try
        {
            RequireOpen(); RequireLease(file); ValidateRoots();
            var facts = InspectFile(file.Handle); RequireIdentity(facts, file.Identity);
            token.ThrowIfCancellationRequested(); return facts;
        }
        finally { Monitor.Exit(_gate); }
    }

    internal RecordingFileIdentity RootIdentity
    {
        get
        {
            Enter();
            try { RequireOpen(); ValidateRoots(); return _directories[^1].Identity; }
            finally { Monitor.Exit(_gate); }
        }
    }

    // Caller must separately flush/verify content; this result is NOT Completed, saved, durable or HR12 PASS.
    internal RecordingRenameResult RenamePartial(FileLease file, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        token.ThrowIfCancellationRequested();
        Enter();
        try
        {
            RequireOpen(); RequireLease(file);
            if (!file.Created || file.RenameAttempted) { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidRecord); }
            if (_files.Count >= MaximumDataHandles) { throw new RecordingBoundaryException(RecordingBoundaryCode.Capacity); }
            ValidateRoots(); RequireIdentity(InspectFile(file.Handle), file.Identity);
            token.ThrowIfCancellationRequested();
            file.RenameAttempted = true; // Any uncertain namespace effect is terminal; no rename retry.
            try
            {
                var name = Leaf(file.Recording, partial: false);
                _api.Rename(file.Handle, _directories[^1].Handle, name);
                RequireIdentity(InspectFile(file.Handle), file.Identity);
                // Metadata-only access may coexist with the held exclusive data handle. Real Windows proof is pending.
                using var destination = _api.OpenRelative(_directories[^1].Handle, name, RecordingOpenPurpose.PublicationInspect);
                RequireHandle(destination);
                RequireIdentity(InspectFile(destination), file.Identity);
                ValidateRoots();
                return new(true, token.IsCancellationRequested); // Finish identity verification even after late cancellation.
            }
            catch (RecordingBoundaryException error)
            { throw new RecordingBoundaryException(RecordingBoundaryCode.PublicationUncertain, error.Stage, error.NativeStatus, error.NativeInformation); }
            catch (Exception error) when (error is not OutOfMemoryException)
            { throw new RecordingBoundaryException(RecordingBoundaryCode.PublicationUncertain); }
        }
        catch (OperationCanceledException) { throw; }
        catch (RecordingBoundaryException) { throw; }
        catch (Exception error) when (error is not OutOfMemoryException)
        { throw new RecordingBoundaryException(RecordingBoundaryCode.OpenFailed); }
        finally { Monitor.Exit(_gate); }
    }

    // Ephemeral selection proof only,never recording provenance or authentication of a user account.
    internal string SelectionToken(FileLease file, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested(); Enter();
        try { return SelectionTokenCore(file); }
        finally { Monitor.Exit(_gate); }
    }
    private string SelectionTokenCore(FileLease file)
    {
        RequireOpen(); RequireLease(file); ValidateRoots();
        var facts = InspectFile(file.Handle); RequireIdentity(facts, file.Identity);
        var root = _directories[^1].Identity;
        var text = $"{root.Volume:X16}{root.Low:X16}{root.High:X16}{facts.Identity.Volume:X16}{facts.Identity.Low:X16}{facts.Identity.High:X16}{facts.Length:X16}{file.Recording:N}{file.Partial}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    internal bool DeleteSelected(FileLease file, string expectedToken, Guid consent, CancellationToken token = default)
    {
        if (consent == Guid.Empty || expectedToken is null || expectedToken.Length != 64 || expectedToken.Any(c => !char.IsAsciiHexDigit(c)))
        { throw new ArgumentException("RecordingDeleteConsentInvalid"); }
        token.ThrowIfCancellationRequested(); Enter();
        try
        {
            RequireOpen(); RequireLease(file);
            if (!file.SelectedDelete || file.DeleteAttempted) { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidRecord); }
            // SelectionToken rechecks roots,file identity/link/security/length on the same held object.
            if (!string.Equals(SelectionTokenCore(file), expectedToken, StringComparison.Ordinal)) { return false; }
            token.ThrowIfCancellationRequested(); file.DeleteAttempted = true;
            try
            {
                _api.MarkSelectedDelete(file.Handle);
                ReleaseCore(file); // No more operations on a successfully dispositioned file handle.
                ValidateRoots();
                try
                {
                    using var found = _api.OpenRelative(_directories[^1].Handle, Leaf(file.Recording, file.Partial), RecordingOpenPurpose.RecoveryRead);
                    throw new RecordingBoundaryException(RecordingBoundaryCode.PublicationUncertain);
                }
                catch (RecordingBoundaryException error) when (error.Code == RecordingBoundaryCode.OpenFailed && error.NativeStatus == 0xC0000034)
                { return true; } // Exact child name absent under the still-held validated root.
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            { throw new RecordingBoundaryException(RecordingBoundaryCode.PublicationUncertain, RecordingBoundaryStage.SelectedDelete, (error as RecordingBoundaryException)?.NativeStatus); }
        }
        finally { Monitor.Exit(_gate); }
    }

    private RecordingFileFacts InspectFile(SafeFileHandle handle)
    {
        var facts = _api.Query(handle); ValidateFacts(facts, directory: false);
        if (facts.Identity.Volume != _directories[0].Identity.Volume)
        { throw new RecordingBoundaryException(RecordingBoundaryCode.IdentityMismatch); }
        CheckSecurity(_api.ReadSecurity(handle), _api.ExpectedUser, privateRoot: true);
        return facts;
    }

    private void ValidateRoots()
    {
        for (var index = 0; index < _directories.Count; index++)
        {
            var node = _directories[index]; RequireHandle(node.Handle);
            var facts = _api.Query(node.Handle); ValidateFacts(facts, directory: true);
            if (facts.Identity != node.Identity) { throw new RecordingBoundaryException(RecordingBoundaryCode.RootChanged); }
            CheckSecurity(_api.ReadSecurity(node.Handle), _api.ExpectedUser, privateRoot: index == _directories.Count - 1);
        }
    }

    private static void ValidateFacts(RecordingFileFacts facts, bool directory)
    {
        if (facts.Identity.Volume == 0 || (facts.Identity.Low == 0 && facts.Identity.High == 0) || facts.Directory != directory ||
            ((facts.Attributes & 0x10) != 0) != directory || (facts.Attributes & 0x400) != 0 || facts.ReparseTag != 0 || facts.DeletePending ||
            facts.Length < 0 || (!directory && (facts.Links != 1 || facts.Length > 500L * 1024 * 1024)))
        { throw new RecordingBoundaryException(RecordingBoundaryCode.MetadataRejected); }
    }

    private static void RequireIdentity(RecordingFileFacts facts, RecordingFileIdentity expected)
    {
        if (facts.Identity != expected) { throw new RecordingBoundaryException(RecordingBoundaryCode.IdentityMismatch); }
    }

    private static void CheckSecurity(byte[] bytes, SecurityIdentifier user, bool privateRoot)
    {
        if (bytes is null || bytes.Length is < 20 or > MaximumSecurityBytes)
        { throw new RecordingBoundaryException(RecordingBoundaryCode.UntrustedSecurity); }
        RawSecurityDescriptor security;
        try { security = new RawSecurityDescriptor(bytes, 0); }
        catch (ArgumentException) { throw new RecordingBoundaryException(RecordingBoundaryCode.UntrustedSecurity); }
        if ((security.ControlFlags & ControlFlags.SelfRelative) == 0 || security.BinaryLength != bytes.Length ||
            security.Owner is null || !Trusted(security.Owner, user, privateRoot) ||
            (security.ControlFlags & ControlFlags.DiscretionaryAclPresent) == 0 || security.DiscretionaryAcl is null)
        { throw new RecordingBoundaryException(RecordingBoundaryCode.UntrustedSecurity); }
        const uint namespaceRights = 0x10000 | 0x40 | 0x40000 | 0x80000 | 0x10000000 | 0x40000000;
        var forbidden = namespaceRights | (privateRoot ? 0x80000000u | 0x1u | 0x2u | 0x4u | 0x8u | 0x10u | 0x100u : 0);
        foreach (var entry in security.DiscretionaryAcl)
        {
            if (entry is not CommonAce ace || ace.IsCallback)
            { throw new RecordingBoundaryException(RecordingBoundaryCode.UntrustedSecurity); }
            if (!privateRoot && (ace.AceFlags & AceFlags.InheritOnly) != 0) { continue; }
            if (ace.AceQualifier == AceQualifier.AccessAllowed && (unchecked((uint)ace.AccessMask) & forbidden) != 0 && !Trusted(ace.SecurityIdentifier, user, privateRoot))
            { throw new RecordingBoundaryException(RecordingBoundaryCode.UntrustedSecurity); }
        }
    }

    private static bool Trusted(SecurityIdentifier sid, SecurityIdentifier user, bool within) => sid.Equals(user) ||
        sid.Value is "S-1-5-18" or "S-1-5-32-544" || !within && sid.Value == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    internal static string[] ParseRoot(string root)
    {
        if (root is null || root.Length is < 4 or > 2048 || !char.IsAsciiLetter(root[0]) || root[1] != ':' || root[2] != '\\')
        { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidPath); }
        var components = root[3..].Split('\\');
        if (components.Length + 1 > MaximumDirectories || components.Any(component => !DirectoryComponent(component)))
        { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidPath); }
        return components;
    }

    internal static bool DirectoryComponent(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 64 || value is "." or ".." || value[^1] is '.' or ' ') { return false; }
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (char.IsControl(character) || character is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*') { return false; }
            if (char.IsHighSurrogate(character))
            {
                if (++index >= value.Length || !char.IsLowSurrogate(value[index])) { return false; }
            }
            else if (char.IsLowSurrogate(character)) { return false; }
        }
        // Preserve Unicode literally; do not normalize a supplied component into another namespace name.
        var stem = value.Split('.')[0].TrimEnd(' ').ToUpperInvariant().Replace('¹', '1').Replace('²', '2').Replace('³', '3');
        return stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") &&
            !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && stem[3] is >= '1' and <= '9');
    }

    internal static string Leaf(Guid recording, bool partial)
    {
        if (recording == Guid.Empty) { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidRecord); }
        return recording.ToString("N") + (partial ? ".nxlrec.partial" : ".nxlrec");
    }

    internal static bool ValidLeaf(string name) => name is not null &&
        (name.Length == 39 && name.EndsWith(".nxlrec", StringComparison.Ordinal) || name.Length == 47 && name.EndsWith(".nxlrec.partial", StringComparison.Ordinal)) &&
        Guid.TryParseExact(name[..32], "N", out var id) && id != Guid.Empty;

    private static void RequireHandle(SafeFileHandle handle)
    {
        if (handle is null || handle.IsClosed || handle.IsInvalid) { throw new RecordingBoundaryException(RecordingBoundaryCode.OpenFailed); }
    }
    private void Enter() { if (Monitor.IsEntered(_gate) || !Monitor.TryEnter(_gate)) { throw new RecordingBoundaryException(RecordingBoundaryCode.Busy); } }
    private void RequireOpen() { if (_disposed) { throw new RecordingBoundaryException(RecordingBoundaryCode.Closed); } }
    private void RequireLease(FileLease file)
    {
        if (!ReferenceEquals(file.Owner, this) || !_files.Contains(file) || file.Handle.IsClosed)
        { throw new RecordingBoundaryException(RecordingBoundaryCode.InvalidRecord); }
    }

    private void Release(FileLease file)
    {
        Enter();
        try { ReleaseCore(file); }
        finally { Monitor.Exit(_gate); }
    }
    private void ReleaseCore(FileLease file)
    {
        if (file.Owner is null) { return; }
        RequireLease(file); file.Handle.Dispose(); file.Owner = null; _files.Remove(file);
    }

    public void Dispose()
    {
        Enter(); // Busy throws while ownership remains retained; never fake completed cleanup.
        try
        {
            if (_disposed) { return; }
            foreach (var file in _files) { file.Handle.Dispose(); file.Owner = null; }
            _files.Clear();
            for (var index = _directories.Count - 1; index >= 0; index--) { _directories[index].Handle.Dispose(); }
            _directories.Clear(); _disposed = true;
        }
        finally { Monitor.Exit(_gate); }
    }

    internal sealed class FileLease : IDisposable
    {
        internal FileLease(RecordingFileBoundary owner, SafeFileHandle handle, RecordingFileIdentity identity, Guid recording, bool created)
        { Owner = owner; Handle = handle; Identity = identity; Recording = recording; Created = created; }
        internal RecordingFileBoundary? Owner { get; set; }
        internal SafeFileHandle Handle { get; }
        internal RecordingFileIdentity Identity { get; }
        internal Guid Recording { get; }
        internal bool Created { get; }
        internal bool RenameAttempted { get; set; }
        internal bool Partial { get; init; }
        internal bool SelectedDelete { get; init; }
        internal bool DeleteAttempted { get; set; }
        public void Dispose() => Owner?.Release(this);
    }
}

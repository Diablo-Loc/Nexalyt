using System.IO;
using System.Runtime.InteropServices;

namespace Nexalyt.Desktop;

// Fixed Shell operation, called only on the dedicated STA after explicit consent.
// No SHFileOperation or permanent-delete fallback. See docs/STORAGE-DELETE-REVIEW.md.
internal static class StorageShellRecycle
{
    internal static bool RecyclingAllowed(uint flags) => (flags & 0x80) != 0;
    internal static void Recycle(StorageDeleteTarget target, nint owner, CancellationToken token)
    {
        object? instance = null; IShellItem? item = null;
        using var parent = new CleanerFileAccess(Path.GetDirectoryName(target.Path)!);
        using var held = parent.StorageNode(Path.GetFileName(target.Path), target.Directory);
        if (parent.Identity != target.Entries[0].ParentIdentity || CleanerFileAccess.Query(held.Handle) != target.Entries[0].Facts) { throw new IOException("Mục đổi trước khi chuyển vào Thùng rác."); }
        try
        {
            instance = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"), true)!)!;
            var operation = (IFileOperation)instance;
            Check(operation.SetOperationFlags(0x00080000 | 0x00100000 | 0x20000000 | 0x00800000 | 0x4000 | 0x2000 | 0x0400 | 0x0010 | 0x0004));
            Check(operation.SetOwnerWindow(owner));
            var iid = typeof(IShellItem).GUID; Check(SHCreateItemFromParsingName(target.Path, 0, ref iid, out item));
            var sink = new Sink(target, token);
            Check(operation.DeleteItem(item, sink));
            var result = operation.PerformOperations();
            Check(operation.GetAnyOperationsAborted(out var aborted));
            if (result < 0 || aborted || !sink.Verified || !held.Absent()) { throw new IOException("Chưa xác minh chuyển vào Thùng rác. Giữ nguyên trạng thái, không tự thử xóa vĩnh viễn."); }
        }
        finally
        {
            if (item is not null) { Marshal.ReleaseComObject(item); }
            if (instance is not null) { Marshal.ReleaseComObject(instance); }
        }
    }
    private static void Check(int result) { if (result < 0) { Marshal.ThrowExceptionForHR(result); } }
    private static string Name(IShellItem item)
    {
        Check(item.GetDisplayName(0x80058000, out var pointer));
        try { return Marshal.PtrToStringUni(pointer) ?? ""; } finally { Marshal.FreeCoTaskMem(pointer); }
    }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class Sink(StorageDeleteTarget target, CancellationToken token) : IFileOperationProgressSink
    {
        private const int Abort = unchecked((int)0x80004004);
        internal bool Verified { get; private set; }
        public int PreDeleteItem(uint flags, IShellItem item)
        {
            try
            {
                if (token.IsCancellationRequested || !RecyclingAllowed(flags)) { return Abort; }
                var path = Name(item);
                var entry = target.Entries.FirstOrDefault(candidate => StorageDeletionPolicy.Same(candidate.Path, path));
                if (entry is null) { return Abort; }
                if (StorageDeletionPolicy.Same(path, target.Path)) { return StorageDelete.Inspect(path, target.Directory, token).Digest == target.Digest ? 0 : Abort; }
                using var parent = new CleanerFileAccess(Path.GetDirectoryName(path)!);
                using var leaf = parent.StorageNode(Path.GetFileName(path), entry.Directory);
                return parent.Identity == entry.ParentIdentity && CleanerFileAccess.Query(leaf.Handle) == entry.Facts ? 0 : Abort;
            }
            catch { return Abort; } // Never propagate a managed exception through a native callback.
        }
        public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? recycled)
        {
            try
            {
                if (!StorageDeletionPolicy.Same(Name(item), target.Path)) { return 0; }
                if (result < 0 || recycled is null || !RecyclingAllowed(flags)) { return Abort; }
                var path = Name(recycled);
                var bin = Path.Combine(Path.GetPathRoot(target.Path)!, "$Recycle.Bin");
                if (!StorageDeletionPolicy.Within(path, bin)) { return Abort; }
                // Verify only the Shell-returned item; do not enumerate the user's bin.
                using var parent = new CleanerFileAccess(Path.GetDirectoryName(path)!);
                using var leaf = parent.StorageNode(Path.GetFileName(path), target.Directory);
                var facts = CleanerFileAccess.Query(leaf.Handle); var original = target.Entries[0].Facts;
                Verified = facts.Volume == original.Volume && facts.Low == original.Low && facts.High == original.High && facts.Directory == original.Directory;
                return Verified ? 0 : Abort;
            }
            catch { return Abort; }
        }
        public int StartOperations() => token.IsCancellationRequested ? Abort : 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint flags, IShellItem item, string name) => Abort;
        public int PostRenameItem(uint flags, IShellItem item, string name, int result, IShellItem? created) => Abort;
        public int PreMoveItem(uint flags, IShellItem item, IShellItem destination, string name) => Abort;
        public int PostMoveItem(uint flags, IShellItem item, IShellItem destination, string name, int result, IShellItem? created) => Abort;
        public int PreCopyItem(uint flags, IShellItem item, IShellItem destination, string name) => Abort;
        public int PostCopyItem(uint flags, IShellItem item, IShellItem destination, string name, int result, IShellItem? created) => Abort;
        public int PreNewItem(uint flags, IShellItem destination, string name) => Abort;
        public int PostNewItem(uint flags, IShellItem destination, string name, string template, uint attributes, int result, IShellItem? created) => Abort;
        public int UpdateProgress(uint total, uint completed) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHCreateItemFromParsingName(string path, nint context, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint context, ref Guid handler, ref Guid iid, out nint result);
        [PreserveSig] int GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint kind, out nint name);
        [PreserveSig] int GetAttributes(uint mask, out uint attributes);
        [PreserveSig] int Compare(IShellItem other, uint hint, out int order);
    }
    [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, int result, IShellItem? created);
        [PreserveSig] int PreMoveItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int PostMoveItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string name, int result, IShellItem? created);
        [PreserveSig] int PreCopyItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int PostCopyItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string name, int result, IShellItem? created);
        [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
        [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? recycled);
        [PreserveSig] int PreNewItem(uint flags, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int PostNewItem(uint flags, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, uint attributes, int result, IShellItem? created);
        [PreserveSig] int UpdateProgress(uint total, uint completed);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }
    [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        [PreserveSig] int Advise(IFileOperationProgressSink sink, out uint cookie);
        [PreserveSig] int Unadvise(uint cookie);
        [PreserveSig] int SetOperationFlags(uint flags);
        [PreserveSig] int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
        [PreserveSig] int SetProgressDialog(nint dialog);
        [PreserveSig] int SetProperties(nint properties);
        [PreserveSig] int SetOwnerWindow(nint owner);
        [PreserveSig] int ApplyPropertiesToItem(IShellItem item);
        [PreserveSig] int ApplyPropertiesToItems(nint items);
        [PreserveSig] int RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink sink);
        [PreserveSig] int RenameItems(nint items, [MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int MoveItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink sink);
        [PreserveSig] int MoveItems(nint items, IShellItem destination);
        [PreserveSig] int CopyItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink sink);
        [PreserveSig] int CopyItems(nint items, IShellItem destination);
        [PreserveSig] int DeleteItem(IShellItem item, IFileOperationProgressSink sink);
        [PreserveSig] int DeleteItems(nint items);
        [PreserveSig] int NewItem(IShellItem destination, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IFileOperationProgressSink sink);
        [PreserveSig] int PerformOperations();
        [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }
}

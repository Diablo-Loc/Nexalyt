using System.Collections;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace Nexalyt.Desktop;

internal sealed record UninstallIndexReceipt(string Root, Guid Data, Guid Order, byte[] Key, int Count, long Bytes,
    int Removable, long Length, string DataHash, string OrderHash);

// Account-private encrypted metadata, never application contents. Two CreateNew/held-relative
// files: authenticated rows with on-disk hash chains, and an ordinal-offset directory.
// The protected checkpoint binds the key/digests. No path inventory or selection-sized scan in RAM.
internal sealed class UninstallEvidenceIndex : IReadOnlyList<StorageEntry>, IList
{
    private const int Buckets = 65536, Header = Buckets * 8, CacheRows = 128;
    internal const long MaximumBytes = 512L * 1024 * 1024;
    internal static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexalyt.Maintenance.UninstallEvidence");
    private sealed record Row(string Path, long Bytes, DateTimeOffset Modified, string Category, string Reason, bool Removable, long Next);
    private readonly object _gate = new();
    private readonly Dictionary<int, StorageEntry> _cache = [];
    private readonly Dictionary<int, StorageEntry> _selected = [];
    private bool _invalid;
    private bool _transient;
    internal UninstallIndexReceipt Receipt { get; }
    private UninstallEvidenceIndex(UninstallIndexReceipt receipt) => Receipt = receipt;
    public int Count => Receipt.Count;
    internal bool HasRemovable => !_invalid && Receipt.Removable > 0;
    internal void MakeTransient() => _transient = true;
    internal void ReleaseTransient()
    {
        lock (_gate)
        {
        if (!_transient) { return; }
        _invalid = true;
        try
        {
            // Only successful, newly created review metadata owned by this instance. Never
            // historical baselines, failed writes, directory sweeps or application files.
            using var root = new CleanerFileAccess(Receipt.Root); root.ValidatePrivateRoot();
            foreach (var item in new[] { (Receipt.Data, Receipt.DataHash), (Receipt.Order, Receipt.OrderHash) })
            {
                using var leaf = root.Leaf(item.Item1.ToString("N") + ".nxmaint", true, readData: true);
                if (!SafeCleaner.Regular(CleanerFileAccess.Query(leaf.Handle))) { throw new IOException("UninstallTransientIdentityRejected"); }
                CleanerFileAccess.RequireDefaultStream(leaf.Handle);
                using var stream = new FileStream(leaf.Handle, FileAccess.Read);
                if (Hash(stream, CancellationToken.None) != item.Item2) { throw new IOException("UninstallTransientHashChanged"); }
                CleanerFileAccess.DeleteHeld(leaf.Handle);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or System.Security.SecurityException) { /* Preserve unverifiable metadata. Store quota remains enforced. */ }
        finally { _transient = false; _cache.Clear(); _selected.Clear(); }
        }
    }
    private BitArray? _bulk;
    internal int SelectionCount { get { if (_bulk is not null) { return Volatile.Read(ref _bulkCount); } lock (_gate) { return _selected.Count; } } }
    private int _bulkCount;
    internal long SelectionBytes { get { lock (_gate) { return _bulk is null ? _selected.Values.Sum(row => row.Bytes) : _bulkBytes; } } }
    private long _bulkBytes;
    private readonly List<(string? Scope, bool Selected)> _selectionRules = [];
    private bool _selectionMixed;
    internal bool? ScopeSelection(string scope)
    {
        lock (_gate)
        {
            if (SelectionCount == 0) { return false; }
            if (_bulkCount == Receipt.Removable) { return true; }
            if (_selectionMixed) { return null; }
            var selected = false; var last = -1;
            for (var i = 0; i < _selectionRules.Count; i++)
            { var rule = _selectionRules[i]; if (rule.Scope is null || UninstallAnalysis.Within(scope, rule.Scope)) { selected = rule.Selected; last = i; } }
            return _selectionRules.Skip(last + 1).Any(rule => rule.Scope is not null && UninstallAnalysis.Within(rule.Scope, scope) && rule.Selected != selected) ? null : selected;
        }
    }
    internal void EnableBulkSelection()
    {
        lock (_gate)
        {
            if (_bulk is not null) { return; }
            _bulk = new BitArray(Count);
            foreach (var pair in _selected) { _bulk[pair.Key] = true; _bulkCount++; _bulkBytes = checked(_bulkBytes + pair.Value.Bytes); }
            _selected.Clear();
            if (_bulkCount > 0) { _selectionMixed = true; }
        }
    }
    internal void SelectScope(string? scope, bool selected, CancellationToken token)
    {
        lock (_gate)
        {
            EnableBulkSelection();
            using var reader = new Reader(Receipt);
            // Commit selection atomically: cancellation/corruption never admits a partial branch.
            var bits = new BitArray(_bulk!); var count = _bulkCount; var bytes = _bulkBytes; using var pacer = new StorageWorkPacer();
            for (var i = 0; i < Count; i++)
            {
                token.ThrowIfCancellationRequested(); if (i % 128 == 0) { pacer.YieldAsync(token).AsTask().GetAwaiter().GetResult(); } var row = Read(reader.Data, Receipt, Offset(reader.Order, i), i);
                if (!row.Removable || scope is not null && !UninstallAnalysis.Within(row.Path, scope) || bits[i] == selected) { continue; }
                bits[i] = selected; count += selected ? 1 : -1; bytes = checked(bytes + (selected ? row.Bytes : -row.Bytes));
            }
            token.ThrowIfCancellationRequested(); _bulk = bits; _bulkCount = count; _bulkBytes = bytes; _cache.Clear();
            if (scope is null) { _selectionRules.Clear(); _selectionMixed = false; }
            if (_selectionRules.Count < 4096) { _selectionRules.Add((scope, selected)); } else { _selectionMixed = true; }
        }
    }
    internal IReadOnlyList<StorageEntry> Selected
    {
        get
        {
            lock (_gate)
            {
                if (_bulk is null) { return _selected.OrderBy(p => p.Key).Select(p => p.Value).ToArray(); }
                var ordinals = new int[_bulkCount]; var next = 0;
                for (var i = 0; i < _bulk.Length; i++) { if (_bulk[i]) { ordinals[next++] = i; } }
                return new SelectionSnapshot(this, ordinals);
            }
        }
    }
    internal void SelectQuery(IReadOnlyList<int> ordinals, string? scope, bool selected, CancellationToken token)
    {
        lock (_gate)
        {
            EnableBulkSelection(); if (_invalid) { throw new IOException("UninstallIndexUnverified"); }
            using var reader = new Reader(Receipt); using var pacer = new StorageWorkPacer();
            var bits = new BitArray(_bulk!); var count = _bulkCount; var bytes = _bulkBytes; var seen = 0;
            foreach (var ordinal in ordinals)
            {
                token.ThrowIfCancellationRequested();
                ArgumentOutOfRangeException.ThrowIfNegative(ordinal); ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(ordinal, Count);
                var row = Read(reader.Data, Receipt, Offset(reader.Order, ordinal), ordinal);
                if (row.Removable && (scope is null || UninstallAnalysis.Within(row.Path, scope)) && bits[ordinal] != selected)
                { bits[ordinal] = selected; count += selected ? 1 : -1; bytes = checked(bytes + (selected ? row.Bytes : -row.Bytes)); }
                if (++seen % 128 == 0) { pacer.YieldAsync(token).AsTask().GetAwaiter().GetResult(); }
            }
            token.ThrowIfCancellationRequested(); _bulk = bits; _bulkCount = count; _bulkBytes = bytes; _cache.Clear(); _selectionMixed = true;
        }
    }
    // Immutable selected ordinals, authenticated rows read lazily; no million-row UI allocation.
    private sealed class SelectionSnapshot(UninstallEvidenceIndex source, int[] ordinals) : IReadOnlyList<StorageEntry>
    {
        public int Count => ordinals.Length;
        private static StorageEntry Entry(Row row) => new(row.Path, false, row.Bytes, row.Modified, new(row.Category, row.Reason, row.Removable));
        public StorageEntry this[int index]
        {
            get { using var reader = new Reader(source.Receipt); var ordinal = ordinals[index]; return Entry(Read(reader.Data, source.Receipt, Offset(reader.Order, ordinal), ordinal)); }
        }
        public IEnumerator<StorageEntry> GetEnumerator()
        {
            using var reader = new Reader(source.Receipt);
            foreach (var ordinal in ordinals) { yield return Entry(Read(reader.Data, source.Receipt, Offset(reader.Order, ordinal), ordinal)); }
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    private static int Bucket(string path) => (int)(System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(Encoding.Unicode.GetBytes(path.ToUpperInvariant())) ) & (Buckets - 1));
    private static byte[] Nonce(int ordinal) { var bytes = new byte[12]; System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(4), ordinal); return bytes; }
    private static byte[] Aad(Guid id, int ordinal) => Encoding.ASCII.GetBytes(id.ToString("N") + ":" + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));
    private static void ReadExactly(FileStream file, Span<byte> bytes, long offset) { while (bytes.Length > 0) { var n = RandomAccess.Read(file.SafeFileHandle, bytes, offset); if (n == 0) { throw new EndOfStreamException(); } offset += n; bytes = bytes[n..]; } }
    private static long Offset(FileStream order, int ordinal) { Span<byte> bytes = stackalloc byte[8]; ReadExactly(order, bytes, ordinal * 8L); return System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(bytes); }
    private static Row Read(FileStream data, UninstallIndexReceipt receipt, long offset, int? expectedOrdinal = null)
    {
        if (offset < Header || offset > receipt.Length - 24) { throw new IOException("UninstallIndexOffsetInvalid"); }
        Span<byte> header = stackalloc byte[8]; ReadExactly(data, header, offset);
        var size = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(header); var ordinal = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        if (size is < 2 or > 32768 || ordinal < 0 || ordinal >= receipt.Count || expectedOrdinal is { } expected && ordinal != expected || offset + 24 + size > receipt.Length) { throw new IOException("UninstallIndexRecordInvalid"); }
        var encrypted = new byte[size + 16]; ReadExactly(data, encrypted, offset + 8); var plain = new byte[size];
        try
        {
            using var aes = new AesGcm(receipt.Key, 16); aes.Decrypt(Nonce(ordinal), encrypted.AsSpan(0, size), encrypted.AsSpan(size), plain, Aad(receipt.Data, ordinal));
            var row = JsonSerializer.Deserialize<Row>(plain) ?? throw new IOException("UninstallIndexMissingRow");
            var rawPath = Convert.FromBase64String(row.Path);
            if (rawPath.Length is < 2 or > 3000 || (rawPath.Length & 1) != 0) { throw new IOException("UninstallIndexPathInvalid"); }
            row = row with { Path = new string(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, char>(rawPath)) };
            if (row.Path is not { Length: > 0 and <= 1500 } || !Path.IsPathFullyQualified(row.Path) || row.Path != Path.GetFullPath(row.Path) || row.Bytes < 0 || row.Category is not ("Review" or "Protected") || row.Reason is null || row.Reason.Length > 4000 || row.Next != 0 && (row.Next < Header || row.Next >= offset)) { throw new IOException("UninstallIndexRowRejected"); }
            return row;
        }
        catch (Exception e) when (e is JsonException or FormatException) { throw new IOException("UninstallIndexJsonInvalid", e); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    private sealed class Reader : IDisposable
    {
        private readonly CleanerFileAccess _root;
        internal FileStream Data { get; }
        internal FileStream Order { get; }
        internal Reader(UninstallIndexReceipt receipt)
        {
            _root = new CleanerFileAccess(receipt.Root, journalOnly: true);
            FileStream? data = null, order = null;
            try
            {
                _root.ValidatePrivateRoot();
                Data = data = new FileStream(_root.RecoveryFile(receipt.Data.ToString("N") + ".nxmaint", false), FileAccess.Read);
                Order = order = new FileStream(_root.RecoveryFile(receipt.Order.ToString("N") + ".nxmaint", false), FileAccess.Read);
                CleanerFileAccess.RequireDefaultStream(Data.SafeFileHandle); CleanerFileAccess.RequireDefaultStream(Order.SafeFileHandle);
                if (Data.Length != receipt.Length || Order.Length != receipt.Count * 8L) { throw new IOException("UninstallIndexLengthChanged"); }
            }
            catch { order?.Dispose(); data?.Dispose(); _root.Dispose(); throw; }
        }
        public void Dispose() { Order.Dispose(); Data.Dispose(); _root.Dispose(); }
    }
    private StorageEntry Materialize(int ordinal, Row row)
    {
        if (_selected.TryGetValue(ordinal, out var selected)) { return selected; }
        if (_cache.TryGetValue(ordinal, out var cached)) { return cached; }
        var entry = new StorageEntry(row.Path, false, row.Bytes, row.Modified, new(row.Category, row.Reason, row.Removable)) { Selected = _bulk?[ordinal] == true };
        entry.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(StorageEntry.Selected)) { return; }
            lock (_gate)
            {
                if (_bulk is not null)
                {
                    if (_bulk[ordinal] != entry.Selected) { _bulk[ordinal] = entry.Selected; _bulkCount += entry.Selected ? 1 : -1; _bulkBytes = checked(_bulkBytes + (entry.Selected ? row.Bytes : -row.Bytes)); _selectionMixed = true; }
                    return;
                }
                if (!entry.Selected) { _selected.Remove(ordinal); }
                else if (_selected.Count < 40 || _selected.ContainsKey(ordinal)) { _selected[ordinal] = entry; }
                else { entry.Selected = false; }
            }
        };
        if (_cache.Count >= CacheRows) { _cache.Clear(); }
        _cache[ordinal] = entry; return entry;
    }
    public StorageEntry this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index); ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            lock (_gate)
            {
                if (_selected.TryGetValue(index, out var selected)) { return selected; }
                if (_cache.TryGetValue(index, out var cached)) { return cached; }
                try { using var reader = new Reader(Receipt); return Materialize(index, Read(reader.Data, Receipt, Offset(reader.Order, index), index)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or System.Security.SecurityException)
                { _invalid = true; return new("Dữ liệu đối chiếu chưa xác minh; quét lại trước khi dọn", false, 0, DateTimeOffset.MinValue, new("Protected", "Không đọc được chỉ mục riêng. Không dùng kết quả này để xóa.", false)); }
            }
        }
    }
    // Page reads run on a worker: one held reader for the page, never WPF sorting/enumerating the disk-backed index.
    internal StorageEntry[] ReadPage(int skip, int take, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skip); ArgumentOutOfRangeException.ThrowIfNegative(take);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(take, 200);
        lock (_gate)
        {
            token.ThrowIfCancellationRequested();
            using var reader = new Reader(Receipt);
            var rows = new List<StorageEntry>(take);
            for (var i = skip; i < Count && rows.Count < take; i++)
            { token.ThrowIfCancellationRequested(); rows.Add(Materialize(i, Read(reader.Data, Receipt, Offset(reader.Order, i), i))); }
            return rows.ToArray();
        }
    }
    internal static string QueryFilter(string filter) => filter switch { "Có thể dọn" or "Removable" => "Removable", "Giữ lại" or "Protected" => "Protected", "Đã chọn" or "Selected" => "Selected", _ => "All" };
    internal static bool MatchesQuery(string path, bool removable, bool selected, string search, string filter) =>
        (search.Length == 0 || path.Contains(search, StringComparison.OrdinalIgnoreCase)) &&
        (QueryFilter(filter) switch { "Removable" => removable, "Protected" => !removable, "Selected" => selected, _ => true });
    internal int[] QueryOrdinals(string search, string filter, CancellationToken token)
    {
        lock (_gate)
        {
            if (_invalid) { throw new IOException("UninstallIndexUnverified"); }
            using var reader = new Reader(Receipt); using var pacer = new StorageWorkPacer(); var result = new List<int>();
            for (var i = 0; i < Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var row = Read(reader.Data, Receipt, Offset(reader.Order, i), i);
                if (MatchesQuery(row.Path, row.Removable, _bulk?[i] == true || _selected.ContainsKey(i), search, filter)) { result.Add(i); }
                if (i % 128 == 0) { pacer.YieldAsync(token).AsTask().GetAwaiter().GetResult(); }
            }
            return result.ToArray(); // Metadata positions only; no full row collection in WPF.
        }
    }
    internal StorageEntry[] ReadQueryPage(IReadOnlyList<int> ordinals, int skip, int take, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skip); ArgumentOutOfRangeException.ThrowIfNegative(take); ArgumentOutOfRangeException.ThrowIfGreaterThan(take, 200);
        lock (_gate)
        {
            if (_invalid) { throw new IOException("UninstallIndexUnverified"); }
            using var reader = new Reader(Receipt); var rows = new List<StorageEntry>(take);
            for (var i = skip; i < ordinals.Count && rows.Count < take; i++)
            {
                token.ThrowIfCancellationRequested(); var ordinal = ordinals[i];
                ArgumentOutOfRangeException.ThrowIfNegative(ordinal); ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(ordinal, Count);
                rows.Add(Materialize(ordinal, Read(reader.Data, Receipt, Offset(reader.Order, ordinal), ordinal)));
            }
            return rows.ToArray();
        }
    }
    internal sealed class Lookup : IDisposable
    {
        private readonly Reader _reader;
        private readonly UninstallIndexReceipt _receipt;
        internal Lookup(UninstallIndexReceipt receipt) { _receipt = receipt; _reader = new Reader(receipt); }
        internal bool Matches(string path, long? bytes = null, DateTimeOffset? modified = null)
        {
            Span<byte> head = stackalloc byte[8]; ReadExactly(_reader.Data, head, Bucket(path) * 8L);
            var offset = System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(head); var visits = 0;
            while (offset != 0)
            {
                if (++visits > _receipt.Count) { throw new IOException("UninstallIndexCycle"); }
                var row = Read(_reader.Data, _receipt, offset);
                if (row.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) { return (bytes is null || row.Bytes == bytes) && (modified is null || row.Modified == modified); }
                offset = row.Next;
            }
            return false;
        }
        public void Dispose() => _reader.Dispose();
    }
    internal Lookup CreateLookup() => !_invalid ? new(Receipt) : throw new IOException("UninstallIndexUnverified");
    internal bool Matches(string path, long bytes, DateTimeOffset modified) { using var lookup = CreateLookup(); return lookup.Matches(path, bytes, modified); }
    public IEnumerator<StorageEntry> GetEnumerator()
    {
        using var reader = new Reader(Receipt);
        for (var ordinal = 0; ordinal < Count; ordinal++)
        {
            var row = Read(reader.Data, Receipt, Offset(reader.Order, ordinal), ordinal); StorageEntry entry;
            lock (_gate) { entry = Materialize(ordinal, row); }
            yield return entry;
        }
    }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    internal static UninstallEvidenceIndex Open(UninstallIndexReceipt receipt, CancellationToken token = default)
    {
        if (receipt.Root is not { Length: > 3 and <= 1500 } || !Path.IsPathFullyQualified(receipt.Root) || receipt.Root != Path.GetFullPath(receipt.Root) || receipt.Data == Guid.Empty || receipt.Order == Guid.Empty || receipt.Data == receipt.Order || receipt.Key is not { Length: 32 } || receipt.Count < 0 || receipt.Bytes < 0 || receipt.Removable < 0 || receipt.Removable > receipt.Count || receipt.Length is < Header or > MaximumBytes || receipt.Length + receipt.Count * 8L > MaximumBytes || receipt.DataHash is not { Length: 64 } || receipt.OrderHash is not { Length: 64 }) { throw new IOException("UninstallIndexReceiptRejected"); }
        using var reader = new Reader(receipt);
        if (Hash(reader.Data, token) != receipt.DataHash || Hash(reader.Order, token) != receipt.OrderHash) { throw new IOException("UninstallIndexHashChanged"); }
        return new(receipt);
    }
    private static string Hash(FileStream stream, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); var buffer = new byte[65536]; stream.Position = 0;
        int size; while ((size = stream.Read(buffer)) > 0) { token.ThrowIfCancellationRequested(); hash.AppendData(buffer, 0, size); }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    internal sealed class Builder : IDisposable
    {
        private readonly CleanerFileAccess _root;
        private readonly FileStream _data, _order;
        private readonly long[] _heads = new long[Buckets];
        private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
        private readonly Guid _dataId = Guid.NewGuid(), _orderId = Guid.NewGuid();
        private readonly long _maximumBytes;
        private long _existingBytes;
        private int _count, _removable; private long _bytes; private bool _sealed, _failed;
        internal Builder(string root, long maximumBytes = MaximumBytes)
        {
            if (maximumBytes < Header + 128 || maximumBytes > MaximumBytes) { throw new IOException("UninstallEvidenceBudgetRejected"); }
            _maximumBytes = maximumBytes;
            using var parent = new CleanerFileAccess(Path.GetDirectoryName(root)!, journalOnly: true);
            if (!Directory.Exists(root))
            {
                using var identity = WindowsIdentity.GetCurrent(); var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false); acl.SetOwner(identity.User!);
                foreach (var sid in new[] { identity.User!, new SecurityIdentifier("S-1-5-18"), new SecurityIdentifier("S-1-5-32-544") }) { acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); }
                new DirectoryInfo(root).Create(acl);
            }
            _root = new CleanerFileAccess(root, journalOnly: true);
            FileStream? data = null, order = null;
            try
            {
                _root.ValidatePrivateRoot();
                long total = 0; var entries = 0;
                foreach (var path in Directory.EnumerateFileSystemEntries(root))
                {
                    if (++entries > 4096) { throw new IOException("UninstallEvidenceStoreQuota"); }
                    var info = new FileInfo(path); if ((info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) { throw new IOException("UninstallEvidenceStoreRejected"); }
                    total = checked(total + info.Length);
                }
                _existingBytes = total;
                if (total > 4 * MaximumBytes || new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace < 64L * 1024 * 1024) { throw new IOException("UninstallEvidenceDiskReserve"); }
                _data = data = new FileStream(_root.RecoveryFile(_dataId.ToString("N") + ".nxmaint", true), FileAccess.ReadWrite);
                _order = order = new FileStream(_root.RecoveryFile(_orderId.ToString("N") + ".nxmaint", true), FileAccess.ReadWrite);
                _data.SetLength(Header); _data.Position = Header;
            }
            catch { order?.Dispose(); data?.Dispose(); _root.Dispose(); throw; }
        }
        internal void Append(string path, long bytes, DateTimeOffset modified, StorageAssessment? assessment = null)
        {
            if (_sealed || _failed || path.Length is < 1 or > 1500 || path != Path.GetFullPath(path) || bytes < 0) { _failed = true; throw new IOException("UninstallEvidenceRowRejected"); }
            var bucket = Bucket(path); var row = new Row(Convert.ToBase64String(System.Runtime.InteropServices.MemoryMarshal.AsBytes(path.AsSpan())), bytes, modified, assessment?.CanRemove == true ? "Review" : "Protected", assessment?.Reason ?? "Ghi nhận trước gỡ; chưa cấp quyền xóa.", assessment?.CanRemove == true, _heads[bucket]);
            var plain = JsonSerializer.SerializeToUtf8Bytes(row); var encrypted = new byte[plain.Length]; var tag = new byte[16];
            try
            {
                if (plain.Length > 32768 || _data.Length + _order.Length + plain.Length + 32 > _maximumBytes || _existingBytes + _data.Length + _order.Length + plain.Length + 32 > 4 * MaximumBytes || _count == int.MaxValue) { throw new StorageIndexLimitException(); }
                if ((_count & 255) == 0 && new DriveInfo(Path.GetPathRoot(_root.Path)!).AvailableFreeSpace < 32L * 1024 * 1024) { throw new IOException("UninstallEvidenceDiskReserve"); }
                using var aes = new AesGcm(_key, 16); aes.Encrypt(Nonce(_count), plain, encrypted, tag, Aad(_dataId, _count));
                var offset = _data.Position; using var writer = new BinaryWriter(_data, Encoding.UTF8, true);
                writer.Write(encrypted.Length); writer.Write(_count); writer.Write(encrypted); writer.Write(tag);
                using var orderWriter = new BinaryWriter(_order, Encoding.UTF8, true); orderWriter.Write(offset);
                _heads[bucket] = offset; _count++; _bytes = checked(_bytes + bytes); if (row.Removable) { _removable++; }
            }
            catch { _failed = true; throw; }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        internal UninstallEvidenceIndex Seal(CancellationToken token)
        {
            if (token.IsCancellationRequested) { _failed = true; token.ThrowIfCancellationRequested(); }
            if (_failed || _sealed) { throw new IOException("UninstallEvidenceNotComplete"); }
            _data.Position = 0;
            using (var writer = new BinaryWriter(_data, Encoding.UTF8, true)) { foreach (var head in _heads) { writer.Write(head); } }
            _data.Flush(true); _order.Flush(true);
            CleanerFileAccess.RequireDefaultStream(_data.SafeFileHandle); CleanerFileAccess.RequireDefaultStream(_order.SafeFileHandle);
            var receipt = new UninstallIndexReceipt(_root.Path, _dataId, _orderId, _key.ToArray(), _count, _bytes, _removable, _data.Length, Hash(_data, token), Hash(_order, token));
            _sealed = true; return new(receipt);
        }
        public void Dispose() { _order.Dispose(); _data.Dispose(); _root.Dispose(); CryptographicOperations.ZeroMemory(_key); }
    }
    // IList keeps initial realization lazy and preserves the existing WPF view's behavior.
    // Explicit UI sorting retains WPF semantics; replacing that UI is a separate owner phase.
    bool IList.IsReadOnly => true; bool IList.IsFixedSize => true; bool ICollection.IsSynchronized => false; object ICollection.SyncRoot => _gate;
    object? IList.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
    int IList.Add(object? value) => throw new NotSupportedException(); void IList.Clear() => throw new NotSupportedException(); void IList.Insert(int index, object? value) => throw new NotSupportedException(); void IList.Remove(object? value) => throw new NotSupportedException(); void IList.RemoveAt(int index) => throw new NotSupportedException();
    bool IList.Contains(object? value) => ((IList)this).IndexOf(value) >= 0;
    int IList.IndexOf(object? value) { lock (_gate) { foreach (var pair in _selected.Concat(_cache)) { if (ReferenceEquals(pair.Value, value)) { return pair.Key; } } return -1; } }
    void ICollection.CopyTo(Array array, int index) { foreach (var row in this) { array.SetValue(row, index++); } }
}

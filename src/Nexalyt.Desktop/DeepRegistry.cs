using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Text.Json;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record DeepRegistryReceipt(int Version, RegistryHive Hive, RegistryView View, string KeyPath,
    string ValueName, string Value, RegistryValueKind Kind, string Before, string After, InstalledApplication App,
    string InstallRoot, DateTimeOffset At)
{
    public bool RequiresElevation => Hive == RegistryHive.LocalMachine;
    public string Label => $"{App.Name} · {Hive} · {ValueName} · {At.ToLocalTime():dd/MM HH:mm:ss}";
}
// Value-level evidence, not a delete-by-name registry cleaner. No subtree/COM/service/installer mutation.
internal static class DeepRegistry
{
    internal const string Marker = "NXAPPREG2:";
    private static readonly string[] ProtectedSegments = ["Microsoft", "Classes", "Policies", "Wow6432Node", "Windows", "Installer", "Services", "Clients", "RegisteredApplications", "Nexalyt", "Defender", "Security", "Antivirus", "Shared", "Common"];
    private static readonly string[] SensitiveNames = ["Nexalyt", "Defender", "Security", "Antivirus"];
    internal static bool AllowedKey(string path)
    {
        var parts = path.Split('\\');
        if (parts.Length < 2 || parts.Length > 8 || parts.Any(p => p.Length is 0 or > 180 || p is "." or "..") || path.Length > 700 || parts[0] != "Software") { return false; }
        if (path.StartsWith(UninstallRegistry.AppPaths + "\\", StringComparison.OrdinalIgnoreCase)) { return parts.Length == 6 && UninstallRegistry.ValidName(parts[^1]); }
        return !parts.Skip(1).Any(p => ProtectedSegments.Contains(p, StringComparer.OrdinalIgnoreCase) || SensitiveNames.Any(word => p.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }
    internal static string? CorrelatedPath(string raw, string installRoot)
    {
        try
        {
            if (raw.Length is 0 or > 1024 || raw.Contains('%', StringComparison.Ordinal) || raw.Contains('~', StringComparison.Ordinal)) { return null; }
            var path = raw.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.Length < 4 || path[1..3] != @":\") { return null; }
            path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            return UninstallAnalysis.Within(path, installRoot) ? path : null;
        }
        catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException) { return null; }
    }
    internal static string FingerprintWithout(RegistryKey key, string? omit = null)
    {
        if (key.ValueCount > 64 || key.SubKeyCount != 0) { throw new IOException("RegistryLeafRequired"); }
        var names = key.GetValueNames(); if (names.Length > 64 || key.SubKeyCount != 0) { throw new IOException("RegistryLeafRequired"); }
        var rows = new List<string>(); var count = 0;
        foreach (var name in names.Order(StringComparer.Ordinal))
        {
            if (name == omit) { continue; }
            var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) ?? throw new IOException("RegistryChanged");
            var text = JsonSerializer.Serialize(value, value.GetType()); count += text.Length;
            if (name.Length > 200 || count > 16384) { throw new IOException("RegistryValueLimit"); }
            rows.Add(name + "|" + key.GetValueKind(name) + "|" + text);
        }
        return StartupManager.Hash(string.Join('\n', rows));
    }
    internal static bool ForeignPath(RegistryKey key, string installRoot)
    {
        if (key.ValueCount > 64) { throw new IOException("RegistryValueLimit"); }
        foreach (var name in key.GetValueNames().Take(65))
        {
            var raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            if (raw is null) { continue; }
            var expanded = raw.Trim().Trim('"');
            if (expanded.Contains('%', StringComparison.Ordinal) || Path.IsPathFullyQualified(expanded) && CorrelatedPath(expanded, installRoot) is null) { return true; }
        }
        return false;
    }
    internal sealed record DiscoveryNode(RegistryHive Hive, RegistryView View, string Path);
    internal sealed record DiscoveryObservation(string[] Children, AppRegistration[] Rows);
    // The continuation owns only names/metadata, never write handles. A short page
    // budget yields work instead of discarding all remaining hives after 3 seconds.
    internal sealed class Discovery
    {
        private readonly Stack<DiscoveryNode> _pending;
        private readonly Queue<AppRegistration> _rows = new();
        private readonly Func<DiscoveryNode, DiscoveryObservation> _read;
        internal int Visited { get; private set; }
        internal bool Complete => _pending.Count == 0 && _rows.Count == 0;
        internal Discovery(IEnumerable<DiscoveryNode> roots, Func<DiscoveryNode, DiscoveryObservation> read)
        { _pending = new(roots.Reverse()); _read = read; }
        internal AppRegistration[] ReadPage(CancellationToken token, int keyBudget = 512, int rowBudget = 200)
        {
            if (keyBudget is < 1 or > 6000 || rowBudget is < 1 or > 200) { throw new ArgumentOutOfRangeException(nameof(keyBudget)); }
            var result = new List<AppRegistration>(); var keys = 0; var watch = Stopwatch.StartNew();
            while (result.Count < rowBudget)
            {
                token.ThrowIfCancellationRequested();
                if (_rows.TryDequeue(out var row)) { result.Add(row); continue; }
                if (_pending.Count == 0 || keys >= keyBudget || watch.Elapsed >= TimeSpan.FromSeconds(3)) { break; }
                var next = _pending.Peek(); var observed = _read(next); token.ThrowIfCancellationRequested();
                if (observed.Children.Length > 512 || observed.Rows.Length > 65) { throw new IOException("RegistryDiscoveryPageRejected"); }
                _pending.Pop(); Visited++; keys++;
                foreach (var child in observed.Children.OrderDescending(StringComparer.OrdinalIgnoreCase))
                {
                    if (child.Length is 0 or > 180 || child.IndexOfAny(['\\', '/']) >= 0) { continue; }
                    var path = next.Path + "\\" + child;
                    if (AllowedKey(path)) { _pending.Push(next with { Path = path }); }
                }
                foreach (var item in observed.Rows) { _rows.Enqueue(item); }
            }
            return result.ToArray();
        }
    }
    private static DiscoveryObservation ObserveNode(DiscoveryNode node, string installRoot)
    {
        var found = new List<AppRegistration>(); var children = Array.Empty<string>();
        void Gap(string reason) => found.Add(new($"{node.Hive} · {node.View} · {node.Path} · {reason}", ""));
        try
        {
            using var root = RegistryKey.OpenBaseKey(node.Hive, node.View);
            using var key = root.OpenSubKey(node.Path, false); if (key is null) { return new([], []); }
            // The allowed path policy (<=8 segments) is also the traversal depth.
            if (key.SubKeyCount > 512) { Gap("vượt 512 khóa con; nhánh này chưa đọc đủ"); }
            else if (key.SubKeyCount > 0)
            {
                if (node.Path.Split('\\').Length >= 8) { Gap("đạt độ sâu hỗ trợ; nhánh con chưa đọc"); }
                else { children = key.GetSubKeyNames(); if (children.Length > 512) { children = []; Gap("số khóa con đã đổi/vượt giới hạn"); } }
            }
            if (!AllowedKey(node.Path)) { return new(children, found.ToArray()); }
            if (key.ValueCount > 64) { Gap("vượt 64 giá trị; chưa đọc đủ"); return new(children, found.ToArray()); }
            var names = key.GetValueNames(); if (names.Length > 64) { Gap("số giá trị đã đổi/vượt giới hạn"); return new(children, found.ToArray()); }
            foreach (var name in names)
            {
                if (key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string raw || CorrelatedPath(raw, installRoot) is not { } correlated) { continue; }
                var fingerprint = "";
                try { if (!ForeignPath(key, installRoot)) { fingerprint = FingerprintWithout(key); } } catch (IOException) { }
                found.Add(new($"{node.Hive} · {node.View} · {node.Path} · {(name.Length == 0 ? "(Default)" : name)}", correlated, node.Hive, node.View, Path.GetFileName(node.Path), fingerprint)
                { DeepKey = node.Path, ValueName = name, RawValue = raw, ValueKind = key.GetValueKind(name) });
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException) { Gap("chưa đọc đủ"); }
        return new(children, found.Take(65).ToArray());
    }
    internal static IReadOnlyList<AppRegistration> Discover(InstalledApplication app, CancellationToken token, IProgress<string>? progress = null)
    {
        var installRoot = UninstallAnalysis.InstallRoot(app); if (installRoot is null) { return []; }
        var roots = from hive in (app.EntryId.StartsWith("LocalMachine|", StringComparison.Ordinal) ? new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser } : new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                    from view in (app.EntryId.Contains("|Registry32|", StringComparison.Ordinal) ? new[] { RegistryView.Registry32, RegistryView.Registry64 } : new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    from path in new[] { UninstallRegistry.AppPaths, "Software" }
                    select new DiscoveryNode(hive, view, path);
        var traversal = new Discovery(roots, node => ObserveNode(node, installRoot));
        var found = new List<AppRegistration>(); var gaps = new List<AppRegistration>(); var watch = Stopwatch.StartNew(); using var pacer = new StorageWorkPacer();
        while (!traversal.Complete)
        {
            token.ThrowIfCancellationRequested();
            foreach (var row in traversal.ReadPage(token))
            {
                if (row.DeepKey.Length == 0) { if (gaps.Count < 32) { gaps.Add(row); } }
                else { found.Add(row); }
            }
            progress?.Report($"Đang ghi nhận Registry · {traversal.Visited:N0} khóa đã đọc · {found.Count:N0} giá trị tham chiếu. Chưa thay đổi Windows.");
            if (found.Count >= 448 || traversal.Visited >= 100000 || watch.Elapsed >= TimeSpan.FromSeconds(30))
            { gaps.Add(new("Registry · đạt hạn mức ghi nhận/100.000 khóa/30 giây; còn phạm vi chưa đọc, không nhận là đã sạch", "")); break; }
            pacer.YieldAsync(token).AsTask().GetAwaiter().GetResult();
        }
        // One page can cross the metadata cap. Checkpoint never silently widens.
        if (found.Count > 448) { found = found.Take(448).ToList(); }
        return found.Concat(gaps).ToArray();
    }
    internal static AppRegistration? Reobserve(InstalledApplication app, AppRegistration before, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (before.DeepKey.Length == 0)
        { return UninstallAnalysis.ReadRegistrations(app).FirstOrDefault(row => row.Key == before.Key && row.Executable == before.Executable); }
        var root = UninstallAnalysis.InstallRoot(app);
        if (root is null || !AllowedKey(before.DeepKey) || before.Hive is not (RegistryHive.CurrentUser or RegistryHive.LocalMachine) || before.View is not (RegistryView.Registry32 or RegistryView.Registry64)) { return null; }
        // Recheck exactly the previously observed leaf; never repeat a machine-wide
        // discovery for each selected value, or adopt a newly discovered target.
        var rows = ObserveNode(new(before.Hive, before.View, before.DeepKey), root).Rows;
        token.ThrowIfCancellationRequested();
        return rows.FirstOrDefault(row => row.DeepKey == before.DeepKey && row.ValueName == before.ValueName && row.Key == before.Key && row.Executable == before.Executable);
    }
    internal static bool Eligible(AppRegistration before, AppRegistration? current, UninstallBaseline baseline, bool missing, bool exclusive)
    {
        var root = UninstallAnalysis.InstallRoot(baseline.App);
        return before.DeepKey.Length > 0 && root is not null && AllowedKey(before.DeepKey) &&
            missing && exclusive && baseline.Before is { FileCount: > 0 } && before.Fingerprint.Length == 64 &&
            current is not null && current.Fingerprint == before.Fingerprint && current.RawValue == before.RawValue &&
            before.ValueKind is RegistryValueKind.String or RegistryValueKind.ExpandString &&
            CorrelatedPath(before.RawValue, root) is { } referencedPath && UninstallRegistry.MissingExecutable(referencedPath);
    }
    internal static RegistryKey Open(RegistryHive hive, RegistryView view, string path, bool write)
    {
        if (hive is not (RegistryHive.CurrentUser or RegistryHive.LocalMachine) || view is not (RegistryView.Registry32 or RegistryView.Registry64) || !AllowedKey(path)) { throw new IOException("RegistryScopeRejected"); }
        using var root = RegistryKey.OpenBaseKey(hive, view);
        return root.OpenSubKey(path, write ? RegistryKeyPermissionCheck.ReadWriteSubTree : RegistryKeyPermissionCheck.ReadSubTree, RegistryRights.QueryValues | RegistryRights.EnumerateSubKeys | RegistryRights.ReadPermissions | (write ? RegistryRights.SetValue : 0)) ?? throw new IOException("RegistryKeyMissing");
    }
    internal static void ValidateReceipt(DeepRegistryReceipt receipt)
    {
        if (receipt.Version != 2 || !AllowedKey(receipt.KeyPath) || receipt.Hive is not (RegistryHive.CurrentUser or RegistryHive.LocalMachine) || receipt.View is not (RegistryView.Registry32 or RegistryView.Registry64) || receipt.ValueName.Length > 200 || receipt.Value.Length > 1024 || receipt.Kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString) || receipt.Before.Length != 64 || receipt.After.Length != 64 || UninstallAnalysis.InstallRoot(receipt.App) != receipt.InstallRoot || CorrelatedPath(receipt.Value, receipt.InstallRoot) is null)
        { throw new IOException("RegistryReceiptRejected"); }
        if ((Marker + JsonSerializer.Serialize(receipt)).Length > 2800) { throw new IOException("RegistryBackupLimit"); }
    }
    internal static DeepRegistryReceipt Prepare(AppRegistration target, UninstallBaseline baseline)
    {
        var root = UninstallAnalysis.InstallRoot(baseline.App) ?? throw new IOException("InstallRootRequired");
        using var key = Open(target.Hive, target.View, target.DeepKey, false);
        var value = key.GetValue(target.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        if (value != target.RawValue || key.GetValueKind(target.ValueName) != target.ValueKind || FingerprintWithout(key) != target.Fingerprint || ForeignPath(key, root)) { throw new IOException("RegistryChanged"); }
        var receipt = new DeepRegistryReceipt(2, target.Hive, target.View, target.DeepKey, target.ValueName, value, target.ValueKind, target.Fingerprint, FingerprintWithout(key, target.ValueName), baseline.App, root, DateTimeOffset.UtcNow);
        ValidateReceipt(receipt); return receipt;
    }
    internal static void ValidateDelete(DeepRegistryReceipt receipt)
    {
        ValidateReceipt(receipt);
        if (DateTimeOffset.UtcNow - receipt.At > TimeSpan.FromMinutes(5) || receipt.At > DateTimeOffset.UtcNow.AddSeconds(10)) { throw new IOException("RegistryConsentExpired"); }
        var referencedPath = CorrelatedPath(receipt.Value, receipt.InstallRoot);
        if (referencedPath is null || !UninstallRegistry.MissingExecutable(referencedPath)) { throw new IOException("RegistryReferenceStillExistsOrUnreadable"); }
        var apps = StartupManager.Applications(true);
        if (!UninstallAnalysis.ConfirmedAbsent(receipt.App, apps) || !UninstallAnalysis.Exclusive(receipt.App, apps)) { throw new IOException("ApplicationChanged"); }
    }
    internal static void ChangeCore(RegistryKey key, DeepRegistryReceipt receipt, bool restore)
    {
        ValidateReceipt(receipt);
        var names = key.GetValueNames();
        if (restore)
        {
            if (names.Contains(receipt.ValueName, StringComparer.Ordinal) || FingerprintWithout(key) != receipt.After) { throw new IOException("RegistryChangedAfterCleanup"); }
            key.SetValue(receipt.ValueName, receipt.Value, receipt.Kind);
        }
        else
        {
            if (FingerprintWithout(key) != receipt.Before || key.GetValue(receipt.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string != receipt.Value || ForeignPath(key, receipt.InstallRoot)) { throw new IOException("RegistryChangedBeforeWrite"); }
            key.DeleteValue(receipt.ValueName, true);
        }
        key.Flush();
        if (FingerprintWithout(key) != (restore ? receipt.Before : receipt.After)) { throw new IOException("RegistryPostCheckFailed"); }
    }
    // Advance only an already observed leaf along our verified transition. Never adopt arbitrary current state.
    internal static UninstallBaseline Advance(UninstallBaseline baseline, DeepRegistryReceipt receipt, bool restore)
    {
        if (!UninstallAnalysis.SameEntry(baseline.App, receipt.App)) { return baseline; }
        ValidateReceipt(receipt);
        var expected = restore ? receipt.Before : receipt.After;
        var previous = restore ? receipt.After : receipt.Before;
        var rows = baseline.Registrations.Select(row =>
        {
            if (row.Hive != receipt.Hive || !row.DeepKey.Equals(receipt.KeyPath, StringComparison.OrdinalIgnoreCase) || row.Fingerprint != previous) { return row; }
            using var key = Open(row.Hive, row.View, row.DeepKey, false);
            // CU registry views may alias. Check each view independently instead of guessing a physical mapping.
            if (FingerprintWithout(key) != expected) { return row; }
            return row with { Fingerprint = expected };
        }).ToArray();
        return baseline with { Registrations = rows };
    }
    internal static DeepRegistryReceipt? Recovery(IReadOnlyList<MaintenanceHistoryEntry> history) => Recoveries(history) is { Count: > 0 } rows ? rows[0] : null;
    internal static IReadOnlyList<DeepRegistryReceipt> Recoveries(string ledger) => Recoveries(
        MaintenanceJournal.ReadRecoveryRecords(ledger, "Ứng dụng · Registry nâng cao")
            .Concat(MaintenanceJournal.ReadRecoveryRecords(ledger, "Ứng dụng · khôi phục Registry nâng cao")).ToArray());
    internal static IReadOnlyList<DeepRegistryReceipt> Recoveries(IReadOnlyList<MaintenanceHistoryEntry> history)
    {
        var restored = history.Where(h => h.Action == "Ứng dụng · khôi phục Registry nâng cao" && h.State == "Completed")
            .Select(h => h.Evidence).ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal); var result = new List<DeepRegistryReceipt>();
        foreach (var item in history.OrderByDescending(x => x.At))
        {
            if (item.Action != "Ứng dụng · Registry nâng cao" || restored.Contains(item.Evidence) || !seen.Add(item.Evidence)) { continue; }
            var offset = item.Evidence.IndexOf(Marker, StringComparison.Ordinal); if (offset < 0) { continue; }
            try
            {
                var receipt = JsonSerializer.Deserialize<DeepRegistryReceipt>(item.Evidence[(offset + Marker.Length)..]);
                if (receipt is not null) { ValidateReceipt(receipt); result.Add(receipt); }
            }
            catch (Exception error) when (error is JsonException or IOException or ArgumentException) { }
        }
        return result;
    }
}

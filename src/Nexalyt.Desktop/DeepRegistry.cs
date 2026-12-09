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
    internal static IReadOnlyList<AppRegistration> Discover(InstalledApplication app, CancellationToken token)
    {
        var found = new List<AppRegistration>(); var installRoot = UninstallAnalysis.InstallRoot(app);
        if (installRoot is null) { return found; }
        var watch = Stopwatch.StartNew(); var visited = 0;
        foreach (var hive in app.EntryId.StartsWith("LocalMachine|", StringComparison.Ordinal) ? new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser } : new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            foreach (var view in app.EntryId.Contains("|Registry32|", StringComparison.Ordinal) ? new[] { RegistryView.Registry32, RegistryView.Registry64 } : new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                var stack = new Stack<(string Path, int Depth)>(); stack.Push(("Software", 0)); stack.Push((UninstallRegistry.AppPaths, 0));
                while (stack.TryPop(out var next))
                {
                    token.ThrowIfCancellationRequested();
                    if (++visited > 6000 || watch.Elapsed > TimeSpan.FromSeconds(3) || found.Count >= 200)
                    { found.Add(new($"Registry · {hive} · {view} · đạt giới hạn 6.000 khóa/3 giây/200 ứng viên; nguồn tiếp theo chưa đọc", "")); return found; }
                    try
                    {
                        using var key = root.OpenSubKey(next.Path, false); if (key is null) { continue; }
                        if (key.SubKeyCount > 512 || key.SubKeyCount > 0 && next.Depth >= 4)
                        { found.Add(new($"{hive} · {view} · {next.Path} · chưa quét sâu do giới hạn khóa con/độ sâu", "")); }
                        else if (key.SubKeyCount > 0 && next.Depth < 4)
                        {
                            var children = key.GetSubKeyNames();
                            if (children.Length > 512) { found.Add(new($"{hive} · {view} · {next.Path} · giới hạn 512 khóa con", "")); }
                            foreach (var child in children.Take(512))
                            {
                                var path = next.Path + "\\" + child;
                                if (AllowedKey(path) || path.Equals(UninstallRegistry.AppPaths, StringComparison.OrdinalIgnoreCase)) { stack.Push((path, next.Depth + 1)); }
                            }
                        }
                        if (!AllowedKey(next.Path)) { continue; }
                        if (key.ValueCount > 64) { found.Add(new($"{hive} · {view} · {next.Path} · vượt giới hạn 64 giá trị", "")); continue; }
                        var values = key.GetValueNames(); if (values.Length > 64) { found.Add(new($"{hive} · {view} · {next.Path} · vượt giới hạn giá trị", "")); continue; }
                        foreach (var name in values)
                        {
                            if (key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string raw || CorrelatedPath(raw, installRoot) is not { } correlated) { continue; }
                            string fingerprint = "";
                            try { if (!ForeignPath(key, installRoot)) { fingerprint = FingerprintWithout(key); } }
                            catch (IOException) { }
                            found.Add(new($"{hive} · {view} · {next.Path} · {(name.Length == 0 ? "(Default)" : name)}", correlated, hive, view, Path.GetFileName(next.Path), fingerprint)
                            { DeepKey = next.Path, ValueName = name, RawValue = raw, ValueKind = key.GetValueKind(name) });
                        }
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
                    { if (found.Count < 200) { found.Add(new($"{hive} · {view} · {next.Path} · chưa đọc đủ", "")); } }
                }
            }
        }
        return found;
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

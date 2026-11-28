using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record GpuPreferenceReceipt(int Version, string Path, string FileHash, string Identity, string? Before, string After, int Mode, DateTimeOffset At)
{
    [System.Text.Json.Serialization.JsonIgnore] public string Label => System.IO.Path.GetFileName(Path) + " · " + At.ToLocalTime().ToString("dd/MM HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture);
}
// Per-user Windows preference only, not driver tuning, device assignment or game intervention.
internal static class AppGpuPreferences
{
    internal const string KeyPath = @"Software\Microsoft\DirectX\UserGpuPreferences";
    internal const string ApplyAction = "GPU ứng dụng · áp dụng", RestoreAction = "GPU ứng dụng · khôi phục";
    private const string Marker = "NXGPU1:";
    internal static string SetMode(string? before, int mode)
    {
        if (mode is < 0 or > 2 || before is { Length: > 2048 }) { throw new IOException("GpuPreferenceUnsupported"); }
        var raw = before ?? "";
        if (!Regex.IsMatch(raw, @"\A(?:[A-Za-z][A-Za-z0-9_]*=[A-Za-z0-9_.-]+;)*\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(100))) { throw new IOException("GpuPreferenceFormatUnknown"); }
        var fields = raw.Split(';', StringSplitOptions.RemoveEmptyEntries);
        var gpu = fields.Where(field => field.StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (gpu.Length > 1 || gpu.Length == 1 && gpu[0] is not ("GpuPreference=0" or "GpuPreference=1" or "GpuPreference=2")) { throw new IOException("GpuPreferenceAmbiguous"); }
        var target = "GpuPreference=" + mode.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return gpu.Length == 0 ? raw + target + ";" : string.Join(";", fields.Select(field => field == gpu[0] ? target : field)) + ";";
    }
    private static string AppHash(string path)
    {
        if (path.Length > 1500 || !System.IO.Path.IsPathFullyQualified(path) || path.Length < 4 || path[1..3] != ":\\" || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !System.IO.Path.GetFullPath(path).Equals(path, StringComparison.OrdinalIgnoreCase)) { throw new IOException("GpuLocalExecutableRequired"); }
        for (var item = new FileInfo(path).Directory; item is not null; item = item.Parent) { if ((item.Attributes & FileAttributes.ReparsePoint) != 0) { throw new IOException("GpuLinkedPathRejected"); } }
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) { throw new IOException("GpuLinkedPathRejected"); }
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > 256L * 1024 * 1024) { throw new IOException("GpuExecutableHashBudget"); }
        return Convert.ToHexString(SHA256.HashData(file));
    }
    private static RegistryKey Open(bool write) => Registry.CurrentUser.OpenSubKey(KeyPath, write) ?? throw new IOException("GpuKeyMissing_OpenWindowsGraphicsFirst");
    private static (string Identity, string? Value) Read(RegistryKey key, string name)
    {
        if (key.ValueCount > 1024) { throw new IOException("GpuPreferenceInventoryLimit"); }
        var identity = WindowsTweaks.ReadCore(key, name).Identity;
        if (identity.Length != 64) { throw new IOException("GpuKeyNotTrusted"); }
        if (!key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) { return (identity, null); }
        if (key.GetValueKind(name) != RegistryValueKind.String || key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string value) { throw new IOException("GpuValueKindUnsupported"); }
        _ = SetMode(value, 0); return (identity, value);
    }
    internal static GpuPreferenceReceipt Preview(string path, int mode, RegistryKey? fixture = null)
    {
        WindowsTweaks.NormalAccount(); var hash = AppHash(path); using var key = fixture is null ? Open(false) : null;
        var before = Read(fixture ?? key!, path); var after = SetMode(before.Value, mode);
        if (after == before.Value) { throw new IOException("GpuPreferenceUnchanged"); }
        var receipt = new GpuPreferenceReceipt(1, path, hash, before.Identity, before.Value, after, mode, DateTimeOffset.UtcNow); Validate(receipt); return receipt;
    }
    private static void Validate(GpuPreferenceReceipt receipt)
    {
        if (receipt.Version != 1 || receipt.Path is not { Length: > 3 and <= 1500 } || receipt.Identity is not { Length: 64 } || receipt.FileHash is not { Length: 64 } || receipt.After != SetMode(receipt.Before, receipt.Mode) || receipt.After == receipt.Before || receipt.At > DateTimeOffset.UtcNow.AddSeconds(10) || (Marker + JsonSerializer.Serialize(receipt)).Length > 2800) { throw new IOException("GpuReceiptRejected"); }
    }
    internal static MaintenanceHistoryEntry Change(GpuPreferenceReceipt receipt, bool restore, string? root = null, RegistryKey? fixture = null)
    {
        WindowsTweaks.NormalAccount(); Validate(receipt);
        if (!restore && DateTimeOffset.UtcNow - receipt.At > TimeSpan.FromMinutes(5)) { throw new IOException("GpuPreviewExpired"); }
        using var journal = new MaintenanceJournal(root ?? MaintenanceJournal.DefaultRoot, Guid.NewGuid(), restore ? RestoreAction : ApplyAction, StartupManager.Hash(JsonSerializer.Serialize(receipt)));
        using var key = fixture is null ? Open(true) : null; var target = fixture ?? key!;
        var current = Read(target, receipt.Path);
        if (AppHash(receipt.Path) != receipt.FileHash || current.Identity != receipt.Identity || current.Value != (restore ? receipt.After : receipt.Before)) { throw new IOException("GpuStateChanged"); }
        var evidence = Marker + JsonSerializer.Serialize(receipt);
        journal.Append("Authorized", evidence); journal.Append("Started", evidence);
        try
        {
            var value = restore ? receipt.Before : receipt.After;
            if (value is null) { target.DeleteValue(receipt.Path, true); } else { target.SetValue(receipt.Path, value, RegistryValueKind.String); }
            target.Flush(); var after = Read(target, receipt.Path);
            if (after.Identity != receipt.Identity || after.Value != value) { throw new IOException("GpuReadbackUnverified"); }
            journal.Append("Completed", evidence);
            return new(DateTimeOffset.UtcNow, restore ? RestoreAction : ApplyAction, "Completed", "Đã đọc lại lựa chọn GPU khớp. Cần mở lại ứng dụng và kiểm tra GPU thực tế; không bảo đảm FPS.");
        }
        catch { journal.Append("RecoveryRequired", evidence); throw; }
    }
    internal static IReadOnlyList<GpuPreferenceReceipt> Pending(string root)
    {
        var restored = MaintenanceJournal.ReadRecords(root, RestoreAction).Where(row => row.State == "Completed").Select(row => row.Evidence).ToHashSet(StringComparer.Ordinal);
        return MaintenanceJournal.ReadRecords(root, ApplyAction).Where(row => row.State is "Started" or "Completed" or "RecoveryRequired" && row.Evidence.StartsWith(Marker, StringComparison.Ordinal) && !restored.Contains(row.Evidence)).Select(row => row.Evidence).Distinct(StringComparer.Ordinal).Select(text => JsonSerializer.Deserialize<GpuPreferenceReceipt>(text[Marker.Length..]) ?? throw new IOException("GpuHistoryInvalid")).Where(receipt => { Validate(receipt); return true; }).ToArray();
    }
}

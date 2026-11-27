using System.ComponentModel;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed class RegistryResidue(AppRegistration registration, bool eligible, string reason) : INotifyPropertyChanged
{
    private bool _selected;
    public event PropertyChangedEventHandler? PropertyChanged;
    internal AppRegistration Registration { get; } = registration;
    public string Key => Registration.Key;
    public bool Eligible { get; } = eligible;
    public string Reason { get; } = reason;
    public bool Selected { get => _selected; set { var selected = value && Eligible; if (_selected == selected) { return; } _selected = selected; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
}
internal sealed record RegistryUndo(string Name, RegistryView View, string Value, RegistryValueKind Kind, string Before, string After)
{ public DeepRegistryReceipt? Deep { get; init; } }
// Fixed HKCU App Paths default-value maintenance only. No key/subtree deletion, HKLM writes or arbitrary value target.
internal static class UninstallRegistry
{
    internal const string AppPaths = @"Software\Microsoft\Windows\CurrentVersion\App Paths";
    private const string Marker = "NXAPPREG1:";
    internal static string Fingerprint(RegistryKey key, bool omitDefault = false)
    {
        var names = key.GetValueNames(); if (names.Length > 64 || key.SubKeyCount != 0) { throw new IOException("RegistryScopeTooLarge"); }
        var rows = new List<string>(); var length = 0;
        foreach (var name in names.Order(StringComparer.Ordinal))
        {
            if (omitDefault && name.Length == 0) { continue; }
            var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) ?? throw new IOException("RegistryValueMissing");
            var text = JsonSerializer.Serialize(value, value.GetType()); length += text.Length;
            if (length > 16384) { throw new IOException("RegistryValueTooLarge"); }
            rows.Add(name + "|" + key.GetValueKind(name) + "|" + text);
        }
        return StartupManager.Hash(string.Join('\n', rows));
    }
    internal static bool MissingExecutable(string path)
    {
        try
        {
            for (var parent = new DirectoryInfo(Path.GetDirectoryName(path)!); parent is not null; parent = parent.Parent)
            { if (parent.Exists && (parent.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) { return false; } }
            _ = File.GetAttributes(path); return false;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }
    internal static bool ValidName(string name) => name.Length is > 4 and < 256 && Path.GetFileName(name) == name && name.IndexOfAny(['\\', '/', ':']) < 0 && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    internal static MaintenanceHistoryEntry Apply(AppRegistration target)
    {
        if (target.Hive != RegistryHive.CurrentUser || !ValidName(target.Name) || target.Fingerprint.Length != 64 || !MissingExecutable(target.Executable)) { throw new IOException("RegistryTargetRejected"); }
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, target.View);
        return ApplyCore(root, AppPaths, target, MaintenanceJournal.DefaultRoot);
    }
    // Tests pass only a newly created isolated key tree and protected temporary journal directory.
    internal static MaintenanceHistoryEntry ApplyCore(RegistryKey root, string basePath, AppRegistration target, string journalRoot)
    {
        if (!ValidName(target.Name) || !MissingExecutable(target.Executable)) { throw new IOException("RegistryTargetRejected"); }
        using var key = root.OpenSubKey(basePath + "\\" + target.Name, true) ?? throw new IOException("RegistryEntryMissing");
        var raw = key.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        var kind = key.GetValueKind("");
        if (raw is null || raw.Length > 4096 || kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString) || UninstallAnalysis.IconExecutable(raw) != target.Executable || Fingerprint(key) != target.Fingerprint) { throw new IOException("RegistryChanged"); }
        var receipt = new RegistryUndo(target.Name, target.View, raw, kind, target.Fingerprint, Fingerprint(key, true));
        var evidence = Marker + JsonSerializer.Serialize(receipt);
        using var journal = new MaintenanceJournal(journalRoot, Guid.NewGuid(), "Ứng dụng · dọn đăng ký App Paths", StartupManager.Hash(evidence));
        journal.Append("Authorized", evidence); journal.Append("Started", evidence);
        if (Fingerprint(key) != receipt.Before) { throw new IOException("RegistryChangedBeforeWrite"); }
        try
        {
            key.DeleteValue("", true); key.Flush();
            if (Fingerprint(key) != receipt.After) { throw new IOException("RegistryPostCheckFailed"); }
            journal.Append("Completed", evidence); return new(DateTimeOffset.UtcNow, "Ứng dụng · App Paths", "Completed", "Đã xóa đúng giá trị mặc định và đọc lại; giữ nguyên khóa và giá trị khác. " + evidence);
        }
        catch { journal.Append("RecoveryRequired", evidence); throw; }
    }
    internal static RegistryUndo? RestoreReceipt(IReadOnlyList<MaintenanceHistoryEntry> history)
    {
        foreach (var entry in history.OrderByDescending(e => e.At))
        {
            var offset = entry.Evidence.IndexOf(Marker, StringComparison.Ordinal); if (offset < 0 || entry.Action != "Ứng dụng · dọn đăng ký App Paths" || entry.State != "Completed") { continue; }
            try { var receipt = JsonSerializer.Deserialize<RegistryUndo>(entry.Evidence[(offset + Marker.Length)..]); if (receipt is not null && ValidName(receipt.Name)) { return receipt; } }
            catch (JsonException) { }
        }
        return null;
    }
    internal static MaintenanceHistoryEntry Restore(RegistryUndo receipt)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, receipt.View);
        return RestoreCore(root, AppPaths, receipt, MaintenanceJournal.DefaultRoot);
    }
    internal static MaintenanceHistoryEntry RestoreCore(RegistryKey root, string basePath, RegistryUndo receipt, string journalRoot)
    {
        if (!ValidName(receipt.Name) || receipt.Value.Length > 4096 || receipt.Kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString)) { throw new IOException("RegistryReceiptRejected"); }
        using var key = root.OpenSubKey(basePath + "\\" + receipt.Name, true) ?? throw new IOException("RegistryKeyChanged");
        if (key.GetValueNames().Contains("", StringComparer.Ordinal) || Fingerprint(key) != receipt.After) { throw new IOException("RegistryChangedAfterCleanup"); }
        var evidence = Marker + JsonSerializer.Serialize(receipt);
        using var journal = new MaintenanceJournal(journalRoot, Guid.NewGuid(), "Ứng dụng · khôi phục App Paths", StartupManager.Hash(evidence));
        journal.Append("Authorized", evidence); journal.Append("Started", evidence);
        try
        {
            key.SetValue("", receipt.Value, receipt.Kind); key.Flush();
            if (Fingerprint(key) != receipt.Before) { throw new IOException("RegistryRestorePostCheckFailed"); }
            journal.Append("Completed", evidence); return new(DateTimeOffset.UtcNow, "Ứng dụng · khôi phục App Paths", "Completed", "Đã khôi phục đúng giá trị đã lưu và đọc lại. " + evidence);
        }
        catch { journal.Append("RecoveryRequired", evidence); throw; }
    }
}

using System.IO;
using System.Text.Json;

namespace Nexalyt.Desktop;

internal sealed record ServiceProfileEntry(string Name, string Definition, string Operation, uint Target)
{
    public string Label => Name + " · " + (Operation == "Stop" ? "Dừng tạm" : ServiceCatalog.Mode(Target));
}
internal sealed record ServiceProfileSettings(int Version, long Sequence, string Profile, ServiceProfileEntry[] Entries);
internal sealed record ServiceProfilePreview(string Profile, ServiceProfileSettings Settings, ServiceReceipt[] Receipts, string Summary);
// Named user-selected plans over the existing selected-service executor, not an automatic disable list.
internal static class ServiceProfilePlans
{
    internal static bool Known(string profile) => profile is "Cân bằng" or "Gaming";
    private static string Action(string profile) => "Services · Profile · " + profile;
    internal static void Validate(ServiceProfileSettings settings)
    {
        if (settings is null || settings.Entries is null || settings.Entries.Any(e => e is null || e.Name is null || e.Definition is null || e.Operation is null) || settings.Version != 1 || settings.Sequence < 0 || !Known(settings.Profile) || settings.Entries.Length > 12 ||
            settings.Entries.Select(e => e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != settings.Entries.Length ||
            settings.Entries.Any(e => !ServiceCatalog.ValidName(e.Name) || e.Definition.Length != 64 || !e.Definition.All(char.IsAsciiHexDigit) ||
                e.Operation is not ("Configure" or "Stop") || e.Target is < 2 or > 4) || JsonSerializer.Serialize(settings).Length > 2800)
        { throw new IOException("Profile không hợp lệ hoặc quá lớn; tối đa 12 dịch vụ trong một profile."); }
    }
    internal static ServiceProfileSettings Load(string root, string profile)
    {
        var settings = Rows(root, profile);
        if (settings.Length == 0) { return new(1, 0, profile, []); }
        var newest = settings.OrderByDescending(s => s.Settings.Sequence).First();
        if (newest.Row.State != "Completed" || settings.Count(s => s.Settings.Sequence == newest.Settings.Sequence) != 1) { throw new IOException("ProfileSaveUnverified"); }
        return newest.Settings;
    }
    private static (MaintenanceHistoryEntry Row, ServiceProfileSettings Settings)[] Rows(string root, string profile)
    {
        if (!Known(profile)) { throw new IOException("ProfileUnknown"); }
        var rows = MaintenanceJournal.ReadAction(root, Action(profile)).Select(r => (Row: r, Settings: JsonSerializer.Deserialize<ServiceProfileSettings>(r.Evidence) ?? throw new IOException("ProfileInvalid"))).ToArray();
        foreach (var row in rows) { Validate(row.Settings); if (row.Settings.Profile != profile) { throw new IOException("ProfileMismatch"); } }
        return rows;
    }
    internal static ServiceProfileSettings Save(string root, string profile, ServiceProfileEntry[] entries)
    {
        using var journal = new MaintenanceJournal(root, Guid.NewGuid(), Action(profile), StartupManager.Hash(JsonSerializer.Serialize(entries)));
        var previous = Rows(root, profile);
        var settings = new ServiceProfileSettings(1, checked(previous.Length == 0 ? 1 : previous.Max(r => r.Settings.Sequence) + 1), profile, entries); Validate(settings);
        var text = JsonSerializer.Serialize(settings); journal.Append("Authorized", text); journal.Append("Completed", text); return settings;
    }
    internal static ServiceProfilePreview Build(ServiceProfileSettings settings, IReadOnlyList<ServiceItem> current)
    {
        Validate(settings); var run = Guid.NewGuid().ToString("N"); var pending = new List<(ServiceProfileEntry Entry, ServiceItem Item)>(); var summary = new List<string>();
        foreach (var entry in settings.Entries)
        {
            var item = current.SingleOrDefault(s => s.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase));
            if (item is null || !item.CanChange || item.Fingerprint != entry.Definition) { throw new IOException("Định danh/quyền/cấu hình đã đổi: " + entry.Name + ". Đọc và chọn lại trước khi áp dụng."); }
            if (entry.Operation == "Stop" ? item.State == 1 : item.Start == entry.Target) { summary.Add(entry.Name + ": giữ nguyên, không cần thay đổi."); continue; }
            if (entry.Operation == "Stop" && (item.Controls & 1) == 0) { throw new IOException(entry.Name + ": dịch vụ không nhận Stop."); }
            pending.Add((entry, item));
        }
        var receipts = new List<ServiceReceipt>();
        while (pending.Count > 0)
        {
            // Only order explicitly selected stops. Never add a dependent service to the plan.
            var index = pending.FindIndex(p => p.Entry.Operation != "Stop" || !p.Item.Dependents.Split("; ", StringSplitOptions.RemoveEmptyEntries).Any(d => pending.Any(x => x.Entry.Operation == "Stop" && x.Item.Name.Equals(d, StringComparison.OrdinalIgnoreCase))));
            if (index < 0) { throw new IOException("Phụ thuộc vòng/không xác minh; không áp dụng profile."); }
            var next = pending[index]; pending.RemoveAt(index);
            if (next.Entry.Operation == "Stop")
            {
                foreach (var dependent in next.Item.Dependents.Split("; ", StringSplitOptions.RemoveEmptyEntries))
                {
                    var state = current.SingleOrDefault(s => s.Name.Equals(dependent, StringComparison.OrdinalIgnoreCase));
                    if (!receipts.Any(r => r.Operation == "Stop" && r.Before.Name.Equals(dependent, StringComparison.OrdinalIgnoreCase)) && state?.State != 1)
                    { throw new IOException(next.Item.Name + ": còn dịch vụ phụ thuộc đang chạy/chưa đọc: " + dependent + ". Không tự dừng mục ngoài profile."); }
                }
            }
            var receipt = new ServiceReceipt(1, next.Item, next.Entry.Operation == "Stop" ? 1u : next.Entry.Target, DateTimeOffset.UtcNow)
            { Operation = next.Entry.Operation, ProfileName = settings.Profile, ProfileRun = run, ProfileStep = receipts.Count };
            ServiceCatalog.Validate(receipt); receipts.Add(receipt); summary.Add(receipt.Label);
        }
        return new(settings.Profile, settings, receipts.ToArray(), string.Join("\n", summary));
    }
}

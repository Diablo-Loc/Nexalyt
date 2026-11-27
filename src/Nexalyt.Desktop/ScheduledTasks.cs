using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Nexalyt.Desktop;

internal sealed record ScheduledItem(string Path, string Name, bool Enabled, int State, string Principal, string Actions, string Definition, bool CanToggle, string Note, string LastRun, string NextRun, int LastResult) { public string TriggerSummary { get; init; } = ""; }
internal sealed record TaskReceipt(int Version, string Path, bool Before, string Definition, DateTimeOffset At)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => $"{Path} · {(Before ? "Bật → Tắt" : "Tắt → Bật")} · {At.ToLocalTime():dd/MM HH:mm:ss}";
}
// Local Task Scheduler COM; only IRegisteredTask.Enabled is mutated. No Run/Stop/Register/Delete/XML rewrite.
internal static class ScheduledTasks
{
    internal const string Action = "Scheduled Tasks · bật/tắt";
    internal const string RestoreAction = "Scheduled Tasks · khôi phục";
    private const string Marker = "NXTASK1:";
    internal static void Release(object? value) { if (value is not null && Marshal.IsComObject(value)) { Marshal.FinalReleaseComObject(value); } }
    internal static object Connect()
    {
        var type = Type.GetTypeFromCLSID(new Guid("0F87369F-A4E5-4CFC-BD3E-73E6154572DD"), true)!;
        var obj = Activator.CreateInstance(type) ?? throw new IOException("TaskSchedulerUnavailable");
        try { ((dynamic)obj).Connect(); return obj; } catch { Release(obj); throw; }
    }
    internal static bool ValidPath(string path) => path.Length is > 1 and <= 500 && path[0] == '\\' && !path.EndsWith('\\') && path[1..].Split('\\').All(s => s.Length > 0 && s is not ("." or "..") && !s.Any(char.IsControl));
    internal static (string Hash, string Principal, string Actions, bool Supported, string Note, string Triggers) InspectXml(string xml, string path, string userSid, string userName, Func<string, string>? publisher = null)
    {
        if (!ValidPath(path) || xml.Length > 131072) { throw new IOException("TaskDefinitionLimit"); }
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 131072 });
        var doc = XDocument.Load(reader); var ns = (XNamespace)"http://schemas.microsoft.com/windows/2004/02/mit/task";
        if (doc.Root?.Name != ns + "Task") { throw new IOException("TaskSchemaRejected"); }
        var principals = doc.Root.Element(ns + "Principals")?.Elements(ns + "Principal").ToArray() ?? [];
        var principal = principals.Length == 1 ? principals[0].Element(ns + "UserId")?.Value ?? "" : "";
        var logon = principals.Length == 1 ? principals[0].Element(ns + "LogonType")?.Value : null;
        var level = principals.Length == 1 ? principals[0].Element(ns + "RunLevel")?.Value : null;
        var settings = doc.Root.Element(ns + "Settings") ?? throw new IOException("TaskSettingsMissing");
        var enabled = settings.Elements(ns + "Enabled").ToArray(); if (enabled.Length > 1 || enabled.Length == 1 && enabled[0].Value is not ("true" or "false")) { throw new IOException("TaskEnabledUnknown"); }
        if (enabled.Length == 1) { enabled[0].Remove(); } // Windows omits default Enabled=true. Exclude this property only; COM supplies actual state.
        settings.Nodes().OfType<XText>().Where(t => string.IsNullOrWhiteSpace(t.Value)).Remove();
        foreach (var element in doc.Descendants().Where(e => e.HasElements)) { element.Nodes().OfType<XText>().Where(t => string.IsNullOrWhiteSpace(t.Value)).Remove(); } // Ignore indentation between elements, preserve all leaf text including arguments.
        settings.ReplaceWith(new XElement(settings.Name, settings.Attributes(), settings.Nodes())); // Canonical empty Settings after Enabled removal.
        var actions = doc.Root.Element(ns + "Actions")?.Elements().ToArray() ?? [];
        var safe = (principal.Equals(userSid, StringComparison.OrdinalIgnoreCase) || principal.Equals(userName, StringComparison.OrdinalIgnoreCase)) && logon == "InteractiveToken" && level is null or "LeastPrivilege" && actions.Length is > 0 and <= 8 && !path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase);
        var names = new List<string>();
        foreach (var action in actions)
        {
            var command = action.Element(ns + "Command")?.Value ?? ""; var args = action.Element(ns + "Arguments")?.Value ?? "";
            if (command.Length > 1500 || args.Length > 1500) { throw new IOException("TaskActionLimit"); }
            names.Add(command + (args.Length == 0 ? "" : " " + args));
            var quoted = "\"" + Environment.ExpandEnvironmentVariables(command) + "\"";
            if (action.Name != ns + "Exec" || StartupManager.Protected(path, quoted, (publisher ?? StartupManager.Publisher)(quoted))) { safe = false; }
        }
        var triggerRows = doc.Root.Element(ns + "Triggers")?.Elements().Select(t => t.Name.LocalName + (t.Element(ns + "StartBoundary") is { } at ? " · " + at.Value : "")).Take(32).ToArray() ?? [];
        var triggerSummary = triggerRows.Length == 0 ? "Chỉ theo yêu cầu · không có trigger trong định nghĩa" : string.Join("; ", triggerRows);
        return (StartupManager.Hash(doc.Root.ToString(SaveOptions.DisableFormatting)), principal, string.Join("\n", names), safe, safe ? "Có thể bật/tắt sau xác nhận; giữ nguyên action/trigger/quyền. Không tự chạy tác vụ." : "Chỉ xem: Windows/bảo mật, quyền cao, tài khoản khác hoặc action chưa được hỗ trợ.", triggerSummary);
    }
    private static string Time(dynamic value) { var time = (DateTime)value; return time.Year < 2000 ? "—" : time.ToString("dd/MM HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture); }
    internal static ScheduledItem Snapshot(dynamic task)
    {
        using var user = WindowsIdentity.GetCurrent(); var path = (string)task.Path;
        var state = (int)task.State;
        try
        {
            var info = InspectXml((string)task.Xml, path, user.User!.Value, user.Name);
            return new(path, (string)task.Name, (bool)task.Enabled, state, info.Principal, info.Actions, info.Hash, info.Supported && state is not (2 or 4), info.Note + (state is 2 or 4 ? " Đang chạy/chờ; chưa cho đổi." : ""), Time(task.LastRunTime), Time(task.NextRunTime), (int)task.LastTaskResult) { TriggerSummary = info.Triggers };
        }
        catch (Exception e) when (e is IOException or XmlException)
        { return new(path, (string)task.Name, (bool)task.Enabled, state, "Chưa đọc đủ", "Xem định nghĩa trong Windows", "", false, "Định nghĩa ngoài phạm vi hỗ trợ; chỉ xem metadata, không thay đổi.", Time(task.LastRunTime), Time(task.NextRunTime), (int)task.LastTaskResult); }
    }
    internal static IReadOnlyList<ScheduledItem> Read(CancellationToken token)
    {
        var result = new List<ScheduledItem>(); var watch = Stopwatch.StartNew(); object? scheduler = null;
        try
        {
            scheduler = Connect(); var stack = new Stack<(string Path, int Depth)>(); stack.Push(("\\", 0));
            while (stack.TryPop(out var next))
            {
                token.ThrowIfCancellationRequested(); if (watch.Elapsed > TimeSpan.FromSeconds(8) || result.Count >= 1000) { result.Add(Gap(next.Path, "Đạt ngân sách 8 giây/1.000 tác vụ; chưa đọc toàn bộ.")); break; }
                object? folder = null, tasks = null, children = null;
                try
                {
                    folder = ((dynamic)scheduler).GetFolder(next.Path); tasks = ((dynamic)folder).GetTasks(1);
                    var count = (int)((dynamic)tasks).Count;
                    for (var i = 1; i <= count; i++)
                    {
                        token.ThrowIfCancellationRequested(); if (result.Count >= 1000 || watch.Elapsed > TimeSpan.FromSeconds(8)) { result.Add(Gap(next.Path, "Kết quả một phần do giới hạn kiểm kê.")); return result; }
                        object? task = null; try { task = ((dynamic)tasks).Item(i); result.Add(Snapshot(task)); }
                        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or XmlException) { result.Add(Gap(next.Path, "Một tác vụ không đọc đủ metadata; không sửa.")); }
                        finally { Release(task); }
                    }
                    children = ((dynamic)folder).GetFolders(0);
                    for (var i = 1; i <= (int)((dynamic)children).Count; i++)
                    {
                        object? child = null;
                        try { child = ((dynamic)children).Item(i); if (next.Depth < 8 && stack.Count < 256) { stack.Push(((string)((dynamic)child).Path, next.Depth + 1)); } else { result.Add(Gap(next.Path, "Giới hạn độ sâu/thư mục; nguồn chưa đọc.")); } }
                        finally { Release(child); }
                    }
                }
                catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException) { result.Add(Gap(next.Path, "Thiếu quyền hoặc nguồn không khả dụng; giữ nguyên.")); }
                finally { Release(children); Release(tasks); Release(folder); }
            }
        }
        finally { Release(scheduler); }
        return result;
    }
    private static ScheduledItem Gap(string path, string note) => new(path, "Nguồn chưa đọc đủ", false, 0, "", "", "", false, note, "—", "—", 0);
    internal static string Evidence(TaskReceipt receipt) => Marker + JsonSerializer.Serialize(receipt);
    internal static void Validate(TaskReceipt receipt)
    {
        if (receipt.Version != 1 || !ValidPath(receipt.Path) || receipt.Path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase) || receipt.Definition.Length != 64 || !receipt.Definition.All(char.IsAsciiHexDigit) || receipt.At > DateTimeOffset.UtcNow.AddSeconds(10)) { throw new IOException("TaskReceiptRejected"); }
    }
    internal static void Match(ScheduledItem item, TaskReceipt receipt, bool restore)
    {
        Validate(receipt);
        if (!item.CanToggle || item.Path != receipt.Path || item.Definition != receipt.Definition || item.Enabled != (restore ? !receipt.Before : receipt.Before) || !restore && DateTimeOffset.UtcNow - receipt.At > TimeSpan.FromMinutes(5)) { throw new IOException("TaskStateChanged"); }
    }
    internal static MaintenanceHistoryEntry Change(TaskReceipt receipt, bool restore, string? ledger = null)
    {
        Validate(receipt); object? scheduler = null, folder = null, task = null;
        var evidence = Evidence(receipt);
        using var journal = new MaintenanceJournal(ledger ?? MaintenanceJournal.DefaultRoot, Guid.NewGuid(), restore ? RestoreAction : Action, StartupManager.Hash(evidence));
        try
        {
            scheduler = Connect(); folder = ((dynamic)scheduler).GetFolder("\\"); task = ((dynamic)folder).GetTask(receipt.Path);
            Match(Snapshot(task), receipt, restore); journal.Append("Authorized", evidence); journal.Append("Started", evidence);
            Match(Snapshot(task), receipt, restore); ((dynamic)task).Enabled = restore ? receipt.Before : !receipt.Before;
            var after = Snapshot(task); if (after.Definition != receipt.Definition || after.Enabled != (restore ? receipt.Before : !receipt.Before)) { throw new IOException("TaskReadbackMismatch"); }
            journal.Append("Completed", evidence); return new(DateTimeOffset.UtcNow, restore ? RestoreAction : Action, "Completed", "Đã đọc lại trạng thái khớp. Giữ nguyên action/trigger; không chạy tác vụ. " + receipt.Path);
        }
        catch { journal.Append("RecoveryRequired", evidence); throw; }
        finally { Release(task); Release(folder); Release(scheduler); }
    }
    internal static IReadOnlyList<TaskReceipt> Pending(string ledger)
    {
        var done = MaintenanceJournal.ReadRecords(ledger, RestoreAction).Where(r => r.State == "Completed").Select(r => r.Evidence).ToHashSet(StringComparer.Ordinal);
        var result = new List<TaskReceipt>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in MaintenanceJournal.ReadRecords(ledger, Action))
        {
            if (row.State is not ("Started" or "Completed" or "RecoveryRequired") || !row.Evidence.StartsWith(Marker, StringComparison.Ordinal) || done.Contains(row.Evidence) || !seen.Add(row.Evidence)) { continue; }
            try { var r = JsonSerializer.Deserialize<TaskReceipt>(row.Evidence[Marker.Length..]); if (r is not null) { Validate(r); result.Add(r); } } catch (Exception e) when (e is IOException or JsonException) { }
        }
        return result;
    }
}

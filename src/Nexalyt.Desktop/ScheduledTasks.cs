using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Nexalyt.Desktop;

internal sealed record ScheduledItem(string Path, string Name, bool Enabled, int State, string Principal, string Actions, string Definition, bool CanToggle, string Note, string LastRun, string NextRun, int LastResult)
{
    public string TriggerSummary { get; init; } = "";
    public bool RequiresAdministrator { get; init; }
    public string Capability => CanToggle ? RequiresAdministrator ? "Cần quản trị" : "Theo quyền Windows" : Definition.Length == 0 ? "Chưa đọc đủ" : "Giữ nguyên · xem lý do";
    public string ToggleLabel => Enabled ? "Tắt tác vụ…" : "Bật tác vụ…";
    public LocalAdministrationAdvice Advice => Definition.Length == 0 ? LocalAdministrationAdvice.Unknown with { Reason = Note } : !CanToggle ? new("Giữ nguyên", "Được bảo vệ / ngoài phạm vi", "#91B5E8", Note) : !Enabled ? new("Đang tắt", "Cần xem nhu cầu", "#8EA4B8", "Chưa có bằng chứng cần bật lại. Tắt không hoàn tác công việc đã chạy.") : LocalAdministrationAdvice.Unknown with { Reason = "Xem lịch, ứng dụng sở hữu và nhu cầu trước khi tắt. Mã kết quả lần trước không đủ để kết luận tác vụ có hại." };
}
internal sealed record TaskReceipt(int Version, string Path, bool Before, string Definition, DateTimeOffset At)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequiresAdministrator { get; init; }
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
    internal static (string Hash, string Principal, string Actions, bool Supported, string Note, string Triggers) InspectXml(string xml, string path, string userSid, string userName, Func<string, string>? publisher = null, bool allowAdministrative = false)
    {
        if (!ValidPath(path) || xml.Length > 131072) { throw new IOException("TaskDefinitionLimit"); }
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 131072 });
        var doc = XDocument.Load(reader); var ns = (XNamespace)"http://schemas.microsoft.com/windows/2004/02/mit/task";
        if (doc.Root?.Name != ns + "Task") { throw new IOException("TaskSchemaRejected"); }
        var principals = doc.Root.Element(ns + "Principals")?.Elements(ns + "Principal").ToArray() ?? [];
        if (principals.Length == 1 && (principals[0].Elements(ns + "UserId").Count() > 1 || principals[0].Elements(ns + "GroupId").Count() > 1)) { throw new IOException("TaskPrincipalAmbiguous"); }
        var group = principals.Length == 1 ? principals[0].Element(ns + "GroupId")?.Value ?? "" : "";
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
        if (principal.Length > 0 && group.Length > 0) { throw new IOException("TaskPrincipalAmbiguous"); }
        var own = group.Length == 0 && (principal.Equals(userSid, StringComparison.OrdinalIgnoreCase) || principal.Equals(userName, StringComparison.OrdinalIgnoreCase));
        var usersGroup = allowAdministrative && principal.Length == 0 && group == "S-1-5-32-545" && logon is null or "Group" && level is null or "LeastPrivilege" or "HighestAvailable";
        var safe = (usersGroup || own && logon == "InteractiveToken" && (level is null or "LeastPrivilege" || allowAdministrative && level == "HighestAvailable") || allowAdministrative && principal == "S-1-5-18" && logon == "ServiceAccount" && level is null or "LeastPrivilege" or "HighestAvailable") && actions.Length is > 0 and <= 8 && !path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase);
        var names = new List<string>();
        foreach (var action in actions)
        {
            var command = action.Element(ns + "Command")?.Value ?? ""; var args = action.Element(ns + "Arguments")?.Value ?? "";
            if (command.Length > 1500 || args.Length > 1500) { throw new IOException("TaskActionLimit"); }
            names.Add(command + (args.Length == 0 ? "" : " " + args));
            var quoted = ExecutableCommand(command);
            if (action.Name != ns + "Exec" || StartupManager.Protected(path, quoted, (publisher ?? StartupManager.Publisher)(quoted))) { safe = false; }
        }
        var triggerRows = doc.Root.Element(ns + "Triggers")?.Elements().Select(t => t.Name.LocalName + (t.Element(ns + "StartBoundary") is { } at ? " · " + at.Value : "")).Take(32).ToArray() ?? [];
        var triggerSummary = triggerRows.Length == 0 ? "Chỉ theo yêu cầu · không có trigger trong định nghĩa" : string.Join("; ", triggerRows);
        return (StartupManager.Hash(doc.Root.ToString(SaveOptions.DisableFormatting)), group.Length > 0 ? "Nhóm: " + group : principal, string.Join("\n", names), safe, safe ? "Có thể bật/tắt sau xác nhận; giữ nguyên action/trigger/quyền. Không tự chạy tác vụ." : "Giữ nguyên: Windows/bảo mật, tài khoản/nhóm ngoài phạm vi hoặc lệnh chưa đủ bằng chứng.", triggerSummary);
    }
    internal static string ExecutableCommand(string command)
    {
        var expanded = Environment.ExpandEnvironmentVariables(command);
        if (expanded.Any(char.IsControl)) { return ""; }
        var path = expanded.Trim();
        if (path.Length >= 2 && path[0] == '"' && path[^1] == '"') { path = path[1..^1]; }
        if (path.Length == 0 || path.Contains('"') || path.Any(char.IsControl) || !System.IO.Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { return ""; }
        return "\"" + path + "\"";
    }
    private static string Time(dynamic value) { var time = (DateTime)value; return time.Year < 2000 ? "—" : time.ToString("dd/MM HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture); }
    internal static ScheduledItem Snapshot(dynamic task, bool allowAdministrative = true)
    {
        using var user = WindowsIdentity.GetCurrent(); var path = (string)task.Path;
        var state = (int)task.State;
        try
        {
            var xml = (string)task.Xml;
            var info = InspectXml(xml, path, user.User!.Value, user.Name, allowAdministrative: allowAdministrative);
            var ordinary = InspectXml(xml, path, user.User!.Value, user.Name).Supported;
            var administrative = info.Supported && !ordinary;
            if (administrative) { ValidateTaskSecurity((string)task.GetSecurityDescriptor(5), user.User!.Value); }
            return new(path, (string)task.Name, (bool)task.Enabled, state, info.Principal, info.Actions, info.Hash, info.Supported && state is 1 or 3, info.Note + (state is not (1 or 3) ? " Đang chạy/chờ hoặc trạng thái chưa rõ; tải lại trước khi đổi." : "") + (administrative ? " Cần xác nhận quản trị, giữ nguyên tài khoản/quyền/lịch." : ""), Time(task.LastRunTime), Time(task.NextRunTime), (int)task.LastTaskResult) { TriggerSummary = info.Triggers, RequiresAdministrator = administrative };
        }
        catch (Exception e) when (e is IOException or XmlException or ArgumentException)
        { return new(path, (string)task.Name, (bool)task.Enabled, state, "Chưa đọc đủ", "Xem định nghĩa trong Windows", "", false, "Định nghĩa ngoài phạm vi hỗ trợ; chỉ xem metadata, không thay đổi.", Time(task.LastRunTime), Time(task.NextRunTime), (int)task.LastTaskResult); }
    }
    internal static void ValidateTaskSecurity(string sddl, string user)
    {
        var acl = new System.Security.AccessControl.RawSecurityDescriptor(sddl);
        var trusted = new[] { user, "S-1-5-18", "S-1-5-32-544" };
        if (acl.Owner is null || !trusted.Contains(acl.Owner.Value) || acl.DiscretionaryAcl is null) { throw new IOException("TaskSecurityUnverified"); }
        foreach (var entry in acl.DiscretionaryAcl)
        {
            if (entry is not System.Security.AccessControl.CommonAce ace || ace.IsCallback) { throw new IOException("TaskSecurityUnsupported"); }
            if (ace.AceQualifier == System.Security.AccessControl.AceQualifier.AccessAllowed && ((uint)ace.AccessMask & 0x500D0116u) != 0 && !trusted.Contains(ace.SecurityIdentifier.Value)) { throw new IOException("TaskUntrustedWriter"); }
        }
    }
    private sealed record FolderPosition(string Path, int Offset, int Depth, bool ChildrenRead, int ChildOffset = 0);
    internal static IReadOnlyList<ScheduledItem> Read(CancellationToken token)
    {
        var page = ReadPage(token);
        return page.Complete ? page.Items : [.. page.Items, Gap("\\", "Kết quả một phần · dùng quét tiếp để đọc phần còn lại.")];
    }
    internal static AdministrationPage<ScheduledItem> ReadPage(CancellationToken token, string? cursor = null)
        => ReadPageCore(cursor, Connect, task => Snapshot((dynamic)task), 1000, () => false, token);
    internal static AdministrationPage<ScheduledItem> ReadPageCore(string? cursor, Func<object> connect, Func<object, ScheduledItem> snapshot, int maximumItems, Func<bool> budgetExpired, CancellationToken token)
    {
        if (maximumItems is < 1 or > 1000 || cursor?.Length > 131072) { throw new IOException("TaskCursorRejected"); }
        var result = new List<ScheduledItem>(); var watch = Stopwatch.StartNew(); object? scheduler = null;
        try
        {
            var pending = cursor is null ? new[] { new FolderPosition("\\", 0, 0, false) } : JsonSerializer.Deserialize<FolderPosition[]>(cursor) ?? throw new IOException("TaskCursorRejected");
            if (pending.Length is 0 or > 32 || pending.Any(p => p is null || p.Path is null || p.Offset < 0 || p.ChildOffset < 0 || p.Depth is < 0 or > 64 || p.Path != "\\" && !ValidPath(p.Path))) { throw new IOException("TaskCursorRejected"); }
            var stack = new Stack<FolderPosition>(pending.Reverse());
            token.ThrowIfCancellationRequested(); scheduler = connect();
            while (stack.TryPop(out var next))
            {
                token.ThrowIfCancellationRequested(); if (watch.Elapsed > TimeSpan.FromSeconds(8) || budgetExpired() || result.Count >= maximumItems) { stack.Push(next); return new(result, JsonSerializer.Serialize(stack.ToArray()), false); }
                object? folder = null, tasks = null, children = null;
                try
                {
                    folder = ((dynamic)scheduler).GetFolder(next.Path); tasks = ((dynamic)folder).GetTasks(1);
                    if (!next.ChildrenRead)
                    {
                        children = ((dynamic)folder).GetFolders(0);
                        for (var c = next.ChildOffset + 1; c <= (int)((dynamic)children).Count; c++)
                        {
                            if (stack.Count >= 31 || watch.Elapsed > TimeSpan.FromSeconds(8) || budgetExpired())
                            {
                                // Process the queued children before resuming this folder's
                                // remaining children; otherwise a full stack could never drain.
                                var resume = next with { ChildOffset = c - 1 };
                                stack = new Stack<FolderPosition>(new[] { resume }.Concat(stack.Reverse()));
                                return new(result, JsonSerializer.Serialize(stack.ToArray()), false);
                            }
                            token.ThrowIfCancellationRequested(); object? child = null;
                            try { child = ((dynamic)children).Item(c); if (next.Depth < 64) { stack.Push(new((string)((dynamic)child).Path, 0, next.Depth + 1, false)); } else { result.Add(Gap(next.Path, "Nhánh sâu hơn 64 cấp; giới hạn cấu trúc, không phải thiếu quyền.")); } }
                            finally { Release(child); }
                        }
                    }
                    var count = (int)((dynamic)tasks).Count;
                    for (var i = next.Offset + 1; i <= count; i++)
                    {
                        token.ThrowIfCancellationRequested(); if (result.Count >= maximumItems || watch.Elapsed > TimeSpan.FromSeconds(8) || budgetExpired()) { stack.Push(next with { Offset = i - 1, ChildrenRead = true }); return new(result, JsonSerializer.Serialize(stack.ToArray()), false); }
                        object? task = null; try { task = ((dynamic)tasks).Item(i); result.Add(snapshot(task)); }
                        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or XmlException) { result.Add(Gap(next.Path, "Một tác vụ không đọc đủ metadata; không sửa.")); }
                        finally { Release(task); }
                    }
                }
                catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException) { result.Add(Gap(next.Path, "Thiếu quyền hoặc nguồn không khả dụng; giữ nguyên.")); }
                finally { Release(children); Release(tasks); Release(folder); }
            }
        }
        finally { Release(scheduler); }
        return new(result, null, true);
    }
    private static ScheduledItem Gap(string path, string note) => new(path, "Nguồn chưa đọc đủ", false, 0, "", "", "", false, note, "—", "—", 0);
    internal static ScheduledItem ReadExact(string path)
    {
        if (!ValidPath(path)) { throw new IOException("TaskPathRejected"); }
        object? scheduler = null, folder = null, task = null;
        try { scheduler = Connect(); folder = ((dynamic)scheduler).GetFolder("\\"); task = ((dynamic)folder).GetTask(path); return Snapshot((dynamic)task); }
        finally { Release(task); Release(folder); Release(scheduler); }
    }
    internal static string Evidence(TaskReceipt receipt) => Marker + JsonSerializer.Serialize(receipt);
    internal static void Validate(TaskReceipt receipt)
    {
        if (receipt.Version != 1 || receipt.Path is null || receipt.Definition is null || !ValidPath(receipt.Path) || receipt.Path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase) || receipt.Definition.Length != 64 || !receipt.Definition.All(char.IsAsciiHexDigit) || receipt.At > DateTimeOffset.UtcNow.AddSeconds(10)) { throw new IOException("TaskReceiptRejected"); }
    }
    internal static void Match(ScheduledItem item, TaskReceipt receipt, bool restore)
    {
        Validate(receipt);
        if (!item.CanToggle || item.Path != receipt.Path || item.Definition != receipt.Definition || item.RequiresAdministrator != receipt.RequiresAdministrator || item.Enabled != (restore ? !receipt.Before : receipt.Before) || !restore && DateTimeOffset.UtcNow - receipt.At > TimeSpan.FromMinutes(5)) { throw new IOException("TaskStateChanged"); }
    }
    internal static void ApplyCore(Func<ScheduledItem> read, Action<bool> write, TaskReceipt receipt, bool restore, Action started)
    {
        Match(read(), receipt, restore); started(); Match(read(), receipt, restore);
        write(restore ? receipt.Before : !receipt.Before);
        var after = read();
        if (after.Path != receipt.Path || after.Definition != receipt.Definition || after.RequiresAdministrator != receipt.RequiresAdministrator || after.Enabled != (restore ? receipt.Before : !receipt.Before)) { throw new IOException("TaskReadbackMismatch"); }
    }
    internal static bool CanRestore(ScheduledItem item, TaskReceipt receipt)
    {
        if (item.Path != receipt.Path) { return false; }
        try { Match(item, receipt, true); return true; }
        catch (IOException) { return false; }
    }
    internal static ScheduledItem Administrative(TaskReceipt receipt, bool restore, bool commit)
    {
        Validate(receipt); if (!receipt.RequiresAdministrator) { throw new IOException("TaskAdministrativeScopeRequired"); }
        object? scheduler = null, folder = null, task = null;
        try
        {
            scheduler = Connect(); folder = ((dynamic)scheduler).GetFolder("\\"); task = ((dynamic)folder).GetTask(receipt.Path);
            using var user = WindowsIdentity.GetCurrent();
            if (!new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("TaskAdministratorRequired"); }
            ValidateTaskSecurity((string)((dynamic)task).GetSecurityDescriptor(5), user.User!.Value);
            var item = Snapshot((dynamic)task); Match(item, receipt, restore);
            using var xml = XmlReader.Create(new StringReader((string)((dynamic)task).Xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 131072 });
            var doc = XDocument.Load(xml); XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
            foreach (var command in doc.Descendants(ns + "Actions").Elements(ns + "Exec").Elements(ns + "Command"))
            {
                var executable = StartupManager.Executable(ExecutableCommand(command.Value)) ?? throw new IOException("TaskExecutableUnresolved");
                for (var path = executable; path is not null && path.Length > 3; path = System.IO.Path.GetDirectoryName(path))
                { if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) { throw new IOException("TaskExecutableReparseRejected"); } WindowsRepair.ProtectedPath(path, Directory.Exists(path)); }
            }
            if (commit)
            {
                var currentTask = task;
                ApplyCore(() => Snapshot((dynamic)currentTask), enabled => ((dynamic)currentTask).Enabled = enabled, receipt, restore,
                    () => ValidateTaskSecurity((string)((dynamic)currentTask).GetSecurityDescriptor(5), user.User!.Value));
            }
            return Snapshot((dynamic)task);
        }
        finally { Release(task); Release(folder); Release(scheduler); }
    }
    internal static MaintenanceHistoryEntry Change(TaskReceipt receipt, bool restore, string? ledger = null)
    {
        Validate(receipt); if (receipt.RequiresAdministrator) { throw new IOException("TaskAdministrativeHelperRequired"); } object? scheduler = null, folder = null, task = null;
        try
        {
            scheduler = Connect(); folder = ((dynamic)scheduler).GetFolder("\\"); task = ((dynamic)folder).GetTask(receipt.Path);
            var currentTask = task;
            return ChangeCore(() => Snapshot((dynamic)currentTask), enabled => ((dynamic)currentTask).Enabled = enabled, receipt, restore, ledger);
        }
        finally { Release(task); Release(folder); Release(scheduler); }
    }
    internal static MaintenanceHistoryEntry ChangeCore(Func<ScheduledItem> read, Action<bool> write, TaskReceipt receipt, bool restore, string? ledger = null)
    {
        Validate(receipt); if (receipt.RequiresAdministrator) { throw new IOException("TaskAdministrativeHelperRequired"); }
        var evidence = Evidence(receipt); var started = false;
        using var journal = new MaintenanceJournal(ledger ?? MaintenanceJournal.DefaultRoot, Guid.NewGuid(), restore ? RestoreAction : Action, StartupManager.Hash(evidence));
        try
        {
            ApplyCore(read, write, receipt, restore,
                () => { journal.Append("Authorized", evidence); journal.Append("Started", evidence); started = true; });
            journal.Append("Completed", evidence); return new(DateTimeOffset.UtcNow, restore ? RestoreAction : Action, "Completed", "Đã đọc lại trạng thái khớp. Giữ nguyên action/trigger; không chạy tác vụ. " + receipt.Path);
        }
        catch { journal.Append(started ? "RecoveryRequired" : "Failed", evidence); throw; }
    }
    internal static IReadOnlyList<TaskReceipt> Pending(string ledger)
    {
        var done = MaintenanceJournal.ReadRecoveryRecords(ledger, RestoreAction).Where(r => r.State == "Completed").Select(r => r.Evidence).ToHashSet(StringComparer.Ordinal);
        var result = new List<TaskReceipt>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in MaintenanceJournal.ReadRecoveryRecords(ledger, Action))
        {
            if (row.State is not ("Started" or "Completed" or "RecoveryRequired") || !row.Evidence.StartsWith(Marker, StringComparison.Ordinal) || done.Contains(row.Evidence) || !seen.Add(row.Evidence)) { continue; }
            try { var r = JsonSerializer.Deserialize<TaskReceipt>(row.Evidence[Marker.Length..]); if (r is not null) { Validate(r); result.Add(r); } } catch (Exception e) when (e is IOException or JsonException) { }
        }
        return result;
    }
}

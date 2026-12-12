using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace Nexalyt.Desktop;

// One authenticated service operation OR selected Task.Enabled change, never commands.
// Existing framing, installed-file and pipe-peer trust are reused; UI owns the journal.
internal static class ServiceMaintenanceHelper
{
    private sealed record Request(ServiceReceipt? Receipt, bool Restore, string User) { public TaskReceipt? Task { get; init; } }
    private sealed record Reply(string Kind, string Digest);
    internal static void ValidateScope(ServiceReceipt? service, TaskReceipt? task)
    {
        if ((service is null) == (task is null)) { throw new IOException("AdministrativeRequestScopeRejected"); }
        if (service is not null) { ServiceCatalog.Validate(service); }
        else { ScheduledTasks.Validate(task!); if (!task!.RequiresAdministrator) { throw new IOException("TaskAdministrativeScopeRequired"); } }
    }
    internal static string Evidence(ServiceReceipt r) => ServiceCatalog.Marker + JsonSerializer.Serialize(r);
    internal static Task<MaintenanceHistoryEntry> RunAsync(ServiceReceipt receipt, bool restore) => RunRequestAsync(receipt, null, restore);
    internal static Task<MaintenanceHistoryEntry> RunTaskAsync(TaskReceipt receipt, bool restore) => RunRequestAsync(null, receipt, restore);
    private static async Task<MaintenanceHistoryEntry> RunRequestAsync(ServiceReceipt? receipt, TaskReceipt? taskReceipt, bool restore)
    {
        ValidateScope(receipt, taskReceipt);
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("NormalUiRequired"); }
        var evidence = receipt is not null ? Evidence(receipt) : ScheduledTasks.Evidence(taskReceipt!); var digest = StartupManager.Hash(evidence);
        var action = taskReceipt is not null ? restore ? ScheduledTasks.RestoreAction : ScheduledTasks.Action : restore ? ServiceCatalog.RestoreAction : ServiceCatalog.ApplyAction;
        using var journal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, Guid.NewGuid(), action, digest);
        journal.Append("Authorized", evidence);
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(exe);
        using var parent = Process.GetCurrentProcess(); var id = Guid.NewGuid();
        using var pipe = new NamedPipeServerStream("Nexalyt-Service-" + id.ToString("N"), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        start.ArgumentList.Add("--service-maintenance-helper"); start.ArgumentList.Add(id.ToString("N")); start.ArgumentList.Add(parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)); start.ArgumentList.Add(parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Process? child = null; var committed = false;
        try
        {
            child = await AdministrationSession.StartHelperAsync(start);
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30)); await pipe.WaitForConnectionAsync(stop.Token);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("ServiceHelperPeerMismatch"); }
            await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Request(receipt, restore, identity.User!.Value) { Task = taskReceipt }), stop.Token);
            var prepared = JsonSerializer.Deserialize<Reply>(await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token));
            if (prepared is { Kind: "Error" }) { await AdministrationSession.WaitForHelperExitAsync(child, stop.Token); journal.Append("Rejected", evidence); return new(DateTimeOffset.UtcNow, action, "Rejected", prepared.Digest); }
            if (prepared is not { Kind: "Prepared" } || prepared.Digest != digest) { throw new IOException("ServiceHelperRejectedPreview"); }
            journal.Append("Started", evidence); committed = true; await RegistryMaintenanceHelper.WriteAsync(pipe, "COMMIT", stop.Token);
            var reply = JsonSerializer.Deserialize<Reply>(await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token));
            await AdministrationSession.WaitForHelperExitAsync(child, stop.Token);
            if (reply is { Kind: "Error" }) { throw new IOException(reply.Digest); }
            if (reply is not { Kind: "Completed" } || reply.Digest != digest || AdministrationSession.HelperExitCode(child) != 0) { throw new IOException("ServiceHelperNotVerified"); }
            if (receipt is not null)
            {
                using var scm = ServiceCatalog.OpenManager(); using var service = ServiceCatalog.Open(scm, receipt.Before.Name, false);
                ServiceCatalog.VerifyResult(ServiceCatalog.Query(service, receipt.Before.Name), receipt, restore);
            }
            else
            {
                var after = ScheduledTasks.ReadExact(taskReceipt!.Path);
                if (after.Definition != taskReceipt.Definition || after.Enabled != (restore ? taskReceipt.Before : !taskReceipt.Before) || after.RequiresAdministrator != taskReceipt.RequiresAdministrator) { throw new IOException("TaskReadbackMismatch"); }
            }
            journal.Append("Completed", evidence);
            return new(DateTimeOffset.UtcNow, action, "Completed", "Đã " + (restore ? "khôi phục" : "đổi") + " thao tác đã chọn và đọc lại khớp; helper đã thoát. Không cưỡng bức/dừng dây chuyền. " + (receipt?.Label ?? taskReceipt!.Label));
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223 && !committed)
        { journal.Append("Cancelled", evidence); return new(DateTimeOffset.UtcNow, action, "Cancelled", "Bạn đã hủy UAC; chưa gửi lệnh thay đổi."); }
        catch (Exception e) when (e is IOException or OperationCanceledException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        { journal.Append(committed ? "RecoveryRequired" : "Failed", evidence); throw new IOException((committed ? "AdministrativeChangeUnverified: " : "AdministrativeChangeNotCommitted: ") + e.Message, e); }
        finally { pipe.Dispose(); if (child is not null) { await AdministrationSession.WaitForHelperExitAsync(child); child.Dispose(); } }
    }
    private sealed record OwnedTaskManifest(string Id, string UserSid, string ProbeSHA256, string UserXmlSHA256, string GroupXmlSHA256, string DecoyXmlSHA256);
    // Explicit owner-authorized installed-build qualification. Only two precreated
    // GUID-scoped no-trigger tasks; no registration, execution or deletion here.
    internal static async Task ScheduledTrialAsync(string id)
    {
        if (!DevelopmentLab.IsProductBuild || !Guid.TryParseExact(id, "N", out var guid) || guid == Guid.Empty) { throw new IOException("OwnedTaskTrialIdRequired"); }
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "qualification", "Tasks-" + guid.ToString("N")));
        var probe = Path.Combine(root, "OwnedTaskProbe.exe"); var manifestPath = Path.Combine(root, "trial.json");
        foreach (var file in new[] { probe, manifestPath })
        {
            for (var part = file; part is not null && part.Length > 3; part = Path.GetDirectoryName(part))
            { if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) { throw new IOException("OwnedTrialRedirected"); } WindowsRepair.ProtectedPath(part, Directory.Exists(part)); }
        }
        if (new FileInfo(manifestPath).Length > 4096 || new FileInfo(probe).Length is < 1 or > 2097152) { throw new IOException("OwnedTrialManifestLimit"); }
        var manifest = JsonSerializer.Deserialize<OwnedTaskManifest>(File.ReadAllText(manifestPath)) ?? throw new IOException("OwnedTrialManifestInvalid");
        using var user = WindowsIdentity.GetCurrent();
        if (manifest.Id != guid.ToString("N") || manifest.UserSid != user.User?.Value || !new[] { manifest.ProbeSHA256, manifest.UserXmlSHA256, manifest.GroupXmlSHA256, manifest.DecoyXmlSHA256 }.All(h => h is { Length: 64 } && h.All(char.IsAsciiHexDigit)) ||
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(probe))) != manifest.ProbeSHA256) { throw new IOException("OwnedTrialManifestMismatch"); }
        var folder = @"\Nexalyt.Owned." + guid.ToString("N") + @"\";
        string Definition(string name)
        {
            object? scheduler = null, taskFolder = null, task = null;
            try
            {
                scheduler = ScheduledTasks.Connect(); taskFolder = ((dynamic)scheduler).GetFolder("\\"); task = ((dynamic)taskFolder).GetTask(folder + name);
                var xml = (string)((dynamic)task).Xml;
                using var reader = System.Xml.XmlReader.Create(new StringReader(xml), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 131072 });
                var doc = System.Xml.Linq.XDocument.Load(reader); System.Xml.Linq.XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
                if (doc.Root?.Element(ns + "Triggers")?.Elements().Any() == true || doc.Root?.Element(ns + "Settings")?.Element(ns + "AllowStartOnDemand")?.Value != "false" ||
                    doc.Root?.Element(ns + "Actions")?.Elements(ns + "Exec").SingleOrDefault()?.Element(ns + "Command")?.Value != (name == "Group" ? "\"" + probe + "\"" : probe))
                { throw new IOException("OwnedTrialTaskNotIsolated"); }
                return StartupManager.Hash(xml);
            }
            finally { ScheduledTasks.Release(task); ScheduledTasks.Release(taskFolder); ScheduledTasks.Release(scheduler); }
        }
        if (Definition("User") != manifest.UserXmlSHA256 || Definition("Group") != manifest.GroupXmlSHA256 || Definition("Decoy") != manifest.DecoyXmlSHA256) { throw new IOException("OwnedTrialInitialDefinitionMismatch"); }
        var decoy = ScheduledTasks.ReadExact(folder + "Decoy"); var events = new List<string>(); string state = "Unverified";
        try
        {
            await AdministrationSession.ConnectAsync(); if (!AdministrationSession.Ready) { throw new IOException("OwnedTrialAdministrationUnavailable"); }
            using var model = new MaintenanceViewModel(); await model.LoadHistoryAsync();
            foreach (var name in new[] { "User", "Group" })
            {
                var path = folder + name; var before = ScheduledTasks.ReadExact(path);
                if (!before.CanToggle || !before.Enabled || before.LastRun != "—" || before.Actions != (name == "Group" ? "\"" + probe + "\"" : probe) + " --owned-never-run" || before.RequiresAdministrator != (name == "Group")) { throw new IOException("OwnedTrialEligibilityMismatch:" + name); }
                await model.ReadTasksCoreAsync(_ => new[] { ScheduledTasks.ReadExact(path) }); model.ScheduledSelected = model.ScheduledRows.Single();
                var receipt = model.PreviewTask() ?? throw new IOException("OwnedTrialPreviewMissing");
                if (!ScheduledTasks.ReadExact(path).Enabled) { throw new IOException("OwnedTrialPreviewChangedWindows"); }
                await model.ChangeTaskAsync(receipt, false);
                var disabled = ScheduledTasks.ReadExact(path);
                if (disabled.Enabled || disabled.Definition != before.Definition || disabled.LastRun != "—" || !model.TasksFresh || !model.ScheduledStatus.StartsWith("Completed", StringComparison.Ordinal)) { throw new IOException("OwnedTrialDisableUnverified:" + model.ScheduledStatus); }
                events.Add(name + ": disabled through production ViewModel/executor; definition unchanged, never run");
                var recovery = model.TaskRecoveries.Single(r => r.Path == path && r.At == receipt.At); model.TaskRecovery = recovery;
                if (!model.CanTaskRestore) { throw new IOException("OwnedTrialRecoveryUnavailable"); }
                await model.ChangeTaskAsync(recovery, true);
                var restored = ScheduledTasks.ReadExact(path);
                if (!restored.Enabled || restored.Definition != before.Definition || restored.LastRun != "—" || !model.ScheduledStatus.StartsWith("Completed", StringComparison.Ordinal)) { throw new IOException("OwnedTrialRestoreUnverified:" + model.ScheduledStatus); }
                events.Add(name + ": restored through production recovery; same definition, never run");
            }
            if (ScheduledTasks.ReadExact(folder + "Decoy") != decoy || Definition("User") != manifest.UserXmlSHA256 || Definition("Group") != manifest.GroupXmlSHA256 || Definition("Decoy") != manifest.DecoyXmlSHA256) { throw new IOException("OwnedTrialFinalStateMismatch"); }
            state = "Completed";
        }
        finally
        {
            AdministrationSession.Close();
            using var output = new FileStream(Path.Combine(Path.GetTempPath(), "Nexalyt-TaskTrial-" + guid.ToString("N") + "-" + Guid.NewGuid().ToString("N") + ".json"), FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(output, new { State = state, Id = guid.ToString("N"), Events = events, Scope = "Only three manifest-bound owned tasks", NoTaskExecutedVerified = state == "Completed", ProbeSHA256 = manifest.ProbeSHA256 });
        }
    }

    // Explicit development invocation on an already-created unique owned service; creates/starts/deletes no service.
    internal static async Task TrialAsync(string id)
    {
        if (!Guid.TryParseExact(id, "N", out var guid)) { throw new IOException("ServiceTrialIdRejected"); }
        using var scm = ServiceCatalog.OpenManager(); using var handle = ServiceCatalog.Open(scm, "NXSCTrial_" + guid.ToString("N"), false);
        var before = ServiceCatalog.Query(handle, "NXSCTrial_" + guid.ToString("N"));
        if (before.Start != 3 || before.Display != "Nexalyt owned service trial" || before.Publisher != "Nexalyt Owned Validation") { throw new IOException("ServiceTrialNotOwned"); }
        var receipt = new ServiceReceipt(1, before, 4, DateTimeOffset.UtcNow); ServiceCatalog.Validate(receipt);
        var watch = Stopwatch.StartNew(); string state = "Unverified"; string result = ""; uint? changed = null; uint? restored = null;
        try
        {
            var applied = await RunAsync(receipt, false); result = applied.Evidence;
            if (applied.State != "Completed") { state = applied.State; return; }
            changed = ServiceCatalog.Query(handle, before.Name).Start;
            var recovered = await RunAsync(receipt, true); result += "\n" + recovered.Evidence;
            restored = ServiceCatalog.Query(handle, before.Name).Start;
            state = recovered.State == "Completed" && changed == 4 && restored == 3 ? "Completed" : "RecoveryRequired";
        }
        finally
        {
            var after = ServiceCatalog.Query(handle, before.Name);
            var report = Path.Combine(Path.GetTempPath(), "Nexalyt-ServiceTrial-" + guid.ToString("N") + "-" + Guid.NewGuid().ToString("N") + ".json");
            using var output = new FileStream(report, FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(output, new { State = state, Service = before.Name, BeforeStart = before.Start, DisabledStart = changed, RestoredStart = restored, Status = after.State, SameConfiguration = before.Fingerprint == after.Fingerprint, HelperExitRequiredForCompleted = true, ElapsedMs = watch.ElapsedMilliseconds, Details = result });
        }
    }
    internal static async Task AdvancedTrialAsync(string text)
    {
        if (!Guid.TryParseExact(text, "N", out var id)) { throw new IOException("OwnedTrialIdRequired"); }
        var aName = "NXSCTrial_" + id.ToString("N") + "A"; var bName = "NXSCTrial_" + id.ToString("N") + "B";
        using var scm = ServiceCatalog.OpenManager(); using var a = ServiceCatalog.Open(scm, aName, false); using var b = ServiceCatalog.Open(scm, bName, false);
        var aBefore = ServiceCatalog.Query(a, aName); var bBefore = ServiceCatalog.Query(b, bName);
        if (aBefore.State != 1 || bBefore.State != 1 || aBefore.Start != 3 || bBefore.Start != 3 || aBefore.Publisher != "Nexalyt Owned Validation" || bBefore.Publisher != aBefore.Publisher || bBefore.Dependencies != aName || bBefore.Triggers != 1 || bBefore.TriggerDefinition.Length != 64 || aBefore.Display != "Nexalyt owned runtime trial A" || bBefore.Display != "Nexalyt owned runtime trial B") { throw new IOException("OwnedRuntimeTrialMismatch"); }
        var events = new List<string>(); var watch = Stopwatch.StartNew(); var state = "Unverified"; ServiceReceipt? startedA = null, startedB = null;
        try
        {
            var config = new ServiceReceipt(1, bBefore, 4, DateTimeOffset.UtcNow);
            Require(await RunAsync(config, false)); Require(await RunAsync(config, true)); events.Add("Trigger/dependency configuration preserved through Disabled/Manual roundtrip");
            try { ServiceCatalog.CheckControlPrerequisites(b, bName, 4); throw new IOException("MissingDependencyWasNotBlocked"); } catch (IOException e) when (e.Message.StartsWith("Cần khởi động", StringComparison.Ordinal)) { events.Add("Start blocked while owned dependency stopped"); }
            startedA = new(1, ServiceCatalog.Query(a, aName), 4, DateTimeOffset.UtcNow) { Operation = "Start" }; Require(await RunAsync(startedA, false));
            startedB = new(1, ServiceCatalog.Query(b, bName), 4, DateTimeOffset.UtcNow) { Operation = "Start" }; Require(await RunAsync(startedB, false)); events.Add("Both owned services reached Running");
            try { ServiceCatalog.CheckControlPrerequisites(a, aName, 1); throw new IOException("ActiveDependentWasNotBlocked"); } catch (IOException e) when (e.Message.StartsWith("Cần dừng", StringComparison.Ordinal)) { events.Add("Stop blocked while owned dependent running"); }
            Require(await RunAsync(startedB, true)); startedB = null; Require(await RunAsync(startedA, true)); startedA = null; events.Add("Reverse restoration reached Stopped without process kill");
            var tasks = ScheduledTasks.Read(CancellationToken.None); var taskPath = @"\NexalytTrials\" + id.ToString("N") + @"\OwnedTask";
            var task = tasks.Single(t => t.Path == taskPath); if (!task.CanToggle || task.Actions != Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nexalyt", "trials", id.ToString("N"), "NXSCServiceFixture.exe") || task.TriggerSummary != "Chỉ theo yêu cầu · không có trigger trong định nghĩa") { throw new IOException("OwnedTaskNotEligible"); }
            if (!task.Enabled) { Require(ScheduledTasks.Change(new TaskReceipt(1, task.Path, true, task.Definition, DateTimeOffset.UtcNow), true)); events.Add("Recovered disabled owned task from prior interrupted trial"); task = ScheduledTasks.Read(CancellationToken.None).Single(t => t.Path == taskPath); }
            var receipt = new TaskReceipt(1, task.Path, task.Enabled, task.Definition, DateTimeOffset.UtcNow);
            Require(ScheduledTasks.Change(receipt, false)); Require(ScheduledTasks.Change(receipt, true)); events.Add("Owned scheduled task disabled/restored, definition unchanged; no task Run call");
            state = "Completed";
        }
        catch (Exception e) when (e is not OutOfMemoryException) { events.Add(e.ToString()); state = "RecoveryRequired"; }
        finally
        {
            // Only compensate the two explicitly started owned trial items; respect refusal/failure, never kill.
            if (startedB is not null) { try { Require(await RunAsync(startedB, true)); } catch (Exception e) when (e is not OutOfMemoryException) { events.Add("Owned B recovery pending: " + e.GetType().Name); } }
            if (startedA is not null) { try { Require(await RunAsync(startedA, true)); } catch (Exception e) when (e is not OutOfMemoryException) { events.Add("Owned A recovery pending: " + e.GetType().Name); } }
            var afterA = ServiceCatalog.Query(a, aName); var afterB = ServiceCatalog.Query(b, bName);
            var all = state == "Completed" && afterA.State == 1 && afterB.State == 1 && afterA.Start == 3 && afterB.Start == 3 && afterA.Fingerprint == aBefore.Fingerprint && afterB.Fingerprint == bBefore.Fingerprint;
            using var report = new FileStream(Path.Combine(Path.GetTempPath(), "Nexalyt-AdvancedServiceTrial-" + id.ToString("N") + "-" + Guid.NewGuid().ToString("N") + ".json"), FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(report, new { AllConfirmed = all, State = state, A = aName, B = bName, AState = afterA.State, BState = afterB.State, SameConfigurationA = afterA.Fingerprint == aBefore.Fingerprint, SameConfigurationB = afterB.Fingerprint == bBefore.Fingerprint, TriggerDefinitionUnchanged = afterB.TriggerDefinition == bBefore.TriggerDefinition, ElapsedMs = watch.ElapsedMilliseconds, Events = events, SourceDllSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Nexalyt.dll")))) });
        }
    }
    private static void Require(MaintenanceHistoryEntry result) { if (result.State != "Completed") { throw new IOException(result.State + ": " + result.Evidence); } }
    internal static async Task ProfileTrialAsync(string text)
    {
        if (!Guid.TryParseExact(text, "N", out var id)) { throw new IOException("OwnedTrialIdRequired"); }
        var aName = "NXSCTrial_" + id.ToString("N") + "A"; var bName = "NXSCTrial_" + id.ToString("N") + "B";
        using var scm = ServiceCatalog.OpenManager(); using var a = ServiceCatalog.Open(scm, aName, false); using var b = ServiceCatalog.Open(scm, bName, false);
        var beforeA = ServiceCatalog.Query(a, aName); var beforeB = ServiceCatalog.Query(b, bName);
        if (beforeA.State != 1 || beforeB.State != 1 || beforeA.Start != 3 || beforeB.Start != 3 || beforeA.Display != "Nexalyt owned runtime trial A" || beforeB.Display != "Nexalyt owned runtime trial B" || beforeA.Publisher != "Nexalyt Owned Validation" || beforeB.Publisher != beforeA.Publisher || beforeB.Dependencies != aName || beforeB.Triggers != 1) { throw new IOException("OwnedProfileTrialMismatch"); }
        foreach (var profile in new[] { "Cân bằng", "Gaming" }) { if (ServiceProfilePlans.Load(MaintenanceJournal.DefaultRoot, profile).Entries.Length != 0) { throw new IOException("PreserveExistingProfile"); } }
        var watch = Stopwatch.StartNew(); var events = new List<string>(); var state = "Unverified"; ServiceReceipt? balanced = null, startedA = null, startedB = null;
        using var model = new MaintenanceViewModel();
        try
        {
            await model.ReadServicesAsync(); model.ServiceSelected = model.Services.Single(s => s.Name == aName); model.ServiceMode = new("Vô hiệu hóa", 4); model.ProfileOperation = "Kiểu khởi động";
            model.AddProfileService(); await model.SaveServiceProfileAsync();
            var plan = await model.PreviewServiceProfileAsync() ?? throw new IOException(model.ProfileStatus); balanced = plan.Receipts.Single();
            await model.RunServiceProfileAsync(plan, false); if (ServiceCatalog.Query(a, aName).Start != 4) { throw new IOException("BalancedApplyNotVerified"); }
            // Reload through a fresh model to prove persisted profile and recovery lookup survive a new page instance.
            using (var reopened = new MaintenanceViewModel()) { await reopened.ReadServicesAsync(); if (reopened.ServicePlanRows.Single().Name != aName || !reopened.CanProfileRestore) { throw new IOException("ProfileReloadFailed"); } await reopened.RunServiceProfileAsync(null, true); }
            if (ServiceCatalog.Query(a, aName).Start != 3) { throw new IOException("BalancedRecoveryFailed"); } balanced = null; events.Add("Balanced profile saved, applied, reloaded in fresh ViewModel, restored original Manual through production UI flow");
            startedA = new(1, ServiceCatalog.Query(a, aName), 4, DateTimeOffset.UtcNow) { Operation = "Start" }; Require(await RunAsync(startedA, false));
            startedB = new(1, ServiceCatalog.Query(b, bName), 4, DateTimeOffset.UtcNow) { Operation = "Start" }; Require(await RunAsync(startedB, false));
            await model.ReadServicesAsync(); model.ServiceProfile = "Gaming"; await model.LoadServiceProfileAsync(); model.ProfileOperation = "Dừng tạm";
            foreach (var name in new[] { aName, bName }) { model.ServiceSelected = model.Services.Single(s => s.Name == name); model.AddProfileService(); }
            await model.SaveServiceProfileAsync(); var gaming = await model.PreviewServiceProfileAsync() ?? throw new IOException(model.ProfileStatus);
            if (gaming.Receipts.Length != 2 || gaming.Receipts[0].Before.Name != bName) { throw new IOException("ProfileDependencyOrderFailed"); }
            await model.RunServiceProfileAsync(gaming, false); if (ServiceCatalog.Query(a, aName).State != 1 || ServiceCatalog.Query(b, bName).State != 1) { throw new IOException("GamingStopFailed"); }
            await model.RunServiceProfileAsync(null, true); if (ServiceCatalog.Query(a, aName).State != 4 || ServiceCatalog.Query(b, bName).State != 4) { throw new IOException("GamingRecoveryFailed"); }
            events.Add("Gaming profile ordered B/A Stop and restored A/B Start, only explicitly selected owned services; trigger unchanged"); state = "Completed";
        }
        catch (Exception e) when (e is not OutOfMemoryException) { state = "RecoveryRequired"; events.Add(e.GetType().Name + ": " + e.Message); }
        finally
        {
            foreach (var r in new[] { startedB, startedA, balanced }.Where(r => r is not null))
            {
                try { using var handle = ServiceCatalog.Open(scm, r!.Before.Name, false); var now = ServiceCatalog.Query(handle, r.Before.Name); if (now.State != r.Before.State || now.Start != r.Before.Start) { Require(await RunAsync(r, true)); } }
                catch (Exception e) when (e is not OutOfMemoryException) { state = "RecoveryRequired"; events.Add("Owned compensation unverified: " + e.GetType().Name); }
            }
            foreach (var profile in new[] { "Cân bằng", "Gaming" })
            {
                try { var current = ServiceProfilePlans.Load(MaintenanceJournal.DefaultRoot, profile); if (current.Entries.All(e => e.Name == aName || e.Name == bName)) { ServiceProfilePlans.Save(MaintenanceJournal.DefaultRoot, profile, []); } else { state = "RecoveryRequired"; events.Add("Concurrent profile edit preserved; no settings overwrite"); } }
                catch (Exception e) when (e is not OutOfMemoryException) { state = "RecoveryRequired"; events.Add("Profile settings cleanup unverified: " + e.GetType().Name); }
            }
            var afterA = ServiceCatalog.Query(a, aName); var afterB = ServiceCatalog.Query(b, bName);
            var all = state == "Completed" && afterA.State == 1 && afterB.State == 1 && afterA.Start == 3 && afterB.Start == 3 && afterA.Fingerprint == beforeA.Fingerprint && afterB.Fingerprint == beforeB.Fingerprint;
            using var report = new FileStream(Path.Combine(Path.GetTempPath(), "Nexalyt-ProfileTrial-" + id.ToString("N") + "-" + Guid.NewGuid().ToString("N") + ".json"), FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(report, new { AllConfirmed = all, State = state, ElapsedMs = watch.ElapsedMilliseconds, Events = events, AState = afterA.State, BState = afterB.State, TriggerUnchanged = beforeB.TriggerDefinition == afterB.TriggerDefinition, SourceDllSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Nexalyt.dll")))) });
        }
    }
    internal static async Task<int> HelperAsync(string[] args)
    {
        if (args is not ["--service-maintenance-helper", var nonce, var pidText, var ticksText] || !Guid.TryParseExact(nonce, "N", out var id) || !int.TryParse(pidText, out var pid) || !long.TryParse(ticksText, out var ticks)) { return 2; }
        using var identity = WindowsIdentity.GetCurrent(); if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { return 3; }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!); using var parent = Process.GetProcessById(pid); using var self = Process.GetCurrentProcess();
        if (parent.StartTime.ToUniversalTime().Ticks != ticks || parent.SessionId != self.SessionId || !string.Equals(parent.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) { return 4; }
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var pipe = new NamedPipeClientStream(".", "Nexalyt-Service-" + id.ToString("N"), PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10000, stop.Token);
        if (!RegistryMaintenanceHelper.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || server != (uint)pid) { return 5; }
        try
        {
            var request = JsonSerializer.Deserialize<Request>(await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token)) ?? throw new IOException("ServiceRequestMissing");
            if (request.User != identity.User?.Value) { throw new IOException("ServiceAccountMismatch"); }
            ValidateScope(request.Receipt, request.Task);
            if (request.Task is { } task)
            {
                if (request.Receipt is not null) { throw new IOException("AdministrativeRequestScopeRejected"); }
                ScheduledTasks.Validate(task); _ = ScheduledTasks.Administrative(task, request.Restore, false);
                var taskDigest = StartupManager.Hash(ScheduledTasks.Evidence(task));
                await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Prepared", taskDigest)), stop.Token);
                if (await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token) != "COMMIT") { return 6; }
                parent.Refresh(); if (parent.HasExited) { return 6; }
                _ = ScheduledTasks.Administrative(task, request.Restore, true);
                await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Completed", taskDigest)), stop.Token); return 0;
            }
            var receipt = request.Receipt ?? throw new IOException("ServiceRequestMissing"); ServiceCatalog.Validate(receipt);
            RegistryMaintenanceHelper.ProtectedMachinePath(@"SYSTEM\CurrentControlSet\Services\" + receipt.Before.Name);
            using var scm = ServiceCatalog.OpenManager(); using var service = ServiceCatalog.Open(scm, receipt.Before.Name, true, ServiceCatalog.EffectiveOperation(receipt, request.Restore));
            ServiceCatalog.Match(ServiceCatalog.Query(service, receipt.Before.Name), receipt, request.Restore);
            if (receipt.Operation is not ("Configure" or "Delay")) { ServiceCatalog.CheckControlPrerequisites(service, receipt.Before.Name, (request.Restore ? receipt.Before.State : receipt.After)); }
            var digest = StartupManager.Hash(Evidence(receipt)); await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Prepared", digest)), stop.Token);
            if (await RegistryMaintenanceHelper.ReadAsync(pipe, stop.Token) != "COMMIT") { return 6; }
            parent.Refresh(); if (parent.HasExited) { return 6; }
            RegistryMaintenanceHelper.ProtectedMachinePath(@"SYSTEM\CurrentControlSet\Services\" + receipt.Before.Name);
            ServiceCatalog.Apply(service, receipt, request.Restore);
            await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Completed", digest)), stop.Token); return 0;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        { try { await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Error", e is IOException ? e.Message[..Math.Min(800, e.Message.Length)] : e is System.ComponentModel.Win32Exception win32 ? "Windows error " + win32.NativeErrorCode.ToString(System.Globalization.CultureInfo.InvariantCulture) : "ServiceOperationRejected")), stop.Token); } catch (Exception send) when (send is IOException or OperationCanceledException) { } return 7; }
    }
}

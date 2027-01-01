using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class AdministrationGeminiTests
{
    private static readonly JsonSerializerOptions PlainJson = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static ServiceItem Service(string name = "OwnedService") => new(name, name, @"C:\SecretOwner\service.exe --private-token", "PrivateAccount", 16, 2, 1, "", "OwnedDependency", "", 4, false, 0, 0, "Owned Publisher") { Controls = 1 };
    private static ScheduledItem TaskItem => new(@"\PrivateAccount\OwnedTask", "OwnedTask", true, 3, "S-1-5-21-private", "private-command --password", new('A', 64), true, "private-note", "private-date", "private-next", 0) { TriggerSummary = "CalendarTrigger" };
    private static AdministrationAiSnapshot Snapshot(int count = 1) => new(new string('A', 32),
        Enumerable.Range(0, count).Select(n => { var item = Service("Owned" + n); return new AdministrationAiTarget("s" + n, item.Display, item, null, item.Advice); }).ToArray(), true, "Không gửi thông tin máy.");
    private static string Answer(AdministrationAiBatch batch, string decision = "keep", string risk = "unknown") => JsonSerializer.Serialize(new
    {
        review = batch.Snapshot.Review, reply = "Tôi cần biết tính năng bạn đang dùng trước khi đề xuất.", items = batch.Targets.Select(t => new { id = t.Id, decision, risk, reason = "Cần xác định nhu cầu.", impact = "Có thể ảnh hưởng tính năng ứng dụng.", question = "" })
    }, PlainJson);
    [STATestMethod]
    public void AssistantInventoryBoundStopsContinuationBeforeRetainingAnUnboundedCatalog()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var pages = 0; var taskReads = 0;
        var work = model.ReadAllAdministrationCoreAsync((_, _) =>
        {
            var page = pages++; return new(Enumerable.Range(page * 1500, 1500).Select(i => Service("Bound" + i.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToArray(), "page" + pages.ToString(System.Globalization.CultureInfo.InvariantCulture), false);
        }, (_, _) => { taskReads++; return new([], null, true); }, CancellationToken.None);
        Assert.Throws<IOException>(() => ProductExperienceTests.PumpFixtureTask(work));
        Assert.AreEqual(7, pages); Assert.AreEqual(0, taskReads); Assert.IsFalse(model.AdministrationInventoryComplete);
        Assert.Throws<IOException>(() => model.CaptureAdministrationAi(false, false, false));
        model.ServiceSearch = "Bound1"; var snapshot = model.CaptureAdministrationAi(false, false, false); Assert.IsTrue(snapshot.Targets.Length < AdministrationGemini.MaximumTargets);
    }
    [TestMethod]
    public void ProjectionOmitsPrivateExecutableAccountsArgumentsAndTaskDefinition()
    {
        var service = Service() with { Display = @"Owned C:\Private\secret.exe", Dependents = @"S-1-5-21-123456 DOMAIN\Private" };
        var task = TaskItem;
        var snapshot = new AdministrationAiSnapshot(new('A', 32),
            [new("s0", service.Display, service, null, service.Advice), new("t0", task.Name, null, task, task.Advice)], false, "Không gửi thông tin máy.", "Tôi cần Docker và VPN.");
        var batch = AdministrationGemini.Batch(snapshot, 0);
        using var doc = JsonDocument.Parse(batch.Payload); var data = doc.RootElement;
        Assert.AreEqual(2, data.GetProperty("items").GetArrayLength()); Assert.IsFalse(data.GetProperty("inventoryComplete").GetBoolean());
        StringAssert.Contains(batch.Payload, "Docker");
        foreach (var secret in new[] { "SecretOwner", "private-token", "PrivateAccount", "private-command", "private-note", "private-date", "private-next", task.Definition, @"C:\Private", "S-1-5-21-123456", @"DOMAIN\Private" })
        { Assert.IsFalse(batch.Payload.Contains(secret, StringComparison.Ordinal), secret); }
        Assert.IsFalse(data.GetProperty("items")[1].TryGetProperty("actions", out _));
        Assert.AreEqual("CalendarTrigger", data.GetProperty("items")[1].GetProperty("taskTriggers").GetString());
    }
    [TestMethod]
    public void ServicePayloadIsCompactAndPreservesDependencyDirectionAndMultiplicity()
    {
        var data = Snapshot(520) with { Needs = "Có dịch vụ nào nên giữ để sao lưu không?" };
        var first = AdministrationGemini.Batch(data, 0);
        var bytes = System.Text.Encoding.UTF8.GetByteCount(first.Payload);
        var total = Enumerable.Range(0, first.Pages).Sum(i => System.Text.Encoding.UTF8.GetByteCount(AdministrationGemini.Batch(data, i).Payload));
        Console.WriteLine($"UTF-8 evidence bytes: first={bytes}, all={total}, instructions={System.Text.Encoding.UTF8.GetByteCount(AdministrationGemini.Instruction)}");
        Assert.DoesNotContain("\n", first.Payload);
        Assert.IsTrue(bytes < 6000);
        using var doc = JsonDocument.Parse(first.Payload);
        var row = doc.RootElement.GetProperty("items")[0];
        Assert.AreEqual(1, row.GetProperty("dependencies").GetInt32());
        Assert.AreEqual("OwnedDependency", row.GetProperty("dependencyNamesFirst16")[0].GetString());
        Assert.AreEqual(0, row.GetProperty("dependents").GetInt32());
        Assert.IsFalse(row.TryGetProperty("lastTaskResult", out _));
    }

    [TestMethod]
    public void UnreadableSchedulerRowsAreNotDisabledOrSuccessfulTasks()
    {
        var gap = TaskItem with { CanToggle = false, Definition = "", State = 0, Enabled = false, LastResult = 0 };
        var snapshot = Snapshot() with { Complete = false,
            Targets = [new("t0", gap.Name, null, gap, gap.Advice), new("t1", TaskItem.Name, null, TaskItem, TaskItem.Advice)] };
        var batch = AdministrationGemini.Batch(snapshot, 0);
        using var json = JsonDocument.Parse(batch.Payload);
        var items = json.RootElement.GetProperty("items");
        Assert.AreEqual("Chưa đọc được", items[0].GetProperty("status").GetString());
        Assert.IsFalse(items[0].TryGetProperty("lastTaskResult", out _));
        Assert.AreEqual(0, items[1].GetProperty("lastTaskResult").GetInt32());
        var observation = AdministrationGemini.LocalObservation(batch.Targets);
        Assert.Contains("1 tác vụ theo lịch", observation);
        Assert.Contains("1 nguồn chưa đọc được", observation);
    }

    [TestMethod]
    public void LongDependencyListsKeepCountsAndEveryIdWithoutAddingARequest()
    {
        var snapshot = Snapshot(12);
        var names = string.Join("; ", Enumerable.Range(0, 20).Select(i => "Dependency" + i + new string('a', 150)));
        var targets = snapshot.Targets.Select(item => item with { Service = item.Service! with { Dependencies = names, Dependents = names } }).ToArray();
        var batch = AdministrationGemini.Batch(snapshot with { Targets = targets }, 0);
        Assert.AreEqual(1, batch.Pages);
        Assert.IsTrue(System.Text.Encoding.UTF8.GetByteCount(batch.Payload) <= 24 * 1024);
        using var json = JsonDocument.Parse(batch.Payload);
        var root = json.RootElement;
        Assert.IsTrue(root.GetProperty("namesPerListLimit").GetInt32() < 16);
        Assert.AreEqual(12, root.GetProperty("items").GetArrayLength());
        foreach (var item in root.GetProperty("items").EnumerateArray())
        {
            Assert.AreEqual(20, item.GetProperty("dependencies").GetInt32());
            Assert.AreEqual(20, item.GetProperty("dependents").GetInt32());
        }
    }

    [TestMethod]
    public void ServiceReplyCannotOverrideProtectionOrContradictKeep()
    {
        var service = Service("Protection") with { Publisher = "Microsoft Corporation" };
        var batch = AdministrationGemini.Batch(Snapshot() with { Targets = [new("s0", "Protection", service, null, service.Advice)] }, 0);
        var raw = Answer(batch).Replace("Tôi cần biết tính năng bạn đang dùng trước khi đề xuất.",
            "Hãy tắt Protection để tăng 50 FPS.", StringComparison.Ordinal);
        var response = AdministrationGemini.Parse(raw, batch);
        Assert.AreEqual("keep", response[0].Decision);
        Assert.DoesNotContain("tắt Protection", AdministrationGemini.Summary(response));
        Assert.DoesNotContain("50 FPS", AdministrationGemini.Summary(response));
    }

    [STATestMethod]
    [DoNotParallelize]
    public void InventoryFailuresCannotEscapeTheAsyncServiceOrTaskSelector()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel();
        ProductExperienceTests.PumpFixtureTask(model.ReadServicePageCoreAsync((_, _) => throw new InvalidDataException("row"), true));
        Assert.IsFalse(model.ServicesFresh);
        ProductExperienceTests.PumpFixtureTask(model.ReadTaskPageCoreAsync((_, _) => throw new System.ComponentModel.Win32Exception(5), true));
        Assert.IsFalse(model.TasksFresh);
        ProductExperienceTests.PumpFixtureTask(model.ReadTaskPageCoreAsync((_, _) => throw new System.Xml.XmlException("invalid"), true));
        Assert.IsFalse(model.TasksFresh);
        Assert.IsFalse(model.AdministrationInventoryComplete);
    }

    [TestMethod]
    public void AllLoadedItemsHaveStableNonoverlappingBatchesAndExplicitPartialCoverage()
    {
        var snapshot = Snapshot(31) with { Complete = false }; var ids = new List<string>();
        for (var page = 0; page < 3; page++)
        {
            var batch = AdministrationGemini.Batch(snapshot, page);
            Assert.AreEqual(3, batch.Pages); Assert.IsTrue(batch.Targets.Length <= AdministrationGemini.BatchSize);
            ids.AddRange(batch.Targets.Select(t => t.Id));
        }
        Assert.AreEqual(31, ids.Count); Assert.AreEqual(31, ids.Distinct().Count());
        Assert.Throws<IOException>(() => AdministrationGemini.Batch(snapshot, 3));
        Assert.Throws<IOException>(() => AdministrationGemini.Batch(snapshot, -1));
    }
    [TestMethod]
    public async Task ConsentCancellationAndWholeScopePlanControlEverySendWithoutRetries()
    {
        var snapshot = Snapshot(25); var first = AdministrationGemini.Batch(snapshot, 1); var sends = 0;
        Task<string> Send(string model, string key, string payload, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); sends++;
            using var doc = JsonDocument.Parse(payload); var page = doc.RootElement.GetProperty("batch").GetInt32() - 1;
            return System.Threading.Tasks.Task.FromResult(Answer(AdministrationGemini.Batch(snapshot, page)));
        }
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => AdministrationGemini.AnalyzeScopeAsync(first, false, true, "gemini-test", "fixture-key", Send, null, CancellationToken.None));
        Assert.AreEqual(0, sends);
        var rows = await AdministrationGemini.AnalyzeScopeAsync(first, true, true, "gemini-test", "fixture-key", Send, null, CancellationToken.None);
        Assert.AreEqual(3, sends); Assert.AreEqual(25, rows.Length);
        rows = await AdministrationGemini.AnalyzeScopeAsync(first, true, false, "gemini-test", "fixture-key", Send, null, CancellationToken.None);
        Assert.AreEqual(4, sends); Assert.AreEqual(12, rows.Length); Assert.AreEqual("s12", rows[0].Target.Id);
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAsync<OperationCanceledException>(() => AdministrationGemini.AnalyzeScopeAsync(first, true, true, "gemini-test", "fixture-key",
            (_, _, _, _) => { sends++; stop.Cancel(); return System.Threading.Tasks.Task.FromResult(Answer(AdministrationGemini.Batch(snapshot, 0))); }, null, stop.Token));
        Assert.AreEqual(5, sends);
        await Assert.ThrowsAsync<HttpRequestException>(() => AdministrationGemini.AnalyzeScopeAsync(first, true, true, "gemini-test", "fixture-key",
            (_, _, _, _) => { sends++; throw new HttpRequestException("Owned offline"); }, null, CancellationToken.None));
        Assert.AreEqual(6, sends);
    }
    [TestMethod]
    public async Task QuotaAfterFifteenBatchesPreservesOnlyValidatedRows()
    {
        var snapshot = Snapshot(520);
        var first = AdministrationGemini.Batch(snapshot, 0);
        Assert.AreEqual(44, first.Pages);
        var calls = 0;
        var quota = new System.IO.InvalidDataException("quota");
        Assert.IsTrue(AdministrationGemini.IsRequestFailure(quota));
        var partial = await Assert.ThrowsExactlyAsync<AdministrationAiPartialException>(() =>
            AdministrationGemini.AnalyzeScopeAsync(first, true, true, "gemini-test", "fixture-key",
                (_, _, _, _) => ++calls == 16 ? throw quota : Task.FromResult(Answer(AdministrationGemini.Batch(snapshot, calls - 1))),
                null, default));
        Assert.AreSame(quota, partial.InnerException);
        Assert.AreEqual(16, calls);
        Assert.AreEqual(180, partial.Rows.Length);
        Assert.AreEqual("s179", partial.Rows[^1].Target.Id);
        await Assert.ThrowsExactlyAsync<System.IO.InvalidDataException>(() =>
            AdministrationGemini.AnalyzeScopeAsync(first, true, true, "gemini-test", "fixture-key",
                (_, _, _, _) => throw quota, null, default));
    }

    [TestMethod]
    public async Task InterruptedWholeScopeRetainsOnlyValidatedBatchesAndResumesRemainingTargets()
    {
        var snapshot = Snapshot(25); var first = AdministrationGemini.Batch(snapshot, 0); var calls = 0;
        var error = await Assert.ThrowsExactlyAsync<AdministrationAiPartialException>(() => AdministrationGemini.AnalyzeScopeAsync(first, true, true, "gemini-test", "fixture-key",
            (_, _, _, _) => { calls++; return calls == 1 ? System.Threading.Tasks.Task.FromResult(Answer(first)) : throw new HttpRequestException("Owned quota/network failure"); }, null, CancellationToken.None));
        Assert.AreEqual(2, calls); Assert.AreEqual(12, error.Rows.Length);
        var seen = error.Rows.Select(r => r.Target.Id).ToHashSet(StringComparer.Ordinal);
        var remaining = snapshot with { Review = new('B', 32), Targets = snapshot.Targets.Where(t => !seen.Contains(t.Id)).ToArray() };
        var rest = await AdministrationGemini.AnalyzeScopeAsync(AdministrationGemini.Batch(remaining, 0), true, true, "gemini-test", "fixture-key",
            (_, _, payload, _) =>
            {
                calls++; using var data = JsonDocument.Parse(payload); var page = data.RootElement.GetProperty("batch").GetInt32() - 1;
                return System.Threading.Tasks.Task.FromResult(Answer(AdministrationGemini.Batch(remaining, page)));
            }, null, CancellationToken.None);
        Assert.AreEqual(4, calls); Assert.AreEqual(13, rest.Length);
        Assert.AreEqual(25, error.Rows.Concat(rest).Select(r => r.Target.Id).Distinct().Count());
    }
    [TestMethod]
    public void QuickReviewPrioritizesEligibleItemsAndDoesNotClaimCompleteCoverage()
    {
        var original = Snapshot(25);
        var locked = Service("Core") with { Publisher = "Microsoft Corporation" };
        original.Targets[0] = new("s0", "Core", locked, null, locked.Advice);
        var ordered = AdministrationGemini.Prioritize(original);
        var first = AdministrationGemini.Batch(ordered, 0);
        Assert.AreEqual(12, first.Targets.Length);
        Assert.IsTrue(first.Targets.All(r => r.Eligible));
        Assert.AreEqual("s0", ordered.Targets[^1].Id);
        Assert.AreEqual("s0", original.Targets[0].Id);
        Assert.AreEqual(25, ordered.Targets.Select(t => t.Id).Distinct().Count());
        using var json = JsonDocument.Parse(first.Payload);
        Assert.IsFalse(json.RootElement.GetProperty("entireInventoryInRequest").GetBoolean());
        Assert.AreEqual(12, json.RootElement.GetProperty("sentItems").GetInt32());
    }

    [TestMethod]
    public void SummaryUsesLatePagesAndRejectsConflictingFreeText()
    {
        var snapshot = Snapshot(49);
        var rows = snapshot.Targets.Select(t => new AdministrationAiAdvice(t, "keep", "unknown", "Giữ", "", Reply: "First page")).ToArray();
        rows[^1] = rows[^1] with { Decision = "manual", Risk = "low", Reason = "Kiểm tra", Impact = "Mất đồng bộ" };
        var summary = AdministrationGemini.Summary(rows);
        StringAssert.Contains(summary, "Owned48");
        StringAssert.Contains(summary, "Mất đồng bộ");
        Assert.DoesNotContain("First page", summary);
        var service = Service() with { Dependents = "OtherService" };
        var batch = AdministrationGemini.Batch(snapshot with { Targets = [new("s0", "Owned", service, null, service.Advice)] }, 0);
        var blocked = AdministrationGemini.Parse(Answer(batch, "disable", "low"), batch);
        Assert.AreEqual("unknown", blocked.Single().Decision);
        Assert.AreEqual("", blocked.Single().Reply);
        Assert.DoesNotContain("Tôi cần biết", AdministrationGemini.Summary(blocked));
    }

    [TestMethod]
    public void ServiceAdviceKeepsTheAnswerButNavigationAndProtectionComeFromNexalyt()
    {
        var photo = Service("Photo") with { Dependents = "Backup" };
        var protectedService = Service("Security") with { Publisher = "Microsoft Corporation" };
        var batch = AdministrationGemini.Batch(Snapshot() with
        {
            Targets = [new("s0", "Photo", photo, null, photo.Advice), new("s1", "Security", protectedService, null, protectedService.Advice)]
        }, 0);
        const string fact = "Nên giữ Photo. Không có số đo cho thấy dịch vụ là nút thắt gây giảm FPS.";
        var answer = Answer(batch).Replace("Tôi cần biết tính năng bạn đang dùng trước khi đề xuất.",
            fact + " Nếu cần hãy dùng nút bật lại trong Nexalyt.", StringComparison.Ordinal);
        var rows = AdministrationGemini.Parse(answer, batch);
        Assert.AreEqual(fact, AdministrationGemini.Summary(rows));
        Assert.AreEqual("keep", rows[1].Decision);
        StringAssert.Contains(rows[1].Reason, "chỉ xem");
        Assert.DoesNotContain("không phù hợp", rows[1].Reason);
        var noReply = answer.Replace(fact + " ", "", StringComparison.Ordinal);
        var local = AdministrationGemini.Summary(AdministrationGemini.Parse(noReply, batch));
        StringAssert.Contains(local, "Backup phụ thuộc vào Photo");
        Assert.DoesNotContain("nút bật lại", local);
        var eligible = AdministrationGemini.Batch(Snapshot(), 0);
        var change = AdministrationGemini.Parse(Answer(eligible, "manual", "low"), eligible);
        StringAssert.Contains(AdministrationGemini.Summary(change), "Khôi phục");
    }

    [TestMethod]
    public void LocalObservationUsesOnlyTheCurrentPageAndNeverLabelsAServiceAsTheCause()
    {
        var stopped = Service("Stopped") with { State = 1, Start = 3 };
        var active = Service("Active") with { Dependents = "SensitiveDependency" };
        var task = TaskItem;
        var text = AdministrationGemini.LocalObservation([
            new("s0", stopped.Display, stopped, null, stopped.Advice),
            new("s1", active.Display, active, null, active.Advice),
            new("t0", task.Name, null, task, task.Advice),
            new("s2", "Unreadable", stopped with { Type = 0 }, null, LocalAdministrationAdvice.Unknown)]);
        StringAssert.Contains(text, "1 nguồn chưa đọc được");
        StringAssert.Contains(text, "1/2 dịch vụ đang chạy");
        StringAssert.Contains(text, "1 dịch vụ có mục khác phụ thuộc");
        StringAssert.Contains(text, "1 tác vụ theo lịch");
        Assert.DoesNotContain("SensitiveDependency", text);
        Assert.DoesNotContain("PrivateAccount", text);
        Assert.DoesNotContain("FPS", text);
    }

    [TestMethod]
    public void ModelCannotUnlockProtectedRowsOrMapUnsupportedActions()
    {
        var protectedService = Service() with { Publisher = "Microsoft Corporation" };
        var delayed = Service("Delayed") with { Delayed = true };
        var task = TaskItem;
        var snapshot = new AdministrationAiSnapshot(new('A', 32),
            [new("s0", "Windows", protectedService, null, protectedService.Advice), new("s1", "Delayed", delayed, null, delayed.Advice), new("t0", task.Name, null, task, task.Advice)], true, "");
        var batch = AdministrationGemini.Batch(snapshot, 0);
        var rows = AdministrationGemini.Parse(Answer(batch, "disable", "low"), batch);
        Assert.AreEqual("keep", rows[0].Decision); Assert.AreEqual("unknown", rows[0].Risk); Assert.IsFalse(rows[0].Target.Eligible);
        Assert.AreEqual("disable", rows[1].Decision); Assert.AreEqual("disable", rows[2].Decision);
        rows = AdministrationGemini.Parse(Answer(batch, "manual", "medium"), batch);
        Assert.AreEqual("unknown", rows[2].Decision);
        rows = AdministrationGemini.Parse(Answer(batch, "enable", "low"), batch);
        Assert.AreEqual("unknown", rows[2].Decision);
    }
    [TestMethod]
    public void ResponseValidationRejectsCrossReviewUnknownDuplicateMissingAndOverlongFields()
    {
        var batch = AdministrationGemini.Batch(Snapshot(2), 0); var answer = Answer(batch);
        foreach (var bad in new[]
        {
            answer.Replace(batch.Snapshot.Review, new string('B', 32), StringComparison.Ordinal),
            answer.Replace("\"s1\"", "\"s0\"", StringComparison.Ordinal),
            answer.Replace("\"s1\"", "\"foreign\"", StringComparison.Ordinal),
            answer.Replace("\"keep\"", "\"run-command\"", StringComparison.Ordinal),
            answer.Replace("\"unknown\"", "\"guaranteed-safe\"", StringComparison.Ordinal),
            answer.Replace("\"decision\":\"keep\"", "\"decision\":\"keep\",\"decision\":\"disable\"", StringComparison.Ordinal),
            answer.Replace("Cần xác định nhu cầu.", new string('x', 221), StringComparison.Ordinal),
            """{"review":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","items":[]}"""
        }) { Assert.Throws<InvalidDataException>(() => AdministrationGemini.Parse(bad, batch)); }
        Assert.Throws<JsonException>(() => AdministrationGemini.Parse("not-json", batch));
    }
    [TestMethod]
    public void ClarifyingQuestionDefersDecisionAndReplyStaysWithinThatOneReviewedTarget()
    {
        var batch = AdministrationGemini.Batch(Snapshot(2), 0);
        var answer = Answer(batch, "disable", "low").Replace("\"question\":\"\"", "\"question\":\"Bạn có cần VPN tự kết nối không?\"", StringComparison.Ordinal);
        var rows = AdministrationGemini.Parse(answer, batch);
        Assert.IsTrue(rows.All(r => r.Decision == "unknown" && r.Risk == "unknown"));
        var follow = AdministrationGemini.FollowUp(batch.Snapshot, rows[1], "Có, tôi cần VPN lúc đăng nhập.");
        Assert.AreEqual(1, follow.Targets.Length); Assert.AreSame(rows[1].Target, follow.Targets[0]);
        Assert.AreNotEqual(batch.Snapshot.Review, follow.Snapshot.Review); StringAssert.Contains(follow.Payload, "VPN");
        Assert.Throws<IOException>(() => AdministrationGemini.FollowUp(batch.Snapshot, rows[0], ""));
        Assert.Throws<IOException>(() => AdministrationGemini.FollowUp(batch.Snapshot, rows[0], new('a', 601)));
        Assert.Throws<IOException>(() => AdministrationGemini.FollowUp(Snapshot(), rows[1], "Reply"));
    }
    [TestMethod]
    public void ChatReplyAllowsParagraphsButRejectsMissingOverlongAndControlCharacters()
    {
        var batch = AdministrationGemini.Batch(Snapshot(), 0);
        var answer = Answer(batch);
        var text = "Tôi sẽ ưu tiên mục ít ảnh hưởng tính năng.\n\nChưa có số đo tiết kiệm RAM; hãy so sánh trước và sau.";
        var response = answer.Replace(JsonSerializer.Serialize("Tôi cần biết tính năng bạn đang dùng trước khi đề xuất.", PlainJson), JsonSerializer.Serialize(text, PlainJson), StringComparison.Ordinal);
        Assert.AreEqual(text, AdministrationGemini.Parse(response, batch).Single().Reply);
        Assert.Throws<InvalidDataException>(() => AdministrationGemini.Parse(response.Replace(JsonSerializer.Serialize(text, PlainJson), JsonSerializer.Serialize(new string('a', 1001), PlainJson), StringComparison.Ordinal), batch));
        Assert.Throws<InvalidDataException>(() => AdministrationGemini.Parse(response.Replace(JsonSerializer.Serialize(text, PlainJson), JsonSerializer.Serialize("Hidden\u0001control", PlainJson), StringComparison.Ordinal), batch));
    }
    [STATestMethod]
    public void CompleteInventoryFollowsBothCursorsAndAdviceSelectionCannotApplyAModelDecision()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var service = Service(); var task = TaskItem; var reads = 0;
        Assert.Throws<IOException>(() => model.CaptureAdministrationAi(false, false, false));
        ProductExperienceTests.PumpFixtureTask(model.ReadAllAdministrationCoreAsync(
            (cursor, _) => { reads++; return cursor is null ? new([service], "next-service", false) : new([service with { Name = "OwnedB" }], null, true); },
            (cursor, _) => { reads++; return cursor is null ? new([task], "next-task", false) : new([task with { Path = @"\Owned\TaskB", Name = "TaskB" }], null, true); }, CancellationToken.None));
        Assert.AreEqual(4, reads); var snapshot = model.CaptureAdministrationAi(false, false, false, true, "Giữ VPN");
        Assert.IsTrue(snapshot.Complete); Assert.AreEqual(4, snapshot.Targets.Length);
        var target = snapshot.Targets.Single(t => t.Service == service);
        Assert.IsTrue(model.SelectAdministrationAiTarget(target)); Assert.AreEqual(service.Start, model.ServiceMode.Value); Assert.IsFalse(model.CanServiceChange);
        var selection = model.CaptureAdministrationAi(false, true, false);
        using var json = JsonDocument.Parse(AdministrationGemini.Batch(selection, 0).Payload);
        Assert.AreEqual(1, selection.Targets.Length);
        Assert.IsFalse(json.RootElement.GetProperty("entireInventoryInRequest").GetBoolean());
        ProductExperienceTests.PumpFixtureTask(model.ReadServicesCoreAsync(_ => [service with { Start = 4 }]));
        Assert.IsFalse(model.AdministrationAiTargetCurrent(target)); Assert.IsFalse(model.SelectAdministrationAiTarget(target));
        var snapshot2 = model.CaptureAdministrationAi(false, false, false); Assert.AreEqual(1, snapshot2.Targets.Length);
    }
    [STATestMethod]
    public void CompleteInventoryStopsOnStalledCursorAndDoesNotSendAnything()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var services = 0; var tasks = 0;
        Assert.Throws<IOException>(() => ProductExperienceTests.PumpFixtureTask(model.ReadAllAdministrationCoreAsync(
            (_, _) => { services++; return new([Service()], "same", false); },
            (_, _) => { tasks++; return new([], null, true); }, CancellationToken.None)));
        Assert.AreEqual(2, services); Assert.AreEqual(0, tasks); Assert.IsFalse(model.TasksFresh);
    }
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        internal int Requests { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) { Requests++; return send(request, cancellationToken); }
    }
    [STATestMethod]
    [DoNotParallelize]
    public void AdvisorFitsSmallFramesWithoutOpeningAWindowOrReadingWindowsInventory()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var view = new ServicesAutorunsView(model); var root = ConfigurationValidationTests.FindRoot();
        foreach (var name in new[] { "Dashboard", "ExpertOptimization" })
        { view.Resources.MergedDictionaries.Add((System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Parse(File.ReadAllText(Path.Combine(root, "src/Nexalyt.Desktop/Themes/" + name + ".xaml")))); }
        var frame = (System.Windows.Controls.Border)view.FindName("AdministrationAiPanel");
        frame.Visibility = System.Windows.Visibility.Visible; // In-memory layout only; no Window/Loaded or native popup.
        var folder = Path.Combine(root, "artifacts/services-tasks-gemini-20261210/render-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        foreach (var size in new[] { new System.Windows.Size(425, 317), new(680, 480), new(1100, 700) })
        {
            view.Measure(size); view.Arrange(new System.Windows.Rect(size)); view.UpdateLayout();
            frame.Measure(new(frame.Width, frame.Height)); frame.Arrange(new(0, 0, frame.Width, frame.Height)); frame.UpdateLayout();
            Assert.IsFalse(view.IsLoaded);
            Assert.IsTrue(frame.ActualWidth <= size.Width && frame.ActualHeight <= size.Height);
            var dock = (System.Windows.Controls.DockPanel)frame.Child;
            var scroll = dock.Children.OfType<System.Windows.Controls.ScrollViewer>().Single();
            Assert.IsTrue(scroll.ViewportWidth > 0); Assert.IsTrue(((System.Windows.FrameworkElement)scroll.Content).DesiredSize.Width <= scroll.ViewportWidth + 1);
            Assert.IsTrue(scroll.ViewportHeight >= 40, "The chat timeline must retain visible space.");
            var footer = (System.Windows.Controls.StackPanel)dock.Children[1];
            var input = (System.Windows.Controls.TextBox)view.FindName("AdministrationChatInput");
            var composer = (System.Windows.Controls.Grid)input.Parent;
            var send = composer.Children.OfType<System.Windows.Controls.WrapPanel>().Single().Children.OfType<System.Windows.Controls.Button>().First();
            var bounds = send.TransformToAncestor(frame).TransformBounds(new System.Windows.Rect(send.RenderSize));
            Assert.IsTrue(bounds.Bottom <= frame.ActualHeight && bounds.Top >= 0, "Send must stay visible without scrolling.");
            var review = footer.Children.OfType<System.Windows.Controls.Expander>().Single();
            review.IsExpanded = true;
            frame.Measure(new(frame.Width, frame.Height)); frame.Arrange(new(0, 0, frame.Width, frame.Height)); frame.UpdateLayout();
            var previewScroll = (System.Windows.Controls.ScrollViewer)review.Content;
            Assert.IsTrue(previewScroll.ViewportHeight >= 40);
            var expanded = send.TransformToAncestor(frame).TransformBounds(new System.Windows.Rect(send.RenderSize));
            Assert.IsTrue(expanded.Bottom <= frame.ActualHeight && expanded.Top >= 0);
            review.IsExpanded = false;
            frame.Measure(new(frame.Width, frame.Height)); frame.Arrange(new(0, 0, frame.Width, frame.Height)); frame.UpdateLayout();
            foreach (var scale in new[] { 1d, 1.5, 2d })
            {
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(frame.Width * scale), (int)Math.Ceiling(frame.Height * scale), 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
                var drawing = new System.Windows.Media.DrawingVisual();
                using (var context = drawing.RenderOpen()) { context.DrawRectangle(new System.Windows.Media.VisualBrush(frame) { Stretch = System.Windows.Media.Stretch.Fill }, null, new System.Windows.Rect(0, 0, frame.ActualWidth, frame.ActualHeight)); }
                bitmap.Render(drawing); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using var output = File.Create(Path.Combine(folder, $"{size.Width}-{size.Height}-{scale}.png")); encoder.Save(output);
            }
        }
        Assert.IsFalse(model.ServicesFresh); Assert.IsFalse(model.TasksFresh);
        view.AddAdministrationMessage("Bạn", "Tôi cần VPN và Docker, nên giữ mục nào?", true);
        var rows = AdministrationGemini.Parse(Answer(AdministrationGemini.Batch(Snapshot(2), 0)), AdministrationGemini.Batch(Snapshot(2), 0));
        view.ShowAdministrationAiResults(rows);
        view.Measure(new(1100, 700)); view.Arrange(new(0, 0, 1100, 700)); view.UpdateLayout();
        var chatDock = (System.Windows.Controls.DockPanel)frame.Child;
        var chatScroll = chatDock.Children.OfType<System.Windows.Controls.ScrollViewer>().Single();
        var messages = (System.Windows.Controls.StackPanel)chatScroll.Content;
        Assert.AreEqual(3, messages.Children.Count);
        var replyBody = (System.Windows.Controls.StackPanel)((System.Windows.Controls.Border)messages.Children[2]).Child;
        var firstCard = replyBody.Children.OfType<System.Windows.Controls.Expander>().Single(); firstCard.IsExpanded = true;
        var firstContent = firstCard.Content;
        view.ShowAdministrationAiResults(rows);
        Assert.AreSame(firstContent, firstCard.Content, "Earlier answers must retain their own result card.");
        foreach (var size in new[] { new System.Windows.Size(425, 317), new(680, 480), new(1100, 700) })
        {
            view.Measure(size); view.Arrange(new System.Windows.Rect(size)); view.UpdateLayout();
            var drawing = new System.Windows.Media.DrawingVisual();
            using (var context = drawing.RenderOpen()) { context.DrawRectangle(new System.Windows.Media.VisualBrush(frame), null, new System.Windows.Rect(0, 0, frame.ActualWidth, frame.ActualHeight)); }
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(frame.ActualWidth), (int)Math.Ceiling(frame.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32); bitmap.Render(drawing);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var output = File.Create(Path.Combine(folder, $"answer-{size.Width}-{size.Height}.png")); encoder.Save(output);
        }
        for (var i = 0; i < 30; i++) { view.AddAdministrationMessage("Bạn", "Owned chat " + i, true); }
        Assert.AreEqual(24, messages.Children.Count);
    }
    [TestMethod]
    [DataRow(HttpStatusCode.TooManyRequests)]
    [DataRow(HttpStatusCode.ServiceUnavailable)]
    [DataRow(HttpStatusCode.BadGateway)]
    [DataRow(HttpStatusCode.InternalServerError)]
    public async Task RealClientQuotaOrBusyResponseStopsAfterOneAttemptAndReportsRetryAfter(HttpStatusCode status)
    {
        using var handler = new Handler((_, _) =>
        {
            var response = new HttpResponseMessage(status);
            response.Headers.RetryAfter = new(TimeSpan.FromSeconds(36));
            return Task.FromResult(response);
        });
        using var client = new GamingGemini(handler, TimeSpan.FromSeconds(5));
        var batch = AdministrationGemini.Batch(Snapshot(520), 0);
        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            AdministrationGemini.AnalyzeScopeAsync(batch, true, true, "gemini-test", "fixture-key",
                client.AskAdministrationAsync, null, default));
        Assert.AreEqual(1, handler.Requests);
        Assert.IsTrue(AdministrationGemini.IsRequestFailure(error));
        StringAssert.Contains(error.Message, "36");
    }

    [TestMethod]
    [DataRow("cancel")]
    [DataRow("disconnect")]
    [DataRow("truncated")]
    [DataRow("malformed")]
    [DataRow("bad-envelope")]
    public async Task InterruptedClientStopsBeforeNextPageAndRetainsValidatedRows(string interruption)
    {
        var batch = AdministrationGemini.Batch(Snapshot(25), 0);
        using var cancel = new CancellationTokenSource();
        var sent = 0;
        using var handler = new Handler((_, token) =>
        {
            sent++;
            if (sent == 2)
            {
                if (interruption == "cancel") { cancel.Cancel(); token.ThrowIfCancellationRequested(); }
                if (interruption == "disconnect") { throw new HttpRequestException("offline"); }
            }
            var answer = sent == 1 ? Answer(batch) : Answer(AdministrationGemini.Batch(batch.Snapshot, 1));
            var reason = sent == 2 && interruption == "truncated" ? "MAX_TOKENS" : "STOP";
            if (sent == 2 && interruption == "malformed") { answer = "{"; }
            var response = sent == 2 && interruption == "bad-envelope" ? "[]" : JsonSerializer.Serialize(
                new { candidates = new[] { new { finishReason = reason, content = new { parts = new[] { new { text = answer } } } } } });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) });
        });
        using var client = new GamingGemini(handler, TimeSpan.FromSeconds(5));
        var partial = await Assert.ThrowsExactlyAsync<AdministrationAiPartialException>(() =>
            AdministrationGemini.AnalyzeScopeAsync(batch, true, true, "gemini-test", "fixture-key",
                client.AskAdministrationAsync, null, cancel.Token));
        Assert.AreEqual(2, sent);
        CollectionAssert.AreEqual(batch.Targets, partial.Rows.Select(r => r.Target).ToArray());
        Assert.IsTrue(AdministrationGemini.IsRequestFailure(partial.InnerException!));
        if (interruption == "truncated") { Assert.IsInstanceOfType<GeminiIncompleteException>(partial.InnerException); }
        if (interruption == "cancel") { Assert.IsInstanceOfType<OperationCanceledException>(partial.InnerException); }
    }

    [TestMethod]
    public void QuestionPreviewMatchesPayloadWithOnlyMostRecentCompleteContext()
    {
        var page = AdministrationGemini.Batch(Snapshot(18), 1);
        var question = new string('x', 600) + " Cần VPN.";
        string[] history = ["older turn " + new string('a', 180), "latest " + new string('b', 180)];
        var prepared = AdministrationGemini.ForQuestion(page, question, history, null);
        Assert.AreNotEqual(page.Snapshot.Review, prepared.Snapshot.Review);
        CollectionAssert.AreEqual(page.Targets, prepared.Targets);
        using var sent = JsonDocument.Parse(prepared.Payload);
        using var preview = JsonDocument.Parse(AdministrationGemini.Preview(prepared));
        Assert.IsTrue(JsonElement.DeepEquals(sent.RootElement, preview.RootElement));
        var needs = sent.RootElement.GetProperty("needs").GetString()!;
        StringAssert.Contains(needs, question);
        StringAssert.Contains(needs, "latest");
        Assert.DoesNotContain("older turn", needs);
        Assert.AreEqual("ok", AdministrationGemini.LimitText("ok🎮", 3));
        Assert.Throws<IOException>(() => AdministrationGemini.ForQuestion(page, new('a', 1001), [], null));
    }

    [STATestMethod]
    [DoNotParallelize]
    public void FullConsentDoesNotSurviveAChangedInventoryRow()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel();
        var services = Enumerable.Range(0, 20).Select(i => Service("Fixture" + i)).ToArray();
        ProductExperienceTests.PumpFixtureTask(model.ReadServicesCoreAsync(_ => services));
        var before = model.CaptureAdministrationAi(false, false, false);
        Assert.AreEqual(20, before.Targets.Length);
        Assert.IsTrue(model.AdministrationAiScopeCurrent(before.Targets));
        // The view sorts names alphabetically. Change the last reviewed row,
        // not the last enumeration result (Fixture19 can be on page 1).
        var after = before.Targets.Select(t => t.Service!).ToArray();
        after[^1] = after[^1] with { Start = 4 };
        ProductExperienceTests.PumpFixtureTask(model.ReadServicesCoreAsync(_ => after));
        Assert.IsFalse(model.AdministrationAiScopeCurrent(before.Targets));
        Assert.IsTrue(model.AdministrationAiScopeCurrent(before.Targets.Take(12).ToArray()));
        Assert.IsFalse(model.AdministrationAiScopeCurrent(before.Targets.Skip(12).ToArray()));
    }

    [TestMethod]
    public void AdviceShowsReviewedTargetAndImpactAndRejectsInventedPerformanceBenefits()
    {
        var batch = AdministrationGemini.Batch(Snapshot(), 0);
        var raw = Answer(batch, "manual", "low").Replace("Tôi cần biết tính năng bạn đang dùng trước khi đề xuất.",
            "Đảm bảo tăng 60 FPS và tiết kiệm 3 GB RAM.", StringComparison.Ordinal);
        var answer = AdministrationGemini.Summary(AdministrationGemini.Parse(raw, batch));
        Assert.DoesNotContain("60 FPS", answer);
        StringAssert.Contains(answer, "Owned0");
        StringAssert.Contains(answer, "Có thể ảnh hưởng tính năng ứng dụng.");
        var conflict = Answer(batch).Replace("Có thể ảnh hưởng tính năng ứng dụng.", "Hãy tắt Owned0 để tối ưu.", StringComparison.Ordinal);
        Assert.DoesNotContain("tắt Owned0", AdministrationGemini.Parse(conflict, batch).Single().Impact);
        var guarantee = Answer(batch).Replace("Tôi cần biết tính năng bạn đang dùng trước khi đề xuất.",
            "Guaranteed 60 FPS gain.", StringComparison.Ordinal);
        Assert.DoesNotContain("60 FPS", AdministrationGemini.Summary(AdministrationGemini.Parse(guarantee, batch)));
    }

    [TestMethod]
    public async Task StructuredTransportKeepsFixedEndpointHeaderKeyNoToolsAndExactReviewedEvidence()
    {
        var batch = AdministrationGemini.Batch(Snapshot(), 0);
        using var handler = new Handler(async (request, token) =>
        {
            Assert.AreEqual("https://generativelanguage.googleapis.com/v1beta/models/gemini-test:generateContent", request.RequestUri!.AbsoluteUri);
            Assert.AreEqual("fixture-key", request.Headers.GetValues("x-goog-api-key").Single());
            var body = await request.Content!.ReadAsStringAsync(token); Assert.IsFalse(body.Contains("fixture-key", StringComparison.Ordinal));
            using var json = JsonDocument.Parse(body);
            var instruction = json.RootElement.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString()!;
            Assert.IsFalse(instruction.Contains(batch.Payload, StringComparison.Ordinal));
            StringAssert.Contains(instruction, "trợ lý quản trị Dịch vụ");
            var user = json.RootElement.GetProperty("contents")[0];
            Assert.AreEqual("user", user.GetProperty("role").GetString());
            var parts = user.GetProperty("parts");
            Assert.AreEqual(2, parts.GetArrayLength());
            Assert.AreEqual(batch.Payload, parts[1].GetProperty("text").GetString());
            Assert.AreEqual("application/json", json.RootElement.GetProperty("generationConfig").GetProperty("responseMimeType").GetString());
            Assert.IsFalse(json.RootElement.TryGetProperty("tools", out _)); Assert.AreEqual(1, json.RootElement.GetProperty("contents").GetArrayLength());
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new { text = Answer(batch) } } } } } })) };
        });
        using var client = new GamingGemini(handler, TimeSpan.FromSeconds(1));
        var result = await AdministrationGemini.AnalyzeAsync(batch, true, "gemini-test", "fixture-key", client.AskAdministrationAsync, CancellationToken.None);
        Assert.AreEqual(1, handler.Requests); Assert.AreEqual(1, result.Length);
    }
}

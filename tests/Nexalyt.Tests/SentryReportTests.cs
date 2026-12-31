using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class SentryReportTests
{
    private const string TestDsn = "https://" + "0123456789abcdef0123456789abcdef@o123.ingest.de.sentry.io/12345";
    private static SentryDestination Destination => SentryDestination.Parse(TestDsn)!;

    [TestMethod]
    public void DestinationRequiresOfficialHttpsRegionalIngestionWithoutSecretsOrRedirects()
    {
        Assert.AreEqual("https://o123.ingest.de.sentry.io/api/12345/envelope/", Destination.Endpoint.AbsoluteUri);
        Assert.IsNotNull(SentryDestination.Parse(TestDsn.Replace(".de.sentry", ".sentry", StringComparison.Ordinal)));
        foreach (var invalid in new[] { TestDsn.Replace("https:", "http:", StringComparison.Ordinal), TestDsn + "?key=secret",
            TestDsn + "#fragment", TestDsn.Replace("@", ":secret@", StringComparison.Ordinal),
            TestDsn.Replace(".sentry.io", ".example.com", StringComparison.Ordinal),
            TestDsn.Replace("/12345", ":8080/12345", StringComparison.Ordinal) })
        { Assert.IsNull(SentryDestination.Parse(invalid)); }
    }

    [TestMethod]
    public void EnvelopeUsesExactUtf8LengthsOneFeedbackItemAndReviewedAttachmentBytes()
    {
        var file = new SupportAttachment("PRIVATE-NAME.log", "attachment-01.log", Encoding.UTF8.GetBytes("owned synthetic log"));
        var package = SupportReport.Preview("feedback", "Góp ý thử — synthetic", false, [file]);
        var prepared = SentryReportClient.Prepare(package, Destination);
        var items = ReadItems(prepared.Bytes);
        Assert.HasCount(2, items); Assert.AreEqual("feedback", items[0].Type); Assert.AreEqual("attachment", items[1].Type);
        using var json = JsonDocument.Parse(items[0].Bytes);
        Assert.AreEqual("Góp ý thử — synthetic", json.RootElement.GetProperty("contexts").GetProperty("feedback").GetProperty("message").GetString());
        Assert.IsFalse(json.RootElement.TryGetProperty("user", out _)); Assert.IsFalse(json.RootElement.TryGetProperty("request", out _));
        CollectionAssert.AreEqual(file.Bytes, items[1].Bytes);
        Assert.IsFalse(Encoding.UTF8.GetString(prepared.Bytes).Contains("PRIVATE-NAME", StringComparison.Ordinal));
        package.Attachments[0].Bytes[0] ^= 1;
        Assert.ThrowsExactly<InvalidDataException>(() => SentryReportClient.Prepare(package, Destination));
    }

    [TestMethod]
    public void MissingCloseIsReviewableWithoutInterruptingStartupOrBorrowingSensors()
    {
        using var owned = new OwnedSession();
        owned.Session.Dispose();
        var path = Path.Combine(owned.Root.FullName, "support-session-v1.json");
        var now = DateTimeOffset.UtcNow;
        var old = new SupportState(2, "running", [new(now.AddHours(-4), "opened")]);
        File.WriteAllText(path, JsonSerializer.Serialize(old));
        owned.Reopen();
        Assert.IsTrue(owned.Session.PreviousInterrupted);
        var marker = owned.Session.Incidents.Single();
        Assert.AreEqual("previous-interrupted", marker.Category);
        Assert.IsNull(marker.PreviousVersion);
        Assert.IsNull(marker.SourcesAtFailure);
        Assert.IsNull(owned.Session.PendingIncident(now.AddMinutes(1), automatic: true));
        owned.Session.SetDisposition(marker.Id, "deferred");
        Assert.IsNull(owned.Session.PendingIncident(now.AddDays(2), automatic: true));

        owned.Session.Dispose();
        var live = SupportIncident.Create("live-interrupted", null, now);
        File.WriteAllText(path, JsonSerializer.Serialize(old with { SessionVersion = "1.0.7-rc.15", Incidents = [live] }));
        owned.Reopen();
        var upgrade = owned.Session.Incidents[^1];
        Assert.AreEqual("1.0.7-rc.15", upgrade.PreviousVersion);
        Assert.AreEqual(ReleaseDistribution.CurrentVersion, upgrade.Version);
        StringAssert.Contains(SupportReport.Describe(SupportReport.Preview("problem", "owned", true, [], upgrade)), "1.0.7-rc.15");
        Assert.AreEqual(live.Id, owned.Session.PendingIncident(now.AddMinutes(1), automatic: true)!.Id);
        owned.Session.Capture("app-crash", new InvalidOperationException("owned"));
        owned.Reopen();
        Assert.AreEqual("app-crash", owned.Session.PendingIncident(now.AddMinutes(1), automatic: true)!.Category);
    }

    [TestMethod]
    public void LateReceiptDoesNotReopenClosedSessionAndFatalFaultStillWins()
    {
        using var owned = new OwnedSession();
        var key = new string('A', 64);
        var id = Guid.NewGuid().ToString("N");
        Assert.AreEqual("Reserved", owned.Session.Reserve(key, id, DateTimeOffset.UtcNow));
        owned.Session.Record("closed");
        Assert.IsTrue(owned.Session.Complete(key, id, "accepted", DateTimeOffset.UtcNow));
        owned.Session.Record("closed");
        owned.Reopen();
        Assert.AreEqual(1, owned.Session.Events.Count(item => item.Code == "closed"));
        Assert.AreEqual("accepted", owned.Session.Delivery(key)!.State);
        Assert.IsFalse(owned.Session.PreviousInterrupted);
        owned.Session.Record("closed");
        owned.Session.Record("unhandled");
        owned.Reopen();
        var fault = owned.Session.PendingIncident(DateTimeOffset.UtcNow, automatic: true);
        Assert.IsNotNull(fault);
        Assert.IsTrue(fault.PreviousFault);
        Assert.AreEqual(ReleaseDistribution.CurrentVersion, fault.PreviousVersion);
    }

    [TestMethod]
    public void DeferredOlderInterruptionRemainsAvailableWithoutBlockingStartup()
    {
        var old = SupportIncident.Create("previous-interrupted", null, DateTimeOffset.UtcNow.AddDays(-2)) with
        { Version = "1.0.4", Disposition = "deferred", RemindUtc = DateTimeOffset.UtcNow.AddDays(-1) };
        var current = SupportSourceState.Current;
        Assert.IsTrue(old.Valid);
        Assert.IsFalse(old.CanPrompt(current));
        Assert.IsTrue((old with { Version = ReleaseDistribution.CurrentVersion }).CanPrompt(current));
        Assert.IsTrue((old with { Version = "unknown" }).CanPrompt(current));
        Assert.IsTrue((old with { Disposition = "pending" }).CanPrompt(current));
        Assert.IsTrue((old with { Category = "app-crash" }).CanPrompt(current));
        StringAssert.Contains(SupportReport.Describe(SupportReport.Preview("problem", "owned", true, [], old)), "1.0.4");
    }

    [TestMethod]
    public void SavedIconCrashRetainsItsOwnVersionAndTimeAcrossUpgrade()
    {
        var when = new DateTimeOffset(2026, 1, 12, 9, 30, 0, TimeSpan.Zero);
        var incident = SupportIncident.Create("app-crash", new InvalidDataException("owned"), when) with
        {
            Version = "1.0.0", LastUtc = when.AddMinutes(2), Count = 2,
            Frames = ["Nexalyt.Desktop.ApplicationIcons.FromResources",
                "Nexalyt.Desktop.MaintenanceView+<AppIconLoaded>d__90.MoveNext"]
        };
        Assert.IsTrue(incident.Valid);
        Assert.IsFalse(incident.CanPrompt(SupportSourceState.Current));
        Assert.IsTrue((incident with { Version = ReleaseDistribution.CurrentVersion }).CanPrompt(SupportSourceState.Current));
        Assert.IsTrue((incident with { Frames = [] }).CanPrompt(SupportSourceState.Current));
        Assert.IsTrue((incident with { Version = "unknown" }).CanPrompt(SupportSourceState.Current));
        Assert.IsTrue((incident with { ExceptionType = "System.OutOfMemoryException" }).CanPrompt(SupportSourceState.Current));

        var package = SupportReport.Preview("problem", "owned", true, [], incident);
        var text = SupportReport.Describe(package);
        StringAssert.Contains(text, "1.0.0");
        StringAssert.Contains(text, "2026-01-12T09:30:00");
        StringAssert.Contains(text, "2026-01-12T09:32:00");
        Assert.IsTrue(text.IndexOf("1.0.0", StringComparison.Ordinal) < text.IndexOf(ReleaseDistribution.CurrentVersion, StringComparison.Ordinal));
        var message = ReadItems(SentryReportClient.Prepare(package, Destination).Bytes)[0];
        using var json = JsonDocument.Parse(message.Bytes);
        Assert.AreEqual("Nexalyt@1.0.0", json.RootElement.GetProperty("release").GetString());
        var hidden = SupportReport.Preview("problem", "owned", false, [], incident);
        Assert.IsFalse(SupportReport.Describe(hidden).Contains("2026-01-12T09:30:00", StringComparison.Ordinal));
        Assert.IsFalse(package.Preview.Contains("SavedLabel", StringComparison.Ordinal));

        using var owned = new OwnedSession();
        owned.Session.Dispose();
        File.WriteAllText(Path.Combine(owned.Root.FullName, "support-session-v1.json"),
            JsonSerializer.Serialize(new SupportState(2, "closed", []) { Incidents = [incident] }));
        owned.Reopen();
        Assert.IsNull(owned.Session.PendingIncident(DateTimeOffset.UtcNow));
        Assert.AreEqual(incident.Id, owned.Session.Incidents.Single().Id);
        owned.Reopen(); // The new session really did stop without a clean close.
        Assert.AreEqual("previous-interrupted", owned.Session.PendingIncident(DateTimeOffset.UtcNow)!.Category);
        owned.Session.Capture("app-crash", new InvalidDataException("owned"));
        Assert.AreEqual("app-crash", owned.Session.PendingIncident(DateTimeOffset.UtcNow)!.Category);
    }

    [TestMethod]
    public void TwoDeferredLegacyIconCrashesRemainReviewableWithoutStartupPrompts()
    {
        using var owned = new OwnedSession();
        var now = DateTimeOffset.UtcNow;
        var first = SupportIncident.Create("app-crash", new InvalidDataException(), now.AddDays(-6)) with
        {
            Version = "1.0.0", Disposition = "deferred", RemindUtc = now.AddDays(1),
            Frames = ["Nexalyt.Desktop.ApplicationIcons.FromResources",
                "Nexalyt.Desktop.ApplicationIcons.FromPortableExecutable", "Nexalyt.Desktop.ApplicationIcons.Read",
                "Nexalyt.Desktop.MaintenanceView+<ReadAppIconAsync>d__91.MoveNext",
                "Nexalyt.Desktop.MaintenanceView+<AppIconLoaded>d__90.MoveNext", "Nexalyt.Desktop.App.Main"]
        };
        var second = first with { Id = Guid.NewGuid().ToString("N"), Fingerprint = new string('A', 64),
            FirstUtc = first.FirstUtc.AddSeconds(7), LastUtc = first.LastUtc.AddSeconds(7) };
        owned.Session.Dispose();
        File.WriteAllText(Path.Combine(owned.Root.FullName, "support-session-v1.json"),
            JsonSerializer.Serialize(new SupportState(2, "closed", []) { Incidents = [first, second] }));
        foreach (var clock in new[] { now, now.AddDays(2), now.AddDays(7) })
        {
            owned.Reopen();
            Assert.IsTrue(owned.Session.Available);
            Assert.IsFalse(owned.Session.PreviousInterrupted);
            Assert.IsNull(owned.Session.PendingIncident(clock));
            Assert.HasCount(2, owned.Session.Incidents);
            foreach (var saved in owned.Session.Incidents)
            {
                Assert.AreEqual("deferred", saved.Disposition);
                Assert.AreEqual(first.RemindUtc, saved.RemindUtc);
                Assert.IsTrue(SupportReport.IncidentLog(saved, 1).Bytes.Length > 0);
            }
            owned.Session.Record("closed");
        }
    }

    [STATestMethod]
    public void SupportPromptIdentifiesStoredIncidentBeforeExpandingDetails()
    {
        var view = new SupportView();
        var incident = SupportIncident.Create("app-crash", new InvalidDataException("owned"), DateTimeOffset.UtcNow)
            with { Version = "1.0.0" };
        view.PrepareIncident(incident, readyToSend: true);
        var summary = (System.Windows.Controls.TextBlock)view.FindName("ReviewSummary");
        StringAssert.Contains(summary.Text, incident.Origin);
        var preview = (System.Windows.Controls.TextBox)view.FindName("ReportPreview");
        StringAssert.Contains(preview.Text, "1.0.0");
        var files = (System.Windows.Controls.ListBox)view.FindName("ReviewAttachments");
        Assert.AreEqual(1, files.Items.Count);
        ((System.Windows.Controls.CheckBox)view.FindName("IncludeDiagnostics")).IsChecked = false;
        Assert.AreEqual(0, files.Items.Count);
        view.PrepareIncident(incident, readyToSend: true);
        var next = SupportIncident.Create("live-interrupted", null, DateTimeOffset.UtcNow);
        view.PrepareIncident(next);
        Assert.AreEqual(0, files.Items.Count);
        Assert.AreEqual(next.Summary, ((System.Windows.Controls.TextBox)view.FindName("Description")).Text);
    }

    [TestMethod]
    public void IncidentProjectionExcludesMessagesPathsAndHonorsDiagnosticConsent()
    {
        var incident = SupportIncident.Create("app-crash", new InvalidOperationException(@"SECRET-CANARY C:\Users\PRIVATE\file key=abc"), DateTimeOffset.UtcNow);
        Assert.IsTrue(incident.Valid);
        var omitted = SupportReport.Preview("problem", "owned synthetic", false, [], incident);
        using (var json = JsonDocument.Parse(omitted.Manifest)) { Assert.AreEqual(JsonValueKind.Null, json.RootElement.GetProperty("Incident").ValueKind); }
        var included = SupportReport.Preview("problem", "owned synthetic", true, [], incident);
        var item = ReadItems(SentryReportClient.Prepare(included, Destination).Bytes).Single();
        Assert.AreEqual("event", item.Type);
        var text = Encoding.UTF8.GetString(item.Bytes);
        Assert.IsFalse(text.Contains("SECRET-CANARY", StringComparison.Ordinal)); Assert.IsFalse(text.Contains("PRIVATE", StringComparison.Ordinal));
        using var body = JsonDocument.Parse(item.Bytes);
        Assert.AreEqual("System.InvalidOperationException", body.RootElement.GetProperty("exception").GetProperty("values")[0].GetProperty("type").GetString());
    }

    [TestMethod]
    public async Task ConsentAndDurableReservationPrecedeAnyRequestAndReceiptSurvivesReopen()
    {
        using var owned = new OwnedSession(); var package = SupportReport.Preview("problem", "owned receipt", false, []);
        var prepared = SentryReportClient.Prepare(package, Destination); var calls = 0;
        using var handler = new Handler((request, _) =>
        {
            calls++; Assert.AreEqual(Destination.Endpoint, request.RequestUri);
            Assert.AreEqual("sending", owned.Session.Delivery(prepared.Key)!.State);
            Assert.IsNull(request.Headers.Authorization);
            return Task.FromResult(Response(HttpStatusCode.OK, "{\"id\":\"" + prepared.Id + "\"}"));
        });
        var refused = await SentryReportClient.SendAsync(package, false, owned.Session, CancellationToken.None, handler, Destination);
        Assert.AreEqual("ConsentRequired", refused.State); Assert.AreEqual(0, calls);
        var accepted = await SentryReportClient.SendAsync(package, true, owned.Session, CancellationToken.None, handler, Destination);
        Assert.AreEqual("Accepted", accepted.State); Assert.AreEqual(prepared.Id, accepted.Receipt); Assert.AreEqual(1, calls);
        owned.Reopen();
        var duplicate = await SentryReportClient.SendAsync(package, true, owned.Session, CancellationToken.None, handler, Destination);
        Assert.AreEqual("AlreadyAccepted", duplicate.State); Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task HttpSuccessWithoutMatchingRemoteReceiptNeverClaimsAcceptance()
    {
        foreach (var body in new[] { "", "{}", "<html>ok</html>", "{\"id\":\"" + Guid.NewGuid().ToString("N") + "\"}", new string('x', 4097) })
        {
            using var owned = new OwnedSession(); var package = SupportReport.Preview("problem", "owned uncertain", false, []);
            using var handler = new Handler((_, _) => Task.FromResult(Response(HttpStatusCode.OK, body)));
            var result = await SentryReportClient.SendAsync(package, true, owned.Session, CancellationToken.None, handler, Destination);
            Assert.AreEqual("Unverified", result.State);
            Assert.AreEqual("unknown", owned.Session.Delivery(SentryReportClient.Prepare(package, Destination).Key)!.State);
        }
    }

    [TestMethod]
    public async Task ServerRejectionRateLimitsAndNetworkFailureNeverAutoRetry()
    {
        foreach (var (code, expected) in new[] { (HttpStatusCode.BadRequest, "Rejected"), (HttpStatusCode.Forbidden, "Rejected"),
            (HttpStatusCode.InternalServerError, "Unverified"), (HttpStatusCode.TooManyRequests, "RateLimited") })
        {
            using var owned = new OwnedSession(); var calls = 0;
            using var handler = new Handler((_, _) => { calls++; return Task.FromResult(Response(code, "{}")); });
            var result = await SentryReportClient.SendAsync(SupportReport.Preview("problem", "owned rejection", false, []), true, owned.Session, CancellationToken.None, handler, Destination);
            Assert.AreEqual(expected, result.State); Assert.AreEqual(1, calls);
        }
        using var offline = new OwnedSession();
        using var disconnected = new Handler((_, _) => throw new HttpRequestException("fixture offline"));
        Assert.AreEqual("Offline", (await SentryReportClient.SendAsync(SupportReport.Preview("problem", "owned offline", false, []), true,
            offline.Session, CancellationToken.None, disconnected, Destination)).State);
    }

    [TestMethod]
    public async Task RelevantQuotaHeaderOnHttp200IsNotReceiptAndBackoffPersists()
    {
        using var owned = new OwnedSession(); var package = SupportReport.Preview("problem", "owned quota", false, []);
        using var handler = new Handler((_, _) =>
        {
            var response = Response(HttpStatusCode.OK, "{}"); response.Headers.Add("X-Sentry-Rate-Limits", "120:error;attachment:organization");
            return Task.FromResult(response);
        });
        Assert.AreEqual("RateLimited", (await SentryReportClient.SendAsync(package, true, owned.Session, CancellationToken.None, handler, Destination)).State);
        owned.Reopen();
        Assert.AreEqual("RateLimited", owned.Session.Reserve(new string('A', 64), Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow.AddSeconds(61)));
    }

    [TestMethod]
    public async Task DeadlineCancellationAndConcurrentSendDoNotClaimReceiptOrRepeatRequest()
    {
        using var owned = new OwnedSession(); var package = SupportReport.Preview("problem", "owned timeout", false, []);
        using var handler = new Handler(async (_, token) => { await Task.Delay(Timeout.InfiniteTimeSpan, token); return Response(HttpStatusCode.OK, "{}"); });
        var result = await SentryReportClient.SendAsync(package, true, owned.Session, CancellationToken.None, handler, Destination, TimeSpan.FromMilliseconds(30));
        Assert.AreEqual("Timeout", result.State);
        using var cancelled = new OwnedSession(); using var stop = new CancellationTokenSource(); stop.Cancel();
        Assert.AreEqual("Cancelled", (await SentryReportClient.SendAsync(package, true, cancelled.Session, stop.Token, handler, Destination)).State);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var active = new OwnedSession(); using var activeStop = new CancellationTokenSource();
        using var slow = new Handler(async (_, token) => { entered.SetResult(); await Task.Delay(Timeout.InfiniteTimeSpan, token); return Response(HttpStatusCode.OK, "{}"); });
        var pending = SentryReportClient.SendAsync(package, true, active.Session, activeStop.Token, slow, Destination);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual("Busy", (await SentryReportClient.SendAsync(package, true, active.Session, CancellationToken.None, slow, Destination)).State);
        activeStop.Cancel(); Assert.AreEqual("Cancelled", (await pending).State);
    }

    [TestMethod]
    public void LocalQuotaIsFivePerRollingDayAndSurvivesRestart()
    {
        using var owned = new OwnedSession(); var start = DateTimeOffset.UtcNow.AddMinutes(-10);
        for (var i = 0; i < 5; i++)
        { Assert.AreEqual("Reserved", owned.Session.Reserve(new string((char)('A' + i), 64), Guid.NewGuid().ToString("N"), start.AddMinutes(i))); }
        owned.Reopen();
        Assert.AreEqual("RateLimited", owned.Session.Reserve(new string('F', 64), Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow));
        Assert.AreEqual("Reserved", owned.Session.Reserve(new string('F', 64), Guid.NewGuid().ToString("N"), start.AddDays(1).AddMinutes(5)));
    }

    [TestMethod]
    public void StartupIncidentsKeepDistinctSafeCausesAndTheLatestFailedSnapshot()
    {
        using var owned = new OwnedSession();
        SupportSourceState.StartupFailure("DeploymentMissing", owned.Session);
        var missing = owned.Session.Incidents.Single();
        SupportSourceState.StartupFailure("DeploymentAccessDenied", owned.Session);
        Assert.HasCount(2, owned.Session.Incidents);
        var denied = owned.Session.Incidents[^1]; Assert.AreNotEqual(missing.Fingerprint, denied.Fingerprint);
        owned.Session.SetDisposition(missing.Id, "deferred");
        var deferred = owned.Session.Incidents.Single(i => i.Id == missing.Id);
        SupportSourceState.UpdateSensors("Ready");
        SupportSourceState.StartupFailure("DeploymentMissing", owned.Session);
        var repeated = owned.Session.Incidents.Single(i => i.Id == missing.Id);
        Assert.AreEqual(2, repeated.Count); Assert.AreEqual(missing.FirstUtc, repeated.FirstUtc);
        Assert.AreEqual("Ready", repeated.SourcesAtFailure!.Sensors);
        Assert.AreEqual("DeploymentMissing", repeated.SourcesAtFailure.DeploymentFailure);
        Assert.AreEqual(deferred.Disposition, repeated.Disposition); Assert.AreEqual(deferred.RemindUtc, repeated.RemindUtc);
        SupportSourceState.UpdateSensors("Failed");
        Assert.AreEqual("Ready", repeated.SourcesAtFailure.Sensors, "Subsequent state is not substituted into a captured failure.");
        owned.Session.Record("closed"); owned.Reopen();
        Assert.AreEqual("DeploymentMissing", owned.Session.Incidents.Single(i => i.Id == missing.Id).SourcesAtFailure!.DeploymentFailure);
        var payload = Encoding.UTF8.GetString(SupportReport.IncidentLog(repeated, 1).Bytes);
        StringAssert.Contains(payload, "DeploymentMissing"); Assert.IsFalse(payload.Contains("PRIVATE-CANARY", StringComparison.Ordinal));
    }

    [TestMethod]
    public void InactiveUiPreviewDoesNotRepeatTheSuppliedLegacyStartupIncidentOrEraseItsHistory()
    {
        using var owned = new OwnedSession();
        var legacy = new SupportIncident("00112233445566778899aabbccddeeff", "414C9124EC3DEDE6FC82DEE55E2A83502F1245447718F6568053A328FA3992A9",
            "startup-error", "NotRecorded", 0, [], DateTimeOffset.Parse("2026-01-01T00:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture),
            DateTimeOffset.Parse("2026-01-02T00:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture), "1.0.0", 22, "deferred",
            DateTimeOffset.Parse("2026-01-01T12:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture))
        { SourcesAtFailure = new("NotStarted", "NotStarted", null, null) };
        Assert.IsTrue(legacy.Valid);
        owned.Session.Dispose();
        File.WriteAllText(Path.Combine(owned.Root.FullName, "support-session-v1.json"), JsonSerializer.Serialize(new SupportState(1, "closed", []) { Incidents = [legacy] }));
        owned.Reopen();
        SupportSourceState.StartupFailure("PreviewNotActivated", owned.Session);
        Assert.IsNull(owned.Session.PendingIncident(DateTimeOffset.UtcNow.AddDays(2)));
        var preserved = owned.Session.Incidents.Single();
        Assert.AreEqual(legacy.Id, preserved.Id); Assert.AreEqual(legacy.Fingerprint, preserved.Fingerprint); Assert.AreEqual(22, preserved.Count);
        Assert.AreEqual(legacy.FirstUtc, preserved.FirstUtc); Assert.AreEqual(legacy.LastUtc, preserved.LastUtc);
        Assert.AreEqual(legacy.Disposition, preserved.Disposition); Assert.AreEqual(legacy.RemindUtc, preserved.RemindUtc);
        Assert.IsNull(preserved.SourcesAtFailure!.DeploymentFailure, "Do not re-label an old unknown failure as a proven preview state.");
        Assert.IsTrue(SupportReport.IncidentLog(owned.Session.Incidents.Single(), 1).Bytes.Length > 0, "Manual reporting remains available.");
        SupportSourceState.StartupFailure("DeploymentMissing", owned.Session);
        var actual = owned.Session.PendingIncident(DateTimeOffset.UtcNow.AddDays(2)); Assert.IsNotNull(actual);
        Assert.AreNotEqual(legacy.Id, actual.Id); Assert.AreEqual("DeploymentMissing", actual.SourcesAtFailure!.DeploymentFailure);
        Assert.IsNull(owned.Session.PendingIncident(DateTimeOffset.UtcNow.AddDays(2), owned.Session.Incidents.Select(i => i.Id).ToHashSet()));
    }

    [TestMethod]
    public void CrashMarkerPromptsAfterReopenAndNeverStoresRawErrorOrSendsAnything()
    {
        using var owned = new OwnedSession();
        owned.Session.Capture("app-crash", new InvalidOperationException("PRIVATE-CANARY"));
        owned.Session.Capture("app-crash", new InvalidOperationException("PRIVATE-CANARY"));
        owned.Session.Capture("background-error", new OperationCanceledException());
        var incident = owned.Session.Incidents.Single(); Assert.AreEqual(2, incident.Count);
        owned.Reopen(); Assert.IsTrue(owned.Session.PreviousInterrupted);
        Assert.AreEqual(incident.Id, owned.Session.PendingIncident(DateTimeOffset.UtcNow)!.Id);
        Assert.IsFalse(File.ReadAllText(Path.Combine(owned.Root.FullName, "support-session-v1.json")).Contains("PRIVATE-CANARY", StringComparison.Ordinal));
        owned.Session.SetDisposition(incident.Id, "deferred"); Assert.IsNull(owned.Session.PendingIncident(DateTimeOffset.UtcNow));
        owned.Session.Record("closed"); owned.Reopen();
        Assert.AreEqual(incident.Id, owned.Session.PendingIncident(DateTimeOffset.UtcNow.AddDays(2))!.Id);
        owned.Session.SetDisposition(incident.Id, "declined"); owned.Session.Record("closed"); owned.Reopen();
        Assert.IsNull(owned.Session.PendingIncident(DateTimeOffset.UtcNow.AddDays(2)));
    }

    [TestMethod]
    public void ANewFailureAfterAnAcceptedReportCanBeReviewedWithoutReusingTheOldReceipt()
    {
        using var owned = new OwnedSession();
        owned.Session.Capture("background-error", new InvalidOperationException("owned"));
        var first = owned.Session.Incidents.Single(); owned.Session.SetDisposition(first.Id, "sent");
        owned.Session.Capture("background-error", new InvalidOperationException("owned"));
        var second = owned.Session.Incidents.Single(); Assert.AreNotEqual(first.Id, second.Id);
        Assert.AreEqual(first.Fingerprint, second.Fingerprint);
        Assert.AreEqual(second.Id, owned.Session.PendingIncident(DateTimeOffset.UtcNow)!.Id);
        var a = SentryReportClient.Prepare(SupportReport.Preview("problem", "same reviewed description", true, [], first), Destination);
        var b = SentryReportClient.Prepare(SupportReport.Preview("problem", "same reviewed description", true, [], second), Destination);
        Assert.AreNotEqual(a.Key, b.Key);
    }

    [STATestMethod]
    public void ActualSupportViewRequiresReviewAndEditingInvalidatesSendPermission()
    {
        var view = new SupportView();
        var send = (System.Windows.Controls.Button)view.FindName("SendButton");
        var export = (System.Windows.Controls.Button)view.FindName("ExportButton");
        var description = (System.Windows.Controls.TextBox)view.FindName("Description");
        Assert.IsFalse(send.IsEnabled); Assert.IsFalse(export.IsEnabled);
        description.Text = "owned UI review; no network";
        ((System.Windows.Controls.Button)view.FindName("PreviewButton")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.IsTrue(send.IsEnabled); Assert.IsTrue(export.IsEnabled);
        Assert.AreEqual(System.Windows.Visibility.Visible, ((System.Windows.Controls.Border)view.FindName("ReviewCard")).Visibility);
        Assert.AreEqual("owned UI review; no network", ((System.Windows.Controls.TextBlock)view.FindName("ReviewDescription")).Text);
        description.Text += " changed"; Assert.IsFalse(send.IsEnabled); Assert.IsFalse(export.IsEnabled);
        Assert.IsNotNull(SentryReportClient.Destination);
    }

    [STATestMethod]
    public void IncidentInvitationHasItsOwnThemeAndDoesNotDependOnOwnerResourceInheritance()
    {
        var owner = new System.Windows.Window(); owner.Show();
        try
        {
            var prompt = new SupportPrompt(owner, SupportIncident.Create("previous-interrupted", null, DateTimeOffset.UtcNow));
            prompt.Show(); prompt.UpdateLayout();
            Assert.AreEqual(SupportPromptChoice.Later, prompt.Choice);
            Assert.IsNotNull(prompt.FindResource("Nexalyt.ActionButton")); Assert.IsNotNull(prompt.Background);
            Assert.IsInstanceOfType<System.Windows.Controls.ScrollViewer>(prompt.Content);
            var grid = (System.Windows.Controls.Grid)((System.Windows.Controls.ScrollViewer)prompt.Content).Content;
            var report = grid.Children.OfType<SupportView>().Single();
            Assert.AreEqual(System.Windows.Visibility.Visible, ((System.Windows.FrameworkElement)report.FindName("ReviewCard")).Visibility);
            Assert.IsTrue(((System.Windows.Controls.Button)report.FindName("SendButton")).IsEnabled);
            Assert.AreEqual(1, ((System.Windows.Controls.ListBox)report.FindName("ReviewAttachments")).Items.Count);
            Assert.AreEqual(System.Windows.Visibility.Collapsed, ((System.Windows.FrameworkElement)report.FindName("ComposeGrid")).Visibility);
            prompt.Close(); // No button raised, no request or live report sent.
        }
        finally { owner.Close(); }
    }

    [TestMethod]
    public void ErrorSnapshotAndAutomaticLogSurviveReopenWithoutPrivateErrorMessages()
    {
        using var owned = new OwnedSession(); var notifications = 0;
        owned.Session.IncidentCaptured += () => notifications++;
        SupportSourceState.UpdateSensors("Failed"); SupportSourceState.SensorFailure(new IOException("SensorFrameLimit"));
        owned.Session.Capture("sensor-error", new IOException("PRIVATE-CANARY C:\\private\\secret"));
        var incident = owned.Session.Incidents.Single(); Assert.AreEqual(1, notifications);
        SupportSourceState.UpdateSensors("Ready");
        Assert.AreEqual("Failed", incident.SourcesAtFailure!.Sensors);
        owned.Reopen();
        var restored = owned.Session.Incidents.Single(i => i.Category == "sensor-error"); Assert.AreEqual("SensorFrameLimit", restored.SourcesAtFailure!.SensorFailure);
        var log = SupportReport.IncidentLog(restored, 1);
        CollectionAssert.AreEqual(log.Bytes, SupportReport.IncidentLog(restored, 1).Bytes);
        var text = Encoding.UTF8.GetString(log.Bytes);
        StringAssert.Contains(text, "SensorFrameLimit"); StringAssert.Contains(text, "System.IO.IOException");
        Assert.IsFalse(text.Contains("PRIVATE-CANARY", StringComparison.Ordinal)); Assert.IsFalse(text.Contains("C:\\private", StringComparison.Ordinal));
        var hostile = restored with { SourcesAtFailure = restored.SourcesAtFailure with { Live = "PRIVATE-CANARY", SensorFailure = "C:\\private" } };
        Assert.IsFalse(Encoding.UTF8.GetString(SupportReport.IncidentLog(hostile, 1).Bytes).Contains("PRIVATE-CANARY", StringComparison.Ordinal));
    }

    [STATestMethod]
    public void SupportComposerStacksAtSmallWidthWithoutMovingTheSendActionOffPage()
    {
        var view = new SupportView(); var window = new System.Windows.Window { Content = view, Width = 650, Height = 780 };
        try
        {
            window.Show(); window.UpdateLayout();
            Assert.IsTrue(((System.Windows.FrameworkElement)view.FindName("SendActions")).ActualWidth <= view.ActualWidth);
            Assert.IsTrue(((System.Windows.Controls.TextBlock)view.FindName("ConnectionStatus")).IsVisible);
            Assert.AreEqual(System.Windows.Visibility.Visible, ((System.Windows.Controls.Button)view.FindName("PreviewButton")).Visibility);
            Assert.AreEqual(System.Windows.Visibility.Collapsed, ((System.Windows.Controls.Button)view.FindName("SendButton")).Visibility);
        }
        finally { window.Close(); }
    }

    [TestMethod]
    public void OwnedLocalLogIsReadyForThePickerWithoutPrivateMessagesOrAnUnboundedLogStore()
    {
        var root = Directory.CreateTempSubdirectory("Nexalyt-owned-ready-log-");
        try
        {
            var incident = SupportIncident.Create("app-crash", new InvalidOperationException("PRIVATE-CANARY"), DateTimeOffset.UtcNow);
            var path = SupportReport.PrepareLocalLog(root.FullName, incident);
            Assert.AreEqual(Path.Combine(root.FullName, "SupportLogs"), Path.GetDirectoryName(path));
            var text = File.ReadAllText(path); Assert.IsTrue(text.StartsWith("Nexalyt diagnostic log", StringComparison.Ordinal));
            Assert.IsFalse(text.Contains("PRIVATE-CANARY", StringComparison.Ordinal)); Assert.IsFalse(text.Contains("Sentry", StringComparison.Ordinal));
            Assert.IsTrue(text.Contains("System.InvalidOperationException", StringComparison.Ordinal));
            for (var i = 0; i < 31; i++) { File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, i + ".log"), "owned control"); }
            Assert.ThrowsExactly<InvalidDataException>(() => SupportReport.PrepareLocalLog(root.FullName, incident));
            Assert.AreEqual(text, File.ReadAllText(path));
        }
        finally { root.Delete(true); }
    }

    [STATestMethod]
    public void DeliveryOutcomeShowsOneClearPanelAndNeverMistakesAnUnknownReceiptForSuccess()
    {
        var view = new SupportView(); ((System.Windows.Controls.TextBox)view.FindName("Description")).Text = "owned UI result fixture";
        ((System.Windows.Controls.Button)view.FindName("PreviewButton")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.AreEqual(System.Windows.Visibility.Collapsed, ((System.Windows.FrameworkElement)view.FindName("ComposeGrid")).Visibility);
        Assert.IsFalse(((System.Windows.Controls.TextBox)view.FindName("ReportPreview")).Text.Contains("Sentry", StringComparison.Ordinal));
        foreach (var failure in new[] { new SupportSendResult("Offline"), new SupportSendResult("Timeout"), new SupportSendResult("Accepted", "") })
        {
            view.PresentDeliveryResult(failure);
            Assert.AreEqual(System.Windows.Visibility.Collapsed, ((System.Windows.FrameworkElement)view.FindName("CompletionCard")).Visibility);
            Assert.IsFalse(string.IsNullOrEmpty(((System.Windows.Controls.TextBlock)view.FindName("Status")).Text));
        }
        view.PresentDeliveryResult(new("Accepted", Guid.NewGuid().ToString("N"))); // Owned presentation fixture; no request or production receipt.
        Assert.AreEqual(System.Windows.Visibility.Visible, ((System.Windows.FrameworkElement)view.FindName("CompletionCard")).Visibility);
        Assert.AreEqual(System.Windows.Visibility.Collapsed, ((System.Windows.FrameworkElement)view.FindName("ReviewCard")).Visibility);
        Assert.AreEqual("", ((System.Windows.Controls.TextBlock)view.FindName("SendDisclosure")).Text);
        ((System.Windows.Controls.Button)view.FindName("PreviewButton")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.AreEqual("", ((System.Windows.Controls.TextBox)view.FindName("Description")).Text);
        Assert.AreEqual(System.Windows.Visibility.Visible, ((System.Windows.FrameworkElement)view.FindName("ComposeGrid")).Visibility);
    }

    [TestMethod]
    public async Task ProductJournalRecoversBriefLeaseConflictAndOffersOnlyCurrentCrashes()
    {
        using var owned = new OwnedSession();
        using (var blocked = SupportSession.Start(owned.Root.FullName)) { Assert.AreEqual("Busy", blocked.StorageStatus); }
        owned.Session.Record("closed");
        var opening = SupportSession.OpenWithRetryAsync(owned.Root.FullName);
        await Task.Delay(40);
        owned.Session.Dispose();
        using var next = await opening;
        Assert.IsTrue(next.Available);
        next.Capture("live-interrupted");
        Assert.IsNull(next.FatalPrompt(DateTimeOffset.UtcNow));
        next.Capture("app-crash", new InvalidOperationException());
        next.Capture("background-error");
        Assert.AreEqual("app-crash", next.FatalPrompt(DateTimeOffset.UtcNow)?.Category);
        Assert.IsTrue(next.Incidents.Any(item => item.Category == "live-interrupted"));
        next.Record("closed");
    }

    [TestMethod]
    public void ReceiptsSurviveLifecycleEventsAndDoNotResetQuotaAfterReopen()
    {
        using var owned = new OwnedSession();
        var now = DateTimeOffset.UtcNow;
        var key = new string('A', 64); var id = Guid.NewGuid().ToString("N");
        Assert.AreEqual("Reserved", owned.Session.Reserve(key, id, now));
        Assert.IsTrue(owned.Session.Complete(key, id, "accepted", now));
        owned.Session.Record("live-interrupted"); owned.Session.Capture("background-error");
        owned.Session.Record("closed"); owned.Reopen();
        Assert.IsTrue(owned.Session.Available);
        Assert.AreEqual(id, owned.Session.Deliveries.Single().ReportId);
        Assert.AreEqual("accepted", owned.Session.Deliveries.Single().State);
        Assert.AreEqual("AlreadyAccepted", owned.Session.Reserve(key, Guid.NewGuid().ToString("N"), now.AddMinutes(2)));
        Assert.AreEqual("RateLimited", owned.Session.Reserve(new string('B', 64), Guid.NewGuid().ToString("N"), now.AddSeconds(30)));
        using var concurrent = SupportSession.Start(owned.Root.FullName);
        Assert.IsFalse(concurrent.Available);
        owned.Session.Record("closed"); owned.Reopen();
        Assert.HasCount(1, owned.Session.Deliveries);
    }

    [TestMethod]
    public void UnreadableFutureOrConflictingJournalIsPreservedWithoutQuotaReset()
    {
        var receipt = new SupportDelivery(new string('A', 64), Guid.NewGuid().ToString("N"), "accepted", DateTimeOffset.UtcNow);
        var valid = new SupportState(2, "closed", []) { Deliveries = [receipt] };
        var cases = new[] { "{", "", new string('x', 65537), JsonSerializer.Serialize(valid with { Schema = 3 }),
            JsonSerializer.Serialize(valid with { Deliveries = [receipt, receipt] }),
            JsonSerializer.Serialize(valid with { Deliveries = [receipt with { ReportId = Guid.Empty.ToString("N") }] }),
            JsonSerializer.Serialize(valid with { Events = null! }) };
        foreach (var text in cases)
        {
            var root = Directory.CreateTempSubdirectory("Nexalyt-owned-invalid-receipt-");
            try
            {
                var path = Path.Combine(root.FullName, "support-session-v1.json");
                var original = Encoding.UTF8.GetBytes(text); File.WriteAllBytes(path, original);
                using var session = SupportSession.Start(root.FullName);
                Assert.IsFalse(session.Available);
                session.Record("closed"); session.Capture("background-error");
                Assert.AreEqual("StorageUnavailable", session.Reserve(receipt.Key, receipt.ReportId, DateTimeOffset.UtcNow));
                CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
            }
            finally { root.Delete(true); }
        }
    }

    [TestMethod]
    public void SourceFailureProjectionKeepsOnlyFixedCodesAndNoRawPrivateValues()
    {
        var sources = SupportSourceState.Sanitize(new("Interrupted", "Failed", 0, false)
        { LiveFailureStage = "RequestExchange", LiveFailureCause = "DeadlineExceeded", WorkerStage = "PerformanceCounters", DiskRead = "PdhStatusC0000BC6", DiskWrite = "Measured" });
        Assert.AreEqual("DeadlineExceeded", sources.LiveFailureCause);
        Assert.AreEqual("PdhStatusC0000BC6", sources.DiskRead);
        var scrubbed = SupportSourceState.Sanitize(sources with
        { LiveFailureStage = @"C:\Users\PRIVATE", LiveFailureCause = "SECRET", WorkerStage = "PRIVATE", DiskRead = "PdhStatusPRIVATE!", DiskWrite = "username" });
        Assert.IsNull(scrubbed.LiveFailureStage); Assert.IsNull(scrubbed.LiveFailureCause);
        Assert.IsNull(scrubbed.WorkerStage); Assert.IsNull(scrubbed.DiskRead); Assert.IsNull(scrubbed.DiskWrite);
    }

    [TestMethod]
    public void GuardReportCarriesBoundedTriggerNumbersWithoutInventingAnExceptionOrLeakingRawText()
    {
        var memory = new DevelopmentLab.ResourceBudget(20);
        memory.Add(0, new(0, 1, 100, 1), null);
        memory.Add(2000, new(10, 1, 300 * 1024 * 1024, 1), new(5, 1, 60 * 1024 * 1024, 1));
        var evidence = memory.SupportFailure()!;
        Assert.AreEqual("PrivateMemoryBudgetExceeded", evidence.Code);
        Assert.IsTrue(evidence.Valid); Assert.HasCount(2, evidence.Points);
        Assert.AreEqual(60 * 1024 * 1024, evidence.Points[^1].WorkerPrivateBytes);
        SupportSourceState.UpdateLiveFailure(null, "ResourceGuard", "Publish", evidence);
        var incident = SupportIncident.Create("live-interrupted", null, DateTimeOffset.UtcNow);
        var package = SupportReport.Preview("problem", "owned guard check", true, [], incident);
        using var json = JsonDocument.Parse(ReadItems(SentryReportClient.Prepare(package, Destination).Bytes).Single().Bytes);
        Assert.AreEqual("live-interrupted: PrivateMemoryBudgetExceeded", json.RootElement.GetProperty("message").GetString());
        Assert.IsFalse(json.RootElement.TryGetProperty("exception", out _));
        var log = SupportReport.IncidentLog(incident, 1);
        StringAssert.Contains(Encoding.UTF8.GetString(log.Bytes), "PrivateLimitBytes");
        Assert.IsTrue(log.Bytes.Length < 16000);
        Assert.IsNull(SupportSourceState.Sanitize(SupportSourceState.Current with
            { ResourceGuard = evidence with { Code = @"C:\Users\PRIVATE" } }).ResourceGuard);
        var cpu = new DevelopmentLab.ResourceBudget(20);
        for (var i = 0; i <= 3; i++) { cpu.Add(2000 * i, new(1000 * i, 1, 100, 1), null); }
        SupportSourceState.UpdateLiveFailure(null, "ResourceGuard", "Publish", cpu.SupportFailure());
        var other = SupportIncident.Create("live-interrupted", null, DateTimeOffset.UtcNow);
        Assert.AreNotEqual(incident.Fingerprint, other.Fingerprint);
        // No diagnostic consent means no guard snapshot in the envelope.
        var omitted = SupportReport.Preview("problem", "owned no diagnostics", false, [], incident);
        Assert.IsFalse(Encoding.UTF8.GetString(SentryReportClient.Prepare(omitted, Destination).Bytes).Contains("PrivateMemoryBudgetExceeded", StringComparison.Ordinal));
        SupportSourceState.UpdateLiveFailure(null, null, null);
    }

    [TestMethod]
    public void FullGuardEvidenceSurvivesJournalReopenWithinExistingQuota()
    {
        using var owned = new OwnedSession();
        var points = Enumerable.Range(0, 4).Select(i => new SupportGuardPoint(i * 2000, 2000, 100, true,
            long.MaxValue, long.MaxValue, long.MaxValue, long.MaxValue, long.MaxValue, long.MaxValue,
            double.MaxValue, double.MaxValue, double.MaxValue, double.MaxValue, double.MaxValue, double.MaxValue)).ToArray();
        var guard = new SupportGuardFailure("PrivateMemoryBudgetExceeded", 4096, 2, 0, 3, 350L * 1024 * 1024, points);
        try
        {
            SupportSourceState.UpdateLiveFailure(null, "ResourceGuard", "Publish", guard);
            foreach (var category in new[] { "live-interrupted", "sensor-error", "background-error", "startup-error", "operation-error", "previous-interrupted", "app-crash" })
            { owned.Session.Capture(category); }
            owned.Session.Capture("operation-error", new InvalidOperationException("Private text must not be retained"));
            Assert.HasCount(8, owned.Session.Incidents);
            Assert.IsTrue(owned.Session.Incidents.All(incident => SupportReport.IncidentLog(incident, 1).Bytes.Length < 16000));
            owned.Reopen();
            Assert.IsTrue(owned.Session.Available);
            Assert.HasCount(8, owned.Session.Incidents);
            Assert.IsTrue(owned.Session.Incidents.All(incident => incident.SourcesAtFailure?.ResourceGuard is { Valid: true, Points.Length: 4 }));
            Assert.IsTrue(new FileInfo(Path.Combine(owned.Root.FullName, "support-session-v1.json")).Length <= 65536);
        }
        finally { SupportSourceState.UpdateLiveFailure(null, null, null); }
    }

    private static List<(string Type, byte[] Bytes)> ReadItems(byte[] envelope)
    {
        var position = Array.IndexOf(envelope, (byte)10) + 1;
        Assert.IsTrue(position > 0); var result = new List<(string, byte[])>();
        while (position < envelope.Length)
        {
            var end = Array.IndexOf(envelope, (byte)10, position); Assert.IsTrue(end > position);
            using var header = JsonDocument.Parse(envelope.AsMemory(position, end - position));
            var length = header.RootElement.GetProperty("length").GetInt32(); position = end + 1;
            result.Add((header.RootElement.GetProperty("type").GetString()!, envelope.AsSpan(position, length).ToArray()));
            position += length; Assert.AreEqual((byte)10, envelope[position++]);
        }
        return result;
    }
    private static HttpResponseMessage Response(HttpStatusCode code, string body) => new(code) { Content = new StringContent(body) };
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> action) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => action(request, cancellationToken); }
    private sealed class OwnedSession : IDisposable
    {
        internal DirectoryInfo Root { get; } = Directory.CreateTempSubdirectory("Nexalyt-owned-sentry-");
        internal SupportSession Session { get; private set; }
        internal OwnedSession() => Session = SupportSession.Start(Root.FullName);
        internal void Reopen() { Session.Dispose(); Session = SupportSession.Start(Root.FullName); }
        public void Dispose() { Session.Dispose(); Root.Delete(true); }
    }
}

using System.IO;
using System.Security.Cryptography;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class SafeCleanerAdditionalSourcesTests
{
    private const string ChromeHttp = "BrowserCache|Chrome|Default|Http";
    private const string ChromeJs = "BrowserCache|Chrome|Default|Js";
    private const string EdgeHttp = "BrowserCache|Edge|Profile 1|Http";
    private static readonly string[] BlockedReceiptStates = ["Skipped", "Authorized"]; // History is newest first.
    private static MaintenanceFile Row(string root, string group, string name, int days = 10)
    {
        var path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Enumerable.Repeat((byte)71, 8192).ToArray());
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-days));
        var file = new FileInfo(path);
        return new(group, name, file.Length, new DateTimeOffset(file.LastWriteTimeUtc));
    }
    [TestMethod]
    public void BrowserPreviewChecksOnlyRecognizedSourcesBeforeOpeningAnyTarget()
    {
        var row = new MaintenanceFile(ChromeHttp, "0123456789abcdef_0", 8192, DateTimeOffset.UtcNow.AddDays(-10));
        var checks = new List<string>(); var resolutions = 0;
        string Resolve(string _) { resolutions++; throw new AssertFailedException("A blocked preview must not open a source."); }
        var busy = Assert.ThrowsExactly<IOException>(() => SafeCleaner.PreviewCore([row], false, Resolve, manualTemp: true,
            sourceBusy: group => { checks.Add(group); return true; }));
        Assert.AreEqual(SafeCleaner.BrowserMustClose, busy.Message);
        CollectionAssert.AreEqual(new[] { ChromeHttp }, checks); Assert.AreEqual(0, resolutions);
        var unavailable = Assert.ThrowsExactly<IOException>(() => SafeCleaner.PreviewCore([row], false, Resolve, manualTemp: true,
            sourceBusy: _ => throw new InvalidOperationException("fixture-private-error-detail")));
        Assert.AreEqual(SafeCleaner.BrowserStateUnavailable, unavailable.Message);
        Assert.IsFalse(unavailable.Message.Contains("fixture-private-error-detail", StringComparison.Ordinal));
        Assert.AreEqual(0, resolutions);
        checks.Clear();
        Assert.ThrowsExactly<IOException>(() => SafeCleaner.PreviewCore([row], false, Resolve,
            sourceBusy: group => { checks.Add(group); return false; }));
        Assert.AreEqual(0, checks.Count, "Manual consent must be validated before consulting a source.");
    }
    [TestMethod]
    public void BrowserBecomingBusyAfterPreviewBlocksWholeBatchAndWritesVerifiedReceipt()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var cache = Row(root, ChromeHttp, "0123456789abcdef_0");
            var temp = Row(root, CleanupSources.ConfiguredTemp, "fresh.data", days: 0);
            var cachePath = Path.Combine(root, cache.Name); var tempPath = Path.Combine(root, temp.Name);
            var before = SHA256.HashData(File.ReadAllBytes(cachePath));
            var plan = SafeCleaner.PreviewCore([cache, temp], false, _ => root, manualTemp: true, sourceBusy: _ => false);
            Assert.AreEqual(2, plan.Targets.Count); var checks = new List<string>(); var resolutions = 0;
            var journalRoot = Path.Combine(root, "blocked-ledger");
            var result = SafeCleaner.ExecuteCore(plan, journalRoot, _ => { resolutions++; return root; }, CancellationToken.None,
                sourceBusy: group => { checks.Add(group); return true; });
            Assert.AreEqual("Blocked", result.State); Assert.AreEqual(0, result.Deleted); Assert.AreEqual(2, result.Skipped);
            Assert.AreEqual(0, result.Failed); Assert.AreEqual(0L, result.LogicalBytes); Assert.IsNull(result.FreeDelta);
            Assert.IsTrue(result.JournalVerified); Assert.AreEqual(SafeCleaner.BrowserMustClose, result.Details);
            CollectionAssert.AreEqual(new[] { ChromeHttp }, checks); Assert.AreEqual(0, resolutions);
            Assert.IsTrue(File.Exists(cachePath)); Assert.IsTrue(File.Exists(tempPath));
            CollectionAssert.AreEqual(before, SHA256.HashData(File.ReadAllBytes(cachePath)));
            var history = MaintenanceJournal.Read(journalRoot); Assert.AreEqual(1, history.Count);
            Assert.AreEqual("Skipped", history[0].State); Assert.AreEqual(SafeCleaner.BrowserMustClose, history[0].Evidence);
            var records = MaintenanceJournal.ReadRecords(journalRoot, history[0].Action);
            CollectionAssert.AreEqual(BlockedReceiptStates, records.Select(record => record.State).ToArray());
            Assert.ThrowsExactly<IOException>(() => SafeCleaner.ExecuteCore(plan, journalRoot, _ => root, CancellationToken.None, sourceBusy: _ => false));
            Assert.IsTrue(File.Exists(cachePath)); Assert.IsTrue(File.Exists(tempPath));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void BrowserStateUnavailableAndJournalFailureNeverDeleteOrClaimCompletion()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var row = Row(root, EdgeHttp, "data_0");
            CleanerPlan Preview() => SafeCleaner.PreviewCore([row], false, _ => root, manualTemp: true, sourceBusy: _ => false);
            var result = SafeCleaner.ExecuteCore(Preview(), Path.Combine(root, "unavailable-ledger"), _ => root, CancellationToken.None,
                sourceBusy: _ => throw new IOException("fixture-private-state"));
            Assert.AreEqual("Blocked", result.State); Assert.AreEqual(SafeCleaner.BrowserStateUnavailable, result.Details);
            Assert.AreEqual(0, result.Deleted); Assert.IsTrue(result.JournalVerified);
            Assert.IsTrue(File.Exists(Path.Combine(root, row.Name)));
            var invalidJournal = Path.Combine(root, "not-a-journal-directory"); File.WriteAllText(invalidJournal, "fixture");
            Assert.Throws<IOException>(() => SafeCleaner.ExecuteCore(Preview(), invalidJournal, _ => root, CancellationToken.None, sourceBusy: _ => true));
            Assert.IsTrue(File.Exists(Path.Combine(root, row.Name)));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void IdleBrowserFixtureDeletesOnlyKnownOldEntriesAndChecksEachGroupOncePerBatch()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var first = Row(root, ChromeHttp, "0123456789abcdef_0");
            var second = Row(root, ChromeHttp, "0123456789abcdef_1");
            var script = Row(root, ChromeJs, "fedcba9876543210_0");
            var unknown = Row(root, ChromeHttp, "unknown-private.data");
            var recent = Row(root, ChromeHttp, "abcdef0123456789_0", days: 0);
            var checks = new List<string>();
            bool Idle(string group) { Assert.IsTrue(BrowserCleanupSources.IsGroup(group)); checks.Add(group); return false; }
            var plan = SafeCleaner.PreviewCore([first, first, second, script, unknown, recent], false, _ => root, manualTemp: true, sourceBusy: Idle);
            Assert.AreEqual(3, plan.Targets.Count); Assert.AreEqual(2, plan.Skipped.Count);
            CollectionAssert.AreEqual(new[] { ChromeHttp, ChromeJs }, checks);
            Assert.IsTrue(plan.Preview.Contains("Cache trình duyệt:", StringComparison.Ordinal));
            Assert.IsFalse(plan.Preview.Contains("mọi loại tệp", StringComparison.Ordinal));
            checks.Clear();
            var result = SafeCleaner.ExecuteCore(plan, Path.Combine(root, "idle-ledger"), _ => root, CancellationToken.None, sourceBusy: Idle);
            Assert.AreEqual("Partial", result.State, result.Details); Assert.AreEqual(3, result.Deleted);
            Assert.AreEqual(3 * 8192L, result.LogicalBytes); Assert.AreEqual(2, result.Skipped); Assert.IsTrue(result.JournalVerified);
            CollectionAssert.AreEqual(new[] { ChromeHttp, ChromeJs }, checks);
            foreach (var row in new[] { first, second, script }) { Assert.IsFalse(File.Exists(Path.Combine(root, row.Name))); }
            foreach (var row in new[] { unknown, recent }) { Assert.IsTrue(File.Exists(Path.Combine(root, row.Name))); }
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void AdditionalSourcesKeepIdentityLockReadonlyAndAgeGuards()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var changed = Row(root, ChromeHttp, "0123456789abcdef_0");
            var locked = Row(root, ChromeHttp, "0123456789abcdef_1");
            var readOnly = Row(root, ChromeHttp, "fedcba9876543210_0");
            File.SetAttributes(Path.Combine(root, readOnly.Name), FileAttributes.ReadOnly);
            var plan = SafeCleaner.PreviewCore([changed, locked, readOnly], false, _ => root, manualTemp: true, sourceBusy: _ => false);
            Assert.AreEqual(2, plan.Targets.Count); Assert.AreEqual(1, plan.Skipped.Count);
            File.AppendAllText(Path.Combine(root, changed.Name), "changed after preview");
            using (var lease = new FileStream(Path.Combine(root, locked.Name), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var result = SafeCleaner.ExecuteCore(plan, Path.Combine(root, "guard-ledger"), _ => root, CancellationToken.None, sourceBusy: _ => false);
                Assert.AreEqual(0, result.Deleted); Assert.AreEqual(3, result.Skipped); Assert.AreEqual("Partial", result.State);
            }
            foreach (var row in new[] { changed, locked, readOnly }) { Assert.IsTrue(File.Exists(Path.Combine(root, row.Name))); }
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void ConfiguredTempAndOldCrashDumpsRequireManualConsentWithoutBrowserQueries()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var fresh = Row(root, CleanupSources.ConfiguredTemp, "fresh.data", days: 0);
            var oldDump = Row(root, CleanupSources.CrashDumps, "old.dmp", days: 40);
            var recentDump = Row(root, CleanupSources.CrashDumps, "recent.dmp", days: 5);
            var other = Row(root, CleanupSources.CrashDumps, "unrecognized.data", days: 40);
            bool NoBrowser(string _) => throw new AssertFailedException("Non-browser sources must not query browser state.");
            Assert.ThrowsExactly<IOException>(() => SafeCleaner.PreviewCore([fresh], false, _ => root, sourceBusy: NoBrowser));
            var dumpPlan = SafeCleaner.PreviewCore([oldDump, recentDump, other], false, _ => root, manualTemp: true, sourceBusy: NoBrowser);
            Assert.AreEqual(1, dumpPlan.Targets.Count); Assert.AreEqual(2, dumpPlan.Skipped.Count);
            Assert.IsTrue(dumpPlan.Preview.Contains("Bản kết xuất lỗi:", StringComparison.Ordinal));
            Assert.IsFalse(dumpPlan.Preview.Contains("mọi loại tệp", StringComparison.Ordinal));
            var dumpResult = SafeCleaner.ExecuteCore(dumpPlan, Path.Combine(root, "dump-ledger"), _ => root, CancellationToken.None, sourceBusy: NoBrowser);
            Assert.AreEqual(1, dumpResult.Deleted); Assert.IsTrue(File.Exists(Path.Combine(root, recentDump.Name)));
            Assert.IsTrue(File.Exists(Path.Combine(root, other.Name)));
            var tempPlan = SafeCleaner.PreviewCore([fresh], false, _ => root, manualTemp: true, sourceBusy: NoBrowser);
            var tempResult = SafeCleaner.ExecuteCore(tempPlan, Path.Combine(root, "temp-ledger"), _ => root, CancellationToken.None, sourceBusy: NoBrowser);
            Assert.AreEqual("Completed", tempResult.State); Assert.AreEqual(1, tempResult.Deleted);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void DeepManualFixtureCanExecuteButCannotCreateAutomaticAuthority()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var relative = string.Join('\\', Enumerable.Range(0, 20).Select(index => "level" + index).Append("owned.data"));
            var row = Row(root, CleanupSources.ConfiguredTemp, relative, days: 0);
            bool NoBrowser(string _) => throw new AssertFailedException("TEMP does not query browser state.");
            var preview = SafeCleaner.PreviewCore([row], false, _ => root, manualTemp: true, sourceBusy: NoBrowser);
            Assert.AreEqual(1, preview.Targets.Count);
            var forgedAuto = new CleanerPlan(preview.Targets, [], false, authority: "AutoTemp", manualTemp: true);
            Assert.ThrowsExactly<IOException>(() => SafeCleaner.ExecuteCore(forgedAuto, Path.Combine(root, "denied-ledger"), _ => root, CancellationToken.None, sourceBusy: NoBrowser));
            Assert.IsFalse(Directory.Exists(Path.Combine(root, "denied-ledger")));
            Assert.IsTrue(File.Exists(Path.Combine(root, relative)));
            var result = SafeCleaner.ExecuteCore(preview, Path.Combine(root, "deep-ledger"), _ => root, CancellationToken.None, sourceBusy: NoBrowser);
            Assert.AreEqual("Completed", result.State, result.Details); Assert.AreEqual(1, result.Deleted); Assert.IsTrue(result.JournalVerified);
            Assert.IsFalse(File.Exists(Path.Combine(root, relative)));
            Assert.IsTrue(Directory.Exists(Path.GetDirectoryName(Path.Combine(root, relative))!), "Cleanup never removes parent directories.");
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
}

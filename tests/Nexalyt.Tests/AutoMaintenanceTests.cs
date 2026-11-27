using System.IO;
using System.Security.Cryptography;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class AutoMaintenanceTests
{
    private sealed class InlineProgress(Action<AutoStep> action) : IProgress<AutoStep> { public void Report(AutoStep value) => action(value); }
    private static MaintenanceFile FileRow(string root, string name, int bytes = 8192, int days = 40)
    {
        _ = SafeCleanerTests.Row(root, name, bytes); var path = Path.Combine(root, name); System.IO.File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-days));
        var info = new FileInfo(path); return new("Temp tài khoản", name, info.Length, new DateTimeOffset(info.LastWriteTimeUtc));
    }
    private static Task<MaintenanceSnapshot> Scan(string root, CancellationToken token)
    {
        var files = new List<MaintenanceFile>(); var now = DateTimeOffset.UtcNow; var group = MaintenanceInspection.Inspect("Temp tài khoản", root, now, files, token);
        var volume = Path.GetPathRoot(root)!; var space = MaintenanceInspection.Space(volume);
        return Task.FromResult(new MaintenanceSnapshot(now, volume, space.Capacity, space.Available, [group], files.OrderByDescending(file => file.Bytes).Take(40).ToArray()));
    }
    [TestMethod]
    public async Task SavedScopeSurvivesReloadAndDefaultRunNeverDeletes()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var old = FileRow(root, "old.tmp"); var hash = SHA256.HashData(System.IO.File.ReadAllBytes(Path.Combine(root, old.Name))); var ledger = Path.Combine(root, "ledger");
            Assert.AreEqual(AutoScope.Default, AutoMaintenance.Load(ledger));
            var result = await AutoMaintenance.RunCoreAsync(AutoScope.Default, token => Scan(root, token), _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None);
            Assert.AreEqual("Completed", result.State); Assert.AreEqual(0, result.Deleted); Assert.IsTrue(result.JournalVerified);
            CollectionAssert.AreEqual(hash, SHA256.HashData(System.IO.File.ReadAllBytes(Path.Combine(root, old.Name))));
            var saved = AutoMaintenance.Save(ledger, true); Assert.AreEqual(saved, AutoMaintenance.Load(ledger)); Assert.IsTrue(saved.AllowTemp);
            Assert.IsFalse(AutoMaintenance.Save(ledger, false).AllowTemp); Assert.IsFalse(AutoMaintenance.Load(ledger).AllowTemp);
            Assert.AreEqual(2, MaintenanceJournal.ReadAction(ledger, AutoMaintenance.ProfileAction).Count);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ActualSyntheticTempDeletionReusesCleanerAndPreservesOtherData(bool changeOne)
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var first = FileRow(root, "first.tmp", 1048576); var second = FileRow(root, "second.temp");
            var recent = FileRow(root, "recent.tmp", days: 10); var cache = FileRow(root, "keep.cache");
            var keep = SHA256.HashData(System.IO.File.ReadAllBytes(Path.Combine(root, cache.Name))); var ledger = Path.Combine(root, "ledger"); var scope = AutoMaintenance.Save(ledger, true);
            var progress = new InlineProgress(step => { if (changeOne && step.Index == 2 && step.State == "Đang chạy") { System.IO.File.AppendAllText(Path.Combine(root, first.Name), "changed after preview"); } });
            var result = await AutoMaintenance.RunCoreAsync(scope, token => Scan(root, token), _ => root, ledger, progress, CancellationToken.None);
            Assert.AreEqual(changeOne ? "Partial" : "Completed", result.State, result.Details);
            Assert.AreEqual(changeOne ? 1 : 2, result.Deleted); Assert.AreEqual(changeOne ? 8192L : 1056768L, result.LogicalBytes);
            Assert.AreEqual(changeOne, System.IO.File.Exists(Path.Combine(root, first.Name))); Assert.IsFalse(System.IO.File.Exists(Path.Combine(root, second.Name)));
            Assert.IsTrue(System.IO.File.Exists(Path.Combine(root, recent.Name))); CollectionAssert.AreEqual(keep, SHA256.HashData(System.IO.File.ReadAllBytes(Path.Combine(root, cache.Name))));
            Assert.IsTrue(result.JournalVerified); Assert.AreEqual(result.State, MaintenanceJournal.ReadAction(ledger, "Auto Maintenance")[0].State);
            Assert.AreEqual(4, result.Steps.Count); Assert.IsFalse(result.Steps.Any(step => step.State == "Đang chạy"));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task CancellationAndRevokedScopePreventFurtherEffects()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var row = FileRow(root, "owned.tmp"); var ledger = Path.Combine(root, "ledger"); var scope = AutoMaintenance.Save(ledger, true); var scans = 0;
            using var stop = new CancellationTokenSource(); stop.Cancel();
            var cancelled = await AutoMaintenance.RunCoreAsync(scope, token => { scans++; return Scan(root, token); }, _ => root, ledger, new InlineProgress(_ => { }), stop.Token);
            Assert.AreEqual("Cancelled", cancelled.State); Assert.AreEqual(0, scans); Assert.AreEqual(0, cancelled.Deleted);
            var progress = new InlineProgress(step => { if (step.Index == 2 && step.State == "Đang chạy") { AutoMaintenance.Save(ledger, false); } });
            var revoked = await AutoMaintenance.RunCoreAsync(scope, token => Scan(root, token), _ => root, ledger, progress, CancellationToken.None);
            Assert.AreEqual("Cancelled", revoked.State, revoked.Details); Assert.AreEqual(0, revoked.Deleted); Assert.IsTrue(System.IO.File.Exists(Path.Combine(root, row.Name)));
            Assert.IsFalse(AutoMaintenance.Load(ledger).AllowTemp);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task NoCandidateAndJournalFailureRemainTruthful()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var row = FileRow(root, "recent.tmp", days: 1); var ledger = Path.Combine(root, "ledger"); var scope = AutoMaintenance.Save(ledger, true);
            var skipped = await AutoMaintenance.RunCoreAsync(scope, token => Scan(root, token), _ => root, ledger, new InlineProgress(_ => { }), CancellationToken.None);
            Assert.AreEqual("Skipped", skipped.State); Assert.AreEqual(0, skipped.Deleted);
            Assert.AreEqual("Skipped", MaintenanceJournal.ReadAction(ledger, "Auto Maintenance")[0].State);
            var blocked = Path.Combine(root, "blocked"); System.IO.File.WriteAllText(blocked, "owned fixture");
            var failure = await AutoMaintenance.RunCoreAsync(AutoScope.Default, token => Scan(root, token), _ => root, blocked, new InlineProgress(_ => { }), CancellationToken.None);
            Assert.AreEqual("RecoveryRequired", failure.State); Assert.IsFalse(failure.JournalVerified); Assert.AreEqual(0, failure.Deleted);
            Assert.IsTrue(System.IO.File.Exists(Path.Combine(root, row.Name)));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void InterruptedScopeNeverRestoresAnOlderGrantAndExplicitSaveRecovers()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var ledger = Path.Combine(root, "ledger"); var original = AutoMaintenance.Save(ledger, true);
            var interrupted = new AutoScope(1, false, Guid.NewGuid(), original.Sequence + 1);
            var data = System.Text.Json.JsonSerializer.Serialize(interrupted);
            using (var journal = new MaintenanceJournal(ledger, interrupted.Revision, AutoMaintenance.ProfileAction, AutoMaintenance.Digest(data)))
            { journal.Append("Authorized", "AutoScope:" + data); }
            Assert.ThrowsExactly<IOException>(() => AutoMaintenance.Load(ledger));
            var recovered = AutoMaintenance.Save(ledger, false); Assert.AreEqual(interrupted.Sequence + 1, recovered.Sequence);
            Assert.AreEqual(recovered, AutoMaintenance.Load(ledger)); Assert.IsFalse(recovered.AllowTemp);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void SharedInspectionCollectsEligibleAutomaticCandidatesInsteadOfOnlyLargestUnrelatedFiles()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            for (var index = 0; index < 42; index++) { _ = FileRow(root, $"cache{index}.cache", bytes: 16384); }
            var old = FileRow(root, "small.tmp", bytes: 1024); var rows = new List<MaintenanceFile>(); var now = DateTimeOffset.UtcNow;
            var result = MaintenanceInspection.Inspect("Temp tài khoản", root, now, rows, CancellationToken.None, collect: row => AutoMaintenance.Candidate(row.Group, row.Name, row.Bytes, row.LastWriteUtc, now));
            Assert.AreEqual(43, result.Files); Assert.AreEqual(1, rows.Count); Assert.AreEqual(old.Name, rows[0].Name);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void AutomaticPolicyRejectsOtherScopesAndBudget()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var group in new[] { "NVIDIA DXCache", "NVIDIA GLCache", "Recycle Bin", "C:\\Windows" })
        { Assert.IsFalse(AutoMaintenance.Candidate(group, "old.tmp", 1, now.AddDays(-40), now)); }
        foreach (var name in new[] { @"nested\old.tmp", "..\\old.tmp", "old.cache", "game.sav" })
        { Assert.IsFalse(AutoMaintenance.Candidate("Temp tài khoản", name, 1, now.AddDays(-40), now)); }
        Assert.IsFalse(AutoMaintenance.Candidate("Temp tài khoản", "old.tmp", AutoMaintenance.MaximumBytes + 1, now.AddDays(-40), now));
        Assert.IsFalse(AutoMaintenance.ValidAuthority("AutoTemp/v1/" + Guid.Empty.ToString("N")));
        Assert.IsFalse(AutoMaintenance.ValidAuthority("AutoTemp/v2/" + Guid.NewGuid().ToString("N")));
    }
}

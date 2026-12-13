using System.IO;
using System.Security.Cryptography;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MaintenanceOptionsTests
{
    private static string Drive => Path.GetPathRoot(Environment.SystemDirectory)!;
    private static RecycleSnapshot Snapshot(long items = 3, long bytes = 16384) => new(Drive, items, bytes, DateTimeOffset.UtcNow);
    [TestMethod]
    [DataRow(0, 0L, 0L, "Completed")]
    [DataRow(-2147467260, 3L, 16384L, "Cancelled")]
    [DataRow(-2147023673, 3L, 16384L, "Cancelled")]
    [DataRow(-2147467260, 1L, 4096L, "Partial")]
    [DataRow(-2147024891, 3L, 16384L, "Failed")]
    [DataRow(-2147024891, 1L, 4096L, "Partial")]
    [DataRow(0, 1L, 4096L, "Partial")]
    public void IsolatedBinOutcomesAreJournaledWithoutInvokingWindowsEmpty(int code, long remaining, long bytes, string expected)
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var before = Snapshot(); var reads = 0; var calls = 0; var ledger = Path.Combine(root, "ledger");
            var result = RecycleBinAccess.EmptyCore(before, 0, ledger,
                _ => ++reads == 1 ? before : Snapshot(remaining, bytes), (_, _) =>
                {
                    calls++; Assert.IsTrue(new FileInfo(Directory.EnumerateFiles(ledger, "*.nxmaint").Single()).Length > 0, "Durable journal precedes the simulated effect.");
                    return code;
                });
            Assert.AreEqual(1, calls); Assert.AreEqual(2, reads); Assert.AreEqual(expected, result.State);
            Assert.AreEqual(expected, MaintenanceJournal.Read(ledger).Single().State);
            var row = BinAfter(result);
            Assert.AreEqual(bytes, row.Bytes);
            Assert.AreEqual(expected switch
            {
                "Completed" => "Không có mục", "Cancelled" => "Đã hủy",
                "Partial" => "Kết quả một phần", _ => "Có lỗi"
            }, row.State);
            StringAssert.Contains(result.Evidence, "không phải số byte toàn ổ chắc chắn thu hồi");
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    private static CleanupGroup BinAfter(RecycleOutcome outcome)
    {
        var row = new CleanupGroup(CleanupKind.Recycle, "Thùng rác", "", "", () => true)
            { Ready = true, Bytes = 16384, Selected = true };
        Assert.IsTrue(row.Selected);
        var report = new CleanupRunReport([new(CleanupKind.UserTemp, "Temp", 0), new(row.Kind, row.Name)]);
        report.NoEligibleFiles(0, "");
        report.Start(1);
        report.RecycleFinished(1, outcome);
        report.ApplyExternalResults([row], Drive);
        Assert.IsFalse(row.Ready || row.Selected || row.CanChoose);
        Assert.AreEqual(outcome.State == "Completed", report.Brief.Contains("Windows báo hoàn tất", StringComparison.Ordinal));
        return row;
    }
    [TestMethod]
    public void ConsumedSystemAnalysisAndPendingStepsCannotRetainOldSelections()
    {
        var rows = new[] { CleanupKind.Components, CleanupKind.Delivery, CleanupKind.Recycle }
            .Select(kind => new CleanupGroup(kind, kind.ToString(), "", "", () => true)
                { Ready = true, Selected = true, Bytes = 8192 }).ToArray();
        var report = new CleanupRunReport(rows.Select(row => new CleanupReportStep(row.Kind, row.Name)));
        report.Start(0);
        report.ExternalFinished(0, "Completed", "done");
        report.Start(1);
        report.Interrupted("interrupted");
        report.ApplyExternalResults(rows, Drive);
        Assert.IsTrue(rows.All(row => !row.Ready && !row.Selected && row.Bytes is null));
        Assert.IsTrue(rows[0].NeedsAnalysis && rows[1].NeedsAnalysis);
        Assert.AreEqual("Windows báo hoàn tất", rows[0].State);
        Assert.AreEqual("Chưa xác minh", rows[1].State);
        Assert.AreEqual("Chưa thực hiện", rows[2].State);
    }
    [TestMethod]
    public void IsolatedBinRejectsChangedExpiredAndEmptyPreviewsBeforeEffect()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var selected = Snapshot(); var calls = 0;
            foreach (var candidate in new[] { selected with { At = DateTimeOffset.UtcNow.AddMinutes(-6) }, selected with { At = DateTimeOffset.UtcNow.AddMinutes(1) }, Snapshot(0, 0) })
            {
                Assert.ThrowsExactly<IOException>(() => RecycleBinAccess.EmptyCore(candidate, 0, Path.Combine(root, "unused"), _ => candidate, (_, _) => { calls++; return 0; }));
            }
            Assert.ThrowsExactly<IOException>(() => RecycleBinAccess.EmptyCore(selected, 0, Path.Combine(root, "unused"), _ => Snapshot(4, 20000), (_, _) => { calls++; return 0; }));
            Assert.AreEqual(0, calls); Assert.IsFalse(Directory.Exists(Path.Combine(root, "unused")));
            using var stop = new CancellationTokenSource(); stop.Cancel();
            var result = RecycleBinAccess.EmptyCore(selected, 0, Path.Combine(root, "cancel"), _ => selected, (_, _) => { calls++; return 0; }, stop.Token);
            Assert.AreEqual("Cancelled", result.State); Assert.AreEqual(0, calls);
            var blocked = Path.Combine(root, "file-not-directory"); File.WriteAllText(blocked, "owned fixture");
            Assert.Throws<IOException>(() => RecycleBinAccess.EmptyCore(selected, 0, blocked, _ => selected, (_, _) => { calls++; return 0; }));
            Assert.AreEqual(0, calls);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void IsolatedBinMissingOrInvalidPostReadNeverBecomesZeroOrSuccess(bool invalid)
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var before = Snapshot(); var reads = 0;
            var result = RecycleBinAccess.EmptyCore(before, 0, Path.Combine(root, "ledger"), _ =>
            {
                if (++reads == 1) { return before; }
                if (invalid) { return Snapshot(0, 4096); }
                throw new IOException("Simulated post-read failure");
            }, (_, _) => 0);
            Assert.AreEqual("RecoveryRequired", result.State);
            StringAssert.Contains(result.Evidence, "Không suy ra thùng rác rỗng");
            var row = BinAfter(result);
            Assert.IsNull(row.Bytes);
            Assert.AreEqual("Chưa xác minh", row.State);
            Assert.AreEqual("Cần kiểm tra · chưa xác nhận hoàn tất", MaintenanceJournal.Read(Path.Combine(root, "ledger")).Single().State);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void IsolatedDriverCacheUsesActualPoliciesAndHeldFileDeletion(bool changedAndLocked)
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var dx = Path.Combine(root, "DXCache"); var gl = Path.Combine(root, "GLCache");
            var glRelative = "0123456789abcdef0123456789abcdef\\0123456789abcdef";
            Directory.CreateDirectory(dx); var nested = Path.Combine(gl, glRelative); Directory.CreateDirectory(nested);
            var dxRow = SafeCleanerTests.Row(dx, "0123456789abcdef.nvph", 1048576) with { Group = "NVIDIA DXCache", Name = "0123456789abcdef.nvph" };
            var bin = SafeCleanerTests.Row(nested, "abcdef0123456789.bin", 4096) with { Group = "NVIDIA GLCache", Name = glRelative + "\\abcdef0123456789.bin" };
            var toc = SafeCleanerTests.Row(nested, "abcdef0123456789.toc", 4096) with { Group = "NVIDIA GLCache", Name = glRelative + "\\abcdef0123456789.toc" };
            var keep = Path.Combine(dx, "fedcba9876543210.nvph"); File.WriteAllText(keep, "unselected owned fixture"); var hash = SHA256.HashData(File.ReadAllBytes(keep));
            string Resolve(string group) => group switch { "NVIDIA DXCache" => dx, "NVIDIA GLCache" => gl, _ => throw new IOException("Fixture source rejected") };
            var plan = SafeCleaner.PreviewCore([dxRow, bin, toc], true, Resolve); Assert.AreEqual(3, plan.Targets.Count);
            Assert.IsTrue(File.Exists(Path.Combine(dx, dxRow.Name))); // Preview never deletes.
            if (changedAndLocked) { File.AppendAllText(Path.Combine(dx, dxRow.Name), "changed after preview"); }
            using var locked = changedAndLocked ? new FileStream(Path.Combine(gl, bin.Name), FileMode.Open, FileAccess.Read, FileShare.None) : null;
            var result = SafeCleaner.ExecuteCore(plan, Path.Combine(root, "ledger"), Resolve, CancellationToken.None);
            Assert.AreEqual(changedAndLocked ? "Partial" : "Completed", result.State, result.Details);
            Assert.AreEqual(changedAndLocked ? 1 : 3, result.Deleted); Assert.AreEqual(changedAndLocked ? 2 : 0, result.Skipped);
            Assert.AreEqual(changedAndLocked ? 4096L : 1056768L, result.LogicalBytes);
            Assert.IsFalse(File.Exists(Path.Combine(gl, toc.Name)));
            CollectionAssert.AreEqual(hash, SHA256.HashData(File.ReadAllBytes(keep))); Assert.IsTrue(result.JournalVerified);
            Assert.AreEqual(result.State, MaintenanceJournal.Read(Path.Combine(root, "ledger")).Single().State);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void ShaderPolicyRejectsUnknownFoldersGameCachesAndRecentData()
    {
        var old = DateTimeOffset.UtcNow.AddDays(-2); var now = DateTimeOffset.UtcNow;
        Assert.IsTrue(SafeCleaner.Eligibility("NVIDIA DXCache", "0123456789abcdef.NVPH", old, now).StartsWith("Có thể", StringComparison.Ordinal));
        foreach (var name in new[] { "game\\0123456789abcdef.bin", "shadercache\\0123456789abcdef.bin", "unknown.bin", "0123456789abcdef.exe", "..\\0123456789abcdef.bin" })
        { Assert.IsFalse(SafeCleaner.Eligibility("NVIDIA DXCache", name, old, now).StartsWith("Có thể", StringComparison.Ordinal)); }
        Assert.IsFalse(SafeCleaner.Eligibility("NVIDIA DXCache", "0123456789abcdef.nvph", now, now).StartsWith("Có thể", StringComparison.Ordinal));
        Assert.IsFalse(SafeCleaner.KnownShaderPath("NVIDIA GLCache", "game\\0123456789abcdef\\abcdef0123456789.bin"));
        Assert.IsFalse(SafeCleaner.KnownShaderPath("Steam shadercache", "0123456789abcdef.bin"));
        Assert.AreNotEqual(SafeCleaner.Root("NVIDIA DXCache"), SafeCleaner.Root("Temp tài khoản"));
    }
    [TestMethod]
    public void IsolatedShaderRootSwapCannotRedirectDeletionAndPlanCannotReplay()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var first = Path.Combine(root, "first"); var other = Path.Combine(root, "other"); Directory.CreateDirectory(first); Directory.CreateDirectory(other);
            const string name = "0123456789abcdef.nvph";
            var row = SafeCleanerTests.Row(first, name) with { Group = "NVIDIA DXCache", Name = name };
            _ = SafeCleanerTests.Row(other, name);
            var firstHash = SHA256.HashData(File.ReadAllBytes(Path.Combine(first, name))); var otherHash = SHA256.HashData(File.ReadAllBytes(Path.Combine(other, name)));
            var plan = SafeCleaner.PreviewCore([row], true, _ => first); Assert.AreEqual(1, plan.Targets.Count);
            var result = SafeCleaner.ExecuteCore(plan, Path.Combine(root, "ledger"), _ => other, CancellationToken.None);
            Assert.AreEqual(0, result.Deleted); Assert.AreEqual(1, result.Skipped); Assert.AreEqual("Partial", result.State);
            CollectionAssert.AreEqual(firstHash, SHA256.HashData(File.ReadAllBytes(Path.Combine(first, name))));
            CollectionAssert.AreEqual(otherHash, SHA256.HashData(File.ReadAllBytes(Path.Combine(other, name))));
            Assert.AreEqual(CleanerPreEffectRejectionReason.AlreadyUsed, Assert.ThrowsExactly<CleanerPreEffectRejectionException>(() => SafeCleaner.ExecuteCore(plan, Path.Combine(root, "ledger"), _ => first, CancellationToken.None)).Reason);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
}

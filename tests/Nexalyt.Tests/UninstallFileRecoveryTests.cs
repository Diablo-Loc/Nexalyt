using System.IO;
using System.Security.Cryptography;
using Nexalyt.Desktop;
namespace Nexalyt.Tests;

[TestClass]
public sealed class UninstallFileRecoveryTests
{
    private static CleanerPlan Plan(string directory, params string[] names)
    {
        var rows = names.Select(n => { var f = new FileInfo(Path.Combine(directory, n)); return new MaintenanceFile(DeepStorage.Group(directory), n, f.Length, new DateTimeOffset(f.LastWriteTimeUtc)); });
        var plan = SafeCleaner.Preview(rows, false); Assert.AreEqual(names.Length, plan.Targets.Count);
        return new(plan.Targets, plan.Skipped, false, recoverFiles: true);
    }
    [TestMethod]
    public void RealHeldDeletionBacksUpBothFilesAndRestoresWithoutOverwritingNewContent()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var data = Path.Combine(root, "data"); Directory.CreateDirectory(data);
            var a = Path.Combine(data, "a.dat"); var b = Path.Combine(data, "b.dat"); File.WriteAllText(a, "original A"); File.WriteAllText(b, "original B");
            var ledger = Path.Combine(root, "ledger"); var backups = Path.Combine(root, "backups");
            var result = SafeCleaner.ExecuteCore(Plan(data, "a.dat", "b.dat"), ledger, SafeCleaner.Root, CancellationToken.None, backups);
            Assert.AreEqual(2, result.Deleted); Assert.IsTrue(result.Recoverable); Assert.IsFalse(File.Exists(a)); Assert.IsFalse(File.Exists(b));
            var pending = UninstallFileRecovery.Pending(ledger); Assert.AreEqual(2, pending.Count);
            File.WriteAllText(a, "new owner data"); var ar = pending.Single(r => r.Name == "a.dat");
            Assert.Throws<IOException>(() => UninstallFileRecovery.Restore(ar, backups, ledger)); Assert.AreEqual("new owner data", File.ReadAllText(a));
            var br = pending.Single(r => r.Name == "b.dat"); UninstallFileRecovery.Restore(br, backups, ledger); Assert.AreEqual("original B", File.ReadAllText(b));
            Assert.AreEqual(1, UninstallFileRecovery.Pending(ledger).Count);
            Assert.Throws<IOException>(() => UninstallFileRecovery.Restore(br, backups, ledger)); Assert.AreEqual("original B", File.ReadAllText(b));
            var encrypted = File.ReadAllBytes(Path.Combine(backups, br.Id.ToString("N") + ".nxmaint")); Assert.IsFalse(System.Text.Encoding.UTF8.GetString(encrypted).Contains("original B", StringComparison.Ordinal));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void CorruptBackupAndReplacedParentRefuseRestore()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var data = Path.Combine(root, "data"); Directory.CreateDirectory(data); File.WriteAllText(Path.Combine(data, "owned.dat"), "original");
            var ledger = Path.Combine(root, "ledger"); var backups = Path.Combine(root, "backups");
            Assert.AreEqual(1, SafeCleaner.ExecuteCore(Plan(data, "owned.dat"), ledger, SafeCleaner.Root, CancellationToken.None, backups).Deleted);
            var receipt = UninstallFileRecovery.Pending(ledger).Single(); Directory.Move(data, Path.Combine(root, "old-data")); Directory.CreateDirectory(data);
            Assert.Throws<IOException>(() => UninstallFileRecovery.Restore(receipt, backups, ledger)); Assert.IsFalse(File.Exists(Path.Combine(data, "owned.dat")));
            var blob = Path.Combine(backups, receipt.Id.ToString("N") + ".nxmaint"); var content = File.ReadAllBytes(blob); content[^1] ^= 1; File.WriteAllBytes(blob, content);
            Assert.ThrowsExactly<CryptographicException>(() => UninstallFileRecovery.Restore(receipt, backups, ledger)); Assert.IsFalse(File.Exists(Path.Combine(data, "owned.dat")));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void NamedStreamAndOversizedFilesArePreservedInsteadOfPermanentFallback()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var path = Path.Combine(root, "owned.dat"); File.WriteAllText(path, "keep"); File.WriteAllText(path + ":owned-extra", "also keep");
            var result = SafeCleaner.ExecuteCore(Plan(root, "owned.dat"), Path.Combine(root, "ledger"), SafeCleaner.Root, CancellationToken.None, Path.Combine(root, "backups"));
            Assert.AreEqual(0, result.Deleted); Assert.AreEqual("keep", File.ReadAllText(path)); Assert.AreEqual("also keep", File.ReadAllText(path + ":owned-extra"));
            var big = Path.Combine(root, "big.dat"); using (var f = File.Create(big)) { f.SetLength(UninstallFileRecovery.MaximumFileBytes + 1); }
            Assert.Throws<IOException>(() => SafeCleaner.ExecuteCore(Plan(root, "big.dat"), Path.Combine(root, "ledger"), SafeCleaner.Root, CancellationToken.None, Path.Combine(root, "backups"))); Assert.IsTrue(File.Exists(big));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
}

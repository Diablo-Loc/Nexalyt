using System.IO;
using System.Security.Cryptography;
using Nexalyt.Desktop;
namespace Nexalyt.Tests;

[TestClass]
public sealed class UninstallFileRecoveryTests
{
    [TestMethod]
    public void CompactDirectoryMappingFitsJournalWhenLegacyEmbeddingExceedsQuota()
    {
        var root = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            using var parent = new CleanerFileAccess(root); var security = CleanerFileAccess.Security(parent.Root);
            var identity = string.Join('/', Enumerable.Repeat("0123456789ABCDEF:0123456789ABCDEF:0123456789ABCDEF", 14));
            var receipt = new FileRecoveryReceipt(3, Guid.NewGuid(), DeepStorage.Group(Path.Combine(root, "App", "D1")), "Owned", identity, 0, DateTime.UtcNow.ToFileTimeUtc(), StartupManager.Hash(security))
            { InstallRoot = Path.Combine(root, "App"), DirectorySecurity = security, DirectoryIdentity = identity + "/0123456789ABCDEF:0123456789ABCDEF:0123456789ABCDEF" };
            var evidence = "NXAPPFILE1:" + System.Text.Json.JsonSerializer.Serialize(receipt);
            Assert.AreEqual(1, UninstallFileRecovery.Pending([new(DateTimeOffset.UtcNow, UninstallFileRecovery.Action, "BackupVerified", evidence)], []).Count);
            var legacy = System.Text.Json.JsonSerializer.Serialize(new { Receipt = receipt, Current = receipt.DirectoryIdentity }); Assert.IsTrue(legacy.Length > 3000);
            var compact = UninstallFileRecovery.DirectoryMapEvidence(receipt, receipt.DirectoryIdentity!);
            using var doc = System.Text.Json.JsonDocument.Parse(compact);
            Assert.AreEqual(2, doc.RootElement.GetProperty("Version").GetInt32()); Assert.AreEqual(receipt.Id, doc.RootElement.GetProperty("ReceiptId").GetGuid());
            Assert.AreEqual(StartupManager.Hash(evidence), doc.RootElement.GetProperty("ReceiptSha256").GetString()); Assert.IsFalse(doc.RootElement.TryGetProperty("Receipt", out _));
            Assert.IsTrue(UninstallFileRecovery.DirectoryMapEvidence(receipt, new string('F', 1900)).Length <= 3000);
            using var journal = new MaintenanceJournal(ledger, Guid.NewGuid(), "Owned mapping quota", new string('A', 64)); journal.Append("Completed", compact);
            Assert.ThrowsExactly<IOException>(() => UninstallFileRecovery.DirectoryMapEvidence(receipt, new string('F', 1901)));
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
    }
    [TestMethod]
    public async Task DeepDirectoryTreeAndFileRestoreWithoutOversizedMappingOrOverwritingControls()
    {
        var root = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture(); var store = SafeCleanerTests.CreateFixture(); var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            var path = root; for (var i = 0; i < 10; i++) { path = Path.Combine(path, "D" + i); Directory.CreateDirectory(path); }
            var file = Path.Combine(path, "owned.dat"); File.WriteAllText(file, "Owned deep directory restoration"); var control = Path.Combine(root, "keep.key"); File.WriteAllText(control, "Keep control");
            var app = new InstalledApplication("Owned deep trial", "1", "Fixture", "Supplied") { EntryId = "CurrentUser|Registry64|OwnedDeepTrial", InstallLocation = root };
            var baseline = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            var review = await UninstallAnalysis.ReviewCoreAsync(true, baseline, [], CancellationToken.None);
            var selected = review.Files.Where(row => row.CanSelect).ToArray(); Assert.AreEqual(1, selected.Length);
            var directories = UninstallFileRecovery.PreviewDirectories(baseline, selected, CancellationToken.None);
            Assert.IsTrue(directories.Any(row => System.Text.Json.JsonSerializer.Serialize(new { Receipt = row, Current = row.DirectoryIdentity }).Length > 3000));
            var preview = SafeCleaner.Preview(selected.Select(row => new MaintenanceFile(DeepStorage.Group(path), Path.GetFileName(row.Path), row.Bytes, row.Modified)), false, residueScope: baseline);
            Assert.AreEqual(1, SafeCleaner.ExecuteCore(new(preview.Targets, preview.Skipped, false, recoverFiles: true, residueScope: baseline), ledger, SafeCleaner.Root, CancellationToken.None, store).Deleted);
            var deleted = 0; foreach (var directory in directories) { if (UninstallFileRecovery.DeleteEmptyDirectory(directory, ledger)) { deleted++; } }
            Assert.AreEqual(10, deleted); Assert.IsFalse(Directory.Exists(Path.Combine(root, "D0"))); Assert.AreEqual("Keep control", File.ReadAllText(control));
            var pending = UninstallFileRecovery.Pending(ledger); Assert.AreEqual(11, pending.Count);
            foreach (var receipt in pending) { UninstallFileRecovery.Restore(receipt, store, ledger); }
            Assert.AreEqual("Owned deep directory restoration", File.ReadAllText(file)); Assert.AreEqual("Keep control", File.ReadAllText(control)); Assert.AreEqual(0, UninstallFileRecovery.Pending(ledger).Count);
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); SafeCleanerTests.RemoveFixture(store); SafeCleanerTests.RemoveFixture(evidence); }
    }
    [TestMethod]
    [DataRow("legacy")]
    [DataRow("wrong-hash")]
    [DataRow("wrong-id")]
    [DataRow("bad-schema")]
    public async Task DirectoryMappingsRequireTheExactVerifiedReceiptAndRetainLegacySupport(string format)
    {
        var root = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture(); var store = SafeCleanerTests.CreateFixture(); var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            var folder = Path.Combine(root, "Owned"); Directory.CreateDirectory(folder); var file = Path.Combine(folder, "owned.dat"); File.WriteAllText(file, "Owned map binding");
            var app = new InstalledApplication("Owned map trial", "1", "Fixture", "Supplied") { EntryId = "CurrentUser|Registry64|OwnedMapTrial", InstallLocation = root };
            var baseline = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            var review = await UninstallAnalysis.ReviewCoreAsync(true, baseline, [], CancellationToken.None);
            var directory = UninstallFileRecovery.PreviewDirectories(baseline, review.Files, CancellationToken.None).Single(row => row.Name == "Owned");
            var preview = SafeCleaner.Preview(review.Files.Select(row => new MaintenanceFile(DeepStorage.Group(folder), Path.GetFileName(row.Path), row.Bytes, row.Modified)), false, residueScope: baseline);
            Assert.AreEqual(1, SafeCleaner.ExecuteCore(new(preview.Targets, preview.Skipped, false, recoverFiles: true, residueScope: baseline), ledger, SafeCleaner.Root, CancellationToken.None, store).Deleted);
            Assert.IsTrue(UninstallFileRecovery.DeleteEmptyDirectory(directory, ledger));
            var fileReceipt = UninstallFileRecovery.Pending(ledger).Single(row => !row.Directory);
            string current;
            using (var parent = new CleanerFileAccess(root))
            using (var node = parent.RecoveryDirectory("Owned", directory.DirectorySecurity!))
            { var facts = CleanerFileAccess.Query(node); current = $"{parent.Identity}/{facts.Volume:X16}:{facts.Low:X16}:{facts.High:X16}"; }
            var map = format == "bad-schema" ? "{\"Version\":\"unknown\"}" : format == "legacy" ? System.Text.Json.JsonSerializer.Serialize(new { Receipt = directory, Current = current })
                : System.Text.Json.JsonSerializer.Serialize(new { Version = 2, ReceiptId = format == "wrong-id" ? Guid.NewGuid() : directory.Id, ReceiptSha256 = format == "wrong-hash" ? new string('0', 64) : StartupManager.Hash("NXAPPFILE1:" + System.Text.Json.JsonSerializer.Serialize(directory)), Current = current });
            using (var journal = new MaintenanceJournal(ledger, Guid.NewGuid(), "Ứng dụng · danh tính thư mục khôi phục", new string('A', 64))) { journal.Append("Completed", map); }
            if (format == "legacy") { UninstallFileRecovery.Restore(fileReceipt, store, ledger); Assert.AreEqual("Owned map binding", File.ReadAllText(file)); }
            else { Assert.ThrowsExactly<IOException>(() => UninstallFileRecovery.Restore(fileReceipt, store, ledger)); Assert.IsFalse(File.Exists(file)); }
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); SafeCleanerTests.RemoveFixture(store); SafeCleanerTests.RemoveFixture(evidence); }
    }
    [TestMethod]
    public void NewRecoveryDirectoryRetainsAutoInheritedAclAndNeverChangesExistingObjects()
    {
        var outer = SafeCleanerTests.CreateFixture();
        try
        {
            var parentPath = Path.Combine(outer, "Inherited"); Directory.CreateDirectory(parentPath);
            using (var owner = new CleanerFileAccess(outer))
            using (var parentNode = owner.EmptyDirectory("Inherited", false))
            {
                var security = new System.Security.AccessControl.DirectorySecurity();
                security.SetSecurityDescriptorSddlForm(CleanerFileAccess.Security(parentNode.Handle), System.Security.AccessControl.AccessControlSections.Access);
                // Reproduce the installed LocalAppData control bit using fixture ACLs.
                security.SetAccessRuleProtection(false, true);
                new DirectoryInfo(parentPath).SetAccessControl(security);
            }
            var original = Path.Combine(parentPath, "Original"); Directory.CreateDirectory(original);
            using var parent = new CleanerFileAccess(parentPath);
            var beforeParent = CleanerFileAccess.Security(parent.Root);
            using var source = parent.EmptyDirectory("Original", false);
            var expected = CleanerFileAccess.Security(source.Handle);
            Assert.IsTrue((new System.Security.AccessControl.RawSecurityDescriptor(expected).ControlFlags & System.Security.AccessControl.ControlFlags.DiscretionaryAclAutoInherited) != 0);
            using (var restored = parent.RecoveryDirectory("Restored", expected)) { Assert.AreEqual(expected, CleanerFileAccess.Security(restored)); }
            var occupied = Path.Combine(parentPath, "Occupied"); Directory.CreateDirectory(occupied); File.WriteAllText(Path.Combine(occupied, "keep.dat"), "Keep unchanged");
            using var existing = parent.EmptyDirectory("Occupied", false); var existingAcl = CleanerFileAccess.Security(existing.Handle);
            Assert.Throws<IOException>(() => { using var rejected = parent.RecoveryDirectory("Occupied", expected); });
            Assert.AreEqual(existingAcl, CleanerFileAccess.Security(existing.Handle)); Assert.AreEqual("Keep unchanged", File.ReadAllText(Path.Combine(occupied, "keep.dat")));
            Assert.AreEqual(beforeParent, CleanerFileAccess.Security(parent.Root));
        }
        finally { SafeCleanerTests.RemoveFixture(outer); }
    }
    [TestMethod]
    public void AdministrativeConsentReceiptIsClosedBeforeRecoveryCatalogValidation()
    {
        var ledger = SafeCleanerTests.CreateFixture(); var root = SafeCleanerTests.CreateFixture();
        try
        {
            var receipt = new FileRecoveryReceipt(2, Guid.NewGuid(), DeepStorage.Group(root), "owned.dat", "owned-parent", 1, DateTime.UtcNow.ToFileTimeUtc(), new string('A', 64)) { InstallRoot = root };
            using (var backup = new MaintenanceJournal(ledger, Guid.NewGuid(), UninstallFileRecovery.Action, new string('A', 64))) { backup.Append("BackupVerified", "NXAPPFILE1:" + System.Text.Json.JsonSerializer.Serialize(receipt)); }
            UninstallFileHelper.RecordAdministrativeEvent(ledger, "Completed", new string('B', 64), "Owned consent only; no effects", authorization: true);
            CollectionAssert.AreEqual(new[] { receipt }, UninstallFileRecovery.Pending(ledger).ToArray());
            UninstallFileHelper.RecordAdministrativeEvent(ledger, "Completed", new string('B', 64), "Owned verified result");
            CollectionAssert.AreEqual(new[] { receipt }, UninstallFileRecovery.Pending(ledger).ToArray());
        }
        finally { SafeCleanerTests.RemoveFixture(ledger); SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task ModelBatchPreviewReleasesBaselineReaderBeforeDirectoryPreview()
    {
        var root = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture(); var store = SafeCleanerTests.CreateFixture(); var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            var cache = Path.Combine(root, "Cache"); Directory.CreateDirectory(cache); var path = Path.Combine(cache, "owned.dat"); File.WriteAllText(path, "Owned model preview");
            var app = new InstalledApplication("Owned preview trial", "1", "Fixture", "Supplied") { EntryId = "CurrentUser|Registry64|OwnedPreviewTrial", InstallLocation = root };
            var baseline = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            var review = await UninstallAnalysis.ReviewCoreAsync(true, baseline, [], CancellationToken.None);
            using var model = new MaintenanceViewModel(); var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            typeof(MaintenanceViewModel).GetField("_uninstallBaseline", flags)!.SetValue(model, baseline);
            typeof(MaintenanceViewModel).GetField("_uninstallReview", flags)!.SetValue(model, review);
            typeof(MaintenanceViewModel).GetField("_uninstallReviewedAt", flags)!.SetValue(model, DateTimeOffset.UtcNow);
            typeof(MaintenanceViewModel).GetField("_journalAvailable", flags)!.SetValue(model, true);
            review.Files.Single().Selected = true;
            var plan = await model.PreviewUninstallFileBatchAsync(ledger, store);
            Assert.IsNotNull(plan, model.UninstallStatus); Assert.AreEqual(1, plan.Files.Count); Assert.AreEqual(2, plan.Directories.Count);
            Assert.AreEqual("Owned model preview", File.ReadAllText(path)); Assert.AreEqual(0, Directory.GetFiles(ledger, "*.nxmaint").Length);
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); SafeCleanerTests.RemoveFixture(store); SafeCleanerTests.RemoveFixture(evidence); }
    }
    [TestMethod]
    public void EmptyFolderScopeNeverAdmitsGlobalTempOrSharedSecurityBranches()
    {
        var temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        Assert.IsFalse(UninstallFileRecovery.DirectoryPathAllowed(temp, temp));
        Assert.IsFalse(UninstallFileRecovery.DirectoryPathAllowed(@"C:\ProgramData\Microsoft", @"C:\ProgramData\Microsoft"));
        Assert.IsFalse(UninstallFileRecovery.DirectoryPathAllowed(@"C:\Owned\Credentials", @"C:\Owned"));
        Assert.IsTrue(UninstallFileRecovery.DirectoryPathAllowed(@"C:\OwnedFixture\Trial", @"C:\OwnedFixture\Trial"));
    }
    [TestMethod]
    public async Task EmptyResidueDirectoriesRestoreParentsBeforeFilesAndPreserveAcl()
    {
        var root = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture(); var store = SafeCleanerTests.CreateFixture(); var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            var nested = Path.Combine(root, "Owned", "Cache"); Directory.CreateDirectory(nested);
            var path = Path.Combine(nested, "owned.dat"); File.WriteAllText(path, "Owned directory restoration fixture");
            var sibling = Path.Combine(root, "UnselectedEmpty"); Directory.CreateDirectory(sibling);
            var app = new InstalledApplication("Owned directory trial", "1", "Fixture", "Supplied") { EntryId = "CurrentUser|Registry64|OwnedDirectoryTrial", InstallLocation = root };
            var baseline = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            var review = await UninstallAnalysis.ReviewCoreAsync(true, baseline, [], CancellationToken.None);
            var files = review.Files.ToArray(); var dirs = UninstallFileRecovery.PreviewDirectories(baseline, files, CancellationToken.None);
            Assert.AreEqual(3, dirs.Length); Assert.IsFalse(dirs.Any(row => row.Name == "UnselectedEmpty"));
            var preview = SafeCleaner.Preview(files.Select(row => new MaintenanceFile(DeepStorage.Group(nested), Path.GetFileName(row.Path), row.Bytes, row.Modified)), false, residueScope: baseline);
            var result = SafeCleaner.ExecuteCore(new(preview.Targets, preview.Skipped, false, recoverFiles: true, residueScope: baseline), ledger, SafeCleaner.Root, CancellationToken.None, store);
            Assert.AreEqual(1, result.Deleted);
            foreach (var dir in dirs) { Assert.AreEqual(dir.InstallRoot != Path.Combine(DeepStorage.ResolveRoot(dir.Group), dir.Name), UninstallFileRecovery.DeleteEmptyDirectory(dir, ledger)); }
            Assert.IsFalse(Directory.Exists(Path.Combine(root, "Owned"))); Assert.IsTrue(Directory.Exists(root)); Assert.IsTrue(Directory.Exists(sibling));
            var pending = UninstallFileRecovery.Pending(ledger); Assert.AreEqual(3, pending.Count); Assert.IsTrue(pending[0].Directory); Assert.AreEqual("Owned", pending[0].Name);
            Directory.CreateDirectory(Path.Combine(root, "Owned"));
            Assert.Throws<IOException>(() => UninstallFileRecovery.Restore(pending[0], store, ledger));
            Assert.IsTrue(Directory.Exists(Path.Combine(root, "Owned")), "Recovery must preserve a new existing directory.");
            Directory.Delete(Path.Combine(root, "Owned")); // Exact newly created empty fixture only.
            foreach (var receipt in pending) { UninstallFileRecovery.Restore(receipt, store, ledger); }
            Assert.AreEqual("Owned directory restoration fixture", File.ReadAllText(path));
            using var parent = new CleanerFileAccess(Path.GetDirectoryName(nested)!); using var restored = parent.EmptyDirectory("Cache", false);
            Assert.AreEqual(dirs.Single(row => row.Name == "Cache").DirectorySecurity, CleanerFileAccess.Security(restored.Handle));
            Assert.AreEqual(0, UninstallFileRecovery.Pending(ledger).Count);
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); SafeCleanerTests.RemoveFixture(store); SafeCleanerTests.RemoveFixture(evidence); }
    }
    [TestMethod]
    public void EmptyDirectoryWithAnAlternateDataStreamIsNeverAdmitted()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var path = Path.Combine(root, "Owned"); Directory.CreateDirectory(path);
            File.WriteAllText(path + ":owned-stream", "Preserve directory stream");
            using var parent = new CleanerFileAccess(root);
            Assert.ThrowsExactly<IOException>(() => { using var node = parent.EmptyDirectory("Owned", true); });
            Assert.AreEqual("Preserve directory stream", File.ReadAllText(path + ":owned-stream"));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task EntireEmptyApplicationScopeRestoresBeforeItsBackedUpFile()
    {
        var outer = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture(); var store = SafeCleanerTests.CreateFixture(); var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            var root = Path.Combine(outer, "OwnedApp"); Directory.CreateDirectory(root); var path = Path.Combine(root, "owned.dat"); File.WriteAllText(path, "Owned app root");
            var app = new InstalledApplication("Owned root trial", "1", "Fixture", "Supplied") { EntryId = "CurrentUser|Registry64|OwnedRootTrial", InstallLocation = root };
            var baseline = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            var review = await UninstallAnalysis.ReviewCoreAsync(true, baseline, [], CancellationToken.None);
            var directory = UninstallFileRecovery.PreviewDirectories(baseline, review.Files, CancellationToken.None).Single(); Assert.AreEqual("OwnedApp", directory.Name);
            var preview = SafeCleaner.Preview(review.Files.Select(row => new MaintenanceFile(DeepStorage.Group(root), Path.GetFileName(row.Path), row.Bytes, row.Modified)), false, residueScope: baseline);
            Assert.AreEqual(1, SafeCleaner.ExecuteCore(new(preview.Targets, preview.Skipped, false, recoverFiles: true, residueScope: baseline), ledger, SafeCleaner.Root, CancellationToken.None, store).Deleted);
            Assert.IsTrue(UninstallFileRecovery.DeleteEmptyDirectory(directory, ledger)); Assert.IsFalse(Directory.Exists(root)); Assert.IsTrue(Directory.Exists(outer));
            foreach (var receipt in UninstallFileRecovery.Pending(ledger)) { UninstallFileRecovery.Restore(receipt, store, ledger); }
            Assert.AreEqual("Owned app root", File.ReadAllText(path)); Assert.AreEqual(0, UninstallFileRecovery.Pending(ledger).Count);
        }
        finally { SafeCleanerTests.RemoveFixture(outer); SafeCleanerTests.RemoveFixture(ledger); SafeCleanerTests.RemoveFixture(store); SafeCleanerTests.RemoveFixture(evidence); }
    }
    [TestMethod]
    public async Task EmptyFolderReceiptsShareBoundedJournalsAcrossMoreThanOneBatch()
    {
        var root = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture(); var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            for (var i = 0; i < 41; i++) { var dir = Path.Combine(root, "Owned" + i); Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "owned.dat"), "Owned"); }
            var app = new InstalledApplication("Owned folder batch", "1", "Fixture", "Supplied") { EntryId = "CurrentUser|Registry64|OwnedFolderBatch", InstallLocation = root };
            var baseline = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            var review = await UninstallAnalysis.ReviewCoreAsync(true, baseline, [], CancellationToken.None);
            var directories = UninstallFileRecovery.PreviewDirectories(baseline, review.Files, CancellationToken.None);
            Assert.AreEqual(42, directories.Length);
            foreach (var row in review.Files) { Assert.IsTrue(UninstallAnalysis.Within(row.Path, root)); File.Delete(row.Path); } // Fixture payload only; exercise directory receipt scale separately.
            foreach (var chunk in directories.Chunk(40))
            {
                using var journal = new MaintenanceJournal(ledger, Guid.NewGuid(), UninstallFileRecovery.Action, new string('A', 64)); journal.Append("Started", "Owned directory batch");
                foreach (var directory in chunk) { Assert.IsTrue(UninstallFileRecovery.DeleteEmptyDirectory(directory, ledger, active: journal)); }
                journal.Append("Completed", "Owned batch complete");
            }
            Assert.AreEqual(2, Directory.GetFiles(ledger, "*.nxmaint").Length);
            var pending = UninstallFileRecovery.Pending(ledger); Assert.AreEqual(42, pending.Count);
            foreach (var receipt in pending) { UninstallFileRecovery.Restore(receipt, ledger: ledger); }
            Assert.AreEqual(41, Directory.GetDirectories(root).Length); Assert.AreEqual(0, UninstallFileRecovery.Pending(ledger).Count);
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); SafeCleanerTests.RemoveFixture(evidence); }
    }
    [TestMethod]
    public async Task EmptyDirectoryCleanupRetainsNonemptyChangedCancelledAndOccupiedTargets()
    {
        var root = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture(); var evidence = SafeCleanerTests.CreateFixture();
        try
        {
            var dir = Path.Combine(root, "Owned"); Directory.CreateDirectory(dir); var path = Path.Combine(dir, "owned.dat"); File.WriteAllText(path, "Keep");
            var app = new InstalledApplication("Owned directory trial", "1", "Fixture", "Supplied") { EntryId = "CurrentUser|Registry64|OwnedDirectoryTrial", InstallLocation = root };
            var baseline = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            var review = await UninstallAnalysis.ReviewCoreAsync(true, baseline, [], CancellationToken.None);
            var dirs = UninstallFileRecovery.PreviewDirectories(baseline, review.Files, CancellationToken.None); var receipt = dirs.Single(row => row.Name == "Owned");
            Assert.IsFalse(UninstallFileRecovery.DeleteEmptyDirectory(receipt, ledger)); Assert.AreEqual("Keep", File.ReadAllText(path)); Assert.AreEqual(0, UninstallFileRecovery.Pending(ledger).Count);
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() => UninstallFileRecovery.DeleteEmptyDirectory(receipt, ledger, token: cancel.Token));
            Directory.Move(dir, Path.Combine(root, "Original")); Directory.CreateDirectory(dir);
            Assert.ThrowsExactly<IOException>(() => UninstallFileRecovery.DeleteEmptyDirectory(receipt, ledger));
            Assert.IsTrue(Directory.Exists(dir)); Assert.AreEqual("Keep", File.ReadAllText(Path.Combine(root, "Original", "owned.dat")));
            Assert.ThrowsExactly<IOException>(() => UninstallFileRecovery.Restore(receipt, ledger: ledger));
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); SafeCleanerTests.RemoveFixture(evidence); }
    }
    [TestMethod]
    public void RecoveryCatalogSurvivesMoreThan8192JournalRecordsWithoutRelaxingCheckpointReaders()
    {
        var root = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            for (var batch = 0; batch < 70; batch++)
            {
                using var journal = new MaintenanceJournal(ledger, Guid.NewGuid(), UninstallFileRecovery.Action, new string('A', 64));
                journal.Append("Started", "Owned metadata fixture");
                for (var i = 0; i < 40; i++)
                {
                    var receipt = new FileRecoveryReceipt(2, Guid.NewGuid(), DeepStorage.Group(root), $"owned-{batch}-{i}.dat", "owned-parent", 1, DateTime.UtcNow.ToFileTimeUtc(), new string('A', 64)) { InstallRoot = root };
                    journal.Append("BackupVerified", "NXAPPFILE1:" + System.Text.Json.JsonSerializer.Serialize(receipt));
                    journal.Append("FileIntent", "Owned metadata fixture"); journal.Append("FileDeleted", "Owned metadata fixture");
                }
                journal.Append("Completed", "Owned metadata fixture");
            }
            Assert.ThrowsExactly<IOException>(() => MaintenanceJournal.ReadRecords(ledger, UninstallFileRecovery.Action));
            Assert.AreEqual(2800, UninstallFileRecovery.Pending(ledger).Count);
            Assert.AreEqual(0, Directory.GetFiles(root).Length, "This scale probe writes journals, never app payloads.");
            var path = Directory.GetFiles(ledger, "*.nxmaint")[0]; File.AppendAllText(path, "truncated");
            Assert.ThrowsExactly<IOException>(() => UninstallFileRecovery.Pending(ledger), "An incomplete chain must not produce a partial recovery catalog.");
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
    }
    [TestMethod]
    public void WholeSelectionBackupPreflightRejectsQuotaBeforeAnyDeletion()
    {
        var store = SafeCleanerTests.CreateFixture();
        try
        {
            UninstallFileRecovery.EnsureCapacity(100, 2, CancellationToken.None, store);
            Assert.ThrowsExactly<IOException>(() => UninstallFileRecovery.EnsureCapacity(UninstallFileRecovery.MaximumPlanBytes, 1, CancellationToken.None, store));
            Assert.ThrowsExactly<IOException>(() => UninstallFileRecovery.EnsureCapacity(0, UninstallFileRecovery.MaximumStoreEntries, CancellationToken.None, store));
            Assert.AreEqual(0, Directory.GetFiles(store, "*.nxmaint").Length);
        }
        finally { SafeCleanerTests.RemoveFixture(store); }
    }
    [TestMethod]
    public async Task CancelledOrBlockedBatchNeverStartsTheNextChunk()
    {
        foreach (var state in new[] { "Cancelled", "Blocked" })
        {
            var rows = Enumerable.Range(0, 81).Select(i => new StorageEntry(@"C:\Owned\" + i + ".dat", false, 1, DateTimeOffset.UnixEpoch, new("Review", "Owned fixture", true))).ToArray();
            var baseline = new UninstallBaseline(new("Owned", "1", "Fixture", "Supplied"), DateTimeOffset.UtcNow, null, [], "Supplied");
            var previews = 0; var effects = 0; var completed = 0;
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => UninstallFileBatches.RunAsync(rows, () => true,
                chunk => { previews++; return Task.FromResult(new CleanerPlan(chunk.Select(row => new CleanerTarget(DeepStorage.Group(@"C:\Owned"), Path.GetFileName(row.Path), "supplied-parent", new(1, 2, 0, row.Bytes, 4096, row.Modified.ToFileTime(), 0, 0, 1, false, false))).ToArray(), [], false, recoverFiles: true, residueScope: baseline)); },
                _ => { effects++; return Task.FromResult(new CleanerResult(0, 40, 0, 0, 0, null, true, state, "Owned fixture")); },
                (_, _) => completed++, CancellationToken.None));
            Assert.AreEqual(1, previews); Assert.AreEqual(1, completed); Assert.AreEqual(1, effects);
        }
    }
    [TestMethod]
    public void AdministrativeResultRetainsPreviewSkippedRowsAndReasons()
    {
        var plan = new CleanerPlan([], ["owned-locked.dat: kept", "owned-changed.dat: kept"], false, recoverFiles: true, administrative: true);
        var result = UninstallFileHelper.AccountPreviewSkips(plan, new(1, 0, 0, 1, 1, null, true, "Completed", "owned.dat removed"));
        Assert.AreEqual(2, result.Skipped); Assert.AreEqual("Partial", result.State);
        StringAssert.Contains(result.Details, "owned-locked.dat"); StringAssert.Contains(result.Details, "owned.dat removed");
    }
    private static readonly int[] OwnedBatchSizes = [40, 40, 1], LargeOwnedBatchSizes = [40, 40, 40, 40, 40, 40, 1];
    [TestMethod]
    [DataRow(81)]
    [DataRow(241)]
    public async Task SelectedResidueBatchesDeleteAndRestoreOwnedFilesBeyondTheSingleBatchLimit(int count)
    {
        var root = SafeCleanerTests.CreateFixture(); var evidence = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture(); var backups = SafeCleanerTests.CreateFixture();
        try
        {
            for (var i = 0; i < count; i++) { File.WriteAllText(Path.Combine(root, i == 0 ? "owned-module.dll" : i + ".dat"), "Owned payload " + i); }
            var control = Path.Combine(root, "keep.key"); File.WriteAllText(control, "Keep unchanged");
            var app = new InstalledApplication("Owned batch fixture", "1", "Fixture", "Supplied") { EntryId = "CurrentUser|Registry64|OwnedBatchFixture", InstallLocation = root };
            var before = await UninstallAnalysis.PrepareCoreAsync([], app, [app], CancellationToken.None, evidenceRoot: evidence);
            var review = await UninstallAnalysis.ReviewCoreAsync(true, before, [], CancellationToken.None);
            var index = (UninstallEvidenceIndex)review.Files; index.SelectScope(null, true, CancellationToken.None);
            var selection = index.Selected; Assert.AreEqual(count, selection.Count);
            var chunks = new List<int>(); var deleted = 0;
            await UninstallFileBatches.RunAsync(selection, () => true,
                rows =>
                {
                    var p = SafeCleaner.Preview(rows.Select(row => new MaintenanceFile(DeepStorage.Group(root), Path.GetFileName(row.Path), row.Bytes, row.Modified)), false, residueScope: before);
                    return Task.FromResult(new CleanerPlan(p.Targets, p.Skipped, false, recoverFiles: true, residueScope: before));
                },
                plan => Task.FromResult(SafeCleaner.ExecuteCore(plan, ledger, SafeCleaner.Root, CancellationToken.None, backups)),
                (result, count) => { chunks.Add(count); deleted += result.Deleted; }, CancellationToken.None);
            CollectionAssert.AreEqual(count == 81 ? OwnedBatchSizes : LargeOwnedBatchSizes, chunks); Assert.AreEqual(count, deleted);
            Assert.AreEqual("Keep unchanged", File.ReadAllText(control));
            var receipts = UninstallFileRecovery.Pending(ledger); Assert.AreEqual(count, receipts.Count);
            foreach (var receipt in receipts) { UninstallFileRecovery.Restore(receipt, backups, ledger); }
            for (var i = 0; i < count; i++) { Assert.AreEqual("Owned payload " + i, File.ReadAllText(Path.Combine(root, i == 0 ? "owned-module.dll" : i + ".dat"))); }
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(evidence); SafeCleanerTests.RemoveFixture(ledger); SafeCleanerTests.RemoveFixture(backups); }
    }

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
    public void NamedStreamAndOverQuotaFilesArePreservedInsteadOfPermanentFallback()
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
    [TestMethod]
    public void StreamingBackupRoundTripsBeyondOldFileAndPlanLimitsAndRejectsAppendedData()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var data = Path.Combine(root, "data"); Directory.CreateDirectory(data);
            var path = Path.Combine(data, "large.dat");
            using (var f = File.Create(path)) { var chunk = new byte[1024 * 1024]; RandomNumberGenerator.Fill(chunk); for (var i = 0; i < 65; i++) { f.Write(chunk); } }
            var hash = Hash(path); var written = File.GetLastWriteTimeUtc(path);
            var ledger = Path.Combine(root, "ledger"); var backups = Path.Combine(root, "backups");
            var result = SafeCleaner.ExecuteCore(Plan(data, "large.dat"), ledger, SafeCleaner.Root, CancellationToken.None, backups);
            Assert.AreEqual(1, result.Deleted); Assert.IsFalse(File.Exists(path));
            var receipt = UninstallFileRecovery.Pending(ledger).Single(); Assert.AreEqual(2, receipt.Version);
            var blob = Path.Combine(backups, receipt.Id.ToString("N") + ".nxmaint");
            using (var f = new FileStream(blob, FileMode.Append)) { f.WriteByte(1); }
            Assert.Throws<IOException>(() => UninstallFileRecovery.Restore(receipt, backups, ledger)); Assert.IsFalse(File.Exists(path));
            using (var f = new FileStream(blob, FileMode.Open, FileAccess.Write)) { f.SetLength(f.Length - 1); }
            UninstallFileRecovery.Restore(receipt, backups, ledger);
            Assert.AreEqual(hash, Hash(path)); Assert.AreEqual(written, File.GetLastWriteTimeUtc(path));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    [TestMethod]
    public void LegacyBackupStillRestoresAndCancellationDoesNotCreateDestination()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var data = Path.Combine(root, "data"); Directory.CreateDirectory(data); var path = Path.Combine(data, "legacy.dat"); File.WriteAllText(path, "owned legacy");
            var plan = Plan(data, "legacy.dat"); var target = plan.Targets.Single();
            var bytes = File.ReadAllBytes(path); var receipt = new FileRecoveryReceipt(1, Guid.NewGuid(), target.Group, target.Name, target.RootIdentity, bytes.Length, target.Facts.Written, Convert.ToHexString(SHA256.HashData(bytes)));
            var backups = Path.Combine(root, "backups"); Directory.CreateDirectory(backups);
            // Store uses the same private inherited fixture ACL as the production owner check.
            var plain = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { Receipt = receipt, Content = bytes });
            File.WriteAllBytes(Path.Combine(backups, receipt.Id.ToString("N") + ".nxmaint"), ProtectedData.Protect(plain, "Nexalyt.Maintenance.FileRecovery/v1"u8.ToArray(), DataProtectionScope.CurrentUser));
            File.Delete(path); using var stop = new CancellationTokenSource(); stop.Cancel();
            Assert.Throws<OperationCanceledException>(() => UninstallFileRecovery.Restore(receipt, backups, Path.Combine(root, "ledger"), token: stop.Token)); Assert.IsFalse(File.Exists(path));
            UninstallFileRecovery.Restore(receipt, backups, Path.Combine(root, "ledger")); Assert.AreEqual("owned legacy", File.ReadAllText(path));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
}

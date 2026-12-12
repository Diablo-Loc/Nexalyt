using System.IO;
using Microsoft.Win32;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class UninstallerTests
{
    [TestMethod]
    public async Task ResidueFilterPagingJumpAndTreeStateRemainConsistentAcrossRebuilds()
    {
        using var model = new MaintenanceViewModel(); var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var rows = Enumerable.Range(0, 251).Select(i => new StorageEntry(@"C:\Owned\Data\owned-" + i + ".dat", false, i, DateTimeOffset.UnixEpoch, new(i % 2 == 0 ? "Review" : "Protected", "Owned", i % 2 == 0))).ToArray();
        rows[250].Selected = true;
        typeof(MaintenanceViewModel).GetField("_uninstallReview", flags)!.SetValue(model, new UninstallReview(true, true, true, null, rows, [], "Owned"));
        await model.LoadUninstallFilePageAsync(reset: true);
        var root = model.UninstallFileTree.Single(); root.Expanded = false; root.Current = true;
        model.BuildUninstallFileTree(); Assert.IsFalse(model.UninstallFileTree.Single().Expanded); Assert.IsTrue(model.UninstallFileTree.Single().Current);
        model.UninstallFilePageInput = "3"; await model.JumpUninstallFilePageAsync(); Assert.AreEqual(51, model.UninstallFilePage.Count); Assert.AreSame(rows[250], model.UninstallFilePage[^1]);
        model.UninstallFilePageInput = "999"; await model.JumpUninstallFilePageAsync(); Assert.AreEqual("3", model.UninstallFilePageInput);
        model.UninstallResidueSearch = "not-found"; model.UninstallResidueSearch = "owned-250.dat"; await model.LoadUninstallFilePageAsync(reset: true);
        Assert.AreEqual(1, model.UninstallFilePage.Count); Assert.AreSame(rows[250], model.UninstallFilePage[0]); Assert.IsTrue(rows[250].Selected);
        model.UninstallResidueFilter = "Giữ lại"; await model.LoadUninstallFilePageAsync(reset: true); Assert.AreEqual(0, model.UninstallFilePage.Count); Assert.IsTrue(rows[250].Selected); StringAssert.Contains(model.UninstallFilesEmpty, "Không có mục khớp");
        model.UninstallResidueSearch = ""; model.UninstallResidueFilter = "Đã chọn"; await model.LoadUninstallFilePageAsync(reset: true); Assert.AreSame(rows[250], model.UninstallFilePage.Single());
        rows[250].Selected = false; await model.RefreshUninstallResidueSelectionAsync(); Assert.AreEqual(0, model.UninstallFilePage.Count);
    }
    private readonly List<string> _indexFixtures = [];
    private Task<UninstallBaseline> PrepareFullAsync(IReadOnlyList<AppRegistration> registrations, InstalledApplication app, IReadOnlyList<InstalledApplication> apps, CancellationToken token, IProgress<StorageScanProgress>? progress = null, IReadOnlyList<string>? dataRoots = null)
    {
        var evidence = SafeCleanerTests.CreateFixture(); _indexFixtures.Add(evidence);
        return UninstallAnalysis.PrepareCoreAsync(registrations, app, apps, token, progress, dataRoots, evidence);
    }
    [TestCleanup]
    public void RemoveOwnedIndexes() { foreach (var root in _indexFixtures) { SafeCleanerTests.RemoveFixture(root); } }
    [STATestMethod]
    [DoNotParallelize]
    [DataRow("normal")]
    [DataRow("cancel")]
    [DataRow("already-closing")]
    [DataRow("closes-during-preview")]
    [DataRow("closes-during-confirmation")]
    [DataRow("benchmark-during-preview")]
    public void ResidueApprovalIsRecheckedAcrossAwaitAndConfirmation(string scenario)
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var main = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        var window = new MainWindow(main); var model = (MaintenanceViewModel)window.MaintenanceState;
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var entry = new StorageEntry(@"C:\Supplied\owned.dat", false, 1, DateTimeOffset.UtcNow, new("Review", "Supplied metadata", true));
        typeof(MaintenanceViewModel).GetField("_journalAvailable", flags)!.SetValue(model, true);
        typeof(MaintenanceViewModel).GetField("_uninstallReview", flags)!.SetValue(model, new UninstallReview(true, true, true, null, [entry], [], "Supplied"));
        typeof(MaintenanceViewModel).GetField("_uninstallReviewedAt", flags)!.SetValue(model, DateTimeOffset.UtcNow);
        var preview = new TaskCompletionSource<CleanerPlan?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var confirms = 0; var effects = 0; var reads = 0;
        var view = new UninstallerView(model, _ =>
        {
            confirms++;
            if (scenario == "closes-during-confirmation") { window.SetValue(MainWindow.WaitingForMaintenanceCloseProperty, true); }
            return scenario != "cancel";
        });
        window.Content = view;
        GamingLabViewModel? capture = null;
        try
        {
            if (scenario == "already-closing") { window.SetValue(MainWindow.WaitingForMaintenanceCloseProperty, true); }
            var work = view.PreviewCleanupAsync(() => { reads++; return preview.Task; }, _ => { effects++; return Task.CompletedTask; });
            if (scenario == "closes-during-preview") { window.SetValue(MainWindow.WaitingForMaintenanceCloseProperty, true); }
            if (scenario == "benchmark-during-preview")
            {
                var game = new GamingLabView(); capture = new GamingLabViewModel();
                typeof(GamingLabViewModel).GetField("_captureStop", flags)!.SetValue(capture, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
                typeof(GamingLabView).GetField("_model", flags)!.SetValue(game, capture);
                typeof(MainWindow).GetField("_gamingLabPage", flags)!.SetValue(window, game);
            }
            // This plan is supplied metadata only; the apply delegate never opens a file/journal.
            preview.SetResult(new CleanerPlan([new("supplied", "owned.dat", "supplied-parent", new(1, 2, 0, 1, 4096, 0, 0, 0, 1, false, false))], [], false));
            ProductExperienceTests.PumpFixtureTask(work);
            Assert.AreEqual(scenario == "already-closing" ? 0 : 1, reads);
            Assert.AreEqual(scenario is "normal" or "cancel" or "closes-during-confirmation" ? 1 : 0, confirms);
            Assert.AreEqual(scenario == "normal" ? 1 : 0, effects);
        }
        finally
        {
            window.SetValue(MainWindow.WaitingForMaintenanceCloseProperty, false);
            if (capture is not null) { typeof(GamingLabViewModel).GetField("_captureStop", flags)!.SetValue(capture, null); }
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult(); window.Close();
            ProductExperienceTests.PumpFixtureTask(closed.Task); ProductExperienceTests.PumpFixtureTask(main.DisposeAsync().AsTask());
        }
    }

    [STATestMethod]
    [DoNotParallelize]
    public void UnreadableBackupInventoryIsNotReportedAsNoBackupsAndCanRecoverOnRefresh()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel();
        typeof(MaintenanceViewModel).GetField("_journalAvailable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(model, true);
        foreach (var error in new Exception[] { new IOException("private-fixture"), new UnauthorizedAccessException("private-fixture"), new System.Security.Cryptography.CryptographicException("private-fixture"), new System.Security.SecurityException("private-fixture") })
        {
            ProductExperienceTests.PumpFixtureTask(model.RefreshFileBackupsAsync(() => throw error));
            Assert.AreEqual(0, model.UninstallFileBackups.Count); Assert.IsNull(model.UninstallFileBackup);
            Assert.IsFalse(model.CanRestoreUninstallFile); Assert.Contains("Không đọc được", model.UninstallFileBackupStatus);
            Assert.DoesNotContain("private-fixture", model.UninstallFileBackupStatus);
        }
        ProductExperienceTests.PumpFixtureTask(model.RefreshFileBackupsAsync(() => []));
        Assert.AreEqual("Chưa có bản sao tệp đã dọn.", model.UninstallFileBackupStatus);
        var receipt = new FileRecoveryReceipt(2, Guid.NewGuid(), DeepStorage.Group(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)), "owned.dat", "supplied-parent", 1, DateTime.UtcNow.ToFileTimeUtc(), new string('A', 64));
        ProductExperienceTests.PumpFixtureTask(model.RefreshFileBackupsAsync(() => [receipt]));
        Assert.AreSame(receipt, model.UninstallFileBackup); Assert.IsTrue(model.CanRestoreUninstallFile);
        Assert.Contains("1 bản sao", model.UninstallFileBackupStatus);
    }

    [TestMethod]
    public async Task ExplicitDataScopeSurvivesCheckpointAndChangedOrNewFilesArePreserved()
    {
        var root = SafeCleanerTests.CreateFixture(); var data = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            var file = Path.Combine(data, "settings.json"); File.WriteAllText(file, "owned settings");
            var app = App(root);
            var baseline = await PrepareFullAsync([], app, [app], CancellationToken.None, dataRoots: [data]);
            UninstallCheckpoints.Save(baseline, ledger); var loaded = UninstallCheckpoints.Load(ledger)!;
            CollectionAssert.AreEqual(new[] { data }, loaded.DataRoots.ToArray());
            var review = await UninstallAnalysis.ReviewCoreAsync(true, loaded, [], CancellationToken.None);
            Assert.IsTrue(review.Files.Single().CanSelect);
            File.AppendAllText(file, "changed"); File.WriteAllText(Path.Combine(data, "new.json"), "new");
            review = await UninstallAnalysis.ReviewCoreAsync(true, loaded, [], CancellationToken.None);
            Assert.IsTrue(review.Files.All(row => !row.CanSelect));
            Assert.Throws<IOException>(() => UninstallAnalysis.EvidenceRoots(app, [Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)]));
            Assert.Throws<IOException>(() => UninstallAnalysis.EvidenceRoots(app, [data, data]));
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(data); SafeCleanerTests.RemoveFixture(ledger); }
    }
    [TestMethod]
    public async Task MalformedAdministrativeFileArgumentsRejectBeforeAccess()
    {
        Assert.AreEqual(2, await UninstallFileHelper.HelperAsync(["--uninstall-file-helper", "bad", "0", "0"]));
        Assert.Throws<IOException>(() => new CleanerFileAccess(Path.GetTempPath(), administrative: true));
    }
    [TestMethod]
    public async Task LargeCheckpointSurvivesRestartAndMissingPartNeverFallsBack()
    {
        var root = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            var app = App(root);
            var baseline = await PrepareFullAsync([], app, [app], CancellationToken.None);
            UninstallCheckpoints.Save(baseline, ledger);
            var oldFiles = Directory.GetFiles(ledger, "*.nxmaint").ToHashSet(StringComparer.OrdinalIgnoreCase);
            var files = Enumerable.Range(0, 1500).Select(i => new StorageEntry(Path.Combine(root, "data-" + i + "-" + new string('x', 90) + ".bin"), false, i, baseline.At, new("Review", "fixture", true))).ToArray();
            var larger = baseline with { Before = new StorageScanResult(baseline.At, [root], files, [], files.Length, files.Length, files.Sum(f => f.Bytes), 0, false, false, "", TimeSpan.Zero, []) };
            var saved = UninstallCheckpoints.Save(larger, ledger);
            Assert.AreEqual(1500, saved.Before!.Files.Count);
            Assert.AreEqual(1500, UninstallCheckpoints.Load(ledger)!.Before!.Files.Count);
            var parts = Directory.GetFiles(ledger, "*.nxmaint").Where(path => !oldFiles.Contains(path)).ToArray();
            Assert.IsTrue(parts.Length > 1, "The checkpoint must cross a journal-file boundary.");
            File.Delete(parts[0]);
            try { Assert.IsNull(UninstallCheckpoints.Load(ledger)); }
            catch (IOException) { /* Missing owned fixture part fails closed, never returns an older baseline. */ }
        }
        finally { SafeCleanerTests.RemoveFixture(root); SafeCleanerTests.RemoveFixture(ledger); }
    }
    [TestMethod]
    public void ProgramFilesResidueUsesSpecificDataScopeWithoutOpeningGeneralDeletion()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OwnedTrial");
        var data = Path.Combine(root, "data.dat");
        Assert.IsTrue(UninstallAnalysis.ResiduePathAllowed(data, root));
        Assert.IsFalse(DeepStorage.Classify(data, false, 0, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow).CanRemove);
        Assert.IsTrue(UninstallAnalysis.ResiduePathAllowed(Path.Combine(root, "app.exe"), root), "A private app binary may be a residue; registration/baseline/held-file/backup checks still apply.");
        Assert.IsFalse(UninstallAnalysis.ResiduePathAllowed(Path.Combine(root, "driver.sys"), root));
        Assert.IsFalse(UninstallAnalysis.ResiduePathAllowed(data, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));
        Assert.IsFalse(UninstallAnalysis.ResiduePathAllowed(data, root, FileAttributes.ReparsePoint));
        Assert.IsFalse(UninstallAnalysis.ResiduePathAllowed(Path.Combine(root, "Common Files", "data.dat"), root));
    }
    private static InstalledApplication App(string root, string id = "fixture") => new("Owned Trial", "1", "Fixture", "Supplied fixture") { EntryId = id, InstallLocation = root };

    [TestMethod]
    public void ResidueTreeShowsLeafNamesAndPreservesExactFolderScope()
    {
        var a = new StorageEntry(@"C:\Owned\Data\settings.json", false, 1, DateTimeOffset.UnixEpoch, new("Review", "Owned", true));
        var b = new StorageEntry(@"C:\Owned\Data\nested\cache.bin", false, 2, DateTimeOffset.UnixEpoch, new("Protected", "Changed", false));
        var roots = UninstallResidueNode.Files([a, b], [@"C:\Owned"]);
        Assert.AreEqual(1, roots.Count); Assert.AreEqual("Owned", roots[0].Name);
        var data = roots[0].Children.Single(); Assert.AreEqual(@"C:\Owned\Data", data.Path);
        Assert.AreEqual("settings.json", data.Children[0].Name);
        Assert.IsFalse(data.Children[1].CanSelect);
        a.Selected = true; Assert.AreEqual(true, data.Selected, "The protected leaf is not implicitly selected.");
    }

    [TestMethod]
    public void RelatedDataSuggestionsAreExactNamesAndRequireAnExplicitSelection()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var data = Path.Combine(root, "OwnedProduct"); Directory.CreateDirectory(data);
            Directory.CreateDirectory(Path.Combine(root, "OwnedProductOther"));
            var app = App(Path.Combine(root, "Install")) with { Name = "OwnedProduct version 1.2" };
            CollectionAssert.AreEqual(new[] { data }, MaintenanceViewModel.FindRelatedDataRoots(app, [root]));
            var changes = 0; var candidate = new UninstallDataCandidate(data, () => changes++);
            Assert.IsFalse(candidate.Selected, "A matching folder name is not ownership consent.");
            candidate.Selected = true; Assert.AreEqual(1, changes);
            CollectionAssert.AreEqual(Array.Empty<string>(), MaintenanceViewModel.FindRelatedDataRoots(app with { Name = "...." }, [root]));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void RegistryTreeParentsAreSelectionScopesAndNeverDeleteTargets()
    {
        var registration = new AppRegistration("Owned value", @"C:\Owned\missing.exe") { DeepKey = @"Software\Owned\Product", ValueName = "Executable" };
        var row = new RegistryResidue(registration, true, "Owned");
        var tree = UninstallResidueNode.RegistryTree([row]);
        Assert.IsNull(tree[0].Registry);
        var leaf = tree[0].Children.Single().Children.Single().Children.Single().Children.Single();
        Assert.AreSame(row, leaf.Registry); Assert.AreEqual("Executable", leaf.Name);
        using var model = new MaintenanceViewModel();
        model.SelectUninstallRegistryScope(tree[0], true);
        Assert.IsTrue(row.Selected);
        Assert.IsTrue(tree[0].Selected);
    }

    [TestMethod]
    public void ResidueConsentCannotBeReusedOrAppliedToAReplacedReview()
    {
        var baseline = new UninstallBaseline(App(@"C:\Owned"), DateTimeOffset.UtcNow, null, [], "Supplied");
        var review = new UninstallReview(true, true, true, null, [], [], "Supplied");
        var plan = new UninstallFileBatchPlan(baseline, review, [], 0);
        Assert.ThrowsExactly<IOException>(() => plan.Claim(baseline, review with { Summary = "New scan" }));
        plan.Claim(baseline, review);
        Assert.ThrowsExactly<IOException>(() => plan.Claim(baseline, review));
    }

    [TestMethod]
    public void ExpiredResidueReviewHasAnExplicitRefreshMessageAndDisablesAdmission()
    {
        using var model = new MaintenanceViewModel(); var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(MaintenanceViewModel).GetField("_uninstallReview", flags)!.SetValue(model, new UninstallReview(true, true, true, null, [], [], "Supplied"));
        typeof(MaintenanceViewModel).GetField("_uninstallReviewedAt", flags)!.SetValue(model, DateTimeOffset.UtcNow.AddMinutes(-6));
        Assert.IsTrue(model.UninstallReviewExpired); StringAssert.Contains(model.UninstallReviewNotice, "Quét lại");
        Assert.IsFalse(model.CanUninstallSelectedFiles); Assert.IsFalse(model.CanUninstallRegistry);
    }
    [TestMethod]
    public async Task ProtectedCheckpointReloadsMetadataAndRevalidatesChangedFiles()
    {
        var fixture = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            var file = Path.Combine(fixture, "owned.dat"); File.WriteAllBytes(file, [1, 2, 3]);
            var app = App(fixture); var before = await PrepareFullAsync([], app, [app], CancellationToken.None);
            UninstallCheckpoints.Save(before, ledger);
            var loaded = UninstallCheckpoints.Load(ledger); Assert.IsNotNull(loaded);
            Assert.AreEqual(before.App, loaded.App); Assert.AreEqual(before.At, loaded.At);
            Assert.AreEqual(before.Before!.FileCount, loaded.Before!.FileCount);
            Assert.AreEqual(file, loaded.Before.Files.Single().Path);
            Assert.IsFalse(loaded.Before.Files.Single().CanSelect);
            var review = await UninstallAnalysis.ReviewCoreAsync(true, loaded, [], CancellationToken.None);
            Assert.IsTrue(review.Files.Single().CanSelect);
            File.AppendAllText(file, "changed");
            review = await UninstallAnalysis.ReviewCoreAsync(true, loaded, [], CancellationToken.None);
            Assert.IsFalse(review.Files.Single().CanSelect);
            StringAssert.Contains(MaintenanceJournal.Read(ledger).Single().Evidence, "mẫu trước gỡ");
            var larger = before with { Before = before.Before with { FileCount = 200, Files = Enumerable.Range(0, 200).Select(index => new StorageEntry(Path.Combine(fixture, "owned-" + index + "-dữ-liệu.dat"), false, index, before.At, new("Review", "supplied", true))).ToArray() } };
            UninstallCheckpoints.Save(larger, ledger);
            Assert.AreEqual(200, UninstallCheckpoints.Load(ledger)!.Before!.Files.Count);
            Assert.IsTrue(MaintenanceJournal.ReadRecords(ledger, UninstallCheckpoints.Action).Count(row => row.State == "SnapshotPart") > 2);
            var largerRegistry = Enumerable.Range(0, 200).Select(index => new AppRegistration("Supplied " + index, "") { RawValue = new string('x', 1500) }).ToArray();
            UninstallCheckpoints.Save(larger with { Registrations = largerRegistry }, ledger);
            var reduced = UninstallCheckpoints.Load(ledger)!;
            Assert.AreEqual(200, reduced.Registrations.Count, "Multipart checkpoints retain this registry evidence instead of reducing it to fit one file.");
            UninstallCheckpoints.Save(before with { At = DateTimeOffset.UtcNow.AddMinutes(-31) }, ledger);
            Assert.IsNotNull(UninstallCheckpoints.Load(ledger), "Older comparison metadata remains available; cleanup requires a fresh review.");
        }
        finally { SafeCleanerTests.RemoveFixture(fixture); SafeCleanerTests.RemoveFixture(ledger); }
    }
    [TestMethod]
    public async Task InterruptedNewCheckpointDoesNotFallBackToOlderSnapshot()
    {
        var fixture = SafeCleanerTests.CreateFixture(); var ledger = SafeCleanerTests.CreateFixture();
        try
        {
            File.WriteAllText(Path.Combine(fixture, "owned.dat"), "owned");
            var app = App(fixture); var baseline = await PrepareFullAsync([], app, [app], CancellationToken.None);
            UninstallCheckpoints.Save(baseline, ledger); Assert.IsNotNull(UninstallCheckpoints.Load(ledger));
            var id = Guid.NewGuid();
            using (var journal = new MaintenanceJournal(ledger, id, UninstallCheckpoints.Action, new string('A', 64)))
            {
                journal.Append("Started", "NXAPPSNAPSHOT1:" + System.Text.Json.JsonSerializer.Serialize(new { Version = 1, Id = id, Sequence = 2L, Index = 0, Count = 1, Digest = new string('A', 64), Data = "" }));
            }
            Assert.IsNull(UninstallCheckpoints.Load(ledger));
            UninstallCheckpoints.Save(baseline, ledger); Assert.IsNotNull(UninstallCheckpoints.Load(ledger));
            var outside = new StorageEntry(Path.Combine(Path.GetPathRoot(fixture)!, "outside.dat"), false, 3, DateTimeOffset.UtcNow, new("Review", "supplied", true));
            Assert.Throws<IOException>(() => UninstallCheckpoints.Save(baseline with { Before = baseline.Before! with { Files = [outside] } }, ledger));
        }
        finally { SafeCleanerTests.RemoveFixture(fixture); SafeCleanerTests.RemoveFixture(ledger); }
    }
    [TestMethod]
    public async Task MissingRegistrationDoesNotMeanCleanAndChangedFilesAreNotSelectable()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var file = Path.Combine(root, "owned.dat"); File.WriteAllBytes(file, [1, 2, 3]);
            var app = App(root); var before = await PrepareFullAsync([], app, [app], CancellationToken.None);
            var installed = await UninstallAnalysis.ReviewCoreAsync(true, before, [app], CancellationToken.None);
            Assert.IsFalse(installed.RegistrationMissing); Assert.IsFalse(installed.Files.Single().CanSelect); Assert.IsTrue(File.Exists(file));
            var removed = await UninstallAnalysis.ReviewCoreAsync(true, before, [], CancellationToken.None);
            Assert.IsTrue(removed.RegistrationMissing); Assert.IsTrue(removed.Files.Single().CanSelect); StringAssert.Contains(removed.Summary, "chưa chứng minh");
            File.AppendAllText(file, "changed");
            var changed = await UninstallAnalysis.ReviewCoreAsync(true, before, [], CancellationToken.None);
            Assert.IsFalse(changed.Files.Single().CanSelect); StringAssert.Contains(changed.Files.Single().Reason, "đã đổi");
            Assert.IsTrue(File.Exists(file));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task OverlapAndUnknownSourceBlockCleanupButOlderEvidenceCanBeReviewed()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            File.WriteAllBytes(Path.Combine(root, "owned.dat"), [3]); var app = App(root);
            var before = await PrepareFullAsync([], app, [app], CancellationToken.None);
            var overlap = App(Path.Combine(root, "shared"), "other");
            Assert.IsFalse(UninstallAnalysis.Exclusive(app, [overlap]));
            var shared = await UninstallAnalysis.ReviewCoreAsync(true, before, [overlap], CancellationToken.None); Assert.IsFalse(shared.Files.Single().CanSelect);
            var unknown = new InstalledApplication("Source unavailable", "", "", "fixture");
            var partial = await UninstallAnalysis.ReviewCoreAsync(true, before, [unknown], CancellationToken.None);
            Assert.IsFalse(partial.RegistrationMissing); Assert.IsFalse(partial.CoverageComplete); Assert.IsFalse(partial.Files.Single().CanSelect);
            var later = await UninstallAnalysis.ReviewCoreAsync(true, before with { At = DateTimeOffset.UtcNow.AddMinutes(-31) }, [], CancellationToken.None);
            Assert.IsTrue(later.Files.Single().CanSelect, "A fresh review must be available after a slow vendor uninstall.");
            using var stop = new CancellationTokenSource(); stop.Cancel();
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => PrepareFullAsync([], app, [app], stop.Token));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public void RootsAndIconMatchingDoNotGuessSharedOrPersonalScope()
    {
        Assert.IsNull(UninstallAnalysis.InstallRoot(App(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles))));
        Assert.IsNull(UninstallAnalysis.InstallRoot(App(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))));
        Assert.IsNull(UninstallAnalysis.InstallRoot(App(@"\\server\share\app")));
        Assert.IsNull(UninstallAnalysis.InstallRoot(App(@"C:\PROGRA~1\App")));
        Assert.IsNull(UninstallAnalysis.IconExecutable("some.exe"));
        Assert.AreEqual(@"C:\Apps\Example\app.exe", UninstallAnalysis.IconExecutable("\"C:\\Apps\\Example\\app.exe\",0"));
    }
    [TestMethod]
    [DoNotParallelize]
    public void UninstallerPageCanRealizeWithoutReadingRegistryOrUninstalling()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var model = new MaintenanceViewModel();
                var view = new UninstallerView(model, _ => throw new AssertFailedException("No cleanup confirmation expected"));
                view.Measure(new System.Windows.Size(1100, 800)); view.Arrange(new System.Windows.Rect(0, 0, 1100, 800)); view.UpdateLayout();
                Assert.AreEqual(0, model.UninstallApps.Count); Assert.IsFalse(model.CanUninstallDelete); Assert.IsFalse(model.CanUninstallOpen);
            }
            catch (Exception error) { failure = error; }
        })
        { IsBackground = true }; thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(5))); Assert.IsNull(failure, failure?.ToString());
    }
    [TestMethod]
    public void OwnedRegistryDefaultValueCanBeRemovedAndRestoredWithoutTouchingOtherValues()
    {
        var root = SafeCleanerTests.CreateFixture(); var keyPath = @"Software\Nexalyt.Tests\Uninstaller\" + Guid.NewGuid().ToString("N");
        try
        {
            using var account = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using (var key = account.CreateSubKey(keyPath + @"\owned.exe"))
            {
                key.SetValue("", Path.Combine(root, "missing.exe"), RegistryValueKind.String); key.SetValue("Path", "keep", RegistryValueKind.String);
            }
            using var read = account.OpenSubKey(keyPath + @"\owned.exe", true)!;
            var target = new AppRegistration("Isolated fixture", Path.Combine(root, "missing.exe"), RegistryHive.CurrentUser, RegistryView.Registry64, "owned.exe", UninstallRegistry.Fingerprint(read));
            var ledger = Path.Combine(root, "ledger");
            var result = UninstallRegistry.ApplyCore(account, keyPath, target, ledger);
            Assert.AreEqual("Completed", result.State); Assert.IsNull(read.GetValue("")); Assert.AreEqual("keep", read.GetValue("Path"));
            var receipt = UninstallRegistry.RestoreReceipt(MaintenanceJournal.Read(ledger)); Assert.IsNotNull(receipt);
            UninstallRegistry.RestoreCore(account, keyPath, receipt, ledger);
            Assert.AreEqual(target.Executable, read.GetValue("")); Assert.AreEqual("keep", read.GetValue("Path"));
            Assert.ThrowsExactly<IOException>(() => UninstallRegistry.RestoreCore(account, keyPath, receipt, ledger));
            read.DeleteValue(""); read.SetValue("Path", "changed");
            Assert.ThrowsExactly<IOException>(() => UninstallRegistry.RestoreCore(account, keyPath, receipt, ledger));
            Assert.AreEqual("changed", read.GetValue("Path")); Assert.IsNull(read.GetValue(""));
        }
        finally
        {
            Assert.IsTrue(keyPath.StartsWith(@"Software\Nexalyt.Tests\Uninstaller\", StringComparison.Ordinal));
            Assert.IsTrue(Guid.TryParseExact(keyPath.Split('\\')[^1], "N", out _));
            using var account = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64); account.DeleteSubKeyTree(keyPath, false);
            SafeCleanerTests.RemoveFixture(root);
        }
    }
    [TestMethod]
    public void SelectionAndBusyNotificationsDoNotReplaceTheBoundApplicationList()
    {
        using var model = new MaintenanceViewModel(); var notifications = new List<string?>();
        model.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        var selected = App(@"C:\Apps\OwnedTrial"); model.UninstallSelected = selected;
        Assert.AreSame(selected, model.UninstallSelected); Assert.IsFalse(notifications.Contains(nameof(model.UninstallApps)));
        var count = notifications.Count; model.UninstallSelected = selected; Assert.AreEqual(count, notifications.Count);
    }
    [TestMethod]
    public async Task RegistryCoverageGapsAreNotPresentedAsApplicationResidues()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var app = App(root); var gap = new AppRegistration("Source depth limit · not a residue", "");
            var before = await PrepareFullAsync([gap], app, [app], CancellationToken.None);
            var after = await UninstallAnalysis.ReviewCoreAsync(true, before, [], CancellationToken.None);
            Assert.AreEqual(1, before.Registrations.Count); Assert.AreEqual(0, after.Registrations.Count);
            Assert.AreEqual("Source depth limit · not a residue", before.Registrations[0].Key);
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [TestMethod]
    public void LargeApplicationQueriesSearchAndSortGloballyBeforeTakingBoundedPages()
    {
        var apps = Enumerable.Range(0, 100_001).Select(i => new InstalledApplication($"Owned fixture {i:D6}", "1", i == 99999 ? "Unique publisher" : "Fixture", "Supplied") { EntryId = "owned-" + i }).ToArray();
        var last = MaintenanceViewModel.QueryApplications(apps, "", "Tất cả", "Tên A–Z", 500, CancellationToken.None);
        Assert.AreEqual(100001, last.Count); Assert.AreEqual(1, last.Page.Length); Assert.AreEqual("owned-100000", last.Page[0].EntryId);
        var found = MaintenanceViewModel.QueryApplications(apps, "Unique publisher", "Desktop", "Tên Z–A", 0, CancellationToken.None);
        Assert.AreEqual(1, found.Count); Assert.AreSame(apps[99999], found.Page.Single());
        var descending = MaintenanceViewModel.QueryApplications(apps, "", "Tất cả", "Tên Z–A", 0, CancellationToken.None);
        Assert.AreEqual(200, descending.Page.Length); Assert.AreSame(apps[^1], descending.Page[0]);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => MaintenanceViewModel.QueryApplications(apps, "", "Tất cả", "Tên A–Z", 0, cancelled.Token));
    }

    [TestMethod]
    public async Task SupersededApplicationQueriesAndDisposalCannotRepublishOldFilters()
    {
        using var model = new MaintenanceViewModel();
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var apps = Enumerable.Range(0, 2001).Select(i => new InstalledApplication($"Owned {i:D4}", "1", "Fixture", "Supplied") { EntryId = "owned-" + i }).ToArray();
        typeof(MaintenanceViewModel).GetField("_uninstallApps", flags)!.SetValue(model, apps);
        model.UninstallSelected = apps[1500];
        model.UninstallSearch = "0001"; model.UninstallSearch = "2000";
        await model.QueryUninstallAppsAsync();
        Assert.AreEqual(1, model.UninstallApps.Count); Assert.AreSame(apps[2000], model.UninstallApps[0]);
        Assert.AreSame(apps[1500], model.UninstallSelected, "Filtering does not silently retarget the selected uninstaller.");
        model.UninstallSelected = null; Assert.AreSame(apps[1500], model.UninstallSelected, "Virtualized row retirement must not clear the action target.");
        var retired = new MaintenanceViewModel(); var pending = retired.QueryUninstallAppsAsync(debounce: true); retired.Dispose(); await pending;
        Assert.AreEqual(0, retired.UninstallApps.Count);
    }
}

using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nexalyt.Desktop;

// Explicit installed-product qualification. Only the reviewed, uniquely named
// fixtures created for this trial can enter the real application executors.
internal static class AdvancedFilesTrial
{
    internal const string Id = "76b09fc96bcd44b59a3178f8285f691e";
    internal static async Task RunAsync(string id)
    {
        if (id != Id) { throw new IOException("OwnedFilesTrialScopeRejected"); }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        var root = Path.Combine(Path.GetTempPath(), "AdvancedCompletionTrial_" + id);
        var install = Path.Combine(root, "DemoApp");
        MaintenanceInspection.RequirePlainPath(install);
        var hashes = new Dictionary<string, string>
        {
            ["OwnedUninstall.exe"] = "F209AA33FBC64463316DFA6A0479E93288BD4CEE5166F83373F7109F670B8AD1",
            ["OwnedUninstall.dll"] = "584E4AA9B8FCD8159AB4F15F2B999E4CDBEE0CF21F1A01156F656AC0F9869A56",
            ["OwnedUninstall.deps.json"] = "8A4DB0FD098AA03CBE6A83740E3E33048ED0D548E1D962F66958D6F50FA8F471",
            ["OwnedUninstall.runtimeconfig.json"] = "3E965CD7CFD553C2FF4E842D8D8019AAAE2DA0A21D92FF85A87573DD8D1B95C6"
        };
        foreach (var item in hashes)
        {
            var path = Path.Combine(install, item.Key);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) != item.Value)
            { throw new IOException("OwnedUninstallerFixtureChanged"); }
        }
        var events = new List<string>();
        var completed = false;
        try
        {
            var apps = StartupManager.Applications(true);
            var app = apps.Single(a => a.Name == "Owned Trial " + id && a.Publisher == "Owned Validation" && a.InstallLocation == install);
            var launch = UninstallLaunch.Preview(app);
            if (launch.File != Path.Combine(install, "OwnedUninstall.exe") || launch.Arguments != "--remove-owned " + id)
            { throw new IOException("OwnedUninstallerCommandChanged"); }
            var dataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OwnedDataTrial_" + id);
            MaintenanceInspection.RequirePlainPath(dataRoot);
            if (Directory.GetFiles(dataRoot).Length != 1 || File.ReadAllText(Path.Combine(dataRoot, "owned-settings.json")) != "Owned administrative data " + id) { throw new IOException("OwnedAdministrativeFixtureChanged"); }
            var baseline = await UninstallAnalysis.PrepareAsync(app, apps, CancellationToken.None, dataRoots: [dataRoot]);
            baseline = UninstallCheckpoints.Save(baseline, MaintenanceJournal.DefaultRoot);
            var loaded = UninstallCheckpoints.Load(MaintenanceJournal.DefaultRoot) ?? throw new IOException("OwnedCheckpointNotReloaded");
            if (!UninstallAnalysis.SameEntry(loaded.App, app)) { throw new IOException("OwnedCheckpointChanged"); }
            if (await UninstallLaunch.RunAsync(launch) != 0) { throw new IOException("OwnedUninstallerFailed"); }
            var review = await UninstallAnalysis.ReviewAsync(loaded, StartupManager.Applications(true), CancellationToken.None);
            if (!review.RegistrationMissing || !review.CoverageComplete || !review.ExclusiveScope) { throw new IOException("OwnedUninstallNotVerified"); }
            events.Add("Registered owned uninstaller ran through installed executor; checkpoint reloaded and absence verified");
            var residue = review.Files.Single(f => f.Path == Path.Combine(install, "owned-residue.dat") && f.CanSelect);
            var original = SHA256.HashData(File.ReadAllBytes(residue.Path));
            var preview = SafeCleaner.Preview([new(DeepStorage.Group(install), "owned-residue.dat", residue.Bytes, residue.Modified)], false, loaded);
            if (preview.Targets.Count != 1) { throw new IOException("OwnedResiduePreviewRejected: " + string.Join("; ", preview.Skipped)); }
            var plan = new CleanerPlan(preview.Targets, preview.Skipped, false, recoverFiles: true, residueScope: loaded);
            var result = SafeCleaner.Execute(plan, MaintenanceJournal.DefaultRoot, CancellationToken.None);
            if (result.Deleted != 1 || !result.JournalVerified || File.Exists(residue.Path)) { throw new IOException("OwnedResidueRemovalUnverified"); }
            var receipt = UninstallFileRecovery.Pending(MaintenanceJournal.DefaultRoot).Single(r => r.Group == DeepStorage.Group(install) && r.Name == "owned-residue.dat");
            UninstallFileRecovery.Restore(receipt);
            if (!original.SequenceEqual(SHA256.HashData(File.ReadAllBytes(residue.Path)))) { throw new IOException("OwnedResidueRestoreMismatch"); }
            events.Add("Owned residue backed up, deleted and restored; original content hash matched");

            var administrativeResidue = review.Files.Single(f => f.Path == Path.Combine(dataRoot, "owned-settings.json") && f.CanSelect);
            var administrativeHash = SHA256.HashData(File.ReadAllBytes(administrativeResidue.Path));
            if (!UninstallFileHelper.NeedsAdministrator([administrativeResidue])) { throw new IOException("OwnedAdministrativeAccessNotRequired"); }
            var administrativePreview = await UninstallFileHelper.PreviewAsync(loaded, [administrativeResidue]);
            if (administrativePreview.Targets.Count != 1 || !administrativePreview.Administrative) { throw new IOException("OwnedAdministrativePreviewRejected: " + string.Join("; ", administrativePreview.Skipped)); }
            var administrativeResult = await UninstallFileHelper.ExecuteAsync(administrativePreview, loaded);
            if (administrativeResult.Deleted != 1 || !administrativeResult.JournalVerified || File.Exists(administrativeResidue.Path)) { throw new IOException("OwnedAdministrativeDeletionUnverified: " + administrativeResult.Summary); }
            var administrativeReceipt = UninstallFileRecovery.Pending(MaintenanceJournal.DefaultRoot).Single(r => r.Group == DeepStorage.Group(dataRoot) && r.Name == "owned-settings.json" && r.RequiresAdministrator);
            await UninstallFileHelper.RestoreAsync(administrativeReceipt);
            if (!administrativeHash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(administrativeResidue.Path)))) { throw new IOException("OwnedAdministrativeRestoreMismatch"); }
            events.Add("Explicit ProgramData scope survived checkpoint; protected owned data previewed/deleted through broker with backup and restored with matching content hash");

            using var model = new MaintenanceViewModel();
            await model.LoadHistoryAsync();
            await model.StartDeepRootsAsync([Path.Combine(root, "Scan")]);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var group = 0; group < 30; group++)
            {
                foreach (var file in model.DeepVisualSnapshot!.Files)
                { if (!seen.Add(file.Path)) { throw new IOException("OwnedScanDuplicate"); } }
                if (!model.CanDeepNext) { break; }
                await model.NextDeepPageAsync();
            }
            if (seen.Count != 4501) { throw new IOException("OwnedScanCoverageMismatch"); }
            model.DeepSearch = "owned-001.bin"; await model.RefreshDeepQueryAsync();
            if (model.DeepVisualSnapshot!.Files.Count != 1) { throw new IOException("OwnedGlobalSearchNotComplete"); }
            var selected = model.DeepVisualSnapshot.Files.Single();
            if (selected.Bytes != 1 || File.ReadAllBytes(selected.Path) is not [0]) { throw new IOException("OwnedScanTargetChanged"); }
            selected.Selected = true;
            var storagePlan = await model.PreviewDeepAsync() ?? throw new IOException("OwnedStoragePreviewUnavailable");
            if (storagePlan.Targets.Count != 1) { throw new IOException("OwnedStoragePreviewScopeChanged"); }
            await model.ExecuteDeepAsync(storagePlan);
            if (File.Exists(selected.Path) || model.CanDeepPreview || Directory.GetFiles(Path.Combine(root, "Scan")).Length != 4500)
            { throw new IOException("OwnedStorageDeletionUnverified"); }
            events.Add("4501 owned scan files reached across global pages; tiny target found by full-index search; exactly one selected one-byte file deleted through preview/executor; result consumed");
            completed = true;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { events.Add(error.ToString()); }
        finally
        {
            using var output = new FileStream(Path.Combine(Path.GetTempPath(), "Nexalyt-AdvancedFilesTrial-" + Guid.NewGuid().ToString("N") + ".json"), FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(output, new { AllConfirmed = completed, Events = events, SourceDllSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Nexalyt.dll")))) });
        }
    }
}

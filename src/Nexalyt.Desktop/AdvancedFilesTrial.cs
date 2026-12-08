using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nexalyt.Desktop;

// Explicit installed-product qualification. Only the reviewed, uniquely named
// fixtures created for this trial can enter the real application executors.
internal static class AdvancedFilesTrial
{
    internal const string Id = "b1f93f2239894103962c5746b7673f7c";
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
            var baseline = await UninstallAnalysis.PrepareAsync(app, apps, CancellationToken.None);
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

            using var model = new MaintenanceViewModel();
            await model.LoadHistoryAsync();
            await model.StartDeepRootsAsync([Path.Combine(root, "Scan")]);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var group = 0; group < 20; group++)
            {
                foreach (var file in model.DeepVisualSnapshot!.Files)
                { if (!seen.Add(file.Path)) { throw new IOException("OwnedScanDuplicate"); } }
                if (!model.CanDeepNext) { break; }
                await model.NextDeepPageAsync();
            }
            if (seen.Count != 451) { throw new IOException("OwnedScanCoverageMismatch"); }
            var selected = model.DeepVisualSnapshot!.Files.Single(f => Path.GetFileName(f.Path) == "owned-001.bin");
            if (selected.Bytes != 1 || File.ReadAllBytes(selected.Path) is not [0]) { throw new IOException("OwnedScanTargetChanged"); }
            selected.Selected = true;
            var storagePlan = await model.PreviewDeepAsync() ?? throw new IOException("OwnedStoragePreviewUnavailable");
            if (storagePlan.Targets.Count != 1) { throw new IOException("OwnedStoragePreviewScopeChanged"); }
            await model.ExecuteDeepAsync(storagePlan);
            if (File.Exists(selected.Path) || model.CanDeepPreview || Directory.GetFiles(Path.Combine(root, "Scan")).Length != 450)
            { throw new IOException("OwnedStorageDeletionUnverified"); }
            events.Add("451 owned scan files reached across groups; exactly one selected one-byte file deleted through preview/executor; result consumed");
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

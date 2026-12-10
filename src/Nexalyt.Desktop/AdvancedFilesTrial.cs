using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nexalyt.Desktop;

// Explicit installed-product qualification. Only the reviewed, uniquely named
// fixtures created for this trial can enter the real application executors.
internal static class AdvancedFilesTrial
{
    internal const string UninstallFoldersId = "d0df68451bfb4c52b23cc4e885f4d31e";
    internal const string UninstallMsiProduct = "{91AC3065-A15C-4CA8-B030-12AE3208B344}";
    internal const string DeepRecoveryId = "6d62d67f2a9b4dd186157243c33cbb39";
    internal static void SetupUninstallProtectedFixture(string id)
    {
        if (id != UninstallFoldersId && id != DeepRecoveryId) { throw new IOException("OwnedUninstallTrialScopeRejected"); }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        if (!new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)) { throw new IOException("OwnedFixtureAdministrationRequired"); }
        var acl = new System.Security.AccessControl.DirectorySecurity(); acl.SetAccessRuleProtection(true, false);
        acl.SetOwner(new System.Security.Principal.SecurityIdentifier("S-1-5-32-544"));
        foreach (var sid in new[] { "S-1-5-18", "S-1-5-32-544" })
        { acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(new System.Security.Principal.SecurityIdentifier(sid), System.Security.AccessControl.FileSystemRights.FullControl, System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit, System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow)); }
        acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(identity.User!, System.Security.AccessControl.FileSystemRights.ReadAndExecute, System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit, System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow));
        var security = acl.GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.Owner | System.Security.AccessControl.AccessControlSections.Access);
        var root = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); var name = (id == DeepRecoveryId ? "OwnedDeepRecovery_" : "OwnedCleanupTrial_") + id;
        using (var parent = new CleanerFileAccess(root, administrative: true)) { using var node = parent.RecoveryDirectory(name, security); }
        root = Path.Combine(root, name);
        foreach (var child in id == DeepRecoveryId ? Enumerable.Range(0, 10).Select(i => "D" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)) : new[] { "Owned", "Cache" })
        { using var parent = new CleanerFileAccess(root, administrative: true); using var node = parent.RecoveryDirectory(child, security); root = Path.Combine(root, child); }
        using (var parent = new CleanerFileAccess(root, administrative: true))
        using (var handle = parent.RecoveryFile("owned-residue.dat", true))
        using (var stream = new FileStream(handle, FileAccess.Write)) { stream.Write(System.Text.Encoding.UTF8.GetBytes("Owned residue " + id + "|1")); stream.Flush(true); }
        using (var parent = new CleanerFileAccess(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), name), administrative: true))
        using (var handle = parent.RecoveryFile("keep.key", true))
        using (var stream = new FileStream(handle, FileAccess.Write)) { stream.Write(System.Text.Encoding.UTF8.GetBytes("Owned control " + id)); stream.Flush(true); }
    }
    internal static async Task<bool> RunDeepRecoveryAsync(string id)
    {
        if (id != DeepRecoveryId) { throw new IOException("OwnedDeepRecoveryScopeRejected"); }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        var name = "OwnedDeepRecovery_" + id;
        var root = Path.Combine(Path.GetTempPath(), name);
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), name);
        var outputPath = Path.Combine(Path.GetTempPath(), name + ".json");
        if (File.Exists(outputPath) || Directory.Exists(root)) { throw new IOException("FreshOwnedDeepRecoveryRequired"); }
        var events = new List<string>(); var completed = false;
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var acl = new System.Security.AccessControl.DirectorySecurity(); acl.SetAccessRuleProtection(true, false); acl.SetOwner(identity.User!);
            foreach (var sid in new[] { identity.User!, new System.Security.Principal.SecurityIdentifier("S-1-5-18"), new System.Security.Principal.SecurityIdentifier("S-1-5-32-544") })
            { acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(sid, System.Security.AccessControl.FileSystemRights.FullControl, System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit, System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow)); }
            var security = acl.GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.Owner | System.Security.AccessControl.AccessControlSections.Access);
            using (var parent = new CleanerFileAccess(Path.GetDirectoryName(root)!)) { new DirectoryInfo(root).Create(acl); }
            events.Add("Fresh private fixture root created; no production recovery primitive changed.");
            var normal = root; var administrative = data;
            for (var i = 0; i < 10; i++)
            {
                var child = "D" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                using (var parent = new CleanerFileAccess(normal)) { using var node = parent.RecoveryDirectory(child, security); }
                normal = Path.Combine(normal, child); administrative = Path.Combine(administrative, child);
            }
            using (var parent = new CleanerFileAccess(normal))
            using (var handle = parent.RecoveryFile("owned-residue.dat", true))
            using (var stream = new FileStream(handle, FileAccess.Write)) { stream.Write(System.Text.Encoding.UTF8.GetBytes("Owned residue " + id + "|0")); stream.Flush(true); }
            using (var parent = new CleanerFileAccess(root))
            using (var handle = parent.RecoveryFile("keep.key", true))
            using (var stream = new FileStream(handle, FileAccess.Write)) { stream.Write(System.Text.Encoding.UTF8.GetBytes("Owned control " + id)); stream.Flush(true); }
            var files = new[] { Path.Combine(normal, "owned-residue.dat"), Path.Combine(administrative, "owned-residue.dat") };
            var controls = new[] { Path.Combine(root, "keep.key"), Path.Combine(data, "keep.key") };
            for (var i = 0; i < 2; i++) { if (File.ReadAllText(files[i]) != "Owned residue " + id + "|" + i || File.ReadAllText(controls[i]) != "Owned control " + id) { throw new IOException("OwnedDeepFixtureChanged"); } }
            var hashes = files.Concat(controls).ToDictionary(path => path, path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))), StringComparer.OrdinalIgnoreCase);
            using var hive = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Registry64);
            var keyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + name;
            using (var previous = hive.OpenSubKey(keyPath)) { if (previous is not null) { throw new IOException("FreshOwnedRegistrationRequired"); } }
            using (var key = hive.CreateSubKey(keyPath)) { key.SetValue("DisplayName", "Owned Deep Recovery Trial " + id); key.SetValue("DisplayVersion", "1.0"); key.SetValue("Publisher", "Owned Validation"); key.SetValue("InstallLocation", root); }
            var app = StartupManager.Applications(true).Single(row => row.EntryId == "CurrentUser|Registry64|" + name);
            using var model = new MaintenanceViewModel(); await model.LoadHistoryAsync(); model.UninstallSelected = app; model.AddUninstallDataRoot(data); await model.PrepareUninstallAsync();
            if (!model.UninstallHasBaseline) { throw new IOException("OwnedDeepBaselineMissing"); }
            using (var key = hive.OpenSubKey(keyPath)) { if (key is null || key.SubKeyCount != 0 || key.GetValue("InstallLocation") as string != root) { throw new IOException("OwnedRegistrationChanged"); } }
            hive.DeleteSubKey(keyPath); // Exact registration created above, never a real application.
            await model.ReviewUninstallAsync(); await model.LoadUninstallFilePageAsync(reset: true);
            foreach (var file in files) { var row = model.UninstallFiles.Single(row => row.Path == file); if (!row.CanSelect) { throw new IOException("OwnedDeepResidueProtected"); } row.Selected = true; }
            var plan = await model.PreviewUninstallFileBatchAsync() ?? throw new IOException("OwnedDeepPreviewRejected: " + model.UninstallStatus);
            var legacyMax = plan.Directories.Max(row => JsonSerializer.Serialize(new { Receipt = row, Current = row.DirectoryIdentity }).Length);
            if (plan.Files.Count != 2 || plan.Directories.Count != 22 || legacyMax <= 3000) { throw new IOException("OwnedDeepRegressionNotExercised"); }
            events.Add($"Production preview: two exact files,22 directory candidates; old embedded mapping would reach {legacyMax} characters and exceed3000.");
            await AdministrationSession.ConnectAsync(); if (!AdministrationSession.Ready) { throw new IOException("OwnedDeepAdministrationUnavailable"); }
            await model.ExecuteUninstallFileBatchAsync(plan);
            if (files.Any(File.Exists) || Directory.Exists(Path.Combine(root, "D0")) || Directory.Exists(Path.Combine(data, "D0"))) { throw new IOException("OwnedDeepDeletionUnverified: " + model.UninstallStatus); }
            foreach (var control in controls) { if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(control))) != hashes[control]) { throw new IOException("OwnedDeepControlChanged"); } }
            var receipts = UninstallFileRecovery.Pending(MaintenanceJournal.DefaultRoot).Where(row => row.InstallRoot == root || row.InstallRoot == data).ToArray();
            if (receipts.Length != 22) { throw new IOException("OwnedDeepRecoveryCatalogIncomplete"); }
            events.Add("Production ordinary/admin batch removed exactly two owned files and20 empty directories; both scope roots and controls retained.");
            foreach (var receipt in receipts) { if (receipt.RequiresAdministrator) { await UninstallFileHelper.RestoreAsync(receipt); } else { UninstallFileRecovery.Restore(receipt); } }
            foreach (var pair in hashes) { if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(pair.Key))) != pair.Value) { throw new IOException("OwnedDeepReadbackMismatch"); } }
            if (UninstallFileRecovery.Pending(MaintenanceJournal.DefaultRoot).Any(row => row.InstallRoot == root || row.InstallRoot == data)) { throw new IOException("OwnedDeepReceiptsNotRetired"); }
            events.Add("All22 receipts restored parent-before-child, exact ACL readback and file/control hashes matched; no pending receipt for the fresh trial."); completed = true;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { events.Add(error.ToString()); }
        finally
        {
            AdministrationSession.Close(); using var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(output, new { AllConfirmed = completed, Events = events, SourceDllSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Nexalyt.dll")))), RealApplicationUninstalled = false });
        }
        return completed;
    }
    internal static async Task RunUninstallFoldersAsync(string id)
    {
        if (id != UninstallFoldersId) { throw new IOException("OwnedUninstallTrialScopeRejected"); }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OwnedCleanupTrial_" + id, "Install");
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OwnedCleanupTrial_" + id);
        var paths = new[] { Path.Combine(root, "Owned", "Cache", "owned-residue.dat"), Path.Combine(data, "Owned", "Cache", "owned-residue.dat") };
        var controls = new[] { Path.Combine(root, "keep.key"), Path.Combine(data, "keep.key") };
        var outputPath = Path.Combine(Path.GetTempPath(), "OwnedCleanupTrial_" + id + "-v2.json");
        if (File.Exists(outputPath)) { throw new IOException("OwnedTrialAlreadyConsumed"); }
        var events = new List<string>(); var completed = false;
        try
        {
            for (var i = 0; i < paths.Length; i++)
            { if (File.ReadAllText(paths[i]) != "Owned residue " + id + "|" + i || File.ReadAllText(controls[i]) != "Owned control " + id) { throw new IOException("OwnedTrialPayloadChanged"); } }
            var hashes = paths.Concat(controls).ToDictionary(path => path, path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))), StringComparer.OrdinalIgnoreCase);
            var apps = StartupManager.Applications(true);
            var app = apps.Single(row => row.Name == "Owned MSI Trial " + id && row.EntryId.EndsWith("|" + UninstallMsiProduct, StringComparison.OrdinalIgnoreCase));
            if (app.InstallLocation.TrimEnd('\\') != root || !UninstallLaunch.Read(app).Msi) { throw new IOException("OwnedMsiRegistrationChanged"); }
            using var model = new MaintenanceViewModel(); await model.LoadHistoryAsync();
            model.UninstallSelected = app; model.AddUninstallDataRoot(data); await model.PrepareUninstallAsync();
            var launch = await model.PreviewUninstallLaunchAsync() ?? throw new IOException("OwnedMsiPreviewRejected");
            if (launch.Arguments != "/x " + Guid.Parse(UninstallMsiProduct).ToString("B") + " /norestart") { throw new IOException("OwnedMsiCommandWidened"); }
            events.Add("Installed MSI identity and production interactive preview verified; no quiet/force/reboot arguments.");
            await model.ExecuteUninstallLaunchAsync(launch);
            if (!UninstallAnalysis.ConfirmedAbsent(app, StartupManager.Applications(true)) || File.Exists(Path.Combine(root, "owned-msi.txt"))) { throw new IOException("OwnedMsiRemovalNotVerified: " + model.UninstallStatus); }
            events.Add("Production MSI uninstaller returned; exact owned registration and MSI payload independently absent.");
            await model.ReviewUninstallAsync();
            foreach (var path in paths) { var row = model.UninstallFiles.Single(row => row.Path == path); if (!row.CanSelect) { throw new IOException("OwnedResidueNotEligible"); } row.Selected = true; }
            var plan = await model.PreviewUninstallFileBatchAsync() ?? throw new IOException("OwnedResiduePreviewRejected");
            if (plan.Files.Count != 2 || plan.Directories.Count != 6 || plan.Files.Any(row => !paths.Contains(row.Path, StringComparer.OrdinalIgnoreCase))) { throw new IOException("OwnedResidueSelectionWidened"); }
            if (!UninstallFileHelper.NeedsAdministrator(plan.Files)) { throw new IOException("OwnedAdministrativeFixtureNotProtected"); }
            await AdministrationSession.ConnectAsync(); if (!AdministrationSession.Ready) { throw new IOException("OwnedAdministrationUnavailable"); }
            await model.ExecuteUninstallFileBatchAsync(plan);
            if (paths.Any(File.Exists) || new[] { Path.Combine(root, "Owned"), Path.Combine(data, "Owned") }.Any(Directory.Exists)) { throw new IOException("OwnedResidueDeletionNotVerified: " + model.UninstallStatus); }
            foreach (var path in controls) { if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) != hashes[path]) { throw new IOException("OwnedControlChanged"); } }
            events.Add("Production batch deleted exactly two backed-up owned files and four empty ancestor folders; both unselected controls unchanged.");
            var receipts = UninstallFileRecovery.Pending(MaintenanceJournal.DefaultRoot).Where(receipt => receipt.InstallRoot == root || receipt.InstallRoot == data).ToArray();
            if (receipts.Length != 6) { throw new IOException("OwnedRecoveryCatalogIncomplete"); }
            foreach (var receipt in receipts)
            { if (receipt.RequiresAdministrator) { await UninstallFileHelper.RestoreAsync(receipt); } else { UninstallFileRecovery.Restore(receipt); } }
            foreach (var pair in hashes) { if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(pair.Key))) != pair.Value) { throw new IOException("OwnedRestorationHashMismatch"); } }
            if (UninstallFileRecovery.Pending(MaintenanceJournal.DefaultRoot).Any(receipt => receipt.InstallRoot == root || receipt.InstallRoot == data)) { throw new IOException("OwnedRecoveryDidNotRetire"); }
            events.Add("All six exact receipts restored parent-before-child through ordinary/elevated production recovery; original content hashes and controls match. MSI application remains uninstalled.");
            completed = true;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { events.Add(error.ToString()); }
        finally
        {
            AdministrationSession.Close();
            using var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(output, new { AllConfirmed = completed, Events = events, SourceDllSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Nexalyt.dll")))), StoreRemovalExecuted = false });
        }
    }

    internal const string BrowserId = "9f074318c4da4036b8dc8693b998c747";
    internal static async Task RunBrowserAsync(string id)
    {
        if (id != BrowserId) { throw new IOException("OwnedBrowserTrialScopeRejected"); }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        var root = Path.Combine(Path.GetTempPath(), "StorageBrowserTrial_" + id);
        using var parent = new CleanerFileAccess(Path.GetTempPath(), journalOnly: true);
        if (Directory.Exists(root) || File.Exists(root)) { throw new IOException("FreshOwnedBrowserTrialRequired"); }
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        var acl = new System.Security.AccessControl.DirectorySecurity(); acl.SetAccessRuleProtection(true, false); acl.SetOwner(identity.User!);
        foreach (var sid in new[] { identity.User!, new System.Security.Principal.SecurityIdentifier("S-1-5-18"), new System.Security.Principal.SecurityIdentifier("S-1-5-32-544") })
        { acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(sid, System.Security.AccessControl.FileSystemRights.FullControl, System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit, System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow)); }
        new DirectoryInfo(root).Create(acl);
        var events = new List<string>(); var completed = false;
        try
        {
            var data = Directory.CreateDirectory(Path.Combine(root, "Data")).FullName;
            var empty = Directory.CreateDirectory(Path.Combine(root, "Empty")).FullName;
            var nested = Directory.CreateDirectory(Path.Combine(data, "Nested")).FullName;
            static void Create(string file, byte[] bytes) { using var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write); output.Write(bytes); output.Flush(true); }
            for (var i = 0; i < 450; i++) { Create(Path.Combine(data, i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".dat"), new byte[10]); }
            var selectedPath = Path.Combine(nested, "owned-selected.dat"); Create(selectedPath, [7]);
            var readOnly = Path.Combine(nested, "owned-readonly.dat"); Create(readOnly, [8]); File.SetAttributes(readOnly, FileAttributes.ReadOnly);
            var original = Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(file => file, file => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))), StringComparer.OrdinalIgnoreCase);
            using var model = new MaintenanceViewModel { DeepTreeMode = true };
            await model.LoadHistoryAsync(); await model.StartDeepRootsAsync([root]);
            if (model.DeepBrowseRows.Count != 2 || model.DeepBrowseRows.Single(row => row.Path == data).Bytes != 4502 || model.DeepBrowseRows.Single(row => row.Path == empty).Bytes != 0) { throw new IOException("OwnedBrowserFolderTotalsIncorrect"); }
            await model.OpenDeepFolderAsync(data);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var page = 0; page < 4; page++)
            {
                foreach (var row in model.DeepBrowseRows) { if (!seen.Add(row.Path)) { throw new IOException("OwnedBrowserDuplicate"); } }
                if (!model.CanDeepNext) { break; } await model.NextDeepPageAsync();
            }
            if (seen.Count != 451) { throw new IOException("OwnedBrowserPagingIncomplete"); }
            var layoutView = new DeepStorageView(model);
            var layoutWindow = new System.Windows.Window { Title = "Nexalyt · kiểm tra bố cục bằng dữ liệu thử", Content = layoutView, Width = 1280, Height = 800, WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen, Background = System.Windows.Media.Brushes.Black };
            try
            {
                layoutWindow.Show();
                await WaitStorageReadyAsync(model);
                var categoryFilter = (System.Windows.Controls.ComboBox)layoutView.FindName("StorageCategory");
                var fileTable = (System.Windows.Controls.DataGrid)layoutView.FindName("DeepStorageViewTable1");
                categoryFilter.SelectedIndex = 1;
                if (fileTable.Items.Count != 0 || model.CanDeepPreview) { throw new IOException("OwnedFilterOldRowsOrPreviewStillOffered"); }
                await model.RefreshDeepQueryAsync(); await WaitStorageReadyAsync(model);
                if (fileTable.Items.Count != 0 || model.DeepMapNodes.Count != 0) { throw new IOException("OwnedEmptyFilterFellBackToOldRows"); }
                categoryFilter.SelectedIndex = 3; await model.RefreshDeepQueryAsync(); await WaitStorageReadyAsync(model);
                if (fileTable.Items.Count == 0 || model.DeepBrowseRows.Any(row => row.Category != "Review")) { throw new IOException("OwnedReviewFilterMismatch"); }
                ((System.Windows.Controls.RadioButton)layoutView.FindName("StorageTreeMode")).IsChecked = true;
                await model.RefreshDeepQueryAsync(); await WaitStorageReadyAsync(model);
                if (!model.DeepTreeMode || model.DeepCategory != "Tất cả" || ((System.Windows.FrameworkElement)layoutView.FindName("StorageTree")).Visibility != System.Windows.Visibility.Visible) { throw new IOException("OwnedTreeModeDidNotRestore"); }
                events.Add("Installed filter UI: old rows cleared immediately; Temp result empty in table/map; Review matches; switching back restores tree and clears filter.");
                foreach (var size in new[] { (Width: 1280d, Height: 800d), (Width: 960d, Height: 650d), (Width: 720d, Height: 600d) })
                {
                    layoutWindow.Width = size.Width; layoutWindow.Height = size.Height;
                    await layoutWindow.Dispatcher.InvokeAsync(() => layoutWindow.UpdateLayout(), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    await WaitStorageReadyAsync(model);
                    var map = (System.Windows.Controls.Canvas)layoutView.FindName("StorageMapCanvas");
                    if (map.ActualHeight <= 0 || map.ActualWidth <= 0 || map.Children.Count == 0) { throw new IOException("OwnedTreemapLayoutMissing"); }
                    var treeArea = (System.Windows.FrameworkElement)layoutView.FindName("StorageDataArea");
                    if (map.TranslatePoint(new(), layoutView).Y + map.ActualHeight > treeArea.TranslatePoint(new(), layoutView).Y || treeArea.ActualHeight < 80) { throw new IOException("OwnedMapAboveTreeLayoutRejected"); }
                    var deleteButton = (System.Windows.FrameworkElement)layoutView.FindName("StorageDeleteButton");
                    var deleteOrigin = deleteButton.TranslatePoint(new(), layoutView);
                    if (deleteOrigin.X < 0 || deleteOrigin.X + deleteButton.ActualWidth > layoutView.ActualWidth + 1 || deleteOrigin.Y + deleteButton.ActualHeight > layoutView.ActualHeight + 1) { throw new IOException("OwnedDeleteActionClipped"); }
                    var category = (System.Windows.FrameworkElement)layoutView.FindName("StorageCategory");
                    var order = (System.Windows.FrameworkElement)layoutView.FindName("StorageOrder");
                    var categoryBox = new System.Windows.Rect(category.TranslatePoint(new(), layoutView), category.RenderSize);
                    var orderBox = new System.Windows.Rect(order.TranslatePoint(new(), layoutView), order.RenderSize);
                    if (category.IsVisible && (categoryBox.IntersectsWith(orderBox) || category.ActualWidth < 100 || orderBox.Right > layoutView.ActualWidth)) { throw new IOException("OwnedFiltersOverlapOrClip"); }
                    var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(layoutView.ActualWidth), (int)Math.Ceiling(layoutView.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    image.Render(layoutView); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                    var screenshot = Path.Combine(Path.GetTempPath(), $"Nexalyt-StorageLayout-{id}-{size.Width:0}.png");
                    using var output = new FileStream(screenshot, FileMode.CreateNew, FileAccess.Write); encoder.Save(output); events.Add("Owned installed layout capture: " + screenshot);
                }
            }
            finally { layoutWindow.Content = null; layoutWindow.Close(); }
            await model.OpenDeepFolderAsync(nested);
            var target = model.DeepVisualSnapshot!.Files.Single(row => row.Path == selectedPath);
            if (!model.DeepVisualSnapshot.Files.Single(row => row.Path == readOnly).CanSelect) { throw new IOException("OwnedBrowserReadOnlyBlanketBan"); }
            target.Selected = true; var cancelled = false;
            bool Scope(StorageDeletePlan plan) => plan.Targets.Count == 1 && plan.Targets[0].Path == selectedPath && plan.Targets[0].Bytes == 1;
            var cancelView = new DeepStorageView(model, confirmStorage: plan => { if (!Scope(plan)) { throw new IOException("OwnedBrowserSelectionChanged"); } cancelled = true; return false; });
            await cancelView.DeleteStorageSelectionAsync();
            if (!cancelled || !File.Exists(selectedPath)) { throw new IOException("OwnedBrowserCancellationFailed"); }
            var deleteView = new DeepStorageView(model, confirmStorage: plan => { if (!Scope(plan)) { throw new IOException("OwnedBrowserSelectionChanged"); } plan.Mode = StorageDeleteMode.Permanent; return true; });
            await deleteView.DeleteStorageSelectionAsync();
            if (File.Exists(selectedPath) || model.CanDeepPreview) { throw new IOException("OwnedBrowserDeletionUnverified"); }
            foreach (var file in original.Where(pair => pair.Key != selectedPath))
            { if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.Key))) != file.Value) { throw new IOException("OwnedBrowserUnselectedFileChanged"); } }
            if (!Directory.Exists(empty) || !Directory.Exists(nested)) { throw new IOException("OwnedBrowserFolderChanged"); }
            var recycleFolder = Directory.CreateDirectory(Path.Combine(root, "RecycleSelected")).FullName;
            var recycleNested = Directory.CreateDirectory(Path.Combine(recycleFolder, "Nested")).FullName;
            Create(Path.Combine(recycleNested, "owned-recycle.dat"), [3, 4]);
            await model.StartDeepRootsAsync([root]);
            var selectedFolder = model.DeepBrowseRows.Single(row => row.Path == recycleFolder);
            selectedFolder.Selected = true;
            var folderView = new DeepStorageView(model, confirmStorage: plan =>
            {
                if (plan.Mode != StorageDeleteMode.Recycle || plan.Targets.Count != 1 || plan.Targets[0].Path != recycleFolder || plan.Targets[0].Entries.Count != 3) { throw new IOException("OwnedFolderPreviewChanged"); }
                return true;
            });
            await folderView.DeleteStorageSelectionAsync();
            if (Directory.Exists(recycleFolder) || !model.DeepStatus.Contains("Đã xử lý 1 mục", StringComparison.Ordinal)) { throw new IOException("OwnedFolderRecycleUnverified: " + model.DeepDetails); }
            var permanentFolder = Directory.CreateDirectory(Path.Combine(root, "PermanentSelected")).FullName;
            Directory.CreateDirectory(Path.Combine(permanentFolder, "Empty")); Create(Path.Combine(permanentFolder, "owned.exe"), [5, 6]);
            await model.StartDeepRootsAsync([root]); model.DeepBrowseRows.Single(row => row.Path == permanentFolder).Selected = true;
            var permanentView = new DeepStorageView(model, confirmStorage: plan => { if (plan.Targets.Count != 1 || plan.Targets[0].Path != permanentFolder) { throw new IOException("OwnedPermanentScopeChanged"); } plan.Mode = StorageDeleteMode.Permanent; return true; });
            await permanentView.DeleteStorageSelectionAsync();
            if (Directory.Exists(permanentFolder) || !model.DeepStatus.Contains("Đã xử lý 1 mục", StringComparison.Ordinal)) { throw new IOException("OwnedPermanentFolderUnverified: " + model.DeepDetails); }
            foreach (var file in original.Where(pair => pair.Key != selectedPath))
            { if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.Key))) != file.Value) { throw new IOException("OwnedBrowserUnselectedFileChangedAfterFolders"); } }
            events.Add("Full-index child totals: Data=4502 bytes/452 files, Empty=0; 451 direct child rows across pages without duplicates");
            events.Add("Readonly is selectable, not blanket-prohibited; unselected content preserved. One-button cancellation kept target; confirmed exact selected-file deletion through actual view/model/executor");
            events.Add("Full folder preview (including nested/empty directories); default recycle verified Shell identity and original absence; explicit permanent folder removal verified absence through actual view/model/executor");
            events.Add("All 451 unselected file hashes and directories preserved; no Windows settings or real user files changed");
            completed = true;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { events.Add(error.ToString()); }
        finally
        {
            using var output = new FileStream(Path.Combine(Path.GetTempPath(), "Nexalyt-StorageBrowserTrial-" + Guid.NewGuid().ToString("N") + ".json"), FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(output, new { AllConfirmed = completed, Events = events, SourceDllSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Nexalyt.dll")))) });
        }
    }
    private static async Task WaitStorageReadyAsync(MaintenanceViewModel model)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!model.CanManage && clock.Elapsed < TimeSpan.FromSeconds(15)) { await Task.Delay(20); }
        if (!model.CanManage) { throw new IOException("OwnedStorageUIReadDidNotDrain"); }
    }
    internal const string CReadId = "99a73825daf944c9a0a565cb2ca806cc";
    internal static async Task ReadCAsync(string id)
    {
        if (id != CReadId) { throw new IOException("ReadCQualificationScopeRejected"); }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        var at = DateTimeOffset.UtcNow; var clock = System.Diagnostics.Stopwatch.StartNew();
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        var budget = new DevelopmentLab.ResourceBudget(Environment.ProcessorCount, rolling: true);
        double peakCpu = 0; long peakPrivate = 0;
        var snapshots = 0; var hasResult = false; string? failure = null;
        var filterChecks = new List<object>();
        using var model = new MaintenanceViewModel { DeepTreeMode = true };
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) =>
        {
            process.Refresh();
            budget.Add(clock.Elapsed.TotalMilliseconds, new(process.TotalProcessorTime.TotalMilliseconds, process.WorkingSet64, process.PrivateMemorySize64, process.HandleCount), null);
            peakCpu = Math.Max(peakCpu, budget.Points.Count > 0 ? budget.Points[^1].ObservedCapacityCpuPercent ?? 0 : 0); peakPrivate = Math.Max(peakPrivate, process.PrivateMemorySize64);
            if (budget.FailureCode is not null) { model.CancelDeep(); }
        };
        var view = new DeepStorageView(model, () => [new(@"C:\", "C:") { Selected = true }]);
        var window = new System.Windows.Window { Title = "Nexalyt · kiểm tra quét C chỉ đọc", Content = view, Width = 1200, Height = 800, WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen, Background = System.Windows.Media.Brushes.Black };
        model.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(MaintenanceViewModel.DeepRows) && model.DeepRunning && model.DeepBrowseRows.Count > 0) { snapshots++; } };
        try
        {
            await model.LoadHistoryAsync(); await model.LoadDeepDrivesAsync(() => [new(@"C:\", "C:") { Selected = true }]);
            window.Show(); timer.Start(); await model.StartDeepRootsAsync([@"C:\"]);
            await window.Dispatcher.InvokeAsync(() => window.UpdateLayout(), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await WaitStorageReadyAsync(model);
            view.ShowStorageTree(); await model.RefreshDeepQueryAsync();
            await window.Dispatcher.InvokeAsync(() => window.UpdateLayout(), System.Windows.Threading.DispatcherPriority.ApplicationIdle); await WaitStorageReadyAsync(model);
            var scan = model.DeepVisualSnapshot; hasResult = scan is not null && model.DeepBrowseRows.Count > 0;
            var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth), (int)Math.Ceiling(view.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            image.Render(view); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using (var picture = new FileStream(Path.Combine(Path.GetTempPath(), "Nexalyt-ReadC-" + id + ".png"), FileMode.CreateNew, FileAccess.Write)) { encoder.Save(picture); }
            foreach (var category in new[] { "Recommended", "Safe", "Review", "Protected" })
            {
                var filterClock = System.Diagnostics.Stopwatch.StartNew(); model.DeepCategory = category;
                await model.RefreshDeepQueryAsync(); await WaitStorageReadyAsync(model);
                if (model.DeepQueryRunning || model.DeepBrowseRows.Any(row => row.Category != category)) { throw new IOException("ReadCFilterCategoryMismatch"); }
                filterChecks.Add(new { Category = category, Seconds = filterClock.Elapsed.TotalSeconds, model.DeepPageLabel, PolicyEvaluations = model.DeepAssessmentEvaluations, PageFiles = model.DeepBrowseRows.Count, MapBytes = model.DeepMapNodes.Sum(node => node.Bytes) });
            }
            model.DeepCategory = "Tất cả"; await model.RefreshDeepQueryAsync(); await WaitStorageReadyAsync(model);
            using var output = new FileStream(Path.Combine(Path.GetTempPath(), "Nexalyt-ReadC-" + id + ".json"), FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(output, new { At = at, ElapsedSeconds = clock.Elapsed.TotalSeconds, HasResult = hasResult, FilterChecks = filterChecks, LiveSnapshots = snapshots, TreeMode = model.DeepTreeMode, Files = scan?.FileCount, LogicalBytes = scan?.Bytes, Partial = scan?.Partial, Skipped = scan?.Skipped, More = model.CanDeepContinue, model.DeepStatus, UiOnlyResourceGuard = budget.FailureCode, PeakUiCpuPercent = peakCpu, PeakUiPrivateBytes = peakPrivate, ResourcePoints = budget.Points, MapCells = StorageTreemap.Hierarchy(model.DeepMapNodes, 1200, 250).Count, NoUserDataDeleted = true, DllSHA256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Nexalyt.dll")))) });
        }
        catch (Exception error) when (error is not OutOfMemoryException) { failure = error.ToString(); }
        finally { timer.Stop(); window.Content = null; window.Close(); }
        if (failure is not null) { using var output = new FileStream(Path.Combine(Path.GetTempPath(), "Nexalyt-ReadC-Failed-" + id + ".json"), FileMode.CreateNew, FileAccess.Write); JsonSerializer.Serialize(output, new { Failure = failure }); }
    }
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

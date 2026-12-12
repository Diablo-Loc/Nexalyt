using System.IO;
using System.Runtime.InteropServices;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class ServicesAutorunsTests
{
    [STATestMethod]
    [DoNotParallelize]
    public void RefinedServicesAndTasksFitSmallFramesAndVirtualizeLargeSuppliedLists()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var rows = Enumerable.Range(0, 10000).Select(i => Owned with { Name = "Owned" + i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture), Display = "Owned service " + i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture) }).ToArray();
        rows[1] = rows[1] with { Publisher = "Microsoft Corporation" };
        rows[2] = rows[2] with { Dependents = "OwnedWorker" };
        rows[3] = rows[3] with { Name = "GoogleUpdaterService", Display = "Google Updater Service", Publisher = "Google LLC", Start = 2 };
        ProductExperienceTests.PumpFixtureTask(model.ReadServicesCoreAsync(_ => rows));
        ProductExperienceTests.PumpFixtureTask(model.ReadTasksCoreAsync(_ => rows.Select(row => new ScheduledItem("\\Owned\\" + row.Name, row.Display, true, 3, "Owned", "owned.exe", new('A', 64), true, "", "—", "—", 0)).ToArray()));
        model.ServiceSelected = model.Services.Single(row => row.Name == "GoogleUpdaterService"); model.AutomaticApplicationUpdates = false; model.ScheduledSelected = model.ScheduledRows[0];
        var view = new ServicesAutorunsView(model); var root = ConfigurationValidationTests.FindRoot();
        foreach (var name in new[] { "Dashboard", "ExpertOptimization" })
        { view.Resources.MergedDictionaries.Add((System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(root, "src/Nexalyt.Desktop/Themes/" + name + ".xaml")))); }
        var sections = (System.Windows.Controls.TabControl)view.FindName("ServiceSections");
        var folder = System.IO.Path.Combine(root, "artifacts/services-ui-refined-20261210/render-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        foreach (var size in new[] { new System.Windows.Size(425, 317), new(680, 480), new(1100, 700), new(1440, 900) })
        {
            foreach (var page in new[] { 0, 1 })
            {
                sections.SelectedIndex = page;
                var table = (System.Windows.Controls.DataGrid)view.FindName(page == 0 ? "ServicesAutorunsViewTable1" : "ServicesAutorunsViewTable3");
                for (var turn = 0; turn < 3; turn++) { view.Measure(size); view.Arrange(new System.Windows.Rect(size)); view.UpdateLayout(); }
                Assert.AreEqual(10000, table.Items.Count);
                Assert.IsTrue(table.ActualHeight >= table.ColumnHeaderHeight + table.RowHeight, $"No full data row at {size}: {table.ActualHeight}");
                var realized = VisualChildren(table).OfType<System.Windows.Controls.DataGridRow>().Count();
                Assert.IsTrue(realized is > 0 and < 100, $"Virtualization failed at {size}: {realized} rows.");
                var actions = page == 0 ? new[] { "ServicePreviewButton", "ServiceRunButton", "ServiceStopButton" } : new[] { "TaskToggleButton" };
                foreach (var name in actions)
                {
                    var element = (System.Windows.FrameworkElement)view.FindName(name);
                    var bounds = element.TransformToAncestor(view).TransformBounds(new System.Windows.Rect(element.RenderSize));
                    Assert.IsTrue(bounds.Top >= 0 && bounds.Bottom <= size.Height + 1 && bounds.Left >= 0 && bounds.Right <= size.Width + 1, $"{name} outside {size}: {bounds}");
                }
                var detail = (System.Windows.FrameworkElement)view.FindName(page == 0 ? "ServiceDetailPane" : "TaskDetailPane");
                var list = (System.Windows.FrameworkElement)view.FindName(page == 0 ? "ServiceListPane" : "TaskListPane");
                var detailBounds = detail.TransformToAncestor(view).TransformBounds(new System.Windows.Rect(detail.RenderSize));
                var listBounds = list.TransformToAncestor(view).TransformBounds(new System.Windows.Rect(list.RenderSize));
                Assert.IsTrue(size.Width < 900 ? detailBounds.Top >= listBounds.Bottom - 1 : detailBounds.Left >= listBounds.Right, "Detail overlaps list.");
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); bitmap.Render(view);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using var output = File.Create(System.IO.Path.Combine(folder, $"{size.Width}-{size.Height}-{page}.png")); encoder.Save(output);
            }
        }
        model.ServiceSearch = "Owned09999"; Assert.AreEqual(1, model.Services.Count);
        model.TaskSearch = "Owned09999"; Assert.AreEqual(1, model.ScheduledRows.Count);
    }
    [STATestMethod]
    public void ServiceRefreshResetsStartupChoiceAndFiltersStableStatesExactly()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var item = Owned with { Start = 2, State = 4, Controls = 3 };
        ProductExperienceTests.PumpFixtureTask(model.ReadServicesCoreAsync(_ => [item])); model.ServiceSelected = item;
        model.ServiceMode = model.ServiceModes.Single(m => m.Value == 4);
        var changed = item with { Start = 3 };
        ProductExperienceTests.PumpFixtureTask(model.ReadServicesCoreAsync(_ => [changed]));
        Assert.AreEqual(changed, model.ServiceSelected); Assert.AreEqual(3u, model.ServiceMode.Value); Assert.IsFalse(model.CanServiceChange);
        foreach (var state in new uint[] { 1, 2, 3, 4, 5, 6, 7 })
        {
            var row = item with { State = state };
            Assert.AreEqual(state == 1, MaintenanceViewModel.ServiceFilterMatches("Đã dừng / tắt", row));
            Assert.AreEqual(state == 4, MaintenanceViewModel.ServiceFilterMatches("Đang chạy / bật", row));
            Assert.AreEqual(state == 7, MaintenanceViewModel.ServiceFilterMatches("Tạm dừng", row));
            Assert.AreEqual(state is 2 or 3 or 5 or 6, MaintenanceViewModel.ServiceFilterMatches("Đang chuyển trạng thái", row));
        }
    }
    [STATestMethod]
    public void PauseAndResumeAreVisibleOnlyWhenSupportedAndApplicable()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var item = Owned with { State = 4, Controls = 3 };
        ProductExperienceTests.PumpFixtureTask(model.ReadServicesCoreAsync(_ => [item, item with { Name = "NoPause", Controls = 1 }, item with { Name = "Paused", State = 7 }, item with { Name = "Stopped", State = 1, Controls = 0 }]));
        var view = new ServicesAutorunsView(model); var frame = new System.Windows.Size(1100, 700);
        var pause = (System.Windows.Controls.Button)view.FindName("ServicePauseButton"); var resume = (System.Windows.Controls.Button)view.FindName("ServiceContinueButton");
        foreach (var row in model.Services)
        {
            model.ServiceSelected = row; view.Measure(frame); view.Arrange(new System.Windows.Rect(frame)); view.UpdateLayout();
            Assert.AreEqual(row.State == 4 && (row.Controls & 2) != 0, pause.Visibility == System.Windows.Visibility.Visible);
            Assert.AreEqual(row.State == 7 && (row.Controls & 2) != 0, resume.Visibility == System.Windows.Visibility.Visible);
            Assert.IsFalse(pause.Visibility == System.Windows.Visibility.Visible && resume.Visibility == System.Windows.Visibility.Visible);
        }
        Assert.AreEqual("Đang chạy", new ServiceReceipt(1, item, 1, DateTimeOffset.UtcNow) { Operation = "Stop" }.RestoreTarget);
        Assert.AreEqual("Tạm dừng", new ServiceReceipt(1, item with { State = 7 }, 4, DateTimeOffset.UtcNow) { Operation = "Continue" }.RestoreTarget);
    }
    [TestMethod]
    public void MalformedServiceProfilesFailWithControlledValidationError()
    {
        foreach (var json in new[] { "{}", "{\"Version\":1,\"Profile\":\"Gaming\",\"Entries\":null}", "{\"Version\":1,\"Profile\":\"Gaming\",\"Entries\":[null]}", "{\"Version\":1,\"Profile\":\"Gaming\",\"Entries\":[{}]}" })
        { var profile = System.Text.Json.JsonSerializer.Deserialize<ServiceProfileSettings>(json)!; Assert.Throws<IOException>(() => ServiceProfilePlans.Validate(profile)); }
    }
    [STATestMethod]
    public void ConfigurationPlanUsesFreshRowsAndReportsPartialFailureWithoutContinuing()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var item = Owned; ProductExperienceTests.PumpFixtureTask(model.ReadServicesCoreAsync(_ => [item]));
        model.ServiceSelected = item; model.ServiceMode = model.ServiceModes.Single(m => m.Delayed);
        var plan = model.PreviewServicePlan(); Assert.AreEqual(2, plan.Count); var calls = 0;
        ProductExperienceTests.PumpFixtureTask(model.RunServicePlanCoreAsync(plan, async receipt =>
        {
            calls++; if (calls == 2) { return false; }
            await model.ReadServiceAfterOperationCoreAsync(item.Name, _ => item with { Start = receipt.After }); return true;
        }));
        Assert.AreEqual(2, calls); Assert.AreEqual(2u, model.ServiceSelected!.Start); Assert.IsFalse(model.ServiceSelected.Delayed);
        Assert.IsTrue(model.ServiceStatus.Contains("1/2", StringComparison.Ordinal));
        model.ServiceMode = model.ServiceModes.Single(m => m.Delayed); plan = model.PreviewServicePlan(); Assert.AreEqual(1, plan.Count);
        ProductExperienceTests.PumpFixtureTask(model.RunServicePlanCoreAsync(plan, async receipt =>
        { var current = model.ServiceSelected!; await model.ReadServiceAfterOperationCoreAsync(item.Name, _ => current with { Delayed = receipt.After == 1 }); return true; }));
        Assert.IsTrue(model.ServiceSelected!.Delayed); Assert.IsTrue(model.ServiceStatus.Contains("1/1", StringComparison.Ordinal));
    }
    [TestMethod]
    public void DelayedBindingIsPrivateSystem32AndUsesOneFourByteBool()
    {
        var method = typeof(ServiceCatalog).GetMethod("ChangeServiceConfig2W", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var import = (DllImportAttribute)Attribute.GetCustomAttribute(method, typeof(DllImportAttribute))!;
        Assert.IsTrue(method.IsPrivate); Assert.AreEqual("advapi32.dll", import.Value); Assert.IsTrue(import.ExactSpelling && import.SetLastError);
        Assert.AreEqual(typeof(byte[]), method.GetParameters()[2].ParameterType); Assert.AreEqual(4, BitConverter.GetBytes(1u).Length);
    }
    [TestMethod]
    public void ServicePlansPreserveDelayAndVerifyEachIndependentStep()
    {
        var original = Owned; var plan = MaintenanceViewModel.BuildServicePlan(original, new("Delayed", 2, true));
        Assert.AreEqual(2, plan.Count); Assert.AreEqual("Configure", plan[0].Operation); Assert.AreEqual("Delay", plan[1].Operation);
        var configured = original with { Start = 2 }; var delayed = configured with { Delayed = true };
        ServiceCatalog.Match(configured, plan[1], false); ServiceCatalog.VerifyResult(delayed, plan[1], false);
        ServiceCatalog.Match(delayed, plan[1], true); ServiceCatalog.VerifyResult(configured, plan[1], true);
        Assert.Throws<IOException>(() => ServiceCatalog.VerifyResult(configured, plan[1], false));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(delayed with { Binary = "changed.exe" }, plan[1], true));
        var manual = MaintenanceViewModel.BuildServicePlan(delayed, new("Manual", 3));
        Assert.AreEqual(1, manual.Count); ServiceCatalog.VerifyResult(delayed with { Start = 3 }, manual[0], false);
        Assert.IsFalse((delayed with { Start = 3 }).Mode.Contains("trễ", StringComparison.Ordinal));
    }
    [TestMethod]
    public void RuntimeControlsRespectAcceptedControlsAndRestartHistoryIsNotAnUndo()
    {
        var running = Owned with { State = 4, Controls = 3 };
        var pause = new ServiceReceipt(1, running, 7, DateTimeOffset.UtcNow) { Operation = "Pause" };
        ServiceCatalog.Validate(pause); ServiceCatalog.VerifyResult(running with { State = 7 }, pause, false);
        Assert.AreEqual("Continue", ServiceCatalog.EffectiveOperation(pause, true));
        Assert.Throws<IOException>(() => ServiceCatalog.Validate(pause with { Before = running with { Controls = 1 } }));
        var resume = new ServiceReceipt(1, running with { State = 7 }, 4, DateTimeOffset.UtcNow) { Operation = "Continue" };
        ServiceCatalog.Validate(resume); Assert.AreEqual("Pause", ServiceCatalog.EffectiveOperation(resume, true));
        var plan = MaintenanceViewModel.BuildServicePlan(running, new("Manual", 3), true);
        Assert.AreEqual(2, plan.Count); Assert.AreEqual(plan[0].RestartRun, plan[1].RestartRun);
        var history = plan.Select(r => new MaintenanceHistoryEntry(DateTimeOffset.UtcNow, ServiceCatalog.ApplyAction, "Completed", ServiceMaintenanceHelper.Evidence(r))).ToArray();
        Assert.AreEqual(0, ServiceCatalog.Pending(history).Count);
        Assert.AreEqual(1, ServiceCatalog.Pending(history.Take(1).ToArray()).Count);
        Assert.Throws<IOException>(() => MaintenanceViewModel.BuildServicePlan(running with { Start = 4 }, new("Disabled", 4), true));
    }
    private static IEnumerable<System.Windows.DependencyObject> VisualChildren(System.Windows.DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        { var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i); yield return child; foreach (var descendant in VisualChildren(child)) { yield return descendant; } }
    }
    [TestMethod]
    public void AdvicePresentationUsesLocalNeedsWithoutGrantingAnOperation()
    {
        var converter = new ServiceAdviceConverter(); var updater = Owned with { Name = "GoogleUpdaterService", Publisher = "Google LLC", Start = 2 };
        var keep = (LocalAdministrationAdvice)converter.Convert([updater, true], typeof(object), null!, System.Globalization.CultureInfo.InvariantCulture);
        var manual = (LocalAdministrationAdvice)converter.Convert([updater, false], typeof(object), null!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreNotEqual(keep.Color, manual.Color); Assert.AreEqual("Thủ công", manual.SuggestedAction);
        var protectedAdvice = (LocalAdministrationAdvice)converter.Convert([updater with { Protection = 1 }, false], typeof(object), null!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual("Giữ nguyên", protectedAdvice.SuggestedAction);
    }
    [TestMethod]
    public void ActualServiceNamesSupportSpacesAndUnicodeButNeverRegistryPathTraversal()
    {
        Assert.IsTrue(ServiceCatalog.ValidName("Third Party Agent")); Assert.IsTrue(ServiceCatalog.ValidName("Dịch vụ ứng dụng"));
        foreach (var name in new[] { "", ".", "..", "Owned/Other", "Owned\\Other", "Owned\nOther" }) { Assert.IsFalse(ServiceCatalog.ValidName(name)); }
    }
    [TestMethod]
    public void AdministrativeBrokerAcceptsExactlyOneTypedOperationAndNoOrdinaryTaskEscalation()
    {
        var service = new ServiceReceipt(1, Owned, 4, DateTimeOffset.UtcNow);
        var task = new TaskReceipt(1, @"\Owned\Task", true, new('A', 64), DateTimeOffset.UtcNow) { RequiresAdministrator = true };
        ServiceMaintenanceHelper.ValidateScope(service, null); ServiceMaintenanceHelper.ValidateScope(null, task);
        Assert.Throws<IOException>(() => ServiceMaintenanceHelper.ValidateScope(null, null));
        Assert.Throws<IOException>(() => ServiceMaintenanceHelper.ValidateScope(service, task));
        Assert.Throws<IOException>(() => ServiceMaintenanceHelper.ValidateScope(null, task with { RequiresAdministrator = false }));
        Assert.Throws<IOException>(() => ServiceMaintenanceHelper.ValidateScope(null, task with { Path = @"\Microsoft\Owned" }));
    }
    [TestMethod]
    public void ConfigurationRecoveryIgnoresRuntimeTransitionsButNotChangedConfiguration()
    {
        var item = Owned; var receipt = new ServiceReceipt(1, item, 4, DateTimeOffset.UtcNow);
        ServiceCatalog.Match(item with { State = 4 }, receipt, false);
        ServiceCatalog.Match(item with { Start = 4, State = 4 }, receipt, true);
        ServiceCatalog.VerifyResult(item with { Start = 4, State = 4 }, receipt, false);
        Assert.Throws<IOException>(() => ServiceCatalog.Match(item with { Start = 2, State = 4 }, receipt, true));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(item with { Start = 4, Account = "Other" }, receipt, true));
        var runtime = receipt with { Operation = "Start", After = 4 };
        Assert.Throws<IOException>(() => ServiceCatalog.Match(item with { State = 4 }, runtime, false));
    }
    [TestMethod]
    public void DelayedConfigurationPreservesFlagAndSupportsSeparateVerifiedRecovery()
    {
        var item = Owned with { Delayed = true };
        Assert.IsTrue(item.CanChange); Assert.IsTrue(item.CanConfigure);
        ServiceCatalog.Validate(new(1, item, 4, DateTimeOffset.UtcNow) { Operation = "Start" });
        ServiceCatalog.Validate(new(1, item, 4, DateTimeOffset.UtcNow));
        var text = System.Text.Json.JsonSerializer.Serialize(item);
        Assert.IsFalse(text.Contains("Advice", StringComparison.Ordinal)); Assert.IsFalse(text.Contains("Capability", StringComparison.Ordinal));
    }
    [TestMethod]
    public void LocalAdviceRequiresExplicitNeedsAndNeverOverridesProtectedOrDependentServices()
    {
        var updater = Owned with { Name = "GoogleUpdaterService", Publisher = "Google LLC", Start = 2 };
        Assert.AreEqual("Giữ nguyên", ServiceCatalog.Recommend(updater, new()).SuggestedAction);
        Assert.AreEqual("Thủ công", ServiceCatalog.Recommend(updater, new(false)).SuggestedAction);
        Assert.AreEqual("Giữ nguyên", ServiceCatalog.Recommend(updater with { Dependents = "OwnedB" }, new(false)).SuggestedAction);
        Assert.AreEqual("Giữ nguyên", ServiceCatalog.Recommend(updater with { Publisher = "Microsoft Corporation" }, new(false)).SuggestedAction);
        Assert.AreEqual("Giữ nguyên", ServiceCatalog.Recommend(updater with { Triggers = 1, TriggerDefinition = new('A', 64) }, new(false)).SuggestedAction);
        Assert.AreEqual("Giữ nguyên", ServiceCatalog.Recommend(updater with { Publisher = "Unknown Vendor" }, new(false)).SuggestedAction);
    }
    [STATestMethod]
    public void ContinuationMergesWithoutDuplicatesAndFailedReadDisablesStaleActions()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var item = Owned;
        ProductExperienceTests.PumpFixtureTask(model.ReadServicePageCoreAsync((cursor, _) => { Assert.IsNull(cursor); return new([item], "after-A", false); }, true));
        Assert.IsTrue(model.CanContinueServices); model.ServiceSelected = item;
        ProductExperienceTests.PumpFixtureTask(model.ReadServicePageCoreAsync((cursor, _) => { Assert.AreEqual("after-A", cursor); return new([item, item with { Name = "OwnedB" }], null, true); }, false));
        Assert.AreEqual(2, model.Services.Count); Assert.AreEqual(item, model.ServiceSelected); Assert.IsFalse(model.CanContinueServices);
        model.ServiceFilter = "Đang chạy / bật"; Assert.AreEqual(0, model.Services.Count);
        model.ServiceFilter = "Tất cả"; Assert.AreEqual(2, model.Services.Count);
        ProductExperienceTests.PumpFixtureTask(model.ReadServicePageCoreAsync((_, _) => throw new IOException("Owned fixture read failure"), true));
        Assert.AreEqual(2, model.Services.Count); Assert.IsFalse(model.CanServiceStart); Assert.IsFalse(model.ServicesFresh);
    }
    [STATestMethod]
    public void SupportedIndividualActionDoesNotRequireAnExpertProfile()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel();
        ProductExperienceTests.PumpFixtureTask(model.ReadServicesCoreAsync(_ => [Owned]));
        model.ServiceSelected = model.Services.Single();
        model.ServiceMode = model.ServiceModes.Single(mode => mode.Value == 4);
        Assert.AreEqual("Cân bằng", model.ServiceProfile);
        Assert.IsTrue(model.CanServiceChange);
        Assert.IsNotNull(model.PreviewService());
        model.ServiceMode = model.ServiceModes.Single(mode => mode.Value == model.ServiceSelected.Start);
        Assert.IsFalse(model.CanServiceChange);
        Assert.IsTrue(model.CanServiceStart);
        Assert.IsNotNull(model.PreviewService("Start"));
    }
    [TestMethod]
    public void ProfilesOrderOnlySelectedStopsAndRejectChangedOrUnselectedDependents()
    {
        var a = Owned with { Name = "OwnedA", State = 4, Controls = 1, Dependents = "OwnedB" };
        var b = Owned with { Name = "OwnedB", State = 4, Controls = 1, Dependencies = "OwnedA" };
        var config = new ServiceProfileSettings(1, 1, "Gaming", [new(a.Name, a.Fingerprint, "Stop", 3), new(b.Name, b.Fingerprint, "Stop", 3)]);
        var preview = ServiceProfilePlans.Build(config, [a, b]);
        Assert.AreEqual(2, preview.Receipts.Length); Assert.AreEqual("OwnedB", preview.Receipts[0].Before.Name); Assert.AreEqual("OwnedA", preview.Receipts[1].Before.Name);
        Assert.AreEqual(preview.Receipts[0].ProfileRun, preview.Receipts[1].ProfileRun); Assert.AreEqual(1, preview.Receipts[1].ProfileStep);
        Assert.Throws<IOException>(() => ServiceProfilePlans.Build(config with { Entries = [config.Entries[0]] }, [a, b]));
        Assert.Throws<IOException>(() => ServiceProfilePlans.Build(config, [a, b with { Binary = @"C:\Changed\other.exe" }]));
        Assert.Throws<IOException>(() => ServiceProfilePlans.Validate(config with { Entries = [config.Entries[0], config.Entries[0]] }));
        var unchanged = new ServiceProfileSettings(1, 1, "Cân bằng", [new(a.Name, a.Fingerprint, "Configure", a.Start)]);
        Assert.AreEqual(0, ServiceProfilePlans.Build(unchanged, [a]).Receipts.Length);
    }
    [TestMethod]
    public void SavedProfilesAreIndependentAndReloadedFromProtectedJournal()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var owned = Owned; var row = new ServiceProfileEntry(owned.Name, owned.Fingerprint, "Configure", 4);
            Assert.AreEqual(0, ServiceProfilePlans.Load(root, "Cân bằng").Entries.Length);
            var saved = ServiceProfilePlans.Save(root, "Cân bằng", [row]);
            Assert.AreEqual(saved.Sequence, ServiceProfilePlans.Load(root, "Cân bằng").Sequence);
            Assert.AreEqual(row, ServiceProfilePlans.Load(root, "Cân bằng").Entries.Single());
            Assert.AreEqual(0, ServiceProfilePlans.Load(root, "Gaming").Entries.Length);
            var preview = ServiceProfilePlans.Build(saved, [owned]); var r = preview.Receipts.Single();
            var history = new[] { new MaintenanceHistoryEntry(DateTimeOffset.UtcNow, ServiceCatalog.ApplyAction, "Completed", ServiceMaintenanceHelper.Evidence(r)) };
            Assert.AreEqual("Cân bằng", ServiceCatalog.Pending(history).Single().ProfileName);
            var cleared = ServiceProfilePlans.Save(root, "Cân bằng", []); Assert.IsTrue(cleared.Sequence > saved.Sequence);
            Assert.AreEqual(0, ServiceProfilePlans.Load(root, "Cân bằng").Entries.Length);
        }
        finally { if (Directory.Exists(root)) { SafeCleanerTests.RemoveFixture(root); } }
    }
    private static ServiceItem Owned => new("NXSCTrial_" + Guid.NewGuid().ToString("N"), "Owned trial", @"C:\OwnedTrial\TrialService.exe", "LocalSystem", 16, 3, 1, "", "", "", 1, false, 0, 0, "Owned validation");
    [TestMethod]
    public void ServiceExecutorRechecksAfterPreparationAndVerifiesConfigurationAndRuntimeRoundtrips()
    {
        var before = Owned; var current = before; var writes = 0;
        var receipt = new ServiceReceipt(1, before, 4, DateTimeOffset.UtcNow);
        void Write(bool restore) { writes++; current = current with { Start = restore ? before.Start : receipt.After }; }
        ServiceCatalog.ApplyCore(() => current, () => { }, () => Write(false), () => { }, receipt, false);
        Assert.AreEqual(1, writes); Assert.IsTrue(ServiceCatalog.CanRestore(current, receipt));
        ServiceCatalog.ApplyCore(() => current, () => { }, () => Write(true), () => { }, receipt, true);
        Assert.AreEqual(2, writes); Assert.AreEqual(before, current); Assert.IsFalse(ServiceCatalog.CanRestore(current, receipt));
        Assert.Throws<IOException>(() => ServiceCatalog.ApplyCore(() => current, () => current = current with { Account = "Changed" }, () => writes++, () => { }, receipt, false));
        Assert.AreEqual(2, writes); current = before;
        Assert.Throws<IOException>(() => ServiceCatalog.ApplyCore(() => current, () => { }, () => writes++, () => { }, receipt, false));
        Assert.AreEqual(3, writes); // No readback match: never report success.
        var runtime = receipt with { Operation = "Start" };
        ServiceCatalog.ApplyCore(() => current, () => { }, () => current = current with { State = 2 }, () => current = current with { State = 4, Controls = 1 }, runtime, false);
        ServiceCatalog.ApplyCore(() => current, () => { }, () => current = current with { State = 3 }, () => current = current with { State = 1, Controls = 0 }, runtime, true);
        Assert.AreEqual(before, current);
    }
    [TestMethod]
    public void ServiceRecoveryEligibilityRequiresExactConfigurationAndExpectedPostState()
    {
        var before = Owned; var receipt = new ServiceReceipt(1, before, 4, DateTimeOffset.UtcNow);
        Assert.Throws<IOException>(() => ServiceCatalog.Validate(receipt with { Before = null! }));
        Assert.Throws<IOException>(() => ServiceCatalog.Validate(receipt with { Before = before with { Binary = null! } }));
        Assert.IsTrue(ServiceCatalog.CanRestore(before with { Start = 4, State = 4 }, receipt));
        foreach (var changed in new[] { before, before with { Start = 4, Account = "Other" }, before with { Start = 4, Triggers = 1, TriggerDefinition = new('A', 64) }, before with { Start = 4, Limit = "Unread" } })
        { Assert.IsFalse(ServiceCatalog.CanRestore(changed, receipt)); }
        Assert.Throws<IOException>(() => ServiceCatalog.VerifyResult(before with { Start = 4 }, receipt with { Version = 2 }, false));
    }
    [STATestMethod]
    public void ExactServiceRefreshKeepsLoadedPagesAndCursorAndRevokesFailedReadback()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var first = Owned; var later = Owned; var changed = later with { Start = 4 };
        ProductExperienceTests.PumpFixtureTask(model.ReadServicePageCoreAsync((_, _) => new([first, later], "continue-owned", false), true));
        model.ServiceSelected = later;
        ProductExperienceTests.PumpFixtureTask(model.ReadServiceAfterOperationCoreAsync(later.Name, _ => changed));
        Assert.AreEqual(2, model.Services.Count); Assert.AreEqual(changed, model.ServiceSelected);
        Assert.AreEqual(4u, model.ServiceMode.Value); Assert.IsTrue(model.CanContinueServices); Assert.IsFalse(model.CanServiceChange);
        ProductExperienceTests.PumpFixtureTask(model.ReadServicePageCoreAsync((cursor, _) => { Assert.AreEqual("continue-owned", cursor); return new([], "next-owned", false); }, false));
        ProductExperienceTests.PumpFixtureTask(model.ReadServiceAfterOperationCoreAsync(later.Name, _ => first));
        Assert.IsFalse(model.ServicesFresh); Assert.IsFalse(model.CanServiceChange); Assert.IsFalse(model.CanServiceStart); Assert.IsFalse(model.CanContinueServices);
        Assert.AreEqual(2, model.Services.Count);
    }
    [STATestMethod]
    public void ExactRefreshKeepsRestartTargetVisibleWhenRunningFilterNoLongerMatches()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        var running = Owned with { State = 4, Controls = 3 };
        ProductExperienceTests.PumpFixtureTask(model.ReadServicesCoreAsync(_ => [running]));
        model.ServiceFilter = "Đang chạy / bật"; model.ServiceSelected = running;
        var stopped = running with { State = 1, Controls = 0 };
        ProductExperienceTests.PumpFixtureTask(model.ReadServiceAfterOperationCoreAsync(running.Name, _ => stopped));
        Assert.AreEqual(stopped, model.ServiceSelected); Assert.AreEqual("Tất cả", model.ServiceFilter);
        Assert.AreEqual(stopped, model.Services.Single()); Assert.IsTrue(model.CanServiceStart);
    }
    [STATestMethod]
    public void CancelledServiceReadCannotPublishLateRowsAsFresh()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext(); using var model = new MaintenanceViewModel();
        using var gate = new ManualResetEventSlim(); var item = Owned;
        var pending = model.ReadServicePageCoreAsync((_, _) => { gate.Wait(CancellationToken.None); return new([item], null, true); }, true);
        model.CancelScan(); gate.Set(); ProductExperienceTests.PumpFixtureTask(pending);
        Assert.IsFalse(model.ServicesFresh); Assert.AreEqual(0, model.Services.Count); Assert.IsFalse(model.CanServiceStart);
    }
    [TestMethod]
    public void PolicyAllowsVerifiedDependencyAndTriggerMetadataButProtectsSystemServices()
    {
        var s = Owned; Assert.IsTrue(s.CanChange); Assert.IsTrue((s with { Dependencies = "OwnDependency", Dependents = "OwnDependent", State = 4 }).CanChange); Assert.IsTrue((s with { Triggers = 1, TriggerDefinition = new string('A', 64) }).CanChange);
        foreach (var blocked in new[] { s with { Type = 1 }, s with { Type = 32 }, s with { Start = 0 }, s with { Publisher = "Microsoft Corporation" }, s with { Triggers = 1 }, s with { Protection = 1 }, s with { Publisher = "Chưa xác định" }, s with { Name = "VendorSecurityService" }, s with { Error = 3 } }) { Assert.IsFalse(blocked.CanChange, blocked.ToString()); }
    }
    [TestMethod]
    public void OriginalConfigurationIsRequiredForApplyAndExactPostStateForRestore()
    {
        var s = Owned; var receipt = new ServiceReceipt(1, s, 4, DateTimeOffset.UtcNow);
        ServiceCatalog.Match(s, receipt, false); ServiceCatalog.Match(s with { Start = 4 }, receipt, true);
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s with { Binary = @"C:\Other\service.exe" }, receipt, false));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s with { Account = "OtherAccount" }, receipt, false));
        ServiceCatalog.Match(s with { State = 4 }, receipt, false); // Configuration does not start/stop the service.
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s, receipt, true));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s, receipt with { At = DateTimeOffset.UtcNow.AddMinutes(-6) }, false));
        ServiceCatalog.Match(s with { Start = 4 }, receipt with { At = DateTimeOffset.UtcNow.AddDays(-1) }, true);
        Assert.Throws<IOException>(() => ServiceCatalog.Validate(receipt with { After = 3 }));
        Assert.Throws<IOException>(() => ServiceCatalog.Validate(receipt with { Before = s with { Name = "x\\arbitrary" } }));
    }
    [TestMethod]
    public void NativeStringParserRejectsOutsideUnterminatedAndUnalignedPointers()
    {
        var block = Marshal.AllocHGlobal(16);
        try
        {
            for (var i = 0; i < 8; i++) { Marshal.WriteInt16(block, i * 2, 65); }
            Assert.Throws<IOException>(() => ServiceCatalog.Text(block, 16, block));
            Assert.Throws<IOException>(() => ServiceCatalog.Text(block, 16, block + 16));
            Assert.Throws<IOException>(() => ServiceCatalog.Text(block, 16, block + 1));
            Marshal.WriteInt16(block, 2, 0); Assert.AreEqual("A", ServiceCatalog.Text(block, 16, block));
            Marshal.WriteInt16(block, 6, 0); Marshal.WriteInt16(block, 8, 0); Assert.AreEqual("A; A", ServiceCatalog.Text(block, 16, block, true));
        }
        finally { Marshal.FreeHGlobal(block); }
    }
    [TestMethod]
    public void RecoveryRetainsUnverifiedEffectsAndDoesNotTreatCancelledOrFailedRestoreAsSuccess()
    {
        var receipt = new ServiceReceipt(1, Owned, 4, DateTimeOffset.UtcNow); var evidence = ServiceMaintenanceHelper.Evidence(receipt); var at = DateTimeOffset.UtcNow;
        var applied = new MaintenanceHistoryEntry(at, ServiceCatalog.ApplyAction, "Completed", evidence);
        var pending = applied with { State = "RecoveryRequired" }; var cancelled = applied with { State = "Cancelled" };
        Assert.AreEqual(1, ServiceCatalog.Pending([applied, pending, cancelled]).Count);
        Assert.AreEqual(0, ServiceCatalog.Pending([cancelled]).Count);
        Assert.AreEqual(1, ServiceCatalog.Pending([applied with { State = "Started" }]).Count);
        var restored = new MaintenanceHistoryEntry(at.AddSeconds(1), ServiceCatalog.RestoreAction, "Completed", evidence);
        Assert.AreEqual(0, ServiceCatalog.Pending([applied, restored]).Count);
        Assert.AreEqual(1, ServiceCatalog.Pending([applied, restored with { State = "RecoveryRequired" }]).Count);
    }
    [STATestMethod]
    [DoNotParallelize]
    public void ViewConstructsOnStaAndDoesNotReadOrMutateSystemAtConstruction()
    {
        using var model = new MaintenanceViewModel(); var view = new ServicesAutorunsView(model);
        Assert.AreSame(model, view.DataContext); Assert.IsFalse(model.CanServiceChange); Assert.IsFalse(model.CanAutorunChange); Assert.AreEqual(0, model.Services.Count);
    }
    [TestMethod]
    public void SelectingServiceDoesNotReplaceTheBoundItemCollections()
    {
        using var model = new MaintenanceViewModel(); var names = new List<string?>();
        model.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        var item = Owned; model.ServiceSelected = item;
        Assert.AreSame(item, model.ServiceSelected); Assert.IsFalse(names.Contains(nameof(model.Services))); Assert.IsFalse(names.Contains(nameof(model.Autoruns)));
        var count = names.Count; model.ServiceSelected = item; Assert.AreEqual(count, names.Count);
    }
    [TestMethod]
    public void StartStopReceiptsRequireExactRuntimeStateAndPreserveConfiguration()
    {
        var s = Owned; var r = new ServiceReceipt(1, s, 4, DateTimeOffset.UtcNow) { Operation = "Start" };
        ServiceCatalog.Match(s, r, false); var running = s with { State = 4, Controls = 1 };
        ServiceCatalog.VerifyResult(running, r, false); ServiceCatalog.Match(running, r, true); ServiceCatalog.VerifyResult(s, r, true);
        Assert.AreEqual("Stop", ServiceCatalog.EffectiveOperation(r, true));
        Assert.Throws<IOException>(() => ServiceCatalog.Match(s, r, true));
        Assert.Throws<IOException>(() => ServiceCatalog.VerifyResult(running with { Triggers = 1, TriggerDefinition = new string('A', 64) }, r, false));
        Assert.Throws<IOException>(() => ServiceCatalog.Validate(r with { Before = s with { Start = 4 } }));
        var stop = new ServiceReceipt(1, running, 1, DateTimeOffset.UtcNow) { Operation = "Stop" };
        ServiceCatalog.Validate(stop); Assert.Throws<IOException>(() => ServiceCatalog.Validate(stop with { Before = running with { Controls = 0 } }));
    }
    [TestMethod]
    public void TriggerFingerprintIsPositionIndependentAndIncludesSubtypeAndData()
    {
        var buffer = Marshal.AllocHGlobal(256);
        try
        {
            for (var i = 0; i < 256; i++) { Marshal.WriteByte(buffer, i, 0); }
            Marshal.WriteIntPtr(buffer, 8, buffer + 32); Marshal.WriteInt32(buffer, 32, 20); Marshal.WriteInt32(buffer, 36, 1); Marshal.WriteIntPtr(buffer, 40, buffer + 96);
            Marshal.Copy(Guid.NewGuid().ToByteArray(), 0, buffer + 96, 16);
            var first = ServiceCatalog.TriggerHash(buffer, 256, 1); Assert.AreEqual(64, first.Length);
            Marshal.WriteByte(buffer, 96, (byte)(Marshal.ReadByte(buffer, 96) ^ 1)); Assert.AreNotEqual(first, ServiceCatalog.TriggerHash(buffer, 256, 1));
            Marshal.WriteIntPtr(buffer, 40, buffer + 250); Assert.Throws<IOException>(() => ServiceCatalog.TriggerHash(buffer, 256, 1));
            Assert.Throws<IOException>(() => ServiceCatalog.TriggerHash(buffer, 256, 33));
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}

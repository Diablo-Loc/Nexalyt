using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize] // WPF resource packages and the UI language singleton are shared across fixture dispatchers.
public sealed class WindowsRefreshViewTests
{
    [STATestMethod]
    public void BundleScopeFitsBothLanguagesAndKeepsDestructiveChoicesOff()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var before = UiText.Instance.Language;
        try
        {
            foreach (var language in Languages)
            {
                UiText.SetLanguage(language);
                var view = new WindowsRefreshView(() => null, (_, _) => throw new AssertFailedException());
                view.Model.ConfigureBundle((_, _, _, _) => throw new AssertFailedException());
                view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                foreach (var size in RefreshViewports)
                {
                    view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                    Assert.IsFalse(view.QuickAllTemp.IsChecked == true);
                    Assert.AreEqual(Visibility.Visible, view.QuickAllTemp.Visibility);
                    view.QuickAllTemp.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
                    view.UpdateLayout();
                    Assert.IsTrue(view.Model.AllTemp && view.Model.Temp && view.AllTempChoice.IsChecked == true);
                    var runBounds = view.RunButton.TransformToAncestor(view).TransformBounds(new Rect(view.RunButton.RenderSize));
                    Assert.IsTrue(runBounds.Bottom <= size.Height + 1, $"{size}: {runBounds}");
                    view.Model.AllTemp = false;
                    view.UpdateLayout();
                    view.DetailsButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    view.DetailsPlanButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    view.UpdateLayout();
                    Assert.IsTrue(view.TempChoice.IsChecked == true && view.NetworkChoice.IsChecked == true);
                    Assert.IsTrue(view.AllTempChoice.IsChecked == false && view.BinChoice.IsChecked == false && view.RecentChoice.IsChecked == false);
                    Assert.IsTrue(view.IpChoice.IsChecked == false && view.WinsockChoice.IsChecked == false && view.GroupPolicyChoice.IsChecked == false);
                    Assert.IsTrue(view.IpChoice.ActualHeight > 0);
                    Assert.IsTrue(view.ScheduleChoice.IsChecked == false && view.UpdateRepairChoice.IsChecked == false &&
                        view.OtherBinsChoice.IsChecked == false && view.ReportsChoice.IsChecked == false && view.OnlineScanChoice.IsChecked == false);
                    view.Model.Schedule = true;
                    Assert.IsTrue(view.Model.OnlineScan && !view.Model.Volume);
                    view.Model.Volume = true;
                    Assert.IsFalse(view.Model.OnlineScan || view.Model.Schedule);
                    view.Model.Volume = false;
                    view.PlanBack.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    view.CloseDetailsButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    view.UpdateLayout();
                    foreach (var name in MaintenanceControlNames)
                    {
                        var element = (FrameworkElement)view.FindName(name);
                        var bounds = element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
                        Assert.IsTrue(bounds.Left >= -.5 && bounds.Top >= -.5 && bounds.Right <= size.Width + .5 && bounds.Bottom <= size.Height + .5,
                            $"{language} bundle {name} at {size}: {bounds}");
                    }
                }
                view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                view.Model.Dispose();
            }
        }
        finally { UiText.SetLanguage(before); }
    }

    [TestMethod]
    public async Task RefreshFailureClearsPendingAdministratorMessage()
    {
        using var model = new WindowsRefreshViewModel(() => null, (progress, _) =>
        {
            progress.Report(new(0, "Running", "Waiting for Windows administrator confirmation."));
            return Task.FromException<RefreshResult>(new IOException("WindowsRefreshConnectionTimeout"));
        });
        await model.RunAsync();
        Assert.IsFalse(model.IsBusy);
        Assert.AreEqual("Unverified", model.Steps[0].State);
        Assert.AreEqual("", model.Steps[0].Detail);
        StringAssert.Contains(model.Details, "WindowsRefreshConnectionTimeout");
    }

    [TestMethod]
    public void LiveReducesPresentationBeforeTheGuardTripsAndRestoresWithHeadroom()
    {
        Assert.IsTrue(MainWindow.ReduceLivePresentation(1.6, false));
        Assert.IsTrue(MainWindow.ReduceLivePresentation(1.2, true));
        Assert.IsFalse(MainWindow.ReduceLivePresentation(0.7, true));
        Assert.IsFalse(MainWindow.ReduceLivePresentation(1.2, false));
    }

    private static readonly string[] ControlNames = ["RunButton", "HeadlineText", "StepList", "DetailsButton"];
    private static readonly string[] Languages = ["vi", "en"];
    private static readonly string[] RecoveryControlNames = ["DetailsOverlay", "OverlayTitle", "CloseDetailsButton", "DetailText", "RecoveryActions", "RecoveryRetryButton", "OpenRecoveryButton", "PreviousPage", "NextPage", "PageLabel"];
    private static readonly string[] SourceControlNames = ["SourceOverlay", "SourceTitle", "SourceBack", "SourceBrowse", "SourcePath", "SourceConsent", "SourceRun"];
    private static readonly string[] MaintenanceControlNames = ["RunButton", "HeadlineText", "StepList", "CaptionText", "ScopeText"];
    private static readonly Size[] RefreshViewports = [new(1100, 560), new(900, 420), new(640, 340), new(500, 250), new(425, 210)];
    [STATestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReturningAfterOpenScopeKeepsVisibleActionsUsable(bool fromDetails)
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var view = new WindowsRefreshView(() => null, (_, _) => throw new AssertFailedException("Unexpected maintenance run"));
        void Click(string name) => ((Button)view.FindName(name)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        try
        {
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            if (fromDetails) { Click("DetailsButton"); }
            Click(fromDetails ? "DetailsPlanButton" : "PlanButton");
            Assert.AreEqual(Visibility.Visible, view.PlanOverlay.Visibility);
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            Assert.AreEqual(Visibility.Collapsed, view.PlanOverlay.Visibility);
            Assert.AreEqual(fromDetails, view.DetailsOverlay.Visibility == Visibility.Visible);
            Assert.AreEqual(!fromDetails, view.Workspace.IsEnabled);
            if (fromDetails) { Click("CloseDetailsButton"); }
            Assert.IsTrue(view.RunButton.IsEnabled);
        }
        finally
        {
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            view.Model.Dispose();
        }
    }
    [STATestMethod]
    public void PlanSelectionFitsBothLanguagesWithoutRunningAnyTool()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language; var runs = 0;
        try
        {
            foreach (var selectedLanguage in Languages)
            {
                UiText.SetLanguage(selectedLanguage);
                var view = new WindowsRefreshView(() => null, (_, _) => { runs++; return Task.FromResult(Healthy()); },
                    plannedRunner: (_, _, _) => { runs++; return Task.FromResult(Healthy()); });
                foreach (var size in RefreshViewports)
                {
                    view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                    ((Button)view.FindName("DetailsButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    ((Button)view.FindName("DetailsPlanButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                    Assert.AreEqual(Visibility.Visible, ((FrameworkElement)view.FindName("PlanOverlay")).Visibility);
                    foreach (var name in new[] { "PlanOverlay", "PlanBack", "PlanTitle", "NetworkChoice", "StoreChoice", "PolicyChoice", "PlanNote" })
                    {
                        var element = (FrameworkElement)view.FindName(name);
                        var bounds = element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
                        Assert.IsTrue(bounds.Left >= -.5 && bounds.Top >= -.5 && bounds.Right <= size.Width + .5 && bounds.Bottom <= size.Height + .5,
                            $"{selectedLanguage} scope {name} does not fit {size}: {bounds}");
                    }
                    ((CheckBox)view.FindName("NetworkChoice")).IsChecked = true;
                    ((CheckBox)view.FindName("StoreChoice")).IsChecked = true;
                    ((CheckBox)view.FindName("PolicyChoice")).IsChecked = true;
                    Assert.IsTrue(view.Model.Network && view.Model.Store && view.Model.Policies);
                    Assert.AreEqual(view.Model.PlanLabel, System.Windows.Automation.AutomationProperties.GetName((Button)view.FindName("PlanButton")));
                    ((Button)view.FindName("PlanBack")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Assert.AreEqual(Visibility.Visible, ((FrameworkElement)view.FindName("DetailsOverlay")).Visibility);
                    Assert.IsFalse(((FrameworkElement)view.FindName("Workspace")).IsEnabled);
                    ((Button)view.FindName("CloseDetailsButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Assert.IsTrue(((FrameworkElement)view.FindName("Workspace")).IsEnabled);
                }
                view.Model.Dispose();
            }
        }
        finally { UiText.SetLanguage(language); }
        Assert.AreEqual(0, runs);
    }
    [STATestMethod]
    public void HiddenRefreshAdoptsTheCurrentLanguageWhenReopened()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        UiText.SetLanguage("vi");
        var view = new WindowsRefreshView(() => null, (_, _) => Task.FromResult(Healthy()));
        try
        {
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            Assert.AreEqual("Làm mới Windows", view.Model.Title);
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            UiText.SetLanguage("en");
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            Assert.AreEqual("Refresh Windows", view.Model.Title);
        }
        finally
        {
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            view.Model.Dispose(); UiText.SetLanguage(language);
        }
    }
    [STATestMethod]
    public void ActiveStepMotionTracksReportedWorkAndStopsWithItsRow()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        IProgress<RefreshProgress>? progress = null;
        var completion = new TaskCompletionSource<RefreshResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var view = new WindowsRefreshView(() => null, (updates, _) => { progress = updates; return completion.Task; });
        var run = view.Model.RunAsync();
        var list = (ItemsControl)view.FindName("StepList");
        var size = new Size(1100, 560);
        void Layout()
        {
            view.Measure(size);
            view.Arrange(new Rect(size));
            view.UpdateLayout();
            view.Dispatcher.Invoke(static () => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
        try
        {
            progress!.Report(new(1, "Running", "Supplied component check"));
            Layout();
            var row = (ContentPresenter)list.ItemContainerGenerator.ContainerFromIndex(1);
            var arc = (System.Windows.Shapes.Path)list.ItemTemplate.FindName("ActiveArc", row);
            Assert.AreEqual(Visibility.Collapsed, arc.Visibility);
            StringAssert.Contains(view.Model.Activity, "2/4");
            view.SetRunningMotion(true);
            Layout();
            Assert.AreEqual(Visibility.Visible, arc.Visibility);
            Assert.IsTrue(arc.RenderTransform.HasAnimatedProperties);
            view.SetRunningMotion(false);
            Layout();
            Assert.AreEqual(Visibility.Collapsed, arc.Visibility);
            Assert.IsFalse(arc.RenderTransform.HasAnimatedProperties);
            Assert.IsTrue(view.Model.Steps[1].IsRunning);
            view.SetRunningMotion(true);
            progress.Report(new(1, "Completed", "Supplied result"));
            progress.Report(new(2, "Running", "Supplied file check"));
            Layout();
            Assert.AreEqual(Visibility.Collapsed, arc.Visibility);
            Assert.IsFalse(arc.RenderTransform.HasAnimatedProperties);
            StringAssert.Contains(view.Model.Activity, "3/4");
        }
        finally
        {
            completion.SetResult(Healthy());
            ProductExperienceTests.PumpFixtureTask(run);
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            view.Model.Dispose();
        }
    }
    [STATestMethod]
    public void LayerMotionAndFifthRowFollowTheRealToolWithoutReplacingVerification()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var before = UiText.Instance.Language;
        IProgress<RefreshProgress>? updates = null;
        var done = new TaskCompletionSource<RefreshResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var view = new WindowsRefreshView(() => null, (_, _) => throw new AssertFailedException());
        view.Model.ConfigureBundle((_, _, progress, _) => { updates = progress; return done.Task; });
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        var size = new Size(1250, 625);
        void Layout()
        {
            view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
            view.Dispatcher.Invoke(static () => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
        void Capture(string stage)
        {
            Layout();
            var folder = Environment.GetEnvironmentVariable("NEXALYT_REFRESH_PREVIEW_DIR");
            if (string.IsNullOrWhiteSpace(folder)) { return; }
            Directory.CreateDirectory(folder);
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(view);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var output = File.Create(Path.Combine(folder, "layers-" + stage + ".png"));
            encoder.Save(output);
        }
        try
        {
            UiText.SetLanguage("vi");
            Capture("start");
            Assert.HasCount(5, view.StepList.Items);
            Assert.IsFalse(view.MotionEnabled);
            view.Model.AcceptLatest(Healthy() with
            {
                Maintenance = new("NotNeeded", "", false),
                Followthrough = new(new(Network: true), Guid.NewGuid(), "Completed", [new(WindowsRepairTask.FlushDns, "Completed", 0)]),
                Batch = new([new(RefreshAction.Account, "Completed"), new(RefreshAction.SystemTemp, "Completed")])
            }, duration: TimeSpan.FromMinutes(4));
            var run = view.Model.RunAsync();
            updates!.Report(Healthy().Steps[0]);
            updates.Report(new(1, "Running", "", WindowsRepairTask.ScanHealth) { ToolPercent = 39.4 });
            view.SetRunningMotion(false);
            Capture("scan");
            Assert.IsFalse(string.IsNullOrWhiteSpace(view.EstimateText.Text));
            Assert.AreEqual(0.394, view.Model.Steps[1].Fraction, .0001);
            Assert.AreEqual(-65d, view.TopLayer.Y);
            Assert.IsFalse(view.SweepPosition.HasAnimatedProperties);
            Assert.AreEqual(Visibility.Visible, view.StopRun.Visibility);
            Assert.AreEqual(Visibility.Collapsed, view.RunButton.Visibility);
            view.SetRunningMotion(true);
            Assert.IsTrue(view.SweepPosition.HasAnimatedProperties);
            view.Workspace.IsEnabled = false;
            Assert.IsFalse(view.MotionEnabled || view.SweepPosition.HasAnimatedProperties || view.TopLayer.HasAnimatedProperties);
            Assert.IsTrue(view.Model.IsBusy);
            view.Workspace.IsEnabled = true;
            view.SetRunningMotion(true);
            updates.Report(Healthy().Steps[1]);
            updates.Report(new(2, "Running", "", WindowsRepairTask.RepairFiles));
            Assert.IsTrue(view.Model.Repairing);
            Assert.AreEqual("", view.Model.Estimate);
            Assert.AreEqual(1d, view.RepairTile.Opacity);
            Assert.IsNull(view.Model.ToolPercent);
            Assert.IsNull(view.Model.Steps[1].Percent);
            updates.Report(new(2, "Running", "", WindowsRepairTask.RepairFiles) { ToolPercent = double.NaN });
            Assert.IsNull(view.Model.Steps[2].Percent);
            updates.Report(new(2, "Running", "", WindowsRepairTask.RepairFiles) { ToolPercent = 61 });
            view.SetRunningMotion(false);
            Capture("repair");
            updates.Report(Healthy().Steps[2]);
            updates.Report(new(3, "Completed", "Windows integrity passed; component cleanup is not recommended."));
            updates.Report(new(3, "Running", "", WindowsRepairTask.FlushDns));
            Assert.AreEqual("ipconfig /flushdns", view.Model.ActiveTool);
            updates.Report(new(3, "Running", "1/2 · Temp") { LocalPhase = true });
            Assert.AreEqual("Completed", view.Model.Steps[3].State);
            Assert.AreEqual(4, view.Model.ActiveStep!.Index);
            Assert.IsFalse(view.Model.Repairing);
            Assert.AreEqual(0d, view.RepairTile.Opacity);
            Capture("cleanup");
            foreach (var language in Languages)
            {
                UiText.SetLanguage(language);
                foreach (var viewport in RefreshViewports)
                {
                    size = viewport;
                    Layout();
                    foreach (var element in new FrameworkElement[] { view.HeadlineText, view.ScopeText, view.StopRun, view.StepList, view.DetailsButton })
                    {
                        var b = element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
                        Assert.IsTrue(b.Left >= -.5 && b.Top >= -.5 && b.Right <= size.Width + .5 && b.Bottom <= size.Height + .5, $"{language} {element.Name} at {size}: {b}");
                    }
                    Assert.IsTrue(view.StepList.Items.Contains(view.Model.ActiveStep));
                }
            }
            UiText.SetLanguage("vi");
            size = new(1250, 625);
            done.SetResult(Healthy() with { Batch = new([new(RefreshAction.Account, "Completed", 12, 505000)]) });
            ProductExperienceTests.PumpFixtureTask(run);
            Capture("done");
            Assert.IsTrue(view.Model.VerifiedFinish);
            Assert.AreEqual(Visibility.Visible, view.SuccessMark.Visibility);
            Assert.IsFalse(view.SweepPosition.HasAnimatedProperties);
            Assert.AreEqual(0d, view.TopLayer.Y);
            view.Model.AcceptLatest(Healthy() with { State = "Partial" });
            Assert.AreEqual(Visibility.Collapsed, view.SuccessMark.Visibility);
            Assert.AreEqual(Visibility.Visible, view.WarningMark.Visibility);
            updates.Report(new(2, "Running", "", WindowsRepairTask.RepairFiles));
            Assert.IsFalse(view.Model.Repairing);
        }
        finally
        {
            done.TrySetCanceled();
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            Assert.IsFalse(view.SweepPosition.HasAnimatedProperties);
            Assert.IsFalse(view.TopLayer.HasAnimatedProperties);
            view.Model.Dispose();
            UiText.SetLanguage(before);
        }
    }

    [STATestMethod]
    public void StopWaitsForTheRunnerAndNeverShowsVerifiedMotion()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var completion = new TaskCompletionSource<RefreshResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken stop = default;
        var view = new WindowsRefreshView(() => null, (progress, token) =>
        {
            stop = token;
            progress.Report(new(2, "Running", "", WindowsRepairTask.RepairFiles) { ToolPercent = 75 });
            return completion.Task;
        });
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        try
        {
            var task = view.Model.RunAsync();
            view.SetRunningMotion(true);
            view.StopRun.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.IsTrue(stop.IsCancellationRequested && view.IsBusy && !task.IsCompleted);
            Assert.AreEqual("", view.Model.Estimate);
            Assert.AreEqual(0d, view.RepairTile.Opacity);
            completion.SetCanceled(stop);
            ProductExperienceTests.PumpFixtureTask(task);
            Assert.IsFalse(view.IsBusy || view.MotionEnabled || view.SweepPosition.HasAnimatedProperties);
            Assert.IsFalse(view.Model.VerifiedFinish);
            Assert.AreEqual(Visibility.Collapsed, view.SuccessMark.Visibility);
            Assert.IsNull(view.Model.ToolPercent);
        }
        finally
        {
            completion.TrySetCanceled();
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            view.Model.Dispose();
        }
    }

    [TestMethod]
    public void EstimatesRequireCompatibleHistoryOrMovingProgressAndExpire()
    {
        var eta = new RefreshForecast();
        var clock = new DateTimeOffset(2026, 12, 13, 23, 59, 0, TimeSpan.Zero);
        var scan = new RefreshProgress(1, "Running", "", WindowsRepairTask.ScanHealth);
        var previous = Healthy() with { Maintenance = new("NotNeeded", "", false),
            Batch = new([new(RefreshAction.Account, "Completed"), new(RefreshAction.SystemTemp, "Completed")]) };
        eta.Begin(previous, TimeSpan.FromMinutes(3), new(), new(), true);
        StringAssert.Contains(eta.Label(default, clock, false), "00:02 14/12");
        eta.Begin(previous, TimeSpan.FromMinutes(3), new(Network: true), new(), true);
        Assert.AreEqual("", eta.Label(default, clock, false));
        eta.Observe(scan with { ToolPercent = 10 }, default);
        eta.Observe(scan with { ToolPercent = 15 }, TimeSpan.FromSeconds(5));
        Assert.AreEqual("", eta.Label(TimeSpan.FromSeconds(5), clock, false));
        eta.Observe(scan with { ToolPercent = 20 }, TimeSpan.FromSeconds(10));
        StringAssert.Contains(eta.Label(TimeSpan.FromSeconds(10), clock, false), "00:00 14/12");
        eta.Observe(scan with { ToolPercent = 20 }, TimeSpan.FromSeconds(30));
        Assert.AreEqual("", eta.Label(TimeSpan.FromSeconds(36), clock, false));
        eta.Observe(scan with { ToolPercent = 2 }, TimeSpan.FromSeconds(37));
        Assert.AreEqual("", eta.Label(TimeSpan.FromSeconds(37), clock, false));
        eta.Begin(previous, TimeSpan.FromMinutes(3), new(), new(), true);
        eta.Observe(scan with { Task = WindowsRepairTask.RestoreHealth }, TimeSpan.FromSeconds(25));
        Assert.AreEqual("", eta.Label(TimeSpan.FromSeconds(25), clock, false));
        eta.Begin(previous, TimeSpan.FromMinutes(3), new(), new(AllTemp: true), true);
        Assert.AreEqual("", eta.Label(default, clock, true));
    }

    private static RefreshResult Healthy() => new(Guid.NewGuid(), "Completed", false, false,
        [new(0, "Completed", "Authorized fixed Windows integrity check and conditional repair."), new(1, "Completed", "Component store passed initial scan."),
         new(2, "Completed", "Protected files passed initial verification."), new(3, "Skipped", "Both integrity checks passed without repair.")]);

    [TestMethod]
    public async Task BlockedAdmissionDoesNotCallRepairRunnerOrPresentPreviousSuccess()
    {
        var calls = 0;
        using var model = new WindowsRefreshViewModel(() => "Benchmark đang ghi", (_, _) => { calls++; return Task.FromResult(Healthy()); });
        model.AcceptLatest(Healthy());
        await model.RunAsync();
        Assert.AreEqual(0, calls); Assert.AreEqual("Benchmark đang ghi", model.Headline); Assert.IsFalse(model.IsBusy);
    }

    [TestMethod]
    public async Task OneActiveRunClearsOldResultsAndRejectsLateRestore()
    {
        var done = new TaskCompletionSource<RefreshResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        using var model = new WindowsRefreshViewModel(() => null, (progress, _) =>
        { calls++; progress.Report(new(0, "Running", "Waiting for Windows administrator confirmation.")); return done.Task; });
        model.AcceptLatest(Healthy()); var oldGeneration = model.Generation;
        var run = model.RunAsync();
        Assert.IsTrue(model.IsBusy); Assert.IsFalse(model.CanRun);
        Assert.AreEqual("Waiting", model.Steps[1].State);
        await model.RunAsync(); Assert.AreEqual(1, calls);
        done.SetResult(Healthy()); await run;
        var finishedHeadline = model.Headline;
        model.AcceptLatest(new(Guid.NewGuid(), "Unverified", false, false, Healthy().Steps), oldGeneration);
        Assert.AreEqual(finishedHeadline, model.Headline); Assert.IsTrue(model.CanRun);
    }

    [TestMethod]
    public void StoreAndRetainedTempRemainVisibleTogetherWithoutHidingFailures()
    {
        using var model = new WindowsRefreshViewModel(() => null, (_, _) => Task.FromResult(Healthy()));
        var core = Healthy();
        var follow = new RefreshFollowthrough(new(true, true, true), core.Operation, "Completed",
            [new(WindowsRepairTask.FlushDns, "Completed", 0), new(WindowsRepairTask.ResetStoreCache, "NeedsCheck", 0),
             new(WindowsRepairTask.UserPolicyReport, "Read", 0)]);
        var result = core with
        {
            State = "Partial", Maintenance = new("NotNeeded", "", false), Followthrough = follow,
            Steps = core.Steps.Take(3).Append(new RefreshProgress(3, "Completed", "")).ToArray(),
            Batch = new([new(RefreshAction.Account, "Partial", Held: 1)
                { KeptOnly = true, TempCounts = new(false, 45, 0, 1) { Denied = 1, Protected = 1 } },
                new(RefreshAction.SystemTemp, "Partial")
                { KeptOnly = true, TempCounts = new(false, 665, 1, 2) { Denied = 2 } }])
        };
        model.AcceptLatest(result);
        var storeHint = WindowsRefreshViewModel.Text("DISM và SFC đạt · thử lại Store", "DISM and SFC passed · check Store");
        Assert.AreEqual(storeHint, model.Headline);
        var extra = model.DisplaySteps.Last();
        Assert.AreEqual("Partial", extra.State);
        StringAssert.Contains(extra.Description, "WSReset");
        StringAssert.Contains(extra.Description, WindowsRefreshViewModel.Text("3 mục/nhánh", "3 entries/branches"));
        Assert.IsFalse(model.CanRetry);
        model.AcceptLatest(result with { Followthrough = follow with { Tools = [new(WindowsRepairTask.ResetStoreCache, "Failed", 1)] } });
        Assert.AreEqual(WindowsRefreshViewModel.Text("Windows đạt · công cụ lỗi", "Windows passed · tool failed"), model.Headline);
        model.AcceptLatest(result with { BatchJournalFailed = true });
        Assert.AreNotEqual(storeHint, model.Headline);
        model.AcceptLatest(result with { Batch = new([new(RefreshAction.SystemTemp, "Blocked")]) });
        Assert.AreNotEqual(storeHint, model.Headline);
    }

    [TestMethod]
    public void RestoringInterruptedReceiptDoesNotShowRunningOrVerifiedSuccess()
    {
        using var model = new WindowsRefreshViewModel(() => null, (_, _) => Task.FromResult(Healthy()));
        var latest = Healthy();
        model.AcceptLatest(latest with { State = "Running", Steps = [new(0, "Completed", ""), new(1, "Running", ""), new(2, "Pending", ""), new(3, "Pending", "")] });
        Assert.AreEqual("Unverified", model.Steps[1].State);
        Assert.AreEqual("", model.Steps[2].Glyph);
        Assert.IsFalse(model.Headline.Contains("Sẵn sàng", StringComparison.Ordinal));
        Assert.AreEqual(WindowsRefreshViewModel.Text("Lượt trước chưa xác minh. Xem chi tiết trước khi chạy lại.", "The previous run is unverified. Review its details before running again."), model.Caption);
    }

    [TestMethod]
    public async Task RestartResultUsesVerificationRunnerAndKeepsReadOnlyResultMeaning()
    {
        var repairs = 0; var verifications = 0;
        using var model = new WindowsRefreshViewModel(() => null,
            (_, _) => { repairs++; return Task.FromResult(Healthy()); },
            (_, _) => { verifications++; return Task.FromResult(Healthy() with { VerificationOnly = true }); });
        model.AcceptLatest(Healthy() with { State = "RestartRequired", RestartRequired = true, RepairAttempted = true });
        Assert.AreEqual(WindowsRefreshViewModel.Text("Kiểm tra sau khởi động lại", "Check after restart"), model.ButtonLabel);
        await model.RunAsync();
        Assert.AreEqual(0, repairs); Assert.AreEqual(1, verifications);
        Assert.AreEqual(WindowsRefreshViewModel.Text("Kiểm tra lại đã đạt", "Verification passed"), model.Headline);
    }

    [TestMethod]
    public async Task RecoverySuggestionCannotRunTheRepairSequenceAgain()
    {
        var repairs = 0;
        using var model = new WindowsRefreshViewModel(() => null, (_, _) => { repairs++; return Task.FromResult(Healthy()); });
        model.AcceptLatest(Healthy() with { State = "Partial", RecoverySuggested = true });
        Assert.AreEqual(WindowsRefreshViewModel.Text("Xem phục hồi sâu", "Review deep recovery"), model.ButtonLabel);
        await model.RunAsync(); Assert.AreEqual(0, repairs);
        model.AcceptLatest(Healthy()); Assert.IsFalse(model.RecoverySuggested);
        Assert.AreEqual(WindowsRefreshViewModel.Text("Kiểm tra và bảo trì", "Check and maintain"), model.ButtonLabel);
    }

    [STATestMethod]
    public void DeepRecoveryReviewRequiresItsExplicitButtonAndPreservesResultOnDecline()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var opened = 0; var repairs = 0; string? blocked = null;
        var view = new WindowsRefreshView(() => blocked, (_, _) => { repairs++; return Task.FromResult(Healthy()); },
            recoveryOpen: () => { opened++; return Task.CompletedTask; });
        view.Model.AcceptLatest(Healthy() with { State = "Partial", RecoverySuggested = true });
        var size = new Size(900, 420); view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
        var headline = view.Model.Headline;
        view.ReviewRecovery(); view.UpdateLayout();
        Assert.AreEqual(Visibility.Visible, ((FrameworkElement)view.FindName("DetailsOverlay")).Visibility);
        Assert.IsTrue(WindowsRefreshView.RecoveryReviewText.Contains("Windows Update", StringComparison.Ordinal));
        ((Button)view.FindName("CloseDetailsButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.AreEqual(0, opened); Assert.AreEqual(0, repairs); Assert.AreEqual(headline, view.Model.Headline);
        view.ReviewRecovery(); view.UpdateLayout();
        var next = (Button)view.FindName("NextPage");
        for (var page = 0; next.IsEnabled && page < 100; page++) { next.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
        blocked = "Benchmark đang ghi";
        view.OpenReviewedRecoveryAsync().GetAwaiter().GetResult(); Assert.AreEqual(0, opened);
        blocked = null;
        view.OpenReviewedRecoveryAsync().GetAwaiter().GetResult(); Assert.AreEqual(1, opened); Assert.AreEqual(0, repairs);
        view.OpenReviewedRecoveryAsync().GetAwaiter().GetResult(); Assert.AreEqual(1, opened);
        view.Model.Dispose();
    }

    [STATestMethod]
    public void RecoveryRetryReturnsToFreshConsentWithoutRunningToolsOrOpeningSettings()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var repairs = 0; var opened = 0;
        var view = new WindowsRefreshView(() => null, (_, _) => { repairs++; return Task.FromResult(Healthy()); },
            recoveryOpen: () => { opened++; return Task.CompletedTask; });
        view.Model.AcceptLatest(Healthy() with { State = "Partial", RecoverySuggested = true });
        var oldGeneration = view.Model.Generation;
        var size = new Size(900, 420); view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
        view.ReviewRecovery(); view.UpdateLayout();
        ((Button)view.FindName("RecoveryRetryButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.AreEqual(0, repairs); Assert.AreEqual(0, opened);
        Assert.IsFalse(view.Model.RecoverySuggested); Assert.IsTrue(view.Model.Generation > oldGeneration);
        Assert.AreEqual(Visibility.Collapsed, ((FrameworkElement)view.FindName("DetailsOverlay")).Visibility);
        Assert.AreEqual(WindowsRefreshViewModel.Text("Kiểm tra và bảo trì", "Check and maintain"), view.Model.ButtonLabel);
        Assert.IsTrue(view.Model.Steps.All(row => row.State == "Waiting")); Assert.AreEqual("", view.Model.Details);
        view.Model.RunAsync().GetAwaiter().GetResult();
        Assert.AreEqual(1, repairs); Assert.AreEqual(0, opened); view.Model.Dispose();
    }

    [STATestMethod]
    public void FollowupRequiresACompletedResultAndFreshAdmissionAndDoesNotRunRepair()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var repairs = 0; var navigations = 0; string? blocker = null;
        var view = new WindowsRefreshView(() => blocker, (_, _) => { repairs++; return Task.FromResult(Healthy()); }, followup: () => navigations++);
        view.Model.AcceptLatest(Healthy());
        ((Button)view.FindName("DetailsButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        blocker = "Benchmark đang ghi";
        ((Button)view.FindName("FollowupButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.AreEqual(0, navigations);
        blocker = null;
        ((Button)view.FindName("FollowupButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.AreEqual(1, navigations); Assert.AreEqual(0, repairs);
        view.Model.AcceptLatest(Healthy() with { State = "Failed" });
        ((Button)view.FindName("FollowupButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.AreEqual(1, navigations); view.Model.Dispose();
    }

    [STATestMethod]
    public void MaintenanceOutcomesFitBothLanguagesWithoutChangingTheOneButtonFrame()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language;
        try
        {
            foreach (var selectedLanguage in Languages)
            {
                UiText.SetLanguage(selectedLanguage);
                var supplied = Healthy();
                var view = new WindowsRefreshView(() => null, (_, _) => Task.FromResult(supplied));
                foreach (var maintenance in new[] { new RefreshMaintenance("NotNeeded", "No cleanup recommended", false), new("Verified", "Cleanup verified", true), new("Unverified", "Cleanup not verified", true) })
                {
                    supplied = Healthy() with { State = maintenance.State == "Unverified" ? "Partial" : "Completed", Maintenance = maintenance };
                    view.Model.RunAsync().GetAwaiter().GetResult();
                    foreach (var size in RefreshViewports)
                    {
                        view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                        foreach (var name in MaintenanceControlNames)
                        {
                            var element = (FrameworkElement)view.FindName(name);
                            var bounds = element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
                            Assert.IsTrue(bounds.Left >= -.5 && bounds.Top >= -.5 && bounds.Right <= size.Width + .5 && bounds.Bottom <= size.Height + .5,
                                $"{selectedLanguage} maintenance {maintenance.State} {name} does not fit {size}: {bounds}");
                        }
                    }
                }
                view.Model.Dispose();
            }
        }
        finally { UiText.SetLanguage(language); }
    }

    [STATestMethod]
    public void DetailsToolsLinkIsAvailableBeforeAnyRunAndRechecksAdmission()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var tools = 0; var runs = 0; string? blocker = null;
        var view = new WindowsRefreshView(() => blocker, (_, _) => { runs++; return Task.FromResult(Healthy()); }, toolsOpen: () => tools++);
        var size = new Size(500, 250); view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
        Assert.AreEqual(Visibility.Visible, ((Button)view.FindName("DetailsButton")).Visibility);
        ((Button)view.FindName("DetailsButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.AreEqual(Visibility.Visible, ((Button)view.FindName("ManualToolsButton")).Visibility);
        blocker = "Benchmark đang ghi";
        ((Button)view.FindName("ManualToolsButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.AreEqual(0, tools);
        blocker = null;
        ((Button)view.FindName("ManualToolsButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.AreEqual(1, tools); Assert.AreEqual(0, runs); view.Model.Dispose();
    }

    [TestMethod]
    public async Task SelectedSourceNeedsFreshAdmissionAndUsesOnlyItsExplicitRunner()
    {
        var normal = 0; var selected = 0; string? blocked = null;
        var choice = new RepairSourceChoice(@"R:\sources\install.wim", 6);
        using var model = new WindowsRefreshViewModel(() => blocked, (_, _) => { normal++; return Task.FromResult(Healthy()); },
            sourceRunner: (source, _, _) => { Assert.AreEqual(choice, source); selected++; return Task.FromResult(Healthy()); });
        await model.RunSourceAsync(choice); Assert.AreEqual(0, selected);
        model.AcceptLatest(Healthy() with { State = "Failed", RecoverySuggested = true });
        blocked = "Benchmark đang ghi"; await model.RunSourceAsync(choice); Assert.AreEqual(0, selected);
        blocked = null; await model.RunSourceAsync(choice);
        Assert.AreEqual(1, selected); Assert.AreEqual(0, normal); Assert.IsFalse(model.CanChooseSource);
    }

    [STATestMethod]
    public void SourceSelectionFitsBothLanguagesAndDecliningStartsNothing()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var language = UiText.Instance.Language; var calls = 0;
        try
        {
            foreach (var selectedLanguage in Languages)
            {
                UiText.SetLanguage(selectedLanguage);
                var view = new WindowsRefreshView(() => null, (_, _) => { calls++; return Task.FromResult(Healthy()); },
                    sourceRunner: (_, _, _) => { calls++; return Task.FromResult(Healthy()); });
                view.Model.AcceptLatest(Healthy() with { State = "Failed", RecoverySuggested = true });
                foreach (var size in RefreshViewports)
                {
                    view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                    ((Button)view.FindName("DetailsButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    ((Button)view.FindName("ChooseSourceButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                    foreach (var name in SourceControlNames)
                    {
                        var element = (FrameworkElement)view.FindName(name);
                        var bounds = element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
                        Assert.IsTrue(bounds.Left >= -.5 && bounds.Top >= -.5 && bounds.Right <= size.Width + .5 && bounds.Bottom <= size.Height + .5,
                            $"{selectedLanguage} source {name} does not fit {size}: {bounds}");
                    }
                    Assert.IsFalse(((Button)view.FindName("SourceRun")).IsEnabled);
                    ((Button)view.FindName("SourceBack")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Assert.IsTrue(view.Model.RecoverySuggested);
                }
                view.Model.Dispose();
            }
        }
        finally { UiText.SetLanguage(language); }
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public async Task ResultContextIsClearedBetweenRunsAndRendersInTheCurrentLanguage()
    {
        var context = "CPU trước 20%; sau 10%. Chưa kết luận cải thiện.";
        using var model = new WindowsRefreshViewModel(() => null, (_, _) => Task.FromResult(Healthy()), contextDetails: () => context);
        await model.RunAsync(); Assert.IsTrue(model.Details.Contains(context, StringComparison.Ordinal));
        context = "Before CPU 20%; after 10%. Improvement not established.";
        Assert.IsTrue(model.Details.Contains(context, StringComparison.Ordinal));
        model.AcceptLatest(Healthy()); Assert.IsFalse(model.Details.Contains(context, StringComparison.Ordinal));
    }

    [STATestMethod]
    public void DeepRecoveryReviewAndItsActionsFitBothLanguagesWithoutLaunchingAnything()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var previousLanguage = UiText.Instance.Language; var calls = 0;
        try
        {
            foreach (var language in Languages)
            {
                UiText.SetLanguage(language);
                var view = new WindowsRefreshView(() => null, (_, _) => { calls++; return Task.FromResult(Healthy()); },
                    recoveryOpen: () => { calls++; return Task.CompletedTask; });
                try
                {
                    view.Model.AcceptLatest(Healthy() with { State = "Partial", RecoverySuggested = true });
                    foreach (var size in RefreshViewports)
                    {
                        view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                        view.ReviewRecovery();
                        view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                        foreach (var name in RecoveryControlNames)
                        {
                            var element = (FrameworkElement)view.FindName(name);
                            var bounds = element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
                            Assert.IsTrue(bounds.Left >= -.5 && bounds.Top >= -.5 && bounds.Right <= size.Width + .5 && bounds.Bottom <= size.Height + .5,
                                $"{language} recovery {name} does not fit {size}: {bounds}");
                        }
                        var retry = (FrameworkElement)view.FindName("RecoveryRetryButton");
                        var open = (FrameworkElement)view.FindName("OpenRecoveryButton");
                        var retryBounds = retry.TransformToAncestor(view).TransformBounds(new Rect(retry.RenderSize));
                        var openBounds = open.TransformToAncestor(view).TransformBounds(new Rect(open.RenderSize));
                        Assert.IsTrue(retryBounds.Right <= openBounds.Left + .5, "Recovery choices must have separate targets.");
                        var text = (TextBlock)view.FindName("DetailText");
                        Assert.IsTrue(text.ActualHeight >= 20, "The paged review needs at least one readable line.");
                        Assert.IsFalse(string.IsNullOrWhiteSpace(text.Text));
                    }
                }
                finally { view.Model.Dispose(); }
            }
            Assert.AreEqual(0, calls);
        }
        finally { UiText.SetLanguage(previousLanguage); }
    }

    [TestMethod]
    public void BeforeAfterDescriptionsDistinguishInitialHealthFromVerifiedRepair()
    {
        var row = new WindowsRefreshStep(1);
        row.Update("Completed", "Component store passed initial scan.", WindowsRepairTask.ScanHealth);
        Assert.AreEqual(WindowsRefreshViewModel.Text("Toàn vẹn ngay từ lần quét đầu", "Passed the initial scan"), row.Description);
        row.Update("Completed", "Corrupt component store repaired and verified.", WindowsRepairTask.ScanHealth);
        Assert.AreEqual(WindowsRefreshViewModel.Text("Có lỗi → Đã sửa và xác minh", "Corrupted → Repaired and verified"), row.Description);
    }

    [TestMethod]
    public void StandaloneRefreshFitsNormalAndCompactViewportWithoutStartingAnyTools()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var calls = 0;
                var view = new WindowsRefreshView(() => null, (_, _) => { calls++; return Task.FromResult(Healthy()); });
                foreach (var size in RefreshViewports)
                {
                    view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                    view.Model.AcceptLatest(Healthy());
                    view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                    foreach (var name in ControlNames)
                    {
                        var element = (FrameworkElement)view.FindName(name);
                        var bounds = element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
                        Assert.IsTrue(bounds.Left >= -.5 && bounds.Top >= -.5 && bounds.Right <= size.Width + .5 && bounds.Bottom <= size.Height + .5, $"{name} does not fit {size}: {bounds}");
                    }
                    Assert.HasCount(size.Height < 330 ? 2 : 4, ((ItemsControl)view.FindName("StepList")).Items);
                    var list = (ItemsControl)view.FindName("StepList");
                    var foundDescription = false;
                    var pending = new Stack<System.Windows.DependencyObject>(); pending.Push(list);
                    while (pending.TryPop(out var element))
                    {
                        if (element is TextBlock text && text.Text == view.Model.Steps[1].Description)
                        { Assert.AreEqual("#FFB3C3D9", text.Foreground.ToString(System.Globalization.CultureInfo.InvariantCulture)); foundDescription = true; }
                        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(element); index++)
                        { pending.Push(System.Windows.Media.VisualTreeHelper.GetChild(element, index)); }
                    }
                    Assert.IsTrue(foundDescription, "The component-store result must be visible.");
                }
                Assert.AreEqual(0, calls); Assert.IsFalse(view.IsBusy); view.Model.Dispose();
                var output = Environment.GetEnvironmentVariable("NEXALYT_REFRESH_PREVIEW_DIR");
                if (!string.IsNullOrWhiteSpace(output))
                {
                    Directory.CreateDirectory(output);
                    var originalLanguage = UiText.Instance.Language;
                    try
                    {
                        foreach (var language in Languages)
                        {
                            UiText.SetLanguage(language);
                            var preview = new WindowsRefreshView(() => null, (_, _) => Task.FromResult(Healthy()));
                            preview.Model.RefreshLanguage();
                            var size = new Size(900, 420);
                            void Capture(string state)
                            {
                                preview.Measure(size); preview.Arrange(new Rect(size)); preview.UpdateLayout();
                                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                                bitmap.Render(preview);
                                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                                using var stream = new FileStream(Path.Combine(output, language + "-" + state + ".png"), FileMode.Create, FileAccess.Write);
                                encoder.Save(stream);
                            }
                            Capture("ready");
                            preview.Model.AcceptLatest(Healthy() with { RepairAttempted = true, Steps =
                            [new(0, "Completed", "Authorized fixed Windows integrity check and conditional repair."), new(1, "Completed", "Component store passed initial scan."),
                             new(2, "Completed", "Corrupt protected files repaired and verified.", WindowsRepairTask.RepairFiles), new(3, "Completed", "Protected files passed verification after repair.", WindowsRepairTask.VerifyFiles)] });
                            Capture("repaired"); size = new(640, 340); Capture("compact"); preview.Model.Dispose();
                        }
                    }
                    finally { UiText.SetLanguage(originalLanguage); }
                }
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(15))); Assert.IsNull(failure, failure?.ToString());
    }
}

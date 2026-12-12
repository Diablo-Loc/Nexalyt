using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class WindowsRefreshIntegrationTests
{
    private sealed class IgnoreProgress : IProgress<RefreshProgress>
    {
        public void Report(RefreshProgress value) { }
    }

    private static RefreshResult Result() => new(Guid.NewGuid(), "Partial", false, true,
        Enumerable.Range(0, 4).Select(index => new RefreshProgress(index, "Skipped", "Owned supplied result")).ToArray());

    [TestMethod]
    public async Task OptionalContextFailureCannotBlockOrReplaceTheRealRepairResult()
    {
        using var model = new MaintenanceViewModel();
        var contextReads = 0;
        model.ReadRefreshContext = () => { contextReads++; throw new InvalidOperationException("Owned supplied context unavailable"); };
        var expected = Result();
        var actual = await model.RunWindowsRefreshCoreAsync(new IgnoreProgress(),
            (_, _) => Task.FromResult(expected), () => Task.CompletedTask, CancellationToken.None);
        Assert.AreSame(expected, actual);
        Assert.AreEqual(2, contextReads);
        Assert.IsFalse(model.IsWorking);
        Assert.IsTrue(model.CanManage);
        StringAssert.Contains(model.RefreshContextReport, UiText.Instance.Language == "en" ? "could not be read" : "Chưa đọc được");
    }

    [TestMethod]
    public async Task RefreshExcludesOtherMaintenanceAndCloseCancellationWaitsForCurrentToolToDrain()
    {
        using var model = new MaintenanceViewModel();
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var drain = new TaskCompletionSource<RefreshResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reloads = 0;
        var progress = new IgnoreProgress();
        Task<RefreshResult> Run(IProgress<RefreshProgress> _, CancellationToken token)
        {
            started.SetResult(token);
            return drain.Task;
        }
        var active = model.RunWindowsRefreshCoreAsync(progress, Run,
            () => { reloads++; return Task.CompletedTask; }, CancellationToken.None);
        var token = await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.IsTrue(model.IsWorking);
        Assert.IsTrue(model.WindowsRefreshRunning);
        Assert.IsFalse(model.CanManage);
        Assert.IsFalse(model.CanScan);
        Assert.IsTrue(model.CanCancel);
        var unexpectedRuns = 0;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => model.RunWindowsRefreshCoreAsync(progress,
            (_, _) => { unexpectedRuns++; return Task.FromResult(Result()); }, () => Task.CompletedTask, CancellationToken.None));
        Assert.AreEqual(0, unexpectedRuns);

        var idle = model.WaitForIdleAsync(CancellationToken.None);
        model.CancelScan();
        Assert.IsTrue(token.IsCancellationRequested);
        Assert.IsFalse(model.CanCancel);
        Assert.IsFalse(active.IsCompleted, "Cancellation must not pretend the current Windows tool has exited.");
        Assert.IsFalse(idle.IsCompleted);
        drain.SetResult(Result());
        await active.WaitAsync(TimeSpan.FromSeconds(3));
        await idle.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.AreEqual(1, reloads);
        Assert.IsFalse(model.IsWorking);
        Assert.IsFalse(model.WindowsRefreshRunning);
        Assert.IsTrue(model.CanManage);
    }

    [TestMethod]
    public async Task ClosingCancelsTheRunButWaitsForTheActiveToolBeforeFinishing()
    {
        using var model = new MaintenanceViewModel();
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var drain = new TaskCompletionSource<RefreshResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var active = model.RunWindowsRefreshCoreAsync(new IgnoreProgress(),
            (_, token) => { started.SetResult(token); return drain.Task; }, () => Task.CompletedTask, CancellationToken.None);
        var token = await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var closing = model.StopForCloseAsync();
        Assert.IsTrue(token.IsCancellationRequested);
        Assert.IsFalse(closing.IsCompleted, "Closing must preserve ownership while the active tool drains.");
        Assert.IsTrue(model.IsWorking);
        drain.SetResult(Result());
        await Task.WhenAll(active, closing).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.IsFalse(model.IsWorking);
        Assert.IsFalse(model.WindowsRefreshRunning);
        Assert.IsFalse(model.CanManage, "A close request must not reopen mutation admission after the lifetime ended.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FailedRefreshOrHistoryReadReleasesTheMaintenanceState(bool historyFailure)
    {
        using var model = new MaintenanceViewModel();
        var calls = 0;
        Task<RefreshResult> Run(IProgress<RefreshProgress> _, CancellationToken token)
        {
            calls++;
            return historyFailure ? Task.FromResult(Result()) : Task.FromException<RefreshResult>(new IOException("Owned supplied tool failure"));
        }
        await Assert.ThrowsExactlyAsync<IOException>(() => model.RunWindowsRefreshCoreAsync(new IgnoreProgress(), Run,
            () => Task.FromException(new IOException("Owned supplied history failure")), CancellationToken.None));
        Assert.AreEqual(1, calls);
        Assert.IsFalse(model.WindowsRefreshRunning);
        Assert.IsFalse(model.IsWorking);
        Assert.IsFalse(model.CanCancel);
        Assert.IsTrue(model.CanManage);
        await model.WaitForIdleAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(3));
    }
}

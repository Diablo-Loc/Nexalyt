using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class GamingCaptureFaultTests
{
    private static TaskCompletionSource Pending() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [TestMethod]
    public async Task StopOrExitDuringRelayHandshakeDrainsPendingConnectionsBeforeReturning()
    {
        using var setup = new CancellationTokenSource();
        var connection = Task.Delay(Timeout.InfiniteTimeSpan, setup.Token);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            GamingCapture.WaitForRelayAsync(Pending().Task, connection, Task.CompletedTask, setup));
        Assert.IsTrue(connection.IsCanceled);
        using var race = new CancellationTokenSource();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            GamingCapture.WaitForRelayAsync(Pending().Task, Task.CompletedTask, Task.CompletedTask, race));
        using var lost = new CancellationTokenSource();
        await Assert.ThrowsAsync<IOException>(() =>
            GamingCapture.WaitForRelayAsync(Task.CompletedTask, Task.Delay(Timeout.InfiniteTimeSpan, lost.Token), Pending().Task, lost));
        Assert.IsTrue(lost.IsCancellationRequested);
    }

    [TestMethod]
    public async Task LateExitRemainsAnUnconfirmedShutdownInsteadOfEscapingTheUi()
    {
        var exit = Pending();
        var timeout = await Assert.ThrowsExactlyAsync<IOException>(() =>
            GamingCapture.ConfirmCaptureEndAsync(exit.Task, TimeSpan.Zero, CancellationToken.None));
        StringAssert.StartsWith(timeout.Message, "Chưa xác nhận");
        Assert.IsInstanceOfType<TimeoutException>(timeout.InnerException);
        exit.SetResult();
        await GamingCapture.ConfirmCaptureEndAsync(exit.Task, TimeSpan.Zero, CancellationToken.None);
    }

    [TestMethod]
    public async Task SuccessfulDiagnosticsEndLeavesManualCaptureRunningUntilStop()
    {
        var stop = Pending();
        var signal = GamingCapture.WaitForCaptureSignalAsync(Pending().Task, Pending().Task, Task.CompletedTask, stop.Task, CancellationToken.None);
        Assert.IsFalse(signal.IsCompleted);
        stop.SetResult();
        Assert.AreSame(stop.Task, await signal.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [TestMethod]
    public async Task EitherReaderFailureSignalsShutdownAndPreservesTheOriginalError()
    {
        foreach (var diagnostics in new[] { false, true })
        {
            var failure = new IOException("owned input");
            var fault = Task.FromException(failure);
            var read = diagnostics ? Pending().Task : fault;
            var stderr = diagnostics ? fault : Pending().Task;
            var signal = GamingCapture.WaitForCaptureSignalAsync(Pending().Task, read, stderr, Pending().Task, CancellationToken.None);
            Assert.AreSame(fault, await signal.WaitAsync(TimeSpan.FromSeconds(2)));
            var actual = await Assert.ThrowsExactlyAsync<IOException>(() =>
                GamingCapture.ConfirmCaptureEndAsync(fault, TimeSpan.Zero, CancellationToken.None));
            Assert.AreSame(failure, actual);
        }
    }

    [TestMethod]
    public async Task DeadlineInterruptsPendingReadersEvenWhenDiagnosticsAlreadyEnded()
    {
        using var deadline = new CancellationTokenSource();
        var signal = GamingCapture.WaitForCaptureSignalAsync(Pending().Task, Pending().Task, Task.CompletedTask, Pending().Task, deadline.Token);
        await deadline.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => signal.WaitAsync(TimeSpan.FromSeconds(2)));
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            GamingCapture.ConfirmCaptureEndAsync(Pending().Task, TimeSpan.FromSeconds(2), deadline.Token));
    }
}

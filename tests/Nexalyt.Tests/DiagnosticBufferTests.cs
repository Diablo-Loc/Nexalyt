using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class DiagnosticBufferTests
{
    [TestMethod]
    public void OptInAndDisableNeverRetainPrivateInputOrInventMissingExit()
    {
        var clock = new Clock(); var buffer = new DiagnosticBuffer(clock);
        var inactive = buffer.Report;
        var details = DiagnosticBuffer.DescribeReadFailure(("private-stage", "private-cause", double.NaN, null));
        Assert.AreEqual("readStage=Unknown; cause=Unknown; readMs=N/A; nativeError=N/A", details);
        Assert.AreSame(inactive, buffer.Report); Assert.IsFalse(buffer.Enabled); Assert.AreEqual(0, buffer.Count);
        Assert.IsFalse(buffer.Add(DiagnosticEvent.Fault, DashboardState.Faulted, "private-secret"));
        Assert.AreEqual(0, buffer.Count);
        buffer.SetEnabled(true, DashboardState.Ready);
        buffer.Add(DiagnosticEvent.Fault, DashboardState.Faulted, "private-secret\nC:/Users/private-name",
            failure: ("private-stage", "private-cause", double.NaN, null));
        StringAssert.Contains(buffer.Report, "reason=Unknown");
        StringAssert.Contains(buffer.Report, "workerExit=N/A");
        StringAssert.Contains(buffer.Report, "readStage=Unknown; cause=Unknown; readMs=N/A");
        Assert.IsFalse(buffer.Report.Contains("private-", StringComparison.Ordinal));
        buffer.SetEnabled(false);
        Assert.AreEqual(0, buffer.Count);
        Assert.IsFalse(buffer.Report.Contains("Fault;", StringComparison.Ordinal));
    }

    [TestMethod]
    public void OverflowAndExactAgeBoundaryKeepTheReportBounded()
    {
        var clock = new Clock(); var buffer = new DiagnosticBuffer(clock); buffer.SetEnabled(true);
        for (var i = 0; i < 1000; i++) { buffer.Add(DiagnosticEvent.Stopped, DashboardState.Stopped, exitCode: i); }
        Assert.AreEqual(32, buffer.Count);
        Assert.IsTrue(Encoding.UTF8.GetByteCount(buffer.Report) <= DiagnosticBuffer.MaximumReportBytes);
        StringAssert.Contains(buffer.Report, "workerExit=999");
        Assert.IsFalse(buffer.Report.Contains("workerExit=0\r", StringComparison.Ordinal));
        clock.Ticks = 299999; Assert.IsFalse(buffer.Expire()); Assert.AreEqual(32, buffer.Count);
        clock.Ticks = 300000; Assert.IsTrue(buffer.Expire()); Assert.AreEqual(0, buffer.Count);
        Assert.IsFalse(buffer.Report.Contains("workerExit=999", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ResourcesAreThrottledAndContainOnlyOwnProcessNumbersWithCoverage()
    {
        var clock = new Clock(); var buffer = new DiagnosticBuffer(clock); buffer.SetEnabled(true);
        var ui = new DevelopmentLab.ProcessResources(1, 2 * 1048576, 1048576, 10, 100, 200, 1, 0, 0);
        var point = new DevelopmentLab.ResourcePoint(0, ui, ui, null, null);
        Assert.IsTrue(buffer.Resources(point)); var count = buffer.Count;
        clock.Ticks = 29999; Assert.IsFalse(buffer.Resources(point)); Assert.AreEqual(count, buffer.Count);
        clock.Ticks = 30000; Assert.IsTrue(buffer.Resources(point)); Assert.AreEqual(count + 1, buffer.Count);
        StringAssert.Contains(buffer.Report, "uiPrivateMiB=1");
        StringAssert.Contains(buffer.Report, "workerResidentMiB=2");
        StringAssert.Contains(buffer.Report, "workerCpuMs=1");
        StringAssert.Contains(buffer.Report, "dispatchMs=N/A");
        StringAssert.Contains(buffer.Report, "intervalCpuPct=N/A");
        StringAssert.Contains(buffer.Report, "CPU excludes unobserved worker tail");
        Assert.AreEqual(1, buffer.Report.Split("WorkerObserved;").Length - 1);
        Assert.IsTrue(Encoding.UTF8.GetByteCount(buffer.Report) <= 16384);
    }

    [TestMethod]
    public void ClockResetOrFrequencyChangeDiscardsIncomparableHistory()
    {
        var clock = new Clock { Ticks = 1000 }; var buffer = new DiagnosticBuffer(clock); buffer.SetEnabled(true);
        buffer.Add(DiagnosticEvent.SafetyStop, DashboardState.Stopped, "CpuBudgetExceeded");
        clock.Ticks = 10; Assert.IsTrue(buffer.Expire());
        StringAssert.Contains(buffer.Report, "ClockChanged");
        Assert.IsFalse(buffer.Report.Contains("CpuBudgetExceeded", StringComparison.Ordinal));
        clock.Frequency = 2000; Assert.IsTrue(buffer.Expire()); Assert.AreEqual(1, buffer.Count);
        clock.Frequency = 0; Assert.IsTrue(buffer.Expire());
        Assert.IsTrue(Encoding.UTF8.GetByteCount(buffer.Report) <= 16384);
    }

    [TestMethod]
    public void FaultDetailsAreAllowlistedAndExtremeNumbersCannotGrowOutput()
    {
        var clock = new Clock(); var buffer = new DiagnosticBuffer(clock); buffer.SetEnabled(true);
        buffer.Add(DiagnosticEvent.Fault, DashboardState.Faulted, "CollectorReadTimedOut", true, -1,
            ("StartupHandshake", "DeadlineExceeded", double.MaxValue, int.MaxValue));
        StringAssert.Contains(buffer.Report, "readStage=StartupHandshake; cause=DeadlineExceeded");
        StringAssert.Contains(buffer.Report, "cleanupPending=True; workerExit=-1");
        Assert.IsFalse(buffer.Report.Contains("EntryOmitted", StringComparison.Ordinal));
        Assert.IsTrue(Encoding.UTF8.GetByteCount(buffer.Report) <= 16384);
    }

    [TestMethod]
    public async Task DiagnosticObserverFailureDisablesDiagnosticsWithoutPreventingShutdown()
    {
        await using var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        model.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(MainViewModel.DiagnosticsText)) { throw new InvalidOperationException("private-observer-error"); } };
        model.DiagnosticsEnabled = true;
        Assert.IsFalse(model.DiagnosticsEnabled);
        await model.StopAsync();
        Assert.AreEqual(DashboardState.Stopped, model.State);
        Assert.IsFalse(model.DiagnosticsText.Contains("private-observer-error", StringComparison.Ordinal));
    }

    private sealed class Clock : TimeProvider
    {
        public long Ticks { get; set; }
        public long Frequency { get; set; } = 1000;
        public override long TimestampFrequency => Frequency;
        public override long GetTimestamp() => Ticks;
    }
}

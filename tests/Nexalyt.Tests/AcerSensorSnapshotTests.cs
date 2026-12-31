using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class AcerSensorSnapshotTests
{
    [TestMethod]
    public void BoardFailureNeedsNewVisitConfirmedExitAndFullCooldown()
    {
        var visit = new MainWindow.BoardVisit();
        var exited = Task.FromResult(true);
        var ready = TimeSpan.FromSeconds(10);
        Assert.IsTrue(visit.CanStart(true, null, null));
        visit.Fail("Unavailable");
        Assert.IsFalse(visit.CanStart(true, exited, TimeSpan.FromHours(1)));
        Assert.AreEqual("Unavailable", visit.Failure);
        Assert.IsFalse(visit.CanStart(false, exited, ready));
        Assert.IsNull(visit.Failure);
        Assert.IsFalse(visit.CanStart(true, new TaskCompletionSource<bool>().Task, ready));
        Assert.IsFalse(visit.CanStart(true, Task.FromCanceled<bool>(new CancellationToken(true)), ready));
        Assert.IsFalse(visit.CanStart(true, Task.FromResult(false), ready));
        Assert.IsFalse(visit.CanStart(true, exited, null));
        Assert.IsFalse(visit.CanStart(true, exited, ready - TimeSpan.FromTicks(1)));
        Assert.IsTrue(visit.CanStart(true, exited, ready));
    }

    [TestMethod]
    public void AutomaticReadNeedsVisibleIdleLiveAndMonotonicBoundedFrames()
    {
        Assert.IsTrue(MainWindow.BoardVisible(true, true, false, false));
        Assert.IsFalse(MainWindow.BoardVisible(false, true, false, false));
        Assert.IsFalse(MainWindow.BoardVisible(true, false, false, false));
        Assert.IsFalse(MainWindow.BoardVisible(true, true, true, false));
        Assert.IsFalse(MainWindow.BoardVisible(true, true, false, true));
        var packet = new AcerSensorSnapshot.Packet(3, 10, 30, 1 << 20, null);
        bool Valid(AcerSensorSnapshot.Packet row) => AcerSensorSnapshot.ValidPacket(row, 3, 8, 25, 11);
        Assert.IsTrue(Valid(packet));
        Assert.IsFalse(Valid(packet with { Sequence = 2 }));
        Assert.IsFalse(Valid(packet with { SourceQpc = 12 }));
        Assert.IsFalse(Valid(packet with { SourceQpc = 8 }));
        Assert.IsFalse(Valid(packet with { CpuMs = 24 }));
        Assert.IsFalse(Valid(packet with { PrivateBytes = 97 << 20 }));
    }

    [TestMethod]
    public void ValidSnapshotPreservesZeroRpmAndUnsupportedChannels()
    {
        var snapshot = AcerSensorSnapshot.Validate(new("Complete",
        [
            new("Capabilities", null, 0x06),
            new("ExternalTemperature2", "Measured", 53),
            new("CpuFan", "Measured", 0),
            new("GpuFan", "Unsupported", null),
        ]));
        Assert.AreEqual<int?>(53, snapshot.ExternalTemperature);
        Assert.AreEqual<int?>(0, snapshot.CpuFan);
        Assert.IsNull(snapshot.GpuFan);
    }

    [TestMethod]
    public void RejectsFanValueWhenFirmwareDoesNotAdvertiseTheChannel()
    {
        Assert.ThrowsExactly<System.IO.IOException>(() => AcerSensorSnapshot.Validate(new("Complete",
        [
            new("Capabilities", null, 0x06),
            new("ExternalTemperature2", "Measured", 53),
            new("CpuFan", "Measured", 1729),
            new("GpuFan", "Measured", 1774),
        ])));
    }

    [TestMethod]
    [DataRow(0x239u, 57, "Measured")]
    [DataRow(0x039u, null, "Invalid")]
    [DataRow(0xFFFFFFFFu, null, "Invalid")]
    public void PchRequiresValidRegisterAndDoesNotReplaceAcerTemperature(uint last, int? expected, string status)
    {
        var snapshot = AcerSensorSnapshot.Validate(new("Complete",
        [
            new("Capabilities", null, 0x26),
            new("ExternalTemperature2", "Measured", 49),
            new("CpuFan", "Measured", 1800),
            new("GpuFan", "Measured", 1850),
        ], "Read", [0x238, 0x238, last]));

        Assert.AreEqual<int?>(49, snapshot.ExternalTemperature);
        Assert.AreEqual(expected, snapshot.PchTemperature);
        Assert.AreEqual(status, snapshot.PchStatus);
    }
}

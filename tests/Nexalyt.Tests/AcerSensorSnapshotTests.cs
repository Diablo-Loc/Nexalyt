extern alias SensorTrial;

using Reader = SensorTrial::Nexalyt.SensorHost.AcerBoardReader;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class AcerSensorSnapshotTests
{
    [TestMethod]
    public void VerifiedBoardOnlyAndNoFixedWindowsDrive()
    {
        Assert.IsTrue(Reader.CompatibleMachine("Acer", "Predator PHN16-71"));
        Assert.IsTrue(Reader.CompatibleMachine("ACER", " PHN16-71 "));
        Assert.IsFalse(Reader.CompatibleMachine("Acer", "PHN16-72"));
        Assert.IsFalse(Reader.CompatibleMachine("AcerX", "PHN16-71"));
        Assert.IsFalse(Reader.CompatibleMachine(null, null));
        Assert.IsTrue(Reader.IdentityMatches([2, 0x7A0C8086, 0x1F00, 0xFE000000, 0x2000]));
        Assert.IsFalse(Reader.IdentityMatches([1, 0x7A0C8086, 0x1F00, 0xFE000000, 0x2000]));
        Assert.IsFalse(Reader.IdentityMatches([2, 0x7A0D8086, 0x1F00, 0xFE000000, 0x2000]));
        const string system = @"E:\Win\system32";
        const string driver = system + @"\DriverStore\FileRepository\pawnio.inf_amd64_abcdef0123456789\PawnIO.sys";
        Assert.IsTrue(Reader.TrustedDriverLocation(driver, system));
        Assert.IsFalse(Reader.TrustedDriverLocation(driver, @"C:\Windows\system32"));
        Assert.IsFalse(Reader.TrustedDriverLocation(driver + ".bak", system));
        Assert.IsFalse(Reader.TrustedDriverLocation(driver.Replace("pawnio.inf", "unrelated.inf", StringComparison.Ordinal), system));
    }

    [TestMethod]
    public void PchTransientErrorRecoversWithoutRestartAndBlocksRepeatedFailures()
    {
        var channel = new Reader.PchChannel();
        var attempts = 0;
        uint[] Fail() { attempts++; throw new System.IO.IOException(); }
        Assert.AreEqual("Unavailable", channel.Sample(TimeSpan.Zero, Fail).Status);
        Assert.IsNull(channel.Sample(TimeSpan.FromSeconds(9), Fail).Values);
        Assert.AreEqual(1, attempts);
        Assert.AreEqual("Read", channel.Sample(TimeSpan.FromSeconds(10), () => [0x239, 0x239, 0x239]).Status);
        foreach (var second in new[] { 20, 30, 40, 50, 60, 70, 120 })
        {
            Assert.IsNull(channel.Sample(TimeSpan.FromSeconds(second), Fail).Values);
        }
        Assert.AreEqual(4, attempts);
    }

    [TestMethod]
    public void PchTrustRejectionIsStickyAndDoesNotDropFirmware()
    {
        var channel = new Reader.PchChannel();
        var result = channel.Sample(TimeSpan.Zero, () => throw new System.IO.InvalidDataException());
        Assert.AreEqual("Unverified", result.Status);
        Assert.IsNull(channel.Sample(TimeSpan.FromMinutes(5), () => [0x239, 0x239, 0x239]).Values);
        var snapshot = AcerSensorSnapshot.Validate(new("Complete",
        [
            new("Capabilities", null, 0x26),
            new("ExternalTemperature2", "Measured", 48),
            new("CpuFan", "Unavailable", null),
            new("GpuFan", "Measured", 0),
        ], result.Status, result.Values));
        Assert.IsNull(snapshot.PchTemperature);
        Assert.AreEqual<int?>(48, snapshot.ExternalTemperature);
        Assert.IsNull(snapshot.CpuFan);
        Assert.AreEqual<int?>(0, snapshot.GpuFan);
    }

    [TestMethod]
    public void BoardRecoversOnceOnlyAfterValidReadAndConfirmedExit()
    {
        var visit = new MainWindow.BoardVisit();
        var stopped = new System.IO.IOException("SensorHelperStopped");
        Assert.IsFalse(visit.RecoverOnce(false, stopped));
        foreach (var reason in new[] { "SensorHelperExit5", "SensorHelperExit6", "AcerFrameInvalid", "SensorHelperExitUnconfirmed", "SensorHelperForcedExit" })
        {
            Assert.IsFalse(visit.RecoverOnce(true, new System.IO.IOException(reason)));
        }
        Assert.IsTrue(visit.RecoverOnce(true, stopped));
        Assert.IsFalse(visit.CanStart(true, Task.FromResult(true), TimeSpan.FromSeconds(9)));
        Assert.IsFalse(visit.CanStart(true, Task.FromResult(false), TimeSpan.FromSeconds(10)));
        Assert.IsTrue(visit.CanStart(true, Task.FromResult(true), TimeSpan.FromSeconds(10)));
        Assert.IsFalse(visit.RecoverOnce(true, stopped));
        Assert.IsFalse(visit.CanStart(false, null, null));
        Assert.IsTrue(visit.RecoverOnce(true, stopped));
    }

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

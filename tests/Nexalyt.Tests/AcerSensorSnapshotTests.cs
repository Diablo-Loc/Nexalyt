using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class AcerSensorSnapshotTests
{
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

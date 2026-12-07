using System.Buffers.Binary;
using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class ApplicationIconTests
{
    private static byte[] OwnedIcon() => File.ReadAllBytes(Path.Combine(ConfigurationValidationTests.FindRoot(), "src/Nexalyt.Desktop/Assets/Nexalyt.ico"));
    [STATestMethod]
    public void OwnedIcoAndManagedResourceDecodeToFrozenBoundedThumbnail()
    {
        var ico = ApplicationIcons.SingleIcon(OwnedIcon());
        var image = ApplicationIcons.Decode(ico);
        Assert.IsTrue(image.IsFrozen); Assert.IsTrue(image.PixelWidth <= 48 && image.PixelHeight <= 48);
        var resource = Resource(ico[22..]);
        CollectionAssert.AreEqual(ico, ApplicationIcons.FromResources(resource, 4096, 0));
        CollectionAssert.AreEqual(ico, ApplicationIcons.FromResources(resource, 4096, -5));
        Assert.ThrowsExactly<InvalidDataException>(() => ApplicationIcons.FromResources(resource, 4096, -6));
        Assert.ThrowsExactly<InvalidDataException>(() => ApplicationIcons.FromResources(resource, 4096, 1));
        // Read our built fixture apphost as bytes only; never start it or inspect user applications.
        var executable = Path.ChangeExtension(typeof(App).Assembly.Location, ".exe");
        using var file = File.OpenRead(executable);
        var fromPe = ApplicationIcons.FromPortableExecutable(file, 0, CancellationToken.None);
        Assert.IsTrue(ApplicationIcons.Decode(fromPe).IsFrozen);
        Assert.IsNotNull(ApplicationIcons.Read(new(executable, 0), CancellationToken.None));
    }
    [TestMethod]
    public void RegisteredSourcesRejectNetworkDevicesScriptsAndMalformedMetadata()
    {
        ApplicationIconSource? Parse(string text) => ApplicationIcons.Source(new InstalledApplication("app", "", "", "") { DisplayIcon = text });
        var path = Path.GetFullPath(Path.Combine(ConfigurationValidationTests.FindRoot(), "src/Nexalyt.Desktop/Assets/Nexalyt.ico"));
        Assert.AreEqual(new ApplicationIconSource(path, -5), Parse('"' + path + "\",-5"));
        foreach (var text in new[] { @"\\server\app.exe", @"\\?\C:\app.exe", "https://host/app.ico", @"C:\a.ps1", @"C:\a.exe:extra", @"C:\a\..\b.exe", @"C:\PROGRA~1\app.exe", "C:\0\0.ico\0", @"C:\app.exe,-2147483648", @"C:\app.exe,1024", new string('x', 4097) })
        { Assert.IsNull(Parse(text), text); }
        Assert.IsNull(ApplicationIcons.Read(new(path, 0), new CancellationToken(true)));
        Assert.IsNull(ApplicationIcons.Read(new(@"C:\not-present-Nexalyt-icon-fixture.exe", 0), CancellationToken.None));
    }
    [TestMethod]
    public void MalformedResourceTreesAndOversizedImagesAreRejected()
    {
        var resource = Resource(ApplicationIcons.SingleIcon(OwnedIcon())[22..]);
        foreach (var length in new[] { 0, 15, 31, 55, 103, 127, 159, 179, resource.Length - 1 })
        { Assert.ThrowsExactly<InvalidDataException>(() => ApplicationIcons.FromResources(resource[..length], 4096, 0)); }
        var bad = (byte[])resource.Clone(); BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(100), 0x80000000);
        Assert.ThrowsExactly<InvalidDataException>(() => ApplicationIcons.FromResources(bad, 4096, 0));
        bad = (byte[])resource.Clone(); BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(148), uint.MaxValue);
        Assert.ThrowsExactly<InvalidDataException>(() => ApplicationIcons.FromResources(bad, 4096, 0));
        var ico = ApplicationIcons.SingleIcon(OwnedIcon()); BinaryPrimitives.WriteUInt32LittleEndian(ico.AsSpan(18), uint.MaxValue);
        Assert.ThrowsExactly<InvalidDataException>(() => ApplicationIcons.SingleIcon(ico));
        var bomb = new byte[62]; bomb[2] = 1; bomb[4] = 1; bomb[14] = 40; bomb[18] = 22; bomb[22] = 40;
        BinaryPrimitives.WriteInt32LittleEndian(bomb.AsSpan(26), 100000); BinaryPrimitives.WriteInt32LittleEndian(bomb.AsSpan(30), 200000);
        Assert.ThrowsExactly<InvalidDataException>(() => ApplicationIcons.SingleIcon(bomb));
    }
    private static byte[] Resource(byte[] image)
    {
        var data = new byte[180 + image.Length];
        void U16(int at, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), value);
        void U32(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
        U16(14, 2); U32(16, 14); U32(20, 0x80000020); U32(24, 3); U32(28, 0x80000038);
        U16(46, 1); U32(48, 5); U32(52, 0x80000050); U16(70, 1); U32(72, 1); U32(76, 0x80000068);
        U16(94, 1); U32(96, 1033); U32(100, 128); U16(118, 1); U32(120, 1033); U32(124, 144);
        U32(128, 4256); U32(132, 20); U32(144, 4276); U32(148, (uint)image.Length);
        U16(162, 1); U16(164, 1); data[166] = 48; data[167] = 48; U16(170, 1); U16(172, 32); U32(174, (uint)image.Length); U16(178, 1);
        image.CopyTo(data, 180); return data;
    }
}

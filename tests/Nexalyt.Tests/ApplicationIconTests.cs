using System.Buffers.Binary;
using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class ApplicationIconTests
{
    [STATestMethod]
    public void StorePngUsesQualifiedLocalAssetsAndRejectsOversizeOrOutsidePackagePaths()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var asset = Path.Combine(root, "App.targetsize-48_altform-unplated.png");
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(ApplicationIcons.Decode(ApplicationIcons.SingleIcon(OwnedIcon()))));
            using (var output = File.Create(asset)) { encoder.Save(output); }
            var package = new StorePackage("Fixture.App", "Fixture.App_1.0.0.0_x64__abcdefghijklm", "Fixture.App_abcdefghijklm", "1.0.0.0", "CN=Fixture", root, false, false, false, false, "Store");
            var app = UninstallStore.Decorate(package, new(package.Family, "Fixture", "Fixture", "App.png"));
            var source = ApplicationIcons.Source(app); Assert.IsNotNull(source); Assert.IsTrue(source.Raster);
            var bitmap = ApplicationIcons.Read(source, CancellationToken.None); Assert.IsNotNull(bitmap); Assert.IsTrue(bitmap.IsFrozen); Assert.IsTrue(bitmap.PixelWidth <= 48);
            Assert.IsNull(ApplicationIcons.Source(app with { DisplayIcon = @"C:\Outside\App.png" }));
            Assert.IsNull(ApplicationIcons.Source(app with { Store = null }));
            var oversized = File.ReadAllBytes(asset); BinaryPrimitives.WriteUInt32BigEndian(oversized.AsSpan(16, 4), 65535);
            Assert.ThrowsExactly<InvalidDataException>(() => ApplicationIcons.DecodePng(oversized));
            Assert.IsNull(ApplicationIcons.Optional(() => ApplicationIcons.DecodePng([1, 2, 3])));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }
    [TestMethod]
    public async Task FaultedIconTaskFallsBackAtLoadedEventBoundaryWithoutHidingFatalErrors()
    {
        static Task<System.Windows.Media.Imaging.BitmapSource?> Failed(Exception error) =>
            Task.FromException<System.Windows.Media.Imaging.BitmapSource?>(error);
        Assert.IsNull(await MaintenanceView.AwaitOptionalAppIconAsync(Failed(new InvalidDataException("OptionalIconRejected"))));
        Assert.IsNull(await MaintenanceView.AwaitOptionalAppIconAsync(Failed(new OperationCanceledException())));
        await Assert.ThrowsExactlyAsync<OutOfMemoryException>(
            () => MaintenanceView.AwaitOptionalAppIconAsync(Failed(System.Runtime.InteropServices.Marshal.GetExceptionForHR(unchecked((int)0x8007000E))!)));
    }
    private static byte[] OwnedIcon() => File.ReadAllBytes(Path.Combine(ConfigurationValidationTests.FindRoot(), "src/Nexalyt.Desktop/Assets/Nexalyt.ico"));
    [STATestMethod]
    public void ViewIconWorkerContainsParserAndCodecFailuresAndCanReadAgain()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        using var model = new MaintenanceViewModel(); var view = new MaintenanceView(model);
        var source = new ApplicationIconSource(@"C:\SuppliedFixture\icon.exe", 0);
        foreach (var error in new Exception[] { new InvalidDataException("IconDirectoryExpected"), System.Runtime.InteropServices.Marshal.GetExceptionForHR(unchecked((int)0x88982F50))!, new NotSupportedException(), new ArgumentException(), new NotImplementedException() })
        {
            var failed = view.ReadAppIconAsync(source, 0, (_, _) => throw error);
            ProductExperienceTests.PumpFixtureTask(failed); Assert.IsNull(failed.GetAwaiter().GetResult());
        }
        var expected = ApplicationIcons.Decode(ApplicationIcons.SingleIcon(OwnedIcon()));
        var recovered = view.ReadAppIconAsync(source, 0, (_, _) => expected);
        ProductExperienceTests.PumpFixtureTask(recovered); Assert.AreSame(expected, recovered.GetAwaiter().GetResult());
        var fatal = System.Runtime.InteropServices.Marshal.GetExceptionForHR(unchecked((int)0x8007000E))!;
        var exhausted = view.ReadAppIconAsync(source, 0, (_, _) => throw fatal);
        Assert.ThrowsExactly<OutOfMemoryException>(() => ProductExperienceTests.PumpFixtureTask(exhausted));
    }
    [STATestMethod]
    public void FrameChoicePrefersDownsamplingAndPreservesBitmapBitDepth()
    {
        var ico = ApplicationIcons.SingleIcon(Ico(Dib(32, 32), Dib(64, 32)));
        Assert.AreEqual((byte)64, ico[6]); Assert.AreEqual(48, ApplicationIcons.Decode(ico).PixelWidth);
        var small = ApplicationIcons.SingleIcon(Ico(Dib(16, 24)));
        Assert.AreEqual((ushort)24, BinaryPrimitives.ReadUInt16LittleEndian(small.AsSpan(12)));
        Assert.AreEqual(16, ApplicationIcons.Decode(small).PixelWidth, "Do not upscale a small vendor icon inside the decoder.");
    }
    [TestMethod]
    public async Task MissingIconGroupFallsBackAcrossTheAwaitBoundary()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            var bytes = File.ReadAllBytes(Path.ChangeExtension(typeof(App).Assembly.Location, ".exe"));
            using var pe = new System.Reflection.PortableExecutable.PEReader(new MemoryStream(bytes));
            var directory = pe.PEHeaders.PEHeader!.ResourceTableDirectory;
            var section = pe.PEHeaders.SectionHeaders.Single(s => directory.RelativeVirtualAddress >= s.VirtualAddress && directory.RelativeVirtualAddress < s.VirtualAddress + s.SizeOfRawData);
            var start = section.PointerToRawData + directory.RelativeVirtualAddress - section.VirtualAddress;
            var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(start + 12)) + BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(start + 14));
            var removed = false;
            for (var i = 0; i < count; i++)
            {
                var entry = start + 16 + i * 8;
                if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry)) != 14) { continue; }
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(entry), 15); removed = true;
            }
            Assert.IsTrue(removed, "Owned apphost fixture must originally contain an icon group.");
            var path = Path.Combine(root, "missing-group.exe"); File.WriteAllBytes(path, bytes);
            Assert.IsNull(await Task.Run(() => ApplicationIcons.Read(new(path, 0), CancellationToken.None)));
            path = Path.Combine(root, "bad-image.ico"); File.WriteAllBytes(path, new byte[22]);
            Assert.IsNull(await Task.Run(() => ApplicationIcons.Read(new(path, 0), CancellationToken.None)));
        }
        finally { Directory.Delete(root, true); }
    }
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
    private static byte[] Dib(int width, ushort bits)
    {
        var stride = (width * bits + 31) / 32 * 4; var mask = (width + 31) / 32 * 4;
        var data = new byte[40 + (stride + mask) * width];
        BinaryPrimitives.WriteInt32LittleEndian(data, 40); BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), width);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), width * 2); BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(14), bits); return data;
    }
    private static byte[] Ico(params byte[][] images)
    {
        var at = 6 + images.Length * 16; var data = new byte[at + images.Sum(image => image.Length)];
        data[2] = 1; BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4), (ushort)images.Length);
        for (var i = 0; i < images.Length; i++)
        {
            var image = images[i]; var entry = data.AsSpan(6 + i * 16, 16);
            entry[0] = entry[1] = (byte)BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(4)); entry[4] = 1;
            BinaryPrimitives.WriteUInt16LittleEndian(entry[6..], BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(14)));
            BinaryPrimitives.WriteInt32LittleEndian(entry[8..], image.Length); BinaryPrimitives.WriteInt32LittleEndian(entry[12..], at);
            image.CopyTo(data, at); at += image.Length;
        }
        return data;
    }
}

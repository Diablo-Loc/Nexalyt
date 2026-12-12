using System.Buffers.Binary;
using System.IO;
using System.Reflection.PortableExecutable;
using System.Windows.Media.Imaging;

namespace Nexalyt.Desktop;

internal sealed record ApplicationIconSource(string Path, int Index, bool Raster = false);

// Decorative data only: fixed local registered paths, no LoadLibrary/Shell/COM/process/shortcut execution.
// Never use an icon as publisher, installation, action-target or security evidence.
internal static class ApplicationIcons
{
    internal const int MaximumResourceBytes = 4 * 1024 * 1024, MaximumImageBytes = 512 * 1024;
    internal static ApplicationIconSource? Source(object? item)
    {
        try { return ParseSource(item); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or System.Security.SecurityException) { return null; }
    }
    private static ApplicationIconSource? ParseSource(object? item)
    {
        var value = item switch { InstalledApplication app => app.DisplayIcon, StartupItem startup => StartupManager.Executable(startup.Command), _ => null };
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096) { return null; }
        value = Environment.ExpandEnvironmentVariables(value.Trim()); var index = 0;
        var comma = value.LastIndexOf(',');
        if (comma >= 0 && int.TryParse(value[(comma + 1)..].Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
        { index = parsed; value = value[..comma].Trim(); }
        value = value.Trim('"');
        if (value.Length > 2048 || index is < -65535 or > 1023 || value.Any(char.IsControl) || value.Contains('~') || !System.IO.Path.IsPathFullyQualified(value) ||
            value.StartsWith(@"\\", StringComparison.Ordinal) || value[2..].Contains(':') || !string.Equals(System.IO.Path.GetFullPath(value), value, StringComparison.OrdinalIgnoreCase) ||
            System.IO.Path.GetExtension(value).ToLowerInvariant() is not (".exe" or ".dll" or ".ico" or ".png")) { return null; }
        var raster = System.IO.Path.GetExtension(value).Equals(".png", StringComparison.OrdinalIgnoreCase);
        if (raster && (index != 0 || item is not InstalledApplication { Store: not null } storeApp ||
            !value.StartsWith(System.IO.Path.TrimEndingDirectorySeparator(storeApp.IconRoot.Length > 0 ? storeApp.IconRoot : storeApp.Store.Location) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) { return null; }
        return new(value, index, raster);
    }
    internal static BitmapSource? Read(ApplicationIconSource source, CancellationToken token)
        => Optional(() => ReadCore(source, token));
    // Icon absence, malformed resources and codec rejection are decoration failures,
    // never fatal application failures. Keep resource exhaustion fatal.
    internal static BitmapSource? Optional(Func<BitmapSource?> read)
    {
        try { return read(); }
        catch (Exception error) when (IsUnavailable(error)) { return null; }
    }

    internal static bool IsUnavailable(Exception error) =>
        error is OperationCanceledException or IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or
        ArgumentException or NotSupportedException or FormatException or BadImageFormatException or OverflowException or InvalidOperationException or
        System.Runtime.InteropServices.ExternalException or NotImplementedException;
    private static BitmapSource? ReadCore(ApplicationIconSource source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!source.Raster && Source(new InstalledApplication("", "", "", "") { DisplayIcon = '"' + source.Path + "\"," + source.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) }) != source) { return null; }
        var iconPath = source.Raster ? RasterPath(source.Path) : source.Path;
        if (new DriveInfo(System.IO.Path.GetPathRoot(source.Path)!).DriveType != DriveType.Fixed) { return null; }
        for (var path = iconPath; !string.IsNullOrEmpty(path); path = System.IO.Path.GetDirectoryName(path))
        { if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) { return null; } }
        using var file = new FileStream(iconPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (file.Length is < 6 or > 536870912) { return null; }
        byte[] ico;
        if (source.Raster)
        {
            if (file.Length > MaximumImageBytes) { return null; }
            var png = new byte[(int)file.Length]; file.ReadExactly(png); token.ThrowIfCancellationRequested(); return DecodePng(png);
        }
        if (System.IO.Path.GetExtension(source.Path).Equals(".ico", StringComparison.OrdinalIgnoreCase))
        {
            if (source.Index != 0 || file.Length > MaximumImageBytes) { return null; }
            var bytes = new byte[(int)file.Length]; file.ReadExactly(bytes); ico = SingleIcon(bytes);
        }
        else { ico = FromPortableExecutable(file, source.Index, token); }
        token.ThrowIfCancellationRequested(); return Decode(ico);
    }
    private static string RasterPath(string path)
    {
        if (!System.IO.Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path[2..].Contains(':') ||
            path.Contains('~') || path != System.IO.Path.GetFullPath(path) || !System.IO.Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase)) { throw new InvalidDataException("IconPathRejected"); }
        var parent = System.IO.Path.GetDirectoryName(path)!;
        for (var part = parent; !string.IsNullOrEmpty(part); part = System.IO.Path.GetDirectoryName(part))
        { if ((File.GetAttributes(part) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) { throw new InvalidDataException("IconParentRejected"); } }
        if (File.Exists(path)) { return path; }
        var stem = System.IO.Path.GetFileNameWithoutExtension(path);
        var preferred = new[] { ".targetsize-48_altform-unplated", ".targetsize-48", ".targetsize-64_altform-unplated", ".targetsize-64", ".scale-100", ".scale-125", ".scale-150", ".scale-200" };
        foreach (var suffix in preferred)
        { var candidate = System.IO.Path.Combine(parent, stem + suffix + ".png"); if (File.Exists(candidate)) { return candidate; } }
        return Directory.EnumerateFiles(parent).Take(64).FirstOrDefault(p => System.IO.Path.GetFileName(p).StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase) && p.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) ?? path;
    }
    internal static BitmapSource DecodePng(byte[] png)
    {
        if (png.Length is < 33 or > MaximumImageBytes || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
            BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(8, 4)) != 13 || !png.AsSpan(12, 4).SequenceEqual("IHDR"u8)) { throw new InvalidDataException("IconPngRejected"); }
        var width = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4)); var height = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20, 4));
        if (width is < 1 or > 512 || height is < 1 or > 512 || width != height) { throw new InvalidDataException("IconPixelBudget"); }
        using var bytes = new MemoryStream(png, false);
        var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = (int)Math.Min(48, width); image.StreamSource = bytes; image.EndInit();
        if (image.PixelWidth > 48 || image.PixelHeight > 48) { throw new InvalidDataException("IconDecodedBudget"); }
        image.Freeze(); return image;
    }
    internal static byte[] FromPortableExecutable(Stream file, int index, CancellationToken token)
    {
        using var pe = new PEReader(file, PEStreamOptions.LeaveOpen);
        var directory = pe.PEHeaders.PEHeader?.ResourceTableDirectory ?? throw new InvalidDataException("IconResourceMissing");
        if (directory.RelativeVirtualAddress <= 0 || directory.Size is < 16 or > MaximumResourceBytes) { throw new InvalidDataException("IconResourceBudget"); }
        var found = false; long start = 0;
        foreach (var section in pe.PEHeaders.SectionHeaders)
        {
            var delta = (long)directory.RelativeVirtualAddress - section.VirtualAddress;
            if (delta < 0 || delta + directory.Size > section.SizeOfRawData) { continue; }
            start = section.PointerToRawData + delta; found = true; break;
        }
        if (!found || start < 0 || start + directory.Size > file.Length) { throw new InvalidDataException("IconResourceBounds"); }
        token.ThrowIfCancellationRequested(); file.Position = start;
        var bytes = new byte[directory.Size]; file.ReadExactly(bytes);
        return FromResources(bytes, directory.RelativeVirtualAddress, index);
    }
    internal static byte[] FromResources(byte[] data, int rva, int index)
    {
        if (data.Length > MaximumResourceBytes || rva <= 0 || index is < -65535 or > 1023) { throw new InvalidDataException("IconResourceBudget"); }
        void Bounds(int offset, int length)
        { if (offset < 0 || length < 0 || (long)offset + length > data.Length) { throw new InvalidDataException("IconResourceBounds"); } }
        ushort U16(int at) { Bounds(at, 2); return BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at)); }
        uint U32(int at) { Bounds(at, 4); return BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at)); }
        (uint Name, uint Target)[] Entries(int offset)
        {
            Bounds(offset, 16); var count = U16(offset + 12) + U16(offset + 14);
            if (count is 0 or > 1024) { throw new InvalidDataException("IconDirectoryBudget"); }
            Bounds(offset + 16, count * 8);
            return Enumerable.Range(0, count).Select(i => (U32(offset + 16 + i * 8), U32(offset + 20 + i * 8))).ToArray();
        }
        int Directory(uint target)
        { if ((target & 0x80000000) == 0) { throw new InvalidDataException("IconDirectoryExpected"); } return checked((int)(target & 0x7fffffff)); }
        byte[] Leaf(uint target)
        {
            var languages = Entries(Directory(target)); var leaf = languages[0].Target;
            if ((leaf & 0x80000000) != 0) { throw new InvalidDataException("IconLeafExpected"); }
            var at = checked((int)leaf); Bounds(at, 16);
            var size = U32(at + 4); var offset = checked((int)((long)U32(at) - rva));
            if (size is 0 or > MaximumImageBytes) { throw new InvalidDataException("IconImageBudget"); }
            Bounds(offset, (int)size); return data.AsSpan(offset, (int)size).ToArray();
        }
        var types = Entries(0);
        var groups = Entries(Directory(types.FirstOrDefault(e => e.Name == 14).Target));
        var group = index < 0 ? groups.FirstOrDefault(e => e.Name == (uint)-index) : (index < groups.Length ? groups[index] : default);
        if (group.Target == 0) { throw new InvalidDataException("IconGroupMissing"); }
        var description = Leaf(group.Target);
        if (description.Length < 6 || BinaryPrimitives.ReadUInt16LittleEndian(description) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(description.AsSpan(2)) != 1)
        { throw new InvalidDataException("IconGroupInvalid"); }
        var count = BinaryPrimitives.ReadUInt16LittleEndian(description.AsSpan(4));
        if (count is 0 or > 64 || description.Length < 6 + count * 14) { throw new InvalidDataException("IconGroupBudget"); }
        var chosen = Enumerable.Range(0, count).OrderBy(i => FrameScore(description[6 + i * 14]))
            .ThenByDescending(i => BinaryPrimitives.ReadUInt16LittleEndian(description.AsSpan(12 + i * 14))).First();
        var entry = description.AsSpan(6 + chosen * 14, 14);
        var icons = Entries(Directory(types.FirstOrDefault(e => e.Name == 3).Target));
        var id = BinaryPrimitives.ReadUInt16LittleEndian(entry[12..]);
        var image = Leaf(icons.FirstOrDefault(e => e.Name == id).Target);
        if (BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]) != image.Length) { throw new InvalidDataException("IconImageSizeMismatch"); }
        return WrapImage(image);
    }
    internal static byte[] SingleIcon(byte[] data)
    {
        if (data.Length < 22 || data.Length > MaximumImageBytes || BinaryPrimitives.ReadUInt16LittleEndian(data) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2)) != 1)
        { throw new InvalidDataException("IconHeaderInvalid"); }
        var count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));
        if (count is 0 or > 64 || 6 + count * 16 > data.Length) { throw new InvalidDataException("IconEntryBudget"); }
        var chosen = Enumerable.Range(0, count).OrderBy(i => FrameScore(data[6 + i * 16]))
            .ThenByDescending(i => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(12 + i * 16))).First();
        var entry = data.AsSpan(6 + chosen * 16, 16);
        var size = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]); var at = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
        if (size is 0 or > MaximumImageBytes || (long)at + size > data.Length) { throw new InvalidDataException("IconEntryBounds"); }
        return WrapImage(data.AsSpan((int)at, (int)size).ToArray());
    }
    private static int FrameScore(byte value)
    { var size = value == 0 ? 256 : value; return size >= 48 ? size - 48 : 1024 - size; }
    private static byte[] WrapImage(byte[] image)
    {
        int width, height; ushort bits = 32;
        if (image.Length >= 33 && image.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            if (BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(8)) != 13 || !image.AsSpan(12, 4).SequenceEqual("IHDR"u8)) { throw new InvalidDataException("IconPngHeader"); }
            width = BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(16)); height = BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(20));
        }
        else
        {
            if (image.Length < 40 || BinaryPrimitives.ReadInt32LittleEndian(image) is not (40 or 108 or 124)) { throw new InvalidDataException("IconBitmapHeader"); }
            width = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(4)); var doubled = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(8));
            if (doubled <= 0 || doubled % 2 != 0) { throw new InvalidDataException("IconBitmapHeight"); } height = doubled / 2;
            bits = BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(14));
            if (image.Length < BinaryPrimitives.ReadInt32LittleEndian(image) || BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(12)) != 1 || bits is not (1 or 4 or 8 or 16 or 24 or 32))
            { throw new InvalidDataException("IconBitmapFormat"); }
        }
        if (width is < 1 or > 256 || height is < 1 or > 256 || image.Length > MaximumImageBytes) { throw new InvalidDataException("IconPixelBudget"); }
        var ico = new byte[22 + image.Length]; ico[2] = 1; ico[4] = 1; ico[6] = (byte)(width == 256 ? 0 : width); ico[7] = (byte)(height == 256 ? 0 : height);
        ico[10] = 1; BinaryPrimitives.WriteUInt16LittleEndian(ico.AsSpan(12), bits); BinaryPrimitives.WriteInt32LittleEndian(ico.AsSpan(14), image.Length); ico[18] = 22; image.CopyTo(ico, 22); return ico;
    }
    internal static BitmapSource Decode(byte[] ico)
    {
        using var bytes = new MemoryStream(ico, false);
        var width = ico[6] == 0 ? 256 : ico[6];
        var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = Math.Min(48, width);
        image.StreamSource = bytes; image.EndInit();
        if (image.PixelWidth > 48 || image.PixelHeight > 48 || image.PixelWidth < 1 || image.PixelHeight < 1) { throw new InvalidDataException("IconDecodedBudget"); }
        image.Freeze(); return image;
    }
}

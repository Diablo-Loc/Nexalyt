using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

// Read-only startup inventory. No collector, shell, remote registry or hardware device access.
internal sealed record WindowsOverviewInventory(string? Windows, string? CpuModel, WindowsOverviewInventory.FirmwareFields Firmware,
    IReadOnlyList<string> Adapters, WindowsOverviewInventory.VolumeFields? SystemVolume)
{
    internal IReadOnlyList<NetworkFields> NetworkAdapters { get; init; } = [];

    private const string VersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    private const string VideoKey = @"HARDWARE\DEVICEMAP\VIDEO";
    private const string VideoPrefix = @"\Registry\Machine\System\CurrentControlSet\Control\Video\";
    private const string MachinePrefix = @"\Registry\Machine\";
    private const int MaximumFirmwareBytes = 64 * 1024;
    private const double BytesPerGiB = 1024d * 1024 * 1024;

    internal string? CpuTopology => Join(Count(Firmware.Cores, "nhân"), Count(Firmware.Threads, "luồng"));
    internal string? Cpu => (CpuModel, CpuTopology) switch
    {
        ({ } model, { } topology) => $"{model}\n{topology}",
        (var model, var topology) => model ?? topology,
    };
    internal string? GpuDetails => Adapters.Count == 0 ? null : string.Join('\n', Adapters);
    internal string? Gpu => Adapters.Count > 2 ? $"{Adapters[0]}\n+{Adapters.Count - 1} adapter" : GpuDetails;
    internal string? InstalledMemory => Firmware.Bytes is { } bytes ? GiB(bytes) : null;
    internal string? MemoryConfiguration => Join(Firmware.MemoryType, Firmware.Speed is { } speed ? $"{speed} MT/s" : null);
    internal string? Ram => InstalledMemory is { } installed ? Join($"{installed} lắp đặt", MemoryConfiguration) : null;
    internal string? Volume => SystemVolume is { } volume ? $"{volume.Name} · {GiB(volume.TotalBytes)}" : null;

    internal static WindowsOverviewInventory Capture()
    {
        var firmware = ReadFirmware();
        var cpu = ReadMachineKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", key => ReadText(key, "ProcessorNameString"));

        if (cpu is not null)
        {
            cpu = cpu.Replace("(R)", "", StringComparison.Ordinal).Replace("(TM)", "", StringComparison.Ordinal);
        }

        var adapters = BestEffort(ReadAdapters) ?? [];
        return new(ReadMachineKey(VersionKey, key => FormatWindowsLabel(ReadText(key, "ProductName"),
                       ReadText(key, "InstallationType"), ReadText(key, "DisplayVersion"), Environment.OSVersion.Version.Build,
                       key.GetValue("UBR") is int revision && revision >= 0 ? revision : null)),
            cpu, firmware, adapters.AsReadOnly(), BestEffort(ReadSystemVolume))
        {
            NetworkAdapters = ReadNetworkAdapters(),
        };
    }

    private static ReadOnlyCollection<NetworkFields> ReadNetworkAdapters()
    {
        try
        {
            var result = new List<NetworkFields>(8);
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                var type = adapter.NetworkInterfaceType;
                if (type is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or
                    NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx) ||
                    CleanText(adapter.Description) is not { } name) { continue; }

                var status = adapter.OperationalStatus;
                var speed = status == OperationalStatus.Up ? adapter.Speed : 0;
                result.Add(new(name, type == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet", status,
                    speed is > 0 and < long.MaxValue ? speed / 1_000_000d : null));
                if (result.Count == 16) { break; }
            }
            return result.AsReadOnly();
        }
        catch (NetworkInformationException) { return ReadOnlyCollection<NetworkFields>.Empty; }
    }

    private static VolumeFields? ReadSystemVolume()
    {
        // Only the local fixed system volume. Never enumerate drives or look up mounted user paths.
        var root = Path.GetPathRoot(Environment.SystemDirectory);
        if (root is not { Length: 3 } || !char.IsAsciiLetter(root[0]) || root[1] != ':' || root[2] != '\\') { return null; }
        var volume = new DriveInfo(root);
        if (volume.DriveType != DriveType.Fixed || !volume.IsReady) { return null; }
        var bytes = volume.TotalSize;
        if (bytes <= 0) { return null; }
        var free = BestEffort(() => volume.TotalFreeSpace is var available && available >= 0 && available <= bytes
            ? GiB(available) : null);
        return new(root[..2], bytes, free, BestEffort(() => volume.DriveFormat is { Length: > 0 } format ? format : null));
    }

    private static List<string> ReadAdapters()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var map = machine.OpenSubKey(VideoKey, writable: false);
        var names = new List<string>(4);
        if (map is null) { return names; }
        for (var index = 0; index < 32; index++)
        {
            if (map.GetValue(FormattableString.Invariant($@"\Device\Video{index}"), null, RegistryValueOptions.DoNotExpandEnvironmentNames)
                    is not string path || !ValidVideoKey(path))
            {
                continue;
            }

            // Driver-provided registry paths are accepted only in this exact video namespace.
            var name = BestEffort(() =>
            {
                using var adapter = machine.OpenSubKey(path[MachinePrefix.Length..], writable: false);
                return adapter is null ? null : ReadText(adapter, "DriverDesc");
            });
            if (name is not null && !names.Contains(name, StringComparer.OrdinalIgnoreCase)) { names.Add(name); }
        }

        return names;
    }

    internal static bool ValidVideoKey(string path)
    {
        if (!path.StartsWith(VideoPrefix, StringComparison.OrdinalIgnoreCase) ||
            path.Length != VideoPrefix.Length + 43) { return false; }

        var suffix = path.AsSpan(VideoPrefix.Length);
        return suffix[38] == '\\' && Guid.TryParseExact(suffix[..38], "B", out _) &&
            suffix[39..].IndexOfAnyExceptInRange('0', '9') < 0;
    }

    internal static string? FormatWindowsLabel(string? product, string? installationType, string? displayVersion, int build, int? revision)
    {
        if (product is null) { return null; }
        // The legacy product string may still say Windows 10. Correct only known Windows 11 client build families.
        if (installationType == "Client" && product.StartsWith("Windows 10", StringComparison.Ordinal) &&
            (product.Length == 10 || product[10] == ' ') &&
            build is 22000 or 22621 or 22631 or 26100 or 26200 or 26300 or 28000)
        {
            product = "Windows 11" + product[10..];
        }

        var buildLabel = build > 0
            ? revision is { } patch ? FormattableString.Invariant($"Build {build}.{patch}") : FormattableString.Invariant($"Build {build}")
            : null;
        var details = Join(displayVersion, buildLabel);
        return details is null ? product : $"{product}\n{details}";
    }

    private static FirmwareFields ReadFirmware() =>
        ReadMachineKey(@"SYSTEM\CurrentControlSet\Services\mssmbios\Data", key =>
        {
            if (key.GetValue("SMBiosData", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not byte[] data) { return null; }
            try { return DecodeFirmware(data); }
            finally { Array.Clear(data); }
        }) ?? new(null, null, null, null, null);

    // Accept the observed Windows cache only when the sized header and the full table are valid.
    // Project processor/memory sizing and the unique baseboard name. Omit serials, UUIDs and locators.
    internal static FirmwareFields? DecodeFirmware(ReadOnlySpan<byte> bytes)
    {
        const int headerSize = 8;
        if (bytes.Length is < headerSize or > MaximumFirmwareBytes || bytes[1] is < 2 or > 3 ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..8]) != bytes.Length - headerSize) { return null; }

        var table = bytes[headerSize..];
        var offset = 0;
        var socketCount = 0;
        var boardCount = 0;
        string? board = null;
        var populatedSlots = 0;
        int? cores = 0, threads = 0;
        ushort? bootClock = null;
        long? memory = 0;
        string? memoryType = null;
        uint? speed = null;
        var speedIsMtPerSecond = bytes[1] == 3 && bytes[2] >= 1;
        for (var index = 0; index < 512 && offset <= table.Length - 4; index++)
        {
            var type = table[offset];
            var length = table[offset + 1];
            if (length < 4 || length > table.Length - offset) { return null; }
            var row = table.Slice(offset, length);
            var tail = table[(offset + length)..];
            var terminator = tail.IndexOf("\0\0"u8);
            if (terminator < 0) { return null; }
            offset += length + terminator + 2;
            if (type == 127)
            {
                if (length != 4) { return null; }
                return new(socketCount == 0 ? null : cores, socketCount == 0 ? null : threads,
                    populatedSlots == 0 ? null : memory, memoryType, speed, bootClock, populatedSlots, board);
            }

            if (type == 2)
            {
                boardCount++;
                board = boardCount == 1 && length >= 8
                    ? Join(FirmwareText(tail[..terminator], row[4]), FirmwareText(tail[..terminator], row[5])) : null;
            }
            else if (type == 4 && length > 0x18 && (row[0x18] & 0x40) != 0)
            {
                socketCount++;
                var reportedBootClock = Word(row, 0x16);
                bootClock = socketCount == 1 && reportedBootClock != 0 ? reportedBootClock : null;
                cores += ProcessorCount(row, 0x23, 0x2A);
                threads += ProcessorCount(row, 0x25, 0x2E);
            }
            else if (type == 17)
            {
                if (length < 0x0E) { return null; }
                var size = Word(row, 0x0C);
                if (size == 0) { continue; }
                var capacity = size switch
                {
                    0xFFFF => null,
                    0x7FFF => Extended(row, 0x1C) is { } mib ? mib * 1048576L : (long?)null,
                    _ when (size & 0x8000) != 0 => (size & 0x7FFF) * 1024L,
                    _ => size * 1048576L,
                };
                memory += capacity is > 0 ? capacity : null;
                var typeName = length <= 0x12 ? null : row[0x12] switch
                {
                    0x12 => "DDR",
                    0x13 => "DDR2",
                    0x18 => "DDR3",
                    0x1A => "DDR4",
                    0x1B => "LPDDR",
                    0x1C => "LPDDR2",
                    0x1D => "LPDDR3",
                    0x1E => "LPDDR4",
                    0x22 => "DDR5",
                    0x23 => "LPDDR5",
                    _ => null,
                };
                var configured = length >= 0x22 && speedIsMtPerSecond ? Word(row, 0x20) : (ushort)0;
                uint? reportedSpeed = configured switch { 0 => null, 0xFFFF => Extended(row, 0x58), _ => configured };
                memoryType = populatedSlots == 0 || memoryType == typeName ? typeName : null;
                speed = populatedSlots == 0 || speed == reportedSpeed ? reportedSpeed : null;
                populatedSlots++;
            }
        }

        return null;
    }

    private static string? FirmwareText(ReadOnlySpan<byte> strings, int index)
    {
        while (index > 0 && !strings.IsEmpty)
        {
            var separator = strings.IndexOf((byte)0);
            var part = separator < 0 ? strings : strings[..separator];
            if (--index == 0)
            {
                return part.Length <= 96 && part.IndexOfAnyExceptInRange((byte)32, (byte)126) < 0
                    ? CleanText(Encoding.ASCII.GetString(part)) : null;
            }
            if (separator < 0) { break; }
            strings = strings[(separator + 1)..];
        }
        return null;
    }

    private static int? ProcessorCount(ReadOnlySpan<byte> row, int shortOffset, int extendedOffset)
    {
        if (row.Length <= shortOffset || row[shortOffset] == 0) { return null; }
        if (row[shortOffset] != 0xFF) { return row[shortOffset]; }
        if (row.Length < extendedOffset + 2) { return null; }
        var value = Word(row, extendedOffset);
        return value is > 0 and < 0xFFFF ? value : null;
    }

    private static ushort Word(ReadOnlySpan<byte> row, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(row[offset..]);

    private static uint? Extended(ReadOnlySpan<byte> row, int offset)
    {
        if (row.Length < offset + 4) { return null; }
        var value = BinaryPrimitives.ReadUInt32LittleEndian(row[offset..]);
        return value is > 0 and <= int.MaxValue ? value : null;
    }

    private static string? Count(int? value, string noun) =>
        value is > 0 ? $"{value.Value.ToString(CultureInfo.InvariantCulture)} {noun}" : null;
    private static string GiB(long bytes) => FormattableString.Invariant($"{bytes / BytesPerGiB:0.##} GiB");

    private static string? Join(params string?[] values)
    {
        var available = string.Join(" · ", values.Where(value => value is not null));
        return available.Length == 0 ? null : available;
    }

    private static string? ReadText(RegistryKey key, string name) =>
        CleanText(key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string);

    private static string? CleanText(string? value) =>
        value?.Trim() is { Length: > 0 and <= 192 } clean &&
        !clean.Any(c => char.IsControl(c) || char.IsSurrogate(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format)
            ? clean : null;

    private static T? ReadMachineKey<T>(string name, Func<RegistryKey, T?> read) where T : class => BestEffort(() =>
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = machine.OpenSubKey(name, writable: false);
        return key is null ? null : read(key);
    });

    private static T? BestEffort<T>(Func<T?> read) where T : class
    {
        try { return read(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or InvalidOperationException)
        { return null; }
    }

    internal sealed record VolumeFields(string Name, long TotalBytes, string? FreeCapacity, string? FileSystem);
    internal sealed record FirmwareFields(int? Cores, int? Threads, long? Bytes, string? MemoryType, uint? Speed,
        ushort? BootClockMHz = null, int MemoryDeviceCount = 0, string? Baseboard = null);
    internal sealed record NetworkFields(string Name, string Type, OperationalStatus Status, double? SpeedMbps);
}

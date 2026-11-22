using System.Collections;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;
using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

// Local WMI only, within the existing owned worker timeout. No raw disk handle or write call.
internal sealed class WindowsVolumeHealthReader
{
    private readonly char _driveLetter;

    internal WindowsVolumeHealthReader(string volume)
    {
        if (volume.Length != 3 || !char.IsAsciiLetter(volume[0]) || volume[1] != ':' || volume[2] != '\\')
        { throw new ArgumentException("WindowsStorageRequiresDriveLetter", nameof(volume)); }
        _driveLetter = char.ToUpperInvariant(volume[0]);
    }

    internal (uint? State, string? Reason, WindowsPhysicalDiskDetails? Disk) Read(CancellationToken token)
        => Read(token, out _, out _);

    internal (uint? State, string? Reason, WindowsPhysicalDiskDetails? Disk) Read(CancellationToken token, out uint? diskNumber,
        out IReadOnlyList<WindowsDiskStatus>? disks, bool includeDiskList = false)
    {
        diskNumber = null;
        disks = null;
        token.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows()) { return (null, "WindowsStorageSourceUnavailable", null); }
        object? locator = null, services = null;
        try
        {
            var type = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
            if (type is null || (locator = Activator.CreateInstance(type)) is null)
            { return (null, "WindowsStorageSourceUnavailable", null); }

            services = ((dynamic)locator).ConnectServer(".", @"root\Microsoft\Windows\Storage", "", "", "", "", 128);
            if (services is null) { return (null, "WindowsStorageSourceUnavailable", null); }
            var partition = QuerySingle<uint>(services,
                $"SELECT DiskNumber,DriveLetter FROM MSFT_Partition WHERE DriveLetter = '{_driveLetter}'",
                row =>
                {
                    dynamic partitionRow = row;
                    object? letter = partitionRow.DriveLetter;
                    var matches = letter is string { Length: 1 } text ? char.ToUpperInvariant(text[0]) == _driveLetter
                        : letter is char character ? char.ToUpperInvariant(character) == _driveLetter : Unsigned(letter) == _driveLetter;
                    return matches ? Unsigned((object?)partitionRow.DiskNumber) : null;
                }, token);
            if (partition is not { } number) { return (null, "WindowsStorageMappingAmbiguous", null); }

            var query = string.Create(CultureInfo.InvariantCulture,
                $"SELECT Number,BusType,HealthStatus,Model,Size FROM MSFT_Disk WHERE Number = {number}");
            var disk = QuerySingle<(uint? Number, uint? Bus, uint? Health, string? Model, ulong? Capacity)>(services, query, row =>
            {
                dynamic data = row;
                var model = ((object?)data.Model as string)?.Trim();
                object? size = data.Size;
                return (Unsigned((object?)data.Number), Unsigned((object?)data.BusType), Unsigned((object?)data.HealthStatus),
                    model, ReadCapacity(size));
            }, token);
            if (includeDiskList) { disks = ReadDiskList(services, token); }
            var (state, reason) = Classify(number, disk?.Number, disk?.Bus, disk?.Health);
            if (disk?.Number == number) { diskNumber = number; }
            return (state, reason, disk is { } mapped && mapped.Number == number &&
                mapped.Bus is 3 or 10 or 11 or 17 && mapped.Capacity is > 0 &&
                mapped.Model is { Length: > 0 and <= 128 } name &&
                name.All(character => char.IsAsciiLetterOrDigit(character) || character is ' ' or '-' or '_' or '.' or '(' or ')')
                ? new WindowsPhysicalDiskDetails(name, mapped.Capacity.Value, mapped.Bus.Value) : null);
        }
        catch (UnauthorizedAccessException) { return (null, "AccessDenied", null); }
        catch (COMException error) when (error.HResult is unchecked((int)0x80041003) or unchecked((int)0x80070005))
        { return (null, "AccessDenied", null); }
        catch (Exception error) when (error is COMException or RuntimeBinderException or InvalidCastException)
        { return (null, "WindowsStorageSourceUnavailable", null); }
        finally { Release(services); Release(locator); }
    }

    private static List<WindowsDiskStatus>? ReadDiskList(object services, CancellationToken token)
    {
        object? results = null;
        try
        {
            token.ThrowIfCancellationRequested();
            results = ((dynamic)services).ExecQuery("SELECT Number,BusType,HealthStatus,Size,Model FROM MSFT_Disk", "WQL", 0);
            var disks = new List<WindowsDiskStatus>(StorageHealthSnapshot.MaximumWindowsDisks);
            foreach (object row in (IEnumerable)results!)
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (disks.Count == StorageHealthSnapshot.MaximumWindowsDisks) { return null; }
                    dynamic data = row;
                    object properties = data.Properties_;
                    uint? number, bus, status;
                    ulong? capacity;
                    string? model;
                    try
                    {
                        number = Unsigned(ReadProperty(properties, "Number"));
                        bus = Unsigned(ReadProperty(properties, "BusType"));
                        status = Unsigned(ReadProperty(properties, "HealthStatus"));
                        capacity = ReadCapacity(ReadProperty(properties, "Size"));
                        model = (ReadProperty(properties, "Model") as string)?.Trim();
                    }
                    finally { Release(properties); }
                    if (number is not { } disk || disk > 999 || bus is not (<= 255) || capacity is not (> 0) ||
                        disks.Any(item => item.Number == disk)) { return null; }
                    disks.Add(new(disk, bus.Value, status is <= 2 ? status : null, capacity.Value,
                        model is not null && StorageHealthSnapshot.IsSafeDiskModel(model) ? model : null));
                }
                finally { Release(row); }
            }
            return disks.Count == 0 ? null : disks;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or COMException or RuntimeBinderException or InvalidCastException)
        { return null; }
        finally { Release(results); }
    }

    private static object? ReadProperty(object properties, string name)
    {
        object property = ((dynamic)properties).Item(name, 0);
        try { return ((dynamic)property).Value; }
        finally { Release(property); }
    }

    internal static (uint? State, string? Reason) Classify(uint expectedNumber, uint? diskNumber, uint? bus, uint? health)
    {
        if (diskNumber != expectedNumber) { return (null, "WindowsStorageMappingAmbiguous"); }
        // Storage Spaces, RAID and virtual disks may represent multiple or non-local physical devices.
        if (bus is not (3 or 10 or 11 or 17)) { return (null, "WindowsStorageDirectDiskNotConfirmed"); }
        return health is 0 or 1 or 2 ? (health, null) : (null, "WindowsStorageHealthNotReported");
    }

    private static T? QuerySingle<T>(object services, string wql, Func<object, T?> read, CancellationToken token) where T : struct
    {
        token.ThrowIfCancellationRequested();
        object? results = null;
        try
        {
            // Windows Storage on this path may fail when a forward-only result is enumerated.
            // The query is filtered to one local drive or disk; the owned worker still enforces its deadline.
            results = ((dynamic)services).ExecQuery(wql, "WQL", 0);
            T? found = null;
            var readFirst = false;
            foreach (object row in (IEnumerable)results!)
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (readFirst) { return null; }
                    readFirst = true;
                    found = read(row);
                }
                finally { Release(row); }
            }
            return found;
        }
        finally { Release(results); }
    }

    private static ulong? ReadCapacity(object? value) => value switch
    {
        ulong size => size,
        long size when size > 0 => (ulong)size,
        string text when ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var size) => size,
        _ => null,
    };

    private static uint? Unsigned(object? value) => value switch
    {
        byte number => number,
        ushort number => number,
        uint number => number,
        short number when number >= 0 => (uint)number,
        int number when number >= 0 => (uint)number,
        _ => null,
    };

    private static void Release(object? value)
    {
        if (OperatingSystem.IsWindows() && value is not null && Marshal.IsComObject(value)) { _ = Marshal.ReleaseComObject(value); }
    }
}

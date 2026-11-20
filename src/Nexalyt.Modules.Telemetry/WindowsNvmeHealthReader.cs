using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

// Owner-approved CODE/FIXTURE only. No actual storage query is authorized by compilation.
// A physical slot is not stable hardware identity or a C: volume mapping.
internal sealed class WindowsNvmeHealthReader
{
    internal const uint QueryPropertyIoctl = 0x002D1400;
    internal const int QueryBytes = 8 + 40 + 512;
    internal const int MaximumReplyBytes = 4096;
    private readonly int _selectedSlot;
    private readonly bool _deviceScoped;
    private readonly IWindowsNvmeApi _api;
    internal MeasurementQuality SourceQuality { get; }
    private int _attempted;

    internal WindowsNvmeHealthReader(int selectedSlot, IWindowsNvmeApi api, MeasurementQuality sourceQuality, bool deviceScoped = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(selectedSlot);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(selectedSlot, 7);
        ArgumentNullException.ThrowIfNull(api);
        if (sourceQuality is not (MeasurementQuality.Measured or MeasurementQuality.Synthetic))
        { throw new ArgumentOutOfRangeException(nameof(sourceQuality)); }
        _selectedSlot = selectedSlot; _api = api; SourceQuality = sourceQuality; _deviceScoped = deviceScoped;
    }

    internal string Alias => "nvme-slot-" + _selectedSlot.ToString(CultureInfo.InvariantCulture);

    // One admitted attempt per instance; no retry/fallback/elevation or background work.
    internal WindowsReadResult<NvmeHealthSnapshot> ReadOnce(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref _attempted, 1, 0) != 0) { return new("NvmeReadAlreadyAttempted"); }
        if (!OperatingSystem.IsWindows()) { return new("NvmePlatformUnavailable"); }
        byte[]? input = null, output = null;
        try
        {
            // Access0 requests no data read/write right. Driver/ACL may still deny it; never elevate.
            // OPEN_EXISTING3, share READ|WRITE3, null security attributes => noninheritable handle.
            using var handle = _api.Open(_selectedSlot, out var openError);
            if (handle.IsInvalid) { return new(ErrorReason(openError, query: false)); }
            token.ThrowIfCancellationRequested();
            output = new byte[MaximumReplyBytes];
            if (_deviceScoped)
            {
                // One capability query on the SAME selected device handle. No slot scan,serial/model read or fallback.
                input = BuildDeviceDescriptorQuery();
                var described = _api.Query(handle, input, output, out var descriptorBytes, out var descriptorError);
                token.ThrowIfCancellationRequested();
                if (described == 0) { return new(descriptorError == 5 ? "StorageDescriptorAccessDenied" : "StorageDescriptorQueryUnavailable"); }
                if (!DeviceDescriptorExposesNvme(output, descriptorBytes)) { return new("NvmeTransportNotExposed"); }
                Array.Clear(input); Array.Clear(output);
            }
            input = BuildQuery(_deviceScoped);
            var success = _api.Query(handle, input, output, out var returned, out var queryError);
            token.ThrowIfCancellationRequested();
            if (success == 0) { return new(ErrorReason(queryError, query: true)); }
            var payload = ValidatedPayload(output, returned);
            var decoded = NvmeHealthDecoder.Decode(payload);
            token.ThrowIfCancellationRequested();
            return new(decoded);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { return new("NvmeApiUnavailable"); }
        catch (ArgumentException) { return new("NvmeResponseInvalid"); }
        finally
        {
            if (input is not null) { Array.Clear(input); }
            if (output is not null) { Array.Clear(output); }
        }
    }

    // Pure wire helpers. Input-only request fields are not assumed to be echoed by Windows.
    internal static byte[] BuildQuery(bool deviceScoped = false)
    {
        var data = new byte[QueryBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0), deviceScoped ? 50u : 49u); // Device/namespace versus legacy controller property.
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), 3); // ProtocolTypeNvme.
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), 2); // NVMeDataTypeLogPage.
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), 2); // Health log0x02.
        // QueryType=Standard0; log offset lower/upper and log-specific fields=0, NOT namespace identifiers.
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24), 40); // Offset relative to ProtocolSpecificData.
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(28), 512);
        // SubValue4 bit0: request retention of asynchronous events; never retry with this bit cleared.
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(44), 1);
        return data;
    }

    internal static byte[] BuildDeviceDescriptorQuery()
    {
        var query = new byte[12]; // StorageDeviceProperty0,PropertyStandardQuery0,padded AdditionalParameters.
        return query;
    }

    internal static bool DeviceDescriptorExposesNvme(ReadOnlySpan<byte> bytes, uint returned)
    {
        if (returned < 36 || returned > MaximumReplyBytes || returned > bytes.Length) { throw new ArgumentException("StorageDescriptorInvalid"); }
        var version = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        var size = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        if (version < 36 || version > size || size < 36 || size > returned ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[32..]) > size - 36)
        { throw new ArgumentException("StorageDescriptorInvalid"); }
        // A RAID/USB/SCSI descriptor does not prove the underlying drive is not NVMe. It blocks this transport only.
        return BinaryPrimitives.ReadUInt32LittleEndian(bytes[28..]) == 17;
    }

    internal static ReadOnlySpan<byte> ValidatedPayload(ReadOnlySpan<byte> reply, uint returned)
    {
        if (reply.Length > MaximumReplyBytes || returned < 48 || returned > (uint)reply.Length ||
            BinaryPrimitives.ReadUInt32LittleEndian(reply) != 48 ||
            BinaryPrimitives.ReadUInt32LittleEndian(reply[4..]) != 48 ||
            BinaryPrimitives.ReadUInt32LittleEndian(reply[8..]) != 3 ||
            BinaryPrimitives.ReadUInt32LittleEndian(reply[12..]) != 2)
        { throw new ArgumentException("NvmeResponseInvalid"); }
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(reply[24..]);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(reply[28..]);
        // Widen before adding so hostile offsets cannot overflow into the buffer.
        if (offset < 40 || length != 512 || 8UL + offset + length > returned)
        { throw new ArgumentException("NvmeResponseInvalid"); }
        return reply.Slice(checked(8 + (int)offset), 512);
    }

    private static string ErrorReason(int error, bool query) => (query, error) switch
    {
        (false, 2 or 3 or 21) => "NvmeSelectedSlotUnavailable",
        (false, 5) => "NvmeOpenAccessDenied",
        (false, 1) => "NvmeOpenInvalidFunction",
        (false, 50) => "NvmeOpenNotSupported",
        (false, 87) => "NvmeOpenInvalidParameter",
        (false, _) => "NvmeOpenFailed",
        (true, 5) => "NvmeQueryAccessDenied",
        (true, 1) => "NvmeQueryInvalidFunction",
        (true, 50) => "NvmeQueryNotSupported",
        (true, 87) => "NvmeQueryInvalidParameter",
        (true, 21) => "NvmeQueryNotReady",
        (true, _) => "NvmeQueryFailed",
    };

}

internal interface IWindowsNvmeApi
{
    SafeFileHandle Open(int selectedSlot, out int error);
    int Query(SafeFileHandle handle, byte[] input, byte[] output, out uint returned, out int error);
}

// Only the reviewed child composes this API; constructors/getters do not open anything.
internal sealed class WindowsNvmeApi : IWindowsNvmeApi
{
    public SafeFileHandle Open(int selectedSlot, out int error)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(selectedSlot);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(selectedSlot, 7);
        var path = @"\\.\PhysicalDrive" + selectedSlot.ToString(CultureInfo.InvariantCulture);
        var handle = CreateFileW(path, 0, 3, 0, 3, 0, 0);
        error = Marshal.GetLastPInvokeError();
        return handle;
    }
    public int Query(SafeFileHandle handle, byte[] input, byte[] output, out uint returned, out int error)
    {
        if (output.Length != WindowsNvmeHealthReader.MaximumReplyBytes ||
            !(input.AsSpan().SequenceEqual(WindowsNvmeHealthReader.BuildQuery()) ||
              input.AsSpan().SequenceEqual(WindowsNvmeHealthReader.BuildQuery(deviceScoped: true)) ||
              input.AsSpan().SequenceEqual(WindowsNvmeHealthReader.BuildDeviceDescriptorQuery())))
        { throw new ArgumentException("NvmeQueryRejected"); }
        var success = DeviceIoControl(handle, WindowsNvmeHealthReader.QueryPropertyIoctl, input, (uint)input.Length,
            output, (uint)output.Length, out returned, 0);
        error = Marshal.GetLastPInvokeError();
        return success;
    }

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFileW(string fixedDevicePath, uint accessZero, uint shareReadWrite,
        nint securityAttributesNull, uint openExisting, uint flagsZero, nint templateNull);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DeviceIoControl(SafeFileHandle handle, uint fixedQueryProperty,
        [In] byte[] input, uint inputBytes, [Out] byte[] output, uint outputBytes, out uint returnedBytes, nint overlappedNull);
}

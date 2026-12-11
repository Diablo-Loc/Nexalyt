using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
namespace Nexalyt.Desktop;

// Bounded metadata parser for Microsoft's documented MINIDUMP structures.
// Never executes dump commands/extensions or uploads memory/symbols.
internal static class DiagnosticCrash
{
    internal const int MaximumHeaderBytes = 16 * 1024 * 1024;
    internal static DiagnosticCheck Minidump(ReadOnlySpan<byte> bytes, DateTimeOffset at)
    {
        if (bytes.Length < 32 || bytes.Length > MaximumHeaderBytes || BinaryPrimitives.ReadUInt32LittleEndian(bytes) != 0x504D444D ||
            (BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]) & 0xffff) != 0xa793) { throw new InvalidDataException("Không phải minidump MDMP được hỗ trợ. Với kernel dump, nhập báo cáo !analyze -v từ WinDbg."); }
        var data = bytes.ToArray();
        uint U32(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(Slice(offset, 4));
        ulong U64(int offset) => BinaryPrimitives.ReadUInt64LittleEndian(Slice(offset, 8));
        ReadOnlySpan<byte> Slice(long offset, long count)
        { if (offset < 0 || count < 0 || offset > data.Length - count) { throw new InvalidDataException("Minidump bị cắt hoặc stream nằm ngoài tệp."); } return data.AsSpan((int)offset, (int)count); }
        var count = U32(8); var directory = U32(12);
        if (count > 128) { throw new InvalidDataException("Minidump vượt giới hạn stream."); }
        Slice(directory, count * 12L);
        uint? exception = null; ulong? address = null; var modules = new List<(ulong Base, uint Size, string Name)>(); var seen = new HashSet<uint>();
        for (var i = 0; i < count; i++)
        {
            var offset = checked((int)directory + i * 12); var kind = U32(offset); var size = U32(offset + 4); var rva = U32(offset + 8);
            if (!seen.Add(kind)) { throw new InvalidDataException("Minidump có stream trùng."); }
            Slice(rva, size);
            if (kind == 6)
            { if (size < 168) { throw new InvalidDataException("Exception stream thiếu."); } exception = U32((int)rva + 8); address = U64((int)rva + 24); }
            if (kind == 4)
            {
                if (size < 4) { throw new InvalidDataException("Module stream thiếu."); }
                var n = U32((int)rva); if (n > 1024 || 4L + n * 108L > size) { throw new InvalidDataException("Module list vượt giới hạn."); }
                for (var m = 0; m < n; m++)
                {
                    var pos = checked((int)rva + 4 + m * 108); var start = U64(pos); var length = U32(pos + 8); var nameRva = U32(pos + 20);
                    if (start > ulong.MaxValue - length) { throw new InvalidDataException("Module range tràn."); }
                    var chars = U32((int)nameRva); if (chars > 2048 || chars % 2 != 0) { throw new InvalidDataException("Tên module vượt giới hạn."); }
                    var name = WindowsDiagnosticEvents.SafeName(Encoding.Unicode.GetString(Slice((long)nameRva + 4, chars)));
                    if (name is not null) { modules.Add((start, length, name)); }
                }
            }
        }
        var matches = address is { } target ? modules.Where(m => target >= m.Base && target - m.Base < m.Size).ToArray() : [];
        var location = matches.Length == 1 ? matches[0].Name : "chưa ánh xạ chắc chắn";
        return new("Crash", "Metadata minidump", exception is null ? "Partial" : "Observed",
            $"Exception {(exception is { } code ? "0x" + code.ToString("X8", System.Globalization.CultureInfo.InvariantCulture) : "không có exception stream")}; vị trí trong module: {location}; {modules.Count} module hợp lệ. Không giữ đường dẫn hoặc địa chỉ bộ nhớ.",
            "Metadata trong tệp được chọn, không phải xác nhận thủ phạm",
            "Dùng báo cáo !analyze -v của WinDbg với symbols phù hợp để đối chiếu stack và exception. Không gỡ driver từ tên module này.",
            "So nhiều dump cùng triệu chứng, phiên bản và mốc thời gian; module chứa exception có thể chỉ là nơi phát hiện lỗi.", at, "Microsoft MINIDUMP_HEADER / EXCEPTION_STREAM / MODULE_LIST");
    }
    internal static DiagnosticCheck WinDbg(string text, DateTimeOffset at)
    {
        if (text.Length > 256 * 1024 || !text.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) ||
            !(text.Contains("Bugcheck Analysis", StringComparison.OrdinalIgnoreCase) || text.Contains("EXCEPTION_CODE:", StringComparison.Ordinal)))
        { throw new InvalidDataException("Chọn báo cáo văn bản WinDbg !analyze -v, không phải lệnh debugger."); }
        string? Field(string name) => Regex.Match(text, "(?m)^" + name + @":\s*([^\r\n]{1,200})$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) is { Success: true } match ? match.Groups[1].Value.Trim() : null;
        var module = WindowsDiagnosticEvents.SafeName(Field("IMAGE_NAME") ?? Field("MODULE_NAME"));
        var code = Field("BUGCHECK_CODE") ?? Field("EXCEPTION_CODE");
        code = code is { } value && Regex.IsMatch(value, @"^(?:0x)?[0-9a-fA-F]{1,8}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) ? value : "xem báo cáo gốc";
        var symbolsMissing = text.Contains("symbols could not", StringComparison.OrdinalIgnoreCase) || text.Contains("WRONG_SYMBOLS", StringComparison.OrdinalIgnoreCase) || text.Contains("Unable to load image", StringComparison.OrdinalIgnoreCase);
        return new("Crash", "Bằng chứng WinDbg đã nhập", symbolsMissing ? "Partial" : "Observed",
            $"Mã {code}; module báo cáo {module ?? "chưa có"}. " + (symbolsMissing ? "Debugger báo thiếu/sai symbols; chưa đủ phân tích." : "Giữ kết luận debugger như nghi vấn; không tự coi MODULE_NAME là nguyên nhân."),
            "Văn bản do người dùng cung cấp, không xác thực tác giả hoặc nguồn symbols",
            "Đối chiếu stack, loại exception, phiên bản và nhiều lần tái diễn trong báo cáo gốc. Không chạy lệnh đính kèm hoặc tự tải symbols.",
            "Thu dump mới khi sự cố tự tái diễn; không gây crash để thử. So module/mã ở các báo cáo khác.", at, "Microsoft WinDbg !analyze -v · supplied report");
    }
    internal static async Task<DiagnosticCheck> OpenAsync(string path, CancellationToken token)
    {
        if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) { throw new IOException("Không đọc tệp chuyển hướng."); }
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        var dump = path.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase); var maximum = dump ? MaximumHeaderBytes : 256 * 1024;
        if (stream.Length < 1 || stream.Length > maximum) { throw new InvalidDataException("Tệp vượt phạm vi đọc an toàn; dùng WinDbg để xuất báo cáo văn bản."); }
        var bytes = new byte[(int)stream.Length]; await stream.ReadExactlyAsync(bytes, token);
        return dump ? Minidump(bytes, DateTimeOffset.UtcNow) : WinDbg(Encoding.UTF8.GetString(bytes), DateTimeOffset.UtcNow);
    }
}

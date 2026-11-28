using System.IO;
using Nexalyt.Modules.Telemetry;
namespace Nexalyt.Desktop;
public sealed partial class MainViewModel
{
    public bool HasUnsavedSystemRecordings => _recording || _recordedSessions.Any(session => !session.HasExportedCopy);
    public bool CanExportSystemRecording => !_recording && !_fileBusy && !_shutdown && SelectedRecordedSession is { FrameCount: > 0 };
    public bool CanImportSystemRecording => !_recording && !_fileBusy && !_shutdown;
    public string TransferStatus { get; private set; } = "Chọn một phiên để xem lại hoặc xuất tệp. Dữ liệu trong bộ nhớ chưa được lưu.";
    internal async Task ExportSystemRecordingAsync(string path)
    {
        if (!CanExportSystemRecording || SelectedRecordedSession is not { } selected) { return; }
        _fileBusy = true; NotifyRecording();
        try
        {
            var baseMetrics = CollectorProfile.CpuRam.Capabilities.Select(c => c.MetricId).ToHashSet(StringComparer.Ordinal);
            string profile;
            // Infer only the supported codec catalog from actual metric identities, not from a different session.
            profile = selected.Frames[0].Observations.Any(o => !baseMetrics.Contains(o.Capability.MetricId))
                ? CollectorProfile.CombinedName : CollectorProfile.CpuRamName;
            var bytes = await Task.Run(() => SystemRecordingTransfer.Encode(selected.Frames, profile));
            await Task.Run(() => SystemRecordingTransfer.WriteNew(path, bytes));
            selected.HasExportedCopy = true;
            TransferStatus = "Đã xuất và xác minh phiên. Bản sao trong bộ nhớ vẫn còn; tệp đã chọn có thể mở lại.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        { TransferStatus = "Chưa xuất được phiên; không báo đã lưu. Tệp dở có thể còn ở đích, không tự xóa hoặc ghi đè."; }
        finally { _fileBusy = false; NotifyRecording(); }
    }
    internal async Task ImportSystemRecordingAsync(string path)
    {
        if (!CanImportSystemRecording) { return; }
        _fileBusy = true; NotifyRecording();
        try
        {
            var loaded = await Task.Run(() => SystemRecordingTransfer.Read(path));
            _filePlayback = new(loaded.RecordingId, loaded.State, loaded.Frames, loaded.Losses, false);
            _selectedRecordedSession = null; _showRecordedSession = true; _followLatestHistory = true; _historySelectionSequence = null;
            UpdateReviewCatalog(ReviewCapabilities); UpdateHistoryReadings(); NotifyHistory();
            TransferStatus = "Đã mở và xác minh tệp số liệu hệ thống. Đây là dữ liệu lịch sử, không phải Live.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        { TransferStatus = "Chưa mở được tệp hoàn chỉnh, hợp lệ. Giữ nguyên phiên đang xem và dữ liệu gốc."; }
        finally { _fileBusy = false; NotifyRecording(); }
    }
}

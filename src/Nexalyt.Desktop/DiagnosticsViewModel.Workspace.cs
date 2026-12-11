using System.IO;
using Nexalyt.Contracts;
using Nexalyt.Domain;
namespace Nexalyt.Desktop;

internal sealed partial class DiagnosticsViewModel
{
    private bool _importedReport, _hardwareBusy;
    private DateTimeOffset _importedOriginAt;
    internal void SetHardwareBusy(bool busy) { _hardwareBusy = busy; Changed(nameof(CanRead)); Changed(nameof(CanOpenTool)); NotifyPresentation(); }
    private HardwareTestResult[] _hardwareResults = [];
    internal IReadOnlyList<DiagnosticCheck> DeepChecks { get; private set; } = [];
    internal DiagnosticsReport Snapshot()
    {
        var metrics = sources.Cards.Where(c => c.Quality == MeasurementQuality.Measured && c.NumericValue is { } v && double.IsFinite(v) && c.Observation is not null)
            .Take(64).Select(c => new DiagnosticMetric(c.Capability.MetricId, c.Capability.Unit, c.NumericValue!.Value, c.Observation!.Measurement.TimestampUtc, c.Observation.Measurement.Source))
            .Concat(sources.CounterRows.Select(r => r.Observation).Where(r => r.Measurement.Quality == MeasurementQuality.Measured && r.Measurement.Value is { } v && double.IsFinite(v))
                .Take(128).Select(r => new DiagnosticMetric(r.Measurement.MetricId, r.Measurement.Unit, r.Measurement.Value!.Value, r.Measurement.TimestampUtc, r.Measurement.Source))).ToArray();
        // Imported readings remain a frozen report, never silently relabelled Live.
        return _openedReport is { } opened && _importedReport ? opened : new(1, DateTimeOffset.UtcNow, _events, _latency, DeepChecks.ToArray(), metrics,
            "Nhật ký theo bộ lọc; ETW khi chủ động đo; cảm biến là snapshot nguồn đã thu. Không là chứng nhận toàn bộ Windows/phần cứng.") { Hardware = _hardwareResults };
    }
    private DiagnosticsReport? _openedReport;
    internal void OpenReport(DiagnosticsReport report)
    {
        if (!CanRead) { return; } DiagnosticsReports.Validate(report);
        _openedReport = report; _importedOriginAt = report.CreatedUtc; _importedReport = true; _hardwareResults = report.Hardware; _events = report.Logs; _latency = report.Latency; DeepChecks = report.Checks;
        _analysisAt = report.CreatedUtc; _presentationAt = DateTimeOffset.UtcNow;
        SystemFindings = DiagnosticsAnalysis.System([], _events, report.CreatedUtc, currentMeasurementsAvailable: false);
        _assessmentLevel = SystemFindings.Any(f => f.IsSystemIssue) ? 1 : -1;
        _readFailed = true; EventStatus = "Báo cáo từ tệp · không phải lượt kiểm tra mới; dữ liệu nhập không cấp quyền sửa Windows.";
        _snapshotCpu = _snapshotRam = null;
        RefreshSystemFilter(); RefreshInsights(); Changed(nameof(SystemFindings)); Changed(nameof(EventStatus)); Changed(nameof(DeepChecks)); NotifyPresentation();
    }
    internal void AddDeepCheck(DiagnosticCheck check)
    {
        DiagnosticsReports.Validate(new(1, DateTimeOffset.UtcNow, null, null, [check], [], "admission"));
        DeepChecks = DeepChecks.Where(c => c.Source != check.Source || c.Title != check.Title).Append(check).TakeLast(256).ToArray();
        if (_importedReport && _openedReport is { } opened) { _openedReport = opened with { CreatedUtc = DateTimeOffset.UtcNow, Scope = $"Bản nhập gốc UTC {_importedOriginAt:O}; có bằng chứng bổ sung theo thời điểm riêng của từng mục. Không xác thực tác giả; không là lượt kiểm tra lại toàn hệ thống.", Checks = DeepChecks.ToArray(), Hardware = _hardwareResults }; }
        Changed(nameof(DeepChecks));
    }
    internal Task InspectDeepAsync() => InspectDeepCoreAsync(DiagnosticsInspection.RunAsync);
    internal async Task InspectDeepCoreAsync(Func<CancellationToken, Task<DiagnosticCheck[]>> inspect)
    {
        if (!CanRead) { return; }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _reading = cancellation; SetBusy(true);
        FreshAdmission();
        DeepChecks = DeepChecks.Where(c => c.Group is not ("Thiết bị" or "Độ ổn định" or "RAM & khởi động" or "Lưu trữ" or "Mạng" or "Cảm biến & I/O" or "Kiểm kê Windows")).ToArray();
        AddDeepCheck(InspectionState("Partial", "Đang đọc lượt mới; chưa có kết quả mới."));
        AnalyzeSystem();
        try
        {
            var checks = await inspect(cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested(); if (_disposed) { return; }
            _importedReport = false;
            DeepChecks = DeepChecks.Where(c => !c.Source.Contains("Win32", StringComparison.Ordinal) && !c.Source.Contains("CIM", StringComparison.Ordinal) && !c.Source.Contains("Reliability", StringComparison.Ordinal) && !c.Source.Contains("storage provider", StringComparison.Ordinal)).Concat(checks).TakeLast(256).ToArray();
            AddDeepCheck(InspectionState("Observed", "Đã kết thúc lượt đọc. Xem trạng thái từng nguồn, không thay thế kiểm tra tải hoặc tính toàn vẹn."));
            AddResourceChecks(); AnalyzeSystem(); Changed(nameof(DeepChecks));
        }
        catch (Exception error) when (error is System.IO.IOException or InvalidDataException or OperationCanceledException or System.Text.Json.JsonException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            if (!_disposed) { AddDeepCheck(InspectionState(cancellation.IsCancellationRequested ? "Cancelled" : "Unavailable", "Lượt kiểm kê mới chưa hoàn tất; không dùng bằng chứng của lượt trước làm kết luận mới. " + error.GetType().Name)); AnalyzeSystem(); }
            throw;
        }
        finally { _reading = null; SetBusy(false); }
    }
    private static DiagnosticCheck InspectionState(string state, string evidence) => new("Kiểm kê Windows", "Trạng thái lượt kiểm kê", state, evidence, "Chỉ xác nhận phần nguồn đã đọc được", "Chỉ chạy lại khi cần; kiểm tra nguồn bị thiếu trong từng mục.", "Đối chiếu cùng thời điểm và triệu chứng, không coi thiếu nguồn là máy khỏe.", DateTimeOffset.UtcNow, "Nexalyt inspection attempt/v1");
    private void AddResourceChecks()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var metric in Snapshot().Metrics.GroupBy(m => m.Name).Select(g => g.MaxBy(m => m.At)!).Take(32))
        {
            var age = now - metric.At; var fresh = age >= TimeSpan.Zero && age <= TimeSpan.FromSeconds(15);
            AddDeepCheck(new("Cảm biến & I/O", metric.Name, fresh ? "Observed" : "Partial", $"{metric.Value:N2} {metric.Unit}; mẫu {metric.At.ToLocalTime():HH:mm:ss}; {metric.Source}. " + (fresh ? "Snapshot hiện tại, không phải phép thử tải." : "Mẫu cũ, không dùng để chẩn đoán tình trạng hiện tại."),
                "Giá trị do nguồn đã thu; không suy nguyên nhân từ một mẫu", "Xem biểu đồ Hardware Monitor và đối chiếu cùng thời điểm/tác vụ.",
                "So điều kiện tương đương; nguồn không có cờ throttling không được suy ra throttling từ nhiệt/xung.", now, "Nexalyt existing sensors"));
        }
    }
    internal void FreshAdmission() { _importedReport = false; _openedReport = null; }
    internal async Task VerifyIntegrityAsync(IProgress<string> progress)
    {
        if (!CanRead) { return; }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _reading = cancellation; SetBusy(true);
        FreshAdmission(); DeepChecks = DeepChecks.Where(c => c.Group != "Windows integrity").ToArray();
        AddDeepCheck(IntegrityAttempt("Partial", "Đang kiểm tra lượt mới; kết quả cũ không được dùng thay thế."));
        try
        {
            var result = await WindowsRefresh.RunVerificationAsync(new Progress<RefreshProgress>(p => progress.Report(p.Detail)), cancellation.Token);
            if (_disposed) { return; }
            if (!result.VerificationOnly || result.RepairAttempted) { throw new InvalidDataException("IntegrityVerificationScopeRejected"); }
            foreach (var check in IntegrityChecks(result, DateTimeOffset.UtcNow)) { AddDeepCheck(check); }
            AddDeepCheck(IntegrityAttempt(result.State == "Cancelled" ? "Cancelled" : result.State == "Completed" ? "Observed" : "Partial", "Trạng thái lượt kiểm tra: " + result.State + ". Xem bằng chứng từng công cụ; bước thiếu/không hoàn tất không được coi là đạt."));
        }
        catch (Exception error) when (error is IOException or InvalidDataException or OperationCanceledException or System.ComponentModel.Win32Exception)
        { if (!_disposed) { AddDeepCheck(IntegrityAttempt(cancellation.IsCancellationRequested ? "Cancelled" : "Unavailable", "Lượt kiểm tra mới chưa hoàn tất: " + error.GetType().Name + ". Không dùng kết quả cũ thay thế.")); } throw; }
        finally { _reading = null; SetBusy(false); }
    }
    private static DiagnosticCheck IntegrityAttempt(string state, string evidence) => new("Windows integrity", "Trạng thái lượt xác minh", state, evidence,
        "Trạng thái tác vụ, không là kết luận máy không có lỗi", "Đọc kết quả từng công cụ; không tự chạy sửa.", "Chỉ xác minh lại sau thay đổi đã được đồng ý.", DateTimeOffset.UtcNow, "Nexalyt integrity attempt/v1");
    internal static DiagnosticCheck[] IntegrityChecks(RefreshResult result, DateTimeOffset now) => result.Steps.Where(s => s.Task is WindowsRepairTask.ScanHealth or WindowsRepairTask.VerifyFiles).Select(step => new DiagnosticCheck(
        "Windows integrity", step.Task!.Value.ToString(), step.State == "Completed" ? "Completed" : step.State == "Cancelled" ? "Cancelled" : step.State == "Failed" ? "Unavailable" : "Partial",
        step.Detail + $"; trạng thái chung {result.State}. VerificationOnly={result.VerificationOnly}; không yêu cầu sửa.",
        "Kết quả công cụ Microsoft trong phạm vi kiểm tra; nguồn lỗi/thiếu không tự thành lỗi Windows",
        "Nếu bằng chứng xác nhận hỏng, mở Làm mới Windows và xem riêng lựa chọn sửa; không tự áp dụng.",
        "Chạy lại chỉ xác minh sau thao tác sửa đã được đồng ý; đối chiếu triệu chứng thực tế.", now, "Microsoft DISM/SFC · existing guarded verification pipeline")).ToArray();
    internal void RecordHardware(HardwareTestResult result)
    {
        DiagnosticsReports.Validate(new(1, DateTimeOffset.UtcNow, null, null, [], [], "hardware admission") { Hardware = [result] });
        _hardwareResults = _hardwareResults.Append(result).TakeLast(8).ToArray();
        AddDeepCheck(new("Hardware test", result.Plan.Component.ToString(), result.State is "Completed" or "Cancelled" or "Attention" ? result.State : "Partial", result.Summary + " " + HardwareEvidence(result),
            "Chỉ trong vùng dữ liệu/thuật toán/thời gian đã thử; sai khác có thể thuộc workload/driver/thiết bị và cần đối chiếu",
            result.Errors > 0 ? "Giữ báo cáo, dừng tải; so điều kiện và lỗi lặp lại, không ép xung hay tự đổi driver." : "Nếu triệu chứng còn, đối chiếu bài thử dài hơn hoặc tác vụ thực trong điều kiện giám sát an toàn.",
            "So cùng phiên bản bài thử, tải, thời lượng, nhiệt đầu vào. Không suy throttling nếu chưa có cờ nguồn xác nhận.", DateTimeOffset.UtcNow, $"Nexalyt isolated deterministic workload/v{result.EngineVersion}"));
        AnalyzeSystem();
    }
    private static string HardwareEvidence(HardwareTestResult result)
    {
        var points = result.Points.Where(p => p.Stage == "Load").ToArray();
        var temperatures = points.Where(p => p.TemperatureC.HasValue).Select(p => p.TemperatureC!.Value).ToArray();
        var loads = points.Where(p => p.UtilizationPercent.HasValue).Select(p => p.UtilizationPercent!.Value).ToArray();
        return (result.Plan.Component == HardwareComponent.Ram ? "Nguồn nhiệt từng mốc: " + string.Join(", ", result.Points.Select(p => p.TemperatureSource.Length == 0 ? "CPU guard (legacy)" : p.TemperatureSource).Distinct()) + ". " : "") + (temperatures.Length == 0 ? "Không có nhiệt độ theo thành phần trong các mốc giữ lại." : $"Nhiệt giám sát cao nhất trong mốc giữ lại {temperatures.Max():N1}°C.") +
            (loads.Length == 0 ? " Chưa có tải thực trong các mốc." : $" Tải thực trung bình các mốc giữ lại {loads.Average():N1}% (không phải trung bình toàn phiên khi timeline bị cắt).") +
            $" Worker CPU trung bình toàn vòng đời {result.WorkerMeanCpuPercent:N1}% hệ thống; private cao nhất đã lấy mẫu {result.WorkerPeakPrivateBytes / 1048576d:N1}MiB. UI private đầu/cuối {result.UiPrivateBefore / 1048576d:N1}/{result.UiPrivateAfter / 1048576d:N1}MiB. " + " Chưa có cờ nguồn xác nhận thermal/power throttling; nhiệt tăng hoặc xung giảm chưa đủ kết luận throttling. Thông lượng gồm xác minh và readback, không so ngang benchmark khác.";
    }
}

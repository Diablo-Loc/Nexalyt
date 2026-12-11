using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Nexalyt.Desktop;

internal static class HardwareTestSession
{
    private sealed record Request(Guid Nonce, HardwareTestPlan Plan);
    private sealed record Control(Guid Nonce, bool Continue);
    private sealed record Reply(Guid Nonce, HardwareProgress? Progress, string? Error);
    private static readonly JsonSerializerOptions JsonOptions = new() { MaxDepth = 8, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    internal static async Task<HardwareTestResult> RunAsync(HardwareTestPlan plan, Func<HardwareTelemetry> readTelemetry, Action<HardwareTestPoint> publish, Action<string> status, CancellationToken token)
    {
        plan.Validate(); var before = readTelemetry(); var refusal = HardwareSafety.Check(plan, before, DateTimeOffset.UtcNow, false);
        if (refusal is not null) { throw new IOException(refusal); }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!); using var trust = Nexalyt.Latency.LatencyTrust.Verify();
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.IsSystem || new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("Chạy bài thử từ UI quyền thường."); }
        using var parent = Process.GetCurrentProcess(); var uiBefore = parent.PrivateMemorySize64; var nonce = Guid.NewGuid();
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Environment.SystemDirectory };
        foreach (var argument in new[] { "--hardware-diagnostic-worker", nonce.ToString("N"), parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) }) { start.ArgumentList.Add(argument); }
        using var child = Process.Start(start) ?? throw new IOException("Không mở được tiến trình thử.");
        var started = DateTimeOffset.UtcNow; var watch = Stopwatch.StartNew(); var points = new List<HardwareTestPoint>();
        long verified = 0, errors = 0; string unit = "", reason = "", state = "Partial"; var finished = false; var stopped = false; var partialTimeline = false; var forced = false; double workloadSeconds = 0; HardwareStorageResult? storage = null; long peakPrivate = 0; long coveredBytes = 0; string? workerFailure = null;
        using var readerStop = new CancellationTokenSource();
        HardwareTestResult? result = null;
        var output = Task.Run(async () =>
        {
            var count = 0;
            while (await ReadLineAsync(child.StandardOutput, 4096, readerStop.Token) is { } line)
            {
                if (++count > 1900) { throw new InvalidDataException("HardwareReplyCount"); }
                var reply = JsonSerializer.Deserialize<Reply>(line, JsonOptions) ?? throw new InvalidDataException("HardwareReplyEmpty");
                if (reply.Nonce != nonce) { throw new InvalidDataException("HardwareReplyIdentity"); }
                if (reply.Error is not null) { workerFailure = FailureHint(reply.Error); throw new IOException("Workload chưa hoàn tất: " + reply.Error); }
                if (reply.Progress is { } p)
                {
                    if (!double.IsFinite(p.Seconds) || p.Seconds < 0 || p.Seconds > plan.Seconds + 10 || p.VerifiedUnits < Interlocked.Read(ref verified) || p.Errors < Interlocked.Read(ref errors) || p.Unit is null || p.Unit.Length > 32 || Volatile.Read(ref finished) || p.Stage is not ("Load" or "Finished")) { throw new InvalidDataException("HardwareProgressRejected"); }
                    if (p.MemoryCoveredBytes < coveredBytes || p.MemoryCoveredBytes > plan.MemoryMiB * 1048576L) { throw new InvalidDataException("MemoryCoverageInvalid"); } coveredBytes = p.MemoryCoveredBytes;
                    if (p.Storage is { } evidence) { evidence.Validate(); if (p.Stage != "Finished" || !plan.StorageBenchmark) { throw new InvalidDataException("UnexpectedStorageEvidence"); } storage = evidence; }
                    Interlocked.Exchange(ref verified, p.VerifiedUnits); Interlocked.Exchange(ref errors, p.Errors); unit = p.Unit; Volatile.Write(ref workloadSeconds, p.Seconds); if (p.Stage == "Finished") { Volatile.Write(ref finished, true); }
                }
            }
        }, CancellationToken.None);
        var stderr = ReadToLimitAsync(child.StandardError, 16384, readerStop.Token);
        try
        {
            child.PriorityClass = ProcessPriorityClass.BelowNormal;
            await WriteControlAsync(child.StandardInput, JsonSerializer.Serialize(new Request(nonce, plan), JsonOptions)); await child.StandardInput.FlushAsync(CancellationToken.None);
            void Observe(HardwareTelemetry t, string phase)
            {
                child.Refresh(); if (!child.HasExited) { peakPrivate = Math.Max(peakPrivate, child.PrivateMemorySize64); } var point = Point(plan.Component, t, watch.Elapsed.TotalSeconds, phase,
                    Interlocked.Read(ref verified), Interlocked.Read(ref errors), child.HasExited ? 0 : child.PrivateMemorySize64);
                if (points.Count < 256) { points.Add(point); } else { partialTimeline = true; points.RemoveAt(1); points.Add(point); } publish(point);
            }
            Observe(before, "Before");
            var cpuAt = child.TotalProcessorTime; var cpuTime = Stopwatch.GetTimestamp(); var overCpu = 0;
            while (!child.HasExited)
            {
                if (Volatile.Read(ref finished)) { break; }
                var telemetry = readTelemetry(); reason = token.IsCancellationRequested ? "Bạn đã dừng" : HardwareSafety.Check(plan, telemetry, DateTimeOffset.UtcNow, true) ?? "";
                if (watch.Elapsed.TotalSeconds > plan.Seconds + 8) { reason = "Watchdog thời gian"; }
                child.Refresh(); var cpuNow = child.TotalProcessorTime; var clockNow = Stopwatch.GetTimestamp();
                var processCpu = (cpuNow - cpuAt).TotalMilliseconds / Stopwatch.GetElapsedTime(cpuTime, clockNow).TotalMilliseconds / Environment.ProcessorCount * 100;
                var budget = plan.Component == HardwareComponent.Cpu ? Math.Min(100, plan.Threads * (double)plan.LoadPercent / Environment.ProcessorCount + 15) : 20;
                overCpu = processCpu > budget ? overCpu + 1 : 0; cpuAt = cpuNow; cpuTime = clockNow;
                if (overCpu >= 3) { reason = "Workload vượt ngân sách CPU riêng của bài thử"; }
                if (child.PrivateMemorySize64 > (plan.Component == HardwareComponent.Ram ? plan.MemoryMiB + 256L : 256L) * 1024 * 1024) { reason = "Watchdog bộ nhớ workload"; }
                if (output.IsFaulted || stderr.IsFaulted) { reason = "Luồng bằng chứng không hợp lệ hoặc quá giới hạn"; }
                if (Interlocked.Read(ref errors) > 0) { reason = "Phát hiện sai khác tính toán/dữ liệu"; }
                if (reason.Length > 0) { stopped = true; break; }
                await WriteControlAsync(child.StandardInput, JsonSerializer.Serialize(new Control(nonce, true), JsonOptions));
                Observe(telemetry, "Load");
                await Task.WhenAny(child.WaitForExitAsync(CancellationToken.None), Task.Delay(1000, CancellationToken.None));
            }
            if (stopped || Volatile.Read(ref finished))
            {
                status((reason.Length == 0 ? "Đã kết thúc phạm vi workload." : reason) + " Đang xác nhận tiến trình thử đã thoát…");
                child.StandardInput.Close();
            }
            var exit = child.WaitForExitAsync(CancellationToken.None);
            if (await Task.WhenAny(exit, Task.Delay(4000, CancellationToken.None)) != exit && !child.HasExited) { forced = true; status("Watchdog dừng đúng workload; đang chờ kernel xác nhận thoát. Guard vẫn giữ."); child.Kill(); }
            await exit; await output; _ = await stderr;
            for (var i = 0; i < 3; i++) { Observe(readTelemetry(), "After"); await Task.Delay(500, CancellationToken.None); }
            var covered = plan.Component == HardwareComponent.Disk ? verified >= plan.DiskMiB * 1024L * 1024 && (!plan.StorageBenchmark || storage is { RandomReads: > 0 }) : Volatile.Read(ref workloadSeconds) >= plan.Seconds - .5 && verified > 0 && (plan.Component != HardwareComponent.Ram || coveredBytes == plan.MemoryMiB * 1048576L);
            state = errors > 0 ? "Attention" : stopped ? token.IsCancellationRequested ? "Cancelled" : "Partial" : child.ExitCode == 0 && Volatile.Read(ref finished) && covered && !forced ? "Completed" : "Partial";
            if (reason.Length == 0) { reason = state == "Completed" ? "Đã hoàn tất phạm vi bài thử, không phát hiện sai khác trong dữ liệu đã kiểm." : "Chưa nhận đủ bằng chứng hoàn tất."; }
            result = new(plan, started, watch.Elapsed.TotalSeconds, state, reason, verified, errors, unit, points.ToArray(), true) { WorkloadSeconds = Volatile.Read(ref workloadSeconds), TimelinePartial = partialTimeline, ForcedWorkerStop = forced };
        }
        catch (Exception error) when (error is IOException or InvalidDataException or JsonException or TimeoutException or OperationCanceledException or System.ComponentModel.Win32Exception)
        {
            status("Nguồn workload chưa hoàn tất; đang giữ tiến trình để dừng an toàn.");
            result = new(plan, started, watch.Elapsed.TotalSeconds, errors > 0 ? "Attention" : token.IsCancellationRequested ? "Cancelled" : "Partial", workerFailure ?? "Lỗi bằng chứng/worker: " + error.GetType().Name,
                verified, errors, unit, points.ToArray(), false) { WorkloadSeconds = Volatile.Read(ref workloadSeconds), TimelinePartial = true, ForcedWorkerStop = forced };
        }
        finally
        {
            child.StandardInput.Dispose();
            if (!child.HasExited)
            {
                var exit = child.WaitForExitAsync(CancellationToken.None);
                if (await Task.WhenAny(exit, Task.Delay(4000, CancellationToken.None)) != exit && !child.HasExited) { forced = true; status("Chờ xác nhận workload đã thoát; không bỏ guard hoặc dừng tiến trình khác."); child.Kill(); }
                await exit;
            }
            readerStop.Cancel(); try { await Task.WhenAll(output, stderr); } catch (Exception e) when (e is IOException or InvalidDataException or OperationCanceledException or JsonException) { }
        }
        parent.Refresh();
        return (result ?? throw new IOException("HardwareResultMissing")) with { CleanupConfirmed = child.HasExited, ForcedWorkerStop = forced, ElapsedSeconds = watch.Elapsed.TotalSeconds, EngineVersion = 3, Storage = storage, MemoryCoveredBytes = coveredBytes, WorkerPeakPrivateBytes = peakPrivate, WorkerMeanCpuPercent = child.TotalProcessorTime.TotalMilliseconds / Math.Max(1, watch.Elapsed.TotalMilliseconds) / Environment.ProcessorCount * 100, UiPrivateBefore = uiBefore, UiPrivateAfter = parent.PrivateMemorySize64 };
    }
    internal static HardwareTestPoint Point(HardwareComponent component, HardwareTelemetry telemetry, double seconds, string stage, long verified, long errors, long privateBytes) => new(
        seconds, stage, component == HardwareComponent.Disk ? null : component == HardwareComponent.Gpu ? telemetry.GpuC : component == HardwareComponent.Ram && telemetry.RamC is not null ? telemetry.RamC : telemetry.CpuC,
        component is HardwareComponent.Disk or HardwareComponent.Ram ? null : component == HardwareComponent.Gpu ? telemetry.GpuW : telemetry.CpuW,
        component is HardwareComponent.Disk or HardwareComponent.Ram ? null : component == HardwareComponent.Gpu ? telemetry.GpuMhz : telemetry.CpuMhz,
        verified, errors, privateBytes)
        { TemperatureSource = component == HardwareComponent.Ram ? telemetry.RamC is not null ? "DIMM maximum" : "CPU guard" : component == HardwareComponent.Gpu ? "GPU core" : component == HardwareComponent.Disk ? "No disk temperature in UI stream" : "CPU package", MemoryTemperatureC = component == HardwareComponent.Gpu ? telemetry.GpuMemoryC : null, UtilizationPercent = component is HardwareComponent.Disk or HardwareComponent.Ram ? null : component == HardwareComponent.Gpu ? telemetry.GpuPercent : telemetry.CpuPercent };
    internal static async Task<int> WorkerAsync(string[] args)
    {
        if (args is not ["--hardware-diagnostic-worker", var nonceText, var pidText, var ticksText] || !Guid.TryParseExact(nonceText, "N", out var nonce) || nonce == Guid.Empty ||
            !int.TryParse(pidText, out var pid) || !long.TryParse(ticksText, out var ticks)) { return 2; }
        using var user = WindowsIdentity.GetCurrent();
        if (user.IsSystem || new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator)) { return 3; }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!); using var trust = Nexalyt.Latency.LatencyTrust.Verify();
        using var parent = Process.GetProcessById(pid);
        if (parent.StartTime.ToUniversalTime().Ticks != ticks || parent.MainModule?.FileName != Environment.ProcessPath || parent.HasExited) { return 4; }
        using var input = new StreamReader(Console.OpenStandardInput()); using var output = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
        using var stop = new CancellationTokenSource(); using var inputDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var text = await ReadLineAsync(input, 2048, inputDeadline.Token);
        var request = text is null ? null : JsonSerializer.Deserialize<Request>(text, JsonOptions);
        if (request?.Nonce != nonce) { return 5; } request.Plan.Validate();
        var heartbeat = Stopwatch.GetTimestamp();
        var controls = Task.Run(async () =>
        {
            try
            {
                while (await ReadLineAsync(input, 128, stop.Token) is { } line)
                { var control = JsonSerializer.Deserialize<Control>(line, JsonOptions); if (control?.Nonce != nonce || !control.Continue) { break; } Interlocked.Exchange(ref heartbeat, Stopwatch.GetTimestamp()); }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or JsonException or OperationCanceledException) { }
            finally { stop.Cancel(); }
        });
        var watchdog = Task.Run(async () =>
        { while (!stop.IsCancellationRequested) { if (parent.HasExited || Stopwatch.GetElapsedTime(Interlocked.Read(ref heartbeat)).TotalSeconds > 3) { stop.Cancel(); break; } await Task.Delay(250, CancellationToken.None); } });
        try
        {
            await HardwareWorkloads.RunAsync(request.Plan, progress => output.WriteLine(JsonSerializer.Serialize(new Reply(nonce, progress, null), JsonOptions)), stop.Token);
            return 0;
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException or OutOfMemoryException or OperationCanceledException)
        { output.WriteLine(JsonSerializer.Serialize(new Reply(nonce, null, e is IOException ? e.Message : e.GetType().Name), JsonOptions)); return 7; }
        finally { stop.Cancel(); await controls; await watchdog; }
    }
    private static string FailureHint(string code) => code switch
    {
        "StorageThermalOrHealthGuard" => "Dừng: nhiệt NVMe thiếu/vượt55°C lúc bắt đầu hoặc65°C khi chạy, cảnh báo sức khỏe hoặc lỗi media tăng. Chưa chứng nhận benchmark hoàn tất.",
        "StorageBenchmarkMappingRequired" => "Chưa xác nhận đúng ổ NVMe để giám sát benchmark.",
        "VramBudgetInsufficientKeepHalfFree" => "Ngân sách VRAM không đủ; giữ ít nhất nửa ngân sách còn trống, không gây áp lực lên app khác.",
        "GpuReadbackTimeout" => "GPU chưa phản hồi trong hạn đọc kết quả; dừng phiên thử.",
        "StorageDirect4KiBUnsupportedOrFailed" => "Ổ/đường I/O không hỗ trợ hoặc không hoàn tất đọc trực tiếp4KiB; không tạo số IOPS thay thế.",
        "StorageDataMismatch" or "StorageRandomDataMismatch" => "Phát hiện dữ liệu đọc lại không khớp trong tệp thử; dừng, giữ bằng chứng sai khác.",
        _ => "Worker chưa hoàn tất bài thử hoặc nguồn giám sát không hợp lệ; không kết luận đạt."
    };
    private static async Task WriteControlAsync(StreamWriter writer, string frame)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await writer.WriteLineAsync(frame.AsMemory(), deadline.Token);
    }
    private static async Task<string?> ReadLineAsync(StreamReader reader, int limit, CancellationToken token)
    {
        var text = new System.Text.StringBuilder(); var one = new char[1];
        while (await reader.ReadAsync(one, token) > 0) { if (one[0] == '\n') { return text.ToString().TrimEnd('\r'); } if (text.Length >= limit) { throw new InvalidDataException("HardwareLineLimit"); } text.Append(one[0]); }
        return text.Length == 0 ? null : throw new InvalidDataException("HardwarePartialFrame");
    }
    private static async Task<string> ReadToLimitAsync(StreamReader reader, int limit, CancellationToken token)
    { var result = new System.Text.StringBuilder(); var buffer = new char[1024]; while (await reader.ReadAsync(buffer, token) is var n && n > 0) { if (result.Length + n > limit) { throw new InvalidDataException("HardwareErrorLimit"); } result.Append(buffer, 0, n); } return result.ToString(); }
}

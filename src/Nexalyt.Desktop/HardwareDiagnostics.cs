using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
namespace Nexalyt.Desktop;

internal enum HardwareComponent { Cpu, Ram, Gpu, Disk }
internal sealed record HardwareTestPlan(HardwareComponent Component, int Seconds, int LoadPercent, int Threads, int MemoryMiB, int DiskMiB, string Volume, int GpuIndex, ulong? GpuLuid)
{
    public int CpuStopC { get; init; } = 88;
    public bool ComputeStress { get; init; }
    public int VramMiB { get; init; }
    public bool StorageBenchmark { get; init; }
    public Nexalyt.Contracts.WindowsDiskStatus? StorageDisk { get; init; }
    internal void Validate()
    {
        if (CpuStopC is not (88 or 95) || !Enum.IsDefined(Component) || Seconds is not (10 or 30 or 120 or 300 or 900 or 1800) || LoadPercent is not (10 or 25 or 50 or 75 or 100) || Threads is < 1 or > 256 ||
            MemoryMiB is < 16 or > 16384 || DiskMiB is < 16 or > 4096 || Volume is null || Volume.Length != 3 || Volume[0] is < 'A' or > 'Z' || Volume[1..] != ":\\" || GpuIndex is < 0 or > 15 || VramMiB is < 0 or > 4096 || VramMiB % 16 != 0 ||
            (ComputeStress || VramMiB > 0) && Component != HardwareComponent.Gpu || StorageBenchmark && Component != HardwareComponent.Disk ||
            StorageDisk is { } disk && (disk.Number > 255 || disk.BusType != 17 || disk.Model is not { Length: > 0 and <= 160 } || disk.CapacityBytes < 1024 * 1024 || disk.Smart is not null || disk.Model.Any(char.IsControl)))
        { throw new InvalidDataException("Cấu hình bài kiểm tra vượt phạm vi an toàn."); }
    }
    internal bool HighLoad => Component switch
    {
        HardwareComponent.Disk => StorageBenchmark || DiskMiB > 64,
        HardwareComponent.Ram => LoadPercent > 10 || Seconds > 30 || MemoryMiB > 64,
        HardwareComponent.Gpu => ComputeStress || VramMiB > 0 || LoadPercent > 10 || Seconds > 30,
        _ => LoadPercent > 10 || Threads > 1 || Seconds > 30
    };
}
internal sealed record HardwareTelemetry(DateTimeOffset At, double? CpuC, double? GpuC, ulong? GpuLuid, double? AvailableMiB, double? CpuW, double? GpuW, double? CpuMhz, double? GpuMhz, string Source)
{
    public double? CpuJunctionC { get; init; }
    public double? RamC { get; init; }
    public int RamSensors { get; init; }
    public int InstalledDimms { get; init; }
    public double? GpuMemoryC { get; init; }
    public double? CpuPercent { get; init; }
    public double? GpuPercent { get; init; }
}
internal sealed record HardwareProgress(double Seconds, long VerifiedUnits, long Errors, string Unit, string Stage)
{
    public long MemoryCoveredBytes { get; init; }
    public HardwareStorageResult? Storage { get; init; }
}
internal sealed record HardwareStorageResult(long WrittenBytes, double WriteSeconds, long ReadBytes, double ReadSeconds, int RandomReads, double RandomSeconds, double RandomP95Ms)
{
    public double? StartC { get; init; }
    public double? PeakC { get; init; }
    public double? EndC { get; init; }
    internal void Validate()
    {
        if (new[] { StartC, PeakC, EndC }.Any(v => v is { } c && (!double.IsFinite(c) || c is < 0 or > 150)) || WrittenBytes is < 0 or > 4294967296L || ReadBytes < 0 || ReadBytes > WrittenBytes || RandomReads is < 0 or > 4096 ||
            new[] { WriteSeconds, ReadSeconds, RandomSeconds, RandomP95Ms }.Any(v => !double.IsFinite(v) || v < 0) || WriteSeconds > 1800 || ReadSeconds > 1800 || RandomSeconds > 1800 || RandomP95Ms > 1800000)
        { throw new InvalidDataException("StorageBenchmarkEvidenceInvalid"); }
    }
    internal string Summary => $"I/O trực tiếp QD1: ghi {(WriteSeconds > 0 ? WrittenBytes / 1048576d / WriteSeconds : 0):N1} MiB/s; đọc {(ReadSeconds > 0 ? ReadBytes / 1048576d / ReadSeconds : 0):N1} MiB/s; 4KiB random read {(RandomSeconds > 0 ? RandomReads / RandomSeconds : 0):N0} IOPS, P95 {RandomP95Ms:N3} ms. Không tính tạo mẫu/so dữ liệu vào thời gian I/O; cache thiết bị vẫn có thể ảnh hưởng. Nhiệt đầu/đỉnh/cuối {StartC:N1}/{PeakC:N1}/{EndC:N1}°C.";
}
internal sealed record HardwareTestPoint(double Seconds, string Stage, double? TemperatureC, double? PowerW, double? ClockMhz, long VerifiedUnits, long Errors, long WorkerPrivateBytes)
{
    public string TemperatureSource { get; init; } = "";
    public double? MemoryTemperatureC { get; init; }
    public double? UtilizationPercent { get; init; }
}
internal sealed record HardwareTestResult(HardwareTestPlan Plan, DateTimeOffset StartedUtc, double ElapsedSeconds, string State, string Reason, long VerifiedUnits, long Errors, string Unit, HardwareTestPoint[] Points, bool CleanupConfirmed)
{
    public long MemoryCoveredBytes { get; init; }
    public HardwareStorageResult? Storage { get; init; }
    public int EngineVersion { get; init; } = 1;
    public long WorkerPeakPrivateBytes { get; init; }
    public double WorkerMeanCpuPercent { get; init; }
    public long UiPrivateBefore { get; init; }
    public long UiPrivateAfter { get; init; }
    public double WorkloadSeconds { get; init; }
    public bool TimelinePartial { get; init; }
    public bool ForcedWorkerStop { get; init; }
    internal string Summary => $"{Plan.Component} · {State} · {ElapsedSeconds:N1}s · {VerifiedUnits:N0} {Unit} đã kiểm · {Errors:N0} sai khác. " + (WorkloadSeconds > 0 ? $"Tốc độ kiểm chứng {VerifiedUnits / WorkloadSeconds:N0} {Unit}/s (gồm kiểm tra/readback, không so với engine khác). " : "") + Reason +
        (Storage is { } storage ? storage.Summary + " " : "") + (ForcedWorkerStop ? " Watchdog đã dừng đúng tiến trình thử; không coi bài thử đạt." : "") + (TimelinePartial ? " Biểu đồ chỉ giữ một phần mốc; không nội suy khoảng thiếu." : "") + " Bài ngắn và dữ liệu không lỗi không chứng nhận phần cứng hoàn toàn ổn định; benchmark chỉ so cùng thuật toán/phiên bản/điều kiện.";
}
internal static class HardwareSafety
{
    // Only a reviewed exact SKU can opt into a higher threshold; never infer
    // a thermal limit from a high observed temperature or an imported report.
    internal static double? CpuJunction(string? model) => model is not null &&
        System.Text.RegularExpressions.Regex.IsMatch(model, @"\bi5-13500HX\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant) ? 100 : null;
    internal static int CpuStop(HardwareTelemetry sample) => sample.CpuJunctionC == 100 ? 95 : 88;
    internal static string? Check(HardwareTestPlan plan, HardwareTelemetry sample, DateTimeOffset now, bool running)
    {
        plan.Validate();
        if (plan.CpuStopC > CpuStop(sample)) { return "Không có giới hạn nhiệt CPU đã xác minh cho ngưỡng được chọn."; }
        if (sample.At > now || now - sample.At > TimeSpan.FromSeconds(3)) { return "Mất mẫu giám sát mới; dừng tải."; }
        if (plan.StorageBenchmark && plan.StorageDisk is null) { return "Chưa có định danh NVMe ánh xạ tới ổ thử; không chạy benchmark thiếu nguồn giám sát."; }
        if (plan.Component == HardwareComponent.Disk && plan.DiskMiB > 64 && (!plan.StorageBenchmark || plan.StorageDisk is null)) { return "Chưa có nhiệt độ ánh xạ chắc chắn tới ổ thử; chỉ cho kiểm dữ liệu ngắn tối đa64MiB, không chạy tải nhiệt kéo dài."; }
        if (plan.Component == HardwareComponent.Ram && plan.HighLoad &&
            (sample.InstalledDimms is < 1 or > 8 || sample.RamSensors != sample.InstalledDimms || sample.RamC is not { } ram || !double.IsFinite(ram) || ram < 0 || ram >= (running ? 70 : 60)))
        { return "Cần nhiệt SPD mới cho đủ số DIMM SMBIOS đã lắp; RAM phải dưới60°C khi bắt đầu và70°C khi chạy. Không dùng nhiệt CPU thay nhiệt DIMM."; }
        if (plan.VramMiB > 0 && (sample.GpuMemoryC is not { } memoryC || !double.IsFinite(memoryC) || memoryC < 0 || memoryC >= (running ? 85 : 70)))
        { return "Cần nhiệt bộ nhớ GPU còn mới và đúng LUID; dưới70°C trước thử, dừng85°C. Không dùng nhiệt GPU core thay VRAM."; }
        var temperature = plan.Component == HardwareComponent.Gpu ? sample.GpuC : sample.CpuC;
        if (plan.Component != HardwareComponent.Disk && (temperature is null || !double.IsFinite(temperature.Value) || temperature < 0 || temperature > 150)) { return running ? "Nguồn nhiệt CPU/GPU không còn mẫu hợp lệ. Đã dừng tải." : "Cần nguồn nhiệt độ thực còn mới trước khi chạy tải CPU/RAM/GPU."; }
        if (plan.Component == HardwareComponent.Gpu && (plan.GpuLuid is null || sample.GpuLuid != plan.GpuLuid)) { return "Chưa ánh xạ chắc chắn cảm biến tới GPU được thử."; }
        var limit = plan.Component == HardwareComponent.Gpu ? running ? 82 : 70 : running ? plan.CpuStopC : Math.Min(80, plan.CpuStopC - 13);
        if (temperature >= limit) { return $"Nhiệt {(plan.Component == HardwareComponent.Gpu ? "GPU core" : "CPU package")} đã chạm ngưỡng bảo vệ {limit}°C của bài thử."; }
        if (sample.AvailableMiB is not { } available || !double.IsFinite(available) || available < 2048 || plan.Component == HardwareComponent.Ram && !running && plan.MemoryMiB > available * .5 || plan.Component == HardwareComponent.Ram && !running && available - plan.MemoryMiB < 2048)
        { return "Không đủ RAM khả dụng và dự phòng cho bài thử."; }
        if (plan.Component == HardwareComponent.Cpu && plan.Threads > Environment.ProcessorCount) { return "Số luồng thử lớn hơn số luồng khả dụng."; }
        return null;
    }
}

// Workload-only implementation. The UI and collector are not part of its load.
// Checkpoints are deterministic; callers retain worker/watchdog/thermal ownership.
internal static class HardwareWorkloads
{
    internal static uint Pattern(uint index, uint seed)
    {
        unchecked { var x = index ^ seed; for (var i = 0; i < 32; i++) { x = (x ^ (x >> 13)) * 1664525u + 1013904223u; } return x; }
    }
    internal static double FloatingCheckpoint()
    {
        double total = 0;
        // Exactly representable values/sum <2^53: no tolerance masks a mismatch.
        for (var i = 1; i <= 4096; i++) { total += (i * .5) * (i * 2d); }
        return total;
    }
    internal static long VerifyMemory(uint[] words, uint seed, CancellationToken token)
    {
        long errors = 0;
        for (var i = 0; i < words.Length; i++) { if ((i & 16383) == 0) { token.ThrowIfCancellationRequested(); } if (words[i] != Pattern((uint)i, seed)) { errors++; } }
        return errors;
    }
    internal static uint RamWord(uint address, uint seed) => unchecked(address * 2654435761u) ^ seed;
    internal static long VerifyRam(uint[] words, uint baseAddress, uint seed, CancellationToken token)
    {
        long errors = 0;
        for (var i = 0; i < words.Length; i++)
        { if ((i & 16383) == 0) { token.ThrowIfCancellationRequested(); } if (words[i] != RamWord((uint)i + baseAddress, seed)) { errors++; } }
        return errors;
    }
    internal static async Task RunAsync(HardwareTestPlan plan, Action<HardwareProgress> publish, CancellationToken token)
    {
        plan.Validate();
        var watch = Stopwatch.StartNew(); long units = 0, errors = 0, coveredBytes = 0; var gate = new object(); HardwareStorageResult? storageEvidence = null;
        using var duration = CancellationTokenSource.CreateLinkedTokenSource(token); duration.CancelAfter(TimeSpan.FromSeconds(plan.Seconds));
        void Report(string unit, string stage) { lock (gate) { publish(new(watch.Elapsed.TotalSeconds, Interlocked.Read(ref units), Interlocked.Read(ref errors), unit, stage) { MemoryCoveredBytes = Interlocked.Read(ref coveredBytes), Storage = stage == "Finished" ? storageEvidence : null }); } }
        Task[] work;
        if (plan.Component == HardwareComponent.Cpu)
        {
            work = Enumerable.Range(0, plan.Threads).Select(_ => Task.Factory.StartNew(() =>
            {
                // Known scalar checkpoints checked before repeated work. Actual
                // integer results are compared, never a fabricated stability flag.
                if (Pattern(0, 1) != 0x0A935CB6u) { Interlocked.Increment(ref errors); return; }
                var buffer = new uint[4096];
                while (!duration.IsCancellationRequested)
                {
                    var cycle = Stopwatch.StartNew();
                    do
                    {
                        for (var i = 0; i < buffer.Length; i++) { buffer[i] = Pattern((uint)i, 0x13579bdf); }
                        Interlocked.Add(ref errors, VerifyMemory(buffer, 0x13579bdf, duration.Token));
                        if (FloatingCheckpoint() != 22914881536d) { Interlocked.Increment(ref errors); }
                        Interlocked.Add(ref units, buffer.Length * 2);
                    } while (cycle.ElapsedMilliseconds < plan.LoadPercent && !duration.IsCancellationRequested);
                    duration.Token.WaitHandle.WaitOne(Math.Max(0, 100 - (int)cycle.ElapsedMilliseconds));
                }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        }
        else if (plan.Component == HardwareComponent.Ram)
        {
            work = [Task.Factory.StartNew(() =>
            {
                // Segments avoid the single-array2GiB ceiling and bound each duty
                // quantum. Every segment stays allocated until the worker ends.
                var segments = new List<uint[]>(); var remainingMiB = plan.MemoryMiB;
                while (remainingMiB > 0) { duration.Token.ThrowIfCancellationRequested(); var size = Math.Min(16, remainingMiB); segments.Add(new uint[size * 1024 * 1024 / 4]); remainingMiB -= size; }
                uint seed = 1; var firstPass = true;
                while (!duration.IsCancellationRequested)
                {
                    for (var block = 0; block < segments.Count; block++)
                    {
                        var cycle = Stopwatch.StartNew(); var words = segments[block]; var blockSeed = unchecked(seed + (uint)block * 2654435761u);
                        for (var i = 0; i < words.Length; i++) { if ((i & 16383) == 0) { duration.Token.ThrowIfCancellationRequested(); } words[i] = RamWord((uint)i + (uint)block * 4194304u, blockSeed); }
                        Interlocked.Add(ref errors, VerifyRam(words, (uint)block * 4194304u, blockSeed, duration.Token)); Interlocked.Add(ref units, words.LongLength * 4); if (firstPass) { Interlocked.Add(ref coveredBytes, words.LongLength * 4); }
                        Throttle(cycle.Elapsed.TotalMilliseconds, plan.LoadPercent, duration.Token);
                    }
                    firstPass = false; seed = unchecked(seed * 1664525u + 1013904223u);
                }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)];
        }
        else if (plan.Component == HardwareComponent.Disk)
        {
            work = [Task.Run(async () =>
            {
                storageEvidence = await RunDiskAsync(plan, (bytes, failures) =>
                {
                    Interlocked.Add(ref units, bytes);
                    Interlocked.Add(ref errors, failures);
                }, HardwareStorage.Run, DiskAsync, duration.Token);
            }, CancellationToken.None)];
        }
        else
        { work = [Task.Factory.StartNew(() => { using var gpu = new HardwareGpu(plan.GpuIndex, plan.GpuLuid, plan.ComputeStress, plan.VramMiB); while (!duration.IsCancellationRequested) { var cycle = Stopwatch.StartNew(); Interlocked.Add(ref errors, gpu.Verify(duration.Token)); Interlocked.Add(ref units, gpu.VerifiedBytes); if (plan.LoadPercent < 100) { Throttle(cycle.Elapsed.TotalMilliseconds, plan.LoadPercent, duration.Token); } } }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)]; }
        var finished = Task.WhenAll(work);
        try
        {
            while (!finished.IsCompleted) { await Task.WhenAny(finished, Task.Delay(1000, CancellationToken.None)); Report(plan.Component is HardwareComponent.Cpu ? "uint values" : "bytes", "Load"); if (errors > 0) { duration.Cancel(); } }
            await finished;
        }
        catch (OperationCanceledException) when (duration.IsCancellationRequested) { }
        finally { duration.Cancel(); Report(plan.Component == HardwareComponent.Cpu ? "uint values" : "bytes", "Finished"); }
    }
    internal static int DutyRestMilliseconds(double workedMilliseconds, int loadPercent) => checked((int)Math.Clamp(Math.Ceiling(workedMilliseconds * (100d / loadPercent - 1)), 0, int.MaxValue));
    private static void Throttle(double workedMilliseconds, int loadPercent, CancellationToken token)
    { if (loadPercent < 100) { token.WaitHandle.WaitOne(DutyRestMilliseconds(workedMilliseconds, loadPercent)); } }
    internal static async Task<HardwareStorageResult?> RunDiskAsync(
        HardwareTestPlan plan, Action<long, long> progress,
        Func<HardwareTestPlan, Action<long, long>, CancellationToken, HardwareStorageResult> benchmark,
        Func<HardwareTestPlan, Action<long, long>, CancellationToken, Task> ordinary,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (plan.StorageBenchmark) { return benchmark(plan, progress, token); }
        if (plan.DiskMiB > 64) { throw new IOException("StorageSmokeSizeExceeded"); }
        await ordinary(plan, progress, token);
        return null;
    }

    internal static async Task DiskAsync(HardwareTestPlan plan, Action<long, long> progress, CancellationToken token)
    {
        var drive = new DriveInfo(plan.Volume);
        if (!drive.IsReady || drive.DriveType != DriveType.Fixed || drive.AvailableFreeSpace < 4L * 1024 * 1024 * 1024 + plan.DiskMiB * 1024L * 1024) { throw new IOException("Ổ không đủ chỗ dự phòng hoặc không phải ổ cố định."); }
        var folder = Path.Combine(plan.Volume, "Nexalyt-Hardware-" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(folder) || File.Exists(folder)) { throw new IOException("Thư mục thử đã tồn tại."); }
        using var identity = WindowsIdentity.GetCurrent(); var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false); acl.SetOwner(identity.User!);
        foreach (var sid in new[] { identity.User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
        { acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); }
        new DirectoryInfo(folder).Create(acl);
        try
        {
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) { throw new IOException("Thư mục thử bị chuyển hướng."); }
            var expected = new byte[1024 * 1024]; for (var i = 0; i < expected.Length; i++) { expected[i] = (byte)Pattern((uint)i, 123); }
            var read = new byte[expected.Length];
            // DeleteOnClose targets the created handle, not a later path occupant.
            using (var file = new FileStream(Path.Combine(folder, "owned-trial.bin"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096,
                FileOptions.Asynchronous | FileOptions.WriteThrough | FileOptions.DeleteOnClose))
            {
                for (var m = 0; m < plan.DiskMiB; m++) { await file.WriteAsync(expected, token); }
                file.Flush(true); file.Position = 0;
                for (var m = 0; m < plan.DiskMiB; m++) { await file.ReadExactlyAsync(read, token); progress(read.Length, read.AsSpan().SequenceEqual(expected) ? 0 : 1); }
            }
        }
        finally
        { if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0 && !Directory.EnumerateFileSystemEntries(folder).Any()) { Directory.Delete(folder, false); } }
    }
}

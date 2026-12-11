using Nexalyt.Domain;
using Nexalyt.Contracts;

namespace Nexalyt.Desktop;

internal sealed record DiagnosticFinding(string Rule, string Title, string Summary, string Evidence,
    string Suspected, string FirstStep, string Verify, string Missing, string Confidence = "Có dấu hiệu · chưa xác định nguyên nhân", int Priority = 0)
{
    public DateTimeOffset? LastObservedUtc { get; init; }
    public int Occurrences { get; init; }
    public string DisplayTitle => Rule.StartsWith("WIN-APPLICATION-", StringComparison.Ordinal) ? Title.Split(" · ", StringSplitOptions.None)[0] : Title;
    public string ShortBadge => !IsSystemIssue ? "Thông tin" : Priority >= 3 ? "Ưu tiên" : "Cần xem";
    public string ContextLabel => LastObservedUtc is { } at ? $"{Occurrences} bản ghi · gần nhất {at.ToLocalTime():dd/MM HH:mm}" : IsSystemIssue ? "Số đo đã thu" : "Nguồn dữ liệu";
    public string ToolLabel => DiagnosticsViewModel.ToolFor(Rule) switch { 3 => "Xem công cụ Windows", 4 => "Xem Dịch vụ & Tác vụ", 5 => "Xem ứng dụng", 0 => "Xem phần cứng", 1 => "Phân tích ổ đĩa", 2 => "Xem Tổng quan", _ => "Chưa có công cụ phù hợp" };
    public bool HasDetailTool => HasTool && DiagnosticsViewModel.ToolFor(Rule) != 3;
    public bool HasTool => DiagnosticsViewModel.ToolFor(Rule) >= 0;
    public string Badge => Confidence;
    public string Accent => Priority >= 3 ? "#F17C8D" : IsSystemIssue ? "#EDBC72" : "#8BA4BB";
    public bool IsSystemIssue => Rule.StartsWith("WIN-", StringComparison.Ordinal) && !Rule.StartsWith("WIN-STARTUP-", StringComparison.Ordinal) && !Rule.StartsWith("WIN-MEMORYTEST-", StringComparison.Ordinal) ||
        Rule.StartsWith("SYS-DEEP-", StringComparison.Ordinal) || Rule is "SYS-CPU-01" or "SYS-RAM-01" or "SYS-SPACE-01" or "SYS-THERMAL" or "SYS-STORAGE-HEALTH";
    // UI Automation fallback must not stringify every evidence/technical field for each row.
    public override string ToString() => Title;
}

internal static class DiagnosticsAnalysis
{
    // A nonzero selected BugcheckCode supports a Stop-error record, not attribution to hardware or a driver.
    internal static bool HasBugcheck(WindowsDiagnosticEvent item) => WindowsDiagnosticEvents.Category(item) == "restart" &&
        WindowsDiagnosticEvents.HexCode(item.ErrorCode) is { } code && code != "0x00000000";
    internal static IReadOnlyList<DiagnosticFinding> System(IReadOnlyList<MetricCard> cards, DiagnosticEventBatch? batch, DateTimeOffset now,
        IReadOnlyList<PerformanceCounterReading>? sensors = null, IReadOnlyList<MetricCard>? storage = null, double? intelPackageC = null, string? cpuPackageSource = null, bool currentMeasurementsAvailable = true)
    {
        var result = new List<DiagnosticFinding>();
        if (!currentMeasurementsAvailable) { cards = []; sensors = []; intelPackageC = null; }
        double? Value(string id) => cards.FirstOrDefault(c => c.Capability.MetricId == id && c.Quality == MeasurementQuality.Measured && c.NumericValue is { } value && double.IsFinite(value) &&
            c.Observation is { } o && o.Measurement.Unit == (id is "cpu.utilization" or "memory.physical.used.percent" ? "%" : "GiB") && c.Capability.Unit == o.Measurement.Unit && now - o.Measurement.TimestampUtc >= TimeSpan.Zero && now - o.Measurement.TimestampUtc <= TimeSpan.FromSeconds(15))?.NumericValue;
        if (Value("memory.physical.used.percent") is >= 90 and <= 100 and var ram)
        {
            result.Add(new("SYS-RAM-01", "RAM đang được dùng nhiều", "Máy có ít khoảng trống bộ nhớ tại lần kiểm tra này; có thể khó chuyển ứng dụng mượt.",
            $"RAM vật lý đã dùng {ram:0.#}% · mẫu hợp lệ trong 15 giây gần nhất.", "Áp lực bộ nhớ là một khả năng, chưa có bằng chứng game hay ứng dụng phải đọc bộ nhớ từ ổ đĩa.",
            "Lưu công việc, đóng một ứng dụng không cần thiết đang dùng nhiều RAM. Không đóng tác vụ Windows hoặc bảo mật.", "Lặp lại cùng thao tác; xem RAM khả dụng và độ mượt có cải thiện qua hai lượt không.", "Một số đo không chứng minh thiếu RAM kéo dài hay lỗi phần cứng.", Priority: 1));
        }
        if (Value("cpu.utilization") is >= 95 and <= 100 and var cpu)
        {
            result.Add(new("SYS-CPU-01", "CPU có tải cao lúc kiểm tra", "Một hoặc nhiều tác vụ đang dùng phần lớn khả năng xử lý. Đây chưa phải lỗi CPU.",
            $"CPU toàn hệ thống {cpu:0.#}% · mẫu hợp lệ trong 15 giây gần nhất.", "Có thể là công việc bạn đang chạy hoặc tác vụ nền; chưa xác định tác vụ gây chậm.",
            "Mở Tổng quan, đối chiếu tải CPU với bảng tiến trình và công việc bạn đang chạy. CPU N/A là chưa đo đủ; chỉ đóng ứng dụng bạn nhận biết sau khi lưu công việc.", "Lặp lại cùng thao tác khi tác vụ đó kết thúc; so độ phản hồi và tải CPU.", "Chưa chứng minh quá nhiệt, CPU yếu hay tải cao liên tục.", Priority: 1));
        }
        if (Value("storage.volume.capacity") is > 0 and var capacity && Value("storage.volume.available") is >= 0 and var free && free <= capacity && free / capacity < .1)
        {
            result.Add(new("SYS-SPACE-01", "Ổ Windows còn ít chỗ trống", "Ổ được giám sát còn dưới 10% dung lượng khả dụng cho tài khoản này.",
            $"Khả dụng {free:0.##} / {capacity:0.##} GiB theo nguồn dung lượng hiện có.", "Ít chỗ trống có thể cản trở cập nhật hoặc ghi dữ liệu; không đồng nghĩa SSD hỏng.",
            "Mở Phân tích ổ đĩa trong Nexalyt, quét ổ Windows rồi xem tệp/thư mục lớn. Chỉ chọn mục bạn nhận biết; xem trước và xác nhận riêng trước khi xóa.", "Kiểm tra lại dung lượng và thao tác bị lỗi sau khi chủ động giải phóng chỗ trống.", "Chưa có bằng chứng dung lượng là nguyên nhân của một lỗi cụ thể.", Priority: 2));
        }
        AddSensorFindings(result, sensors ?? [], storage ?? [], intelPackageC, now, cpuPackageSource);
        var events = (batch?.Events ?? []).Where(e => WindowsDiagnosticEvents.Category(e) is not null && e.At <= now &&
            (batch?.WindowStartUtc is not { } from || e.At >= from) && (batch?.WindowEndUtc is not { } to || e.At <= to)).ToArray();
        foreach (var group in events.GroupBy(e => (e.Channel, e.Provider, e.Id,
            Subject: e.SubjectKey ?? WindowsDiagnosticEvents.SafeName(e.Subject)?.ToUpperInvariant(),
            App: WindowsDiagnosticEvents.SafeName(e.Application)?.ToUpperInvariant(),
            Module: WindowsDiagnosticEvents.SafeName(e.Module)?.ToUpperInvariant(), Code: e.ErrorCode?.ToUpperInvariant())))
        {
            var latest = group.MaxBy(e => e.At)!;
            var categoryKey = WindowsDiagnosticEvents.Category(latest)!;
            var lastDay = group.Count(e => e.At >= now.AddHours(-24) && e.At <= now);
            var days = group.Select(e => e.At.ToLocalTime().Date).Distinct().Count();
            var related = events.Where(e => WindowsDiagnosticEvents.Category(e) is { } category && category != categoryKey &&
                Math.Abs((e.At - latest.At).TotalSeconds) <= 120).Take(4).ToArray();
            var context = related.Length == 0 ? "Chưa có nhóm sự kiện khác trong ±2 phút quanh mốc gần nhất ở phần log đã đọc."
                : "Quanh mốc gần nhất (±2 phút) còn có: " + string.Join(", ", related.Select(e => EventLabel(WindowsDiagnosticEvents.Category(e)!)).Distinct()) + ". Chỉ gần nhau về thời gian, chưa chứng minh liên quan hay nguyên nhân.";
            var detail = $"{group.Count()} sự kiện trong phần nhật ký đã đọc; {lastDay} trong 24 giờ gần nhất, xuất hiện trên {days} ngày; gần nhất {latest.At.ToLocalTime():dd/MM HH:mm:ss}. " + context + "\n" +
                string.Join("; ", group.OrderByDescending(e => e.At).Take(5).Select(e => $"{e.Channel} / {e.Provider} / ID {e.Id} / {e.At:O} · {e.Details}"));
            var (title, meaning, suspect, action, verify) = categoryKey switch
            {
                "powerlimit" => ("Firmware đã giới hạn tốc độ CPU", "Windows ghi nhận giới hạn từ firmware; chưa biết do nhiệt, công suất hay chính sách nguồn.", "Không suy throttling nhiệt từ Event37 hoặc một xung thấp.", "Đối chiếu nhiệt, xung và công suất trong Hardware Monitor tại cùng tải.", "Lặp lại cùng tác vụ; chỉ xác nhận loại giới hạn khi nguồn có cờ tương ứng."),
                "device" => ("Có dấu vết lỗi khởi tạo thiết bị", "Windows ghi nhận driver/thiết bị chưa khởi tạo hoặc phản hồi tại thời điểm đó.", "Event219 có thể thoáng qua lúc khởi động; không chứng minh driver hỏng.", "Chạy Chẩn đoán sâu để đối chiếu mã trạng thái thiết bị hiện tại; kiểm tra triệu chứng thực tế.", "So trạng thái hiện tại và bản ghi mới, không tự gỡ/cập nhật driver."),
                "memory" => ("Windows ghi nhận áp lực bộ nhớ", "Resource Exhaustion Detector đã ghi nhận thiếu tài nguyên tại thời điểm sự kiện.", "Không đồng nghĩa thanh RAM hỏng.", "Đối chiếu ứng dụng và hard page fault ở cùng tác vụ; lưu công việc trước khi đóng app.", "So cùng tải và lượng bộ nhớ khả dụng ở lần kiểm tra tiếp."),
                "memorytest" => ("Có kết quả kiểm tra bộ nhớ Windows", "Windows đã ghi một kết quả Memory Diagnostic; metadata ID chưa đủ để xác nhận kết quả của mọi thanh RAM.", "Không đọc toàn bộ payload hoặc coi bài ngắn là chứng minh RAM ổn định.", "Giữ kết quả gốc và đối chiếu bài kiểm tra phần cứng có phạm vi rõ ràng.", "Xem lỗi lặp lại, cấu hình và thời lượng; không tự khởi động lại để chạy kiểm tra."),
                "integrity" => ("Servicing ghi nhận lỗi thành phần Windows", "Có bản ghi lỗi servicing trong khoảng đã đọc.", "Chưa xác nhận hỏng tệp hiện tại; lỗi cũ có thể đã được giải quyết.", "Mở kiểm tra SFC/DISM chỉ xác minh trong Nexalyt, không tự sửa.", "Lưu output chính thức và đối chiếu lượt kiểm tra mới."),
                "startup" => ("Có dữ liệu thời gian khởi động/tắt máy", "Diagnostics Performance ghi nhận một pha khởi động hoặc độ trễ thành phần.", "Không gán lỗi chỉ vì có Event100; cấu hình và cold/fast boot có ảnh hưởng.", "So các lần khởi động tương đương và ứng dụng/dịch vụ liên quan.", "Không tắt mục khởi động chỉ từ một sự kiện; đối chiếu nhiều lượt."),
                "wer" => ("Có báo cáo Windows Error Reporting", "WER ghi nhận báo cáo; có thể trùng crash đã có trong Application Error.", "Không cộng nhóm WER và Application Error thành hai sự cố độc lập.", "Đối chiếu cùng mốc với crash/minidump hoặc báo cáo WinDbg trong Chẩn đoán sâu.", "Giữ bằng chứng gốc; tên module trong báo cáo chưa phải nguyên nhân chắc chắn."),
                "restart" => ("Windows ghi nhận tắt máy không đúng cách", "Có lần Windows khởi động lại mà không xác nhận được tắt máy bình thường.", "Mất điện, giữ nút nguồn, treo máy hoặc crash đều có thể tạo dấu hiệu này. ID 41 không chứng minh bộ nguồn hỏng.", "Đối chiếu thời điểm đó với việc mất nguồn, giữ nút nguồn hoặc máy tự khởi động lại. Lưu công việc trước khi thử lại tác vụ liên quan.", "Ghi thời điểm nếu tái diễn và đối chiếu sự kiện crash cùng lúc; không cố gây mất điện để thử."),
                "crash" => ("Có dấu vết Windows gặp lỗi nghiêm trọng", "Nhật ký có báo cáo lỗi hệ thống, nhưng chưa phân tích dump.", "Có thể liên quan driver, phần cứng hoặc phần mềm; metadata chưa xác định thủ phạm.", "Ghi lại thao tác trước khi máy lỗi và mã lỗi nếu màn hình có hiển thị. Giữ lại báo cáo crash, không xóa log.", "Kiểm tra có tái diễn ở cùng tác vụ và thời điểm hay không; cần phân tích dump riêng để khoanh vùng."),
                "display" => ("Driver hiển thị từng phải phục hồi", "Windows đã ghi nhận việc khôi phục hiển thị sau khi driver không phản hồi.", "Đây là hiện tượng phục hồi, chưa chứng minh GPU hỏng hoặc một phiên bản driver cụ thể có lỗi.", "Ghi cảnh chơi/ứng dụng đang chạy và thời điểm màn hình đen hoặc nháy; kiểm tra có lặp lại trong cùng điều kiện không.", "Đo lại cùng cảnh, đối chiếu thời điểm sự kiện mới với benchmark; chưa tự cập nhật hay thay driver."),
                "storage" => ("Có sự kiện cần kiểm tra đường lưu trữ", "Windows ghi nhận lỗi, lần thử lại hoặc mất kết nối trên đường lưu trữ.", "Có thể từ thiết bị, kết nối, controller hoặc phần mềm; chưa ánh xạ được sự kiện đến ổ vật lý nào.", "Sao lưu tệp quan trọng trước nếu còn truy cập được; đối chiếu thời điểm lỗi và tình trạng từng ổ trong Hardware Monitor.", "Kiểm tra sự kiện có tiếp tục xuất hiện sau thao tác bình thường không; không chạy ghi tải nặng hay tự repair."),
                "hardware" => ("Windows ghi nhận sự kiện phần cứng WHEA", "Có báo cáo WHEA trong nhật ký; chưa đọc dữ liệu chi tiết của báo cáo.", "Có thể là lỗi đã được sửa hoặc lỗi nghiêm trọng tùy bản ghi. Chưa xác định CPU, RAM, PCIe hay thiết bị cụ thể.", "Ghi thời điểm, tác vụ và triệu chứng. Không tự chỉnh BIOS, điện áp hay thay phần cứng từ riêng dấu hiệu này.", "Cần đối chiếu nội dung WHEA và lỗi cùng thời điểm trong lượt điều tra tiếp theo."),
                "service" => ("Có dịch vụ không khởi động hoặc dừng bất thường", "Service Control Manager ghi nhận lỗi hoạt động dịch vụ.", "Một bản ghi chưa cho biết dịch vụ nào nên tắt; không tự đổi kiểu khởi động.", "Mở Dịch vụ & Tác vụ trong Nexalyt, đối chiếu trạng thái và phụ thuộc trước khi thao tác.", "Sau thao tác đã xác nhận, đọc lại nhật ký và kiểm tra chức năng phụ thuộc."),
                "task" => ("Có tác vụ không khởi chạy được", "Task Scheduler ghi nhận lỗi khởi chạy tác vụ.", "Không suy rằng tác vụ là rác hoặc nên vô hiệu hóa từ riêng mã sự kiện.", "Mở Dịch vụ & Tác vụ trong Nexalyt, xem điều kiện chạy và trạng thái tác vụ trước khi quyết định.", "Kiểm tra lần chạy kế tiếp và lỗi mới; không tự chạy tác vụ từ trang chẩn đoán."),
                "network" => ("Có lần phân giải DNS bị hết thời gian", "Windows ghi nhận một lần chờ phân giải tên.", "Có thể do kết nối, máy chủ DNS hoặc dịch vụ đích; không chứng minh card mạng hỏng.", "Mở công cụ Windows trong Nexalyt, kiểm tra triệu chứng trước khi cân nhắc thao tác DNS.", "Thử lại cùng ứng dụng và đối chiếu thời điểm lỗi mới; không tự đổi DNS hoặc reset mạng."),
                "update" => ("Windows Update ghi nhận lỗi", "Có sự kiện lỗi từ Windows Update trong phạm vi đã đọc.", "Metadata chưa cho biết toàn bộ nguyên nhân cập nhật thất bại; không mặc định cần reset Update.", "Mở công cụ Windows trong Nexalyt và xem lựa chọn kiểm tra trước khi sửa.", "Đối chiếu sự kiện mới sau khi chủ động kiểm tra; không tự cài hoặc gỡ bản cập nhật."),
                _ => ("Có ứng dụng từng bị lỗi hoặc không phản hồi", "Nhật ký ghi nhận crash hoặc treo ứng dụng trong khoảng đã đọc.", "Chưa thu tên ứng dụng hoặc nội dung lỗi, nên chưa biết có liên quan ứng dụng bạn đang điều tra.", "Ghi tên ứng dụng và thời điểm bạn gặp lỗi; thử mở lại sau khi lưu công việc, kiểm tra thao tác có tái hiện không.", "Đối chiếu lỗi mới với cùng thao tác và thời điểm; chưa gỡ ứng dụng hoặc kết luận xung đột.")
            };
            if (HasBugcheck(latest))
            {
                title = "Windows ghi nhận mã dừng hệ thống";
                meaning = "Bản ghi tắt máy có mã dừng " + latest.ErrorCode + "; chưa xác định tác nhân gây lỗi.";
                suspect = "Mã dừng cho biết Windows đã gặp Stop error; chưa chứng minh driver, RAM hoặc phần cứng nào là nguyên nhân.";
                action = "Giữ lại mã dừng và báo cáo crash; đối chiếu tác vụ, thời điểm và lỗi lặp lại trước khi cân nhắc sửa.";
                verify = "Kiểm tra mã dừng có tái diễn khi dùng bình thường; không cố gây crash để thử.";
            }
            else if (categoryKey == "hardware" && latest.Id is 17 or 19)
            {
                title = "Windows ghi nhận cảnh báo WHEA đã được sửa";
                meaning = "Có bản ghi WHEA loại corrected; vẫn cần theo dõi tái diễn và triệu chứng.";
                suspect = "Bản ghi đã được sửa không tự chứng minh thiết bị đang hỏng. Metadata này chưa xác định mức ảnh hưởng thực tế.";
                action = "Đối chiếu thời điểm với giật, treo hoặc lỗi khác; ưu tiên điều tra nếu cảnh báo tiếp tục lặp lại. Không tự chỉnh BIOS hoặc điện áp.";
            }
            if (categoryKey == "application" && latest.Application is { } application)
            {
                title = application + (latest.Id == 1002 ? " không phản hồi" : " bị lỗi") + " · " +
                    (latest.Module ?? "chưa rõ module") + " · " + (latest.ErrorCode ?? "chưa rõ mã");
                meaning = "Windows đã xác định ứng dụng trong báo cáo. " + latest.Details + ".";
                suspect = "Module là nơi Windows ghi nhận lỗi, chưa phải thủ phạm. KERNELBASE/ntdll hoặc mã truy cập bộ nhớ không chứng minh Windows hay RAM hỏng.";
                action = "Lưu công việc rồi thử lại đúng thao tác trong " + application + "; ghi thời điểm và kiểm tra lỗi có lặp lại với cùng module/mã không. Chưa cần gỡ ứng dụng hay thay driver.";
                verify = "Lặp lại đúng thao tác trong " + application + "; đối chiếu lỗi mới với " +
                    (latest.Module is { } module ? "module " + module : "module chưa được báo") +
                    (latest.ErrorCode is { } code ? ", mã " + code : ", mã lỗi chưa được báo") +
                    ". Chỉ khi cùng dấu hiệu lặp lại mới củng cố nghi vấn; không gộp mọi crash của ứng dụng thành một lỗi.";
            }
            if (latest.Subject is { } subject) { title += " · " + subject; }
            result.Add(new("WIN-" + categoryKey.ToUpperInvariant() + "-" + latest.Provider + "-" + latest.Id + "-" + group.Key.Subject + "-" + group.Key.App + "-" + group.Key.Module + "-" + group.Key.Code, title, meaning + $" Trong phần đã đọc: {group.Count()} lần cùng nhóm lỗi, {lastDay} lần trong 24 giờ qua; gần nhất {latest.At.ToLocalTime():dd/MM HH:mm}.", detail + "\n" + batch?.Coverage + (batch?.WindowEndUtc is { } readAt ? $" · Lần đọc UTC {readAt:O}" : ""), suspect + " " + context, action, verify,
                "Tên ứng dụng/module và mã chỉ hiển thị khi Windows cung cấp. Không phân tích dump hoặc xác nhận nguyên nhân; không ánh xạ ổ/GPU từ riêng log.", "Sự kiện đã ghi nhận · nguyên nhân chưa xác nhận", Priority: categoryKey is "startup" or "memorytest" ? 0 : lastDay > 0 ? HasBugcheck(latest) ? 4 : categoryKey switch { "crash" => 4, "hardware" when latest.Id is 17 or 19 => 1, "hardware" or "storage" => 3, "display" => 2, _ => 1 } : 1) { LastObservedUtc = latest.At, Occurrences = group.Count() });
        }
        if (batch is { MissingChannel: true } or { Truncated: true })
        {
            result.Add(new("SYS-LOG-LIMIT", "Nhật ký mới bao phủ một phần", "Kết quả chỉ dùng phần đã đọc; thiếu bản ghi không đồng nghĩa không có lỗi.",
                batch.Coverage, "Chưa thể loại trừ lỗi trong phần nguồn không truy cập được hoặc vượt giới hạn.",
                "Ghi thời điểm gặp lỗi rồi đọc lại nhật ký bằng quyền thường. Giữ các giới hạn đã báo; không tự nâng quyền hay xóa log.",
                "So nguồn đã đọc và khoảng thời gian với lần trước; chỉ so số lỗi khi phạm vi tương đương.", "Bộ lọc giới hạn khoảng ngày đã chọn và số bản ghi; không phải kiểm tra toàn bộ Windows.", "Giới hạn nguồn dữ liệu"));
        }
        if (result.Count == 0)
        {
            result.Add(new("SYS-EVIDENCE", "Chưa có dấu hiệu đủ để kết luận", "Phần dữ liệu hiện có chưa cho thấy vấn đề theo các quy tắc đang hỗ trợ. Đây không phải chứng nhận máy hoàn toàn khỏe.",
            batch?.Coverage ?? "Nhật ký Windows chưa được đọc. Chỉ xem các số đo Live còn mới; không tự lấy lại cảm biến.", "Nếu bạn vẫn gặp chậm, treo hoặc lỗi, cần thu đúng lúc xuất hiện triệu chứng.", "Để kiểm tra tải máy, mở Tổng quan, lặp lại thao tác gây chậm rồi quay lại bấm Kiểm tra Windows. Nếu game giật, dùng Gaming Lab.", "Ghi thời điểm và so cùng thao tác qua hai lượt. Dùng nhật ký Windows để đối chiếu crash/khởi động lại khi được đọc.", "Chưa đánh giá đầy đủ driver, mạng, bộ nhớ lỗi, BSOD hoặc toàn bộ thiết bị.", "Chưa đủ bằng chứng"));
        }
        return result.OrderByDescending(finding => finding.Priority).ToArray();
    }

    internal static IReadOnlyList<DiagnosticFinding> Game(GamingSessionView session, GamingStreamView stream, DiagnosticEventBatch? batch = null)
    {
        var spikes = GamingDiagnosis.Spikes(session, stream);
        var findings = spikes.Take(8).Select((s, index) => new DiagnosticFinding("GAME-SPIKE", $"Khựng tại {s.Position} · {s.Frametime}", s.Summary,
            s.NearbyHardware + "\n" + s.Interpretation + "\n" + SpikeEventContext(session, stream, index, batch), s.Suspected, s.FirstStep,
            s.Verification, s.Missing + " " + SpikeEventContext(session, stream, index, batch), "Khung chậm đã đo · nguyên nhân chưa xác nhận")).ToList();
        if (findings.Count == 0)
        {
            findings.Add(new("GAME-OVERVIEW", "Đánh giá khoảng chơi đã chọn", session.Trace.HasKnownLoss || session.Trace.LimitReached
                ? "Phiên này thiếu dữ liệu để đánh giá đáng tin cậy; nên đo lại trước khi quy nguyên nhân hoặc thay cài đặt."
                : GamingDiagnosis.Patterns(stream.Stream).Count > 0 ? "Nhịp hình ảnh có biến động trong một số đoạn. Cần đối chiếu đúng cảnh chơi, chưa thể kết luận thiết bị gây chậm."
                : "Chưa thấy mốc khựng bất thường theo tiêu chí hiện tại trong đoạn đang xem. Điều này không bảo đảm những cảnh khác đều mượt.",
            GamingDiagnosis.Describe(session, stream) + $"\n{stream.Metrics?.Intervals:N0} khoảng khung · {session.Hardware.Count} mẫu cảm biến · {session.Processes.Count} mẫu tiến trình. {session.Quality}",
            "Không có mốc chi tiết không đồng nghĩa mọi cảnh đều mượt. Dữ liệu mất/thiếu có thể giới hạn đánh giá.",
            "Nếu vẫn thấy giật, đo lại đúng cảnh đó, giữ cài đặt và thời lượng. Nhớ thời điểm xảy ra rồi chọn khoảng đó ở Gaming Lab; đừng thay nhiều thiết lập cùng lúc.",
            "Đo đúng cảnh bạn thấy giật; giữ thiết lập và thời lượng, chọn khoảng gameplay tương đương để so sánh.",
            "Nguồn cảm biến và bộ đếm thiếu giữ nguyên trạng thái; chưa có bằng chứng Windows cùng thời điểm.", "Theo dữ liệu phiên · không suy nguyên nhân"));
        }
        if (session.CaptureStartUtc is null || session.ClockUncertaintySeconds is null)
        {
            findings.Add(new("GAME-CLOCK", "Chưa ghép giờ Windows với phiên này", "Phiên này chưa có mốc UTC bắt đầu được kiểm tra; không dùng giờ lưu tệp để đoán giờ xảy ra giật.",
                "Archive cũ vẫn giữ nguyên FPS/frametime/cảm biến. Thời điểm tạo bản ghi không chứng minh thời điểm bắt đầu capture.",
                "Chưa thể gán sự kiện crash/driver Windows cho các spike trong phiên này.",
                "Ở lượt benchmark tiếp theo, Nexalyt sẽ lưu mốc thời gian mới khi kiểm tra đồng hồ thành công. Không cần sửa giờ Windows hoặc đo lại chỉ để lấp dữ liệu cũ.",
                "Sau phiên mới, mở lại .nxbench và đọc trạng thái đối chiếu thời gian. Sự kiện gần spike vẫn chỉ là một dấu hiệu để kiểm tra thêm.",
                "Thiếu ánh xạ UTC đáng tin cậy cho phiên cũ.", "Thiếu dữ liệu thời gian"));
        }
        if (session.CaptureStartUtc is { } utc && session.ClockUncertaintySeconds is { } uncertainty && stream.Metrics is { } valid)
        {
            findings.Add(new("GAME-WINDOWS", "Đối chiếu nhật ký trong khoảng chơi", "Kiểm tra Windows có ghi nhận lỗi quanh khoảng đang phân tích; không coi trùng thời gian là nguyên nhân.",
                EventContext(utc, stream.Stream.AnalysisStartSeconds ?? 0, stream.Stream.AnalysisEndSeconds ?? (stream.Stream.Timeline.Length > 0 ? stream.Stream.Timeline[^1].EndSeconds : session.DurationSeconds), uncertainty, batch, stream.Stream.Application),
                "Chỉ sự kiện có thêm định danh phù hợp mới giúp khoanh vùng; log không thấy lỗi cũng không loại trừ vấn đề.",
                "Nếu game khựng, chọn đúng đoạn ở Gaming Lab rồi đối chiếu bằng chứng của spike.", "Đo lại cùng cảnh và so thời điểm, loại lỗi và ứng dụng liên quan.",
                "Bộ lọc giới hạn, độ trễ ghi log và sai số ánh xạ vẫn được công bố.", "Đối chiếu thời gian · chưa suy nguyên nhân"));
        }
        return findings;
    }

    internal static string EventLabel(string category) => category switch
    {
        "service" => "lỗi dịch vụ", "task" => "lỗi tác vụ", "network" => "DNS hết thời gian", "update" => "lỗi Windows Update",
        "restart" => "tắt máy không đúng cách",
        "crash" => "báo cáo lỗi Windows",
        "display" => "phục hồi driver hiển thị",
        "storage" => "sự kiện lưu trữ",
        "hardware" => "báo cáo WHEA",
        _ => "crash/treo ứng dụng"
    };

    internal static string SpikeEventContext(GamingSessionView session, GamingStreamView stream, int index, DiagnosticEventBatch? batch)
    {
        if (session.CaptureStart is not { } start || session.CaptureStartUtc is null || session.ClockUncertaintySeconds is not { } error ||
            !double.IsFinite(error) || error is < 0 or > 2 || stream.Metrics is not { } metrics || index < 0 || index >= metrics.FirstSpikes.Count)
        { return "Chưa đủ mốc UTC đã kiểm tra để đối chiếu sự kiện Windows với spike này."; }
        var frame = metrics.FirstSpikes[index];
        var seconds = global::System.Diagnostics.Stopwatch.GetElapsedTime(start, frame.Qpc).TotalSeconds;
        return EventContext(session.CaptureStartUtc.Value, seconds, seconds + frame.Milliseconds / 1000, error, batch, stream.Stream.Application);
    }

    internal static string EventContext(DateTimeOffset captureStartUtc, double startSeconds, double endSeconds, double error, DiagnosticEventBatch? batch, string? application = null)
    {
        if (!double.IsFinite(startSeconds) || !double.IsFinite(endSeconds) || !double.IsFinite(error) || startSeconds < 0 || endSeconds < startSeconds || error is < 0 or > 2 ||
            endSeconds + 2 + error > (DateTimeOffset.MaxValue - captureStartUtc).TotalSeconds || startSeconds - 2 - error < (DateTimeOffset.MinValue - captureStartUtc).TotalSeconds)
        { return "Mốc thời gian không hợp lệ; không đối chiếu Windows."; }
        if (batch?.WindowStartUtc is not { } windowStart || batch.WindowEndUtc is not { } windowEnd)
        { return "Nhật ký Windows chưa có khoảng đọc xác nhận; chưa đối chiếu được."; }
        var at = captureStartUtc.AddSeconds(startSeconds);
        var end = captureStartUtc.AddSeconds(endSeconds);
        if (at < windowStart || end > windowEnd)
        { return "Spike nằm ngoài khoảng nhật ký đã đọc; không suy Windows không có lỗi."; }
        var nearby = batch.Events.Where(e => WindowsDiagnosticEvents.Category(e) is not null && e.At >= windowStart && e.At <= windowEnd && e.At >= at.AddSeconds(-2 - error) && e.At <= end.AddSeconds(2 + error)).OrderBy(e => e.At).ToArray();
        var scope = $"Khung UTC {at:O}–{end:O}; tìm trong ±2 giây cộng sai số ánh xạ {error:0.##} giây. ";
        var quality = batch.Truncated || batch.MissingChannel ? " Nhật ký bị giới hạn/thiếu kênh nên không đủ để loại trừ sự kiện khác." : " Không thấy sự kiện không loại trừ lỗi ngoài bộ lọc hoặc log được ghi trễ.";
        if (at.AddSeconds(-2 - error) < windowStart || end.AddSeconds(2 + error) > windowEnd)
        { quality += " Cửa sổ tìm kiếm chạm biên phần log đã đọc; chưa bao phủ đủ vùng lân cận."; }
        var app = WindowsDiagnosticEvents.SafeName(application);
        string Relation(WindowsDiagnosticEvent e) => WindowsDiagnosticEvents.Category(e) != "application"
            ? "Sự kiện hệ thống · chưa gắn được với thiết bị của game"
            : e.Application is null || app is null ? "Ứng dụng chưa đủ định danh"
            : string.Equals(WindowsDiagnosticEvents.SafeName(e.Application), app, StringComparison.OrdinalIgnoreCase)
                ? "Trùng tên game · chưa xác nhận cùng tiến trình" : "Ứng dụng khác · chưa có bằng chứng liên quan game";
        return scope + (nearby.Length == 0 ? "Không thấy sự kiện trong phần log được đọc quanh khung này." :
            $"Có {nearby.Length} bản ghi quanh khung: " + string.Join("; ", nearby.OrderBy(e => WindowsDiagnosticEvents.Category(e) == "application" &&
                string.Equals(WindowsDiagnosticEvents.SafeName(e.Application), app, StringComparison.OrdinalIgnoreCase) ? 0 : 1).Take(5)
                .Select(e => $"{Relation(e)} · {EventLabel(WindowsDiagnosticEvents.Category(e)!)} · {e.At.ToLocalTime():HH:mm:ss} · {e.Provider}/{e.Id}" +
                    (e.Details.Length > 0 ? " · " + e.Details : ""))) + ". Tên giống nhau hoặc chỉ trùng thời gian không chứng minh nguyên nhân; chưa ánh xạ log đến GPU/ổ của game.") + quality;
    }

    private static void AddSensorFindings(List<DiagnosticFinding> findings, IReadOnlyList<PerformanceCounterReading> sensors,
        IReadOnlyList<MetricCard> storage, double? intelPackageC, DateTimeOffset now, string? cpuPackageSource)
    {
        var temperatures = sensors.Where(s => s.Kind is PerformanceCounterKind.ExternalCpuPackageTemperature or
            PerformanceCounterKind.NvidiaTemperature or PerformanceCounterKind.NvidiaNvapiCoreTemperature &&
            s.Measurement.Quality == MeasurementQuality.Measured && s.Measurement.Value is > 0 and <= 150 &&
            now - s.Measurement.TimestampUtc is var age && age >= TimeSpan.Zero && age <= TimeSpan.FromSeconds(15))
            .Select(s => (Cpu: s.Kind == PerformanceCounterKind.ExternalCpuPackageTemperature, Value: s.Measurement.Value!.Value,
                Source: s.Measurement.Source + " · " + s.Alias)).ToList();
        if (intelPackageC is > 0 and <= 150) { temperatures.RemoveAll(t => t.Cpu); temperatures.Add((true, intelPackageC.Value, (cpuPackageSource ?? "Nguồn CPU package") + " · mẫu còn mới")); }
        foreach (var item in temperatures.Where(t => t.Value >= (t.Cpu ? 90 : 85)).Take(4))
        {
            var device = item.Cpu ? "CPU" : "GPU";
            findings.Add(new("SYS-THERMAL", "Nhiệt " + device + " đáng theo dõi", $"Nguồn đo báo {item.Value:0.#} °C tại lần phân tích.",
                $"{device}: {item.Value:0.#} °C · {item.Source}. Mốc gợi ý theo dõi: CPU90/GPU85°C, không phải giới hạn riêng của thiết bị.",
                "Nhiệt có thể liên quan độ mượt, nhưng một mẫu chưa chứng minh máy quá nhiệt hoặc bị hạ xung do nhiệt.",
                "Đặt máy nơi thoáng, kiểm tra đường thoát gió không bị che; đối chiếu nhiệt và xung trong Hardware Monitor khi lặp lại tác vụ bình thường.",
                "So cùng tác vụ và thời lượng; xem nhiệt, xung hiệu dụng và triệu chứng có đổi cùng nhau qua hai lượt. Không thay điện áp, BIOS hay chạy tải nặng để thử.",
                "Thiếu giới hạn nhiệt theo model và cờ throttling đồng thời. Mốc gợi ý không kết luận phần cứng hỏng.", Priority: 2));
        }
        foreach (var card in storage.Where(c => c.Quality == MeasurementQuality.Measured && c.Observation is { } o && o.Measurement.TimestampUtc <= now &&
            (c.Capability.MetricId is "storage.windows.disk.health" or "storage.windows.nvme.health" && c.NumericValue is 1 or 2 ||
             c.Capability.MetricId == "storage.nvme.critical.warning" && c.NumericValue > 0)).Take(4))
        {
            findings.Add(new("SYS-STORAGE-HEALTH", "Nguồn sức khỏe ổ đĩa có cảnh báo", "Ảnh chụp đã thu có trạng thái cần kiểm tra; chưa kết luận ổ sắp hỏng.",
                $"{card.Capability.MetricId}={card.NumericValue} · {card.Observation!.Measurement.Source} · UTC {card.Observation.Measurement.TimestampUtc:O}. Đây là ảnh chụp đầu phiên, không phải kiểm tra mới.",
                "Cảnh báo do nguồn báo là bằng chứng; nguyên nhân, thiết bị gây chậm và tình trạng hiện tại cần đối chiếu thêm.",
                "Ưu tiên sao lưu tệp quan trọng nếu còn truy cập được, rồi xem đúng ổ và nguồn trong Hardware Monitor; không tự chạy sửa hay ghi tải nặng.",
                "Đối chiếu ảnh chụp mới ở lần mở giám sát tiếp theo và sự kiện lưu trữ cùng tác vụ. Không dùng dung lượng trống để kết luận sức khỏe SSD.",
                "Ảnh chụp có thể đã cũ; chưa ánh xạ một sự kiện Windows tới ổ này và chưa có kiểm tra toàn bộ bề mặt lưu trữ.", "Cảnh báo nguồn đã ghi nhận · nguyên nhân chưa xác nhận", Priority: 4));
        }
    }
}

using Nexalyt.Domain;

namespace Nexalyt.Desktop;

internal sealed record DiagnosticFinding(string Rule, string Title, string Summary, string Evidence,
    string Suspected, string FirstStep, string Verify, string Missing, string Confidence = "Có dấu hiệu · chưa xác định nguyên nhân")
{
    public string Badge => Confidence;
    // UI Automation fallback must not stringify every evidence/technical field for each row.
    public override string ToString() => Title;
}

internal static class DiagnosticsAnalysis
{
    internal static IReadOnlyList<DiagnosticFinding> System(IReadOnlyList<MetricCard> cards, DiagnosticEventBatch? batch, DateTimeOffset now)
    {
        var result = new List<DiagnosticFinding>();
        double? Value(string id) => cards.FirstOrDefault(c => c.Capability.MetricId == id && c.Quality == MeasurementQuality.Measured &&
            c.Observation is { } o && now - o.Measurement.TimestampUtc >= TimeSpan.Zero && now - o.Measurement.TimestampUtc <= TimeSpan.FromSeconds(15))?.NumericValue;
        if (Value("memory.physical.used.percent") is >= 90 and var ram)
        {
            result.Add(new("SYS-RAM-01", "RAM đang được dùng nhiều", "Máy có ít khoảng trống bộ nhớ tại lần kiểm tra này; có thể khó chuyển ứng dụng mượt.",
            $"RAM vật lý đã dùng {ram:0.#}% · mẫu hợp lệ trong 15 giây gần nhất.", "Áp lực bộ nhớ là một khả năng, chưa có bằng chứng game hay ứng dụng phải đọc bộ nhớ từ ổ đĩa.",
            "Lưu công việc, đóng một ứng dụng không cần thiết đang dùng nhiều RAM. Không đóng tác vụ Windows hoặc bảo mật.", "Lặp lại cùng thao tác; xem RAM khả dụng và độ mượt có cải thiện qua hai lượt không.", "Một số đo không chứng minh thiếu RAM kéo dài hay lỗi phần cứng."));
        }
        if (Value("cpu.utilization") is >= 95 and var cpu)
        {
            result.Add(new("SYS-CPU-01", "CPU có tải cao lúc kiểm tra", "Một hoặc nhiều tác vụ đang dùng phần lớn khả năng xử lý. Đây chưa phải lỗi CPU.",
            $"CPU toàn hệ thống {cpu:0.#}% · mẫu hợp lệ trong 15 giây gần nhất.", "Có thể là công việc bạn đang chạy hoặc tác vụ nền; chưa xác định tác vụ gây chậm.",
            "Mở Tổng quan, xem tiến trình CPU cao và kiểm tra đó có phải công việc bạn đang cần. Chỉ đóng ứng dụng không cần thiết sau khi lưu công việc.", "Lặp lại cùng thao tác khi tác vụ đó kết thúc; so độ phản hồi và tải CPU.", "Chưa chứng minh quá nhiệt, CPU yếu hay tải cao liên tục."));
        }
        if (Value("storage.volume.capacity") is > 0 and var capacity && Value("storage.volume.available") is >= 0 and var free && free <= capacity && free / capacity < .1)
        {
            result.Add(new("SYS-SPACE-01", "Ổ Windows còn ít chỗ trống", "Ổ được giám sát còn dưới 10% dung lượng khả dụng cho tài khoản này.",
            $"Khả dụng {free:0.##} / {capacity:0.##} GiB theo nguồn dung lượng hiện có.", "Ít chỗ trống có thể cản trở cập nhật hoặc ghi dữ liệu; không đồng nghĩa SSD hỏng.",
            "Kiểm tra mục Storage trong Settings Windows; chuyển tệp cá nhân đã xác định sang nơi khác khi bạn đồng ý. Nexalyt chưa tự xóa gì.", "Kiểm tra lại dung lượng và thao tác bị lỗi sau khi chủ động giải phóng chỗ trống.", "Chưa có bằng chứng dung lượng là nguyên nhân của một lỗi cụ thể."));
        }
        foreach (var group in (batch?.Events ?? []).Where(e => WindowsDiagnosticEvents.Category(e) is not null).GroupBy(e => WindowsDiagnosticEvents.Category(e) == "application" && e.Application is { } app ? "application:" + app.ToUpperInvariant() + ":" + e.Id : WindowsDiagnosticEvents.Category(e)!))
        {
            var latest = group.MaxBy(e => e.At)!;
            var categoryKey = WindowsDiagnosticEvents.Category(latest)!;
            var lastDay = group.Count(e => e.At >= now.AddHours(-24) && e.At <= now);
            var days = group.Select(e => e.At.ToLocalTime().Date).Distinct().Count();
            var related = (batch?.Events ?? []).Where(e => WindowsDiagnosticEvents.Category(e) is { } category && category != categoryKey &&
                Math.Abs((e.At - latest.At).TotalSeconds) <= 120).Take(4).ToArray();
            var context = related.Length == 0 ? "Chưa có nhóm sự kiện khác trong ±2 phút quanh mốc gần nhất ở phần log đã đọc."
                : "Quanh mốc gần nhất (±2 phút) còn có: " + string.Join(", ", related.Select(e => EventLabel(WindowsDiagnosticEvents.Category(e)!)).Distinct()) + ". Chỉ gần nhau về thời gian, chưa chứng minh liên quan hay nguyên nhân.";
            var detail = $"{group.Count()} sự kiện trong phần nhật ký đã đọc; {lastDay} trong 24 giờ gần nhất, xuất hiện trên {days} ngày; gần nhất {latest.At.ToLocalTime():dd/MM HH:mm:ss}. " + context + "\n" +
                string.Join("; ", group.Take(5).Select(e => $"{e.Channel} / {e.Provider} / ID {e.Id} / {e.At:O} · {e.Details}"));
            var (title, meaning, suspect, action, verify) = categoryKey switch
            {
                "restart" => ("Windows ghi nhận tắt máy không đúng cách", "Có lần Windows khởi động lại mà không xác nhận được tắt máy bình thường.", "Mất điện, giữ nút nguồn, treo máy hoặc crash đều có thể tạo dấu hiệu này. ID 41 không chứng minh bộ nguồn hỏng.", "Nhớ lại thời điểm đó: bạn chủ động giữ nút nguồn hay máy tự khởi động lại? Lưu công việc trước khi thử lại tác vụ liên quan.", "Ghi thời điểm nếu tái diễn và đối chiếu sự kiện crash cùng lúc; không cố gây mất điện để thử."),
                "crash" => ("Có dấu vết Windows gặp lỗi nghiêm trọng", "Nhật ký có báo cáo lỗi hệ thống, nhưng chưa phân tích dump.", "Có thể liên quan driver, phần cứng hoặc phần mềm; metadata chưa xác định thủ phạm.", "Ghi lại thao tác trước khi máy lỗi và mã lỗi nếu màn hình có hiển thị. Giữ lại báo cáo crash, không xóa log.", "Kiểm tra có tái diễn ở cùng tác vụ và thời điểm hay không; cần phân tích dump riêng để khoanh vùng."),
                "display" => ("Driver hiển thị từng phải phục hồi", "Windows đã ghi nhận việc khôi phục hiển thị sau khi driver không phản hồi.", "Đây là hiện tượng phục hồi, chưa chứng minh GPU hỏng hoặc một phiên bản driver cụ thể có lỗi.", "Ghi cảnh chơi/ứng dụng đang chạy và thời điểm màn hình đen hoặc nháy; kiểm tra có lặp lại trong cùng điều kiện không.", "Đo lại cùng cảnh, đối chiếu thời điểm sự kiện mới với benchmark; chưa tự cập nhật hay thay driver."),
                "storage" => ("Có sự kiện cần kiểm tra đường lưu trữ", "Windows ghi nhận lỗi, lần thử lại hoặc mất kết nối trên đường lưu trữ.", "Có thể từ thiết bị, kết nối, controller hoặc phần mềm; chưa ánh xạ được sự kiện đến ổ vật lý nào.", "Sao lưu tệp quan trọng trước nếu còn truy cập được; đối chiếu thời điểm lỗi và tình trạng từng ổ trong Hardware Monitor.", "Kiểm tra sự kiện có tiếp tục xuất hiện sau thao tác bình thường không; không chạy ghi tải nặng hay tự repair."),
                "hardware" => ("Windows ghi nhận sự kiện phần cứng WHEA", "Có báo cáo WHEA trong nhật ký; chưa đọc dữ liệu chi tiết của báo cáo.", "Có thể là lỗi đã được sửa hoặc lỗi nghiêm trọng tùy bản ghi. Chưa xác định CPU, RAM, PCIe hay thiết bị cụ thể.", "Ghi thời điểm, tác vụ và triệu chứng. Không tự chỉnh BIOS, điện áp hay thay phần cứng từ riêng dấu hiệu này.", "Cần đối chiếu nội dung WHEA và lỗi cùng thời điểm trong lượt điều tra tiếp theo."),
                _ => ("Có ứng dụng từng bị lỗi hoặc không phản hồi", "Nhật ký ghi nhận crash hoặc treo ứng dụng trong khoảng đã đọc.", "Chưa thu tên ứng dụng hoặc nội dung lỗi, nên chưa biết có liên quan ứng dụng bạn đang điều tra.", "Ghi tên ứng dụng và thời điểm bạn gặp lỗi; thử mở lại sau khi lưu công việc, kiểm tra thao tác có tái hiện không.", "Đối chiếu lỗi mới với cùng thao tác và thời điểm; chưa gỡ ứng dụng hoặc kết luận xung đột.")
            };
            if (categoryKey == "application" && latest.Application is { } application)
            {
                title = application + (latest.Id == 1002 ? " từng không phản hồi" : " từng bị đóng do lỗi");
                meaning = "Windows đã xác định ứng dụng trong báo cáo. " + latest.Details + ".";
                suspect = "Module là nơi Windows ghi nhận lỗi, chưa phải thủ phạm. KERNELBASE/ntdll hoặc mã truy cập bộ nhớ không chứng minh Windows hay RAM hỏng.";
                action = "Lưu công việc rồi thử lại đúng thao tác trong " + application + "; ghi thời điểm và kiểm tra lỗi có lặp lại với cùng module/mã không. Chưa cần gỡ ứng dụng hay thay driver.";
            }
            result.Add(new("WIN-" + group.Key.ToUpperInvariant(), title, meaning + $" Trong phần đã đọc: {group.Count()} lần, {lastDay} lần trong 24 giờ qua; gần nhất {latest.At.ToLocalTime():dd/MM HH:mm}.", detail, suspect + " " + context, action, verify,
                "Tên ứng dụng/module và mã chỉ hiển thị khi Windows cung cấp. Không phân tích dump hoặc xác nhận nguyên nhân; không ánh xạ ổ/GPU từ riêng log.", "Sự kiện đã ghi nhận · nguyên nhân chưa xác nhận"));
        }
        if (result.Count == 0)
        {
            result.Add(new("SYS-EVIDENCE", "Chưa có dấu hiệu đủ để kết luận", "Phần dữ liệu hiện có chưa cho thấy vấn đề theo các quy tắc đang hỗ trợ. Đây không phải chứng nhận máy hoàn toàn khỏe.",
            batch?.Coverage ?? "Nhật ký Windows chưa được đọc. Chỉ xem các số đo Live còn mới; không tự lấy lại cảm biến.", "Nếu bạn vẫn gặp chậm, treo hoặc lỗi, cần thu đúng lúc xuất hiện triệu chứng.", "Mở Tổng quan và giữ Live, lặp lại thao tác gây chậm rồi quay lại bấm Phân tích số đo. Nếu game giật, dùng tab Điều tra hiệu năng game.", "Ghi thời điểm và so cùng thao tác qua hai lượt. Dùng nhật ký Windows để đối chiếu crash/khởi động lại khi được đọc.", "Chưa đánh giá đầy đủ driver, mạng, bộ nhớ lỗi, BSOD hoặc toàn bộ thiết bị.", "Chưa đủ bằng chứng"));
        }
        return result;
    }

    internal static IReadOnlyList<DiagnosticFinding> Game(GamingSessionView session, GamingStreamView stream, DiagnosticEventBatch? batch = null)
    {
        var spikes = GamingDiagnosis.Spikes(session, stream);
        var findings = spikes.Take(8).Select((s, index) => new DiagnosticFinding("GAME-SPIKE", $"Khựng tại {s.Position} · {s.Frametime}", s.Summary,
            s.NearbyHardware + "\n" + s.Interpretation + "\n" + SpikeEventContext(session, stream, index, batch), "Dấu hiệu chỉ khoanh vùng khả năng; chưa xác nhận tác vụ hay thiết bị gây khựng.", s.FirstStep,
            "Đo lại đúng cảnh và thời lượng; so độ mượt, số mốc chậm và kết quả Gaming Lab qua hai lượt. Không tự bỏ frame bất thường.", s.Missing + " " + SpikeEventContext(session, stream, index, batch))).ToList();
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
                EventContext(utc, stream.Stream.AnalysisStartSeconds ?? 0, stream.Stream.AnalysisEndSeconds ?? (stream.Stream.Timeline.Length > 0 ? stream.Stream.Timeline[^1].EndSeconds : session.DurationSeconds), uncertainty, batch),
                "Chỉ sự kiện có thêm định danh phù hợp mới giúp khoanh vùng; log không thấy lỗi cũng không loại trừ vấn đề.",
                "Nếu game khựng, chọn đúng đoạn ở Gaming Lab rồi đối chiếu bằng chứng của spike.", "Đo lại cùng cảnh và so thời điểm, loại lỗi và ứng dụng liên quan.",
                "Bộ lọc giới hạn, độ trễ ghi log và sai số ánh xạ vẫn được công bố.", "Đối chiếu thời gian · chưa suy nguyên nhân"));
        }
        return findings;
    }

    private static string EventLabel(string category) => category switch
    {
        "restart" => "tắt máy không đúng cách",
        "crash" => "báo cáo lỗi Windows",
        "display" => "phục hồi driver hiển thị",
        "storage" => "sự kiện lưu trữ",
        "hardware" => "báo cáo WHEA",
        _ => "crash/treo ứng dụng"
    };

    private static string SpikeEventContext(GamingSessionView session, GamingStreamView stream, int index, DiagnosticEventBatch? batch)
    {
        if (session.CaptureStart is not { } start || session.CaptureStartUtc is null || session.ClockUncertaintySeconds is not { } error ||
            !double.IsFinite(error) || error is < 0 or > 2 || stream.Metrics is not { } metrics || index >= metrics.FirstSpikes.Count)
        { return "Chưa đủ mốc UTC đã kiểm tra để đối chiếu sự kiện Windows với spike này."; }
        var frame = metrics.FirstSpikes[index];
        var seconds = global::System.Diagnostics.Stopwatch.GetElapsedTime(start, frame.Qpc).TotalSeconds;
        return EventContext(session.CaptureStartUtc.Value, seconds, seconds + frame.Milliseconds / 1000, error, batch);
    }

    internal static string EventContext(DateTimeOffset captureStartUtc, double startSeconds, double endSeconds, double error, DiagnosticEventBatch? batch)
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
        var nearby = batch.Events.Where(e => WindowsDiagnosticEvents.Category(e) is not null && e.At >= at.AddSeconds(-2 - error) && e.At <= end.AddSeconds(2 + error)).ToArray();
        var scope = $"Khung UTC {at:O}–{end:O}; tìm trong ±2 giây cộng sai số ánh xạ {error:0.##} giây. ";
        var quality = batch.Truncated || batch.MissingChannel ? " Nhật ký bị giới hạn/thiếu kênh nên không đủ để loại trừ sự kiện khác." : " Không thấy sự kiện không loại trừ lỗi ngoài bộ lọc hoặc log được ghi trễ.";
        return scope + (nearby.Length == 0 ? "Không thấy sự kiện trong phần log được đọc quanh khung này." :
            $"Có {nearby.Length} bản ghi quanh khung: " + string.Join("; ", nearby.Take(5).Select(e => $"{EventLabel(WindowsDiagnosticEvents.Category(e)!)} · {e.At.ToLocalTime():HH:mm:ss} · {e.Provider}/{e.Id}")) + ". Chỉ trùng thời gian, chưa biết có thuộc game hay thiết bị của game; không chứng minh nguyên nhân.") + quality;
    }
}

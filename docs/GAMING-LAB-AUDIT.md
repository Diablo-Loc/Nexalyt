# Gaming Lab — rà soát trước nâng cấp

Ngày 12/12/2026. Người dùng đã chốt Chẩn đoán Windows trong phạm vi và giới hạn
đã ghi, chuyển sang kiểm tra Gaming Lab; UI phải có mẫu trước khi triển khai.
Mốc mã sản phẩm b848c45, bản cài rc.47 giữ nguyên. Lượt này chỉ đọc source,
chạy dữ liệu giả lập/tệp thử riêng và tạo mẫu giao diện; không capture game,
không ETW/UAC, không benchmark thật, không gửi Google hay đổi Windows.

## Phạm vi đã kiểm tra

| Nhóm | Hiện đã có | Giới hạn / đánh giá |
| --- | --- | --- |
| Thu frame | PresentMon2.6.0 pin hash; chọn PID+start time, đúng user session; thời lượng10–3600s hoặc dừng thủ công; Start/Stop; relay UAC riêng khi người dùng đồng ý | Chạy thật đã có bằng chứng lịch sử, không phải chỉ màn hình xem. Chưa chạy lại trên rc.47 trong audit này. |
| Dữ liệu & phép tính | CSV v2/QPC/FrameType; tách process/swapchain; loại frame tạo thêm/không rõ, giữ khái niệm app interval khác displayed FPS; loss/gap; reciprocal mean FPS,1%slow-tail,P50/P95/P99 | Phân vị xấp xỉ sau4096intervals được đánh dấu. Không dùng phần bị mất để chứng minh stutter hay cải thiện. |
| Biểu đồ | Frametime/FPS/distribution, zoom/pan/hover, giữ peak khi lấy mẫu màn hình, spike markers, biểu đồ đối chiếu |512time buckets, không là raw frame đầy đủ mọi mốc. UI hiện Viewbox cố định, xem GL-07. |
| Chọn đoạn & so sánh | Hai khoảng gameplay độc lập, đối chiếu cùng app, quality guard, thời lượng và xác nhận cùng điều kiện, không tự kết luận tăng tốc | Phần đuôi phiên dài không còn phân vị theo đoạn; bối cảnh benchmark chưa được lưu đủ để tái lập. |
| Cảm biến & tiến trình | Dùng chung Live/Intel/PDH; cùng thời gian, source age/coverage; xác minh adapter cùng snapshot trước khi ghép GPU; mẫu2s tiến trình; không suy tải riêng game từ tải hệ thống | Không có per-frame GPU Busy/Wait trong luồng live hiện tại. Mẫu gần spike không xác nhận nguyên nhân; tổng CPU thấp không loại trừ giới hạn một luồng. |
| Điều tra game | Spike, pacing không đều, FPS giảm kéo dài; trước/trong/sau; Busy/Wait nếu trace có; đối chiếu Windows events theo UTC có kiểm tra phạm vi | Không có dữ liệu phù hợp thì giữ thiếu bằng chứng. Không tự sửa máy hoặc tối ưu game. |
| Lưu/mở | .nxbench schema1/2, checksum, CreateNew/no overwrite,partial+verify+move; mở CSV/thư mục, tối đa4phiênRAM | Có lỗi lưu và thiếu invariant nhập; GL-01–03. Chưa có thư viện phiên không giới hạn chỉ nhờ việc liệt kê500tệp. |
| Gemini | Gửi chủ động, DPAPI key, endpoint cố định, timeout/cancel, không tự retry; prompt chỉ tư vấn dựa bằng chứng; hội thoại theo scope | Phép thử49dùng HTTP giả, không xác minh phản hồi Google thật lần này. Context tổng hợp không chứa tên/PID game hay UTC tuyệt đối. |
| Lifecycle | Stop/close/power path, chặn maintenance/latency xung đột, drain/held process, relay parent+target identity, phiên ETW riêng và cleanup rõ lỗi | Không kill game/app ngoài. Chưa đủ bằng chứng đóng/dừng mọi tình huống trên build hiện tại; không tuyên bố chịu mọi lỗi driver. |

## Phát hiện và thứ tự xử lý

### GL-01 · P1 · Lỗi tái hiện: trace hợp lệ có thể không lưu được

Dữ liệu thử2401dòng,FrameTime16.667ms qua chính GamingTraceReader tạo40bucket
có mean lệch một lượng dấu phẩy động rất nhỏ ra ngoài min/max. Validate của
GamingBenchmarkFile so sánh chặt min<=mean<=max và từ chối kết quả của bộ đọc.
Đây không phải bằng chứng collector sai FPS: lỗi nằm ở tổng hợp/lưu và độ chịu
sai số số học. Cần thống nhất invariant, độ chính xác/tolerance có giới hạn,
không nới tùy tiện hoặc bỏ kiểm tra. Thêm regression trace→save→reopen thực sự.
Source: GamingTraceReader.cs accumulator Build; GamingBenchmarkArchive.cs Validate.

### GL-02 · P1 · Lỗi tái hiện: archive hợp checksum nhưng mâu thuẫn vẫn được nhận

Fixture độc lập chứng minh summary FPS9999được lưu/mở lại trong khi frame tính
ra59.9988FPS. RangeFrames đảo thứ tự cũng qua Validate; khoảng5–10s có ở dữ liệu
gốc nhưng SelectRange trả null với dữ liệu đảo. Checksum chỉ bảo vệ byte, không
bảo đảm thống kê hoặc thứ tự đúng. Cần kiểm tra chronology, count/time/statistic,
bucket/histogram,spike/timing và phạm vi các trường liên quan; tính lại khi đủ
raw data, hoặc giữ unverified/thông báo từ chối khi không thể xác thực. Không dùng
import làm quyền hệ thống. Một fixture khác đã tách/sửa mean trong dữ liệu thử để
hai phép kiểm tra này độc lập với GL-01; không sửa số liệu sản phẩm để tạo PASS.

### GL-03 · P1 · Luồng mất phiên RAM chưa lưu

Mở5lần CSV thử: chỉ giữ4phiên, phiên đầu SavedPath=null bị loại mà Status chỉ
báo đã mở phiên. Giới hạn RAM là hợp lý; thiếu xử lý trước khi loại dữ liệu chưa
lưu. Cần Lưu/Bỏ/Hủy khi thật sự phải loại phiên chưa lưu, hoặc thư viện trên đĩa
với working set RAM có giới hạn. Không bỏ bound và không hỏi lại vô ích mỗi lượt.
Source: GamingLabViewModel.Publish / RetainedSessions.

### GL-04 · P2 · Độ sâu thu GPU hiện bị giới hạn có chủ đích

Cả capture thường và relay truyền --no_track_gpu/--no_track_input. Bộ phân tích
có thể đọc GPUBusy/GPUWait từ CSV có sẵn, nhưng live hiện tại không thu per-frame
GPU duration. N/A phải được giải thích đúng, không coi tính năng import là đã đo
live. Không có input-to-photon hay displayed-FPS analysis riêng. Đề xuất giữ chế
độ nhẹ mặc định; chỉ xem xét chế độ GPU chuyên sâu theo yêu cầu sau review chi
phí/compatibility và guard. Không tự bật thêm ETW hoặc coi GPU utilization là GPU
Busy của frame. Tài liệu đúng tag2.6.0:
https://github.com/GameTechDev/PresentMon/blob/v2.6.0/README-ConsoleApplication.md

### GL-05 · P2 · Chưa đủ bối cảnh benchmark để tái lập

Có xác nhận cùng cảnh/thiết lập và không khẳng định một cặp KPI chứng minh cải
thiện. Tuy nhiên archive chưa lưu bộ thông tin game version/API, preset/resolution,
driver/hardware và ghi chú lượt đo có nguồn rõ ràng; chưa có run-set nhiều lượt
và đánh giá biến thiên. Cần thiết kế metadata gọn, tự lấy chỉ phần có nguồn xác
thực, cho ghi chú tùy chọn; không tự điền cấu hình suy đoán. Chưa nên quảng bá
so sánh driver có kiểm soát chỉ từ hai tên app giống nhau.

### GL-06 · P2 · Giới hạn phiên dài phải rõ và phù hợp nhu cầu

Toàn phiên vẫn tiêu thụ mọi interval, histogram/percentile có bound. Raw range
chỉ giữ131072frames tổng, timeline512buckets,20spikes giữ lại,4phiênRAM.
Sau vùng raw, chọn đoạn dùng bucket và không có P99/1%Low; label N/A đúng nhưng
cần cho biết lý do/độ phân giải. Nếu cần phân tích chính xác mọi đoạn của phiên
dài, xem xét lưu/index chunk theo yêu cầu với quota thay vì giữ vô hạn trong RAM.
Import8GiB có cancellation khi close nhưng chưa có nút hủy import rõ ràng; save
có15sdeadline và partial thất bại cần được trình bày để người dùng hiểu dữ liệu
RAM còn nguyên. Không xóa partial cũ/ngoài phiên để che lỗi.

### GL-07 · P1 UX · UI chưa responsive đúng nghĩa

Cả hai tab dùng Viewbox Uniform bao Grid1396×769. Ở vùng nội dung1000px, chữ14px
chỉ còn khoảng10px; nhỏ hơn nữa khó đọc. Đây là co toàn cảnh, không phải reflow.
Quản lý/lưu/mở/so sánh nằm chung popup378px; nhiều dòng mô tả, bảng và Gemini
chiếm chỗ cố định. Cần layout theo chiều rộng thật, giữ font đọc được, đưa hành
động chính ra ngoài, kỹ thuật thu gọn; Gemini là hộp nổi tùy mở. Hai mẫu minh họa
được đưa riêng cho người dùng lựa chọn; chưa thay XAML hay cài UI mới.

### GL-08 · P2 · Còn thiếu kiểm chứng thực tế hiện hành

Bằng chứng game thật lịch sử không bị xóa nhưng không được đóng dấu thành trial
rc.47. Sau sửa lỗi và duyệt UI, cần một lượt tích hợp: game được chọn rõ, Start/
Stop/timed/target-exit/UAC-cancel/normal-close; lưu-mở cùng KPI,quality và khoảng;
đo chi phí UI+collector+relay+PresentMon trước/trong/sau. Sau đó mới15/30/60phút,
highFPS,DX11/DX12/Vulkan,hybrid/HAGS/frame generation khi có máy/game/điều kiện.
Không tự chạy các lượt này từ quyền audit; không đổi Windows hay tắt anti-cheat.
DPI fixtures không chứng nhận DPI thật trên nhiều màn hình.

## Kiểm chứng lần này

- 49/49GamingTraceTests+GamingBenchmarkArchiveTests passed,0failed/0skipped.
- Các fixture bao gồm stream identity/loss,quantile,1%Low,late ranges,clock mapping,
archive/checksum,guarded GPU identity và HTTP timeout/cancel/no-retry.
- Probe offline tái hiện GL-01,GL-02 và GL-03; không capture,không cảm biến/Google.
- Log và source probe giữ trong artifacts/gaming-lab-audit-20261212,không đưa private
artifact vào source release. Lỗi biên dịch fixture đầu do chưa cache JsonOptions
và lần bị GL-01 chặn được giữ nguyên; kết quả cuối ở offline-probe-final.log.
- UI mẫu kiểm tra cú pháp script và nội dung tĩnh; chưa kiểm chứng render/layout
trên app hoặc DPI thật, không dùng prototype làm bằng chứng sản phẩm đã sửa.

Kết luận: nền chức năng thật đã có và có chiều sâu, nhưng **chưa chốt Gaming Lab**.
Ưu tiên GL-01–03 trước; sau đó thống nhất độ sâu GL-04–06,duyệt mẫu UI rồi mới sửa
UI. Không làm lại collector/AI từ đầu, không tăng tải nền, không dùng nhiều tính
năng mới để che lỗi dữ liệu/lưu phiên. Chưa sửa mã sản phẩm hay bản cài trong audit.


## Phạm vi mới và việc để lại sau · 12/12/2026

Yêu cầu mới của chủ dự án mở rộng Gaming Lab thành benchmark/chẩn đoán game sâu,
nhưng sau đó yêu cầu ghi lại phần khó để làm sau. Không đánh dấu phần chưa làm
là hoàn tất. Lượt ghi nhận này chưa sửa mã sản phẩm hay chạy game/collector.

**Ràng buộc UI mới nhất thay thế đề xuất đổi toàn trang ở GL-07:** giữ nguyên UI
tab Đo / Benchmark & Analysis, gồm cách bố trí và chữ đang có. Chỉ làm lại tab
Phân tích & Giải pháp sau khi chủ dự án duyệt mẫu mới. Mẫu toàn trang trong audit
không cấp phép thay tab Đo. Định hướng: một kết luận dễ hiểu, biểu đồ liên quan,
bằng chứng chính, nghi vấn và bước kiểm chứng; thông tin kỹ thuật thu gọn,
không đưa toàn bộ thông số lên màn hình chính. Chat Gemini có sẵn không cần
viết lại transport hay thêm collector. Mẫu riêng cho phần phân tích còn chờ làm/duyệt.

Mốc kiểm tra giữ nguyên tab Đo: SHA256 đoạn TabItem, UTF8/LF
`F8B9EC00192473F8144DEED2E9218D71852BAF5F7CF6BB16E0C2D411ADA48C7B`.
Receipt nguồn và phạm vi: artifacts/gaming-lab-audit-20261212/owner-ui-boundary.json.
Không đổi style dùng chung làm thay đổi hình thức tab Đo khi sửa tab phân tích.

### Ưu tiên khi tiếp tục

1. Sửa GL-01–03: lưu/nhập nhất quán, bảo vệ phiên RAM chưa lưu; regression bằng
   dữ liệu thử riêng, giữ compatibility báo cáo cũ và bound tài nguyên.
2. Sửa lỗi thao tác/phân tích đoạn hiện tại và làm rõ khi không còn dữ liệu đủ
   cho phân vị. 0.1% Low chỉ có khi đủ mẫu, ghi đúng phương pháp/xấp xỉ; không
   thêm chỉ số này lên UI tab Đo khi chưa được yêu cầu đổi tab đó.
3. Đưa mẫu riêng Phân tích & Giải pháp để duyệt trước khi sửa XAML: trả lời
   trọng tâm, trực quan, gọn; Local Diagnosis và Gemini phân biệt quan sát,
   nghi vấn và nguyên nhân có kiểm chứng, không suy bottleneck chỉ từ % tải.
4. Sau thay đổi liên quan, kiểm chứng một bản tích hợp; không tăng RC cho mỗi
   sửa nhỏ. Không tự phát hành công khai.

### Phần nâng cao để làm sau, không tự kích hoạt

| Mã | Phạm vi giữ lại | Lý do / khi nào tiếp tục |
| --- | --- | --- |
| GL-F01 | Chế độ PresentMon GPU tracking theo yêu cầu; GPU Busy/Wait và timing được hỗ trợ | Cần review chi phí ETW, capture/relay và đo trên game thật trước khi bật. Giữ chế độ nhẹ và Resource Guard; không inject hay đụng anti-cheat. |
| GL-F02 | Phân vị chính xác cho mọi đoạn của phiên dài bằng lưu/index chunk có quota | Không thể có raw frame vô hạn trong RAM. Cần thiết kế I/O, retention, cancel và save/reopen; không biến N/A thành số giả. |
| GL-F03 | Bối cảnh benchmark đầy đủ và run-set nhiều lượt trước/sau | Giữ yêu cầu game/driver/hardware/resolution/preset/FPS cap và ghi chú điều kiện. Phần nào không có nguồn thì người dùng cung cấp hoặc để unknown; kiểm chứng biến thiên nhiều lượt khi có thời gian/game phù hợp. |
| GL-F04 | Khoanh vùng throttling, driver và mạng ở mốc khựng bằng nguồn đáng tin | Tái sử dụng Hardware Monitor/Diagnostics, chỉ bổ sung phép đo khi cần. Không dùng nhiệt độ, tải toàn máy, Event ID hay một mẫu mạng để khẳng định nguyên nhân; không thêm collector thường trú. |
| GL-F05 | Đối chiếu độ chính xác, tài nguyên và cleanup trên game thật, phiên dài và nhiều cấu hình | Cần điều kiện chơi/đo phù hợp, phạm vi phiên rõ ràng và giữ số liệu trước–trong–sau. Không tự stress, đổi Windows hay tắt bảo vệ để kiểm chứng. Không lấy fixture làm bằng chứng game thật. |
| GL-F06 | Gemini tư vấn sâu theo bằng chứng/so sánh và mức chắc chắn | Giữ chat/transport hiện có. Nâng context sau khi nền dữ liệu và Local Diagnosis đã đúng; Google chỉ nhận dữ liệu khi người dùng chủ động đồng ý gửi. Không thực thi lời khuyên AI. |

Không có lịch tự đo hoặc tiến trình chạy ngầm được tạo từ danh sách này. Khi mở
lại công việc, đọc audit và phạm vi mới nhất trước; giữ các mục chưa làm ở trạng
thái mở thay vì lặp lại audit từ đầu hoặc tuyên bố đã chốt Gaming Lab.

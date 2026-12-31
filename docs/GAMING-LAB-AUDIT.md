# Gaming Lab — rà soát trước nâng cấp

## 1.0.7-rc.8 · kiểm tra hai phiên game thật trên máy có hai GPU

Thu bằng bản cài rc.7, Live bật, cùng game, mỗi chế độ một lượt.
Mở lại cả hai tệp bằng mã rc.8. Tính riêng từ từng khoảng khung hình
cho FPS, P99 và 1% Low khớp với kết quả ứng dụng. Không đủ 10.000
khoảng để công bố 0,1% Low. Không đưa tệp game vào Git.

| Chỉ số | GPU Busy/Wait bật | Tắt |
| --- | ---: | ---: |
| Thời lượng phiên (s) | 60,14 | 60,17 |
| Khoảng khung hình khớp đồng hồ QPC | 3.449/3.449 | 3.426/3.426 |
| Cặp GPU Busy/Wait | 3.449 | 0 |
| FPS trung bình | 57,60 | 57,23 |
| 1% Low (FPS) | 11,12 | 9,47 |
| P99 (ms) | 46,98 | 43,58 |
| Mốc có tải riêng cả hai GPU | 56/56 | 55/56 |
| CPU của các tiến trình theo dõi (% toàn máy) | 0,100 | 0,227 |
| Bộ nhớ riêng trung bình cộng gộp (MiB) | 255,9 | 274,5 |

Các bộ đếm mất sự kiện, mất bộ đệm và tràn Present đều bằng 0 trong
ảnh chụp ETW trước khi dừng. Đây là kiểm tra tính nhất quán, chưa có
nguồn độc lập đo cùng khung trên game. GPU rời có nhiệt độ, xung,
công suất và VRAM tại các mốc có tải. GPU tích hợp không cung cấp đủ
các kênh đó. Tại một khung dài 232,39 ms có CPU Busy 231,8 ms, GPU
Busy 4,15 ms và GPU Wait 0,03 ms. Kiểm tra tải cảnh khi lặp thao tác
trước khi thử thay đổi thiết lập. Không xác định được nguyên nhân gốc
hay nghẽn CPU chỉ từ khung này.

Mỗi cửa sổ tài nguyên có 55 lần lấy mẫu, cách khoảng một giây, trong
54,7 giây giữa lượt. Cộng thời gian CPU của UI, tiến trình hỗ trợ,
collector, SensorHost, relay và PresentMon rồi chuẩn hóa theo 20 luồng.
Không gồm chi phí ETW trong nhân Windows hay CPU của game. Bộ nhớ riêng
của relay và PresentMon cộng lại trung bình 7,5 và 7,6 MiB. Cả hai
thoát sau mỗi lượt. Khoảng 22 giây sau lượt nhẹ còn bốn tiến trình
ứng dụng tổng cộng 267,8 MiB. Khi đóng app, cả bốn đã thoát bình thường.
Thứ tự cố định, số phiên trong bộ nhớ và tải cảnh có thể khác nhau.
Không xếp hạng hiệu năng hay quy chênh lệch FPS cho chế độ đo.

Bản rc.8 loại dòng tổng hợp GPU đơn gây báo sai 0/56. Thống kê từng
thiết bị trong phiên và trước, trong, sau sự kiện. Đếm độ phủ mỗi mốc
tối đa một lần. Không cộng tải, điền số 0 vào mốc trống hay gửi tên
thiết bị trong ngữ cảnh trợ lý. Kiểm tra nội dung cục bộ, không gọi Google.

## 1.0.7-rc.7 · đo ngoại tuyến và sửa lỗi sau rà soát

### GPU và khung hình

- Các mẫu có nhiều thiết bị 3D đã nhận diện giữ số đo riêng từng GPU
  theo định danh của cùng phiên, cùng lần thu. Đồ thị không nối hai card
  thành một và không lấy tải cao nhất để gán card render. Khi không có
  tên nhưng có định danh phần cứng hợp lệ, dùng nhãn GPU theo số thứ tự.
  Không thêm bộ thu hay nguồn nhiệt mới. Chỉ số nào thiếu vẫn để trống.
- Mở tệp cũ không thể khôi phục cảm biến bị bỏ trước khi ghi. Trên phiên
  game đã lưu, 171 trong 174 mốc có hai tên GPU, chỉ 3 mốc lưu được số đo
  GPU riêng. Chưa xác minh độ phủ mới bằng lần thu trực tiếp.
- Chọn theo khoảng nửa mở, giữ thời lượng khung dài đầu phiên/sau mất mẫu
  mà không tự gán khựng. Ưu tiên sự kiện chứa điểm bấm, tách hội thoại theo
  loại sự kiện. Chặn kết luận từ nhiệt, tải, xung ở các mẫu rời nhau.
  Gemini nhận số mốc nhiều GPU, không nhận tên hay định danh GPU.
- Khi giữ đủ từng khung, phân tích tính lại phân vị và mức thấp nhất 1%
  theo thời gian trung bình của ceil(N/100) khung chậm nhất. Từ 10.000
  khoảng có thể tính thêm 0,1% Low theo ceil(N/1000) khung chậm nhất.
  Chỉ dùng các khoảng đã giữ trong bộ nhớ, tối đa 131.072 cho tất cả luồng.
  Khi thiếu chi tiết vẫn ghi rõ phân vị xấp xỉ hoặc dùng số liệu theo cụm.
- Tệp phiên game cũ có 10.411 khoảng. Tính riêng từng khung cho 57,8772
  FPS, P99 25,8356 ms, 1% Low 10,48067 và 0,1% Low 1,77821 FPS. Một
  khung dài 4,4 giây chiếm 71,14% tổng thời gian của 11 khung chậm nhất.

### Đối chứng

Phát lại gold-0.etl cục bộ bằng PresentMon 2.6.0 đã cài, CPUStartQPC,
--v2_metrics, cùng PID của tệp tham chiếu, tắt thu đầu vào. Mỗi chế độ
5 lượt xen kẽ, so với gold-0-v2.csv. Mỗi lần khớp 197/197 dòng về mốc,
swap chain, frametime. Chế độ sâu khớp cả GPU Busy, Wait và Time. Dùng
sai định dạng dòng lệnh mặc định trong thử nghiệm đầu cho tên cột khác
nên chỉ nghiệm thu lượt dùng đúng định dạng v2 như relay.

| Trung vị mỗi lượt phát lại | Nhẹ | GPU Busy/Wait |
| --- | ---: | ---: |
| Thời gian trôi qua | 139 ms | 146 ms |
| Thời gian CPU của tiến trình | 46,88 ms | 62,50 ms |
| Đỉnh bộ nhớ làm việc quan sát | 12,23 MiB | 12,26 MiB |

Mẫu ngắn bao gồm khởi chạy. Bộ đếm CPU có bước khoảng 15,6 ms. Không
quy đổi thành FPS mất khi chơi hay chi phí đo ETW trực tiếp. Đối chứng
cùng công cụ không xác minh được sai số của chính PresentMon. Cần hai
lượt cùng cảnh game, với cùng cấu hình và Live, để so sánh khi chơi.
Lưu riêng hai phiên và đối chiếu tải cả UI, collector, relay và PresentMon.
Không quy lỗi cho driver, mạng, throttling hay tiến trình từ một mốc
khựng nếu thiếu sự kiện, nguồn đo trực tiếp và kiểm tra lặp lại.

### Chi phí đọc và phân tích trên cùng máy

Lặp 80 lần các dòng từ tệp đối chứng, dịch đồng hồ tăng dần và giữ
nguyên frametime. Mỗi lượt đọc và tính thống kê 4 lần trên 15.760 dòng
trong bộ nhớ. Mỗi bản chạy 4 lượt mỗi chế độ xen kẽ sau bước làm nóng.
Dùng trung vị thời gian CPU và số byte cấp phát .NET của tiến trình thử.

| Bản | Chế độ | ms CPU/1.000 dòng | Byte cấp phát/dòng |
| --- | --- | ---: | ---: |
| rc.6 | Nhẹ | 6,44 | 985 |
| rc.6 | GPU | 6,57 | 1.166 |
| rc.7 | Nhẹ | 5,45 | 993 |
| rc.7 | GPU | 6,82 | 1.174 |

Khoảng 8 byte thêm mỗi dòng phù hợp với mảng tạm dùng để tính phân vị
chính xác. Đây là tổng cấp phát, không phải bộ nhớ giữ lại. Mức CPU
dao động theo tiến trình thử, không suy ra thay đổi FPS trong game.
Ba tệp CSV đối chứng khớp số khoảng, FPS và P99 theo bảng tham chiếu.

## 1.0.7-rc.6 · kiểm tra trước khi cài

- Chọn đoạn nằm trong khung khựng từ một giây trở lên sẽ mở rộng đến biên
  của khung đã ghi. Với phiên chỉ còn số liệu theo cụm, phạm vi thực tế có
  thể rộng hơn. Tệp nhập không có mốc bắt đầu dùng thời gian tích lũy trước
  từng khung. Tệp cũ đã mất mốc gốc có thể cần nhập lại từ CSV.
- Khi đọc lại phiên cũ, 10.411/10.411 khoảng có cặp GPU Busy và GPU Wait.
  Chọn 31–34 giây giữ nguyên khung 4.400,73 ms. Đoạn 35–180 giây có 8.726
  khoảng, 60,18 FPS và 5 mốc khựng. Ngữ cảnh AI loại bỏ mốc ngoài đoạn.
  Mức đọc đĩa là số liệu toàn máy. Không xác định được tiến trình gây ra.
- Tính trực tiếp từ từng khung cho 57,8772 FPS, 1% Low 10,48067 FPS và
  P99 25,8356 ms. Phiên vượt 4.096 khung lưu phân vị xấp xỉ. Tính lại từ
  các nhóm cùng độ rộng cho đúng 10,48071 FPS và 25,8222 ms như báo cáo.
  Tệp đối chứng ETL ngoài game cho 197 dòng cùng mốc và frametime giữa
  hai chế độ. GPU Busy + Wait bằng GPUTime ở cả 197 dòng này.
- Chỉ nhận diện GPU qua bộ đếm 3D hoạt động có định danh rõ. Các máy chỉ
  báo Copy, Compute hoặc nhiều GPU cùng render có thể thiếu thông tin cảm
  biến gắn với game. Không dùng mẫu thưa để kết luận tải GPU cả phiên.
- Còn cần đo đối chứng cùng lúc trên nhiều GPU và so tải giữa hai chế độ
  trong cùng cảnh game. Bản lưu chỉ xác nhận độ phủ và tính nhất quán nội bộ.

## GL-F01 · 1.0.7-rc.5 · bản thử nội bộ

GPU Busy / Wait mặc định bật khi bắt đầu benchmark, giữ giá trị đã lưu nếu
người dùng từng chọn chế độ nhẹ. Tùy chọn này không mở thêm nguồn lúc khởi
động hay xem báo cáo. Không xếp hạng hoặc chồng biểu đồ hai chế độ khác nhau.

Khung từ một giây được giữ trong FPS và phân vị. Khi xem khung này, ưu tiên
kiểm tra tải cảnh và khoảng dừng trước khi đổi cấu hình. Chỉ đối chiếu tốc độ
đọc toàn hệ thống khi có ít nhất hai mẫu hợp lệ ở mỗi phía, cách nhau tối đa
ba giây. Không gán I/O cho game. Ẩn trung bình GPU của phiên khi không ghép
được duy nhất một adapter hoặc dưới một nửa số mẫu có giá trị của chỉ số đó.
Đây là quy tắc trình bày. Chi tiết từng mẫu vẫn có thể xem ở mốc tương ứng.

Đã kiểm tra phiên game thật từ rc.4 trên laptop đồ họa lai. Kiểm tra được
độ phủ, đồng hồ khung, thống kê và cách đọc lại phiên. Không có trace độc
lập đồng thời để kết luận sai số từng khung hoặc chi phí tăng thêm. Chưa
kiểm chứng nhiều cấu hình, nhiều API đồ họa hoặc phiên có tạo khung.

## Theo dõi GL-F01 · 1.0.7-rc.4 · bản thử nội bộ

Cài đặt → Ghi & dữ liệu → Gaming Lab · GPU Busy / Wait → Lưu & áp dụng.
Mặc định tắt. Chỉ lần đo tiếp theo mới dùng tùy chọn này. Nhánh thường
và nhánh UAC dùng cùng PresentMon 2.6.0. Nhánh chuyên sâu bỏ duy nhất
`--no_track_gpu`, vẫn tắt thu đầu vào và chỉ nhận luồng đúng PID.

Trong Phân tích & Giải pháp, chọn kênh GPU Busy / Wait. Biểu đồ dùng trung
bình theo khoảng thời gian, còn mốc khựng được lưu có số đo riêng khi có
nguồn. Không cộng các khoảng CPU và GPU chồng lấn. So sánh đoạn tụt FPS
với ba khoảng liền trước chỉ khi có đủ cặp trên cùng luồng. Gợi ý kiểm
chứng từng thay đổi ở cùng cảnh. Phiên cũ vẫn đọc được, không suy số cặp
từ hai giá trị trung bình. Giữ cùng chế độ đo khi so sánh hai lượt.

Đã phát lại gold-0.etl (dwm.exe) ở cả hai chế độ. Cùng 197 dòng và 196
khoảng hợp lệ, FPS và P99 không đổi. Đối chiếu thêm ba CSV gold-0/1/2-v2
tách theo PID và swap chain, 17 luồng có khoảng hợp lệ, 482 cặp. Chưa đo
chi phí ETW, quyền UAC hay kết quả trong game thật trên bản này.

### Đóng gói relay

Từ thư mục gốc trong x64 Developer Command Prompt (MSVC 14.52.37025),
tạo `artifacts\gaming-gpu-107` và dùng bản console, LICENSE.txt và
THIRD_PARTY.txt của PresentMon 2.6.0 đã duyệt. Biên dịch relay riêng.

```cmd
cl /nologo /W4 /WX /std:c++17 /EHsc /O2 /MT /GS /guard:cf /utf-8 /DUNICODE /D_UNICODE /Fo:artifacts\gaming-gpu-107\relay.obj /Fe:artifacts\gaming-gpu-107\Nexalyt.GamingEtwRelay.exe src\Nexalyt.Desktop\GamingEtwRelay.cpp /link /Brepro /INCREMENTAL:NO /DYNAMICBASE /NXCOMPAT /HIGHENTROPYVA /CETCOMPAT /guard:cf bcrypt.lib advapi32.lib ole32.lib shell32.lib user32.lib
```

SHA-256 relay của bản này là `06BDFD363CB924A3206DD2CE21B00CD20201DB9EEAFE168BCA0CD5AAD46C9863`.
Truyền `-GamingSourceDirectory artifacts/gaming-gpu-107` khi đóng gói.
Không dùng lại relay cũ hoặc bỏ qua kiểm tra hash.

## Ghi nhận trước nâng cấp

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


## Sửa nền dữ liệu và xác nhận phần cứng · 12/12/2026

Theo phạm vi mới: hoàn thiện GL-01–03 và lỗi phân tích đoạn bằng fixture/tệp thử
riêng; giữ UI tab Đo, đưa mẫu riêng Phân tích & Giải pháp trước khi thay XAML.
Phần nâng cao GL-F01–06 vẫn để sau. Không chạy game/ETW,không stress,không gửi
Google,không đổi Windows hay cập nhật bản cài trong đợt mã này.

### Đã sửa và kiểm chứng

- GL-01: bucket mean được giữ trong min/max với sai số dấu phẩy động; raw frame,
  FPS và phân vị không bị chỉnh để tạo PASS. Validator dùng tolerance tương đối
  nhỏ1e-9 cho số học, không bỏ guard. Trace16.667ms do bộ đọc tạo đã save/reopen
  và giữ nguyên FPS.
- GL-02: kiểm tra thống kê/FPS với count/duration và raw khi đủ, chronology QPC/
  range/timeline, histogram/count, spike/timing và phạm vi. Archive checksum hợp
  nhưng FPS9999mâu thuẫn hoặc range đảo thứ tự bị từ chối; schema1/2 vẫn đọc được
  khi nhất quán. Checksum vẫn không chứng nhận tác giả.
- GL-03: trước phiên thứ5, cần lưu hoặc xác nhận bỏ đúng phiên cũ chưa có bản lưu
  còn truy cập được. Hủy giữ nguyên cả4phiên và lựa chọn hiện tại; lưu phiên cũ
  không chuyển phiên/đoạn đang xem; bỏ chỉ sau đồng ý. Không có callback xác nhận
  thì từ chối thêm, không âm thầm xóa. Giữ bound4phiên.
- Đoạn liền nhau dùng biên nửa mở để không đếm trùng frame ở biên; đoạn cuối có
  thể chứa frame cuối. Raw prefix tại đúng biên được dùng khi đủ. Bucket cuối có
  độ rộng0không bị mất khỏi phạm vi phù hợp. Phần đuôi không có raw vẫn nêu dùng
  bucket/không có phân vị, không chế P99/1%Low hay mở rộng RAM.
- XAML cảhai tab byte-identical theo UTF8/LF so baseline; measurement-tab hash
  khớp boundary đã ghi. Code-behind chỉ nối xác nhận giữ phiên, không thay bố cục,
  nút, style của tab Đo. UI phân tích thật chưa thay; mẫu gửi để duyệt riêng.

### Có thu, lưu và phân tích phần cứng nào?

Tất cả là dữ liệu có sẵn của Hardware Monitor/Live, chỉ chụp giữ khi capture game
đang hoạt động. Không tạo collector, timer hay polling mới. Có field/backend
không có nghĩa mọi máy có cảm biến tương ứng; thiếu/không mới/không đúng GPU
thì giữ null/N/A. Lưu/mở giữ các field đã được chấp nhận.

| Chỉ số | Nguồn đang dùng lại | Thu → lưu → phân tích và giới hạn |
| --- | --- | --- |
| Tải CPU | CPU utilization trong HistoryFrame | Có; toàn hệ thống, không đủ xác nhận giới hạn một luồng/game. |
| Tải GPU | PDH/Windows adapter load, cùng PID+start time và GPU/LUID của mẫu | Có khi xác minh duy nhất đúng adapter; không phải GPU Busy từng frame hoặc tải riêng game. |
| Nhiệt CPU | Package temperature nguồn portable / Intel Advanced còn mới | Có khi nguồn có; không coi nhiệt độ là cờ throttling. |
| Nhiệt GPU | NVAPI/NVML hoặc shared Intel IGCL đúng LUID/cùng đồng hồ và mới trong1.5s | Có khi nguồn có; đã sửa trường hợp dữ liệu Intel bị xóa khi ghép adapter. Là nhiệt GPU core, không thay nhiệt VRAM. |
| Xung CPU | Windows/PDH reported MHz, thêm hiệu dụng Intel APERF/MPERF khi nguồn đang cung cấp | Cảhai được lưu riêng, phân biệt reported/effective. Không dùng reported thay effective. |
| Xung GPU | NVML current clock hoặc shared Intel IGCL đúng adapter | Có theo nguồn báo; chưa có xung hiệu dụng GPU được xác nhận. |
| Công suất CPU/GPU | Package power portable/Intel; GPU NVML/IGCL có identity và freshness | Có khi nguồn có, không suy giới hạn công suất từ một mức W. |
| RAM | Phần trăm và dung lượng dùng/tổng của HistoryFrame | Có; toàn hệ thống, không gán toàn bộ cho game. |
| VRAM | Dedicated used/capacity của đúng adapter | Có khi nguồn hợp lệ; không riêng game, không đánh đồng RAM chia sẻ iGPU với VRAM rời. |
| I/O | OverviewDiskRead/OverviewDiskWrite đã có trong snapshot | Có đọc/ghi B/s (hiển thị MB/s); toàn hệ thống, chưa phải I/O riêng game/độ trễ I/O. |
| Tiến trình nền | ProcessResourcesSampled dùng chung trong phiên | Có CPU/RAM/GPU và phạm vi/thời gian mẫu khi đọc được; không coi mẫu gần spike là nguyên nhân. |
| Throttling | Chưa có cờ nguồn được thu/chuẩn hóa trong luồng hiện tại | Chưa xác nhận. Có thể nêu tương quan nhiệt/xung, nhưng không đặt cờ throttle giả hoặc kết luận từ phần trăm tải. |

Các mốc gắn với clock của phiên; nguồn cảm biến thường khoảng1s, tiến trình
khoảng2s rồi có thể thưa dần ở phiên dài. Intel CPU merge giữ offset<=1.5s;
Intel GPU mới yêu cầu đúngLUID, đúng đồng hồ và tuổi<=1.5s. Không nội suy mẫu
cảm biến thành dữ liệu từng frame. Đoạn trước/trong/sau và khoảng thiếu nguồn
vẫn được ghi riêng. Raw chỉ giữ trong bound như audit ban đầu.

Context Gemini được bổ sung **số đo đã có**, không mở transport mới: RAM/VRAM
used/total, CPU reported/effective, xung GPU nguồn báo, I/O đọc/ghi, trung bình
phạm vi và tối đa4mẫu gần mốc. Explicit throttling_flags=not_collected và
GPU effective-clock unavailable. Không thêm tên/PID/path/UTC/API key vào context.
Gửi vẫn do người dùng chủ động; class GamingGemini byte-identical, endpoint/
response cap/timeout/no-retry giữ nguyên. Review pin/old-new hashes và transport
hash: artifacts/gaming-lab-fixes-20261212/context-boundary-review.json.

### Kết quả và bàn giao

Focused84/84 qua trước ca roundtrip phần cứng cuối; ReleaseReview cuối1819/1819,
0failed/0skipped,27packaging,0build warnings/errors. Bao gồm regression lưu/
nhập, giữ/hủy/lưu phiên cũ, range boundary và GPU LUID/freshness cùng roundtrip
các chỉ số phần cứng → evidence. Lượt đầu phát hiện lỗi công thức đơn vị trong
validator mới và xử lý biên raw prefix; đã sửa, giữ log đầu. Một lỗi build do
namespace CollectorProfile mới đã sửa, không suppress analyzer/test.

Log: artifacts/gaming-lab-fixes-20261212/release-reviewed-context.log.
Không dùng kết quả fixture để tuyên bố đã đo game thật hoặc xác minh mọi cảm
biến trên máy. Bản cài rc.47 giữ nguyên; chưa tạo RC/gói cài lẻ khi UI còn chờ duyệt.
Nhánh nền dữ liệu này đủ đưa sang duyệt mẫu UI, chưa chốt toàn bộ Gaming Lab
chuyên sâu hoặc các mục nâng cao đã để lại sau.

## UI Phân tích & Giải pháp và bộ quy tắc offline · 12/12/2026

Chủ sản phẩm duyệt mẫu có chọn mốc, đồ thị chung trục thời gian và hai khối
**Bằng chứng đo được / Giải pháp**. Đã thay riêng UI phân tích bằng bố cục reflow,
không Viewbox thu nhỏ chữ. Hai khối xếp dọc khi vùng nội dung dưới760DIP; khu
trợ lý là overlay tùy chọn với nút biểu tượng Gemini nổi. Bỏ bảng phần cứng và
footer Local thường trực theo ảnh chủ sản phẩm. Nhật ký Windows vẫn có thể đọc
theo yêu cầu trong trợ lý, không đọc nền. Chỉ đổi nhãn tab đầu theo yêu cầu mới:
**Đo hiệu năng**, tiếng Anh **Benchmark**; phần XAML còn lại của tab Đo và các
chart cũ giữ nguyên. Receipt so sánh prefix nằm trong analysis-source-review.json.

Đồ thị phân tích lấy đúng dữ liệu đã lưu của phiên/đoạn: frametime TB/đỉnh theo
cụm, đánh dấu chính xác mốc spike có giờ gốc, cùng trục với tải, nhiệt, xung CPU
hiệu dụng/GPU nguồn báo, công suất, RAM/VRAM hoặc I/O. Nhãn nêu rõ nhóm dữ liệu
và đơn vị. Mốc đánh dấu không dịch sang tâm bucket. Không nối cảm biến qua
gap>3s, không thay CPU effective bằng CPU reported, không vẽ GPU khác adapter.
Đồ thị không có mẫu ghi Không có số đo; không vẽ số0 giả để lấp chỗ thiếu.
Biểu đồ chỉ trình bày dữ liệu giữ sẵn, không timer, nguồn native hay polling mới.

### Bộ quy tắc cục bộ v1

12 nhóm quy tắc: CPU work; CPU wait; GPU busy theo frame; tải GPU cùng adapter;
tải CPU hệ thống; áp lực RAM; VRAM gần đầy; I/O toàn máy; tương quan nhiệt/xung
CPU; tương quan nhiệt/xung GPU; pacing không đều; FPS giảm kéo dài. Quy tắc
có thể cùng xuất hiện, không ghi đè lẫn nhau. Màn hình chính hiện tối đa3hướng
xử lý, phần còn lại mở bằng Giải pháp liên quan. Không suy nguyên nhân/throttling
từ %tải hoặc nhiệt; không gợi ý sửa khi chỉ có một nhiệt độ bình thường.

CPU Busy/Wait phải cộng khớp thời lượng khung trước khi phân loại. Nhiệt/xung
cần cửa sổ trước/gần mốc tách biệt,>=2mẫu mỗi tín hiệu mỗi cửa sổ, nhịp<=3s,
tải không giảm đáng kể và đúng adapter GPU. Gap/continuity unknown loại quy tắc
xu hướng. CPU nhiệt tăng>=5°C cùng effectiveclock giảm>20% chỉ mở phép đối chứng
tản nhiệt, không phải phát hiện throttle. I/O>=10MB/s chỉ mở đối chứng loading/
việc chép tệp tự chạy; đây là ngưỡng sàng lọc sản phẩm, không phải benchmark ổ
đĩa hoặc ngưỡng lỗi phần cứng. Giá trị không thu được giữ null trong mọi phép tính.

Mỗi hướng xử lý có thao tác thử riêng và cách so lại cùng cảnh/thiết lập/thời
lượng. Không thực thi thay đổi, không tắt bảo mật/dịch vụ Windows, không ép xung,
không xóa shader cache, không chỉnh pagefile hoặc hứa tăng FPS. Các câu trạng
thái chung 'chưa đủ bằng chứng/dữ liệu' không nằm trong UI chính mới; giữ chất
lượng nguồn và giới hạn trong context để không biến giao diện gọn thành nhận
định chắc chắn sai. Mất sự kiện hiển thị hành động đo lại, không báo không có lỗi.

Tham khảo ngữ nghĩa chính thức: [PresentMon console metrics](https://github.com/GameTechDev/PresentMon/blob/main/README-ConsoleApplication.md),
[PresentMon capture metrics](https://github.com/GameTechDev/PresentMon/blob/main/README-CaptureApplication.md),
[Microsoft performance guidance](https://support.microsoft.com/en-us/windows/experience/performance-optimization/tips-to-improve-pc-performance-in-windows).
Không sao chép mã hoặc thêm engine/phụ thuộc từ các nguồn này.

### Gemini, độ chính xác và phạm vi

Gửi chỉ khi bấm Gửi. Context bổ sung mốc hiện chọn được tra lại từ scope hiện tại,
timing frame, giờ mẫu thực, thống kê trước/trong/sau trong biên đoạn và mã quy tắc
Local. Không gửi chữ UI tự nhận, tên game/tiến trình, PID, đường dẫn, UTC hay key
trong payload. Đổi mốc/đoạn hủy yêu cầu đang chờ và đổi hội thoại; không trộn câu
trả lời cũ vào mốc mới. Tối đa8hội thoại RAM x24tin,60s timeout, endpoint/transport
và giới hạn phản hồi cũ giữ nguyên. Đóng overlay hoặc rời trang hủy chờ, không tự
gửi lại. Projection kiểm chứng dưới24KiB; không gửi Google trong đợt này.

Đây là bộ quy tắc dựa dữ liệu hiện có, không phải bao phủ mọi máy/nguyên nhân
trên thế giới hoặc độ chính xác80% đã được đo. Driver, mạng, cờ throttle, I/O riêng
game, interrupt latency và cấu hình game không có nguồn trong phiên không thể
được suy thành nguyên nhân. Các mục GL-F01–06 vẫn mở; riêng phần ngữ cảnh chọn
mốc của GL-F06 đã triển khai, không coi toàn bộ mục nâng cao đã hoàn tất.

### Kiểm chứng đợt tích hợp

Release build hiện tại qua,0warnings/errors. Focused61/61qua trước chỉnh nhãn và
biểu đồ đánh dấu cuối; kiểm tra dữ liệu riêng cho nhiều quy tắc đồng thời, timing
mâu thuẫn, null/zero I/O, GPU ngoại lai, cửa sổ nhiệt thưa/mixed-adapter, context
stale/privacy/size và WPF reflow/render320/720/1200DIP. Lượt test hạn chế hồ sơ
Windows có1ca DPAPI thất bại; chạy cùng test với hồ sơ tài khoản thật qua61/61,
không bỏ/sửa guard hay skip. Ảnh render là fixture, không phải phiên game thật.
Gate tổng đầu qua1825/1826,1lỗi tên ảnh fixture trùng khi chạy lại. Đã đổi sang
tên GUID riêng mỗi lượt, giữ nguyên ảnh/log cũ và không bỏ kiểm tra. Kết quả gate
cuối được ghi trong STATUS.md và analysis-release-final.log.
Không có game/ETW/stress/native trial,Google request,cài đặt mới,Windows change
hoặc dữ liệu thật bị xóa. Bản cài rc.47 chưa thay; chưa công bố/push/tag.

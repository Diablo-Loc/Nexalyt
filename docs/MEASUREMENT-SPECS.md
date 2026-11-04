# Measurement specification v0

Logical storage2026-11-04 (code/fixture only): storage.volume.capacity and storage.volume.available use GiB (bytes/2^30,finite double rounding) from one selected-drive read. Reported total and caller-available values can be quota/mapping-sensitive and are separately acquired inside one capture window,not atomic physical-drive measurements. Require total>0 and0<=available<=total;invalid snapshots expose null+InvalidVolumeSpaceSnapshot,both values N/A on read failure. True available0 is preserved;cards show positive values below0.01GiB as<0.01;history keeps the raw value with its existing rounded cells/raw Advanced Details. GiB admission rejects negatives. No derived used percentage,device identity,SSD classification,health,wear,temperature,throughput or physical before/after claim. [Source review](adr/0011-compile-only-windows-observation-boundary.md).

Battery/power extension2026-11-04 (code/fixture only; not hardware qualification): existing CPU/RAM and battery-remaining profiles are preserved. Explicit CPU/RAM/power catalog adds power.ac and battery.charging, unit bool with numeric0/1; null+quality/reason for unavailable/invalid/stale, never encode unknown as0. power.ac0=AC offline,1=online,255=unknown input,others invalid; offline does not prove battery discharge. Charging follows BatteryFlag8 after validating unknown255/reserved bits/absent128 independently of percentage. One GetSystemPowerStatus read produces all three power observations with identical capture window/UTC/sequence/source and individual quality. Display connected/disconnected and charging/not charging; raw history retains bool0/1. No battery wear,charge watts,per-pack identity,life estimate or full-charge inference. Generic history/Dashboard admission rejects nonbinary bool values. [Microsoft semantics](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-system_power_status), [reviewed source projection](adr/0011-compile-only-windows-observation-boundary.md).

Phase00 implemented generic Measurement invariants/fixtures. Authorized01A adds tested pure CPU/RAM/battery formulas;01B adds in-memory MetricObservation schema1 and a fake-tested, not activated Windows adapter (ADR0011). Native parity, percentiles/parser/health score remain unimplemented/unverified. Independent review is required before use; future scope below is not a completion claim.

## Envelope và thời gian

Measurement hiện tại có MetricId, Value nullable, Unit, TimestampUtc chuẩn UTC, Source, Quality, Reason. Chỉ Measured/Synthetic có value hữu hạn. Unavailable/Stale/Invalid có null + reason; giữ last-known-value ở trường lịch sử riêng sau này, không giả là current. Zero thực sự vẫn hợp lệ. Metric-specific range/units chưa được validate ở lớp generic; provider phải validate theo catalog.

Trước collector thật, mở rộng versioned envelope với sessionId, schema/provider/version, device alias ổn định đã redacted, monotonic timestamp + frequency, sequence number, interval thực tế, scope, status/reason và lost-sample count. UTC để đối chiếu report; Stopwatch/QPC để tính khoảng thời gian trong cùng boot/session [S04]. Không trừ wall clock để tính tốc độ; không trộn QPC của máy/boot khác. Suspend/resume, clock jumps, counter reset/wrap tạo đoạn dữ liệu mới, không clamp giá trị âm thành zero. Luôn dùng interval đo thực tế, không dùng timer cadence làm denominator.

| Metric dự kiến | Nguồn / units / scope | Công thức và hạn chế |
| --- | --- | --- |
| cpu.utilization | GetSystemTimes [S05], %, processor-group scope | Hai sample: total=Δkernel+Δuser, busy=total−Δidle, utilization=100×busy/total. Kernel đã bao gồm idle. total<=0, reset, busy ngoài [0,total] -> invalid. >64 logical CPUs cần xử lý groups bằng thiết kế mới; không gọi group result là toàn máy. Không đồng nhất với Task Manager CPU utility/frequency-normalized value. |
| memory.physical.used | GlobalMemoryStatusEx [S06], bytes | totalPhys−availPhys; kiểm tra total>=avail>=0. Available gồm reclaimable memory theo API; không gọi đây là committed bytes hoặc RAM leak. Snapshot là volatile. GiB=bytes/2^30, GB=bytes/10^9. |
| power.ac / battery.remaining | GetSystemPowerStatus [S07], enum / % | Preserve unknown sentinels; absence of battery khác 0%. Battery life estimate không phải wear/design capacity. |
| battery.wear | Chưa chọn API cụ thể, % | Chỉ khi xác minh design/full-charge capacity cùng units/source: 100×(1−full/design), design>0. Firmware/calibration có thể gây full>design; đánh dấu anomaly, không sửa âm thầm. Chưa dự đoán tuổi thọ. |
| sensor.temperature / clock / power | Optional LHM [S02], °C / MHz / W | Identity theo hardware+sensor ID; không suy đoán từ tên. Chỉ dùng units/version được xác minh. Label OEM và polling có giới hạn; không ngầm coi ACPI thermal zone là CPU package. Không tự suy TjMax/throttle threshold cho mọi máy. |
| gpu.engine.utilization / memory | API chưa chọn | Engine %, adapter/node identity, dedicated/shared bytes phân biệt. Không cộng % các engine thành tổng GPU usage. Cần ADR và API semantics trước implementation. |
| disk.throughput / latency / health | API chưa chọn | Counter delta / elapsed actual; logical/physical device phân biệt. SMART/NVMe support không đồng nhất; không dự báo ngày ổ hỏng. Không chạy benchmark/repair từ collector. |

## Performance sessions [S03, S08]

Pin một artifact PresentMon và schema cụ thể trước adapter. Không hardcode flags theo README main rồi chạy binary phiên bản khác. Chỉ capture PID được chọn, kèm process-start-time và swapchain; không gộp các process/swapchain tùy tiện. Phân biệt app-present interval, displayed interval và frame generation; không gọi một số duy nhất là FPS khi không xác định denominator/stream.

Với danh sách interval d_i > 0 theo ms của cùng stream liên tục, N intervals hợp lệ:

- Mean FPS = 1000×N / sum(d_i), tương đương reciprocal mean interval; không lấy trung bình các instantaneous FPS.
- Percentile frame time dùng nearest rank: sort tăng dần, p-th = d[ceil(p×N)−1], p trong (0,1]. Ghi cả sample count; p99 với N nhỏ là không ổn định.
- Nếu cần “1% low”: tên báo cáo bắt buộc ghi rõ **reciprocal mean of slowest ceil(0.01×N) intervals**. Không coi 1000/p99 là cùng thống kê. Minimum sample count đề xuất N>=1000 để hiển thị ổn định, chưa validation.
- Quy tắc “stutter candidate” đề xuất d>max(50 ms,3×rolling-median previous valid intervals) chỉ là heuristic cần window/warmup definition và validation; không là kết luận nhân quả.

Không nối hai interval qua gap/lost events. Dropped/non-displayed frames báo riêng và giữ raw counts; không âm thầm loại để làm đẹp kết quả. Warmup/menu/loading exclusions phải là predeclared segments có lý do, giữ tổng discarded count. Present/display/drop semantics theo exact schema. HAGS, driver/vendor/API, hybrid GPU, VRR/VSync, minimized/occluded, generated frames và anti-cheat có thể thay đổi chất lượng. Upstream ghi nhận giới hạn GPU timing khi HAGS [S03]; kết quả không là input-to-photon latency nếu chỉ suy từ ETW.

ETW session chỉ start/stop trong phase được cho phép, không dừng session do app khác tạo. Mất events/buffers, timeout, suspend/resume, target exit hoặc permission-denied đều cần trạng thái rõ ràng; session thiếu dữ liệu không được báo “stable”. Không hướng dẫn tắt anti-cheat để capture.

## Validation protocol

01B schema1 implements session-local alias/provider version, capability/API/scope, sequence, monotonic per-call windows/frequency and actual CPU interval around Measurement. DiscardedReadCount is the cumulative admitted attempts discarded by cancellation/unexpected failure, NOT lost native events or guessed missed ticks. Pull-only provider has no event stream/queue; corresponding loss counts remain a future streaming requirement. Source snapshot timing/clock tolerance, reset/resume responsibilities and native hang limitations are specified in [ADR0011](adr/0011-compile-only-windows-observation-boundary.md). No persistence schema or API/hardware qualification follows from fixture tests.

Golden synthetic traces với giá trị biết trước, counter resets, gaps, NaN/sentinels; so với upstream tool cùng version/schema và cùng stream. So Task Manager chỉ khi định nghĩa metric tương đồng. Sensor cần đối chiếu công cụ OEM/reference phù hợp và uncertainty, không dùng một tool khác làm ground truth tuyệt đối.

Mỗi kết quả ghi machine profile đã redacted, OS build, driver/provider version, AC/battery, power mode, workload/scene/settings, resolution/refresh, ambient khi liên quan, warmup và sampling profile. Thử lặp tối thiểu 5 lần cho so sánh, randomize/order khi khả thi, báo variation và outliers đã định nghĩa; hiệu ứng nhỏ hơn nhiễu không được gọi là cải thiện. Đo overhead bằng runs app-off/app-on trong điều kiện tương đương, không stress host trong Phase 00.

Nguồn IDs và links tại SOURCES.md. Các bước native/hardware trong mục này chỉ là kế hoạch lab tương lai.

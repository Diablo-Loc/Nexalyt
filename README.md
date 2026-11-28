# Nexalyt — System Performance Suite

Windows x64 · C#14 / .NET10LTS · WPF/MVVM · modular monolith · offline-first.

Nexalyt hướng đến Observe → Diagnose → Recommend → Apply khi người dùng cho phép → Verify. Giữ đủ [chín nhóm chức năng](docs/PRODUCT-MODULES.md) và [roadmap Phase00–06](docs/ROADMAP.md). Phase 01 đã chốt làm nền ở mức Conditional Complete. Phase 02 — Gaming Lab v1 đã chốt Conditional Complete; có capture PresentMon/ETW, phân tích, lưu/mở phiên và chẩn đoán Local/Gemini tùy chọn. Phase 03 — Diagnostics v1 đã chốt Conditional Complete trong phạm vi hai luồng chỉ đọc: hai tab chẩn đoán hệ thống và điều tra phiên game, dùng lại dữ liệu hiện có; đã đọc trường lỗi chọn lọc System/Application, phân biệt ứng dụng/module và đối chiếu UTC với phiên game mới; giữ rõ nguồn thiếu, dữ liệu lịch sử và giới hạn đối chiếu thời gian. Các điều kiện phát hành vẫn mở. Trạng thái duy nhất: [PROJECT_STATUS](PROJECT_STATUS.md); bằng chứng chi tiết: [kế hoạch Phase01](docs/plans/phase-01-trusted-monitor.md).

## Chức năng hiện có

Một ứng dụng chung với bốn khu vực: **Live · History/Recording · Hardware · Details**. Live là màn hình mặc định; Pause và nút Recording luôn ở thanh thao tác. Start Recording mở phần xem phiên RAM, không tạo collector thứ hai. Hardware ghi rõ nguồn còn thử nghiệm hoặc chưa có nguồn; không suy từ N/A thành phần cứng không hỗ trợ.

- Preview được triển khai/duyệt đúng phạm vi tự Live CPU/RAM, power/battery, dung lượng ổ logic đã chọn và inventory display. Biểu đồ CPU/RAM/metric hỗ trợ dùng dữ liệu hiện có, có UTC/đơn vị/Min–Max–Avg và khoảng trống N/A chính xác.
- Start/Stop Recording độc lập với Live; thư viện chọn/xem lại/xóa tối đa8phiên RAM dùng chung300frames/8MiB dữ liệu được tính, thanh thời gian và snapshot các metric cùng frame; ghim mẫu cũ không làm dừng Live, tóm tắt thời lượng và chất lượng. Mỗi capture tối đa5 phút nguồn; rolling history vẫn có giới hạn riêng300frames/8MiB; không phải giới hạn heap. Phiên mất khi đóng app, chưa được lưu đĩa.
- Recording/replay mới giữ các counter GPU/đĩa đã có và snapshot inventory/health theo thời gian gốc; chọn counter để vẽ biểu đồ, không mang giá trị cũ qua mẫu thiếu. Mô tả thiết bị bị lược khỏi dữ liệu lưu. Schema mới vẫn đọc file số liệu cũ. Bản 401991d đã ghi và mở lại 31 mẫu thật, chọn CPU/RAM/counter và timeline trong cùng Dashboard; helper xác minh riêng context tổng hợp.
- WPF Modern Dark nhẹ, Advanced Details, bảng lịch sử và high-contrast. Collector chạy trong worker riêng với timeout/cancellation, Pause và xác minh cleanup; không tối ưu/sửa Windows.

Bản Preview cảm biến đã đọc NVMe health và dữ liệu NVIDIA thật, gồm VRAM, xung và công suất do driver báo. Đánh thức GPU cần đồng ý riêng trong cấu hình Preview. App loại nhiệt độ hoặc công suất bất thường theo kiểm tra chất lượng. Nhiệt, xung và công suất CPU chưa có nguồn bật. Trạng thái iGPU/dGPU đang hoạt động hay nghỉ vẫn chưa xác định. N/A không phải0 hoặc kết luận phần cứng không hỗ trợ. Dung lượng ổ logic không phải SSD health; tên display không xác định GPU vật lý/Active/Idle. Workflow ghi file/list/playback/xóa có xác nhận đã tích hợp, mặc định tắt; chỉ bật trong phạm vi Preview được duyệt. Ngày 16/11, storage worker đã lưu–mở lại–xóa đúng file thử schema2 mới. Dashboard ghi 31 mẫu thật (140.939 byte), Stop vẫn Live, báo hoàn tất đúng, liệt kê và mở lại đủ 31 mẫu với biểu đồ/timeline; hộp xóa được hủy, file giữ nguyên. Worker và UI thoát bình thường mã 0. Đây là kiểm chứng hữu hạn, không phải toàn bộ Phase01 PASS. HR12 vẫn Open và chưa cho phép kích hoạt recording đĩa rộng rãi; M03 và các gate accuracy/resources/endurance/dGPU/Windows còn mở. Codec trong RAM không chứng nhận persistence hoặc độ bền dữ liệu. Không có dữ liệu giả trong production.

Diagnostics có trợ lý Gemini tùy chọn ở góc phải dưới của cả hai tab. Trợ lý dùng mục đang chọn, giải thích bằng chứng/giới hạn và hướng kiểm chứng; Local vẫn hoạt động không cần key. Mở chat → tải/chọn model từ API → nhập câu hỏi → Gửi. Có thể xem trước dữ liệu gửi và Dừng yêu cầu. Key/model lưu bảo vệ theo tài khoản Windows; hội thoại chỉ giữ trong RAM có giới hạn, không vào .nxbench. AI không tự sửa máy.
Phase 04 — Safe System Maintenance v1 đã chốt **Conditional Complete** trong phạm vi hỗ trợ công bố: **Dọn dẹp & Tối ưu** có kiểm kê chỉ đọc, xem trước và dọn tệp Temp/cache driver được chọn sau xác nhận; Recycle Bin là tùy chọn riêng với xác nhận Windows. Nhật ký thao tác trực tiếp được lưu bền vững, bảo vệ theo tài khoản và hiển thị trong **Lịch sử & Ghi lại**. Xóa vĩnh viễn không có Undo. Lượt kiểm chứng hiện tại chỉ xóa tệp tự tạo trong vùng riêng; thùng rác và cache NVIDIA thật được giữ nguyên. Repair có lựa chọn DISM/SFC qua helper UAC riêng; không tự chạy sửa chữa. Startup/App Manager kiểm kê nguồn được hỗ trợ, bật/tắt trạng thái HKCU đã nhận diện và khôi phục từ nhật ký; nguồn khác chỉ xem và quản lý qua Windows. Chưa tự reset mạng hoặc chạy tối ưu sâu. Làm mới Windows dùng một luồng tự động chung, mặc định chỉ kiểm tra; quyền đã lưu chỉ cho phép Temp hẹp, không ngầm chạy Bin/NVIDIA/Repair/Startup. Bốn trang UI đã được duyệt và rà trên Release; giới hạn tác động thật, tương thích và hiệu năng vẫn mở. Xem [bàn giao Phase 04](docs/PHASE04-HANDOFF.md). Phase 05 v1 — Tối ưu chuyên sâu đã chốt **Conditional Complete** ngày 28/11/2026 trong phạm vi được hỗ trợ, gồm Deep Storage, Advanced Uninstaller, Services & Autoruns, Tweaks/Power/GPU và Smart Optimize. Bước tiếp theo quay lại hoàn thiện sâu Phase 04. Xem [bàn giao và giới hạn Phase 05](docs/PHASE05-HANDOFF.md).
## Setup và chạy trên Windows

Đọc [SETUP-WINDOWS](docs/SETUP-WINDOWS.md), [SAFETY](docs/SAFETY.md), [QUALITY-GATES](docs/QUALITY-GATES.md) và [AGENTS](AGENTS.md). Dùng SDK được pin trong global.json, PowerShell7 và tài khoản thường; không cài/update Windows hoặc công cụ tự động.

Tại project root:

```powershell
pwsh -NoProfile -File ./scripts/doctor.ps1
pwsh -NoProfile -File ./scripts/verify.ps1
```

Restore đầu tiên cần kết nối NuGet đã được phép. Script chỉ ghi build/cache/kết quả trong checkout, không tự mở UI/collector. Lỗi cache generated WPF đang được theo dõi; workaround được ghi trong PROJECT_STATUS/kế hoạch, không tự xóa cache hoặc bỏ qua lỗi build.

Bản development thông thường không có manifest Preview được duyệt nên mở ở inactive/N/A:

```powershell
dotnet run --project ./src/Nexalyt.Desktop --configuration Release --no-build --no-restore
```

Bản Preview được kiểm tra deployment và có manifest hợp lệ tự Live khi mở: tối đa600 lượt đọc hoặc10 phút; Pause/Close dừng worker, không tự restart. Các quyền runtime cũ đã dùng hết; không tự kích hoạt/copy lại manifest để chạy thử. Không Administrator, driver, AppData hoặc thay đổi Windows. Ghi file chỉ trong đúng root và lượt Preview được duyệt; tất cả lượt runtime hiện đã dùng hết. License/dependency/native/security review và human acceptance vẫn áp dụng theo từng module/gate; CI xanh không cấp quyền phát hành.

## Tài liệu

| Nội dung | Điểm vào |
| --- | --- |
| Yêu cầu và lộ trình 00–06 | [REQUIREMENTS](docs/REQUIREMENTS.md), [ROADMAP](docs/ROADMAP.md) |
| Kiến trúc và quyết định | [ARCHITECTURE](docs/ARCHITECTURE.md), [ADR](docs/adr/README.md) |
| Phép đo và compatibility | [MEASUREMENT-SPECS](docs/MEASUREMENT-SPECS.md), [COMPATIBILITY](docs/COMPATIBILITY.md) |
| Safety và security | [SAFETY](docs/SAFETY.md), [SECURITY](SECURITY.md), [THREAT-MODEL](docs/THREAT-MODEL.md) |
| Gates và testing | [QUALITY-GATES](docs/QUALITY-GATES.md), [TESTING](docs/TESTING.md) |
| Nguồn và giấy phép | [SOURCES](docs/SOURCES.md), [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES.md), [DEPENDENCIES](docs/DEPENDENCIES.md) |
| Kết quả kiểm tra | [VALIDATION](docs/VALIDATION.md), [NAME-AUDIT](docs/NAME-AUDIT.md) |

Mỗi module cần human review và các test tương ứng trước khi kích hoạt. CI xanh không tự cho phép sang phase tiếp theo. Tài liệu tiếng Việt; identifier và thông điệp tooling dùng tiếng Anh. Chức năng API/AI chỉ là đề xuất sau Phase 06.

### Safe Cleaner — Phase 04 đang phát triển
Mở Nexalyt quyền thường → Dọn dẹp & Tối ưu → Kiểm tra → chọn tệp → Xem trước dọn Temp → xác nhận đúng danh sách. Mặc định không chọn tệp. Chỉ hỗ trợ một số loại tệp cũ trong Temp tài khoản; tệp đang dùng/đổi/link/quyền không an toàn bị bỏ qua. NVIDIA cache và Recycle Bin là tùy chọn riêng. Xóa vĩnh viễn không có Undo. Nhật ký dọn trực tiếp được DPAPI CurrentUser bảo vệ tại %LocalAppData%/Nexalyt.Maintenance và hiện trong Lịch sử & Ghi lại; đầy quota hoặc không xác minh được nhật ký sẽ khóa dọn. Trong môi trường bị giới hạn quyền, hãy giữ trạng thái bị từ chối, không tự nâng quyền hoặc sửa ACL. Xem PROJECT_STATUS.md để biết bằng chứng thử và giới hạn; chưa chốt Phase 04.

### Windows Repair và Startup/App Manager — phạm vi hiện tại

Trong **Sửa chữa Windows**, chọn kiểm tra nhanh DISM trước → Tiếp tục → đọc xác nhận → tự xác nhận UAC. Chỉ chọn ScanHealth/SFC kiểm tra khi cần quét sâu. RestoreHealth/SFC sửa chữa có thay đổi hệ thống, không có Undo và không tự chạy. Giữ app/nguồn điện ổn định; Nexalyt không cưỡng bức dừng servicing. Xem kết quả gốc và Lịch sử; không coi exit 0 hoặc không có cảnh báo là máy hoàn toàn khỏe.

Trong **Ứng dụng & Khởi động**, bấm Tải danh sách, chọn mục rồi bật/tắt hoặc khôi phục khi nút khả dụng. Chỉ trạng thái HKCU đã nhận diện được quản lý trực tiếp; mục hệ thống/bảo mật/nguồn khác giữ nguyên và dùng Windows Settings. Khôi phục cần lịch sử và trạng thái hiện tại khớp. Danh sách ứng dụng Win32 chỉ để xem; gỡ cài đặt được mở trong Windows. Chưa kiểm chứng hành vi sau đăng nhập lại trên mọi bản Windows. Xem PROJECT_STATUS.md cho bằng chứng và giới hạn của bản này.

### Một nút Làm mới Windows

Vào **Dọn dẹp & Tối ưu → Làm mới Windows**. Mặc định chỉ kiểm tra. Trong **Phạm vi tự động**, đọc điều kiện rồi lưu lựa chọn một lần; lần sau bấm **Bắt đầu làm mới** và xem các bước/kết quả ngay trên trang, không cần đi qua từng tab hay xác nhận từng tệp trong phạm vi đã lưu.

Nếu cho phép dọn Temp: chỉ .tmp/.temp ngay trong Temp tài khoản, không đổi ít nhất 30 ngày; tối đa 40 tệp / 256 MiB mỗi lượt. Tệp cũ vẫn có thể cần cho ứng dụng. Xóa vĩnh viễn không có Undo. **Dừng an toàn** dừng công việc tiếp theo, không khôi phục phần đã làm. Có thể bỏ quyền rồi **Lưu phạm vi** để trở về chỉ kiểm tra. Cấu hình/lịch sử được bảo vệ theo tài khoản Windows.

Recycle Bin, cache NVIDIA, sửa Windows và startup không chạy trong cấu hình tự động này; dùng công cụ riêng khi cần. Phần nguồn không đọc đủ, mục bị bỏ qua và lỗi lịch sử đều được báo rõ. Dọn dung lượng không bảo đảm FPS hay tốc độ tăng.

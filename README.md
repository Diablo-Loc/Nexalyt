# Nexalyt — System Performance Suite

Windows x64 · C#14 / .NET10LTS · WPF/MVVM · modular monolith · offline-first.

Nexalyt hướng đến Observe → Diagnose → Recommend → Apply khi người dùng cho phép → Verify. Giữ đủ [chín nhóm chức năng](docs/PRODUCT-MODULES.md) và [roadmap Phase00–07](docs/ROADMAP.md). Phase 01 đã chốt làm nền ở mức Conditional Complete. Phase 02 — Gaming Lab v1 đã chốt Conditional Complete; có capture PresentMon/ETW, phân tích, lưu/mở phiên và chẩn đoán Local/Gemini tùy chọn. Phase 03 — Diagnostics v1 đã chốt Conditional Complete trong phạm vi hai luồng chỉ đọc: hai tab chẩn đoán hệ thống và điều tra phiên game, dùng lại dữ liệu hiện có; đã đọc trường lỗi chọn lọc System/Application, phân biệt ứng dụng/module và đối chiếu UTC với phiên game mới; giữ rõ nguồn thiếu, dữ liệu lịch sử và giới hạn đối chiếu thời gian. Các điều kiện phát hành vẫn mở. Trạng thái duy nhất: [PROJECT_STATUS](PROJECT_STATUS.md); bằng chứng chi tiết: [kế hoạch Phase01](docs/plans/phase-01-trusted-monitor.md).

## Nexalyt 1.0.0 Stable

Thông báo cập nhật: bản cài kiểm tra Stable trên GitHub sau khi khởi động, tối đa mỗi
12 giờ và tránh lúc đang benchmark/bảo trì. Có thể tắt trong Cài đặt. Không gửi log,
không tự tải/chạy bộ cài; người dùng xem thay đổi rồi nâng cấp từ trang chính thức.
Các tag phase, bản nháp, Pre-release hoặc Release thiếu bộ cài/SHA256 không được báo
là bản cập nhật khả dụng. Bản 1.0.0 giữ nguyên guard và phân biệt nguồn thiếu/N/A;
không cam kết mọi cảm biến trên mọi phần cứng hoặc tự sửa mọi lỗi Windows.

Miễn phí toàn bộ tính năng, không Premium hoặc đăng nhập bắt buộc; source giữ riêng tư. Nhà phát triển Nguyễn Đăk Lộc · nexalyt.support@gmail.com. [Nexalyt v1.0.0 đã phát hành](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/tag/v1.0.0) ngày29/11/2026 trên kho phân phối riêng (không phải remote source). Ba tệp tải công khai đã đối chiếu SHA256; EXE thật xác nhận kênh cập nhật. Tệp cục bộ: artifacts/Nexalyt-1.0.0-Stable. Giới hạn còn lại ghi rõ trong release notes.

Bộ cài Windows11 x64 có runtime riêng, worker và trình thu Gaming. Nâng cấp bằng bộ cài mới sau khi đóng app; gỡ qua Windows Apps, giữ nguyên dữ liệu tài khoản/tệp xuất. About có kiểm tra bản ổn định mới và mở trang tải. Hỗ trợ cho xem trước và gửi trực tiếp khi người dùng đồng ý; ZIP và email là phương án dự phòng. Không updater nền hoặc tự gửi dữ liệu. [Cách build, phát hành và bằng chứng RC](docs/PHASE07-RELEASE.md).

## Trải nghiệm sản phẩm Phase06

- **Cài đặt:** lưu Tiếng Việt/English, chế độ Tiêu chuẩn/Tiết kiệm/Tùy chỉnh, cửa sổ và mặc định ghi phiên. Tiết kiệm giảm nhịp trình bày, giữ nguyên mẫu nguồn/benchmark và guard. Một số chuỗi kỹ thuật gốc chưa dịch.
- **Ghi số liệu hệ thống:** Bắt đầu ghi → Dừng ghi → Lịch sử & Phiên ghi → xuất tệp .nxlrec mới hoặc mở tệp đã lưu. Ghi trong RAM không đồng nghĩa đã lưu; xuất được kiểm chứng trước khi báo thành công. Không có collector thứ hai.
- **Hỗ trợ & Góp ý:** mô tả, ảnh tùy chọn, xem trước và gửi trực tiếp; chỉ báo đã gửi khi có xác nhận tiếp nhận. Lỗi được ghi cục bộ và chuẩn bị sẵn log đã lọc, crash mời gửi khi mở lại. Có thể từ chối hoặc lưu ZIP; không tự gửi, không lấy API key. Hãy kiểm tra thông tin riêng trong ảnh.
- Diagnostics có thể chuyển chính phiên đang xem sang Gaming Lab; từ Settings Gemini quay lại đúng nơi gọi.

[Bàn giao Phase06](docs/PHASE06-PRODUCT-EXPERIENCE.md) ghi bằng chứng và giới hạn. Phase06 v1 được chủ sản phẩm chốt Conditional Complete tại9a172c0; installer, phân phối miễn phí, kênh hỗ trợ và kiểm tra bản mới thuộc Phase07.

## Chức năng hiện có

Một ứng dụng chung với bốn khu vực: **Live · History/Recording · Hardware · Details**. Live là màn hình mặc định; Pause và nút Recording luôn ở thanh thao tác. Start Recording mở phần xem phiên RAM, không tạo collector thứ hai. Hardware ghi rõ nguồn còn thử nghiệm hoặc chưa có nguồn; không suy từ N/A thành phần cứng không hỗ trợ.

- Preview được triển khai/duyệt đúng phạm vi tự Live CPU/RAM, power/battery, dung lượng ổ logic đã chọn và inventory display. Biểu đồ CPU/RAM/metric hỗ trợ dùng dữ liệu hiện có, có UTC/đơn vị/Min–Max–Avg và khoảng trống N/A chính xác.
- Start/Stop Recording độc lập với Live; thư viện chọn/xem lại/xóa tối đa8phiên RAM dùng chung300frames/8MiB dữ liệu được tính, thanh thời gian và snapshot các metric cùng frame; ghim mẫu cũ không làm dừng Live, tóm tắt thời lượng và chất lượng. Mỗi capture tối đa5 phút nguồn; rolling history vẫn có giới hạn riêng300frames/8MiB; không phải giới hạn heap. Bản RAM mất khi đóng app nếu chưa xuất/ghi thành công; có thể xuất bản sao .nxlrec đã kiểm chứng.
- Recording/replay mới giữ các counter GPU/đĩa đã có và snapshot inventory/health theo thời gian gốc; chọn counter để vẽ biểu đồ, không mang giá trị cũ qua mẫu thiếu. Mô tả thiết bị bị lược khỏi dữ liệu lưu. Schema mới vẫn đọc file số liệu cũ. Bản 401991d đã ghi và mở lại 31 mẫu thật, chọn CPU/RAM/counter và timeline trong cùng Dashboard; helper xác minh riêng context tổng hợp.
- WPF Modern Dark nhẹ, Advanced Details, bảng lịch sử và high-contrast. Collector chạy trong worker riêng với timeout/cancellation, Pause và xác minh cleanup; không tối ưu/sửa Windows.

Bản Preview cảm biến đã đọc NVMe health và dữ liệu NVIDIA thật, gồm VRAM, xung và công suất do driver báo. Đánh thức GPU cần đồng ý riêng trong cấu hình Preview. App loại nhiệt độ hoặc công suất bất thường theo kiểm tra chất lượng. Nhiệt, xung và công suất CPU chưa có nguồn bật. Trạng thái iGPU/dGPU đang hoạt động hay nghỉ vẫn chưa xác định. N/A không phải0 hoặc kết luận phần cứng không hỗ trợ. Dung lượng ổ logic không phải SSD health; tên display không xác định GPU vật lý/Active/Idle. Workflow ghi file/list/playback/xóa có xác nhận đã tích hợp, mặc định tắt; chỉ bật trong phạm vi Preview được duyệt. Ngày 16/11, storage worker đã lưu–mở lại–xóa đúng file thử schema2 mới. Dashboard ghi 31 mẫu thật (140.939 byte), Stop vẫn Live, báo hoàn tất đúng, liệt kê và mở lại đủ 31 mẫu với biểu đồ/timeline; hộp xóa được hủy, file giữ nguyên. Worker và UI thoát bình thường mã 0. Đây là kiểm chứng hữu hạn, không phải toàn bộ Phase01 PASS. HR12 vẫn Open và chưa cho phép kích hoạt recording đĩa rộng rãi; M03 và các gate accuracy/resources/endurance/dGPU/Windows còn mở. Codec trong RAM không chứng nhận persistence hoặc độ bền dữ liệu. Không có dữ liệu giả trong production.

Diagnostics có trợ lý Gemini tùy chọn ở góc phải dưới của cả hai tab. Trợ lý dùng mục đang chọn, giải thích bằng chứng/giới hạn và hướng kiểm chứng; Local vẫn hoạt động không cần key. Mở chat → tải/chọn model từ API → nhập câu hỏi → Gửi. Có thể xem trước dữ liệu gửi và Dừng yêu cầu. Key/model lưu bảo vệ theo tài khoản Windows; hội thoại chỉ giữ trong RAM có giới hạn, không vào .nxbench. AI không tự sửa máy.

Diagnostics Local phân biệt các nhóm crash theo ứng dụng/module/mã và hướng kiểm chứng theo từng spike; tận dụng số đo nhiệt, cảnh báo sức khỏe ổ đã thu khi có. Sự kiện Windows được phân biệt trùng tên game, thuộc app khác hay chưa xác định thiết bị; tên trùng/gần giờ không xác nhận nguyên nhân. Trong **Điều tra hiệu năng game**, bấm **Mở phân tích ↗** để xem chính phiên và khoảng đó ở Gaming Lab, không cần mở tệp lại. Kết quả hệ thống có giờ phân tích; bấm **Phân tích số đo** để cập nhật. Không tự thu nguồn mới hoặc sửa Windows.
Phase 04 — Safe System Maintenance v1 đã chốt **Conditional Complete**; **Làm mới Windows v1** được chủ sản phẩm chốt bổ sung ngày 28/11/2026. Dọn dẹp, Repair, Startup và luồng một nút dùng chung các tác vụ/lịch sử đã có; xem trước và xác nhận đúng phạm vi trước khi thay đổi. Nhật ký bền vững bảo vệ theo tài khoản; xóa vĩnh viễn và Windows Repair không có cam kết Undo. Đã kiểm tra Windows và restart thật, không giả định đã sửa corruption hoặc tăng hiệu năng. Xem [phạm vi, bằng chứng và giới hạn Phase 04](docs/PHASE04-HANDOFF.md).

Phase 05 v1 — Tối ưu chuyên sâu đã chốt **Conditional Complete** ngày 28/11/2026 trong phạm vi được hỗ trợ, gồm Deep Storage, Advanced Uninstaller, Services & Autoruns, Tweaks/Power/GPU và Smart Optimize. Xem [bàn giao Phase 05](docs/PHASE05-HANDOFF.md). Phase 03 đã được nâng chiều sâu trên nguồn hiện có; giữ UI và các tag, công bố giới hạn điều tra sâu; Phase06 đã bàn giao triển khai theo phạm vi ở trên.
Gaming Lab đã nâng chiều sâu Local Diagnosis bằng bối cảnh trước–trong–sau spike/pacing/FPS giảm kéo dài. Trong **Quản lý phiên benchmark**, chọn phiên đối chiếu và mở **Hai khoảng gameplay & điều kiện đo** để chọn riêng hai đoạn; xem cảnh báo trước khi diễn giải chênh lệch. GPU chưa xác minh cùng adapter không được ghép với game; thiếu GPU Busy/Wait giữ nguyên N/A. File cũ giữ bằng chứng gốc, không tự được nâng độ tin cậy. Một cặp KPI không chứng minh tăng hiệu năng.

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

### Safe Cleaner — phạm vi v1
Mở Nexalyt quyền thường → Dọn dẹp & Tối ưu → Kiểm tra → chọn tệp → Xem trước dọn Temp → xác nhận đúng danh sách. Mặc định không chọn tệp. Chỉ hỗ trợ một số loại tệp cũ trong Temp tài khoản; tệp đang dùng/đổi/link/quyền không an toàn bị bỏ qua. NVIDIA cache và Recycle Bin là tùy chọn riêng. Xóa vĩnh viễn không có Undo. Nhật ký dọn trực tiếp được DPAPI CurrentUser bảo vệ tại %LocalAppData%/Nexalyt.Maintenance và hiện trong Lịch sử & Ghi lại; đầy quota hoặc không xác minh được nhật ký sẽ khóa dọn. Trong môi trường bị giới hạn quyền, hãy giữ trạng thái bị từ chối, không tự nâng quyền hoặc sửa ACL. Xem PROJECT_STATUS.md để biết bằng chứng và giới hạn của mốc Conditional Complete.

### Windows Repair và Startup/App Manager — phạm vi hiện tại

Trong **Sửa chữa Windows**, chọn kiểm tra nhanh DISM trước → Tiếp tục → đọc xác nhận → tự xác nhận UAC. Chỉ chọn ScanHealth/SFC kiểm tra khi cần quét sâu. RestoreHealth/SFC sửa chữa có thay đổi hệ thống, không có Undo và không tự chạy. Giữ app/nguồn điện ổn định; Nexalyt không cưỡng bức dừng servicing. Xem kết quả gốc và Lịch sử; không coi exit 0 hoặc không có cảnh báo là máy hoàn toàn khỏe.

Trong **Ứng dụng & Khởi động**, bấm Tải danh sách, chọn mục rồi bật/tắt hoặc khôi phục khi nút khả dụng. Chỉ trạng thái HKCU đã nhận diện được quản lý trực tiếp; mục hệ thống/bảo mật/nguồn khác giữ nguyên và dùng Windows Settings. Khôi phục cần lịch sử và trạng thái hiện tại khớp. Danh sách ứng dụng Win32 chỉ để xem; gỡ cài đặt được mở trong Windows. Chưa kiểm chứng hành vi sau đăng nhập lại trên mọi bản Windows. Xem PROJECT_STATUS.md cho bằng chứng và giới hạn của bản này.

### Một nút Làm mới Windows

Vào **Dọn dẹp & Tối ưu → Làm mới Windows**, bấm **Bắt đầu làm mới**, đọc phạm vi rồi xác nhận. Không bắt buộc thiết lập trước. Mở trang hoặc mở lại app không tự cấp quyền hay chạy dọn/sửa. Muốn chỉ kiểm tra hoặc đổi phạm vi đã lưu, dùng **Tùy chỉnh chuyên sâu**. Kết quả từng bước và phần chưa xác minh hiện ngay trên trang và trong lịch sử.

Phạm vi tiêu chuẩn được xác nhận có thể dọn .tmp/.temp không đổi ít nhất 30 ngày trong Temp tài khoản, kể cả thư mục con trong giới hạn; tối đa 40 tệp / 256 MiB mỗi lượt. Tệp cũ vẫn có thể cần cho ứng dụng. Xóa vĩnh viễn không có Undo. **Dừng an toàn** dừng công việc tiếp theo khi khả thi, không khôi phục phần đã làm và không cưỡng bức dừng servicing. Cấu hình/lịch sử được bảo vệ theo tài khoản Windows.

Kiểm tra Windows dùng DISM ScanHealth và SFC /verifyonly hiện có; chỉ sửa khi công cụ xác nhận lỗi và lượt chạy được phép sửa. Không có corruption thì không gọi sửa chữa. UAC do người dùng xác nhận, không tự restart. Recycle Bin, NVIDIA cache, startup và các tối ưu chuyên sâu không được ngầm thêm vào lượt tiêu chuẩn. Sau restart, app khôi phục việc đã làm/còn chờ và đối chiếu chỉ đọc, không phát lại dọn/sửa. Nguồn thiếu và kết quả một phần được giữ rõ; không hứa sửa mọi lỗi hoặc làm Windows tương đương cài mới.

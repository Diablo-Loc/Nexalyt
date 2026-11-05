# Compatibility matrix

Observed2026-11-05 Compatibility DEVELOPMENT LAB update:current Windows11 Home Single Language23H2/22631.6199 x64,standard user,.NET10.0.14,frozened7107b combined Preview. One explicit owner-approved201-frame trial observed CPU/RAM,battery remaining/charging/AC,selected C: reported/caller-available space and startup Intel UHD/NVIDIA RTX4060 display inventory. Actual Pause/worker exit0/cleanupFalse and normal UI kernel exit0 observed. This extends limited current-machine functional evidence,NOT API accuracy parity,all physical GPUs/SSD health,dGPU wake,resource/endurance/Beta/support qualification. M03 stays Open;other Windows/editions/hardware remain Not tested. Scope/limits in current combined packet and Phase01 report;no OS update.

Observed2026-11-02 Compatibility DEVELOPMENT LAB: Windows11 Home Single Language23H2/22631.6199 x64, standard user, .NET10.0.14, exact MVP sourceff74491/private deployment. Real CPU/RAM30-frame shown Dashboard/history/automatic Stop succeeded with59 Measured +1 CPU warmup N/A, worker/UI exit0. This is technical/limited tested compatibility, not official vendor support (Home23H2 servicing ended), broad Windows support or source-accuracy/endurance certification. Windows10/other11 editions/builds/hardware/driver matrices remain Not tested; M03 Open. See Phase01 report for exact artifacts/resources/limits. No forced OS update.

Owner2026-11-02 supersedes the historical absolute serviced-client lab veto below. Windows10/11 x64 breadth is a compatibility goal when runtime/APIs permit, with detection/fallback/N/A; not a blanket vendor-support claim. Track separately technical capability, observed tested compatibility and official support. Current23H2/22631.6199 is conditionally authorized for ONE bounded CPU/RAM Compatibility Development Lab after technical preflight; no forced update. M03 stays Open; Private Beta/release declarations need their own matrix/evidence.

Mục tiêu tương thích là Windows10/11 x64 khi runtime/API cho phép; công bố hỗ trợ chính thức cần matrix và lifecycle phù hợp [S01]. `net10.0-windows` là compile target, không tự bảo đảm edition/lifecycle. Doctor kiểm tra OS major>=10 và kiến trúc x64; không chứng nhận support lifecycle hoặc phân biệt mọi Windows Server build. Người review phải ghi đúng edition/build khi test. SDK pin10.0.403; patch update qua review.

| Cấu hình | Phase 00 | Live modules tương lai | Điều kiện công bố hỗ trợ |
| --- | --- | --- | --- |
| Windows 11 x64 serviced edition/build | Target; chưa có evidence trên client được hỗ trợ | Chưa test | Matrix từng build/edition cần evidence |
| Windows11 Home Single Language23H2/22631.6199 x64 | Local foundation verified; M03 vẫn Open | CPU/RAM bounded Development Lab30 frames/cleanup verified2026-11-02; còn thiếu parity/endurance | Chỉ limited tested compatibility; không còn vendor servicing |
| Windows10 x64, edition/build cụ thể | Compatibility goal; chưa test | Chưa test | Runtime/API/lifecycle và matrix riêng trước công bố |
| Windows 11 Home/Pro vs Enterprise/Education | Chưa test riêng | Chưa test | Lifecycle khác nhau, không suy từ version name |
| Intel / AMD CPU, <=64 logical CPUs | Synthetic không phụ thuộc vendor | Chưa test | CPU counters + sensor adapter lab |
| >64 logical CPUs / processor groups | Không collect | Unsupported đến khi có ADR | Multi-group semantics/test |
| NVIDIA RTX 4060 laptop + iGPU/hybrid | Chưa xác nhận máy baseline thực tế | Chưa test | Device/driver/MUX identity và per-adapter capture |
| AMD / Intel discrete/integrated GPU | Synthetic shell | Chưa test | Provider/API/driver-specific matrix |
| AC / battery / sleep/resume / unplug | Không đọc power | Chưa test | Session discontinuity + sentinel tests |
| HAGS / VRR / VSync / frame generation | Không capture | Chưa test | Schema + limitations + separate display/present stats |
| HVCI / Secure Boot / standard user | Không yêu cầu tắt, asInvoker | Chưa test sensor driver | Fail unavailable nếu bị chặn |
| Anti-cheat / protected process | Không attach | Chưa test | Không bypass; unsupported khi bị chặn |
| OEM fan tools / other sensor apps | Không access sensor | Chưa test conflict | Controlled lab concurrency/recovery |
| VM / RDP | Có thể build, chưa UI-certified | Sensor/timing có giới hạn | VM không chứng minh laptop hardware support |
| ARM64 / x86 / Linux / macOS | Ngoài target | Không hỗ trợ | ADR và roadmap mới nếu mở phạm vi |

Mỗi dòng lab cần machine alias, OS edition/build/patch, CPU/GPU IDs đã redacted, BIOS/driver/provider version, security state, scenario, date, result, reviewer và link evidence. Status chuẩn: Not tested / Pass / Fail / Unsupported / Partial. Phase 00 không tự điền Pass cho phần cứng.

## Mục tiêu hỗ trợ Windows rộng — chưa là cam kết mọi bản

Owner strategy2026-11-02 mở mục tiêu tương thích sang Windows10/11 x64, với capability detection và Unsupported/Unavailable rõ cho module không phù hợp; không bắt mọi máy phải có đủ sensor. Windows10 (kể cả LTSC/ESU theo edition cụ thể) cần runtime/WPF/API/native dependency review và matrix riêng trước công bố. Windows cũ hơn, Server, ARM64/x86 vẫn cần quyết định phạm vi riêng. Việc .NET hỗ trợ một OS không tự chứng nhận Nexalyt; việc app chạy được không đồng nghĩa OS còn servicing.

Không thể bảo đảm "mọi Windows/mọi bản" với stack/API/driver và lifecycle khác nhau. Không đổi runtime, hạ gates hoặc chạy API bị chặn để đạt slogan đó. `net10.0-windows`/suffix platform trong lock chỉ là compile target, không là lời hứa hỗ trợ Windows7 hay mọi build. Xem [.NET10 supported OS](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md). Mục tiêu mở rộng được ghi nhận, implementation/qualification vẫn pending.

## Audit M03 — môi trường hiện tại không đủ điều kiện chứng nhận

Máy chạy kiểm tra ngày 2026-10-21: Windows 11 Home Single Language (CoreSingleLanguage), 23H2, build 22631, x64. Microsoft kết thúc hỗ trợ Home/Pro 23H2 ngày 2025-11-11 theo giờ PT (trang lifecycle có thể hiển thị ngày 12 theo múi giờ). Vì vậy kết quả local chỉ chứng minh scaffold build/test trên máy này, không chứng minh compatibility target còn servicing. Home/Pro 24H2 cũng đã hết hạn tại ngày audit; không tự chọn nó làm môi trường thay thế. Kiểm tra lại edition/version và lifecycle đúng ngày chạy, không dùng tên version chung thay bằng chứng.

Nguồn: [Microsoft Home/Pro lifecycle](https://learn.microsoft.com/en-us/lifecycle/products/windows-11-home-and-pro), [.NET 10 supported OS](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md). CI windows-2025 là hosted build environment, không thay phép thử Windows 11 client/hardware.

M03 giữ **Medium / Open: external evidence pending**. Xem [kế hoạch môi trường được hỗ trợ](SUPPORTED-ENVIRONMENT-TEST-PLAN.md). Không update Windows, đổi edition/security hoặc chạy sửa chữa để đóng finding này. Doctor chỉ kiểm tra prerequisites, không là lifecycle certification.

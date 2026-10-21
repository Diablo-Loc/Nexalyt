# Compatibility matrix

Target sản phẩm là Windows 11 x64 còn được Microsoft servicing, .NET 10 LTS ở bản patch được hỗ trợ [S01]. `net10.0-windows` là compile target, không tự bảo đảm Windows 11 edition/lifecycle. Doctor kiểm tra OS build>=22000 và kiến trúc x64; không chứng nhận support lifecycle hoặc phân biệt mọi Windows Server build. Người review phải ghi đúng edition/build khi test. SDK pin 10.0.402 tại baseline; patch update qua review.

| Cấu hình | Phase 00 | Live modules tương lai | Điều kiện công bố hỗ trợ |
| --- | --- | --- | --- |
| Windows 11 x64 serviced edition/build | Target; local build evidence trong VALIDATION | Chưa test | Matrix từng build/edition cần evidence |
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
| ARM64 / x86 / Windows 10 / Linux / macOS | Ngoài target | Không hỗ trợ | ADR và roadmap mới nếu mở phạm vi |

Mỗi dòng lab cần machine alias, OS edition/build/patch, CPU/GPU IDs đã redacted, BIOS/driver/provider version, security state, scenario, date, result, reviewer và link evidence. Status chuẩn: Not tested / Pass / Fail / Unsupported / Partial. Phase 00 không tự điền Pass cho phần cứng.

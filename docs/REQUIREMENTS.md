# Yêu cầu và traceability

Mục tiêu: bộ công cụ quan sát và phân tích có nguồn gốc dữ liệu rõ ràng, vận hành ổn định trên các cấu hình đã được kiểm chứng. Hướng tới sản phẩm thương mại dễ bảo trì; Phase 00 chưa đủ điều kiện phát hành.

| ID | Yêu cầu | Tiêu chí / bằng chứng | Phase |
| --- | --- | --- | --- |
| R00 | Nexalyt dùng nhất quán cho root, solution, namespace, assembly, executable, docs, CI | Brand contract + repository check + build output | 00 |
| R01 | Windows 11 x64, .NET 10 LTS, WPF/MVVM | SDK pin, x64 output, UI composition, build | 00 |
| R02 | Modular monolith, dependency hướng vào domain/contracts | Architecture tests + csproj allowlist + ADR | 00 |
| R03 | Không thay đổi Windows, không live collector Phase 00 | Synthetic-only, asInvoker, source review, capability baseline | 00 |
| R04 | Missing/invalid/stale khác zero, có nguồn/unit/thời gian/quality | Domain invariants và tests | 00; envelope mở rộng 01 |
| R05 | Offline-first, không telemetry/API mặc định | App không network dependency; test chặn mạng tại lab | 00–01 |
| R06 | Lỗi collector không treo UI, timeout/cancel, bounded buffer | Fault injection, endurance, cancellation tests | 01–03 |
| R07 | CPU/RAM/battery/inventory dùng documented API, capability detection | Contract fixtures + actual-machine parity có semantics | 01 |
| R08 | Sensor không bảo đảm mọi máy, provider version và provenance | License review, hardware matrix, HVCI/driver review | 01 |
| R09 | FPS/frame pacing có định nghĩa chính xác, phân biệt presented/displayed/generated | Pinned PresentMon schema + golden fixtures + ETW loss tests | 02 |
| R10 | Chẩn đoán có evidence và mức chắc chắn, tránh khẳng định nhân quả | Rule IDs/version + counterexamples + reproducibility | 03 |
| R11 | Lưu local bounded, export có preview/redaction/consent | Quota, corruption, migration, traversal, privacy tests trước persistence; recording/history từ01, reports/recovery mở rộng03–04 | 01–04 |
| R12 | Optimization/gaming profiles có lý do, rủi ro và before/after evidence | Advisory trước, controlled actions chỉ sau review/consent và noise-aware trials | 05 |
| R13 | Release có security/license/accessibility/compatibility gates | Review ký nhận, SBOM, signed package, rollback rehearsal | 06 |
| R14 | Không auto optimization trước gates | Phase00 chỉ contracts/fake tests; runtime default deny, per-action authority; CI không cấp quyền OS | 00–06 |
| R15 | Safe Cleaner: temp/cache/space/duplicates, scan-first | Scope allowlist, preview, quarantine/reparse/race/data-loss tests; không broad delete | 04 |
| R16 | App & Startup Manager: installed apps, official uninstallers, startup/background analysis | Identity/version/permission review, explicit action consent, no arbitrary process killer | 04 |
| R17 | Windows Health & Repair: integrity, SFC/DISM, Defender/update/storage diagnostics | Read-only assessment trước; any repair chỉ authorized isolated action tests; no disabling protection | 03–04 |
| R18 | History & Recovery: snapshots/audit/change history/report/rollback | Typed journal, crash/partial failure, rollback supportedness rõ; không hứa restore-point toàn năng | 01–06 |
| R19 | Safe Action Executor design | Least privilege, deny/default, consent binding, allowlist, durable journal, pre/post validation; Phase00 simulation only | 00 design; 04–05 implementation gated |
| R20 | Optional research tools (REA) | Documentation-first, permitted analysis, provenance/license/config review + approval, independent corroboration; no production integration | Development only, pending |

## Phạm vi sản phẩm dự kiến

Canonical product coverage nằm trong [PRODUCT-MODULES](PRODUCT-MODULES.md), đủ 9 nhóm của [Official Handover](OFFICIAL-HANDOVER.md). Runtime mutation vẫn bị cấm trong Phase00; phạm vi design không là permission thực thi.

Không ép xung/undervolt, điều khiển quạt/EC, registry cleaner, RAM cleaner, driver updater, kill-process booster, chỉnh boot/timer/scheduler, tắt bảo mật hoặc tự sửa Windows. Không hứa mọi phần cứng, kết quả chính xác 100% hoặc kéo dài tuổi thọ. Không tự đưa API vào Phase 00–06.

## Ngân sách chất lượng đề xuất — chưa đo

Ở profile thu thập thông thường tương lai: CPU app trung bình <=1% tổng logical capacity trên máy baseline, working set steady <=200 MiB, UI phản hồi p95 <=100 ms trong kịch bản xác định, endurance >=8 giờ không tăng memory không giới hạn. Phải định nghĩa máy, release build, thời gian, tần suất lấy mẫu, công cụ và nhiễu nền trước khi dùng các ngưỡng. Baseline máy yếu có thể cần profile giảm sampling theo ADR. Không dùng các số này làm marketing khi chưa có evidence.

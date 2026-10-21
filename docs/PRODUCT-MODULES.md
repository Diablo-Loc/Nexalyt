# Product groups and ownership

Canonical scope theo Official Project Handover, không thay đổi mục tiêu khi remediation. Group là ownership của sản phẩm, không yêu cầu tạo empty project. Tất cả functionality thật dưới đây chưa triển khai trong Phase00.

| Group ID | Nhóm bắt buộc | Nội dung | Phase chính | Requirement |
| --- | --- | --- | --- | --- |
| system-overview | System Overview | Hardware/OS/driver/config/status inventory | 01 | R07 |
| hardware-monitor | Hardware Monitor | CPU/GPU/RAM/VRAM/SSD, nhiệt/power/clocks, history/recording theo capability | 01 | R04/R06/R08/R11 |
| gaming-benchmark | Gaming & Benchmark Lab | FPS/frametime/1% low/stutter, driver comparison, controlled benchmark sessions | 02 | R09 |
| diagnostics | Diagnostics Center | Event Logs/BSOD/Windows errors/bottlenecks, evidence-based reasoning | 03 | R10 |
| safe-cleaner | Safe Cleaner | Temp/cache/space/duplicates scan và deletion an toàn có consent | 04 | R15/R19 |
| app-startup | App & Startup Manager | Installed apps, official uninstallers, startup/background analysis | 04 | R16/R19 |
| windows-health-repair | Windows Health & Repair | Integrity/SFC/DISM/Defender/update/storage assessment; gated repair | 03–04 | R17/R19 |
| safe-optimization | Safe Optimization Lab | CPU/GPU/RAM/SSD advisory, Gaming Profiles/services analysis, before–after trials | 05 | R12/R14/R19 |
| history-recovery | History & Recovery | Snapshots, audit/change history, reports và rollback khi khả thi | 01–06 | R11/R18/R19 |

Cross-cutting: Measurement Engine quản lý sampling/quality/provenance; HAL che vendor adapter bằng typed capability contracts; Evidence Engine liên kết observation với rule/version/uncertainty; Safe Action Executor là ranh giới duy nhất cho approved mutation tương lai; G00–G06 kiểm soát activation/release. Không module UI/rule/research nào tự gọi OS writer. Không coi correlation là causation hoặc mock là hardware data.

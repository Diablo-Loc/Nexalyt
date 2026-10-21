# Roadmap Nexalyt — Phase 00–06

Canonical roadmap theo Official Project Handover. Hiện chỉ Phase00 remediation được phép: design/contracts/fake tests/tooling, chưa Phase01 và chưa real system actions. Hoàn tất một phase không tự cấp quyền phase kế tiếp. ADR 0008 thay thế cách phân phase của baseline cũ; giữ công nghệ, ranh giới module và safety gates.

| Phase | Phạm vi | Điều kiện kết thúc | Chưa được tự làm |
| --- | --- | --- | --- |
| 00 — Foundation & Safety Architecture | Requirements/9-group traceability, architecture/ADR, HAL/Measurement/Evidence/Safe Action designs, contracts and fake tests, repo/CI/packaging | G00, findings closure/evidence, owner acceptance; supported-platform evidence vẫn bắt buộc | Collector, OS writer, driver/service install, Phase01 |
| 01 — Trusted Hardware Monitor | System Overview; CPU/GPU/RAM/VRAM/SSD sensors theo capability; source/device/time/unit/validity; bounded history/recording | G01–G04 theo adapter, exact dependency/license/native review, authorized Windows11 lab, no synthetic in production | Unsupported probing, tự cài driver, security bypass, benchmark/repair |
| 02 — Gaming Performance Lab | FPS/frametime/1% low/stutter, sessions, driver comparison, controlled benchmark protocol | Versioned PresentMon schema, golden traces/drop counts, repeatability, permissions/anti-cheat/hybrid/HAGS matrix | Tự đổi driver hoặc chạy stress/benchmark trên host chưa được phép |
| 03 — System Diagnostics & Evidence Engine | Event Logs/BSOD/Windows errors, bottlenecks, system/update/storage assessment, evidence/rule IDs | Independent validation/counterexamples, redaction, Insufficient Evidence khi thiếu, correlation khác causation | Tự repair, suy nguyên nhân khi không đủ evidence |
| 04 — Safe System Maintenance | Safe Cleaner; App & Startup Manager; Windows Health & Repair; History & Recovery; gated executor sau review | Scan-first, explicit per-action consent, allowlist, pre/post checks, app/target scope, isolated failure/recovery tests và human approval | Broad deletion, arbitrary shell, unapproved uninstall/repair/startup/service/security changes |
| 05 — Evidence-Based Optimization | CPU/GPU/RAM/SSD advisory/controlled optimization, Gaming Profiles, services analysis, before/after measurements | Evidence vượt nhiễu, narrow approved actions, deny-by-default executor, audit journal/rollback khi khả thi, G01–G05 | Auto tuning by default, unproven tweaks, security disabling, OC/undervolt |
| 06 — Compatibility, Hardening & Release | Accessibility/localization, endurance/overhead, hardware/OS matrix, SBOM/licenses, signing/distribution/recovery/support | G06 human approval đúng commit/artifact, no unresolved critical/high, real release evidence | Tự publish/install/update hoặc biến CI xanh thành quyền phát hành |

API/AI assessment is a possible extension **after 06**, requiring a new ADR, consent, redaction, secret handling, offline fallback and evaluation dataset. No API scaffold is activated now.

OS-changing actions thuộc kế hoạch 04–05, chỉ được cân nhắc khi từng action qua gates và được phê duyệt riêng. Phase00 chỉ thiết kế/hợp đồng/mô phỏng, không implementation writer. Restore points không bảo đảm rollback mọi hành động; các hành động cấm trong SAFETY.md không được mở bằng config hay bởi REA. History & Recovery là năng lực xuyên 01–06, không chỉ một màn hình ở cuối dự án.

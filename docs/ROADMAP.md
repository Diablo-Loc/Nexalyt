# Roadmap Nexalyt — Phase 00–06

Owner strategy2026-11-02,operation clarified2026-11-03: retain all9 modules/Phase00–06/architecture, deliver Phase01 by usable outcomes. Development Lab/Private Beta/Commercial Release levels follow QUALITY-GATES.md; servicing status alone is not a development veto. Windows10/11 x64 capability/fallback compatibility is a goal, not an untested support claim. HR12 recording is Open/off MVP's critical path; M03 compatibility stays Open. No Phase02 transition inferred.

| Phase01 outcome | Definition of Done |
| --- | --- |
| MVP-1 | Open -> automatically display reviewed safe CPU/RAM Live -> bounded RAM history/quality/provenance. Recording Start/Stop is separate and disk-gated. Preview finite<=600 reads/600s,Pause/Close with confirmed owned-worker exit,errors/N/A/responsive UI. Code/fixture authority is not native execution approval;no GPU/recording activation |
| MVP-2 | GPU/SSD/temperature/power via reviewed supported sources; measured dGPU wake; separate activation/dependency authority |
| MVP-3 | Usable Dashboard/history/quality/provenance, lightweight Modern Dark foundation and reusable WPF/MVVM; no full redesign before MVP-1 |
| MVP-4 | Real-source parity, own CPU/RAM/GPU overhead, endurance, sleep/wake, DPI and Windows compatibility evidence |

Phase01 Done requires Hardware Monitor acceptance with implemented/tested/unproven capabilities explicit. Initial unverified targets: idle CPU<1%, basic monitoring~1–2% or lower, total process RAM roughly<350MiB if feasible. Future equivalent-condition MSI Afterburner+RTSS comparisons include CPU/RAM/power/FPS/frametime; not authorized to run now.

Canonical roadmap follows the Official Project Handover. Owner granted Conditional PASS of00/cf87a32 and explicitly authorized01 on2026-10-21; see ADR0010 and Phase01 plan.01A is calculations/inactive shell;01B adds observations and compile-only fake-tested Windows adapter (ADR0011), not live monitoring/system actions. M03/native/lab/release gates remain;02 not authorized. ADR0008 preserves official sequence, stack and modules.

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

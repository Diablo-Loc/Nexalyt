# Roadmap Nexalyt — Phase 00–06

Owner strategy2026-11-02,operation clarified2026-11-03: retain all9 modules/Phase00–06/architecture, deliver Phase01 by usable outcomes. Development Lab/Private Beta/Commercial Release levels follow QUALITY-GATES.md; servicing status alone is not a development veto. Windows10/11 x64 capability/fallback compatibility is a goal, not an untested support claim. HR12 recording is Open/off MVP's critical path; M03 compatibility stays Open. The Phase 01 development baseline was frozen on 2026-11-22. Phase 02 — Gaming Lab v1 is Conditional Complete as of 2026-11-26; owner-approved Phase 03 Diagnostics is next. Real game capture and optional Gemini were authorized separately during Phase 02; historical offline-only wording below describes its initial scope.

| Phase01 outcome | Definition of Done |
| --- | --- |
| MVP-1 | Open -> automatically display reviewed safe CPU/RAM Live -> bounded RAM history/quality/provenance. Recording Start/Stop is separate and disk-gated. Preview finite<=600 reads/600s,Pause/Close with confirmed owned-worker exit,errors/N/A/responsive UI. Code/fixture authority is not native execution approval;no GPU/recording activation |
| MVP-2 | GPU/SSD/temperature/power via reviewed supported sources; measured dGPU wake; separate activation/dependency authority |
| MVP-3 | Usable Dashboard/history/quality/provenance, lightweight Modern Dark foundation and reusable WPF/MVVM; no full redesign before MVP-1 |
| MVP-4 | Real-source parity, own CPU/RAM/GPU overhead, endurance, sleep/wake, DPI and Windows compatibility evidence |

Phase01 Done requires Hardware Monitor acceptance with implemented/tested/unproven capabilities explicit. Initial unverified targets: idle CPU<1%, basic monitoring~1–2% or lower, total process RAM roughly<350MiB if feasible. Future equivalent-condition MSI Afterburner+RTSS comparisons include CPU/RAM/power/FPS/frametime; not authorized to run now.

Canonical roadmap follows the Official Project Handover. Owner granted Conditional PASS of00/cf87a32 and explicitly authorized01 on2026-10-21; see ADR0010 and Phase01 plan.01A is calculations/inactive shell;01B adds observations and compile-only fake-tested Windows adapter (ADR0011), not live monitoring/system actions. M03/native/lab/release gates remain. The Phase 02 authorization below applies to offline development. ADR0008 preserves official sequence, stack and modules.

| Phase | Phạm vi | Điều kiện kết thúc | Chưa được tự làm |
| --- | --- | --- | --- |
| 00 — Foundation & Safety Architecture | Requirements/9-group traceability, architecture/ADR, HAL/Measurement/Evidence/Safe Action designs, contracts and fake tests, repo/CI/packaging | G00, findings closure/evidence, owner acceptance; supported-platform evidence vẫn bắt buộc | Collector, OS writer, driver/service install, Phase01 |
| 01 — Trusted Hardware Monitor | System Overview; CPU/GPU/RAM/VRAM/SSD sensors theo capability; source/device/time/unit/validity; bounded history/recording | G01–G04 theo adapter, exact dependency/license/native review, authorized Windows11 lab, no synthetic in production | Unsupported probing, tự cài driver, security bypass, benchmark/repair |
| 02 — Gaming Performance Lab | FPS/frametime/1% low/stutter, sessions, comparisons, Local Diagnosis and optional Gemini | Gaming Lab v1 Conditional Complete (2026-11-26); long-run/game/Windows/hybrid/HAGS and overhead qualification remain open | Tự đổi driver hoặc chạy stress/benchmark trên host chưa được phép |
| 03 — System Diagnostics & Evidence Engine | Event Logs/BSOD/Windows errors, bottlenecks, system/update/storage assessment, evidence/rule IDs | Independent validation/counterexamples, redaction, Insufficient Evidence khi thiếu, correlation khác causation | Tự repair, suy nguyên nhân khi không đủ evidence |
| 04 — Safe System Maintenance | Safe Cleaner; App & Startup Manager; Windows Health & Repair; History & Recovery; gated executor sau review | Scan-first, explicit per-action consent, allowlist, pre/post checks, app/target scope, isolated failure/recovery tests và human approval | Broad deletion, arbitrary shell, unapproved uninstall/repair/startup/service/security changes |
| 05 — Evidence-Based Optimization | CPU/GPU/RAM/SSD advisory/controlled optimization, Gaming Profiles, services analysis, before/after measurements | Evidence vượt nhiễu, narrow approved actions, deny-by-default executor, audit journal/rollback khi khả thi, G01–G05 | Auto tuning by default, unproven tweaks, security disabling, OC/undervolt |
| 06 — Compatibility, Hardening & Release | Accessibility/localization, endurance/overhead, hardware/OS matrix, SBOM/licenses, signing/distribution/recovery/support | G06 human approval đúng commit/artifact, no unresolved critical/high, real release evidence | Tự publish/install/update hoặc biến CI xanh thành quyền phát hành |

The owner explicitly brought optional Gemini explanations into Phase 02. Local Diagnosis remains independent; API keys are protected locally with DPAPI CurrentUser, and benchmark evidence is sent to Google only on explicit Send. This exception does not authorize unrelated AI integrations or automatic system actions.

OS-changing actions thuộc kế hoạch 04–05, chỉ được cân nhắc khi từng action qua gates và được phê duyệt riêng. Phase00 chỉ thiết kế/hợp đồng/mô phỏng, không implementation writer. Restore points không bảo đảm rollback mọi hành động; các hành động cấm trong SAFETY.md không được mở bằng config hay bởi REA. History & Recovery là năng lực xuyên 01–06, không chỉ một màn hình ở cuối dự án.

## Phase 02 — Gaming Performance Lab delivery

1. **Offline import and frame metrics.** Read a user-selected trace against a supported, versioned PresentMon schema. Reject malformed, oversized or ambiguous data. Define frame semantics, loss and excluded samples. Verify FPS, frame times, 1% low and stutter on golden inputs.
2. **Session analysis.** Add a Gaming Lab page for import, frame-time charts and repeatable comparisons. Preserve capture metadata and flag unequal conditions or insufficient evidence. Use the existing UI and measurement foundations.
3. **Bounded live capture.** Enable explicit Start/Stop only after source/license, permissions, event loss and cleanup review. Validate overhead with and without Nexalyt before accepting real gaming measurements. Preserve OS, driver and anti-cheat boundaries.
4. **Qualification and handoff.** Verify repeatability, coverage on the declared Windows/hardware scope, timing accuracy, drop counts and cleanup. Deliver a local candidate for owner acceptance.

Continue Phase 03 Diagnostics, Phase 04 Safe Maintenance, Phase 05 Evidence-Based Optimization and Phase 06 Compatibility/Hardening/Release in order. Phase 01 compatibility, endurance, resource and storage findings carry into the appropriate qualification work without reopening the frozen baseline.

## Gaming Lab v1 handoff — 2026-11-26

Gaming Lab now supports real PresentMon capture, an optional consented UAC relay, bounded in-memory analysis up to 60 minutes, selected time ranges, session comparisons, shared hardware/process context, local evidence-based diagnosis and optional Gemini explanations. Timed elevated capture obtains ETW loss counters before teardown. An unavailable snapshot stays unknown.

The owner accepted Diagnosis UI on 2026-11-26 and authorized the Gaming Lab v1 Conditional Complete milestone after the final focused Release review. Capture and analysis, Local Diagnosis, optional real-key Gemini, protected Settings and archive replay form the v1 baseline. This closes the development milestone conditionally, not 100% qualification, Private Beta or Commercial Release. Long-session/high-FPS, hardware/Windows/game matrix, exact overhead and remaining data-quality limitations carry forward. Phase 03 is next: System Diagnostics & Evidence Engine. No Phase 03 implementation or new native source is included in this closure.

For owner long-session validation, run a 15-minute session first, then 30/60 minutes under comparable game settings. Keep Task Manager open and record Nexalyt UI/collector/relay/PresentMon private memory and working set at 5-minute intervals, with CPU usage and game FPS. A successful run ends on time or by Stop, yields usable charts/metrics, and releases capture processes within the cleanup window. Increasing memory at every interval, frozen UI, game regressions, incomplete cleanup, positive loss counters or unexplained missing samples require investigation. Unknown loss is recorded as unverified. Preserve full-session metrics when selecting gameplay/loading ranges. Use the save prompt after Stop/timed completion to save a new .nxbench archive (default Documents/Nexalyt/Benchmarks). Reopen it and compare metrics, selected range, hardware/process samples and loss status before closing. Unsaved sessions and chat history remain in RAM and disappear on close. A denied Documents write must be reported, not repaired through implicit security changes.


### Phase 03 next outcome

Start with a read-only, evidence-first Diagnostics screen: connect the existing sensor/benchmark context with specifically approved Windows event/error sources, show what happened, confidence, missing data and a safe verification step. Preserve correlation versus causation and privacy/redaction. Event Log/BSOD/driver access must be scoped before new native or privileged execution. No automatic repairs, driver updates or Windows changes; consented Apply belongs to later safety-gated phases.

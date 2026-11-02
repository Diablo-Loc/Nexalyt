# Nexalyt — System Performance Suite

Windows 11 x64 · C# 14 / .NET 10 LTS · WPF / MVVM · modular monolith · offline-first.

Owner strategy2026-11-02: Phase01 MVP-1 now implements explicit bounded CPU/RAM Development Lab Start/Stop/history. Default launch remains inactive. The reviewed `--cpu-ram-lab` composition accepts only a private profile lab deployment with verified ACLs/owners/hashes; never run from broad-ACL artifacts. Current owner authorizes ONE technical-preflight-gated30-sample trial on23H2, not arbitrary collectors. G03 human review stays Commercial Release mandatory/Pending. Windows10/11 compatibility is a capability/test goal; vendor support and actual observations are separate. See PROJECT_STATUS for real lab results, not fixture counts as hardware proof.

UI direction: premium, lightweight Modern Dark Dashboard is the FINAL target; this functional shell is not final design. Phase01 prioritizes monitoring correctness.01C5 provides friendly status, collapsed Advanced Details and semantic presentation resources; automated/basic inactive UI checks pass, human/full gates remain (see PROJECT_STATUS). No heavy UI dependency or whole-UI redesign.

01C6 adds dormant owned-process containment: one child/read, bounded versioned IPC, deadline/cancel, confirmed exit/pipe drain and retired-session Dashboard guidance. Verify launches ONLY the supplied-data console fixture under tests, never a hardware collector.01C8 adds a dormant CPU/RAM-only console host with guarded startup/idle exit and seven-file deployment verification; host is compiled/inspected, never executed by the suite or Desktop. SDK pin10.0.403 is owner-approved. Native/real-power/independent human review/lab gates remain Open; [ADR0015](docs/adr/0015-owned-collector-process-containment.md), [minimal CPU/RAM/GPU lab packet](docs/SUPPORTED-ENVIRONMENT-TEST-PLAN.md). No Administrator, Windows changes or Phase02.

01C7 adds worker-side parent EOF/deadline containment and one-way power-transition/session fencing, verified with real fixture processes and simulated power signals. Default inactive WPF does not register a power listener. Real sleep/resume, native-host startup/deployment/security and hardware lab remain unqualified; this is not permission to start a collector.

**Phase01 Trusted Hardware Monitor is in progress**, after owner Conditional PASS of Phase00/cf87a32.01A: pure CPU/RAM/battery calculations/inactive WPF shell.01B: versioned observations and Windows read adapter tested with fake APIs; native bindings are compile-only, not activated. Default app shows N/A with an explicit reason, never demo values. No live monitoring, diagnosis, storage, benchmark or optimizer is enabled. This is not a commercial release or evidence of FPS/lifetime improvement.

## Bắt đầu trên Windows

01C now has typed CPU/RAM/battery cards, refresh/cancel and display-only stale expiration.01C2 adds selectable read-only RAM history, source quality/provenance, truncation/budget status and Clear RAM without resetting source replay protection. Default app stays inactive/N/A, no fabricated readings. History is NOT live/saved; source-frame time drives retention, no polling. Model/supplied-reader and nonshown WPF control-binding tests are not native accuracy, complete UI or supported-Windows evidence; activation gates remain (ADR0012).

Current scope/next step: [PROJECT_STATUS](PROJECT_STATUS.md), [Phase01 delivery](docs/plans/phase-01-trusted-monitor.md), [acceptance ADR](docs/adr/0010-phase01-delivery-boundary.md), [M03 ledger](docs/audit/PHASE00-FINDINGS.md). All [9 groups](docs/PRODUCT-MODULES.md) remain in scope; no Windows mutation. REA remains an [inactive optional candidate](docs/RESEARCH-TOOLS.md).

01C3 adds current-display quality counts and actionable inactive/error/cancel/drain/stale guidance. Refresh is explicit, never an automatic retry or adapter activation; a read failure hides current values but preserves RAM history. Counts distinguish Synthetic from Measured; accepted data is not hardware qualification. Nonshown WPF panel binding tests do not certify full UI/accessibility/lab behavior.

01C4 owner-authorized shown inactive UI smoke now exercises actual startup/refresh/selection/clear/resize/scroll/normal shutdown, with no observed binding errors. Final-notification drain cleanup is fixed; DPI manifest, initial Refresh focus and grid Tab behavior are explicit. See the delivery plan for app-owned content renders/resources and the missing desktop-automation pipe. Real keyboard/Narrator/multi-monitor DPI, supported-client and native/endurance gates remain Open; default N/A is intentional, not a working live monitor.

01E1 bounded RAM buffer retains Conditional Technical PASS/checkpoint96cf2ad;01C2 connects it to Dashboard under the latest Phase01 Product Delivery authorization. [History contract](docs/HISTORY-RECORDING.md), [ADR0013](docs/adr/0013-bounded-history-recording-design.md). [ADR0014](docs/adr/0014-managed-recording-file-proposal.md) records the focused HR12 candidate/lab review; HR12/01E2 persistence stay blocked, NOT all Phase01. No persistent queue/store/new dependency; no repeated approval/research loop without new evidence. Phase02 unauthorized; native/full UI/heap/endurance/lab gates Open.

Đọc [SETUP-WINDOWS](docs/SETUP-WINDOWS.md), [STATUS](docs/STATUS.md), [SAFETY](docs/SAFETY.md), [QUALITY-GATES](docs/QUALITY-GATES.md), rồi [CODEX-HANDOFF](docs/CODEX-HANDOFF.md).

Tại project root `Nexalyt`, PowerShell 7, tài khoản thường:

```powershell
pwsh -NoProfile -File ./scripts/doctor.ps1
pwsh -NoProfile -File ./scripts/verify.ps1
```

First restore needs approved NuGet access. Scripts write build/cache/results only in checkout; no tool installation or Windows changes. No UI is launched automatically. Manual shell launch, if the user chooses, now shows inactive N/A readings:

```powershell
dotnet run --project ./src/Nexalyt.Desktop --configuration Release --no-build --no-restore
```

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

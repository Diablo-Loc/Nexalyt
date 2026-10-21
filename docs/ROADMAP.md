# Roadmap Nexalyt — Phase 00–06

Chỉ Phase 00 được phép thực thi hiện tại. Mỗi phase sau là đề xuất có điều kiện; không tự bắt đầu do phase trước đã hoàn tất. Giữ các phạm vi/module khi đổi thương hiệu. Xem giới hạn truy xuất bản hội thoại trước tại STATUS.md.

| Phase | Phạm vi | Điều kiện kết thúc | Chưa được tự làm |
| --- | --- | --- | --- |
| 00 — Foundation | Repo, architecture/ADR, requirements, measurement/safety/security specs, WPF synthetic shell, tests/scripts/CI, handoff | Local build/lint/test + naming audit; human architecture/safety review | Live collection, tuning, release |
| 01 — Read-only baseline | Inventory, documented CPU/RAM/power status, capability model, scheduling/cancel/errors, offline shell | API/interop contracts + fake tests + authorized Windows 11 lab matrix; overhead baseline | Kernel drivers, ETW, diagnosis certainty |
| 02 — Hardware observability | Optional LHM adapter, sensors identity/units/quality, thermal/clock history | Exact version/transitives/license+driver review; opt-in lab; OEM hardware matrix; failure containment | Fan/voltage writes, EC probing by default, security bypass |
| 03 — Performance sessions | Versioned PresentMon/ETW adapter, per-process/swapchain capture, frame statistics, session lifecycle | Capture permission design, lost-events/schema fixtures, graceful stop, HAGS/hybrid/anti-cheat matrix, overhead test | Service installation or trace execution without separate authorization |
| 04 — Evidence and reporting | Rule-based diagnostics, local history, schema/migrations, sanitized reports/import/export | Rule counterexamples, evidence chains, privacy/corruption/path/quota tests; no unsupported causal claims | Destructive cleanup or automatic repair |
| 05 — Advisory recommendations | Evidence-based suggestions, comparison protocol, manual action plan, explainability | Measurement validation, usefulness review, A/B repeated trials where justified, no action executor | Auto tuning, scripts to modify host, disabling security |
| 06 — Release hardening | Accessibility/localization, endurance, compatibility, security response, SBOM/license closure, installer/update design and signing | Independent human sign-off, lab matrix, integrity/rollback rehearsal, support policy, release checklist | Publication/signing/install on user's host without explicit release authority |

API/AI assessment is a possible extension **after 06**, requiring a new ADR, consent, redaction, secret handling, offline fallback and evaluation dataset. No API scaffold is activated now.

OS-changing remediation is deferred as a separate product decision. A future proposal must contain exact bounded actions, preconditions, explicit consent, rollback feasibility, failure recovery and independent tests. Restore points are not a guaranteed rollback. Some actions remain permanently outside scope under SAFETY.md.

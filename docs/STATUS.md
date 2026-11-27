# Nexalyt status

See [PROJECT_STATUS](../PROJECT_STATUS.md) for the single current progress record and [Phase00 report](audit/PHASE00-REMEDIATION.md) for results/limitations. This compatibility entry point deliberately does not repeat mutable status or test totals.

## Phase 05C — verified runtime controls and Scheduled Tasks · 2026-11-27

Added confirmed per-service Start/Stop, direct dependency/dependent prechecks, unchanged trigger-definition verification and current-user least-privilege Scheduled Task Enabled toggle/recovery, using existing UAC/history. Exact installed Release `90EA0C7F0051DC10265C90B6F175C8D59F73E6C3EBDCBD33C3C5D69F1D9EED32` completed the owned A/B service and task trial; normal UI review read 318 services/13 gaps, 177 task definitions/0 gaps and 7 Autoruns entries. Actual cleanup independently confirms no owned service/task/helper remains. Failed root-path/XML-formatting checks were corrected and retained as failed evidence. No real user item was mutated.

05C remains In Progress overall: profile execution and broader unsupported autorun/service/task categories are not silently counted complete. Current-source Release build/preflight and final related regressions passed; full 1100-case suite preceded the final XML comparison fix, followed by exact-build real qualification. Review still displayed a Live worker-stop warning; current scope does not qualify or change Phase 01 Live. Existing Phase 01–04 tags preserved; no Phase 05 close/tag/push. See docs/PHASE05C-SERVICES-AUTORUNS.md and artifacts/phase05c-completion-20261127 for actual reports/screenshots and limits.

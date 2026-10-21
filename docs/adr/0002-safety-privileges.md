# ADR 0002 — Synthetic boundary and least privilege

Date: 2026-10-21. Status: Accepted baseline; human review pending.

Extended by ADR0008 for Phase00 Safe Action metadata/contracts and test-only simulation. This does not relax the no-OS-writer/asInvoker boundary or authorize a production executor/broker.

Context: hardware monitoring may require a driver/admin even when intended as observation. Alternative: requireAdministrator for whole app; rejected because it broadens privilege and does not solve compatibility.

Decision: Phase 00 only synthetic provider and asInvoker shell. No real Windows collectors, tuning, writer, scheduled task, service, driver, telemetry or updater. No config unlock. Future collectors require G01–G04 and explicit lab authority. Security denial becomes unavailable; no bypass.

Consequences: no real health/performance claims now. A future narrow broker or process isolation needs new threat model/ADR and authenticated/allowlisted IPC tests. Scanner/invariant tests support source review but cannot prove complete safety. SAFETY.md remains the operating boundary.

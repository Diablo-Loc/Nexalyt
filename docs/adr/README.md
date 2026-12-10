# Architecture decision records

Status Accepted means a design decision for the Phase 00 baseline; it does not mean hardware validation or legal sign-off. Changes require a superseding ADR and reviewer. Current decisions:

- [0001 Platform and modular monolith](0001-platform-modularity.md)
- [0002 Privilege and synthetic boundary](0002-safety-privileges.md)
- [0003 Measurement semantics](0003-measurements.md)
- [0004 Offline data and future API](0004-offline-data.md)
- [0005 Dependency and license boundaries](0005-dependencies-licenses.md)
- [0006 Quality gates and delivery](0006-quality-delivery.md)
- [0007 Nexalyt naming](0007-branding.md)
- [0008 Canonical scope and safe actions](0008-canonical-scope-and-safe-actions.md)
- [0009 Repository verification and archive](0009-repository-verification-and-source-archive.md)
- [0010 Conditional acceptance and Phase01 delivery](0010-phase01-delivery-boundary.md)
- [0011 Compile-only Windows observation boundary](0011-compile-only-windows-observation-boundary.md) (human/native activation review pending)
- [0012 Inactive dashboard and owned refresh lifecycle](0012-inactive-dashboard-worker-lifecycle.md) (human/UI/native containment gates pending)
- [0013 Bounded history and recording](0013-bounded-history-recording-design.md) (RAM-only01E1 owner-approved; disk/backend/dependency proposals still pending)
- [0014 Managed recording files](0014-managed-recording-file-proposal.md) (Direction conditionally approved/refined.partial protocol; HR12 unmet BLOCKS backend implementation; heap/endurance gates Open)

- [0015 Owned collector process containment](0015-owned-collector-process-containment.md) (owner approved implementation/fake-worker execution; native host/activation, parent-death/native/lab qualification still pending)

- [0017 Isolated Windows latency observation](0017-isolated-windows-latency.md) (owner-approved code/fixtures; real ETW/UAC qualification pending)

Template: ID/title/date/status; context; alternatives; decision; consequences/risks; tests/evidence; review/activation boundary. Pending human reviewers must remain explicit.

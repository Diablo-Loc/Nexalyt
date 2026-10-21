# ADR0008 — Canonical product scope and Safe Action boundary

Date 2026-10-21. Accepted direction by owner remediation authorization; human acceptance of implementation pending. Supersedes the old phase allocation/remediation exclusion in ROADMAP/SAFETY, and extends ADR0001/0002; does not change stack or weaken G00–G06.

Context: H01/H02 found mismatches with the now-available Official Project Handover. Decision: preserve all nine groups and exact 00–06 sequence; map ownership/requirements; design Safe Action Executor, HAL/Measurement/Evidence/History boundaries without empty projects or native implementation. Phase00 adds contracts and fake tests only. Execution of future 04–05 actions requires independent per-action review, allowlist, least privilege, trusted consent, journal, pre/post validation and feasible rollback.

Consequences: typed contracts do not provide real authorization or recovery; no OS writer registered. Production synthetic exclusion and trusted measurement implementation belong to Phase01 after separate approval. Research candidates including REA cannot change architecture/gates or activate mutation.

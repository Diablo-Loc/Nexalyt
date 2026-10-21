# ADR 0003 — Explicit measurement quality and provenance

Date: 2026-10-21. Status: Accepted baseline; human review pending.

Context: missing sensor values and mixed FPS definitions can produce convincing but false diagnoses. Alternative: numeric-only model and generic health score; rejected.

Decision: typed measurement with null/finite invariants, UTC/source/unit/quality/reason. Synthetic explicitly labeled. Future interval computation uses monotonic clock and versioned provenance/session envelope. Frame streams and statistics follow MEASUREMENT-SPECS.md; no generic 100% accuracy or causal claims.

Consequences: unknown/partial data must be displayed, not hidden. Generic Phase 00 type does not validate every metric-specific range. Extend the envelope before real collectors; version persisted/exported schema. Golden and counterexample tests required before diagnostics.

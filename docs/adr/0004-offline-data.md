# ADR 0004 — Offline-first and deferred persistence/API

Date: 2026-10-21. Status: Accepted baseline; human review pending.

Context: health reports may reveal machine and process identity. Alternative: cloud-first analytics, account requirement, automatic telemetry; outside current scope.

Decision: no network or persistent machine history in Phase 00. Future storage per-user, bounded, schema-versioned, atomic and redacted on export. Database/package/encryption choice needs a new ADR and migration/corruption/privacy tests before implementation.

Consequences: build restore can still need NuGet network; application offline promise differs from offline build. API/AI only after 06 with consent, secret handling, evaluation and offline fallback. No API placeholder used to smuggle current network behavior.

# ADR 0006 — Evidence-gated delivery

Date: 2026-10-21. Status: Accepted baseline; independent review pending.

Context: a compiling scaffold does not prove safe native behavior or commercial quality. Alternative: single green CI check as release approval; insufficient.

Decision: G00–G06 gates, source scripts with scoped writes, locked restore, build/analyzers/warnings as errors, format verify, unit/architecture tests, SHA-pinned read-only CI. No installer, publish workflow or auto-merge. ZIP contains source including hidden files, excludes binaries/cache/secrets, prints SHA256 and refuses overwrite.

Consequences: GitHub branch protection and reviewers must be configured by owner after hosting. CI installation is restricted to disposable hosted runners; local scripts never install tooling. Lab/native tests, accessibility, SBOM/signing and release approval remain pending until their phases.

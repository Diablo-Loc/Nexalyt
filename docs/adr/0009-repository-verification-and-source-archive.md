# ADR0009 — Exact source archive and config validation

Date 2026-10-21. Accepted remediation direction; owner acceptance pending. Extends ADR0006; does not substitute for human review or supported-platform validation.

Decision: source archive uses reviewed exact manifest, rejects unlisted/missing/forbidden paths and recognizable secrets, enforces size/path/reparse limits, captures a validated byte snapshot before writing, creates archive atomically with no overwrite, verifies entries/hash against source. Regression fixtures contain no real secret. Content scanning is defense in depth, not a completeness claim.

YAML/TOML syntax and essential CI/Codex policy assertions run in the existing test suite during verify/CI, with dedicated script entry point. Test-only YamlDotNet16.3.0/Tomlyn0.19.0 avoid an undeclared Python installation prerequisite. Their exact licenses/graph/advisories are reviewed in DEPENDENCIES/THIRD-PARTY-NOTICES before final verification; no app package or REA dependency.

Windows23H2/Home remains unqualified for support evidence; compatibility/test plan is explicit. M03 stays open Medium until a supported environment actually runs the required checks; no automatic OS update or gate weakening.

# Contributing

Thank you for helping improve Nexalyt. Start with a focused [issue](https://github.com/Diablo-Loc/Nexalyt/issues): version, expected/actual behavior, reproduction and sanitized environment details. Suggestions are welcome; do not post keys, raw traces, dumps or private screenshots.

For security issues, use [SECURITY.md](SECURITY.md), not a public issue. For user support, use the in-app reviewed report flow or nexalyt.support@gmail.com.

## Before proposing code

Read [architecture](docs/ARCHITECTURE.md), [AGENTS.md](AGENTS.md), the relevant ADR and current [status](PROJECT_STATUS.md). Public source visibility does not establish an open-source license or contributor agreement; discuss substantial contributions with the owner before submitting code. No automatic copyright reassignment or blanket license grant is implied.

Keep changes scoped, preserve UI/behavior outside the issue and explain evidence versus assumptions. Do not add collectors, native imports, dependencies, privileges, storage formats or telemetry without the corresponding review. Never run Windows repair/tuning or delete user data as an incidental test.

## Review checklist

- Describe the concrete trigger, behavior change and practical limits.
- Run the focused tests and `pwsh -File ./scripts/verify.ps1 -ReleaseReview` on supported Windows.
- Include actual results; label fixture tests separately from installed/hardware checks.
- Keep source-only commits: no bin/obj, local settings, artifacts, reports, keys or installers.
- Work on a branch and open a pull request. Do not force-push shared branches, move product/phase tags or publish a release as part of an ordinary code change.

Maintainer review is required. CI does not authorize system changes, merge or public release. No guaranteed review/response deadline is promised.

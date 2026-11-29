# Security policy

## Scope and supported release

Nexalyt 1.0.x is the current product line. Report suspected privilege-boundary failures, unsafe file/Registry operations, integrity/update issues or unintended data disclosure privately. Support and security triage are best-effort; no commercial SLA is promised.

## Report privately

Email **nexalyt.support@gmail.com** with subject `Nexalyt security report`.

Include the affected version/commit, impact, minimal sanitized reproduction and any safe workaround. Do not send live credentials, unredacted memory dumps or personal files. Do not publish exploit details or sensitive logs in an issue. GitHub private vulnerability reporting is an additional option only if it is visibly enabled for this repository.

## Boundaries to preserve

- Keep the UI unelevated, helper identity/catalog checks and Windows UAC intact.
- Never disable Defender/CFA or weaken ACLs to gain sensor coverage.
- Missing/rejected/stale measurements must not be presented as trustworthy current data.
- Reports require review and consent. Tokens and administrative credentials never belong in source, installers, issue attachments or workflow logs.
- The configured Sentry DSN is public client routing information, not an administrative token. Delivery is consent-based and bounded.
- Public CI uses pinned Actions and read-only repository permissions; no untrusted `pull_request_target`, release secrets or automatic system tuning.

The installer is unsigned. Published SHA256 values establish byte integrity, not an Authenticode publisher identity. Updates open the official download page and require the user to run Setup; there is no unattended updater.

See [threat model](docs/THREAT-MODEL.md), [data policy](docs/DATA-POLICY.md), [safety](docs/SAFETY.md), and [third-party notices](THIRD-PARTY-NOTICES.md). Do not suppress advisories or disable safeguards merely to make a build or test pass.

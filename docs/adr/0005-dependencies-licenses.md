# ADR 0005 — Optional adapters and license review

Date: 2026-10-21. Status: Accepted baseline; dependency redistribution review pending.

Context: LHM and PresentMon have useful capabilities and native/driver/transitive licensing risks. Alternative: bundle latest upstream binaries immediately; rejected pending artifact review.

Decision: no LHM/PresentMon dependency in Phase 00. Select exact artifact/version/hash, verify license/notices/transitives/provenance/native surface and vulnerabilities before any integration. LHM MPL plus third-party obligations and PresentMon MIT plus component terms reviewed separately. Windows API documentation is not blanket redistribution permission.

Consequences: licenses can permit commercial use subject to obligations; this ADR grants no legal clearance. SDK/test packages pinned and locked; restore audit all. Application license/owner decision stays pending, not silently assigned MIT. See THIRD-PARTY-NOTICES.md.

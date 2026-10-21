# ADR 0001 — Platform and modular monolith

Date: 2026-10-21. Status: Accepted baseline; human review pending.

Context: Windows 11 x64 desktop monitoring needs maintainable boundaries, offline operation and testable domain logic. Alternatives: WinUI, cross-platform UI, microservices; these add deployment/lifecycle cost without an authorized need.

Decision: C#14/.NET10 LTS, WPF/MVVM, one process with statically composed modules. Domain -> no dependencies; Contracts -> Domain; modules -> Contracts; Desktop -> module implementations. Tests enforce graph. No dynamic plugin loader, service or privileged broker.

Consequences: Windows-only UI; Windows build runner; native providers may eventually require isolation ADR rather than silently expanding the monolith. .NET servicing/patch review is ongoing. Tests/build evidence are in VALIDATION.md; hardware compatibility is pending.

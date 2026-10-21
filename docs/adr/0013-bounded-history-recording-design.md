# ADR0013 - Bounded history and recording design

Date2026-10-21. **Status: RAM-only01E1 implementation explicitly approved by owner; persistent recording/storage/privacy/security decisions remain Proposed.** Extends ADR0004 without adopting a persistence engine or changing the modular-monolith graph. Two production files in existing Telemetry plus unit tests; no dependency/project/runtime composition change. This is not storage-install, disk-write, native or UI authority. M03 and ADR0012 hard native containment remain OPEN.

Update2026-10-22: owner granted Conditional Technical PASS01E1/checkpoint96cf2ad, then conditionally approved [ADR0014](0014-managed-recording-file-proposal.md)'s managed-file direction. Latest requirements add preserved.partial files, verified final publication and restart recovery. HR12 remains unmet after specific.NET10.0.13 source/API review; implementation is blocked by evidence/authority, not missing general design approval. SQLite preference below is historical research, not the current candidate; no backend/persistence implemented and no containment/retention gate waived.

## Direction and alternatives

Separate volatile history from optional durable recording. Owner-approved01E1 implements a bounded in-memory buffer with supplied-data tests, not hardware sampling or persistence. HistoryFrame owns an immutable validated frame and internal canonical UTF8 byte accounting; InMemoryHistoryBuffer owns a fixed ring/single source identity. Immediate TryEnter rejects contention; no queue/worker/retry, and explicit reset releases the old segment. Specification, accounting/operation contract and partial acceptance mapping: [HISTORY-RECORDING](../HISTORY-RECORDING.md). Persistent recording later still requires deliberate start/stop, approved sources/projection, bounded single-writer admission, loss/commit status, quota/retention and migration/crash/privacy tests. No empty project, generic storage framework, database interface or action executor.

| Candidate | Value | Cost / review boundary | Current disposition |
| --- | --- | --- | --- |
| Bounded RAM history | No disk package, real production ring tested with supplied frames | Volatile, not a recording/backup, managed heap needs measurement | Owner-approved01E1, standalone implementation; human code review pending |
| Microsoft.Data.Sqlite with a reviewed native SQLite bundle | Transactional append/query/schema tooling candidate | Native/transitive artifacts, WAL/locks/size/backup/encryption and known-issue review | Preferred candidate to research for disk storage, NOT selected/installed |
| Versioned framed append-only files | Potentially no new package | Must implement/review recovery, indexing, checksums, rotation, migrations and durability | Alternative; not a free safety improvement or approved custom database |
| Rewrite one growing JSON file | Small prototype | Repeated full rewrites, interruption/quota/migration risks | Not proposed for production recording |
| Cloud / ETL / Safe Action journal as sample store | None needed for this slice | Violates scope/privacy or mixes different durability/retention contracts | Not adopted |

SQLite preference is an engineering inference, not proof of fitness or an exact-version recommendation. Before adoption present package/bundle/engine versions, artifact hashes, source/distribution provenance, licenses/transitives/notices, advisories/known issues, Windows11 x64 compatibility, native surface and lock/CI/source-guard diff; wait for approval. Do not run add-package, install or migration commands from research examples. No latest-version claim or new third-party license clearance is made here.

## Research constraints, not runtime configuration

Microsoft documents synchronous execution of Microsoft.Data.Sqlite async ADO.NET methods; an Async suffix cannot establish nonblocking UI behavior. Transactions group changes atomically, but application acknowledgement/durability and failure handling still require tests. The native bundle is an additional review surface, not just a managed reference. Default SQLite has no database encryption; do not treat Password configuration, per-user ACLs or a checksum as encryption/authentication. Backup API availability alone does not validate Nexalyt migration/recovery.

SQLite WAL has sidecars/checkpointing/size/backup implications; its database-page limit is not an application-wide quota. Recheck current WAL known issues against the exact engine artifact, including the upstream WAL-reset corruption fix, before selection. No bug is attributed to Nexalyt: it has no SQLite dependency. Do not automatically enable WAL, alter pragmas, copy a live database alone, delete sidecars, select an unsupported encryption bundle or read another application's database. Local app-owned files only after separate authority.

## Consequences / acceptance

Retain baseline proposals: raw samples7 days, future aggregates30 days, total app-owned recording footprint500MiB, all unimplemented/unverified.01E1 enforces64KiB per frame,300 frames/8MiB accounted bytes/5min monotonic age with tighter-only configuration; accounting bytes are not a heap measurement. Scratch/metadata/references are bounded, caller-retained snapshots are outside ring ownership. Real heap/GC/UI/endurance still need measurement. Future writer32 frames/2MiB remains unimplemented. History is not a tamper-proof Safe Action journal and cannot authorize OS effects, establish before/after causality or provide rollback. RAM preserves bounded original reasons; reviewed privacy projection is still required before any persistent sink. Retention/migration never justify deleting unrelated data.

The specification distinguishes implemented RAM tests from remaining HR targets; fullHR01-HR20 are not declared PASS. Existing150 tests retained. Required reviews remain visible: independent RAM code review/heap measurements, persistent schema/budgets/privacy, exact storage dependency/native/security/legal review, authorised synthetic filesystem sandbox, migration/corruption/quota tests, real UI/source/lab/endurance and owner activation. No auto-enablement from this ADR/config ledger. Stop at01E1 report; no01E2/persistence/later-phase/commit authority inferred.

## Primary references checked2026-10-21

- Microsoft [Monitor.TryEnter](https://learn.microsoft.com/en-us/dotnet/api/system.threading.monitor.tryenter?view=net-10.0), [IBufferWriter](https://learn.microsoft.com/en-us/dotnet/api/system.buffers.ibufferwriter-1?view=net-10.0), [Utf8JsonWriter](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.utf8jsonwriter?view=net-10.0), [Array.Clear](https://learn.microsoft.com/en-us/dotnet/api/system.array.clear?view=net-10.0). Inbox BCL only, no package installed. Nonwaiting admission/bounded counting/nulling references are implementation choices tested in01E1, not hard-real-time or total-heap guarantees.

- Microsoft [async limitations](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async), [transactions](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/transactions).
- Microsoft [native bundles](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/custom-versions), [encryption limitations](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/encryption), [backup API](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/backup).
- SQLite [WAL, sidecars and current known issues](https://www.sqlite.org/wal.html), [max_page_count scope](https://www.sqlite.org/pragma.html#pragma_max_page_count).

Sources inform safeguards; no install/SQL/native example executed. Exact storage dependency provenance/license assessment is still pending because no storage artifact is selected.01E1 uses only existing inbox BCL references, no new third-party artifact.

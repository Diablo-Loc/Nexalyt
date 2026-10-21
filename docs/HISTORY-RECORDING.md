# Phase01E - History / recording specification

Owner explicitly approved01E1 on2026-10-21: standalone production RAM buffer/validation/accounting and unit tests, [ADR0013](adr/0013-bounded-history-recording-design.md). RAM implementation is described below; persistent recording/queue/store, migration, deletion/export and01E2 are not implemented or authorized. Existing application stays inactive, no UI/collector/native integration. Product/architecture/safety/gates00-06 and all9 groups unchanged. R04/R06/R11/R18 mapped below; R06/M03/native/UI/human gates remain OPEN.

## 1. Ownership and consent

History consumes validated immutable observations; it never calls hardware, an optimizer, a shell, Safe Action writer or a database belonging to another app. Volatile history and durable recording have distinct status. Reading a fixture/history does not mean a current live observation or verified diagnosis. No boot/startup task, automatic recording, account, cloud/API, auto export or background purge.

Approved RAM slice: supplied-frame buffer only, no polling/UI integration/persistence. Future durable recording requires explicit start with selected approved sources, destination/policy preview, scope/budget/retention and a visible recording state. Choosing Record cannot authorize a blocked collector or elevate privilege. Inactive/synthetic providers cannot be passed off as machine recording; fixtures remain test-only and labelled Synthetic. Future recorder cancel/stop must retain ownership and report uncommitted data. A new session needs a new explicit start; no silent resume across boot/suspend/source change.

No new project/interface is created for a design. Future code should stay in existing ownership boundaries until an actual implementation ADR justifies a graph change. History/Recovery storage is separate from durable pre-effect Safe Action journals (04-05); sample eviction/retention must never prune a recovery journal or imply rollback capability.

## 2. Logical frame and privacy projection

MetricObservation schema1 remains an **in-memory** contract, not an adopted disk/import encoding. Proposed RecordingSchema1 is a separate logical projection; format/serializer/database/schema migration are not selected. No persistence by reflection/serialising an entire ViewModel/exception/provider object.

| Logical data | Required meaning | Privacy / consistency rule |
| --- | --- | --- |
| Recording session | Random recording ID, schema version, policy version, start/end state, consent scope reference | No hostname/user path/account identifier; consent reference is not an OS-action token |
| Source segment | Source session ID, provider ID/version, reviewed capability/API/scope, local alias, monotonic clock frequency | Immutable within segment; no cross-boot clock subtraction or stable hardware fingerprint |
| Frame | Sequence, capture windows, UTC correlation, optional CPU interval, source discard count, bounded observations | Whole validated frame only, unique metrics, exact catalog/unit/source/frame identity; preserve real zero/null/quality |
| Gap / counters | Source-discard delta, recorder rejection, queue loss, history eviction, last committed sequence/ranges, known/unknown completeness | Separate causes; no guessed missing-tick/event count, no per-lost-item unbounded list |
| Observation | Metric ID/unit, nullable finite value, source quality, sanitised reason code | Known numeric range checked; never store display-Stale as a new source sample |
| Store metadata (future) | Store schema, checksums, ownership scope, committed range, migration/policy versions | Checksums detect accidental corruption, not malicious authenticity or encryption |

Reuse the01B/01C bounds as minimum validation: at most64 metrics; provider/metric/API/scope/version128 characters, unit32, alias64; before any disk sink project arbitrary Reason into a reviewed code vocabulary (proposed max64 ASCII characters). Unknown/free-text reasons become ProviderReasonRedacted, preserving quality/null but not raw text. No raw exception, stack/dump, serial/MAC/IP, user/host name, full path, PID/process-start-time/title/command line, registry/event-log text, credentials or ETL in Phase01 recording. Later process/performance evidence needs its own privacy design, not an extra dictionary field now.

Profile/version/source strings come from reviewed code catalogs, not hardware labels or arbitrary imported files. UI display strings may contain more explanation than persisted codes; there is no automatic export. Reject invalid/oversized input without truncating a number or hiding a partially valid batch. Import/parsing and external report ingestion are out of this slice; never open an unknown file merely because it resembles a recording.

## 3. RAM limits implemented / persistent budgets proposed

| Boundary | Proposed starting budget | Required full/boundary behavior |
| --- | --- | --- |
| One RAM frame (implemented) |64 observations AND64KiB canonical UTF8 accounting payload | Reject the whole oversized frame; no partial metric retention |
| RAM history (implemented) |300 frames AND8MiB accounted payload AND5 minutes within one monotonic source segment, whichever first; constructor permits tighter limits only | Evict oldest complete frames; expose HistoryTruncated, count and first retained sequence |
| Future writer admission |32 frames AND2MiB payload budget, at most one owned writer | Reject newest whole frame on full; increment separate QueueFull loss counter, never block UI/collector indefinitely |
| Future raw / aggregates | Baseline7 /30 days | Proposed expiry policy only; aggregates not implemented and need measurement definitions |
| Future persistent footprint | Baseline500MiB app-owned logical bytes | Include data/WAL/journals/metadata/scratch/migration backups/quarantine/reservations; stop writes if safe headroom cannot be reserved |

Payload bytes are deterministic **accounting**, not managed heap size or physical disk allocation. HistoryFrame computes the charge internally; callers cannot supply it or construct an unvalidated frame. Accounting JSON1 uses inbox Utf8JsonWriter defaults (compact, default escaping), ordinal metric order, fixed field order: root accountingSchema=1, observations array; each item schema/session/alias/provider/version/metric/unit/api/scope/sequence/started/completed/frequency/interval/discarded/utc/value/quality/reason. Nullable interval/value/reason are explicit JSON null; UTC DateTimeOffset and numeric quality retain source semantics. A bounded IBufferWriter counts/discards UTF8 bytes with scratch at most64KiB, never stores encoded output. Independent test projection verifies lengths including Unicode/escaping and64KiB +/-1. This is not an approved disk/import encoding or privacy projection.

The buffer preallocates at most300 reference slots, retains only bounded immutable frame data and one small source/catalog identity; no pending queue, worker, event subscription or retry. Input preparation has bounded transient allocations; snapshots copy at most300 references. Caller-owned frames/input/snapshots are outside buffer ownership: retaining arbitrary snapshots can retain old frames. Source strings/reasons remain bounded as01C (RAM reason<=512 characters); no export-safe redaction is claimed. Finite object/count/byte bounds and collectibility tests are not proof of an8MiB managed-heap cap or8h GC/UI/endurance budget. Those measurements remain HR19/open; no hard real-time latency claim.

No hidden cadence: a manual refresh is not1Hz and300 frames is not automatically5 minutes. Source interval remains actual monotonic capture timing. No frame connects two source sessions/scopes/frequencies; recreation is required as in ADR0012. Source replay/backward clocks/counter reset/suspend create an explicit break, never a clamped delta. The display ring may retain historical source observations but cannot present them as current. No interpolation across missing/invalid/stale/gap samples, no numeric zero for unknown, and no unreviewed aggregates or correlation-as-causation claims.

### 01E1 operation contract

- HistoryFrame.TryCreate snapshots caller-stable lists (1..64 observations), validates exact declared catalog and coherent frame identity, bounds and percent range; returns InvalidFrame/FrameTooLarge without a partial frame. Constructors of immutable observations already enforce finite/null/quality/UTC invariants. Caller list mutation during creation is unsupported; later mutation cannot affect the result.
- InMemoryHistoryBuffer.TryAppend accepts only such a frame. First admission binds session/provider/version/alias/frequency/exact catalog including API/scope. Sequence must increase; capture windows cannot overlap the previous complete frame or end before the advanced watermark. Source discard count cannot decrease. Scope/identity changes return SourceMismatch until explicit TryReset; invalid/null source samples remain gaps, not zero or automatic reset/interpolation. No provider/native calls.
- An identical retained latest sequence returns Duplicate; different payload at that sequence returns Conflict. Earlier/expired sequences return Replay because equality can no longer be established. No unbounded dedup/session registry. A reset clears references/identity/high-water marks/per-generation counters and increments Generation; caller explicitly chooses the next segment.
- TryGetSnapshot validates active session/frequency and advances the monotonic watermark. Frames expire when timestamp minus frame capture-completed is >= maximum age, including the exact boundary; this also works without new samples. Unbound empty reads use Guid.Empty and do not bind a clock. Backward reads fail closed. No wall-clock reads, timers or background expiry; consumer must advance source time to observe expiry. Idle retained data remains count/byte bounded.
- All three Try operations use immediate Monitor.TryEnter; Busy means not admitted, no hidden queue/retry. Encoding occurs before the buffer lock; locked work is bounded by300 frames/64 metrics and has no callbacks/I/O. Future UI integration must prepare frames off UI; none is implemented/tested here. Nonwaiting contention does not prove a hard latency/GC bound.
- Snapshot counters are per Generation: AcceptedCount, RejectedCount (valid-frame admission/clock-read rejections), DuplicateCount, EvictedCount (includes ExpiredCount subset), and latest raw SourceDiscardedReadCount. Factory validation failures/Busy/cancellation are returned to the caller, not silently queued or counted as admitted input; orchestration must account for those separate dispositions. Sequence gaps never become a guessed native-event loss count. HistoryTruncated and FirstRetainedSequence describe actual whole-frame eviction. Counter saturation returns CounterOverflow before mutation, never wraps.
- Precanceled operations throw OperationCanceledException without mutation; cancellation is checked immediately before state changes. These synchronous operations have no in-flight worker to drain; cancellation racing after the last check may lose to a completed atomic operation, not produce deferred success. Snapshots are immutable independently owned views, not durable receipts. Reset/eviction null old slots, and metadata never retains a full removed frame.

## 4. Loss, admission and acknowledgement

Proposed recorder states: Idle -> Starting -> Recording -> Stopping -> Completed; failure after start -> Failed/Incomplete (with fixed reason). Start failure has no recording side effects. Terminal sessions never restart implicitly. RAM history can be available without a recording, clearly marked volatile.

Validate -> AcceptedVolatile -> Queued (future) -> Committed (future). Only an acknowledged storage commit/durability policy may advance lastCommittedSequence. Queue acceptance/flush scheduling/visible graph is not a durable receipt. Duplicate frame identity cannot create duplicate stored samples; idempotency handling must verify identical payload or return conflict. No cross-session relabelling/replay. An in-memory accepted result cannot claim saved after a crash.

Source DiscardedReadCount, rejected recorder input, QueueFull, ring eviction and uncommitted tail are distinct. Keep bounded cumulative counters and discontinuity ranges; if the queue is full, accounting must not rely on successfully queueing a loss marker into that same queue. At stop, a footer/snapshot may persist the counters if approved. If a crash loses the footer, mark tail completeness Unknown/Incomplete; do not invent an exact count. Source native-event loss remains Unknown when the provider has no such evidence. No silent retry/fill/interpolation to improve graphs.

Disk/ACL/lock/quota/commit/checkpoint failure stops durable admission and shows a fixed reason; it need not falsify current monitor quality or run a repair/cleanup. Do not delete old recordings or increase quota automatically to make the next write succeed. Bounded shutdown/hung storage work needs its own reviewed containment and tests; Task.Run, cancellation or a timeout that abandons the worker is not that proof. ADR0012's native activation block is unaffected.

## 5. Location, retention, deletion and confidentiality

Future private location remains per-user LocalAppData/Nexalyt; exact owned subdirectory/files and ACL model require storage approval. Never write there in this design slice. No scan of Documents/Desktop/browser/other-app DBs. Reject unsupported network/synchronised/reparse targets rather than moving files or changing Windows/cloud settings; canonical string checks alone are insufficient against handle/path races/hardlinks. An ownership marker/filename/hash is not permission to delete a path. File operations require exact contained targets, reviewed handle/race defenses and fail-closed tests before code/activation.

7-day raw/30-day aggregate retention are existing product targets, not a guarantee of wall-clock deletion while the app is off. Expiry/purge policy and preview/consent must be approved before persistent use. A clock jump or reboot ambiguity cannot authorise mass deletion; suspend time-based destructive maintenance and surface RetentionClockUncertain while quota limits still stop recording. No background service/task to enforce expiry. Manual deletion is only selected app-owned data under explicit consent/pre-post checks; no automatic secure-erase/SSD recovery guarantee. Do not weaken retention silently to solve clock/quota problems; an implementation unable to meet the reviewed policy stays blocked.

Quota accounts for reservations and transient copies before work, not just database file length or a page-count setting. Physical free space can change despite preflight; partial writes must still fail safely. Migration/backup reserve can make recording/migration unavailable under500MiB; request scoped user action, never delete unrelated files or silently double the cap. Expired/pinned/backed-up data are still charged until actually removed under an authorised policy. Per-user ACLs do not protect against the same user/admin compromise. Encryption/key management/recovery is a separate threat-model/dependency choice before disk activation; no plaintext/encryption claim is approved here. Source ZIP/CI artifacts must never include real recordings or keys.

## 6. Migration, corruption and recovery requirements (future)

Keep observation schema, recording projection, store schema, app version and policy version distinct. Unknown newer schema is UnsupportedSchema: no destructive downgrade/reset/salvage. No arbitrary SQL, dynamic object deserialisation or migrations from an imported recording. Defer reads/writes until ownership/format/version/limits are checked; opening a database is not assumed side-effect-free merely because a connection says ReadOnly.

Proposed migration sequence: stop admission and drain owned workers; quiesce/close store safely; reserve complete backup/shadow/scratch space; validate a consistent recoverable snapshot with hashes; transform a shadow copy using reviewed versioned steps; validate row counts/units/nulls/source sequences/gap/durability metadata and privacy; switch active store only through a platform-tested crash-safe commit; keep the prior verified copy until explicit authorised cleanup. On any failure, preserve the last verified store and report MigrationBlocked/RecoveryRequired, never silently recreate an empty store. No live DB-alone copy or sidecar deletion; backend-specific snapshot/commit details are a prerequisite, not implemented by these words.

Crash tests must cover before/during/after backup, transformation and active switch. A hash is not authentication; tampered/corrupt/partial stores must be isolated without executing contents or automatically overwriting originals. Backup is useful only after restore validation. Source history cannot prove OS rollback, restore-point completeness or pre-effect Safe Action journal durability; those remain separately reviewed04-05 contracts.

## 7. Acceptance matrix / implemented evidence boundary

The table remains the full01E acceptance target, not a claim that every row passes.01E1 InMemoryHistoryBufferTests exercises production RAM behavior for HR01, HR02's in-memory subset, HR03/HR04/HR05; partial HR07 (RAM loss/counter overflow), HR08 (precancel/nonwaiting synchronous admission) and HR18 (preserved historical quality/gaps, no graph). Import/schema parsing, suspend lifecycle, queue/commit/crash tail, privacy projection, real graph/UI and all disk/backend cases remain unimplemented/unverified. HR06, HR09-HR17, HR19-HR20 remain future gates. Existing150 tests retained. Filesystem/native/backend cases require explicit sandbox/dependency approval. Real app-data/personal paths are never default fixtures; a pure RAM pass cannot certify a filesystem/DB, privacy projection or hard native containment. Exact results are in the Phase01 delivery plan, not inferred from this target matrix.

| ID / requirement | Fixture / fault | Required observable result |
| --- | --- | --- |
| HR01 / R04,R11 | Valid frame with true0, nullable unknown, fixed source quality | Exact immutable round trip; no display-state mutation or numeric substitution |
| HR02 / R04 | Duplicate/missing metric, wrong source/catalog/unit/range/schema | Whole-frame rejection, fixed reason, zero admission/storage effects |
| HR03 / R04,R06 | Replay/backward clock, scope/device/version/frequency change | New segment only through explicit lifecycle; no joined/interpolated rate |
| HR04 / R06,R11 | At count/byte/age budget and one unit over; variable cadence | Never exceed reviewed ring bounds; oldest whole frames evicted with exact truncation metadata |
| HR05 / R06,R11 |64/65 metrics,64KiB +/-1 byte, multibyte UTF8/escaping | Correct encoded charge; oversized frame rejected, checked arithmetic, no undercount/truncation |
| HR06 / R06 | Full32-frame/2MiB queue and blocked fake sink | Nonblocking rejected-newest admission; no hidden queue/worker/retry; separate counters survive a full queue |
| HR07 / R04,R06 | Multiple loss causes, counter overflow, missing footer | Causes stay distinct; overflow fails closed; crash tail marked Unknown, never an invented exact drop count |
| HR08 / R06 | Cancel before start, during admission/commit; uncooperative sink | No late success/restart, ownership retained, explicit pending drain; hard containment separately proven |
| HR09 / R11 | Clock forward/back, reboot, expiry cutoff and app off | Reviewed eligibility/uncertainty; no mass deletion or false exact-erase claim |
| HR10 / R11 | Quota boundary, WAL/scratch/backup growth, concurrent free-space loss | Reservations include all app-owned files; stop safely without broad deletion or false commit |
| HR11 / R11 | ACL denied, lock timeout, disk full/short write/commit failure | Fixed error and last committed range preserved; no elevation/repair/automatic retry loop |
| HR12 / R11 | Reparse/hardlink/path swap, UNC/sync destination, forged ownership marker | No outside read/write/delete; handle-based policy proven before live filesystem tests |
| HR13 / R11 | Secret/serial/user/path/PID/command-line canaries in every raw field | Privacy projection rejects/redacts before sink; no canary in store/log/preview/CI; reviewed reasons/catalog only |
| HR14 / R11 | Newer/older/unknown schema, malformed lengths/checksum | Bounded fail-closed read, no downgrade/reset/executable content or auto-salvage |
| HR15 / R11,R18 | Fail/power-cut simulation at each migration/switch boundary | Last verified store or validated new store, never mixed/empty-success; restore rehearsal required |
| HR16 / R11,R18 | Corrupt backup, insufficient double-copy quota, restore fault | Migration refuses early; originals/evidence retained, RecoveryRequired visible |
| HR17 / R11,R18 | Expiry/deletion/pinned data, interrupted cleanup, journal present | Exact consent/scope; unselected data and Safe Action journals untouched; no secure-erasure claim |
| HR18 / R04,R11 | Graph/history replay with gaps and synthetic traces | Clear historical source/quality; no current/live label, interpolation or fake health/causality |
| HR19 / R06,R11 | Reviewed long-run app-on/off, GC, reads/writes/checkpoints, shutdown | Measured UI/heap/disk/overhead/durability budgets; fake tests alone cannot PASS |
| HR20 / R01,R07,R11,R18 | Exact backend/native/legal artifact + serviced Windows11 x64 lab | Human reviews, source parity and compatibility evidence before activation; no install/update/security bypass |

## 8. Handoff / authority

Owner explicitly approved01E1 RAM-only implementation/tests; complete checks and report for review. Do not start01E2. Disk storage later needs an exact dependency/native/license/security plan and explicit permission; no package choice/install or file writer is inferred from this document.01D sensor scope remains pending, not removed. M03/R06/UI/lab/human gates and Phase01 completion remain open; Phase02/commit/push/merge/release not authorized. Short continuation prompts cannot enlarge this boundary.

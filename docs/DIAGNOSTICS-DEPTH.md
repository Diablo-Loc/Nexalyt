# Chẩn đoán Windows: phạm vi tích hợp đang phát triển

Latest integrated actual qualification and remaining limits are in
[12 December closeout](#integrated-real-load-closeout--12122026).
Earlier sections retain original failures, scope and provenance; their pending
labels are historical where the closeout explicitly supplies newer evidence.

Owner scope11Dec2026 expands the existing diagnostics page into a Windows evidence
workspace and explicitly consented hardware tests. This supersedes former no-new
source/workload/file wording only for the boundaries reviewed here. No public
release, Windows configuration/driver/security change, deliberate crash, TDR,
overclock, voltage or power-limit change is authorized. Implementation and supplied
fixtures are not equivalent to native-source or long-term stability qualification.

## UX and reuse

The accepted two-page overview/latency UI stays. Two compact entry points open
owned dialogs: deep evidence/report tools and hardware tests. No automatic scan,
stress, Google request or sensor activation on page construction. Existing Hardware
Monitor sources, fixed SFC/DISM verification workflow, Local Diagnosis, chart
selection and Gemini consent/transport remain. All maintenance mutations still
require their existing separate consent and guard. Deep-dialog operations retain
task ownership for stop/close; read-only servicing is never forcibly terminated.

## Data coverage

Quick event query retains four channels and bounded1/7/30-day scope. Explicit deep
query adds Diagnostics-Performance, Kernel-PnP Configuration, DriverFrameworks
UserMode and Storport Operational. Fixed providers/IDs/levels only, never Security,
full rendered messages, raw addresses or WER dump payload. Max500/channel and8s;
missing/cut/denied/future metadata is disclosed. Boot/memory-test metadata alone is
informational; Event219 is not proof a device is broken; corrected WHEA is not a
fatal hardware diagnosis. Repeated WER and Application Error can be one incident.

Fixed ordinary-user CIM inspection runs in an owned System32 Windows PowerShell
child with profiles/autoload off, fixed trusted modules, encoded constant script,
UTF8 output,3s provider requests,20s overall, bounded128-device/128-reliability
observations and256KiB output. Local network counters do not send packets or store
IP/MAC; SMART prediction does not identify every NVMe/drive. No automatic elevation.
UI+inspection CPU2%/3samples and combined350MiB guard; child192MiB maximum. Only the
held read-only child may be stopped, never WMI providers or an unrelated process.

Existing sensor snapshots preserve actual time/unit/source/freshness. No duplicate
collector or artificial thermal/health/FPS score. Lack of a vendor thermal/power
throttle flag is not replaced by temperature/clock heuristics. Integrity verification
reuses guarded Microsoft DISM ScanHealth/SFC verifyonly; outputs do not imply repair.

## Crash and reference evidence

Bounded16MiB MDMP parser implements Microsoft's documented header, stream directory,
exception and module list. Range/size/count/overflow checks precede every read;
only basename/error metadata leaves parser, never memory payload/paths/addresses.
Kernel PAGEDUMP/large dumps are not decoded speculatively: user may import bounded
WinDbg `!analyze -v` text. No debugger extension/command is executed, symbols downloaded
or dump uploaded. Supplied debugger text is not authenticated and a module name is
not a proven culprit; missing/wrong symbols remains partial evidence.

LatencyMon text and WPA CSV imports preserve original units and scope. WPA requires
MAX Inclusive Duration(ms), never compares SUM/exclusive to routine maximum. Timing,
filter, CPU, MSI50/ISR67 and reference-driver overhead differences remain explicit.
No automatic PASS, scaling or event exclusion to force agreement. Same-window real
calibration remains a separate evidence gate; imported aggregate summaries alone
cannot establish accuracy. Source: Microsoft WPA CPU Analysis, TraceEvent4.0.2,
Resplendence technical definitions; see ADR0017 for actual prior reference evidence.

## Local reports

Versioned `.nxdiag`,4MiB bound, strict schema/unknown fields/duplicate property,
finite numbers/scopes/count validation and SHA256 corruption checksum. Checksum is
not authenticity. User chooses local new file: CreateNew never overwrites existing
data. Opening does not execute anything, request sources, send Google, grant repair
authority or relabel old readings as fresh Live. Reports contain basename/process
metadata/timestamps, not dumps, key, raw ETL or command lines. Show sharing privacy.
Comparison qualifies source/window/duration/quality and avoids causal improvement
claims from two maxima. Last8 bounded hardware tests retain actual sample times.

## Hardware workload boundary

Own deterministic workloads avoid optional/proprietary distributable engines. The
free zlib memtest_vulkan was evaluated from its official repository; its default
VRAM appetite/independent control does not satisfy this initial bounded adapter.
No third-party engine binary/driver was downloaded or shipped.

The existing protected Nexalyt executable has a headless standard-token worker
mode, separate from UI/collector. Parent PID+creation/path, nonce, redirected stdio
and protected held deployment prevent an arbitrary command/file/shader interface.
Fixed plan presets10/30/120/300/900/1800s, target duty10/25/50/75/100%,1..256threads
(not more than available logical CPUs), RAM16..2048MiB and<=25% available,2GiB RAM
reserve. Protocol admits Disk16..4096MiB reports, but execution is limited to16/64MiB one-pass verification while no fresh exactly-mapped drive temperature exists; no prolonged disk thermal stress. Disk total write with4GiB free-space reserve, fixed local volume
root, unique newly-private trial folder, CreateNew/exclusive/DeleteOnClose handle.
No raw disk access or existing-file overwrite. Empty private trial folder removal
is nonrecursive; unexpected entries are preserved. Equivalent-account race residual
is not claimed impossible (same account trust criterion as ADR0014).

CPU/RAM use deterministic integer/address patterns and explicit mismatch counts;
GPU uses own fixed D3D11 compute shader + staging readback with exact DXGI LUID
affinity. System32 imports: CreateDXGIFactory1, D3D11CreateDevice, D3DCompile. x64
COM slots follow D3D11 SDK: buffer3, UAV8, shader18; contextMap14/Unmap15,
Dispatch41/CopyResource47/CS-UAV68/CS-shader69/Flush111. Buffer24/UAV20/Mapped16
struct sizes have fixtures. Fixed65536uint/256KiB dispatch,32integer mixing rounds,
no arbitrary HLSL/includes, raw VRAM access or forced device reset. This is a bounded
integer compute/readback test, not full VRAM/FP/raster stability or a promise of100%
GPU engine load. Host/CPU readback overhead is part of end-to-end throughput.

CPU integer and exactly-representable FP checkpoints, RAM changing address/seed patterns and uncapped proportional duty rests preserve target semantics. Source retry clears prior inspection advice before admission.

Load threads are dedicated so they cannot starve control/watchdog. Worker thermal
authority comes only from parent's admitted fresh measured sensors, not fixtures.
Missing/stale>3s or mismatched GPU LUID blocks/stops. Preflight CPU<75/GPU<70C;
High RAM trials are blocked without proven all-DIMM thermal coverage; existing unverified-slot DIMM display data is not promoted to such authority. Short16/64MiB10percent<=30s RAM checks remain. Runtime CPU<88/GPU<82C conservative stop caps, not device-specific TjMax. Exact
UI/collector Resource Guard stays unchanged: deliberate child load has its separate
memory/thread/time limits. Parent has an8s duration watchdog and workload-private
budget (RAM requested+256MiB, other256MiB); child stops on parent death/EOF or3s
heartbeat loss. Cancel/emergency requests cooperative stop, then only that held
workload can be terminated after4s. Normal/forced/partial/mismatch are distinct.
Kernel exit is awaited; a driver/kernel hang is still an objective limitation, not
a reason to abandon ownership, kill a foreign tree or certify cleanup prematurely.

Before/during/after measured points retain timestamps and source gaps. Limited
timeline is disclosed; plot must not interpolate missing data. Target load differs
from achieved measured utilization. No unconfirmed throttling diagnosis, guessed
benchmark values, universal pass score, or whole-hardware-stable verdict from a
short test. High-load development trials require a fresh explicit owner action;
ordinary tests use only small supplied-data math/guard/ABI fixtures.

## Verification status

In progress: build and focused supplied-data tests, source pins/ABI review, then
bounded real ordinary-user evidence reads and tiny owned workload trials, followed
by one final integrated protected build. Do not create a release/RC after each edit.
Thermal high-load/long endurance, GPU driver safety across devices, same-window WPA/
LatencyMon calibration, external symbols and real Google responses remain separate
qualifications until actual evidence is recorded. Existing failed receipts remain.

Official references:
- https://learn.microsoft.com/en-us/windows/win32/api/minidumpapiset/ns-minidumpapiset-minidump_exception_stream
- https://learn.microsoft.com/en-us/windows/win32/api/minidumpapiset/ns-minidumpapiset-minidump_module_list
- https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-pnpentity
- https://learn.microsoft.com/en-us/previous-versions/windows/desktop/racwmiprov/win32-reliabilityrecords
- https://learn.microsoft.com/en-us/windows-hardware/test/wpt/cpu-analysis
- https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/repair-a-windows-image
- https://learn.microsoft.com/en-us/windows/win32/api/d3d11/nf-d3d11-d3d11createdevice
- https://learn.microsoft.com/en-us/windows/win32/api/d3dcompiler/nf-d3dcompiler-d3dcompile
- https://github.com/GpuZelenograd/memtest_vulkan/blob/main/LICENSE

## Actual bounded evidence · 2026-12-11

Focused supplied-data checks12/12 passed, including retry failure/cancel, imported
report authority, checksum/strict ranges, MAX-inclusive reference units, bounded
Gemini projection and finite inactive-source dialogs at540×360viewport. These are
not hardware qualification. Windows inspection initial failures were preserved;
actual stderr identified CimCmdlets manifest Set-Alias requiring Utility first
with module autoload disabled. Corrected source completed at ordinary token in
5.22s (CIM4.86s),285selected events,6/8channels complete,4observed/2unavailable
inspection checks. Reliability/SMART did not provide results; no automatic policy,
provider, channel, driver or permission change. Protected new private test root,
held child normal exit0,0hash changes, no stress or public upload. Receipts live in
artifacts/diagnostics-depth-20261211; this local private evidence is not published.

## Integrated gate

Full ReleaseReview passed1801/1801 safe tests,0failed/0skipped,0build warnings/errors,
27packaging regressions. Scope deliberately excludes the separately-authorized real
Power Plan mutation test. Original first gate mismatch was a policy regression
expecting a generic App constructor error: App now has a stricter exact source pin.
Regression expectations and four additional hostile workload cases now assert that
stronger rejection; no policy was weakened. Original logs are retained. This gate
is not actual hardware/thermal/endurance/reference calibration evidence.

## Installed dialog review

The first rc44 installed UI trial reproduced two presentation defects before any
workload ran: missing Dashboard resources caused white controls; adding root margin
to a viewport-bound height clipped the footer. This receipt remains NeedsFix, not
rewritten as PASS. The UI closed normally (held kernel exit0,169.80s observed), all
owned installed helpers gone. Follow-up changes share the existing Dashboard theme,
remove double-counted margins, pin hardware emergency controls outside scrolling,
and retain accepted overview layout. Focused UI/diagnostic27/27 passed, including
540×360small viewport,860×620normal fit and visible emergency footer. Backend/native
workload code is unchanged from full1801/1801 gate. Reuse rc44 as one local integrated
review candidate with a new source commit; preserve original package/trial evidence.

## Installed low-load GPU evidence and honest limits

Corrected rc44 source91729d4 installed with0/531manifest mismatches. Product theme,
full footer and native combo behavior were observed. One explicit10percent10s GPU
trial completed13.3s wall-time:8,650,752verified bytes,0mismatches,862,934bytes/s
end-to-end verification. Visible load samples60C,22.4–22.5W,2250MHz and0percent
reported GPU utilization: target duty is not achieved engine utilization. Only
256KiB integer compute/readback repeated; not full VRAM/raster/FP or100percent GPU
stress qualification. Raw nxdiag was not saved in this UI case, so the retained
receipt is a UI observation, not a reconstructed report. Only UI remained after
workload completion; final held UI kernel exit0, no installed owned helpers left.
A user interruption/manual ETW action extended this case368.75s beyond the180s
close target but within600s development ceiling. Its manual ETW stop is not a
same-window reference calibration. No high-load test, Google or Windows change.
CPU temperature observed84C exceeded preflight75C, so CPU/RAM runtime trials were
not forced. Disk actual trial, emergency-stop-during-new-workload, large RAM,
full VRAM and long-load safety remain unqualified. Missing all-DIMM/drive thermal
authority keeps high RAM/disk heat tests blocked; never loosen guard to tick a box.

Evidence projection follow-up removes CPU temperature/power/utilization proxies
from disk results and labels RAM's host CPU thermal guard explicitly. GPU power,
clock and utilization require the exact selected LUID and fresh admitted readings.
Focused28/28 passed; no native binding/child control/load change in this correction.

## Delivery scope matrix

| Area | Integrated behavior | Qualification / objective boundary |
| --- | --- | --- |
| Windows quick/deep logs | Fixed4/8channels,1/7/30days, bounded metadata, provider/ID classification and UTC correlation | Actual285events;2optionalchannels inaccessible, not enabled automatically |
| Apps/hangs/BSOD/drivers/devices/services/tasks/updates | Selected event evidence, repeated-group findings, Device Manager codes, navigation to existing guarded tools | Not every Windows event or application; metadata alone does not establish root cause |
| DPC/ISR/faults/processes | Existing own ETW collector, ISR50/67, inclusive duration, CPU and event timeline, stop/drain | Prior actual ETW retained; same-ETL WPA valid peaks qualified below; same-window LatencyMon unqualified |
| CPU/RAM/GPU/I/O/power/thermal | Reuse admitted Hardware Monitor samples with timestamps/units/freshness | Not duplicate sensors; no throttle/cooling-failure inference without source flags |
| Storage/network | Existing mapped health, driver SMART prediction if available, local NIC error/discard deltas | SMART absent on this source; no RTT/remote link diagnosis, no active network packets |
| Integrity | Explicit guarded Microsoft ScanHealth/verifyonly, qualified per-step evidence, retry invalidation | No actual servicing scan in this delivery; source failure does not imply Windows corruption |
| Dump investigation | Validated small MDMP exception/module metadata; import WinDbg analysis text | Not an embedded kernel debugger; no symbols/stack execution, genuine BSOD cause still needs debugger evidence |
| Reports / Gemini | New local nxdiag save/open/compare, strict schema/checksum, imported-data warning, bounded prioritized context | Checksum not authenticity; real Google response not tested or sent |
| CPU workload | Own isolated integer/address + exact FP checkpoints; thread/duty/duration options | Actual10s/10%/1thread completed below; not AVX/all-core torture qualification |
| GPU workload | D3D11 exact-LUID integer compute/readback and mismatch counts, duty options | One10s low-load run observed; not full VRAM, raster/FP or guaranteed maximum utilization |
| RAM workload | Segmented changing address/seed verified memory, own allocation | Only16/64MiB10percent<=30s admitted until all-DIMM thermal authority; not physical-all-RAM certification |
| Disk workload | Own CreateNew bounded write/read/verify/delete-on-close file, reserve space |16/64MiB only without fresh mapped drive thermal; no raw disk/full-surface/random-I/O benchmark; actual16MiB trial completed below |
| Safety/lifecycle | Fresh thermal admission, time/RAM/CPU-budget, heartbeat, exact child stop/await, visible emergency footer | UI normal exits and RAM emergency-stop actual-qualified below; parent-death/cross-machine driver behavior unqualified |

This is an integrated review candidate, not a claim that the expanded deep hardware
stress/benchmark objective is fully complete. Do not close remaining qualification
by rewording an unavailable capability as PASS. Future completion must preserve the
same sources/consent/privacy/guard and explicitly qualify each additional workload.

## Final source qualification

Final ReleaseReview passed1802/1802,0failed/0skipped,0build warnings/errors and
27packaging regressions. A preceding full run aborted at1637completed tests because
the CounterPanel fixture's MSTest STA context did not drain WPF continuations;
original log/sequence retained. The harness now pumps the actual WPF Dispatcher
with existing3s finite fixture bound and waits for normal window close. Assertions
are preserved, no test skipped, no timeout widened, no production source workaround.
Its two parameter cases and related checks passed; the full gate then passed.

A final report admission fix allows new supplied evidence appended to an old
imported report to save: update document time while preserving original-import UTC
in scope, old per-source times and imported-data warning/no-repair authority.
Hardware findings now refresh Local Diagnosis. This last narrow model change passed
64/64 Diagnostics/hardware/CounterPanel related tests,0failed/skipped, Release
build0warnings/errors. No additional native API, actual source activation or new
workload algorithm; do not misreport64as a second full suite.

## Installed handover · 2026-12-11

Local1.0.1-rc.44 source7dbedebbf1656259b0b47249f9e5cef0b4e1fe1f installed
through fixed hashed update plan, protected backup retained.531/531manifest entries
match,0installed processes at postflight. No public push/release, Google send or
Windows setting change. Final report/projection corrections were build/fixture
verified; no additional native UI/stress trial after them. Earlier actual GPU/UI
case belongs to source91729d4; its recorded evidence is preserved unchanged rather
than presented as a new final-build qualification. Final receipt:
artifacts/diagnostics-installed-rc44-final-20261211/installed-verification.json.

## CPU/RAM/disk and same-ETL qualification · 2026-12-11

Actual installed rc.44/source7dbedeb (531/531 manifest hashes admitted) now has
these additional ordinary-user UI trials. Workload/worker/guard implementations
were unchanged by the later UI/interrupt-decoding fixes.

| Test | Actual result | Boundary |
| --- | --- | --- |
| CPU10s,10%,1thread | Completed;40,099,840 verified units;0 mismatches;12.734s total | CPU49°C admission, retained peak67°C; not full-core/AVX heat qualification |
| RAM16MiB,10s,10% | Completed;201,326,592 verified bytes;0 mismatches;12.699s total | Own allocated region only, not all physical RAM |
| RAM emergency stop,30s plan | Cancelled after8.883s workload/10.708s total;167,772,160 verified bytes | Actual user-path stop; cleanup confirmed, no forced worker stop |
| Disk16MiB,one pass | Completed;16,777,216 read-back verified bytes;0 mismatches;.076s workload/2.548s total | New owned file only, not throughput certification/full-surface or heat stress |

All four report entries have CleanupConfirmed=true and ForcedWorkerStop=false.
Before/load/after points and report payload checksum verified. Local report:
`diagnostics-qualified-20261211-01.nxdiag`.
Held UI exited normally,code0,no force,335.87s; no installed helpers remained.
No real data/Windows settings/Google requests were touched. Disk's120s is a
watchdog, not a120s thermal workload: confirmation now states one bounded pass.
Switching component clears visible sample rows/plot; saved reports are retained.
Stop is disabled when idle, still fixed outside the scroll area while running.

### Reference result and exact defect

A private30.411s ETL (28,966,912bytes,EventsLost=0) was read by both the production
managed accumulator and signed Microsoft WPA Exporter11.7.395.48728. Exact ETL
SHA256: `1862C0FDCF6D3F4D7CB7CF03D77195DFA6014E9AA449C108470664E90B98738E`.
WPA profile explicitly uses **Max Inclusive Duration**, Type key, full trace;
no symbols/network. Profile/tool/input hashes and original CSV retained privately.

Original Nexalyt DPC725.1µs vs WPA213.5µs was a real decoder-boundary defect:
one DPC completion has InitialTimeQPC=0, end relative time=.7251ms. TraceEvent
maps absent QPC to relative zero, yielding time since trace start as duration.
It is not a threaded-DPC or CPU-frequency correction. The collector now validates
that the first8-byte initial QPC is positive before duration aggregation, for all
DPC/TimerDPC/ThreadedDPC and ISR50/67 subscriptions. Existing negative/nonfinite
elapsed guards remain. The rejected event still increments InvalidEvents and
prevents Complete; no timing is scaled or substituted and no ISR class is dropped.

Replaying the same original ETL through the corrected production accumulator:
DPC22,766 / ISR15,061; **DPC213.5µs / ISR100.3µs**, agreeing with WPA within
floating point precision (<.000001µs). InvalidEvents=1,Complete=false,EventsLost=0.
This qualifies valid inclusive peak decoding for this trace, not all ETW/driver
platforms or interrupt-to-process latency. Fixture covers zero/negative/truncated
initial QPC and incomplete-report disclosure. Native source repin exact diff reviewed;
no binding/session/privilege/resource/cleanup change. WPA's `Interrupt` row alias
is now accepted only under an explicitly MAX inclusive header; ambiguous bare
`Inclusive Duration` remains rejected to avoid comparing SUM as MAX.

The initial capture probe failed after writing ETL when creating its realtime JSON
(FileNotFoundException); original failure retained, not reported as a successful
live/replay comparison. Separate offline replay and WPA export both exited0, no
force. WPA exporter emitted catalog/host warnings but produced the retained CSV;
not described as warning-free. Exact named ETW query reports no session remaining.
Raw ETL stays in a new account-private local directory; it can contain paths/kernel
metadata and is never included in Git, report exports, or Gemini automatically.

LatencyMon prior owner-supplied reports remain independent-window evidence; no new
same-window LatencyMon equivalence or driver-wide calibration is claimed. The
same-ETL WPA comparison resolves this concrete defect without BIOS/driver changes.
High RAM/long disk stress still refuses missing thermal authority. Full VRAM,
long endurance, forced parent loss, multi-machine/DPI and LatencyMon synchronization
remain qualification work, not silently counted as passed. Do not call the expanded
maximum-stress/benchmark objective100% complete or certify hardware stable from a
short successful test.

References: [Microsoft DPC event](https://learn.microsoft.com/windows/win32/etw/dpc),
[TraceEvent DPC decoding](https://github.com/microsoft/perfview/blob/main/src/TraceEvent/Parsers/KernelTraceEventParser.cs),
[Microsoft CPU analysis/inclusive duration](https://learn.microsoft.com/windows-hardware/test/wpt/cpu-analysis),
[WPA Exporter](https://learn.microsoft.com/windows-hardware/test/wpt/exporter).

Evidence: `artifacts/diagnostics-qualification-20261211-01/` (local,ignored), including
original failed capture, original/corrected replay, WPA input/profile hashes and
hardware report verification. No public release/push.

Follow-up verification: focused45/45 and full safe Release1805/1805 passed,0failed/
0skipped,build0warnings/errors;27packaging regressions passed. One initial fixture
compile error (missing Plan factory in another test class) corrected; original build
log retained. Ordinary source tests never run actual stress/native collectors.

Integrated follow-up installed as local1.0.1-rc.45, source9b15e894b099567bca8e3ebca75192995f7e0ea8.
Protected updater exit0,21planned files replaced with retained backup;531/531manifest
hashes match. Final UI smoke opened Diagnostics/hardware dialog, switched CPU to disk,
confirmed idle emergency-stop disabled and one-pass disk scope; no workload/trace
started during this final smoke. Normal UI kernel exit0,no force,63.77s observed,
0installed processes remaining. Actual workload trials above belong to rc.44/source
7dbedeb; their workload/worker code was unchanged, not restamped as rc.45 trials.
No public push/release,Google send,real-data deletion or Windows settings change.
Receipt: artifacts/diagnostics-installed-rc45-qualified-20261211/installed-verification.json.
## Deep stress engine v2 · implementation and one approved qualification batch

Owner11Dec2026 explicitly requested real multicore/GPU/VRAM/large-RAM/storage
workloads and on-demand/lazy initialization. One finite real-machine batch was
approved in reply to call_bc6a9a42a51f49a594db78856d023d08. This extends execution
scope only to those guarded trials; no Windows configuration/driver/security,
voltage/power-limit/clock change, real-data access/deletion or public release.

Engine code is integrated; actual deep-load qualification is pending until the
recorded trials finish. No prior10s/10percent/16MiB case is restamped as deep proof.

- CPU uses existing fixed integer + exact floating checkpoints on selected dedicated
  threads, including all process-available logical CPUs;10–100percent duty, bounded
  duration. This is not an AVX-specific/max-power certification.
- GPU compute v2 uses a bounded512-round integer recurrence,16dispatches between
  readbacks and an independent affine CPU oracle. Dispatch dimensions remain under
  D3D11 limits; no unbounded shader/TDR/driver-reset experiment. Target duty differs
  from measured utilization. Raster/RT/FP pipelines are not covered by this engine.
- VRAM keeps selected16MiB GPU buffers alive across passes, fills every buffer with
  address/seed-specific data before reading any back, then checks all words. It
  retains half dedicated memory and half currently unused DXGI local budget. The
  source is exact adapter LUID; Windows controls physical residency. No claim to
  test every physical VRAM chip/page or memory used by other apps.
- RAM uses16MiB segments, fast changing address/seed patterns and complete selected
  region coverage. Up to16GiB engine capacity, bounded by half available RAM and
 2GiB reserve. A v2Completed result needs full region coverage, not merely elapsed
  time. Large/high-duty trials require fresh distinct SPD sensor count matching
  SMBIOS populated modules, no Memory-group failure and maximum module temperature
  under60°C at admission/70°C running. This is consistency-qualified coverage,
  not physical-slot/serial certification or a substitute for a boot memory test.
- Storage v2 uses a new private directory/new exclusive file only, max4GiB engine
  capacity. Fixed System32 CreateFileW(CREATE_NEW,NO_BUFFERING|WRITE_THROUGH|
  DELETE_ON_CLOSE),ReadFile,WriteFile,SetFilePointerEx,FlushFileBuffers;64KiB aligned
  buffer,1MiB sequential write/read and1024verified4KiB random reads,QD1. Pattern
  generation/verification are outside I/O timings; random-read timings include the
  seek. No raw device write, cache purge, registry/service, pre-existing path or
  external engine. Unsupported4KiB alignment fails explicitly, no cached fallback.
  Reuses existing volume/physical-disk/model-checked zero-access NVMe health reader
  only inside this workload:55°C admission/65°C stop, missing source, critical warning
  or media-error increase stop. Startup health alone cannot authorize a long trial.
  HDD/SATA long-load thermal monitoring is not implemented; do not label it qualified.

The pinned LHM0.9.6 memory source enumerates SPD accessors; unique normalized
module IDs plus populated SMBIOS count/freshness are used for RAM admission.
Duplicate/ambiguous identities or incomplete counts refuse the deep test. This
uses existing Live frames, not a second memory/CPU/GPU collector. VRAM additionally
requires fresh memory-temperature telemetry; core temperature does not substitute.
CPU75/88°C and GPUcore70/82°C admission/stop thresholds remain unchanged.

Ordinary startup/page navigation/report replay never calls workload factories,
D3D device/shader creation, VRAM/RAM allocation, storage writer or NVMe trial reader.
The worker-only branch precedes MainViewModel/MainWindow creation. A new ordinary
user child is created only after explicit Start + confirmation + preflight; its
own requests/nonce/parent start-time/trusted installed path,3s heartbeat, memory/CPU
watchdog, duration and exact-held-child4s stop/drain are retained. No resident service,
foreign/tree kill or normal Resource Guard exception. Workload instances/handles/
GPU COM objects/native aligned buffers exist only for that session and are disposed
on complete/error/cancel; OS handle cleanup also applies if its watchdog stops it.

Reports retain engine version, complete unique RAM coverage, source-labelled
thermal points, GPU memory temperature, sampled worker peak/private/meanCPU and
UI private before/after. Direct I/O results have separate byte/time/count/P95 and
start/peak/end temperature evidence. Engine v1/v2 are not ranked as equivalent.
Direct throttling source flags are still unavailable; clock/temperature changes
are observations, not proof of thermal/power throttling. No health score is invented.

Finite owner-approved qualification ceiling: separate CPU25/50/100percent (<=20
threads),GPU25/50/100percent,30–120s each; RAM256MiB/1GiB/4GiB <=120s; VRAM<=2GiB
<=120s only with its additional source/budget; one new storage file<=2GiB written
once then read/benchmark. No combined CPU+GPU load. Record source refusal/guard stop,
no forced retry. Observe idle resources before/after and stop/close while loading.
The ordinary UI lifecycle trial remains bounded600s per instance with normal close.

Native/ABI/diff hashes: artifacts/diagnostics-deep-stress-20261211/native-source-review.json.
No new package/project or distributed third-party binary. CPU/RAM/storage/compute
pure fixtures never run a native workload; they verify mathematical oracles,
coverage,source guards,evidence validation and version-aware report comparison.
Original failed build (ref/in qualifier) retained; corrected build0warnings/errors,
focused19/19passed. Full Release gate and real load results are recorded separately.

References: [Microsoft buffering/alignment](https://learn.microsoft.com/windows/win32/fileio/file-buffering),
[D3D11 Dispatch](https://learn.microsoft.com/windows/win32/api/d3d11/nf-d3d11-id3d11devicecontext-dispatch),
[LHM0.9.6 SPD enumeration](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Memory/MemoryGroup.cs).

Engine safe Release gate1808/1808 passed,0failed/0skipped;27packaging checks passed.
After that full gate, component-specific labels/guard-vs-user-cancel status and
contextual option visibility passed a fresh Release build0warnings/errors and19/19
focused hardware/Diagnostics checks. No second full-suite or actual high-load PASS
is implied by those fixtures. Runtime qualification follows the approved batch.


## rc.46 real load follow-up — 2026-12-11

Actual reports, verified payload checksums, are retained locally under Documents/Codex:
Nexalyt-rc46-load-cpu-20261211.nxdiag,
Nexalyt-rc46-cpu100-20261211.nxdiag,
Nexalyt-rc46-gpu-ram-storage-20261211.nxdiag.
Aggregate evidence is artifacts/diagnostics-deep-stress-20261211/rc46-high-load-verification.json.

CPU20threads25/50percent completed30s with0mismatches,peak80/87C.
CPU100percent reached measured100percent system load, then stopped after4.862s
workload because Live Resource Guard stopped the temperature source. Peak retained
CPU81C,Partial,cleanup confirmed,no forced worker stop. Source disappearance must
stop the workload. Investigation of actual UI/collector overhead remains open.

GPU25/50/100percent target duty each completed30s with0mismatches.
NVML retained peak utilization2/5/10percent and temperature53/55/56C.
These results expose insufficient sustained GPU load in the current engine.
VRAM2GiB preflight refused absent fresh exact-LUID memory-temperature data.

RAM256MiB100percent stopped after8.84s at CPU88C,Partial,0mismatches,
full selected-region coverage. RAM256MiB25percent completed30s,19,126,026,240
verified bytes,peakDIMM58C,0mismatches. RAM1GiB was refused at the second
preflight because CPU reached75C. RAM4GiB remains untested.
All saved trials have CleanupConfirmed=true,ForcedWorkerStop=false.

Storage2GiB verified all selected bytes and removed its owned scratch file,
but returnedPartial without benchmark evidence. Root cause is a concrete dispatch
bug: StorageBenchmark still called ordinary DiskAsync. Corrected source now routes
the selected benchmark to reviewed HardwareStorage.Run on the workload child and
retains no fallback. Ordinary direct worker dispatch rejects smoke sizes>64MiB.
Regression exercises actual dispatch with supplied delegates, verifies no ordinary
fallback on thermal/I/O error and rejects the oversized ordinary route.
Build0warnings/errors and20/20related tests passed. Exact native pin diff reviewed
in benchmark-dispatch-source-review.json. This fix is committed source only and
has not been installed or exercised on a real disk.

CPU88C runtime stop and75C admission remain. Intel lists100C Tjunction for this
i5-13500HX. Automatic safe per-device threshold selection is still unresolved.
The source change improves guard wording to identify CPU package/GPU core and
distinguish lost running telemetry from missing admission data.

Workload stop/active-close on the expanded engine,source-loss overhead correction,
GPU sustained-load improvement,large RAM,VRAM and corrected direct-I/O benchmark
still prevent deep Diagnostics closure. No new RC from this narrow correction.
A later UI instance remains open idle following interruption,PID27596 with known
helpers15080/14080/4160. No workload is active at the handover. Computer Use inputs
were stopped after user interruption, so normal close of that UI is unconfirmed.


## Integrated load correction — pending actual qualification

Engine3 retains on-demand child-only allocation and all ordinary Resource Guard
limits. Actual rc46 incident shows UI CPU increments812.5/2406.25/2531.25ms
across2s intervals on20logical CPUs; collector/sensor increments were small.
Do not charge this overhead to intentional CPU work or relax the2percent guard.
Hardware grid now binds one virtualized recycling ObservableCollection, avoiding
full source reset/recreation on every point. Native workload remains a separate child.

Compute now uses262144lanes and a runtime8192iteration bound supplied through the
existing constant buffer,16bounded dispatches between verified readbacks. The
CPU affine oracle uses the same8192rounds; no unverified output or utilization
claim. Same System32 D3D11/COM surface,1MiB compute buffer,1.5s readback deadline,
thermal/heartbeat/cancel/disposal retained. Actual sustained load still to be measured.

Owner requested reconsideration of88C stop. Intel official i5-13500HX specification
lists100C Tjunction. Only matching actual local inventory can select95C stop and
80C admission, keeping5C margin; unknown CPUs keep88/75C. Imported plan data cannot
authorize95C without fresh matching telemetry. Missing thermal source still stops.
Reference: https://www.intel.com/content/www/us/en/products/sku/232156/intel-core-i513500hx-processor-24m-cache-up-to-4-70-ghz/specifications.html

The committed direct-I/O routing fix is included. Report decoder accepts engines1–3
but comparisons require identical version and plan; no old evidence is relabelled.
Focused21/21 passed. Final full gate, installed hashes and actual qualifications
follow separately; this paragraph is implementation evidence, not a hardware PASS.


### First integrated actual trial and CPU investigation

Installed rc47/source4c722d2 verified531/531hashes. Saved report
Documents/Codex/Nexalyt-rc47-integrated-first-20261211.nxdiag retains six actual
results. RAM1GiB/4GiB25percent30s completed, full1073741824/4294967296byte
coverage,18840813568/13136560128verified bytes,0mismatches,normal child cleanup.
GPU25/50/100 completed but100percent duty only averaged36.43percent NVML
utilization,peak43percent; not sufficient sustained maximum-load qualification.
CPU20threads100percent reached100percent measured system load but stopped after
5.785s when ordinary2percent Resource Guard stopped Live; latest retained82C.
Observable grid correction alone did not fix that CPU qualification failure.
All six child cleanups confirmed/no force. First combined UI inspection exceeded
the600s development envelope while preserving/exporting failure evidence; do not
claim that UI lifecycle trial passed the finite envelope.

One separate WPR CPU trace: official system WPR,custom reduced80MiB memory buffers,
60s,SampledProfile/Loader/ProcessThread and CLR runtime/rundown only. No change to
sampling interval,Windows settings,services or drivers. Exact instance stopped
normally; private trace93323264bytes,hashE56A5471AFEC2DFD09747F4C3BC869FA59CB54A5B2D901CF41A28E6874794702.
Microsoft WPA sampledCPU export reports UI PID13368 24972.9643ms and intentional
childPID25544 121082.8845ms,correctly separate. Same-ETL TraceEvent offline parser
finds25236UI samples,391missing stacks;9994include UIAutomationCore. Two threads
hold24138samples. During overload,UIA/dispatcher/COM stack paths dominate while
render-thread samples are small. This identifies automation overhead as material;
it does not yet establish ordinary/manual CPU-run behavior or excuse the guard.
Initial invalid WPA export filters and the corrected aggregate export are retained.
No symbol download,trace upload or extra product collector. WPR is no longer recording.

Engine4 correction uses512fixed dependent8192round dispatches rather than16same
output dispatches. First seeds; each subsequent dispatch reads previous UAV output.
CPU oracle verifies all4194304rounds per lane.262144lanes/1MiB output,all reviewed
native bindings unchanged,1.5s readback/thermal/watchdog/held-child cleanup retained.
Fixed work keeps comparisons meaningful; report engine4 is separated from1–3.
No new RC number for this follow-up. Focused22/22and503-file source review pass;
1810/1810safe suite and27packaging passed before this final fixed-chain correction.
Actual engine4 GPU,manual CPU observation,direct-I/O and stop/close still pending.


### Stable live presentation follow-up

Owner-assisted Yes without further automation input still stopped CPU after5.82s
at retained81C (actual2,659,926,016values,0errors; private~25.5MiB; worker mean67.2
percent including startup/cleanup). Saved separate report
Nexalyt-rc47-cpu-manual-f720-20261211.nxdiag. Thus avoiding one automated click alone
is not a fix. Source collection ended under ordinary guard; no falseCompleted.

Hardware window now keeps one mutable live data row and a retained drawing element,
not a growing automation peer tree or cleared/recreated Canvas children every point.
All real points still sampled/guarded1s,stored up to256with existing partial rules;
full virtualized table published after worker exit. Numeric cells remain accessible,
no UIA disable,global client disconnect or Resource Guard exception. Rendering redraws
geometry without adding/removing framework children. No new engine/native call/source.
Focused22/22/build clean after this presentation fix. Actual final verification pending.


### CPU100 actual pass and source startup correction

Installed0291273 actual20threadCPU100percent completed30.017s/32s total,
14,503,403,520uintvalues,0errors,peak92C,mean source load95.6percent; child lifetime
CPU89.7percent, sampledpeakprivate25.7MiB. Live stayed active with ordinary2percent
Resource Guard unchanged. Stable live row/drawing tree fixes the reproducible
UIAutomation enumeration overhead. UI CPU sampler mean0.2856percent including
setup/readback,not an idle/endurance measure. Report:Nexalyt-rc47-stable-cpu-20261211.nxdiag.

GPU/NVMe were absent from this PowerShell-launched UI because signature-checker
child inherited PowerShell7 module paths. Reproduced readonly process comparison:
inherited child exits0butreturns0library keys; exact Windows inbox module path
returns4signedlibrary keys. Fix constrains only signature-check child PSModulePath;
no global environment,Windows setting,library,trust,publisher or missing-source
fallback changes. No GPU/disk load ran without qualified sources. Corrected startup
still requires actual installed follow-up. Preserve failed-source evidence.


## Integrated real-load closeout · 12/12/2026

This section supersedes **pending** qualification labels above only for the exact
cases listed here. Earlier failures and unchanged-source provenance stay retained.
Installed rc.47/source8cc4b54:531/531 manifest hashes matched. Final narrow report
presentation follow-up clears visible metrics/driver tables and old latency conclusion/timeline/selected interval
when opening a report with no latency; Gemini cannot reuse the old result. The
assessment timestamp no longer claims that a hardware run read Windows logs.
This follow-up does not change the workload, sensors or native boundary.

| Actual case | Result and scope |
| --- | --- |
| CPU20threads,100percent,30s | Completed30.017s;14,503,403,520verified uint values,0errors; measured system load mean95.6percent/peak100;92Cpeak. Source0291273, unchanged CPU/safety/presentation in8cc4b54. Live remained running; ordinary2percent guard unchanged. |
| RAM1GiB/4GiB,25percent,30s | Completed; full1,073,741,824/4,294,967,296byte allocation coverage,18,840,813,568/13,136,560,128verified bytes,0errors. Source4c722d2, unchanged RAM engine. All-DIMM fresh thermal admitted. |
| GPU25/50/100percent duty,30s each | Engine4 Completed all;22,020,096/44,040,192/89,128,960verified bytes,0errors. Source loads mean22.3/44.4/84.0percent,peaks100percent;69/72/77Cpeak. Duty is requested scheduling, not a promised utilization percentage. |
| NVMe direct-I/O2GiB | Completed: one2,147,483,648byte write/read plus1024random4KiB reads,2,151,677,952verified bytes,0errors.2658.1MiB/s write,3435.5MiB/s read,19709IOPS QD1,p95.0612ms;52.85→53.85C. New private test file deleted on close; no retained workload directory. |
| Stop while CPU active | Cancelled15.904s of planned30s;755,802,112verified values,0errors; held worker exited,cleanup confirmed,no force. |
| Close hardware window while CPU active | Cancelled9.831s;462,962,688verified values,0errors; window waited for cleanup then closed normally. Not a claim about whole-app forced-close under every load. |
| Whole app normal close after tests | Exit0,554.657s within600s development envelope; exact UI and authority/collector/sensor children all gone. |

All retained final actual outcomes have CleanupConfirmed=true/ForcedStop=false.
CPU source UI private113.9→108.5MiB; mean UI CPU0.2856percent in its sampled
qualification window. GPU100 UI private108.2→108.3MiB; storage115.6→116.2MiB.
These are finite before/during/after samples, not an8h leak/idle guarantee.
Intentional child load remains separate from UI/collector Resource Guard.
Engines allocate/launch only after explicit Start/confirmation, not app/tab/report
open. GPU uses existing exact-LUID fresh sensor feed; no parallel product poller.
External signed installed nvidia-smi reference also observed100percent GPU load;
its transient zero-temperature/Unknown Error readings were not health evidence.

Retained local evidence (private, not source-release payload):
- artifacts/diagnostics-deep-stress-20261211/integrated-actual-results.json
- stable47-cpu100.json; sources47-gpu25/gpu50/gpu100/storage2g.json
- sources47-nvidia-reference.csv; sources47-ui-start/ui-exit.json
- Documents/Codex/Nexalyt-rc47-stable-cpu-20261211.nxdiag
- Documents/Codex/Nexalyt-rc47-integrated-first-20261211.nxdiag
- Documents/Codex/Nexalyt-rc47-final-gpu-storage-cleanup-20261212.nxdiag

### Whole-tab assessment and remaining boundaries

Quick/deep Windows events, local findings, device/reliability/storage/network
inspection, explicit integrity verification, ETW latency/fault/process timeline,
limited dump metadata and WinDbg text import, reports/compare and opt-in bounded
Gemini context are integrated as described in the delivery matrix. The existing
simplified UI, evidence/source age/coverage, collapsed technical details and guarded
navigation to Maintenance remain. No fake health score or auto-repair. A normal
hardware result never certifies Windows logs or complete machine stability.

Same-ETL Microsoft WPA comparison established213.5usDPC/100.3usISR after rejecting
invalid InitialTimeQPC=0; no arbitrary scaling to match LatencyMon. Prior LatencyMon
reference intervals differed from Nexalyt, so same-window live parity remains
unqualified. An invalid event/missing source is partial data, not a clean PASS.

**Objective limits, not hidden passes:** VRAM2GiB heat trial remains refused without
fresh exact-GPU memory temperature; no approval bypass. GPU engine tests integer
compute/readback, not FP32/raster/RT, every VRAM cell or driver TDR certification.
CPU test is bounded integer/FP-checkpoint load, not AVX torture; RAM is allocated
user memory, not all physical RAM/boot-time/ECC testing. Storage is a bounded2GiB
file/QD1, affected by device cache, not whole-surface/endurance or steady-state
SSD certification; other SATA/HDD thermal paths remain unsupported for heat load.
No confirmed thermal/power throttle flags: cannot infer throttling or cooling fault
from a temperature rise/clock drop alone. No real BSOD induced or full debugger
root-cause engine embedded. SFC/DISM actual servicing verification, real Google
response, mixed-monitor DPI, long endurance/multiple hardware families and whole-app
close during every active hardware component are not newly qualified by these runs.

Recommendation: deliver this integrated candidate for owner review and normal
bounded use. The three reproduced CPU/GPU/storage defects are resolved with actual
evidence. Do not label the entire deep hardware/Windows objective100percent,
LatencyMon-equivalent or universally stable. Further work should qualify the above
specific boundaries when the required equipment/source/consent is available,
not add dashboard features or repeat already-passed smoke tests.


Final handover safe Release:1813/1813passed,0failed/0skipped,27packaging,
0build warnings/errors. Source archive503entries validated. One preceding new
regression fixture incorrectly used a legacy report without timeline for its
nonempty-timeline precondition; the original failed log is retained. Corrected
supplied schema3timeline exercises actual selected-interval invalidation, and
both model and WPF visible-table regression assertions pass. No assertion removed,
no test skipped, no workload rerun to conceal a failure. Full final log:
artifacts/diagnostics-deep-stress-20261211/final-handover-corrected-release-gate-20261212.log.
Checkpointed final candidate deployment is recorded under
artifacts/diagnostics-installed-rc47-handover-20261212 with hashed plan/protected
backup; no RC bump, public release, merge or push.


Installed final handover confirmed12Dec2026:rc.47/source
b848c453e5bdf9164ff5cb2cd251f7c2a017fda9,531/531hashes,0mismatches;
update normal exit0/notforced,protected backup preserved,0installed UI/helper
processes and0workload directories. Actual high-load reports retain their exact
source revisions above; this final commit only corrects report presentation/state
and records qualification, not workload or collector algorithms. No additional
high-load trial claimed for this presentation-only follow-up.


## Theo dõi sau bàn giao Diagnostics

Ghi ngày 12/12/2026. Kết luận kỹ thuật: đề xuất chốt đợt sửa hiện tại và chuyển
sang phần khác; giữ rc.47 làm mốc so sánh đã có bằng chứng. Đây không phải chấp
thuận phát hành công khai hoặc chứng nhận mọi phần cứng ổn định. Các mục dưới
đây còn mở, không được đổi thành Đạt chỉ vì bộ kiểm tra tự động đã qua.

| Mã / ưu tiên | Loại giới hạn | Khi nào kiểm tra tiếp | Điều kiện đạt / bằng chứng cần giữ |
| --- | --- | --- | --- |
| DX-F01 / P1 | Chưa kiểm chứng LatencyMon cùng khoảng đo | Khi cần xác minh lại DPC/ISR hoặc thay collector/cách tính | Ghi chính xác khoảng giao nhau, cùng tải và cấu hình; đối chiếu định nghĩa, ISR50/67, event mất và mapping. Dùng WPA trên cùng ETL làm đối chứng; giải thích sai lệch, không chỉnh số cho khớp. |
| DX-F02 / P1 | Chưa đủ bằng chứng chạy dài và chi phí khi không dùng | Khi tối ưu hiệu năng, sửa engine/collector hoặc thấy Live ngắt/tăng tài nguyên | Đo CPU/private/handles/GPU/I/O trước–trong–sau, mở tab/xem báo cáo không khởi tạo workload; tải riêng từng thành phần trong phạm vi được duyệt; guard không bị nới, tài nguyên phiên được giải phóng. Bài ngắn không chứng minh không rò rỉ dài hạn. |
| DX-F03 / P1 | Chưa kiểm chứng đóng toàn app trong mọi bài tải | Khi đổi lifecycle/watchdog hoặc có lỗi đóng/dừng | Kiểm tra Stop, đóng cửa sổ thử và đóng toàn app khi từng thành phần đang chạy; xác nhận exit của đúng child, drain/cleanup và tệp thử; phân biệt thoát bình thường với forced/inconclusive. Không kill app khác. |
| DX-F04 / P2 | Thiếu điều kiện giám sát VRAM | Khi có cảm biến nhiệt bộ nhớ mới, đúng GPU/LUID và đủ ngân sách | Chỉ chạy khi guard cho phép và tải đã được xác nhận; kiểm chứng vùng đã cấp phát và cleanup. Nhiệt GPU core không thay nhiệt VRAM; chưa đủ nguồn thì tiếp tục từ chối tải. |
| DX-F05 / P2 | Giới hạn engine CPU/GPU/RAM và nguồn throttling | Khi cần mở rộng bài thử hoặc có phần cứng khác để kiểm chứng | CPU hiện không là AVX torture; GPU là integer compute/readback, không FP32/raster/RT; RAM là vùng user memory, không toàn RAM/boot/ECC. Chỉ xác nhận throttling khi có cờ nguồn phù hợp. Mở rộng engine phải có bài thử cụ thể và đánh giá an toàn riêng. |
| DX-F06 / P2 | Giới hạn storage 2GiB/QD1, cache và SATA/HDD | Khi cần benchmark dài/steady-state hoặc hỗ trợ loại ổ khác | Ghi rõ lượng dữ liệu, cache/đường I/O, QD và nhiệt đúng ổ. Chỉ dùng tệp thử mới, không raw write/ghi đè dữ liệu; không coi số hiện tại là kiểm tra toàn bề mặt hay tuổi thọ ổ. Thiếu nhiệt phù hợp thì không ép tải cao. |
| DX-F07 / P2 | Chưa kiểm chứng DPI thật khác nhau và nhiều cấu hình | Khi có màn hình/DPI hoặc máy khác phù hợp | Kiểm tra chuyển màn hình, thu nhỏ, bảng dài, biểu đồ và hộp thoại; không đổi DPI Windows chỉ để đánh dấu đạt. Ghi riêng kết quả fixture và kiểm tra thật. |
| DX-F08 / P2 | Phạm vi dump, integrity và Gemini còn giới hạn | Khi người dùng cần điều tra ca thật hoặc duyệt thử nguồn tương ứng | Dump hiện đọc metadata/import WinDbg text, không debugger đầy đủ; không gây BSOD để thử. DISM/SFC chỉ xác minh theo yêu cầu, không tự sửa. Gemini chỉ gửi khi có đồng ý, kiểm tra nội dung được chia sẻ và câu trả lời dựa bằng chứng; chưa gửi Google không được gọi là đã kiểm chứng phản hồi thật. |

Ưu tiên quay lại DX-F01–03 khi có thay đổi liên quan hoặc lỗi tái hiện; các mục
còn lại làm khi có đúng nguồn, thiết bị và nhu cầu. Không cần lặp lại các smoke
test đã đạt để kéo dài nhánh. Giữ báo cáo gốc, phiên bản engine, điều kiện đo và
trạng thái nguồn; so trước/sau cùng điều kiện, không so ngang phiên bản khác.
Bất kỳ lỗi mới tái hiện về sai dữ liệu, guard, treo hoặc cleanup đều mở lại nhánh
sửa lỗi; giới hạn khách quan đã công bố không tự trở thành lỗi đã xác nhận.
Không có lịch tự đo hoặc quyền chạy tải mới được tạo bởi danh sách này.

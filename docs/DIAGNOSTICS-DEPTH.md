# Chẩn đoán Windows: phạm vi tích hợp đang phát triển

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

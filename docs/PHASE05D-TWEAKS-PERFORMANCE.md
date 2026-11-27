# Phase 05D — Tweaks & Performance

Updated 2026-11-27. Supported library and executable recovery workflow delivered;
05D remains In Progress, not an unrestricted tweak suite or Phase 05 closure.

## Functional scope

The existing Advanced Optimization page contains Windows Tweaks, Power Plan and
RAM/CPU/GPU subviews. No replacement engine, collector, driver or paid dependency.

Sixteen fixed HKCU DWORD preferences are grouped and searchable. Each shows its
stored value/absence, risk, reference, impact, verification guidance and Registry
target. Groups cover Game Mode/capture flags, Store background activity, Explorer
extensions, taskbar alignment/Task View, scrollbars, app/system appearance, Start
suggestions/recent documents and AutoPlay. No preset silently selects them all.
A selected preference requires preview/confirmation. Absent values differ from
zero; absent keys, unsupported types and inadmissible writers remain readonly.
Windows 11-only choices are gated. No production Registry key/tree deletion.

Restoring configuration does not undo every side effect: disabling recent-document
suggestions may let Windows remove its recent lists. The entry warns that restoring
the flag cannot recreate those lists. Capture flags are separate, not proof that
all recording is disabled. Store restrictions do not control all desktop apps.

Power Plan exposes existing plans and six AC settings: CPU maximum/minimum, CPU
Boost, display timeout, sleep timeout and USB selective suspend. DC is preserved.
CPU min/max constraints are checked before writes and recovery. Hidden settings
use bounded powercfg /qh inspection, never Registry visibility changes. Expert
choices explain tradeoffs; USB suspend should normally retain the Windows setting.
Existing-plan activation has a separate preview. No invented High Performance
plan, automatic UAC, arbitrary executable or shell. Protected System32 powercfg
has fixed arguments, serialized commands, output/time/drain bounds and held-child
cleanup only. Unconfirmed cleanup blocks further commands.

Effects require the existing trusted maintenance journal: account-protected durable
original-state records before effects, readback, state-matched restore and retained
partial/unverified evidence. An originally absent value is restored by removing
only that named value. No ACL repair or overwriting changed state. Same-account
concurrent editing is not made atomic. History/recovery stays in the existing area.

RAM/CPU/GPU uses existing live readings and links Hardware Monitor/Gaming Lab.
No standby-list flush, cosmetic free-RAM operation, forced process priorities,
GPU clock/voltage/driver change or automatic before/after experiment is added.
Smart Optimize coordination belongs to 05E.

## Actual Release evidence

Local evidence: artifacts/phase05d-library-20261127/.

- The owner opened the installed Release through Explorer and confirmed the exact
  owned-trial scope. In **14.345876 seconds**, production write/recovery methods
  applied/restored all **16** preferences on fresh GUID fixture keys and all **6**
  AC settings on a real owned inactive power-plan clone. Default DPAPI journal
  receipts were reopened after writes. Both original presence and absence were
  exercised and unrelated controls were preserved.
- AC/DC returned to original values; active Balanced never changed. Independent
  whole-plan /qh output matched the pre-trial snapshot before the exact inactive
  clone was removed. Registry fixtures were removed after complete restoration.
  See release-explorer-trial.json and independent-cleanup-proof.json.
- Initial normal UI inspection exposed a real selection loop: rebuilding the
  filtered array on every notification reset two-way selection and exhausted the
  stack. Cached filtered rows and unchanged-selection guards fix it. A real bound
  WPF DataGrid regression covers selection, unrelated notifications and filtering.
- The corrected EXE was reopened from Explorer: 16 rows loaded, Game Mode selected,
  preview enabled and exact scope displayed. **No** left AutoGameModeEnabled
  absent, independently verified. Real Balanced CPU Boost read **AC 2 / DC 2**.
  The app closed normally; no UI, collector or powercfg remained.
- Focused checks: 19 passed, 1 optional owned-power test skipped without its explicit
  setup. The actual EXE owned trial is separate evidence from that skipped test.
  Release build and repository/source-boundary checks passed.

Mutation-trial UI DLL:
A61F33988BBA96A4F982D59E597A8A4ECF41FDC4BB1B8E7A332B567DCF6521EF.
Corrected normal-UI review DLL:
B572DF2C480E1A5CC2E0E83AB5A034F34F84B358E9CC2E18A0FBE081C684C355.
Subsequent metadata-only reference corrections do not change write/recovery methods;
final installed UI DLL: 8E0A281B989F8AE76A7C9E70D8C0951C0AA9EB447C08FC182D812C9B9B9BE20E. Telemetry and collector were not replaced.

## Verified limits and remaining qualification

BackgroundAccessApplications exists and GlobalUserDisabled is absent on this laptop.
Its owner and ACE parsing are valid, but an effective full-write ACE for built-in
SID S-1-5-32-581 is outside the admitted writer set. That preference stays readonly;
no ACL is changed/bypassed. Fifteen other rows passed current-machine admission.
This is a verified safety limit, not evidence that Windows lacks the setting.

Owned-key tests prove the pipeline, not Windows consuming every preference or any
speed/FPS gain. Real user preferences and the active policy were deliberately not
changed. Active-plan activation, real policy/UX effects, other Windows/OEM builds,
endurance and before/after performance remain unqualified. Larger Expert coverage
outside this fixed library is not implemented just because reference tools contain
it. No Phase 05 tag or push.

## Reference and license decisions

- [WinUtil configuration](https://github.com/ChrisTitusTech/winutil/blob/main/config/tweaks.json)
  was read as data, never executed. Its [MIT license](https://github.com/ChrisTitusTech/winutil/blob/main/LICENSE)
  permits reuse with notice obligations. This implementation uses independently
  written C#/Vietnamese descriptions and configuration facts, not its scripts.
- [optimizerDuck](https://github.com/itsfatduck/optimizerDuck) informed category/risk
  organization. Its [GPLv3 license](https://github.com/itsfatduck/optimizerDuck/blob/master/LICENSE)
  is not assumed compatible with copying into a closed product. No code, binaries
  or assets are embedded from it.
- [Common Windows preferences](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common)
  and [Windows 11 preferences](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11)
  document status locations, not guaranteed immediate effects of direct writes.
- [Overwolf capture-state API](https://dev.overwolf.com/ow-electron/reference/Overwolf-electron-APIs/recorder/interfaces/XboxDVRInfo/)
  distinguishes capture flags; no Overwolf library is used.
- [Powercfg](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options),
  [CPU minimum](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-minperformance),
  [Boost policy](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfboostmode),
  [Boost enumeration](https://learn.microsoft.com/en-us/dotnet/api/microsoft.windows.eventtracing.power.processorperformanceboostmode?view=trace-processor-dotnet-1.0)
  and [USB suspend](https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/usb-selective-suspend)
  inform the catalog and tradeoffs; hardware behavior varies.

Defender/Update/BitLocker removal, blanket service disabling, network resets,
timer/BCD/kernel tweaks, driver changes and forced memory cleaning are not imported.
Existing Cleaner, Repair and Services tools are reused rather than duplicated.
No external optimizer was installed/executed, no dependency was redistributed and
no new paid SDK or royalty was introduced.

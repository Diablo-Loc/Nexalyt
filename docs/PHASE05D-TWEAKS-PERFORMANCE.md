# Phase 05D — Tweaks & Performance

Status: In Progress, 2026-11-27. First usable increment; not Phase 05 closure.

## Delivered scope

One tool in the existing Advanced Optimization page, with Windows Tweaks,
Power Plan and RAM/CPU/GPU subviews. Existing Phase 01–04 and 05A–05C engines,
navigation and tags are retained. No new collector, driver, dependency or UAC helper.

Windows Tweaks reads three fixed HKCU DWORD preferences: Game Mode,
controller activation of Game Bar and transparency. The user selects a value,
reviews the exact before/after and impact, then confirms. Production never creates
Registry keys or writes arbitrary names, HKLM, policies, security or services.
Missing keys, unsupported types/values and untrusted writers remain readonly.
Stored preference is distinguished from actual Windows behavior; OEM/policy or
another application can override it. Current-machine qualification is Windows 11
23H2; behavior on other Windows versions is not qualified.

Power Plan reads the plans actually exposed by Windows. It supports confirmed
activation of an existing plan and AC-only changes to maximum processor state
(1–100%) and display timeout (0–7,200 seconds). DC is preserved. No invented
High Performance choice, automatic plan creation, power mode/OEM fan control or
guaranteed performance gain. An inactive plan stores changes for later activation;
readback alone does not prove an active policy/effective frequency changed.

All writes require the existing trusted maintenance journal. Original state and
authorization are saved through its account-protected durable records before the
effect. Recovery checks the current state and refuses conflicting changes. An
originally absent Registry value is restored by deleting only that named value,
never its key. Partial/unverified effects retain recovery evidence. Recovery is
conditional, not atomic against another same-account writer, and is not a Windows
restore point. History remains in the existing maintenance/history area.

The fixed protected System32 powercfg process uses no shell or freeform commands.
Output is bounded, calls are serialized, and runtime/stream cleanup have timeouts.
Only its held child may be terminated; unconfirmed cleanup blocks further calls.
Permissions denied by Windows are reported without automatic elevation/fallback.

The Performance subview uses existing live CPU, RAM and selected-GPU readings
and opens Hardware Monitor/Gaming Lab for assessment. It does not empty standby
memory, force process priorities, change clocks/voltages/drivers or duplicate
benchmark capture. Before/after evaluation remains user-driven via Gaming Lab;
automatic experiment coordination belongs to 05E.

## Evidence and limits

Evidence: `artifacts/phase05d-tuning-20261127/` (local, not source archive).

- Release build and repository/source-boundary checks completed.
- Product mutation methods exercised on fresh owned HKCU keys with an isolated
  real DPAPI maintenance journal: absent-value apply/restore, external-change
  rejection, unrelated control preservation and unsupported-value rejection.
- A real owned inactive power-plan clone was created explicitly for qualification.
  Production PowerPlanTools changed its CPU maximum AC value, read it back,
  restored the exact original AC/DC state, and verified the real active Balanced
  plan never changed. The owned clone was removed after successful verification.
- Ordinary tests do not perform this machine trial: it requires an explicit
  environment GUID plus exact owned name and inactive-plan checks.
- Related Repair/Services/Tasks tests used owned fixtures; no existing user item
  was modified. The optional owned-power test is skipped without explicit setup.
- Installed Release EXE read the actual three preferences and the single Balanced
  plan and displayed real changing CPU temperature/power/clock, RAM and GPU data.
  Short UI review closed normally; no Nexalyt/collector/powercfg process remained.

Not claimed: confirmed writes from an Explorer-launched Release UI; the development
launch retains the existing journal-context restriction. Product write/recovery
methods were qualified by owned trials, not by changing user preferences through
the UI. Active-plan switching, active-policy timing, all timeout/failure conditions,
other Windows/OEM configurations, endurance and measurable speed/FPS gains remain
unqualified. Screenshots preceding final readability/read-only-button fixes are
kept separately; final-01/02/03 screenshots show the final installed build.

05D is not yet the broad Expert tweak library requested for the finished phase.
Further catalog expansion must keep per-setting evidence, support/risk disclosure,
state-matched restoration and owned qualification. No Phase 05 tag or push.

## Official references (no third-party code reused)

- [Windows 11 settings](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11)
  documents GameBar preference locations/types. This is not a guarantee that direct
  preference writes immediately activate Windows behavior.
- [Common Windows settings](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common)
  documents EnableTransparency.
- [powercfg command-line options](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options)
  documents query, activation and AC/DC setting commands.

No paid SDK, third-party source, package redistribution or extra royalty is added.

## Final Release review

Installed UI DLL SHA-256: `1D1B05D526B842CAC1909F057990B7B627722D0D494CBF5B9AB277BBD0AFF372`.
Telemetry DLL remained `36EA995FF4E013B1FD34DDD3D50799AE1F8FB9C1891A50D7CBBFCCE8F16E5092`; collector bundle was not replaced. Final short review at 1512 × 880 read CPU AC/DC 100/100 on the active Balanced plan with journal-protected write actions still disabled in the Codex launch context. Read-only AC/DC inspection remains available. Final UI snapshots: `final-01-windows-tweaks.png`, `final-02-power-plan.png`, `final-03-performance-live.png`. No real tweak or active plan was changed during UI review.

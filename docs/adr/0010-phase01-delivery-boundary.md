# ADR0010 - Owner conditional acceptance and Phase01 delivery

Date2026-10-21. Owner explicitly approved Conditional PASS of Phase00 remediation at checkpoint cf87a32 and separately authorized Phase01 Trusted Hardware Monitor. This records human authorization, not AI self-approval or independent lab/security/legal clearance.

M03 remains Medium/Open. The earlier Phase00 report's proposed FAIL is historical and superseded only as an owner acceptance decision. No supported-OS test result, severity downgrade or compatibility claim is invented. Existing G01-G04 and release gates still apply; M03 must be resolved before support qualification/release and relevant native activation. Phase02 is not authorized.

Delivery choice: start with a small, real calculation core in the existing Domain and an inactive monitor default in Telemetry/Desktop. No empty projects, packages, provider framework, native calls or configuration-unlock mechanism. Calculation results are not measurements; provenance/session/monotonic envelopes must precede live observation. CPU counts are summed only for a known single processor group; missing/reset/inconsistent data stays unavailable/invalid. RAM percentage is physical usage only; battery absence/unknown is never zero or wear/lifetime evidence.

The application composes InactiveMeasurementProvider, not synthetic numbers. Demo provider is moved intact to the test project, excluded from application assemblies; existing fixture tests remain. An assembly boundary test prevents its return to the shipping module. Null values show N/A with reason. Historical Phase00 runtime safety-baseline stays immutable/all live flags false; source checks retain strict native/package prohibitions during01A. A later adapter milestone needs a reviewed, narrow boundary change, not disabling a scanner globally.

No authorization inferred for hardware polling, native execution, sensor/driver integration, LHM/PresentMon/dependency installation, Windows update/provisioning, system changes, REA, commit/push/merge/release. Branch from cf87a32, preserve audit/main and archived evidence. Product Delivery means verified incremental behavior, not premature certification or shipping fixtures as machine data.

Verification: pure golden/edge/failure tests, null-vs-zero/Unavailable view-model tests, existing architecture/safety/config tests, Release/lint/manifest/archive checks. Next: versioned envelope plus reviewed Microsoft read-only adapter code; host/lab calls remain separately gated. See the Phase01 delivery plan for actual evidence and remaining product work.

# Nexalyt naming audit

Initial inspection 2026-10-21: `D:\HocTap\18_NEXALYT` exists and contains no files. No pre-existing project implementation was removed or rewritten. Repository created in subfolder `Nexalyt`.

Expected: root Nexalyt; solution Nexalyt.slnx; projects/namespace prefix Nexalyt; main assembly Nexalyt.dll and executable Nexalyt.exe; display Nexalyt — System Performance Suite; CI/artifact/docs Nexalyt. Desktop project name Nexalyt.Desktop intentionally differs from the product executable via explicit AssemblyName.

`scripts/check-repository.ps1` scans source paths/content for the previous brand (assembled pattern to avoid embedding an obsolete brand string), checks brand contract, namespace prefix, dependency graph, syntax/local links and safety baseline. Test projects and production binaries are also checked during final validation. Cache/obj/bin/TRX are excluded from source audit to avoid tool-generated content noise.

Observed final check status: see VALIDATION.md. No public trademark/domain clearance has been performed.

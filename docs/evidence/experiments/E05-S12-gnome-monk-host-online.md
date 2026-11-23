# E05-S12 — guarded Gnome Monk menu/submission candidate

Prepared November 14, 2026 (America/Chicago). This experiment keeps host uplinks unchanged, confines the guest to TAP, and attempts only the Gnome Monk menu unlock and capture of a client-driven submission. Character creation/deletion persistence callbacks are disabled. No save, fresh-login reload, world entry, global race/class unlock or naming patch is claimed.

The private candidate preserves the baseline PNACH prefix and adds 60 halfword equality guards for all ten race/gender model-hash pairs and class masks at S11's observed table location. One guarded word write changes `0x004F40CC` from `0x7E41` to `0x7E51`. Offline simulation passed the exact fingerprint and 60 individual mismatch cases. Address stability and actual guard application must be measured in the next guest. Candidate SHA-256: `2896f266726f80a7c90c92b08172bbefc68cefeb37f02b185cf7520a11cc46d0`.

Host-online controls check no forwarding, bridge, NAT/ICS or routing services and require effective firewall enforcement. An emulator-specific outbound block covers non-TAP IP interfaces, with runtime inventory checks; helpers retain lab-only bindings. These controls are not a substitute for actual capture review. No physical-adapter disabling is intended. The original-profile/card/ISO/PNACH inputs and prior bundles are preserved.

## Preserved startup failures and revisions

- S12 and S12R02 stopped before guest boot because the firewall scope contained adapter aliases not recognized as IP interfaces. Removing only Not Present adapters was insufficient. S12R03 uses actual non-loopback, non-TAP IP-interface aliases. A separate real firewall-only check created, verified and removed that rule successfully, without guest boot or adapter changes. That check did not validate the entire DNS pipeline.
- `E05-S12R03-20261115T024620943Z` stopped during DNS configuration when `dns-lab-config/auth.tmp` disappeared between enumeration and validation. Recorded restoration flags passed. The operator also reported manually disabling adapters; the new runner does not require that. No Gnome Monk result was obtained.
- Inspection additionally found a retained offline-only check in the DNS helper. S12R04 explicitly delegates host-online DNS checks to the runtime containment guard. It handles only a disappeared `auth.tmp` in the exact owned config directory, and still validates its parent security. Required files, out-of-scope missing files, ACL/encryption failures and unrelated errors remain fatal. Disappeared-file counts are recorded separately; absence is not reported as successful file validation.

S12R04 passes six offline DNS race/scope/delegation checks, nine mocked host-online checks, 119 legacy harness checks and package/hash checks. The DNS race reproduction uses an enumerated synthetic file deleted before inspection. These controls do not establish successful live S12R04 startup or connectivity recovery. No further live run, commit or push occurred while preparing this revision.

## R04 startup failure and R05 qualification gate

`E05-S12R04-20261115T025433048Z` failed at `SHARD_PROCESS_STARTED`: the shard helper's readiness loop still called the legacy offline assertion. This was a host-online integration defect; disabling the operator's adapters is not a remedy. Recorded restoration flags passed, and the subsequent snapshot showed Wi-Fi Up. Earlier unit tests had not exercised this actual startup function and did not establish end-to-end readiness.

The separate R05 bundle routes shard readiness through the host-online guard. Its compatibility alias also delegates to that guard, DNS configuration requires host-online containment, logs/approval fields identify the correct mode, and physical-adapter enable/disable paths are removed from the session. Recovery rejects plans containing physical-adapter changes. Cleanup checks the exact trace executable, records emulator egress-block removal and compares physical adapter administrative state with the before snapshot; it does not claim that these states establish internet reachability.

Before another guest launch, `ValidateServices` must exercise the same actual startup chain: egress guard → UDP endpoints → isolated DNS and its host-originated health query → TAP capture → updater/account TCP readiness. It then skips the entire guest-launch/observer block, stops the services and capture, restores DNS/INI, verifies source preservation and unchanged host uplinks, and evaluates a separate qualification report. Expected service reports are NO_CLIENT with zero application traffic; a guest exchange or successful unlock is not implied. Its success status is `SERVICE_READINESS_VERIFIED_NO_GUEST`; partial readiness or failed cleanup must not report success.

R05 has 11 synthetic regressions executing the actual shard startup, 103 service-qualification acceptance/rejection checks, the existing containment/DNS checks, 119 harness checks and 46 Python checks. Full real service qualification remains a separate evidence gate. Do not hand off another live command based only on those unit tests. Earlier bundles and failure records remain unchanged.

## Operator procedure

Keep Wi-Fi and other host adapters in their normal state. After READY, log in and reach Gnome creation. If Monk becomes selectable, take F8, choose it and use a short ordinary name such as Beefcake. Capture review/submission and close at the first result; saving is deliberately disabled. If Monk stays grey, capture that screen and inspect the actual guard/mask result before guessing another patch. Do not enter the world. Fifteen-character names and special symbols remain a separate experiment.

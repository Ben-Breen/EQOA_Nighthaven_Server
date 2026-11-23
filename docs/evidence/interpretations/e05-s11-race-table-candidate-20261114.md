# E05-S11 — race-table candidate found before containment stop

Session `E05-S11-20261114T232832424Z`, November 14, 2026 (America/Chicago). The operator reached the Gnome menu and held it open. No unlock/naming patch or character mutation was enabled.

## Completed read-only observation

The corrected reader completed its configured scan to exclusive address `0x02000000`, with no reader error and one candidate matching all ten technical race/gender model-hash pairs and class masks:

| Finding | Observed value |
| --- | --- |
| Candidate race-table base | `0x004F3FE0` |
| Candidate Gnome class-mask address | `0x004F40CC` |
| Observed Gnome mask | `0x00007E41` |
| Proposed Gnome-only Monk-bit value | `0x00007E51` |

**CONFIRMED — client/protocol**, scoped to this runtime: the read-only reader observed the matching values at these addresses. **CONFIRMED — reference:** the pinned race definition supports the 64-byte record and mask offset 44; the source class mask excludes Monk. **INFERRED:** the matching table is the active menu eligibility table. Repeat/corroborating reads, cross-load placement, guard application and changed menu behavior remain unverified. No memory write was made and no Gnome Monk was submitted. Do not promote this observation to a successful unlock or a universally fixed address.

The operator then re-enabled Wi-Fi while the offline harness was active. The recorded stop reason was `A physical adapter is enabled; offline containment failed.` The guest was closed by error cleanup, not an established emulator crash. Preserve the overall **INVALID_OR_BLOCKED** result. All recorded restoration flags passed; a later read-only snapshot showed Wi-Fi Up and both physical adapters administratively enabled. Those states do not independently establish internet connectivity.

All **162 inventory references** passed size/SHA-256 checks: eight input, 58 invalid-run and 96 session references, including overlaps. The completed locator result remains usable as a separate scoped observation despite the later containment stop. Raw artifacts remain restricted outside Git.

| Restricted artifact | SHA-256 |
| --- | --- |
| Mask locator result | `d6007b13bfc0409fb88133a294d40dc0f64da640386849efdf30903348babe9f` |
| Session result | `5ab28bc0331a4856a2822b8aae9417fede2208343959ad17c74697dc5facb5f6` |

## Operator-directed change in test operation

**NIGHTHAVEN DECISION.** Stop further offline-host launches. Prepare a separate host-online, guest-contained TAP runner instead of removing the old harness's fail-closed check in place. Preserve earlier profiles/results. Packet-source clarity and guest egress containment are different controls: a TAP capture/filter can address the former, but cannot prove the latter.

The post-run read-only snapshot verifies the named TAP's identity, address `198.18.0.1/24`, disabled forwarding/DHCP and no TAP default route. Full host-online containment remains **UNKNOWN / NOT QUALIFIED**. Before launch, verify the actual DEV9 TAP path and any emulator fallback/interception paths, bridge/NAT/ICS/forwarding state, helper binding and firewall scope, DNS behavior and capture boundary with Wi-Fi enabled. Missing provider classes are not proof that NAT is absent. Specify permitted destinations, egress checks, stop conditions and restoration without toggling the host's uplinks. Do not silently enable broad guest internet access or redefine a capture filter as containment.

Next prepare a separately guarded Gnome-only Monk-bit candidate using the observed table fingerprint. Verify application in the later runtime and scope server validation to the same pairing before any save attempt. Retain valid-ID checks, the standard rollback and unchanged naming. A broader global race/class unlock follows one accepted creation/save/reload result. The operator's special-NPC research lead remains downstream of world compatibility tests. No subsequent run, commit or push is claimed here.

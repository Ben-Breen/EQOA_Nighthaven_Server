# E05-S15 — Human East/West mask candidate before world entry

Prepared November 15, 2026. **NIGHTHAVEN DECISION:** the operator requested Human East/West next, then world entry and compatibility testing. Preserve the successful S14 setup as rollback; do not require an exhaustive race/class sweep before investigating world loading. No live S15 acceptance is established by preparation.

## Offline evidence and provenance

The original disc's `SUPPORT.AUT` was unpacked offline into protected EFS storage under `E05-HUMAN-STATIC-20261115T172212476Z`. The tool interprets the disc's own `UTIL.REL` in a local process; no emulator boot, DNAS network exchange, ISO edit or database operation was performed. SUPPORT SNR1 SHA-256: `8940ab3962f6a6ab643d061b3504e28fc656451fa03c4d639a0e9681a0900cb5`. Original SUPPORT.AUT and UTIL.REL hashes match the prior static fingerprints. Module bytes remain outside Git.

The isolated research executable uses the public [offline unpacker](https://github.com/DabDavis/eqoa-rust-client-vanilla/blob/a76d8d27a1c3f51fca545d7eabaca9e5dc336091/crates/dnas/examples/unpack.rs), pinned to `a76d8d27a1c3f51fca545d7eabaca9e5dc336091` (AGPL-3.0-or-later), with a private portable Rust 1.91.1 compiler verified against official component checksums and an isolated dependency lockfile/cache. Executable SHA-256: `1e6a91f9cbcd7f8fdc267f3ab49d8ec7df3c95663e0672649d2ed750e2c6e118`. Source/provenance and build artifacts stay in private research tools; none of that client implementation is incorporated into the Nighthaven server, its runtime dependencies or the PNACH implementation. No system-wide compiler install or persistent PATH change.

**CONFIRMED — reference:** pinned [Human validation analysis](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/virace.cpp) identifies city/origin 1 as East and 2 as West. Original module exports independently locate `GetRace`, `IsValidRaceClassCityCombo` and its expansion wrapper. `GetRace`'s relocation addresses the race table at module offset `0x1102E0`; correlating that with the table independently observed in S11–S14 gives candidate module base `0x003E3D00`. Exact runtime code matching still requires the guarded patch and read-only verification; source addresses alone are not runtime proof.

## Narrow patch and control flow

| Candidate RAM address | Original instruction | Replacement | Dependency |
| --- | --- | --- | --- |
| `0x004A2FE0` | `0x24027E69`: `addiu v0, zero, 0x7E69` | `0x24027FFF`: `addiu v0, zero, 0x7FFF` | East's mask load is the delay slot of the branch at `0x004A2FDC` to shared test `0x004A2FE8`; retain that branch and delay-slot position |
| `0x004A2FE4` | `0x240276F7`: `addiu v0, zero, 0x76F7` | `0x24027FFF` | West's arm falls through to the same variable shift/low-bit test; retain the city dispatch and shared test |

`0x7FFF` is a positive immediate that exposes the native 15 class bits. No branch destination, register assignment, function return, race/class bound or expansion instruction is changed. The expansion wrapper and GetRace are included in the fingerprint. Invalid Human origins are rejected by private server validation; the client's existing behavior outside its supported UI origins is not repaired or relied upon.

S15 uses one combined candidate block: **216 halfword equality guards** covering the original ten-race fingerprint plus the relocated GetRace/validation/expansion window, followed by ten race-table mask writes and these two instruction writes. Combining the guards is necessary: appending original-table guards after S14's mask writes would prevent the Human block from matching. Any mismatch skips all twelve writes. Maximum skip count is 227, within the unsigned-byte E-code behavior verified in the pinned local PCSX2 `Patch.cpp`. Baseline bootstrap prefix is unchanged.

Candidate SHA-256: `27b832d36398bd8db9dbb6fb831b7106257648723f056b7ade55751959b88819`. Offline validation covers **936 interpreted function cases**, including original-mask behavior, every native pair/origin and invalid race/class bounds; **218 emitted-directive guard cases**, including every individual fingerprint mismatch and already-modified state. The interpreter explicitly handles ordinary delay slots and branch-likely annulment and fails on unknown instructions. Emitted writes reproduce the tested code exactly; expansion instructions remain byte-identical. These are offline results, not confirmed live Human menu behavior.

## Matching persistence and observation boundary

The separate S15 bundle admits all native race/class IDs with Human origins 0/1/2, retaining strict integer/ID/origin, level and gender checks. Standard/S13/S14 profiles remain unchanged. Newly nonstandard Human origins 1/2 use `frontiers-eeee1fcc-human-origins-s15-v1`. Transactions, authenticated account ownership, request-digest deduplication, complete-input readback and restricted snapshots remain. No schema/grant, naming, starting-location, authoritative-stat or world-state changes.

Seventy Python tests pass, including both Human origins/all classes/both genders through mocked save/readback/list serialization, preservation of older profiles, wrong-owner/profile rejection, and bounded read-only instruction verification. The read-only observer compares all 78 guarded instruction words, distinguishes original, completely patched and mismatched code, and reports the two mask loads without writing memory. Its helper/spec are pinned in the bundle. The existing 119 harness checks and focused containment/startup/cleanup checks pass. Actual service-only qualification must pass before guest launch.

## One focused run

Keep Wi-Fi unchanged; use the established TAP-contained harness, capture before Play, EULA if prompted and EQOA 2 profile. Capture both Human city class menus with F8. Create one **Eastern Human Paladin** and one **Western Human Shadowknight**, using unique manual 4–12-letter names; each class is absent from that city's original mask. Save each once and capture the refreshed lists. Two new characters fit after S14's five-entry baseline. Do not use Random Name, delete characters or confirm world entry. Close normally after the results or first stable error.

Acceptance requires both runtime mask loads at `0x24027FFF` with all other fingerprinted instructions unchanged; actual creation inputs corroborating race 0 with origin/class 1/2 and 2/3 respectively; committed input readback; unchanged prior rows; acknowledged refreshed lists; and screenshots corroborating the selected character labels. A different observed origin mapping is evidence to review, not permission to relabel the experiment. Record unavailable images or untested branches explicitly. A fresh-login repetition for each new name is not an automatic prerequisite after the existing nonstandard reload milestone.

Preserve raw evidence privately and the S14 candidate/bundle unchanged. Older frozen readers may reject S15 profiles: rollback must preserve new characters and use a compatible or explicitly reviewed standard-only reader, without automatic deletion. World entry and gameplay compatibility remain **UNKNOWN** and follow the separate [world-entry handoff](E09-world-entry-handoff.md) after this review. No commit or push is included.

## Actual no-guest service qualification

`E05-S15-20261115T172919326Z` finished **SERVICE_READINESS_VERIFIED_NO_GUEST**. All 66 input/session inventory references match size/SHA-256; no guest boot or application exchange, owned guard removed, all six restoration flags true and host uplinks unchanged. Qualification report SHA-256: `8233d25b88e885eb60af391af9e67f1ea12145394ff2cb12df19a33043c49949`. Static analysis manifest SHA-256: `d4dec8042480724612a166433af36a296a8c81ef9278c189b2ea74565a4043c5`. This clears startup handoff, not live Human acceptance. The requested guest test follows separately.

## Subsequent guest result

The [S15 review](../interpretations/e05-s15-human-origins-save-20261115.md) accepts both intended paths in `E05-S15-20261115T173241284Z`: complete runtime instruction fingerprint, East Paladin and West Shadowknight inputs, committed readbacks, unchanged prior rows, acknowledged lists growing 5 → 6 → 7 and selected-character screenshots. All 210 inventory references and final restoration flags pass. No class-menu screenshots were captured, so all-15 visual menu coverage remains unobserved; no extra menu-only or per-name reload run is required before world-entry preparation. World compatibility remains open.

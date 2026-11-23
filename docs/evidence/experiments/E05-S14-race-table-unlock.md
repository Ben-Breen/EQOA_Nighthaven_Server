# E05-S14 — all-ten-race table masks, focused nonstandard save

Prepared November 15, 2026. **NIGHTHAVEN DECISION:** after the [S13 Gnome save/list/reload milestone](../interpretations/e05-s13-gnome-save-reload-20261115.md), test a separate broader unlock candidate before investigating world entry. This is disposable lab compatibility research, not production ruleset implementation. No live S14 outcome is established by preparation.

## Exact scope

The private candidate preserves the baseline PNACH prefix, requires all 60 previously corroborated ten-race hash/mask halfwords to match, then sets the ten class-mask words to `0x7FFF`. Ten data writes replace S13's single Gnome write. Candidate SHA-256: `084f9e1d3798fc85953022643defb176e8873561efc5812a77d8ced0dfff9513`. Sixty-three offline simulations cover the original fingerprint, every single-halfword mismatch, an already-unlocked table and the earlier Gnome-only mask. Any mismatch skips all candidate writes. The baseline/S13 candidates remain preserved. Only the disposable emulator profile uses the new file; no ISO or source-card edit.

**CONFIRMED — reference:** the pinned [public client analysis](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/virace.cpp) describes separate Human city/origin 1 and 2 masks, in addition to the race table, and a subsequent expansion check. **UNKNOWN:** exact matching runtime instruction locations for those Human immediates in this lab. A decompilation address is not sufficient placement evidence. S14 does not patch them or change expansion handling. Thus this is an all-race **table-mask** candidate, not a claim of complete Human East/West or universal availability.

Private server validation matches that scope: native race IDs 0–9/class IDs 0–14; all pairs for non-Humans and Human origin 0; Human origins 1/2 retain their prior restrictions and invalid Human origins fail closed. Level/gender and invalid-ID bounds remain. Standard rows retain their original profile, prior nonstandard Gnome rows retain S13's profile, and other nonstandard rows use `frontiers-eeee1fcc-table-all15-s14-v1`. Transactions, verified account ownership, request-digest deduplication, complete-input readback and restricted before/after snapshots are retained. No new schema/grant, name policy, starting-stat/gameplay defaults or content import.

## Offline acceptance and run procedure

Four new test methods exercise all 150 native pairs in both genders through synthetic save/readback/reload, duplicate handling and list encoding; preserved Human East/West restrictions; invalid IDs/ownership/profile rejection; and complete versus partial table readback. The locator reports all ten observed masks and rejects an unexpected mixed table. Existing short-header corrections are inherited from the separately qualified S13R02 bundle. Offline cases are not live client acceptance.

The operator authorized and confirmed availability for one S14 run. First qualify actual services/cleanup without guest boot. Then launch the pinned S14 harness with Wi-Fi unchanged and the existing TAP containment, capture before Play, EULA if prompted, and EQOA 2 network profile. Inspect **Troll or Ogre**, take F8 of class availability, create **one Troll Bard or Ogre Bard** with a unique manually entered 4–12-letter name, and take F8 of the refreshed list or first stable error. Avoid Random Name; generation remains unsupported. Close normally before world entry. Review emitted IDs, commit/readback, list acknowledgement and images separately. A menu or one successful save does not prove every combination or world support. A per-character fresh-login run is not automatically mandatory; S13 already establishes a nonstandard reload path.

Rollback preserves the S13 launcher/candidate and protected rows; no automatic deletion of experimental characters. Frozen older adapters may reject S14 profiles, so an explicit compatible reader or reviewed standard-only view is required when rolling back. No commit/push is implied by preparation.

## World-entry handoff

After reviewing this bounded result, proceed to the [world-entry evidence handoff](E09-world-entry-handoff.md). Remaining universal-combination questions need not turn this into an exhaustive gameplay project before that investigation.

## Service qualification — November 15

`E05-S14-20261115T131203275Z` completed **SERVICE_READINESS_VERIFIED_NO_GUEST**: actual owned services/guard/capture startup and cleanup, no guest or application exchange, all six restoration flags true, guard removed and host uplinks unchanged. All **67 input/session inventory references** match size/SHA-256. Qualification SHA-256: `98d7cd130d5899074be3bf6ec5cd72c9c6ba62c7c84661c10db2ad9bba257c8d`. The final offline set passes 66 Python tests and 119 harness checks, plus focused host-online (9), socket ownership (4), shard startup (11), qualification-predicate (103) and DNS-transient (6) checks. One inherited cleanup test mock needed module-local scope; the actual guard/cleanup implementation was unchanged. Guest unlock/save acceptance remains pending.

## Subsequent guest result

The [S14 review](../interpretations/e05-s14-ogre-bard-save-20261115.md) accepts the ten-mask application and Ogre Bard save/list milestone in `E05-S14-20261115T131549226Z`: complete input readback, unchanged prior rows, acknowledged four-to-five-entry lists and selected Ogre Bard screenshot. All 180 inventory references and final restoration flags pass. Human East/West, universal pairing coverage and world entry remain open. Continue to the world-entry evidence handoff rather than requiring another unlock repetition.

# E09-W01 — first owned-character entry confirmation

Prepared November 15, 2026. **NIGHTHAVEN DECISION:** the operator authorized world loading/initialization/entry testing after S15. The first bounded experiment preserves the working bootstrap/login/list path, captures entry confirmation, and sends only a validated transport receipt. It does not yet implement the substantial world-initialization application message. A loading/wait state is a possible observation, not automatic failure of capture or proof of world entry.

## Static evidence and candidate request

**CONFIRMED — reference**, pinned public client analysis `e803a6abd9b038c758603dc0f236561906d5530b`:

- [`VIClient::SelectCharacter`](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L16131) writes opcode `0x002A` and five raw 32-bit words, then sends through the existing connection. [`VIMemStreamRaw`](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/vimemstream.h#L135) copies four raw bytes rather than packed integers.
- [`VIWndCharacterSelect::Option`](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viwndcharacterselect.cpp#L755) distinguishes moving the selected preview from confirming Play. Merely highlighting a row does not establish that entry was requested.

| Application offset | Bytes | Source-derived candidate interpretation |
| --- | --- | --- |
| 0 | 2 | Opcode `0x002A` |
| 2 | 4 | Character/server ID |
| 6 | 4 | Face |
| 10 | 4 | Hair style |
| 14 | 4 | Hair length |
| 18 | 4 | Hair color |

The private decoder tests an exact **22-byte**, little-endian candidate, requiring a positive lab ID that belongs to the acknowledged character list for the prior verified account. Field byte order, runtime body shape and interpretation remain **UNKNOWN — pending this captured client action**. Appearance values are recorded as raw unsigned words and compared with listed values; differences are not automatically invalid or persisted. Avoid customization during this first observation. No authoritative appearance/gameplay rules are inferred.

## What W01 sends and records

The separate `E09-Runner-W01` bundle retains the pinned S15 candidate, prepared source card, bootstrap/updater/account path and existing TAP containment. It adds no port, new conversation topology, world application payload or game asset. Wi-Fi/host uplinks remain unchanged. Protocol receipt operates only within the already established source/peer/master identity, with the prior TCP login/account linkage used by the lab; this is not proof of complete UDP credential security.

On a unique owned/listed `0x002A` with an acknowledged list and next reliable sequence, the helper writes restricted `entry-observation.json` and returns an ACK with **no application messages**. Exact repeats receive receipts without overwriting the observation. One preceding recognized ping may be new or already acknowledged. Wrong owner/context, malformed size, changed retransmission, sequence gap or a second distinct entry request is rejected without a success reply. Other unknown messages remain raw observations, not invented responses. The inherited 128-datagram bound is retained; do not leave an unsupported transition retrying indefinitely.

Character create/delete persistence callbacks are disabled in this runner. Character schema/list reads use the existing lab connection; no character/world database writes are added. After normal closure, `entry-after.json` compares the current account inventory with the saved listed inventory. A false comparison must be reviewed, not silently repaired. Prior characters and S15 inputs are preserved. No database migration, grant, backend selection, creation policy or naming change.

Raw requests/replies, TAP ETLs/pcapng, existing bootstrap/card trace, disposable card output, screenshots and restoration records stay in protected storage. Raw capture timestamps/boundaries remain authoritative; file metadata and helper event order aid correlation. The existing trace is not exhaustive world-resource or CPU instrumentation. Missing observations must remain unknown. The `world_initialization_sent` flag describes server behavior, not an independently observed client world state.

## Offline checks and run procedure

Seventy-nine Python tests pass, including nine entry-boundary tests: strict framing/identity, listed owner/context/sequence enforcement, receipt-only output, duplicate suppression, bundled pings, short master headers, altered repeats/second choices, appearance differences without writes, and capture failure without receipt/sequence advancement. The 119 harness checks and focused host-online/socket/shard/qualification/DNS checks also pass. Independent read-only review found no blocking entry-boundary defect; the operator's standard-character choice and inherited datagram limit remain explicit scope limits. Actual no-guest service qualification must pass before launch.

1. Start the qualified W01 launcher; retain capture before Play. Accept EULA if prompted, wait for READY, select Play → EQOA 2 and log in using the existing lab account.
2. Choose existing **Ellessar, Elf Rogue**, then confirm the character's **Play/entry** choice, not Customize. This is a client-created standard character, not a pre-provisioned replacement. The helper permits any owned listed ID, so the actual selected character must be recorded and reviewed if it differs.
3. Take F8 at the first stable loading/wait/error screen and close PCSX2 normally. Do not create/delete characters, change appearance, try multiple characters or wait indefinitely for a world reply W01 does not implement.
4. Review exact request bytes/sequence/owner, receipt and retries, any subsequent connection/message activity, screenshot state, inventory comparison, artifact hashes and restoration. Do not infer gameplay or world loading from a transport ACK or a progress label.

Scoped acceptance is a reproducible captured entry-confirmation request with independently corroborated fields and safe receipt/cleanup. It does not require the world to render in this first observation and does not complete E09. No automatic second run, commit or push follows preparation.

## What the next initialization candidate must establish

**CONFIRMED — reference:** [`Msg000D`](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L9753) parses substantial player/world, text, inventory/bank, abilities and subsystem state before loading resources, placing the player and enabling the game UI; it then sends `0x0014`. These are source leads requiring runtime corroboration. The client also has a new-connection event path; SelectCharacter itself does not prove that another listener/port is required.

Historical reference HEAD `95d0f33795732bad94a553bdd058c9430d8ea2ef` starts a server-initiated conversation on the same endpoint in `SessionManager.CreateMemoryDumpSession` (`SessionManager.cs:147`), then queues time, segmented `0x000D` state and other messages. Its identity generation, ordering, `0x0484` chunk size and two-second retries are historical behavior, not established compatibility requirements. `ServerMemoryDump.cs:88–180` explicitly contains uncertain/hard-coded content; do not copy that blob. The old movement-based readiness shortcut is not Nighthaven's readiness contract.

**UNKNOWN:** minimal accepted initialization fields/state, session handoff necessity, segmentation acceptance, required time/auxiliary messages, world ID/location, resource-transition success, initial entity state and readiness signal. Current creation rows do not supply a complete world-state contract. After W01 review, derive and test one minimal original initialization candidate, then verify loading, visible player, movement and save/reload in order. Nonstandard character/world compatibility follows the first standard-character baseline.

## Actual service qualification

`E09-W01-20261115T175747161Z` passed **SERVICE_READINESS_VERIFIED_NO_GUEST**. All 66 input/session inventory references match size/SHA-256; no guest boot/application exchange, all six restoration flags true, owned guard removed and host uplinks unchanged. Qualification report SHA-256: `301e3be6d38acc8ee5084b4d63f6921a4179095dbb7ded2279f9bbfe5626abfc`. This clears startup handoff only; the separately authorized guest run must establish actual entry-request behavior.

## Subsequent guest result

The [W01 review](../interpretations/e09-w01-entry-confirmation-20261115.md) accepts the request/receipt observation in `E09-W01-20261115T224413591Z`: exact22-byte `0x002A` for owned Ellessar, reliable sequence 1, transport-only receipt, then four keepalives. Screenshot shows Connecting / Entering Game World; W01 sent no initialization, so no world-load success or parser failure is inferred. Seven character rows remain unchanged, all 23 helper datagrams match TAP payloads, all 188 inventory references verify and final restoration passes. Field names/order still retain source attribution where equal values prevent independent semantic corroboration. Next derive the minimal initialization contract; do not repeat an unchanged W01 run.

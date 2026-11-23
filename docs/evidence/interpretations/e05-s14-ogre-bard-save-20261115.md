# E05-S14 — ten race masks applied; Ogre Bard saved and listed

Session `E05-S14-20261115T131549226Z`, reviewed November 15, 2026 (America/Chicago). This reviews the existing [S14 experiment](../experiments/E05-S14-race-table-unlock.md); no new guest run or database mutation was performed. Raw harness outcome remains `COLLECTED_PENDING_REVIEW`; the scoped findings below do not overwrite it.

## Accepted observations

**CONFIRMED — client/protocol**, limited to this patched Frontiers/PCSX2 lab environment:

- The read-only locator found the matching ten-race table at `0x004F3FE0`, with **all ten class-mask words `0x7FFF`** and no reader error. This verifies table writes, not inspection of every race's menu or every combination's behavior.
- Event 7 delivers the four previously saved characters; event 8 acknowledges list reliable sequence 3. The response body equals the independently serialized before-image inventory.
- Event 10 contains a `0x002B` creation submission with race/class IDs **9/5**. Independent decoding matches the complete committed-row snapshot, including creation JSON and input fields. The new row is tagged `frontiers-eeee1fcc-table-all15-s14-v1`; the four prior rows remain exactly unchanged.
- The transport receipt precedes the refreshed application reply. The latter contains a five-entry list, whose body equals serialization of the after-image inventory. Event 11 acknowledges reliable sequence 4.
- The saved screenshot `20261115072103` shows **Scarymoe** selected, an Ogre preview and **Level 1 / Bard**, with all four prior names retained. It corroborates the new pair and refreshed-list rendering.

The helper reports **11 receives, eight replies, zero rejected events**, `STOPPED`, closed sockets and no error. The guest ended by `NORMAL_OPERATOR_CLOSE`, without forced exit. No character-entry request or world loading was observed in the eleven recorded requests. No fresh-login reload of the newly created Ogre was performed; it is not inferred from the refreshed list or required as another repetition of S13's accepted nonstandard reload milestone.

**UNKNOWN / unchanged:** separate Human East/West immediate restrictions, universal class/menu/save coverage, expansion behavior beyond the unchanged checks, original-hardware compatibility, world initialization, starting locations/stats and nonstandard gameplay services. The successful Ogre Bard does not settle them. No global gameplay ruleset decision follows from this lab result.

## Evidence integrity and restoration

All **180 inventory references** passed size/SHA-256 checks: eight input, 66 run and 106 session references, including overlap. The sole screenshot was visually reviewed in restricted storage. No live SQL query was needed: comparisons use saved before/after readbacks, captured request/reply bodies and independent local decoding/serialization. Raw captures, screenshot, card output and account information remain protected outside Git; account identifiers and raw credentials are omitted from this report.

All six final restoration flags are true: guest stopped, INI fail-closed, DNS restored, owned listeners stopped, owned listener firewall rules removed and physical-adapter state restored. Final status also records shard shutdown, owned egress-guard removal, unchanged host uplinks, source-card preservation and unchanged ISO/patch inputs. External internet reachability was not separately probed.

| Restricted artifact | SHA-256 |
| --- | --- |
| Session result | `872d2b665d703afda0e424126f2e64dafb971a11aeb3dc9d054e6c295d61b16f` |
| Shard helper result | `69efeb9dfa148be13733a368d15ef0b74faa83e5fa3013d2b84a344a4b8c708d` |
| Ten-mask readback | `7d91109f856561f90b9d406a32cb8c14e436b7d0ad3d8d4e0df44acc58ca888f` |
| Creation after-image | `b0ee1fed16dc652fce3fa6e7b107aebbdd96059439586346bc6b193ab788b26b` |
| Selected Ogre Bard screenshot | `85da01bf5e4caa00013ced8c5d5da7bb90c297e742e188cd21e68d8764ed83ca` |

Raw bytes remain authoritative; decoded interpretations remain separately reviewable. This accepts the bounded table-mask/save/list milestone, not general reliability or world compatibility. No commit or push occurred.

## Next focused scope

Proceed to the [world-entry evidence boundary](../experiments/E09-world-entry-handoff.md): preserve the working login/list path, choose an existing client-created standard character, and capture the actual entry-confirmation request, its sequencing and subsequent transition. Use the reference `0x002A` selection and `0x000D` segmented initialization only as research leads until corroborated. Prepare the bounded observation/receipt behavior before the next run; do not send guessed world-success or character-state payloads. No additional unlock repetition or exhaustive race/class sweep is required before preparing that investigation.

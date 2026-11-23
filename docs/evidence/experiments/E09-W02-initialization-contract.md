# E09-W02 — initialization contract preparation

November 15, 2026. **Status: NOT LAUNCH-READY.** W01 established the owned entry request. No W02 guest run, candidate payload or successful initialization is claimed here. This records the subsequent static research so the next pass can implement a specific candidate instead of repeating W01.

**November 16 update:** a complete disposable candidate, separate decoder and transport integration now exist outside Git; see [W02 initialization preparation](E09-W02-initialization-preparation.md) for explicit hypotheses, exact byte consumption and passed offline checks. The earlier absence-of-candidate and NOT LAUNCH-READY statements describe November 15 only. MySQL/schema readiness and actual elevated no-guest service qualification/restoration have now passed. Next is one operator-driven candidate test, preserving the documented outer DNS stop/restore handling; the frozen inner launcher still requires production DNS Stopped. No W02 guest or world success is claimed.

## Source-derived wire order

**CONFIRMED — reference:** pinned public client analysis `e803a6abd9b038c758603dc0f236561906d5530b`, [Msg000D](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L9753), `vinetcharacter.cpp`, `vimemstream.h`, `vibankcontrol.cpp`, `cl_pre.h`, `viclientpart3834c.cpp` and `viclientpart4ec58.cpp`. These are parser facts, not a captured accepted initialization contract.

| Order | Required encoding/section |
| --- | --- |
| 1 | Opcode `0x000D`; one-byte world-source mode; length-prefixed world-path string |
| 2 | Player: signed-packed ID, name string, signed-packed class/race/level/experience/field `p2C`, raw byte `p30`, signed-packed `p34/p38/p40/p44/world`; three raw floats for position and three for orientation |
| 3 | Signed-packed text-set count; each set has a signed ID and four signed-ID/two-string records |
| 4 | Raw 32-bit `p2BB60`, raw 32-bit `p2BB0C`, raw 32-bit quest count, then quest-title strings |
| 5 | Inventory: signed-packed item count and raw 32-bit metadata, then item records |
| 6 | Bank: same item-list structure, signed-packed lots-pool count/records, signed-packed bids-pool count/records, one-byte flag |
| 7 | One-byte corpse flag and conditional corpse record |
| 8 | Signed-packed ability count and conditional records |
| 9 | Raw float movement speed; raw 32-bit crafting token |
| 10 | **Six fixed crafting slots**, each four raw 32-bit words: **96 bytes**, even with no crafting progress |
| 11 | Raw 32-bit mastery token; four signed-packed mastery fields (`x0C/x10/x14/x08`); raw float speed; **29 signed-packed stat values and seven signed-packed bonuses** |

String encoding is raw 32-bit length plus bytes for narrow strings. Signed-packed fields use the client's zigzag/7-bit stream methods. An empty bank pool uses one signed-packed zero count, not a raw four-byte count. Zero collection counts skip the corresponding records syntactically; they do not remove fixed metadata/slot/stat sections.

## Defaults versus experimental choices

- **CONFIRMED — reference:** inventory Clear sets count and metadata to zero. Client construction sets `p2BB60 = 0`, `p2BB0C = 0xFFFFFFFF`, quest count zero. These are concrete source defaults, not interchangeable zero padding.
- **CONFIRMED — reference:** mastery construction resets 29 stats and seven bonuses to zero, token to zero and speed to `8.833333`. It does not establish defaults for all four mastery integers.
- **UNKNOWN:** original/default values for the six fixed crafting records and remaining mastery integers. Their readers store fields without semantic validation before the world-load gate. Explicit neutral values could therefore be a **NIGHTHAVEN DECISION — experimental lab hypothesis**, but must not be described as original defaults or as a verified gameplay state.
- Player identity/name/class/race/level can use the owned persisted character. Creation allocation points are not authoritative world stats. Debt, training/caps, progression and breath still need explicit field interpretation/test-state choices; do not silently derive them from creation allocations. The operator has now specified the initial currency policy below; its encoding and persistence/readback still require validation.
- The operator has selected Ellessar's starting location below. A [November 16 reference-data check](../interpretations/e09-elf-rogue-spawn-candidate-20261116.md) identifies world `0`, position `(18216.6, 75.5557, 7294.82)` and facing float `-2.91637` as a **CONFIRMED — reference** candidate. Client mapping, safe ground placement and orientation still require validation. This narrow technical lookup does not authorize importing a historical spawn/content database or copying an initialization blob.

## Operator-specified spawn and currency policy

**NIGHTHAVEN DECISION — November 15:** Ellessar is an Elf Rogue and should initially spawn at **Tethelin's Rogue guild**. This is the intended first-load destination, not evidence of exact coordinates, elevation, facing or world index. Verify a point at that location before encoding the live W02 candidate; do not substitute an arbitrary origin or another city's spawn. This requirement does not require importing guild NPCs, dialogue or a historical spawn database.

**External historical reference lead — November 15:** a [2010 Tethelin Elf Rogue walkthrough](https://eqoa.forumotion.com/t90-rogue) and the [community guide](https://jadiction.com/en/eqoa/guides/1-20/tethelin/rogue) identify Eterin Nitegazer as the level-one contact. These corroborate the starting-area research lead, not the exact character spawn transform. The inspected pages do not establish numeric world coordinates/elevation/facing. A trainer/map marker is not automatically the original player spawn, and map-link display coordinates must not be assumed to equal client world units. No quest text, NPC dataset or map assets were imported. Nonstandard pairings still need an explicit future spawn/services policy; no rule for them is selected by this reference check.

**NIGHTHAVEN DECISION — November 15:** newly created characters start with **zero carried Tunar and zero banked Tunar**. Initialize those balances once as character state. Subsequent initialization/login responses must load the character's stored carried and banked balances, including earned currency and deposits/withdrawals; never reset them merely because a session reconnects or a world loads. Carry and bank are distinct balances. Missing/uninitialized persistence is not automatically a stored zero, and a duplicate creation request must not reset an existing balance. Exact fields, limits, encoding and durable readback remain to be implemented/verified; this policy is not a claim about historical starting currency.

## Transport and observable gates

**CONFIRMED — reference:** the client dispatches reliable `0x000D` on its current connection without an explicit requirement for another connection event. A current-master response at server reliable sequence **4** after list sequence 3 is a bounded candidate, not yet runtime-confirmed. The current W01 engine rejects acknowledgments above its list reliable bound; a candidate must explicitly support acknowledgment 4 and duplicate-safe response handling. Persistent character ID and transport source/self identity remain separate.

Mode **0** selects the original-disc path from the client world table and normal streaming. Nonzero mode selects the supplied path and bypasses normal EnterWorld streaming, so it must not be used as a shortcut to claim world loading. The [November 16 coordinate check](../interpretations/e09-coordinate-conventions-20261116.md) corroborates world `0` as Tunaria in the supplied original module and traces the public analysis's X/Z-horizontal, Y-up and HPR-in-radians conventions. The reference-derived Elf Rogue transform is now an explicit candidate; live collision-safe placement, complete initialization acceptance and resource prerequisites remain unverified.

Only a successful complete parse proceeds to resource/model/world loading and eventual `0x0014` readiness. Short/malformed streams invoke reset/disconnect behavior. An empty/short `0x000D` would test failure, not establish a minimal accepted world. Source does not demonstrate an unconditional prior time-message prerequisite. New-session handoff, segmentation, auxiliary-message necessity and readiness acceptance remain runtime unknowns.

## Before a live W02 handoff

1. Specify every field and its source/default or explicit synthetic lab choice, including a valid test world/location. Keep unresolved semantics labeled.
2. Independently encode and decode the complete candidate with exact consumed length, fixed-section and truncation checks. Stay within the established unsegmented bound or establish segmentation separately.
3. Integrate owned-entry linkage, response acknowledgment/retry handling and capture of subsequent readiness/options messages without inventing domain success or database writes.
4. Instrument separate parse-completion, resource-load and readiness outcomes, then qualify the actual startup/cleanup path before handing off the run.

No additional unchanged W01 capture is required. This preparation changed no application code, client media, memory card, database or network configuration. Raw evidence remains protected; no commit or push is included.

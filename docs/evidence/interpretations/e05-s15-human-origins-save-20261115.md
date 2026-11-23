# E05-S15 — East Paladin and West Shadowknight saved and listed

Session `E05-S15-20261115T173241284Z`, reviewed November 15, 2026 (America/Chicago). The existing [S15 run](../experiments/E05-S15-human-east-west.md) satisfies the scoped Human-origin patch/save/list milestone. The original harness outcome remains `COLLECTED_PENDING_REVIEW`; this interpretation does not overwrite raw evidence or claim world compatibility.

## Runtime patch and target creations

**CONFIRMED — client/protocol**, restricted to this patched Frontiers/PCSX2 lab configuration:

- All ten race-table masks read back as `0x7FFF`, with no locator error.
- The Human instruction report is **`PATCH_VERIFIED`**, with no mismatch addresses. Both `0x004A2FE0` and `0x004A2FE4` contain **`0x24027FFF`**. The complete 312-byte window matches the candidate: the other 76 instruction words, including dispatch, branches, delay-slot placement, bounds and expansion wrapper, remain unchanged. Independently hashing the pinned patched-word specification reproduces the report's window SHA-256, `e7f14d88a716bf029e60af6021c8d71e7e2bf4b54e073c8074528405ddc4554a`. The stronger whole-window match establishes preservation; an instruction count alone would not.

| Action | Wire fields | Persistence and client evidence |
| --- | --- | --- |
| Initial character list | Five existing entries, server reliable sequence 3 | Exact before-image list body; client acknowledgment at event 8 |
| Eragon, Eastern Human Paladin | Creation event 11: race **0**, origin/variant **1**, class **2** | Complete decoded input matches committed readback; six-entry refreshed list, reliable sequence 4, acknowledged at event 12; screenshot `20261115113747` shows Eragon selected as Level 1 Paladin with a Human preview |
| Bluebeard, Western Human Shadowknight | Creation event 15: race **0**, origin/variant **2**, class **3** | Complete decoded input matches committed readback; seven-entry refreshed list, reliable sequence 5, acknowledged at event 16; screenshot `20261115113903` shows Bluebeard selected as Level 1 Shadowknight with a Human preview |

Both new rows carry `frontiers-eeee1fcc-human-origins-s15-v1`. The account linked by the saved successful lab login matches every listed row. The five prior rows are exactly unchanged after the first creation; all six prior rows are exactly unchanged after the second. The second before-image equals the first after-image. Each returned `0x002C` body equals independent serialization of the corresponding five-, six- or seven-entry snapshot. Transport receipts precede the post-readback application replies.

**CONFIRMED — reference:** the pinned source mapping identifies origin 1 as East and 2 as West, and the respective original masks exclude these target classes. The submitted values and selected-character screenshots corroborate the two intended paths. No class-menu screenshots were saved: visual/selectability coverage of **all 15 classes in each Human city** remains unobserved. That missing coverage does not invalidate the two demonstrated paths or require an extra menu-only run before world-entry preparation.

The helper records **16 receives, 13 replies, zero rejected events**, `STOPPED`, closed sockets and no error. The guest closed normally at the operator's request, with no forced exit. The captured requests contain no character-entry confirmation or world transition. Fresh-login reload of these two individual names is not established by same-session listing and is not required as another repetition of the prior accepted reload milestone.

## Evidence and restoration

All **210 inventory references** passed size/SHA-256 checks: eight input, 81 run and 121 session references, including overlap. Both saved screenshots were visually reviewed. Independent offline decoding verifies the complete creation inputs, stored-row/profile/ownership expectations, list bodies and client acknowledgments. No new SQL query, database mutation, guest run or runtime-code change was performed during this review.

All six final restoration flags are true: guest stopped, INI fail-closed, DNS restored, owned listeners stopped, owned listener firewall rules removed and physical-adapter state restored. Final status also records owned egress-guard removal, unchanged host uplinks, source-card preservation and unchanged ISO/patch inputs. Internet reachability was not separately probed. Raw captures, cards, screenshots and account/credential material remain protected outside Git; raw bytes remain authoritative over decoded interpretations.

| Restricted artifact | SHA-256 |
| --- | --- |
| Session result | `cbaefe7875e6d22eb87a68c1956d6c5a0741437bae914e2b06d7b83a0ad69848` |
| Shard result | `651d7d8da0029cfb16a1e4e171a9b60ec443e99fa9de1f3d106e97eb1b721a6a` |
| Table/Human instruction readback report | `8119275a62e74b8ffd4e1b3aaa54294b8afd0816977a07200d77bb8b6b7953d6` |
| East creation after-image | `77953da4dfe554693568b111655df57260e39ad44501274be6a46d29bdb7bf43` |
| West creation after-image | `920a1758855e4fcfe65e70845a011f5d60be68baf8136691a3afe7d8ce64246d` |
| Selected East Paladin screenshot | `4e0ce5bb90b2876000edf294f4e4ed2ec57cd73d1534a7802be8f907b98df249` |
| Selected West Shadowknight screenshot | `25502e6aaf8ddaec4be349dbec29305d05992e75087c12a27bf91466987529c5` |

## Next scope and limits

Proceed to the [world-entry evidence boundary](../experiments/E09-world-entry-handoff.md). Preserve the working S15 path and use an existing client-created standard character for the first actual entry-confirmation capture; do not replace it with a pre-provisioned row. Establish message identity, ownership, reliability and transition ordering before constructing any initialization response. `0x002A` and segmented `0x000D` remain reference research leads, not permission to fabricate world state.

**UNKNOWN:** the minimal accepted world initialization, starting location/authoritative state, entity replication, movement, nonstandard world services and general gameplay compatibility. The scoped Human test is complete; no exhaustive pairing sweep or additional Human reload is required before preparing world entry. No server implementation gate, database-backend decision or Classic/Regular/Chaos gameplay rule changed. Nothing was committed or pushed.

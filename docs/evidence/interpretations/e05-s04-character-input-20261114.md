# E05-S04 — character UI and creation submission verified

Session `E05-S04-20261114T151458229Z`, November 14, 2026 local time. The separately pinned S04 correction retained the acknowledged master conversation when its predecessor closed. The helper then sent the empty character-list candidate. The saved screenshot confirms an empty **Character Selection** window with Create Character entries. The operator reached creation, chose **Gnome Necromancer** and reported failure to save.

**CONFIRMED — client/protocol**, scoped to this lab client. The probe captured a 76-byte datagram carrying reliable sequence three, opcode `0x002B`, and a 52-byte application payload including the opcode. The following 118 recorded creation submissions all contain the same application payload and reliable sequence; their datagram framing varies. These are repeat transmissions of one input, not evidence of 118 separate characters.

| Application payload offset | Observed value / reference interpretation |
| --- | --- |
| 0–1 | Little-endian opcode `0x002B` |
| 2–5 | Little-endian name byte length, nine; submitted name remains restricted |
| 6–14 | Name bytes |
| 15–23 | Nine signed packed values: `1, 3, 11, 0, 3, 3, 3, 1, 0` |
| 24–51 | Seven little-endian signed 32-bit values: `0, 20, 0, 0, 0, 0, 0` |

**CONFIRMED — reference.** `ClientCreateCharacter.cs` at historical revision `95d0f33795732bad94a553bdd058c9430d8ea2ef` labels the nine packed fields level, race, class, gender, hair color, hair length, hair style, face and HumanType. It labels the seven integers strength, stamina, agility, dexterity, wisdom, intelligence and charisma point allocations. The capture is fully consumed by that layout. The race/class values `3/11` agree with the operator's Gnome Necromancer choice and the reference enums. Meaning of the final variant field, unobserved values and broader client limits remain unverified.

## Why save did not complete

S04 deliberately captured prospective creation messages without sending an application success reply or writing characters. It also did not acknowledge the captured creation reliable message. Repeated submissions exhausted the helper's 128-datagram budget. On receive 129 it failed with `Datagram budget exceeded`; the harness detected the child exit and closed the guest. Its result is **INVALID_OR_BLOCKED**, not a fully successful experiment. The separately observed UI and request milestones remain valid.

The helper reports 129 receives, 128 recorded events and eight replies. There are 118 recorded creation events. No character row was inserted; a read-only database check found the lab character table empty. The next responder must acknowledge received reliable messages on their own conversation and deduplicate application persistence. Raising the receive limit alone is not the correction.

## Preservation and provenance

All 402 references across input, invalid-run and session inventories passed size/SHA-256 checks. All main restoration flags and UDP socket/firewall cleanup passed. The source-card, ISO and patch preservation flags passed. Raw capture ETLs remained intact. Because failure skipped the normal conversion step, separate offline conversions were placed in restricted `E05-S04-REVIEW-20261114`; the original inventories were not rewritten.

| Restricted artifact | SHA-256 |
| --- | --- |
| First original ETL | `c35367b8fa93df6070d5e0617333e26cea832bbe35ac50168acdfadcdf07222c` |
| First derived pcapng | `808faaae2289da5c8cd955634ad1c4a12cde0b40fd1fbbe2b471fda06828ae1b` |
| Empty character-screen screenshot | `58b03c9c0cc9fc9283c271850cbc6de35b86066fa779e376055490faff9c4753` |
| UDP helper result | `a401de4361ccbcea581183c2ec26771d7f9eef4b515564ec00d7fa41e4c5a32a` |
| Session result | `de1d69ed4edb99a625a4f54daabcdcb3ee9482795863e7fbc619fb18a91f53cd` |

Raw names, request bytes, screenshots and card data remain outside Git. A bounded offline creation decoder passed four tests covering the observed shape, truncation, malformed inputs and digest stability. No gameplay or character-success response was added during this review.

## Next persistence gate

The local lab account already has SELECT/INSERT on `characters`. The inspected table stores ownership/name/domain labels and revision/timestamps, but not the captured appearance/stat choices. The [proposed lab migration](../../../tools/DatabaseLab/mysql/extend_lab_character_creation.sql) adds those inputs plus profile, digest and decoded JSON; it is not executed. It requires a schema-owner connection, not broader runtime grants. Backend selection for the production server remains provisional.

After migration, verify transactional insert/readback and duplicate handling, then establish the client-accepted refreshed character list. Rendering data such as model/equipment IDs are not present in this creation request and must not be silently invented or copied from historical content. Saving a row alone does not establish successful client-side creation or selection.

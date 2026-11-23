# E05-S08 — one owned character deletion

Prepared and run November 14, 2026. The operator authorized deletion before the separate nonstandard-creation test. The [result review](../interpretations/e05-s08-character-deletion-20261114.md) records the observed outcome; this run card distinguishes the preparation from that evidence.

## Candidate and controls

**CONFIRMED — reference.** Pinned public client analysis at `e803a6abd9b038c758603dc0f236561906d5530b`, [VIClient::DeleteCharacter / SendOpSigned](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp), sends opcode 45 and the selected record's server ID, then removes the local entry. The read-only historical handler also reads an encoded ID and sends a refreshed list after deletion. Those implementations inform the independent candidate; neither establishes runtime acceptance. Local removal alone cannot prove a server-side delete.

**NIGHTHAVEN DECISION.** This disposable lab test uses physical row deletion, not a production deletion policy. The operator ran [the table-scoped grant](../../../tools/DatabaseLab/mysql/enable_lab_character_deletion.sql) using their schema-owner connection. Runtime uses only the saved lab login; no root connection, schema change or automatic privilege change is included.

The independent private S08 candidate requires the authenticated account's three-character baseline and an owned listed target. It acknowledges the reliable request before attempting SQL, records a restricted before-image, and permits one deletion. The DELETE predicate includes account, character ID, creation digest and revision, with an enabled-account check and one-row limit. Independent readback must show the selected row absent and every surviving projected row unchanged before sending the refreshed list. Lost/uncertain outcomes stop without a blind retry. Before/after images remain outside Git.

Creation is capture-only in S08. Nonstandard combinations and world entry are excluded. The existing containment, capture-before-Play, disposable working card and normal restoration procedure remain unchanged. Original cards, ISO, PNACH, S07 and source repositories are preserved.

## Readiness and instructions

Forty-two offline tests pass, including owner checks, malformed IDs, ACK/write ordering, duplicate requests, one-deletion budget, unchanged survivors, failed evidence writes and uncertain commits. All 119 mocked harness checks, package/hash checks and read-only database/DELETE-grant checks pass. These are readiness controls, not live duplicate/recovery certification.

| Private component | SHA-256 |
| --- | --- |
| Operator launcher | `fe6301ec76eae5972ff8fab3f4755e77aa4264285994df162ac398fff5bb6069` |
| Entry point | `fd837a4562025b390cb74c3f7b2adfb28082420ff8ed0e5c1147bf27a728f450` |
| Manifest | `5d5426d28637b98506465456ce386bee06d3aac405cce3e3b274bbf0cac35fff` |

Log in, capture the initial three-character screen, select Delete Character, choose one disposable character, capture the confirmation before accepting and capture the resulting list. Close normally after one deletion or the first stable error. No automatic second run. A later guest start is required to observe persistent absence in the client; do not mark that observation complete from same-session rendering or database readback alone.

# E09 — next world-entry evidence boundary

Prepared November 15, 2026, after scoped client-driven creation, persistence, listing and nonstandard Gnome reload. This is a focused research handoff, not an implemented world service or permission to send guessed world payloads.

## First operation to establish

**CONFIRMED — reference:** historical HEAD `95d0f33795732bad94a553bdd058c9430d8ea2ef`, `ReturnHome/EQOAProto-C-Sharp/Server/Opcodes/OpcodeOperations.cs`, routes `SELECTED_CHAR` (`0x002A`) to `ClientProcessCharacterChanges.ProcessCharacterChanges`. That handler reads five integers named character/server ID, face, hairstyle, hair length and hair color, acquires a character, then calls `SessionManager.CreateMemoryDumpSession`. This establishes reference behavior, not the client's required wire format, connection topology or message order. It must not be copied wholesale into the lab.

The reference `ServerMemoryDump.cs` creates a segmented reliable `0x000D` message containing a character dump and other state collections. Its existence does not establish that an empty, truncated or fabricated dump will be accepted. Exact minimal contents, segmentation, world/entity initialization and readiness signals remain **UNKNOWN** for the lab. Current character-creation rows are not yet complete world-state records.

## Small next experiment after S14 and S15 review

1. Preserve the working bootstrap/account/list path. Start with an existing **client-created standard character** to separate world-entry unknowns from nonstandard starting-state policy; do not pre-provision a substitute character. This does not forbid later nonstandard world testing.
2. Prepare a bounded capture path for the actual character-entry selection request, linked to the authenticated account and listed owned ID. Distinguish selecting a row for preview from confirming entry. Retain raw bytes, reliable sequence, framing and any connection/session changes. Do not send world success from an unverified parse.
3. Corroborate the request against the pinned public client analysis and reference handler. Only after proving message identity/sequence may a scoped transport receipt be tested. No guessed application reply, spawn location or world/entity state is justified by an open socket alone.
4. Record the next requested message/resource or stable wait, then derive one minimal response contract from source and captured behavior. Implement/test only that contract in a subsequent disposable candidate. Stop before broad combat, NPC, inventory or progression work.

Acceptance for the eventual first world candidate is explicit: the owned created character is selected, required initialization is acknowledged, one intended test location loads, and one player entity appears without an unresolved transition error. Movement and position save/reload are separate subsequent milestones. Authoritative stats, experience/levels/mastery, currency, starting locations and nonstandard trainers/content require their own evidence; do not infer them from creation-allocation fields or import historical content.

No new guest run, listener, database change or world payload was implemented as part of writing this handoff. The subsequent [S15 result](../interpretations/e05-s15-human-origins-save-20261115.md) verifies the Human mask instructions and both target creation/save/list paths. Untested pairings, full visual menu coverage and world behavior remain recorded, rather than becoming arbitrary prerequisites for beginning world-entry research.

## W01 milestone now reviewed

The [W01 result](../interpretations/e09-w01-entry-confirmation-20261115.md) establishes the actual owned-character entry-confirmation request and receipt, followed by a Connecting / Entering Game World wait with keepalives. Initialization was not sent, and world loading remains open. The next task is to derive a reviewable minimal original `0x000D` parser/serializer contract with explicit missing world-state values and offline fixtures. Another unchanged selection/listener test is not the next milestone; session handoff, segmentation, resource loading and readiness remain hypotheses to test with that candidate.

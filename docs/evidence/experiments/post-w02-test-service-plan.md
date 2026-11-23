# After W02: testing-server identity, news and database separation

November 16, 2026. **PLANNED — gated on successful W02 review.** No advertisement, news response, database or frozen W02 package was changed by recording this plan. No reset SQL was executed or generated.

November 21 follow-up. The current target uses **Grease-Monkey** with an ordinary ASCII hyphen and retains **Grease Monkey** as the explicit fallback. Use the [multi-world architecture](../../multi-world-architecture.md) and [roadmap](../../roadmap.md) for current naming, topology and lab sequencing. This document preserves the November 16 single-entry test plan and the proposed news cleanup and database-reset procedure.

## Testing-server identity and news

**NIGHTHAVEN DECISION — revised operator preference:** advertise the testing server as **Grease Monkey**, using ordinary ASCII letters and a space. This replaces the initial Grease-Monkey preference and removes the need for a hyphen/dash compatibility experiment. It does not establish that the client rejects ASCII hyphen-minus (U+002D) or any Unicode dash. This is a display name, not a database name, endpoint change, new shard identity or an architecture rename.

**CONFIRMED — reference, current independent lab code:** `E09-Runner-W02/shard_codec.py` emits the existing `Nighthaven` display name with a 32-bit character count and UTF-16LE bytes. Grease Monkey contains 13 ASCII characters and encodes to 26 UTF-16LE bytes. The current serialization can represent that candidate; this is not proof of client display or selection, which remain **UNKNOWN** until observed. ASCII-only display text still uses the existing UTF-16LE wire representation. A concern about Unicode dash substitution is not evidence of a client punctuation restriction.

**NIGHTHAVEN DECISION:** clean the visible server-news text shown before server selection. The current `E01-Listener.ps1` catalog supplies literal `<html><body><p>Welcome to Nighthaven Laboratory.</p></body></html>` markup. This is **CONFIRMED — reference** about the lab response; the exact client's supported markup behavior remains **UNKNOWN**. The operator reports visible tags, motivating the correction rather than a general HTML-parser implementation.

Prepare a subsequent disposable candidate with an unformatted ASCII message such as `Welcome to Grease Monkey, the Nighthaven testing server.` plus CRLF. Preserve the existing news request route `/patch/web/eqoa/motd/news.html` and HTTP status/framing; recompute Content-Length and response hashes from the actual bytes. Initially preserve Content-Type to isolate the body change. A `.html` request path does not require embedding literal tags in the experimental response. This is a candidate, not an already validated response. Do not change the separate updater manifest, Changes.txt or working world-entry behavior as part of cosmetic cleanup.

After W02 is reviewed as successful for its stated world/placement scope, one follow-up candidate may check both UI requirements without repeating unchanged world research. Record the news screen and server-list label separately, verify selecting the renamed entry still reaches the same owned-character flow, and retain the known-good package as rollback. Keep transport server ID, endpoints and ports unchanged unless separate evidence justifies changing them. Do not add a second advertised server merely to test a label.

## Deployment database intent

**NIGHTHAVEN DECISION — operator direction:** Alpha, Beta and Live will use a dedicated **MySQL** database separate from `nighthaven_test`. This updates the earlier provisional backend discussion for the intended deployment target; it is an operator/engineering choice, not an EQOA protocol requirement. Keep vendor SQL and connections behind the persistence boundary; do not build parallel adapters merely for portability.

The final non-test schema name remains **OPEN**, with `nighthaven_live` and `nighthaven_prod` proposed. Exact mappings between Alpha/Beta/Live, database instances and machines remain unspecified; “dedicated database” does not establish that each stage requires a dedicated physical server. Use explicit environment configuration and separate credentials/least-privilege access so the lab cannot accidentally target non-test data. Do not reuse lab credentials or introduce production secrets into Git. No production schema, migration, adapter, account or server deployment is created by this plan.

## Reset before Grease Monkey opens for testing

**NIGHTHAVEN DECISION:** reset `nighthaven_test` as part of bringing the named testing server online. This is a planned controlled reset, not an automatic startup action and not an immediate instruction to erase the current lab accounts/characters. Current W02 depends on existing Ellessar, so preserve that state through W02 and its review.

Before execution:

1. Define the reset scope explicitly: data-only versus schema recreation; tables/sequences, account availability and required configuration. Do not assume preserving schema means preserving rows, or infer which accounts the operator wants retained.
2. Preserve needed evidence outside Git and take a restorable, restricted backup/export of disposable test data. Record the pre-reset counts and selected connection/schema identity. Keep credentials and personal information out of publishable reports.
3. Prepare and review a script constrained to the exact local/testing endpoint and `nighthaven_test`; exclude `nighthaven_live`, `nighthaven_prod` and any other non-test schema. Stop active test services and verify no writers before reset. Do not grant destructive privileges to the runtime lab account merely to perform maintenance.
4. Obtain execution approval for the concrete reset scope/script before the destructive step. This plan selects the future outcome, not the unresolved deletion details or its timing during the current W02 work.
5. Verify the empty/expected state and migration/schema version, create any required fresh accounts through the intended client-driven flow, and record readback. Start Grease Monkey only after those checks. Do not copy historical/sample game content or pre-provision a character as a substitute for the full character-creation baseline.

## Completion evidence

- [ ] W02 results reviewed, including the actual initialization/readiness and visual world/ground/camera observations.
- [ ] Grease Monkey displayed and selectable, with no endpoint or transport identity change.
- [ ] News screenshot shows the intended text without literal tags; actual response bytes/length/hash retained.
- [ ] Separate MySQL deployment configuration and final schema name selected when that deployment work begins; no test connection can silently resolve to non-test data.
- [ ] Approved `nighthaven_test` reset completed with backup/recovery evidence, before/after counts and schema checks; current evidence preserved.

These checkboxes record the November 16 planning state. Current experiment results are tracked in [Pass #5 status](../../pass5-status.md).

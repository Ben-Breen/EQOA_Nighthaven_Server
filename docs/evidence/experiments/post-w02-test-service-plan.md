# After W02: testing-server identity, news and database separation

November 16, 2026. **PLANNED — gated on successful W02 review.** No advertisement, news response, database or frozen W02 package was changed by recording this plan. No reset SQL was executed or generated.

November 21 follow-up. The current target uses **Grease-Monkey** with an ordinary ASCII hyphen and retains **Grease Monkey** as the explicit fallback. Use the [multi-world architecture](../../multi-world-architecture.md) and [roadmap](../../roadmap.md) for current naming, topology and lab sequencing. This document preserves the November 16 single-entry test plan and the proposed news cleanup and database-reset procedure.

November 23 W15 comparison. Run **Grease Monkey** first, then **Grease-Monkey** with U+002D. Keep the same single directory row, world identity, endpoints, ports, login and character-list behavior. Offline validation confirms the two advertisement bodies differ by exactly one byte before packet checksums. In each run, capture the displayed name and status at Server Selection, select that row, and capture Character Selection with the existing list. The two-reply and visual comparison remains open until checked against each run's TAP. News verification is already recorded in [W10](../interpretations/e09-w10-news-and-bulk-rendering-20261121.md).

Both W15 trials passed on the isolated Frontiers/PCSX2 profile. The names **Grease Monkey** and **Grease-Monkey** displayed as Recommended, and each selection reached the seven-entry Character Selection screen. The hyphen trial used ASCII U+002D. The exact advertisements and acknowledged character lists were verified against TAP. In each run all 13 shard datagrams and 166 manifest references verified, the emulator closed normally, and restoration passed.

The follow-up will advertise **Nighthaven** and **Grease-Monkey** together. Use distinct lab world IDs and TAP endpoints, then verify that each selection reaches its own endpoint and shows its expected character list. This is a directory and routing test; production deployment and database isolation require separate verification.

W16 advertises both worlds in each boot. The directory is UDP/10070, Nighthaven is UDP/10071 with ID `0x4E48` and an empty in-memory list, and Grease-Monkey is UDP/10072 with ID `0x474D` and the read-only test character list. All sockets are TAP-only. The production schema is outside the lab. Select Nighthaven in the first boot and Grease-Monkey in the second. Take F8 at Server Selection with both rows and again at Character Selection. Verify each selected listener and acknowledged list against TAP. Offline checks decoded both rows and exercised both selected-world handshakes, including a mismatched endpoint ID rejection.

W16 Nighthaven leg `E09-W16-20261123T065555168Z` displayed both rows. Selecting Nighthaven reached the empty fixture list on UDP/10071, and the client acknowledged it. All 13 shard datagrams matched TAP, all 166 manifest references passed, and cleanup and Technitium restoration passed. The Grease-Monkey leg is separate.

**NIGHTHAVEN DECISION.** Prefer Nighthaven first and Grease-Monkey second in Server Selection. W16 advertised Nighthaven first in the packet, while the client displayed Grease-Monkey first and Nighthaven second. W16 shows that packet row order alone is insufficient. The client sort rule remains open. Keep this a presentation preference independent of routing validation.

The first Grease-Monkey launch stopped before guest boot when a temporary file disappeared from the isolated DNS zone directory during audit. Cleanup restored Technitium. The retry package handles the exact transient zone filename and still validates its parent directory and required zone files. Eight mocked DNS regression checks passed.

**CONFIRMED — client/protocol, scoped Frontiers/PCSX2.** W16 retry `E09-W16-20261123T070757143Z` displayed both worlds, selected Grease-Monkey on UDP/10072 and showed seven test characters, then selected Nighthaven on UDP/10071 and showed the empty fixture list in the same boot. Both character lists were acknowledged. The three screenshots show the two-row directory with Grease-Monkey highlighted, the populated list and the empty list. All 32 shard datagrams matched TAP and all 206 manifest references verified. The emulator closed normally and all six restoration flags passed. Production schema access, enforceable database isolation and display sort control are separate results.

| W16 retry artifact | SHA-256 |
| --- | --- |
| TAP capture | `4f963c37a28ba9ac7ae83f52570aca89b8f14fa555ace7bed16d81b8b11f72c8` |
| Two-row directory screenshot | `56cd6ad294669d1a09a1e175b8b6d48717f1bee67344ddce3139dd748411ed24` |
| Grease-Monkey character list | `207412aae34214a2fc93b454b74cfce419dcf4a9d0966ad21556e4fac4851f29` |
| Nighthaven empty fixture list | `a36d4886315440c34338ad59a7fdea5a8e067f7115402ac2a88220731432e267` |

December 7 integrity recheck verified the recorded TAP capture and screenshot hashes, both roster acknowledgements, and all six recorded restoration flags. One session-manifest entry now fails the hash comparison, the staged `lab-cheats/EEEE1FCC.pnach` copy. The other references matched. Preserve the original manifest and evidence. The routing observation remains supported, while exact replay from the archived patch copy remains unverified.

| W15 trial | Session | TAP SHA-256 | Server Selection screenshot SHA-256 |
| --- | --- | --- | --- |
| Space | `E09-W15-20261123T064000280Z` | `30a2bb0a3c63b663406593117afc7e2116ebfa3921454542182f0b28e5295625` | `1ac6700c76c018cb2b86296aa0192916c477ec25a03b46c55a465757d59a1ee4` |
| ASCII hyphen | `E09-W15-20261123T064612407Z` | `2d050ba69d70a77080ed4ea379e291f8c1168e139353f2d2d97e996b6a9dba46` | `456b95758b441b6e66be371d30bbcd1661531af0020651f483c20f4cd7e3c259` |

November 23 database clarification. The operator reports creating the MySQL schema `nighthaven_prod` and specifies it as **Nighthaven**'s database. **Grease-Monkey** uses `nighthaven_test`. Treat the schema names as deployment configuration keyed by world ID. The W15 single-name runs use the test lab. Verify the two-world boundary with isolated fixtures before any real production connection.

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

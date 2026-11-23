# E05-S06 — first character saved; second creation blocked

Session `E05-S06-20261114T210615301Z`, reviewed November 14, 2026 (America/Chicago). The operator attempted two creations and saved one screenshot. This is a scoped result for the isolated Frontiers/PCSX2 lab, not physical-console or all-combinations certification.

## Separate outcomes

| Attempt | Evidence | Outcome |
| --- | --- | --- |
| First: Elf Rogue | Request index 10, reliable sequence 2, race/class IDs `1/6`; verified database readback equals the complete decoded creation input; refreshed-list reply followed by client acknowledgement at index 11; screenshot contains the saved entry | Creation, durable readback and refreshed name listing verified for this case |
| Second: Gnome Rogue | Request index 13, reliable sequence 4, race/class IDs `3/6`; distinct creation payload; screenshot shows a second slot at **Creating Character** with a Gnome Rogue preview; no matching database row | Submission captured, save did not occur |

**CONFIRMED — client/protocol.** The saved client traffic acknowledges the first refreshed list. The screenshot shows the first entry and the pending second slot. The second preview is client-local pending creation; it does not prove the saved Elf's model or equipment rendered correctly. No world entry, character deletion, fresh-login populated list or gameplay was verified.

**CONFIRMED — reference.** The catalog labels race/class IDs `1/6` as Elf Rogue and `3/6` as Gnome Rogue. Read-only inspection found exactly one character for the authenticated lab account. All stored creation JSON matched the first request, including appearance and allocation inputs. Names, account identifiers and credential material remain private. Saving a row does not establish that supplied stat allocations are authoritative gameplay stats.

## Why the second creation failed

**CONFIRMED — reference.** Inspection of the frozen S06 lab engine shows that it retains the first committed creation as the only staged request. It rejects a subsequent creation with a different sequence or payload as `Creation sequence/payload differs from the staged request`, rather than treating the next reliable creation as a new action. The saved result contains 116 such rejected events. This is a lab responder defect, not evidence that the client disallows Gnome Rogue or that MySQL failed to write the second character.

The helper received 129 datagrams, sent nine replies and exited with `Datagram budget exceeded`. The harness recorded **INVALID_OR_BLOCKED**, with `Shard probe exited while guest was running`. Preserve that overall result despite the separately verified first-save milestone; do not mark the two-character test successful or raise the budget to hide the missing handling.

## Evidence integrity and recovery

All **398 file references** passed size/SHA-256 checks: eight input references, 176 invalid-run references and 214 session references. These counts include overlapping references, not 398 unique files. The session inventory has no completed run entry; the invalid-run artifacts retain the partial evidence.

Recorded restoration flags all passed: guest stopped, fail-closed INI, DNS restoration, owned listeners stopped, listener firewall rules removed and physical adapters restored. The final state also records shard shutdown, source-card preservation and ISO/patch preservation. The original DNS service/configuration verification passed. No new guest run or network change was performed during this review.

| Restricted artifact | SHA-256 |
| --- | --- |
| Original first capture ETL | `3923d4ea2184386d396686c8a113ca0ba76ab7ea0788e5e7bbd4635db403da8e` |
| Character-selection screenshot | `02f13174c03dd8465c5c63556c241b5bb54e81b5de66b55d2a64400bae2037b0` |
| Shard helper result | `24e2e42f3ae68ad0804fcbe324716df23dd783e6310b4459c1c9e9e1795db1a9` |
| Session result | `82a1d552fa3573fa55e4659916ee79f71b6c921d83642a1f3cd6a7226a6e2807` |

Raw captures, request bodies, logs, card output and screenshot remain in the restricted local evidence store outside Git. Raw bytes remain authoritative; field labels and explanations are separate interpretations.

## Next bounded correction

**NIGHTHAVEN DECISION.** A separate private S07 working copy admits the next reliable creation after the previous save committed, while keeping exact-repeat handling and acknowledgement-before-save ordering. Its synthetic two-creation test verifies two writes, a two-entry refreshed-list candidate and no extra writes on ten repeats of the second request. Thirty offline tests pass across handoff, protocol engine, persistence, rendering and legal-catalog modules. At this review checkpoint the package was unfinished and no S07 run had occurred; the later [S07 result](e05-s07-sequential-creation-20261114.md) records separate live evidence after package finalization, preserving S06's failed second-creation outcome.

Next verify sequential creation and a fresh-login populated list without world loading. Deletion remains a separately prepared test requiring reviewed ownership, confirmation, persistence and permission handling. Late retransmissions of an older creation, broader sequence/reordering behavior, full race/class runtime coverage and original-hardware interoperability remain open.

# W05 Box1-shaped initialization comparison

November 21, 2026. W05 uses the [Box1 first-entry comparison](../interpretations/e09-box1-first-world-entry-20261121.md) to exercise a larger synthetic initialization and surrounding messages in the isolated lab. The live outcome remains open.

**Result.** W05 reached the successor conversation. Its helper dropped a combined predecessor reset and successor ACK through sequence 7, then failed to resend the final fragment. [Capture finding and W06 correction](E09-W06-combined-handoff-ack.md)

**Later protocol finding.** The omitted `0x0021` is a weapon-set record. The reference layout exactly consumes the observed empty set at reliable sequence 9. Its format was unknown when W05 was prepared. The stock disc dispatcher has no case for it in the pinned analysis. [Field layout and capture check](../interpretations/e09-box1-first-world-entry-20261121.md#0x0021-weapon-set-record)

**CONFIRMED — reference, offline checks.** After a receipt on the character-list conversation, the listener opens a separate conversation on the same UDP endpoint. It sends the startup group `0x07D1`, `0x0013`, `0x07E0`, followed by initialization as four 1,156-byte `0xFA` fragments and one 648-byte `0xFB` final fragment for the scoped character. Following messages use `0x0046`, `0x0A7B`, `0xF9` and `0x0013`. The client-bound message bodies are generated locally. The `0x0021` payload layout remains **UNKNOWN** and that message is omitted, so subsequent reliable sequences differ from Box1. Packet grouping also differs.

**NIGHTHAVEN DECISION.** Keep Ellessar's world and transform fixed. Fill 24 text sets, four records each, with generated lab text. The byte count matches Box1 through the choice of text lengths. Inventory, abilities and other unsupported collections retain the existing empty candidate. The clock values, popup text and chat lines are synthetic. This is a comparison of several observed differences together, so a success cannot isolate which are required. No Box1 server payload, game text or content was imported.

The listener handles cumulative ACKs within each conversation, can resend the unacknowledged successor suffix, and retains the successor on predecessor reset. It records the stats response and readiness independently of initialization ACK. A CRC-valid datagram can report its known reliable prefix and an unknown tail offset without interpreting the tail. Test evidence covers complete byte consumption, exact fragment reconstruction, valid and invalid acknowledgement scope, the predecessor reset, and a readiness message followed by an unknown tail.

The relocation-corrected logger passed actual recompiler controls at the W04 CLIENT base. Control `E09-InitRelocControl-20261121T171650381Z` ran synthetic code only, with guest networking disabled and the INI restored. The W05 native executable SHA-256 is `f9c0b8e672fb7c41863cf9a198360249af29e747d4d622b356c881939dfc3771`. Package hashes and the read-only database check passed. The offline suites passed 102 Python test executions, 119 core PowerShell checks and eight DNS-envelope checks.

- Synthetic 5,272-byte fixture SHA-256 `98643caa4422052b5662d36f6412e81c9a123ab9468148901145906442469522`
- W05 package manifest SHA-256 `912acfdb2616d1ccabf25adf9fb061edae619f2f6b486f74934cf338ba52965b`

Record successor adoption and ACK, parser stream consumption/error, loading stage returns, readiness and the operator's visual result independently. The run ends when the operator closes the lab. Keep capture, screenshots and raw logs in restricted storage, and verify DNS and profile restoration on close.

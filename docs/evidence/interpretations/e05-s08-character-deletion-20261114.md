# E05-S08 — Ogre Necromancer deletion verified

Session `E05-S08-20261114T222838536Z`, reviewed November 14, 2026 (America/Chicago). The operator reported success and identified the deleted character as the Ogre Necromancer. Names and account identifiers remain restricted. [Preparation and candidate controls](../experiments/E05-S08-character-deletion.md) are recorded separately.

## Runtime result

**CONFIRMED — client/protocol**, scoped to this isolated Frontiers/PCSX2 environment:

- The initial screen contains all three saved characters. Its list response equals the restricted three-row database before-image. This additionally verifies reload of S07's two new saved entries after a new guest start.
- Three screenshots show the initial selected Ogre Necromancer, a permanent-deletion confirmation naming that character, and a final two-character list retaining Elf Rogue and Gnome Rogue.
- Request event 9 carries reliable sequence **1**, opcode **`0x002D`**, and a one-byte signed-packed positive character ID after the two-byte little-endian opcode. The application body is three bytes and is fully consumed by the bounded decoder. This single small ID does not independently establish every packed-ID width or range.
- The helper sends the transport acknowledgement for reliable sequence 1, verifies deletion/readback, then sends a two-entry `0x002C` character list at server reliable sequence **4**. Event 10 acknowledges that list.

**CONFIRMED — reference.** The runtime adapter's independent post-run database read equals the private before-image with only the selected Ogre row removed. The other two rows match their captured projected fields exactly, including appearance, allocations, creation JSON and digests. The after-image agrees with that independent read. The refreshed response body exactly matches serialization of the remaining database inventory. This verifies a server-side physical deletion, beyond the client's local removal behavior.

The helper recorded **10 receives, seven replies, no rejected events**, closed normally and reported `STOPPED` without error. The guest closed normally at the operator's request. Preserve the harness's original **COLLECTED_PENDING_REVIEW** record; this review accepts the scoped deletion result without rewriting it. No creation, nonstandard pairing or world entry occurred.

## Integrity and restoration

All **176 file references** passed size/SHA-256 checks: eight input references, 65 run references and 103 session references, including overlapping references. All recorded restoration flags passed: guest stopped, INI fail-closed, DNS restored, owned listeners stopped, listener firewall rules removed and physical adapters restored. Shard shutdown, original source-card preservation and ISO/patch preservation flags passed. Raw ETLs/pcapng, card output, logs, screenshots and deletion before/after images remain in restricted storage outside Git.

| Restricted artifact | SHA-256 |
| --- | --- |
| First converted capture | `95de218ebee240a37d95e12c8b8ef3a7e53676f31b87848bfa78fbbd529e0361` |
| Initial list screenshot | `0bd6cbf9e071afe4f584fbbb4145c607c2f4871774c6044c40237de0e2611f69` |
| Deletion-confirmation screenshot | `62b55a0809a7fcdf76684aff800951d23b9a075009a0debabdf27575710d30ef` |
| Final two-character screenshot | `65addb93c472749e354f26031c109e846a1f85dbe55cfba31a03d2cf2dc80d45` |
| Restricted before-image | `e97351b53b6a0c29c395e66c1e7b30e4fef75c9e520e250cf19c6db53f4fa736` |
| Restricted after-image | `f094d4fd253f782afeb2566bb29e9e8243d12c56d42a55546b1f412c98e7f0ba` |
| Shard helper result | `c205561f4f4bb591fc82085e730e0922c59e4cc5399c980796bc4dfc28b7cd8d` |
| Session result | `8c80612105e005a07284e8a7f0457a395ed45c6bf6f1177a57f902cbbd0a39b8` |

## Remaining limits and next checkpoint

**UNKNOWN.** Absence of the deleted character on a later client start has not yet been observed. Runtime duplicate deletion, invalid-owner attempts, concurrent changes and lost-commit recovery were not exercised live; their offline controls do not complete general protocol reliability/security verification. A deletion error-response contract and production retention/recovery policy remain unselected.

**NIGHTHAVEN DECISION.** The next separately authorized compatibility run should first show the two surviving entries after a fresh guest start and confirm the Ogre remains absent, before attempting the requested Gnome Monk candidate. A stale/deleted entry or other baseline mismatch is a stop condition. That candidate still needs separate menu/ID/validation/rendering research and preparation; S08 does not unlock it. The standard baseline must retain its rollback. Production architecture/backend decisions and broad implementation gates are unchanged. No commit or push occurred.

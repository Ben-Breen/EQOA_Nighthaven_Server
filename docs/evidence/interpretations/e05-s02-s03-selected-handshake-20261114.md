# E05-S02/S03 — selected-server progress and probe defects

Reviewed November 14, 2026. These are separate captured runs following the [S02 preparation](../experiments/E05-S02-selected-server.md). Neither sent an empty character list or established a character-selection screen. Raw captures, authentication fields and ephemeral identifiers remain restricted outside Git.

## S02 — version accepted; invalid new-conversation acknowledgement candidate

Session `E05-S02-20261114T144054099Z`. **CONFIRMED — client/protocol**, scoped to this lab configuration: the shard-list path completed, then the guest sent a 93-byte selected-server request. The lab returned the 35-byte version/ack candidate. The guest's 22-byte follow-up acknowledged reliable sequence one. The lab then sent a 45-byte server-initiated candidate containing reliable `0x07D1` and `0x07F5` messages.

That candidate incorrectly set body flags `0x23` and acknowledged packet two from the predecessor conversation, although the new conversation had received no client packets. The client did not acknowledge the new candidate in this trace. Instead it sent 58 23-byte packets on the predecessor conversation, each containing reliable ping type `0xF9`, sequence three, payload `12`. The probe rejected all 58 as unexpected messages. A final predecessor reset followed. There were 64 total UDP probe requests and four responses across the shard and game ports. No empty list was sent.

**CONFIRMED — reference.** The pinned public [connection parser](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/connection.cpp) initializes the transmit flush counter to one and rejects a flush acknowledgement greater than or equal to that counter. The historical server's new master packet does not carry predecessor acknowledgements. **INFERRED:** the candidate's invalid cross-conversation acknowledgement prevented acceptance. No runtime internal parser-return checkpoint was collected to prove that exact rejection branch.

All 274 artifact references passed size/hash checks. Normal operator closure, all main restoration flags, UDP helper closure and scoped cleanup passed. The failed protocol milestone is retained independently of successful collection/restoration.

## S03 — master acknowledged; predecessor reset deleted the probe's new state

Session `E05-S03-20261114T145012608Z`. The candidate removed predecessor acknowledgements from master packets and added scoped predecessor keepalive acknowledgements. **CONFIRMED — client/protocol**, scoped to the captured exchange:

| Probe event | Observed operation |
| --- | --- |
| 4 | Guest selected-server startup, 93 bytes; lab version/ack reply, 35 bytes |
| 5 | Guest acknowledged version; lab sent corrected 41-byte server-initiated candidate with body flags `0x20` |
| 6 | Guest sent a 19-byte reset identifying the predecessor instance |
| 7 | Guest sent a 28-byte packet identifying the new master instance and software endpoint, with session acknowledgement and reliable acknowledgement two |
| 8–34 | Guest sent 27 25-byte master-conversation ping packets, reliable sequence one, payload `12` |
| 35 | Guest reset the master conversation |

The event-7 acknowledgement establishes transport receipt of the two master initialization messages in this configuration. It does not establish their complete application effects or game-credential authentication.

**CONFIRMED — reference**, scoped to the independently authored S03 probe: its reset branch removed the entire peer context, regardless of which instance the reset identified. Event 6 therefore discarded the already-created master state. Events 7–34 were rejected as unknown/expired context. No empty character list was sent. The operator reported connection failure without reaching character selection/creation.

All 219 artifact references passed size/hash checks. The UDP helper reports 35 requests, four replies, normal stop and closed sockets. All main restoration flags and helper cleanup passed, with no session error. Collection success does not imply handshake completion beyond the observed acknowledgement.

## S04 offline correction and acceptance boundary

**NIGHTHAVEN DECISION.** Reset only the matching conversation. A predecessor reset marks that predecessor closed while preserving an existing master; only a matching master reset removes master state. Unknown reset identities cannot delete a live context. Keep the master packet correction and acknowledge the observed master pings on their own conversation.

The separate S04 bundle preserves S02/S03. Eight selected-server tests cover the acknowledgement scope, predecessor/master state boundary, unknown reset rejection and capture-only creation. Nine shared codec tests and all 119 harness checks pass. An offline replay of all 32 saved S03 game-port requests, using the recorded ephemeral master identifiers, reproduced the exact corrected master response and reached the empty-list candidate at event 7. It then acknowledged 27 master pings and processed the final master reset. No network socket, emulator or database write was used for that replay.

This proves the corrected probe handles the recorded sequence; it does not prove client rendering or acceptance of the newly generated empty-list packet. Those remain **UNKNOWN** until a separately authorized live comparison. Character creation/persistence remain open. S04 still captures creation requests without inventing a success response.

## Provenance

| Run / restricted artifact | SHA-256 |
| --- | --- |
| S02 first capture | `6cbe5324e0d718b8f1648dc546056df87748f28d9cf066a391351a7d2ba4f81b` |
| S02 helper result | `b3d08e96ecce56460974071570312e1ffe0ef301fdd0d66d6ca0590d1ec964a6` |
| S02 session result | `0f82761a170b87e177a635ab35a5a229c0d895c79e07b96850ad936287eb8ee0` |
| S03 first capture | `4e81fb29f43f7d802e8b05b8a617e241f94bf52fca058e09877e7554bfdb27af` |
| S03 helper result | `320f3970627f8a50bb093cc1c198bce76b62a494b45385c4cb9a7b20cc90fa87` |
| S03 session result | `afb6f0cb02c8ec24907ea1163aff5a649c721212c45cd7452bb082ce286150bb` |

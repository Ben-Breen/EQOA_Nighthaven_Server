# E05-S01 — Nighthaven listed and selected

Session `E05-S01-20261114T142701606Z`, November 14, 2026 local time. The [prepared candidate](../experiments/E05-S01-nighthaven-shard-list.md) added only a bounded TAP shard-list responder to the existing isolated account/news/card flow. No listener ran on the advertised game port.

## Confirmed result

**CONFIRMED — client/protocol**, scoped to this instrumented Frontiers lab configuration. The saved screenshot shows **Nighthaven** in Server Selection with status **Recommended** and the selection marker on its row. It also shows the Disconnected dialog, “Connection problem or server currently unavailable (2)”. The operator reports that Nighthaven appeared and selecting it failed.

The probe and TAP capture record this UDP/10070 sequence:

| Direction | UDP payload bytes | Interpretation |
| --- | --- | --- |
| Guest → lab | 93 | Startup request with the previously captured two-message profile |
| Lab → guest | 35 | Candidate instance/packet/message acknowledgement and reliable version echo |
| Guest → lab | 22 | Follow-up acknowledgement accepted by the bounded conversation handler |
| Lab → guest | 60 | One-entry Nighthaven shard-list response candidate |
| Guest → lab | 19 | Reference-shaped reset |

The helper sent two replies, recorded no error and stopped normally. The visual result establishes acceptance of this particular list entry and display of its name/recommendation. It does not establish every field's original semantics, packet-loss/retry behavior or compatibility with other client revisions.

The capture subsequently records two 93-byte guest datagrams and one 19-byte datagram to the advertised `198.18.0.1:10071`, with no reverse UDP traffic on that endpoint. This corroborates attempted use of the advertised destination after selection. Their game-session semantics are not decoded in this review.

**INFERRED.** Failure after selecting the entry is consistent with the absent game listener and replies. The screenshot alone cannot assign the exact cause of error `(2)`. The shard-list milestone is complete for this lab setup; the selected-server connection, character list and client-driven character creation remain open.

## Integrity and cleanup

All 148 artifact references across input, run and session inventories passed size/SHA-256 validation. The run ended as `COLLECTED_PENDING_REVIEW` with no session error. Guest stop, fail-closed INI, DNS restoration, listener stop, temporary listener firewall removal and physical-adapter restoration flags all passed. The UDP helper reports `closed: true`, `STOPPED`, three requests and two replies; session metadata records its cleanup completed. Raw captures, request/response files, screenshots and cards remain restricted outside Git.

| Restricted artifact | SHA-256 |
| --- | --- |
| First converted capture | `a34e20ab98733f0d057d9b05908fc335643f0144fcc3215ac6c63a44cc584f7b` |
| UDP helper result | `e8bb1a654052983293d2458d1b00e3c774f9f9b36df19e16a7a04e7ab548d189` |
| Server Selection screenshot | `3acac416726a6eab94a0e77fd667acb6a192e16babdbdefc52c5e73a98990f11` |
| Session result | `ed7cc0784c5648fefcf6b84944bda1742d8fa7704d6165943a6ea150a2cda83a` |

## Next gate toward character creation

Inspect the saved UDP/10071 startup and compare the reference's selected-server handshake, game-authentication and empty character-list paths. Establish the required acknowledgements and transitions before adding a bounded responder. Account login over TCP/9735 does not establish successful authentication of the subsequent game session. Keep sensitive request fields restricted and distinguish lab stubs from authentication verification.

The next measurable milestone is a client-accepted selected-server handshake and an empty character-selection screen with **Create Character** available. Then test ordinary client-driven creation, persistence, refreshed character listing and selection. A pre-provisioned character does not satisfy that baseline. No game-session or character responder was implemented or launched in S01.

# E11-P01 — Live recovery after one dropped reliable reply

December 7, 2026, America/Chicago. Session `E11-P01-20261207T154702121Z`. The test used Frontiers US `EEEE1FCC` in PCSX2 2.8.2.0 against a scratch Grease-Monkey Release build. The scratch build SHA-256 was `98e190970bdff8ec98b7c1305cd2d127f846cb77576ed4ca35dce8a54e5623ff`. The test-only send filter could suppress the first matching private reply to `!help help` on the local selected-world socket. Six offline assertions verified the selector, single suppression and original frame fingerprint. Npcap captured established game-world UDP on loopback. The host stayed online.

**CONFIRMED — client/protocol**, scoped to this controlled loss on one supported Frontiers/PCSX2 world session. The send filter recorded the first reliable sequence 16 reply at 9:49:39.439 a.m. Its original datagram was absent from the wire capture. The next matching datagram appeared 2.185 seconds later on the same world route, with identical reliable-frame bytes and sequence. PCSX2 acknowledged the sequence about 133 ms after the retry. The operator reported that a response appeared. At 9:50:09.022 a.m., the client reported a changed position, and the same route acknowledged it about 8 ms later. The capture contained one world instance and required no reentry or fresh login.

The capture decoded all 471 frames. Npcap reported zero capture drops. The client, capture and scratch world stopped, and both owned UDP ports were released. The installed world binary and configuration hashes matched their preflight values. MySQL and DNS remained running. The drop marker and capture remain encrypted outside Git with operator/SYSTEM access. Burst loss, reordering, and Release promotion qualification remain open.

| Restricted artifact | SHA-256 |
| --- | --- |
| `world.pcapng` | `6de02760709aa33e8ae94bd00c8ef14d57e399cad8613f166c3666f1a1f9e784` |
| `suppressed.json` | `e61572b185ec8ed8ea729199aa0e537f36c77c3c4a275ca34f04586df8a1895d` |
| `trace-review.json` | `9ac8d8d0b748beffcf72ae05c0f0c14ac7383d16cb9311d5dacd5d0aad176b31` |
| `run-result.json` | `a6087a09aaefb318eb6d9507acfa401811b05d0b52ac7c747f1bb922cecad3ec` |

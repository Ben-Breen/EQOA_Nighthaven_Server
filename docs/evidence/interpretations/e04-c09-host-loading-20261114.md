# E04-C09R02 — host loading and empty Server Selection verified

Session `E04-C09R02-20261114T135650092Z`, November 14, 2026 local time. This is the corrected retry of the [C09 preparation and early harness failure](../experiments/E04-C09-host-loading.md). The first attempt remains separate and provides no host-loading evidence.

## Client transition

**CONFIRMED — client/protocol**, scoped to Frontiers US SLUS-20744 / EEEE1FCC in the isolated instrumented PCSX2 lab. Card status returned zero, session comparison returned one, and the owner completion callbacks returned. `game.opt` returned 1,024 bytes. At emulator-relative 140.7633 seconds, the client requested `althosts.txt` with an 8,192-byte buffer. At 140.7641 seconds that call returned `0x11`, or 17 bytes, matching the independently authored candidate.

The trace records no subsequent `eqahosts.txt` read. This agrees with reference alternate-file precedence; it does not verify the fallback path independently. The log contains 91 trace-prefixed lines, below the operation budget, with no pending-return-capacity warning.

The operator reported an unpopulated server list. Inspection of the final saved screenshot confirms the **Server Selection** window with empty Name/Status columns and a **Disconnected** dialog: “Connection problem or server currently unavailable (2)”. This establishes screen rendering and progression beyond the previous host-file/card-check loop. It does not establish receipt of a shard list, a selectable server, game-session establishment or character creation.

## Next network boundary

The first TAP capture contains ten outgoing guest UDP datagrams from `198.18.0.2` to `198.18.0.1:10070`: five 93-byte payloads and five 19-byte payloads, across five guest source ports. It contains no reverse UDP traffic on that endpoint. Payload lengths are UDP application lengths, not decoded message meanings. The second capture contains no decoded IPv4 TCP or UDP frames.

**INFERRED.** The empty list and unavailable dialog are consistent with the absent shard-list service/replies in this lab. The packet formats, field meanings, integrity mechanism, sequencing and accepted response remain **UNKNOWN**. Do not infer those details from payload sizes, repeated attempts or the port number. No UDP responder was introduced in C09.

Other first-capture UDP includes four guest DNS requests and four responses, plus 11 host multicast discovery datagrams to `239.255.255.250:3702`. Those host packets are outside the guest exchange; retain them as capture-boundary context. TAP capture does not establish complete coverage of emulator-internal networking.

## Integrity and restoration

All 126 inventory references across input, run and session records passed byte-size and SHA-256 checks. The account-login verification flag is true. The run ended on normal operator close. Guest stop, fail-closed INI, DNS restoration, listener stop, temporary listener firewall removal and physical-adapter restoration flags all passed, with no recorded error. Source-card and ISO/patch preservation flags passed.

The prepared card SHA-256 is `191fff009276beae2837ea1bee46febc58e611b52b1ed0fb36b1dc88c81a00e4`. The disposable post-run card hash is `309234768f3dfe7fee83b45dd876c1c1abf369931221bf1830ecfffc3fb51c26`. The source is copied to a working card for execution; a changed working output does not change the preserved prepared source.

| Restricted artifact | SHA-256 |
| --- | --- |
| Emulator log | `6b7f697788d841a11c6c3ceb96569009f74a68eb8bb082f70c69058e2ab00222` |
| First converted capture | `730dac61efd3caa994639c2bef3d04545bf81feda364b827d642c1c3cf52451a` |
| Final screenshot | `238612c96bbe9a0637650ea477d69b9fa38700de5999a28c6f44e6be48c1753f` |
| Session result | `234302eb256701a24808080b3ad8fbe4fea066de3a2c16551e32039b6e84f6dd` |

All raw artifacts and card images remain in restricted local storage outside Git. The historical reference and independent client repositories were not modified.

## Next measurable action

Decode the already captured UDP/10070 request structure against read-only reference framing and shard-list handlers. Record exact byte ranges, candidate integrity checks and unresolved fields without publishing account/session values. The acceptance evidence is a provenance-linked request fixture interpretation that identifies what a bounded lab shard-list responder must receive and return. Selectable-server and character-flow milestones stay open; no new live run or responder is authorized by this report.

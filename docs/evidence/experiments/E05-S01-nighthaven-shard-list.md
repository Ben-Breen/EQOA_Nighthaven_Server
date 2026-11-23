# E05-S01 — one selectable Nighthaven shard candidate

Prepared November 14, 2026 after the [C09 host-loading result](../interpretations/e04-c09-host-loading-20261114.md). This is a disposable isolated protocol experiment, not the Nighthaven game server. It introduces no character, world or game-session implementation.

## Request evidence

**CONFIRMED — client/protocol**, scoped to the ten saved C09R02 UDP/10070 datagrams. All pass the reference-derived checksum: reflected polynomial `0xEDB88320`, initial accumulator `0xFFFFFFFF`, final XOR `0x11F19ED3`, stored little-endian in the last four bytes. Independently checking the bitwise calculation against a standard-library implementation is part of the offline codec tests. This establishes agreement for these captures; it is not cryptographic authentication.

The five 93-byte requests each contain two little-endian endpoint fields, a three-byte unsigned base-128 packed field with flags `0x87000` and body size 78, then a four-byte instance candidate. The body starts at byte 11 with flags `0x20` and arrival number one. At byte 14, an `0xFB` message has six payload bytes, sequence one and opcode `0x0000`. At byte 24, another `0xFB` message has 61 payload bytes, sequence two and opcode `0x0904`. Those interpretations consume exactly the captured body. Payloads include sensitive authentication material and remain restricted.

The five 19-byte datagrams fit the reference reset layout: flags `0x53000`, zero body size, instance and reset-local candidates, and trailing CRC. The reference names those bits and operations; full original-client semantics, timing and cross-build compatibility remain **UNKNOWN**.

**CONFIRMED — reference.** Read-only `EQOAGameServer` revision `95d0f33795732bad94a553bdd058c9430d8ea2ef` provides candidate semantics in `ClientPacket.cs`, `SegmentHeader.cs`, `SegmentBody.cs`, `RdpComm.cs`, `SessionQueues.cs`, `ServerDiscVersion.cs`, `ServerListManager.cs`, `BufferWriter.cs` and `CRCCheck.cs`, under `ReturnHome/EQOAProto-C-Sharp/`. The public client [shard entry](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/vishardentry.cpp) and [shard collection](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/vishardinfo.cpp) independently support a name, recommendation flag, packed endpoint and region entry. These source observations do not establish acceptance of our response.

## Independently authored response candidate

1. Acknowledge the captured startup profile with the echoed instance, client packet/message acknowledgements, and a reliable version echo at server sequence one.
2. On a subsequent matching conversation's acknowledgement of that version, send an unreliable `0x07B3` shard-list candidate.
3. Advertise exactly one entry: `Nighthaven`, recommendation one, lab endpoint ID `0x4E48`, `198.18.0.1:10071`, region zero. The list count uses the reference signed packed representation (`2` for one entry). The name has ten UTF-16LE code units and a four-byte little-endian length. The complete opcode/list payload is 37 bytes.

**NIGHTHAVEN DECISION.** Endpoint ID and game port are lab candidates. No listener runs on the advertised game port in S01. Display/selectability does not establish a working destination or game authentication. The UDP helper requires the same run's account-probe report to show a verified lab login; it does not independently authenticate the credential-bearing game request. It must never be treated as a production authentication implementation.

## Bounds, controls and recovery

The helper binds exclusively to TAP address `198.18.0.1:10070`, accepts only guest `198.18.0.2`, verifies CRC and lengths, bounds datagrams to 1,332 bytes, permits at most eight conversations and 128 received guest datagrams, and rejects unsupported message profiles. A duplicate startup reuses the cached version candidate. Unknown continuations and bad checksums receive no speculative response. No raw credential values are printed.

Raw requests/replies and reports stay in the run's EFS/operator-only `shard-probe` directory. The temporary inbound rule is restricted to the exact UDP port, local/guest addresses, TAP interface and pinned Python executable. Startup verifies child PID and bind ownership before guest launch. Cleanup verifies PID/path/start time before process control, verifies socket closure, removes only the owned scoped rule, and holds external-adapter restoration if UDP cleanup fails. The existing recovery route includes this cleanup. No automatic second run is authorized.

Offline readiness checks passed: nine codec/conversation cases (including truncation, every-byte corruption, independently calculated CRC, version acknowledgement and unknown-peer rejection); five cleanup scenarios (foreign rule scope, live-socket hold, required ownership, early-child failure and repeated cleanup); the 119 existing harness checks; account-verifier/framing checks; repeated-news checks; and pinned package/observer identity validation. No live response acceptance follows from those tests.

## Acceptance

Capture before Play. Operator drives the known account/news path and takes F8 at the server list or first stable error, then closes normally. Review actual request/reply bytes, client acknowledgement, visible Nighthaven entry, and any destination attempt if selected. Preserve failures separately and verify all cleanup records. Character creation remains a later milestone after a functioning selected-server connection and empty character-list exchange.

**UNKNOWN at preparation:** response acceptance, Nighthaven display/selectability and next game-connection behavior. The subsequent [S01 result](../interpretations/e05-s01-nighthaven-listed-20261114.md) verifies the displayed Nighthaven entry and a selection-triggered UDP/10071 attempt. A functioning selected-server session remains unverified.

# E05-S02 — selected-server handshake and empty character list

Prepared November 14, 2026 following the [selectable Nighthaven entry](../interpretations/e05-s01-nighthaven-listed-20261114.md). This is a disposable lab candidate; it does not implement character persistence or a production game service.

## Evidence and candidate sequence

**CONFIRMED — client/protocol**, scoped to the saved S01 selected-server requests. Two 93-byte guest UDP/10071 datagrams pass CRC/framing checks. Each carries reliable sequence one/opcode `0x0000` with six payload bytes, then sequence two/opcode `0x0001` with 61 payload bytes. Arrival numbers are one and two respectively. Unlike the shard query, the source endpoint matches the low 16 bits of instance minus one. The parsed account name matches the saved verified TCP login in this run; values remain restricted. A later 19-byte reset-shaped packet is also present.

**CONFIRMED — reference.** Read-only `EQOAGameServer` revision `95d0f33795732bad94a553bdd058c9430d8ea2ef`, under `ReturnHome/EQOAProto-C-Sharp/Server/`, provides the selected-server path in `Network/RdpComm.cs`, `Network/Managers/SessionManager.cs`, and `Opcodes/Messages/Server/{ServerDiscVersion,ServerOpcode0x07D1,ServerOpcode0x07F5,ServerCreateCharacterList}.cs`. It starts a server-initiated conversation, sends reliable `0x07D1`/integer three and `0x07F5`/integer 27, then sends the character list after the acknowledgement of reliable sequence two. For zero characters, its application payload is `2C 00 00`: opcode `0x002C` and packed zero count.

The pinned public [client transport analysis](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/drdp.cpp) independently describes explicit source-ID serialization when header bit `0x1000` is clear and an explicit destination when `0x800` is set. These packed transport IDs are unsigned. Do not apply signed application-field decoding globally. Source labels such as instance/session are candidate interpretations rather than complete original semantics.

**NIGHTHAVEN DECISION.** Keep S01 shard-list behavior and original baseline inputs. Add a second TAP-only socket on advertised UDP/10071 in the same owned child. Test the reference-derived version/ack, server-initiated conversation, two initialization messages and empty-list sequence. Use independently chosen ephemeral identifiers. An empty list is an explicit lab fixture, not a query result or a claim about existing database character rows. No game content or historical default-character data is imported.

Game requests are gated on the same run's verified TCP login report and matching parsed account name. This is lab linkage only: the game's credential region is not independently verified, and successful game authentication must not be claimed from this gate. The historical password-bypass behavior is not a production authentication design.

## Bounds and verification

The helper restricts both UDP ports to `198.18.0.1`, guest `198.18.0.2`, the TAP interface and pinned Python executable. Its existing length/CRC, datagram and conversation bounds remain. Selected-server contexts are capped at four and expire after 240 seconds. Duplicate startup and acknowledged stages reuse cached replies. Unexpected identities and unsupported requests receive no invented acceptance response. Raw requests and replies remain encrypted/restricted outside Git.

The owned-child readiness check verifies both exact sockets. Normal and recovery cleanup check both sockets and the exact two-port firewall scope before external links can be restored. No additional exposed endpoint is required outside the isolated lab.

Offline checks passed: both real startup requests produce the same 35-byte version candidate without exposing credentials; nine existing codec/conversation tests; five new selected-server tests for identity, version reuse, server-initiated header/message layout, acknowledgement-gated empty list and capture-only creation; five cleanup scenarios adapted to both ports; 119 harness checks; account-verifier/framing and repeated-news checks; and pinned package/observer identity validation. Synthetic control success does not establish original-client acceptance.

## Operator and acceptance

Capture before Play; keep the known EULA/Play/EQOA 2, account and news flow. Select Nighthaven. Require runtime evidence of each handshake stage, then a screenshot showing an empty character-selection screen with Create Character available. If reached, try standard client-driven creation with a manually entered name. S02 captures prospective creation requests but sends no creation-success reply and performs no character database writes. A timeout after submission is not creation success.

Stop at the first stable error or after collecting the intended screen/submission by closing the lab instance. Verify restoration and artifact hashes. Do not automatically repeat a failed candidate. The next persistence/creation response must be based on the actual captured message, with a separately validated lab schema boundary.

**UNKNOWN at preparation:** client acceptance of the master conversation, initialization messages, empty list, availability of creation UI and creation request structure for this lab client. The [S02/S03 review](../interpretations/e05-s02-s03-selected-handshake-20261114.md) records a defective S02 master acknowledgement, then a corrected S03 master acknowledgement followed by a probe reset-scope defect. No empty list was sent in either run. The separate S04 correction passes an offline replay; runtime character selection remains unverified.

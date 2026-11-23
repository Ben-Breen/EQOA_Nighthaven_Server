# E05-S13 — shortened master header rejected; Gnome mask applied

Session `E05-S13-20261115T122435599Z`, reviewed November 15, 2026 (America/Chicago). The operator reported that the lab closed and supplied the launcher's exception. The saved failure identifies a helper exit, followed by harness error cleanup; this is not evidence of a native emulator crash.

## What succeeded and what failed

**CONFIRMED — client/protocol**, scoped to this runtime: the read-only report observed the matching race table with Gnome mask **`0x7FFF`**. The data-word candidate applied. No screenshot was saved in this session, so all 15 menu entries' visible/selectable state is not independently verified by an image.

Events 1–12 establish shard selection, the master conversation, a database-backed character list, its acknowledgement and four acknowledged keepalives. Event 13 uses header flags **`0x1800`**, omitting the optional instance field while retaining the explicit known master conversation ID and the same client source/peer. The helper required the full instance field and rejected it as `Unknown master conversation`. Subsequent captured packets repeated reliable keepalive sequence 5; some bundled it with reliable opcode **`0x0012`**, sequence 6.

The reference names `0x0012` RandomName; that is **CONFIRMED — reference**, not independent proof of the operator's exact UI action. Its application fields and accepted response are not established by this review. There is no `0x002B` creation submission among the 128 recorded datagrams. Read-only comparison confirms the two existing character rows unchanged. No save was attempted by the helper.

The helper recorded 129 receives and nine replies, then `Datagram budget exceeded`; the 129th receive exceeded the bound before recording/processing. The session ended **INVALID_OR_BLOCKED**, with `Shard probe exited while guest was running`. All recorded restoration flags passed, the owned egress guard was removed and physical-adapter administrative state was unchanged. Wi-Fi was observed Up afterward; external internet reachability was not separately probed.

All **404 inventory references** passed size/SHA-256 checks, including overlaps. Original captures and logs remain restricted outside Git.

| Restricted artifact | SHA-256 |
| --- | --- |
| Mask readback | `10836483792f8d05e97a8810047a850fafae8c84d16a8a1cd509cde893078f4f` |
| Shard result | `66784524cb320584d4a6dedd9a1ebfaebec24be8c57ec70b76574dc9aa7b7928` |
| Session result | `652632167f5c39b8efc4e4268096c2a983bcaaa851960f078a2d1d64ba7b8042` |

## Separate R02 repair

The staged S13R02 engine accepts the shortened header only through the already established peer/source context and an explicit matching master ID. A supplied instance must still match. Missing/foreign conversation identity remains rejected. It handles the observed keepalive/random-name bundle with duplicate-safe transport receipts; it sends no generated name or fabricated application success. Random-name generation remains unimplemented. Use manual naming for the save test.

Offline replay processed **all 128 recorded datagrams with zero failures**, with persistence explicitly forbidden and no network traffic. Four added protocol tests cover short headers, missing/wrong identity, the bundled receipt without application data, and conflicting retransmissions/sequence gaps. All 62 Python tests and 119 harness checks pass. This verifies saved-traffic handling, not future client acceptance or a successful save. Do not raise the receive budget to conceal missing acknowledgement handling. A separate real no-guest qualification is required before another guest handoff. Earlier bundles/results remain unchanged; no guest run, commit or push was performed in the repair review.

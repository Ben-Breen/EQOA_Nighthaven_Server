# W06 combined handoff acknowledgment

November 21, 2026. W05 exposed a concrete transport handling gap before world initialization. W06 is prepared and checked offline. Its live outcome is open.

**Live result.** W06 cleared the handoff and loading boundary. The client sent readiness and rendered world geometry, but showed no avatar and displayed “Connection Problem Detected.” See the [W06 result and channel comparison](../interpretations/e09-w06-world-rendered-self-entity-missing-20261121.md).

## What happened in W05

**CONFIRMED — client/protocol, scoped Frontiers/PCSX2 lab.** In `E09-W05-20261121T172246858Z`, the client selected Ellessar and opened the successor conversation. All 37 recorded helper datagrams (13 inbound and 24 outbound) match TAP payload hashes. The listener sent the initialization as four `0xFA` fragments at reliable sequences 4–7 and the final `0xFB` fragment at 8.

Request 10 has one shared UDP payload CRC covering two segments with shared endpoints. The first is a zero-length reset of the character-list conversation, flags `0x53800`. The next is a successor segment with flags `0x3800` and body flags `0x63`. Its session acknowledgment matches the successor instance and its cumulative reliable ACK is **7**, with flush/arrival acknowledgment also 7. It also carries the client's `0x07E1` response. The W05 helper rejected the entire datagram as `Reset trailing bytes`. It received a retry of `0x07E1` and later pings without a reliable ACK, but did not resend the missing reliable suffix. No initialization ACK through sequence 8, parser entry or `0x0014` readiness was recorded. The relocated logger did identify the loaded CLIENT module. This confirms receipt through sequence 7. Why sequence 8 had not been accepted remains **UNKNOWN**.

The successful [Box1 comparison](../interpretations/e09-box1-first-world-entry-20261121.md) had a separate predecessor reset and a successor ACK through sequence 16 before readiness. Box1 also grouped frames differently. W06 isolates the demonstrated combined-datagram problem first and retains W05's payload and initial packet grouping. `0x0021` is a separate weapon-set record and remains outside this test.

The W05 console closed normally. All restoration flags passed, Technitium returned to Running and the host uplinks and source inputs were preserved. The before/after character inventory matched. All 224 hash references from the session, run and input manifests verified. Capture SHA-256 `7ed11724d1349cc99bdd2f53a2f8d4b20c4a6e74400387cb902a61499f5b31a9`. Combined request SHA-256 `667b389331157d001c161b9a5e327d7cabd7821dec2e0a61b86e11ee4204383c`. Raw artifacts remain in restricted lab storage.

## W06 correction and verification

The disposable W06 listener recognizes the observed two-segment shape after verifying the shared CRC. It checks that the reset names the owned predecessor and the ACK names the owned successor. A new partial ACK in this combined shape immediately schedules a retry starting after the highest acknowledged reliable sequence. Due retries can also follow valid successor activity that carries messages. Retries remain bounded. A transport receipt for the client's stats response is separate from the retransmission.

The original W05 request 10 was replayed offline against a synthetic account and queue with matching conversation identities. W06 accepted ACK `7`, acknowledged the stats response and resent **sequences 8–15** without resending 1–7. The same replay exercised the final fragment first, with the existing conversation header. The synthetic tests also check checksum and identity rejection, duplicate handling and readiness tracking. All **105 Python test executions, 119 core PowerShell checks and eight DNS envelope checks** passed. Package pins and the read-only database check passed. W06 manifest SHA-256 `61014047591d2aa01802f0ea5adaf4c2c2f5dee378bda6d69956350ae5f642f5`. No game run occurred during this investigation.

## From readiness to a visible, moveable player

1. **Transport and parser.** In W06, capture an adopted successor, delivery of the last initialization fragment, and the relocated parser trace. Record the reader's consumed position and sticky error, the loading returns and whether `0x0014` follows. If sequence 8 still stalls, inspect arrival/ACK timing against Box1's grouping before changing the spawn or the application payload.
2. **Rendering and self entity.** Record the first in-world screen and whether Ellessar is visible on the ground. If the client reports readiness with no avatar, inspect Box1's first self-entity/state updates and how they are tied to the initialization source/self identifier. The historical `ServerObjectUpdate` and `ServerStatUpdate` are investigation leads. No validated self-entity layout has been selected for this lab.
3. **Movement.** If Ellessar appears, capture a stationary baseline, then one short forward input and a stop. Require visible displacement and a changed position in client observations. The pinned client analysis sends position on state channel `0x40` and does so periodically, so traffic on that channel alone would not verify movement. Record local motion separately from server processing and persistence. [Client `SendPosition` source](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L2268)

Next lab action is one operator-driven W06 run with unchanged guest inputs. Keep the capture and automatic trace enabled and close the lab normally after the first stable result. If the client reaches a visible, controllable avatar, record the three milestones before considering persistence or the Grease Monkey rollout.

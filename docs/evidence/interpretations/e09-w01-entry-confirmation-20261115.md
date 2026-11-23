# E09-W01 — entry confirmation captured; initialization still absent

Session `E09-W01-20261115T224413591Z`, reviewed November 15, 2026 (America/Chicago). The existing [W01 experiment](../experiments/E09-W01-entry-observation.md) satisfies its bounded request/receipt observation goal. Original harness outcome remains `COLLECTED_PENDING_REVIEW`; raw evidence is unchanged. This is **not world-load success**.

## Actual exchange and client screen

**CONFIRMED — client/protocol**, scoped to this patched Frontiers/PCSX2 lab environment:

1. Event 7 delivers the seven previously saved characters; its application body equals independent serialization of the recorded owned inventory. Event 8 acknowledges reliable list sequence 3.
2. Event 9 contains reliable `0x002A`, sequence **1**, with an exact **22-byte application body**. The character ID decoded little-endian matches the uniquely listed, authenticated account's Ellessar (Elf Rogue). The four subsequent raw 32-bit values are **1, 1, 1, 0**, matching the listed appearance values under the source-derived interpretation. Independent decoding reproduces the saved observation and digest.
3. The server transmits a **25-byte datagram receipt**: arrival 3, flush 3, guaranteed/reliable acknowledgment 1, **zero application messages**. TAP capture independently contains both the request and exact receipt. Request wire time is `2026-11-15T22:46:52.783472Z`; receipt wire time is `2026-11-15T22:46:52.808433Z`. This measured interval is not a protocol timing requirement.
4. Events 10–13 contain only recognized keepalives, reliable sequences **2–5**, with matching transport receipts. There is no repeated entry request or additional application opcode among the subsequent recorded game datagrams. This does not independently prove client application acceptance of the entry request or a required next session topology.
5. The sole screenshot, `20261115164701`, shows Ellessar selected behind **Connecting — Entering Game World.** It does not show a zone, world player entity or active gameplay UI.

**CONFIRMED — reference:** field names/order (character ID, face, hair style, hair length, hair color) come from the pinned [client construction](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L16131) and its raw-word stream writer. The captured body corroborates this profile and the owned ID; equal-valued appearance fields do not independently distinguish their semantic ordering. Appearance meanings/order retain source attribution rather than becoming universal experimentally proven facts. Other character IDs, edits, revisions and alternate entry paths are untested here.

The snapshot's prior TCP-login account matches all listed rows. `entry-after.json` independently records the same seven rows, unchanged, after operator closure. W01 has no character creation/deletion persistence callback; this review used saved readbacks and performed no SQL query or mutation.

## Capture coverage and outcome

The helper recorded **13 receives, ten replies, zero rejected events**, `STOPPED`, closed sockets and no error. All **23 helper datagram files** match game UDP payload hashes in the converted TAP capture. Observed guest UDP destination ports in those conversions are DNS 53 and the existing 10070/10071 game endpoints; TCP metadata shows the existing updater/news and account ports. No additional guest destination port is demonstrated. This observation does not establish that a future initialization needs no session handoff or additional exchange.

The TAP capture also contains two host multicast-DNS frames; these were excluded from guest attribution. TAP capture plus the existing semantic bootstrap/DNS trace is not a claim of exhaustive guest/emulator/hardware visibility. Existing bounded file-open/card instrumentation does not establish the first blocked world-resource operation.

The last captured game datagram is at `22:49:05.395503Z`; this finite observation window does not establish indefinite wait/retry behavior. The guest ended by **NORMAL_OPERATOR_CLOSE**, without forced exit. The helper sent **no world-initialization application payload**, as designed. The Connecting screen is therefore a valid W01 observation, not evidence of a new crash or initialization-parser failure. Whether a particular initialization response or session transition resolves it remains **UNKNOWN** until tested.

## Integrity and restoration

All **188 inventory references** passed size/SHA-256 checks: eight input, 70 run and 110 session references, including overlap. The screenshot was visually reviewed. All six final restoration flags pass: guest stopped, INI fail-closed, DNS restored, owned listeners stopped, owned listener firewall rules removed and physical-adapter state restored. Final status also records owned guard removal, unchanged host uplinks, source-card preservation and unchanged ISO/patch inputs. Internet reachability was not separately probed.

| Restricted artifact | SHA-256 |
| --- | --- |
| Session result | `12ad14b5c38c1c5fa2c65cea61f129c6587ebbc0b2a6c3de15b6b5ba116c889b` |
| Shard result | `7ca09f469061cbeaee878f137771de6e941580909c62e27d13270ce961a4635b` |
| Entry observation | `f46a29da2bf3b0cfbc0823e46cfb3d79a3849cb410993638eb15ec33c10211f1` |
| Final unchanged inventory | `fdb51806676a199f25841dc6b31fd830834e41c948615c1e2dc830a343118fe5` |
| Entry request datagram | `ea1d49e1bcd9936733ead0bf380b91788312664b0a97da85c98ae97c26d27cea` |
| Transport receipt datagram | `58c179ff9f491fba914cb0680b4f43376d264e17625298594bf27a17a281616a` |
| Connecting screenshot | `0569961d028a037a8a358e2125a5862396e2d6893b09c4ec6e35c8ddf5983253` |
| First converted TAP capture | `6c540d519d3895cbdabd79fa0cf52354085cb74d30aa71c7ca83f1547af7f546` |

Raw captures, cards, screenshots and account/credential material remain protected outside Git. Raw bytes are authoritative; decoded interpretations stay separate. No new guest run, listener, SQL operation or runtime-code change occurred during this review. No commit or push was performed.

## Next work: initialization contract, not another unchanged W01 run

Derive one minimal original **`0x000D` initialization candidate** from the pinned client parser: required player/world fields, collection encodings/counts, accepted empty cases, parse-failure behavior and resource-load gates. Current creation rows do not supply complete world state. Record each missing state value explicitly; do not fill unknown fields with arbitrary zeros or copy the historical dump blob.

Keep new-conversation necessity, segmentation, time/auxiliary message requirements and readiness behavior as separate hypotheses. The reference client's eventual `0x0014` is a readiness research lead, not observed W01 behavior. Only after the contract and offline fixtures are reviewable should a separately prepared candidate attempt initialization, with tracing that distinguishes parser completion, resource loading and actual visible-world readiness. No extra unchanged entry-capture run or per-character reload is required first. Movement and nonstandard world compatibility remain downstream.

# W06 rendered the world without a visible player

November 21, 2026. Session `E09-W06-20261121T174042439Z`. **World load and client readiness observed. Player rendering and movement remain open.**

## World entry and the visible result

**CONFIRMED — client/protocol, scoped Frontiers/PCSX2 lab.** W06 processed the combined predecessor reset and successor ACK through reliable sequence 7 and resent sequences 8–15. The client then acknowledged through sequence 14. The relocated trace recorded completion of the `0x000D` parser with `pos=5272 size=5272 error=0`, and returns from LoadModels, LoadWorld, EnterWorld and the initialization handler. Resource requests for `data\tunaria.esf` appear in the trace. The client sent reliable `0x0014` at sequence 2, followed in the same reliable prefix by `0x000E`, `0x00C9` and `0x00CA`.

The operator reported that the world loaded and no character appeared. The saved screenshot shows rendered room geometry, the HUD, both synthetic lab chat lines and the exact banner “Connection Problem Detected.” No avatar is visible in the screenshot. It does not establish exact guild location, camera mode or successful movement.

## First difference after readiness

**CONFIRMED — client/protocol, scoped capture.** W06 received 56 client state frames on channel `0x40` and the listener sent no entity state baselines. The initial W06 helper labels these as unknown tails. A separate offline analysis used bounded state framing and RLE decoding, checked decoded lengths and identified the channel. Periodic position reports can occur without movement. There is no measured displacement or server-authoritative movement result from this run.

The Box1 comparison supplied a channel `0x00` baseline in its first server frame after the captured `0x0014` readiness. It is state sequence 1, reference 0, and 162 bytes after RLE decoding. Reading the prefix under the client entity layout yields kind `1` and type `130`. Its entity ID matches the explicit message-source ID of the `0x000D` fragment and differs from the transport endpoint ID. The same datagram contains other entity baselines, and Box1 sends a channel `0x42` state record shortly afterward. The complete Box1 entity payload and game data remain in restricted storage. Neither W06 nor this review establishes that other entities or the `0x42` record are required to display the player.

**CONFIRMED — reference.** The pinned client assigns the initialization message source to `m_selfId`. Its entity-channel handler reads kind, ID and type, calls `CreateEntity` for a new channel, applies `ReadUpdate`, and places the matching self entity at the walking camera's committed position and orientation. This agrees with the Box1 identity observation. The reference decoder defines state envelopes, reference bytes and RLE framing. [Client initialization](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L9802) · [Entity handler](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L18083) · [Public state framing](https://github.com/DabDavis/eqoa-server/blob/2a7b6c816f0a8558ca49a7dc67aee50ac4f57a6a/internal/protocol/segment.go#L330)

**INFERRED.** The absence of a self-entity baseline is the leading explanation for the missing avatar. The connection banner is consistent with a quiet successor after readiness. The pinned client checks time since the connection's last arrival against 8,000 ms and zeros walking and camera input while timed out. The exact trigger for the photographed banner was not instrumented. [Client timeout](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L13457) · [Control suppression](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L2575)

## Target for the next lab test

Keep W06's successful entry exchange. Check a single independently authored self-entity baseline linked to the test session's initialization message-source ID. Verify its full field layout against the target reader and decode the envelope and baseline offline. Use the owned lab character information and permitted original-disc resources already present in the client. Do not import Box1's player state or add a nearby entity population. Provide bounded, valid successor traffic and capture whether the connection banner clears. Check for channel acknowledgment and an actor match. If Ellessar is visible and the connection is stable, take F8 at rest, perform one short forward input and record a measurable position change. Persistence remains a separate milestone.

## Evidence and restoration

All 100 helper datagrams matched TAP payload hashes, and 346 recorded input/session/run file references verified. All six restoration flags passed, Technitium returned to Running, the guard was removed, the host uplinks stayed unchanged and the source card and media were preserved. Read-only before/after inventory matched. Both emulators were closed. No follow-up run occurred during this review.

| Restricted artifact | SHA-256 |
| --- | --- |
| `capture1.pcapng` | `f7d5489307ac107278eee541c4711ef739a516319a9c86578dbecc3a2aeefc68` |
| `world-observation.json` | `522fefafecd0b01b7034658234ece433c58daadf70d1cca8e697d15870f91b60` |
| `session-result.json` | `669fad705b52b6274b974a2c8ba62349b383e6b3d2b47211e2ed3ae54b993631` |
| World screenshot | `15991ef241ee176d71fa2861cec194496882a78ade78522544242006e4e82dbc` |

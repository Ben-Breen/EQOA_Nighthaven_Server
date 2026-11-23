# Box1 Elf Rogue world-entry comparison

November 21, 2026. Session `Box1World-20261121T170858338Z`. The operator reported entering the world without an error. No screenshot was taken. Visible placement and camera direction are unrecorded. The operator report and captured client readiness are separate observations.

## Observed exchange

**CONFIRMED — client/protocol, scoped to this Sandstorm-configured Box1 session.** The scoped capture contains a 22-byte client `0x002A` entry request on UDP/10070. After a receipt on the predecessor conversation, the server used a distinct conversation on the same UDP service. Its initial messages were `0x07D1`, `0x0013` and `0x07E0` at reliable sequences 1–3. The server then sent four 1,156-byte `0xFA` fragments at sequences 4–7 and a 648-byte `0xFB` final fragment at sequence 8. The first fragment begins with opcode `0x000D`. Continuation fragment bodies should not be treated as standalone opcode messages.

The first five fragments concatenate to a 5,272-byte initialization candidate, SHA-256 `58f7de32dcd4a23ae3868f54bc6521c898fa2e92d4f6ba89d8f69787da6dd11f`. The same initial reliable fragment sequences recur in the capture. Separate messages follow in the same and subsequent datagrams, including `0x0021`, `0x0046`, `0x0A7B` and `0x0013`. Their presence and order are observed. Which are necessary for lab world entry remains **UNKNOWN**.

### `0x0021` weapon-set record

**CONFIRMED — reference.** The pinned public server calls this `PrepareWeapon`. Its server-to-client writer sends a one-byte set index, a wide name, then two little-endian 32-bit item-pattern references for the main and off hands. `0xFFFFFFFF` denotes an empty hand. The reverse-direction request has the set index and name only. The implementation notes attribute the handler to a later live client and say the stock PS2 disc dispatcher skips this opcode. The inspected original-disc `VIClient::ProcessMessage` has no `0x0021` case. Behavior in Sandstorm's effective patched client remains **UNKNOWN**. [Public gear-set writer and client notes](https://github.com/DabDavis/eqoa-server/blob/2a7b6c816f0a8558ca49a7dc67aee50ac4f57a6a/internal/handlers/gearsets.go#L19-L33) · [Writer](https://github.com/DabDavis/eqoa-server/blob/2a7b6c816f0a8558ca49a7dc67aee50ac4f57a6a/internal/handlers/gearsets.go#L89-L98) · [Original-disc dispatcher analysis](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L9964)

| Offset from opcode | Size | Field |
| --- | --- | --- |
| 0 | 2 | Opcode `0x0021`, little-endian |
| 2 | 1 | Weapon-set index |
| 3 | 4 | Little-endian count `N` of UTF-16 code units |
| 7 | `2N` | UTF-16LE name bytes |
| `7 + 2N` | 4 | Main-hand item-pattern reference |
| `11 + 2N` | 4 | Off-hand item-pattern reference |

**CONFIRMED — client/protocol, scoped observed transmission.** All nine captured copies have reliable sequence 9 and the same 13-byte payload after the opcode. Applying the reference layout yields set `0`, an empty name, and both references `0xFFFFFFFF`, with exact 15-byte consumption including the opcode. These are repeats of one unique record, not nine independent examples. The capture verifies the empty form. A nonempty name and item references retain reference attribution. The record appears after the final `0x000D` fragment in the same datagram and is framed as a separate `0xFB` application message. Its omission alone does not explain W05's failure to reach the preceding initialization parser.

The public reference test independently specifies the same serialization for a nonempty name, including the code-unit count and little-endian pattern references. [Reference wire test](https://github.com/DabDavis/eqoa-server/blob/2a7b6c816f0a8558ca49a7dc67aee50ac4f57a6a/internal/handlers/gearsets_test.go#L246-L263)

After acknowledging through server reliable sequence 16, the client sent `0x07E1` and subsequently `0x0014` (two bytes including opcode), alongside `0x000E`, `0x00C9` and `0x00CA`. Some later channels and state acknowledgements exceed the existing lab decoder. The readiness record was identified in the decoded prefix of a datagram with additional unparsed bytes. No complete decode of that datagram is claimed.

## Initialization prefix and W03 comparison

**INFERRED from the existing field interpretation.** The reconstructed prefix reads as source mode `0`, class `6`, race `1`, level `1`, and world `0`. Position is approximately `(18216.6465, 75.5557, 7294.8218)` and heading/pitch/roll `(-2.9163742, 0, 0)`. That is within about 0.05 horizontal units of Nighthaven's W03 candidate. The next signed-packed value in this layout is `24` at the expected text-set count. Only the 79-byte prefix through that count was checked. Exact byte consumption of all 5,272 bytes, the collection contents and the observed spawn's collision/camera behavior remain **UNKNOWN**.

W03 sent one 252-byte `0x000D` on the existing conversation and observed a transport ACK without readiness. The close agreement of the decoded positions lowers the priority of changing coordinates. The conversation handoff, surrounding messages and nonempty initialization sections are stronger differences to investigate. This comparison does not isolate which differences cause W03's stall. Do not re-use the captured server payload as a fixture. Derive synthetic fixtures from independently verified field structure.

## Provenance, coverage and recovery

Packet capture started before Box1 launched. The filter covers UDP on all ports to and from one previously observed comparison IP. The process trace had 256 Box1 PID-matched events and corroborates both directions on UDP/10070 and UDP/10071. This is endpoint-scoped coverage. The first capture file contains 209 UDP frames. The PktMon conversion labels the interface Ethernet, but the frames expose Wi-Fi LLC/SNAP IPv4 framing. An Ethernet-only parse returned zero UDP until the link framing was checked. Some captured DNS/process events lie outside the payload filter or adapter observation. Full traffic coverage is not claimed.

Box1 exited with code 0. The runner stopped both owned traces, removed its filter, restored the original profile and verified source hashes. Raw evidence remains outside Git. The first preflight attempt had stopped before boot because PktMon shortened the filter name. The successful attempt used a shorter name.

- `game-packets1.pcapng` SHA-256 `1925c07e8a4aedf7b3f748054882a773bb65ead75b607a095e51818638910b16`
- `game-packets2.pcapng` SHA-256 `5a2374f610fb9373dab2d9447f6b30405b3c479821015728737e8ecbb088142f` (no packet blocks)

Next, decode the remainder by section and independently verify the handoff boundaries. Use that evidence alongside the relocated W05 client trace to choose a focused experiment. The comparison provides scoped revival-client behavior, not proof of the original service's requirements.

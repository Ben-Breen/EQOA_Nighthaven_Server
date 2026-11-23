# World position and orientation: offline coordinate check

November 16, 2026. **Static evidence collected; no emulator boot or live exchange.** This narrows the [Elf Rogue spawn candidate](e09-elf-rogue-spawn-candidate-20261116.md). It does not establish successful initialization or safe ground placement.

## Results and scope

| Question | Result | Classification and limit |
| --- | --- | --- |
| World selection | With world-source mode zero, the analyzed client indexes `gWorldInfo[world]` and opens that entry's path. Index `0` identifies `tunaria`, path `data\tunaria.esf`. | **CONFIRMED — reference** for the analyzed control flow; **CONFIRMED — client/protocol**, scoped to the static world-table data checked in the operator's original CLIENT module. No runtime load is claimed. |
| Position order | The player reader takes three consecutive raw four-byte components into position, followed by three into orientation. | **CONFIRMED — reference** from the pinned public analysis, not a newly captured accepted packet. |
| Horizontal and vertical axes | X/Z are horizontal; Y is height, with positive Y upward. Walking initialization sets floor from `pos.y` and up normal `(0,1,0)`; ground rays vary Y while retaining X/Z. | **CONFIRMED — reference** from client-analysis bodies, consistent with the historical server. Target-runtime placement remains untested. |
| Orientation order and units | Heading, pitch, roll; radians. The first orientation float drives heading. | **CONFIRMED — reference** from the reader-to-camera/control chain and HPR trigonometry. |
| Heading direction | With zero pitch: heading `0` points `+Z`; `+pi/2` points `+X`; `-pi/2` points `-X`; `pi` points `-Z`. | **CONFIRMED — reference** for the analyzed formula; direction calculations were checked offline. These are axis directions, not verified geographic compass labels. |
| Pitch/roll at initial placement | Walking `SetLocation` copies position/angles, then explicitly clears pitch and roll and keeps heading. Other orientation consumers must not be assumed to ignore roll. | **CONFIRMED — reference**. The vector HPR function also ignores its roll argument; matrix HPR uses all three. |
| Float representation | Candidate component bytes were encoded/decoded as six little-endian binary32 values. The original bootstrap ELF declares ELF32 little-endian, and the analyzed stream reader copies raw component bytes without swapping. | **CONFIRMED — client/protocol** for the inspected ELF metadata only; **INFERRED** native little-endian binary32 wire encoding from that metadata plus the source chain. Offline packing does not prove packet acceptance. |

The public analysis has provisional names and some unmatched functions. Its repository-wide matching claims were not independently reproduced here. Findings about its bodies remain **CONFIRMED — reference**, even when they are strong client-behavior evidence. They must not be silently promoted to observed behavior across builds, physical hardware or other emulators.

## Source chain

All links pin public analysis revision `e803a6abd9b038c758603dc0f236561906d5530b`:

- [VIPlayer::Read](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/vinetcharacter.cpp#L8): signed-packed world index, then raw position and orientation vectors.
- [VIPlayer layout](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/game.h#L272): position at record offset `0x4C`, HPR at `0x58`; each is a three-component vector.
- [Msg000D completion](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L9822): passes world/position to world loading and position/HPR to the walking camera, then sends readiness `0x0014` after those calls.
- [LoadWorld](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L14653) and [EnterWorld](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L15875): select and stream the world at the supplied position. Nonzero source mode remains a distinct path, not the baseline shortcut.
- [VIWalkCamera::SetLocation](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/viwalkcamera.cpp#L213) forwards to [VIWalkControl::SetLocation](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/viwalkcontrol.cpp#L89), which sets position, floor, up normal and retained heading.
- [UpdateDirections](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/viwalkcontrol.cpp#L401) and [VIVect3::HPR](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/vivect.cpp#L116): forward direction is `(sin(h)*cos(p), -sin(p), cos(h)*cos(p))`; inverse heading uses `atan2(x,z)`. Positive pitch therefore points downward in this convention.
- [Matrix HPR](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/vimatrix44.cpp#L298) includes the third angle; do not generalize the vector helper's roll omission.
- [VIMemStream::Read](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/vimemstream.cpp#L116) copies `size * count` bytes and advances only when enough bytes remain; it performs no component byte swap.

## Direct original-media cross-check and provenance

The existing offline module unpacker was applied to the operator's original `CLIENT.AUT`, without launching PCSX2 or contacting any game/DNAS endpoint. Proprietary derived bytes remain only in protected, EFS-encrypted RawEvidence, outside Git. This used the existing research tool, not Nighthaven server code or a new dependency.

- Artifact ID: `E09-COORD-STATIC-20261116T230137839Z`.
- Original `SLUS_207.44` SHA-256: `40909bc57f83be237a5dbbaef1ca935c98188fddfa4ffc715039e1d3307fdcd2`.
- Original `CLIENT.AUT` SHA-256: `441c49a3e7576317bb9aece337ad9cc6abeb91940fd9bc8dee261344b30c7d58`.
- Derived `CLIENT.snr1`: 1,709,828 bytes; SHA-256 `ad8c8326059d36ae9dfa45c31c2acaed67945ec70c1b19655ad35d5a30d6c1e0`.
- Existing offline `unpack.exe` SHA-256: `1e6a91f9cbcd7f8fdc267f3ab49d8ec7df3c95663e0672649d2ed750e2c6e118`, matching the previously recorded research-tool identity. Both the derived module and report were checked to retain EFS encryption.
- Private verifier: `.nighthaven-e01-lab/research-tools/world-coordinates/verify_coordinate_conventions.py`; public source files and their hashes are tracked in the restricted report, not imported into Nighthaven.
- Restricted `coordinate-static-report.json` SHA-256: `3a523bb6e64f58df3d38193112831d2fbe595941d6e493918a3b243e451071a2`.

The verifier identified the module-local full-word relocations for the `tunaria` name and its world path at image offsets `0x13EDB8/0x13EDBC`. The public symbol labels the table `0x00CF3738`. Their difference gives module base `0x00BB4980`; independently, adding the module's named `client_main` export offset `0x112530` gives `0x00CC6EB0`, agreeing with the pinned symbol list. Thus the table's first entry is corroborated in the supplied media rather than accepted solely from a source comment. This is a static module mapping, not a measurement of the current emulator's load address.

## Candidate for the complete initialization fixture

Use world `0`, position `(18216.6, 75.5557, 7294.82)`, and HPR `(-2.91637, 0, 0)` as an explicit **INFERRED** lab candidate. Position/heading originate in the narrow historical lookup; zero pitch/roll match the reference writer and the analyzed walking initialization. They are not a claim about every original service response.

The six-component candidate fragment encoded as little-endian binary32 is:

```text
33 51 8E 46 | 85 1C 97 42 | 8F F6 E3 45 | CE A5 3A C0 | 00 00 00 00 | 00 00 00 00
     X             Y             Z           heading        pitch          roll
```

Its decoded values are approximately `(18216.599609375, 75.55570220947266, 7294.81982421875, -2.916369915008545, 0, 0)`, the expected binary32 rounding. This is only the position/orientation fragment, not a complete `0x000D` message or a captured golden fixture. The offline encode/decode and direction assertions passed; no client acceptance test was performed.

## Remaining gate

**UNKNOWN:** collision-safe placement at the guild, character foot/height offset, geographical compass mapping, unit scale, original-service exact spawn fidelity, and live acceptance of the complete initialization response. No arbitrary elevation adjustment is selected. Respawn's separate collision-probing behavior must not be assumed to run during ordinary initial placement.

Next measurable step: build and independently consume the complete W02 candidate fixture with this explicit world/transform, exact field order and no trailing bytes. A subsequently authorized isolated run must separately observe parse completion, normal resource loading/readiness and visible ground placement. No unchanged W01 rerun is needed. W02 remains **NOT LAUNCH-READY** until its other preparation checks pass.

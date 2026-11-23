# E09 W07 self avatar, HUD and movement

W07 tests whether the isolated Frontiers client renders Ellessar and accepts local movement after the W06 world-entry exchange. The probe uses the existing owned Elf Rogue and a disposable working card. World and stat values sent in this run are ephemeral.

## Evidence and candidate

- **CONFIRMED — client/protocol, scoped to the captured Frontiers/PCSX2 sessions.** W06 reached client readiness and rendered the world with no visible avatar and a connection warning. The Box1 comparison sent a 162-byte decoded self entity on channel `0x00` whose entity ID matched the initialization message source. It also sent a `0x42` state record. [W06 result](../interpretations/e09-w06-world-rendered-self-entity-missing-20261121.md)
- **CONFIRMED — reference.** The entity reader matches the self entity by ID. The `0x42` reader consumes two 29-entry 32-bit stat arrays and one trailing byte. The HP and Power getters use indices 7–10 of the current-stat array in order of current HP, maximum HP, current Power and maximum Power. [Entity handler](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L18083) · [Stats reader](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L13520) · [Stat accessors](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L10996)
- **NIGHTHAVEN DECISION, experiment only.** After reliable readiness `0x0014`, send an independently encoded `0x00` self baseline using the owned row's model and appearance, plus a `0x42` baseline with synthetic HP 60/80 and Power 15/40. The self entity's health-display byte is 191. Acknowledge bounded, decoded channel-`0x40` position reports on the owned successor and record position-count deltas. These values do not define gameplay defaults or server-authoritative movement.
- **Offline validation.** Package hashes verified. The 108 Python checks, 119 harness checks and eight wrapper fault/recovery checks passed. The parser accepted all 64 saved W06 selected-game datagrams and decoded all 56 position frames with exact sizes. The saved owned character row encoded to 162 bytes. The read-only lab database check passed.

## Live acceptance

1. Enter the world as Ellessar. Wait about ten seconds at rest and take a screenshot. Record avatar visibility, placement, the connection banner and both HUD bars. If exact values are unavailable, compare the bars with the expected proportions of roughly 75% HP and 38% Power.
2. Tap forward once and take another screenshot. Compare position counts against the idle samples and record whether movement was visible.
3. Close the emulator normally. Correlate TAP packets with state sends and acknowledgments, and verify restoration and unchanged database contents.

See the [W07 live result](../interpretations/e09-w07-avatar-hud-movement-20261121.md) for the observed avatar, exact stat displays, client-reported position change and restoration checks.

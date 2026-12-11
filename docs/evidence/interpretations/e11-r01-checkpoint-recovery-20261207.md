# E11-R01 — Saved position recovery after a client interruption

December 7, 2026, America/Chicago. Session `E11-R01-20261207T152829009Z`. The test used the installed Grease-Monkey Release with Frontiers US `EEEE1FCC` in PCSX2 2.8.2.0. Npcap captured established game-world UDP on the same PC. Grease-Monkey used local `nighthaven_test`. The world assembly SHA-256 was `bbffb3f74be2e8cc0a15c7fd13bc7be43c4d46d3aa2e53365389bae4c585596e`.

The runtime account could not see `character_positions` before the operator applied the existing [test-schema migration](../../../deployment/mysql/add_grease_monkey_character_positions.sql). The preflight then verified `SELECT`, `INSERT`, and `UPDATE` on that table and zero saved checkpoints before client launch. The three legs used one owned test character and one server process.

**CONFIRMED — client/protocol**, scoped to this Frontiers/PCSX2 and Grease-Monkey configuration.

| Leg | Observed result | Independent MySQL read |
| --- | --- | --- |
| Save | The client walked from initial spawn and sent `0x09B0` at 9:31:04 a.m. The server acknowledged logout and logged `logout_position_saved`. The saved world, position and heading match the last acknowledged position within state-decoding precision. | Revision 1 committed at 9:31:04.258969 a.m. |
| Move and interrupt | Fresh login loaded the checkpoint. The operator saw the saved spot and walked away. The server acknowledged the new position. Closing PCSX2 while in world produced zero logout messages and zero explicit world-route resets on the captured route. | Revision 2, with the original coordinates, heading, and save timestamp. |
| Fresh recovery | Another PCSX2 boot opened a third world instance. The world initialization coordinates and heading match the saved values exactly in their wire representation. The client acknowledged its avatar and HUD, and the operator confirmed the same saved spot. | Revision 3, with the original coordinates, heading, and save timestamp at entry. |

The final client later performed a normal logout at 9:36:04 a.m. Its separate post-close read verifies a newer save timestamp and the same location and heading. The three phase reads preserve the evidence of the unchanged checkpoint across the interrupted session. Retained session identity, HP and Power recovery, and controlled client packet loss or reordering remain open.

The capture contains 787 decoded world frames across three world instances. Npcap reported zero drops. All three emulator processes, the capture, and the owned world stopped. Both world UDP ports were released, while MySQL and DNS remained running. Raw evidence and checkpoint rows stay encrypted outside Git with operator/SYSTEM access.

| Restricted artifact | SHA-256 |
| --- | --- |
| `world.pcapng` | `5dd12b467722d13b642c78152e050c51521c5568637e578a31057a91915c2d99` |
| `trace-review.json` | `03510b603b6f8c7d4a1602adbe57a22f8f4169b7319ee867ffb7e219b32ee78f` |
| `run-result.json` | `8b0dc5ee75e6940b63ce9b278f3894d6d47d0f9157d82067ee1a3c3e89bd0d29` |
| `checkpoint.json` | `e9ad17f1eae3f572b300eb86aae14c90256cc62a59179550cfa4bd3ebfa2500b` |
| `interrupted.json` | `a9798a0cc30ba2fcaa5415c30ce1838e718ba4780953377c2db368dbfd8d4f34` |
| `recovered.json` | `40e13ab70c2bfed23fdd398c35badd4eb2d90e545b507165f4a1ab9bcb324b9c` |
| `closed.json` | `654d79d51e6fd9b65316d66442724fc8ee322ad9739fffd065303c9fad5b4813` |

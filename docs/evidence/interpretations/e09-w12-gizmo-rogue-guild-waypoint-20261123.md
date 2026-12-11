# W12 Gizmo entered the world and reached the Rogue Guild waypoint

November 23, 2026, America/Chicago. Session `E09-W12-20261123T055725697Z`. Gizmo is the standard Gnome Rogue control.

**CONFIRMED — client/protocol, scoped Frontiers/PCSX2.** Gizmo rendered and sent 214 distinct position reports over 109.039 seconds. Coordinates changed in 177 consecutive sample pairs. The first sample agrees with the lab-supplied world-0 position `(23677.9, 25.3447, 6390.02)` after applying the historical reference's position conversion and the analyzed client's 24-bit quantization scale. The operator then walked Gizmo to the location identified as the Rogue Guild in Klick Anon.

All three F8 screenshots are bracketed by position reports with the same world index and coordinates. At the final screenshot, client position reports at 12:04:07 and 12:04:22 a.m. agree. Gizmo appears on the floor in the doorway view. The screenshots illustrate the location identified by the operator; there is no Start-menu location label in this set.

| Waypoint evidence | Value |
| --- | --- |
| Client position on either side of the final screenshot | World `0`, counts `(12888566, 8416312, 4880847)` |
| Inferred spawn candidate in world coordinates | `X 23655.8623, Y 3.3026, Z 6473.1615` |
| Facing | **UNKNOWN** for a direct spawn |

**NIGHTHAVEN DECISION — candidate only.** Retain the walked-to spot as Gizmo's Rogue Guild spawn candidate. A fresh entry at that transform is required to verify initial floor contact, room placement and facing. The W12 candidate supplied at login was a different position. Keep Gnomercy's starting-location comparison separate from any decision about his faction or appropriate guild.

The first screenshot shows **Connection Problem Detected**. The next screenshot shows the same view with the warning gone. TAP contains a 19.939-second gap between world replies; the warning's exact cause remains open.

All 527 shard datagrams matched TAP, 1,209 restricted manifest references passed, and the seven queried character rows matched the entry-time inventory. PCSX2 closed normally, all six restoration flags passed, and Technitium returned to Running.

| Restricted artifact | SHA-256 |
| --- | --- |
| TAP capture | `61e1f3ffb10f6107413d2559020b16daf1c8d99222170d56ef2b24c5c6883bad` |
| Final Rogue Guild waypoint screenshot | `1343f38e346e6180119224f66ab5d950b57fb0ca28cde0574731dece2c57793c` |

Position ranges come from the read-only historical `Utilities/CoordinateConversions.cs`. Decode with the analyzed `WriteQuantized` scale of `2^24`. The first captured sample anchors the inverse against the known test spawn. The decimal transform is approximate. [Client position writer](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L2268)

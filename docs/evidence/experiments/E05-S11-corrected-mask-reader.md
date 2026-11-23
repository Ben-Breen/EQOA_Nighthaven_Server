# E05-S11 — corrected read-only mask locator

Prepared November 14, 2026. This separately pinned bundle preserves S10 and its inconclusive/invalid result. It does not unlock Gnome Monk, alter naming rules, mutate characters or enter the world. Reach the Gnome class menu and leave the guest open for automatic observation.

## Corrections and evidence

**CONFIRMED — reference.** The pinned PCSX2 UUID implementation returns lowercase CRC text. The corrected reader compares case-insensitively while checking length, terminator and expected CRC. It uses only CRC and aligned memory reads. Its runtime error detail is retained; S10's old generic error is preserved separately.

**CONFIRMED — reference.** Public [VIRaceDef](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/vi.h) has a 64-byte target record, model hashes at offset 8 and class mask at offset 44. This corroborates the locator's layout hypothesis as source evidence, not actual runtime placement. All ten model-hash pairs and masks must match before reporting a candidate. Actual placement and persistence across loads remain UNKNOWN.

The existing observer yields its PINE connection for one bounded read-only scan after character-list delivery, then reconnects. This avoids competing with PCSX2's single-client server. A found candidate still needs corroborating reads before any guarded Gnome-only Monk-bit patch. Server-side acceptance remains a later separately scoped candidate; no global race/class unlock is present.

The cleanup change verifies closure of the recorded owned shard child's sockets, rather than requiring that no other process anywhere holds either port. Process path/start-time ownership checks and exact rule-removal checks remain. Missing child ownership stays conservative, and endpoint-query errors block cleanup. A foreign socket is never stopped or silently treated as owned. Initial startup still refuses occupied game ports. The original DNS console's auxiliary socket role remains unproved; this correction does not establish the prior collision's owner.

Offline readiness: **46 Python tests, four mocked socket-ownership checks, 119 harness checks**, package/hash validation and read-only database readiness pass. These are not live locator/recovery results. Prior operator-reported manual Wi-Fi reset remains a limitation: administratively enabled/Up must not be presented as fully restored connectivity. Review actual post-run network readiness separately without unsolicited external probes.

Raw evidence remains restricted outside Git. Original ISO/card/PNACH and previous bundles remain unchanged. No commits or pushes are included. Subsequent special-NPC needs and the 15-character experimental naming policy remain separate research tracks.

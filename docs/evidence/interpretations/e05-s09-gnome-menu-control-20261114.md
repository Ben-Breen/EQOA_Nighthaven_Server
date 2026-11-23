# E05-S09 — post-deletion reload and standard Gnome menu

Session `E05-S09-20261114T224201597Z`, November 14, 2026 (America/Chicago). The operator authorized further testing. This was explicitly a read-only control, with creation/deletion mutation callbacks disabled, unchanged standard PNACH and disposable card. No nonstandard unlock candidate was applied.

**CONFIRMED — client/protocol**, scoped to this PCSX2 profile. The first screenshot shows the two surviving character entries after a new guest start; the deleted Ogre is absent. The loaded list response equals serialization of the current database rows, which equal S08's survivor after-image. The client acknowledges the list. This completes S08's later-start absence observation.

The operator selected Gnome and reported Monk unavailable. The second screenshot shows Monk greyed out in Choose a Class. This confirms the standard menu restriction in this environment, not the cause or address of the check and not rejection of a submitted nonstandard creation. No creation request was recorded.

**CONFIRMED — reference.** Pinned public [virace.cpp](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/virace.cpp) uses per-race class masks and separate expansion checks. Its Gnome mask is `0x7E41`; setting Monk's class-four bit would produce `0x7E51`. The source describes runtime initialization, so no fixed patch address follows from that constant alone. These are source-derived candidate mechanics, not a verified patch placement.

The helper recorded nine receives, six replies, no rejection and normal closure. All **166 file references** passed size/SHA-256 checks; all recorded restoration flags passed. Screenshots remain restricted outside Git:

| Observation | SHA-256 |
| --- | --- |
| Two survivors after fresh start | `65addb93c472749e354f26031c109e846a1f85dbe55cfba31a03d2cf2dc80d45` |
| Standard Gnome class menu | `29cc095c3d55b642ab7ddfd1b1597e80a31b44ca383e5d6f26176870b3f0b285` |

**UNKNOWN.** Actual race-table placement, record stride, guarded patch placement, menu acceptance of the altered bit, nonstandard submission/storage/rendering and gameplay compatibility. The guest had closed before mask inspection; no runtime mask address was collected. Do not describe this as a Gnome Monk creation attempt or successful unlock.

**NIGHTHAVEN DECISION.** Prepare a separate read-only PINE locator before another observation. A candidate table must match all ten technical race/gender resource-hash pairs and class masks, not merely a lone `0x7E41`. The inferred record layout must be validated by matching and repeat observation. Only scalar technical findings are retained; no RAM dump or write commands. Two synthetic locator tests pass, but live location is unverified. A later isolated candidate may add only Monk's bit for Gnome, retain the standard rollback and independently scope server validation. No game assets, historical content or legacy implementation code are imported; no commit or push occurred.

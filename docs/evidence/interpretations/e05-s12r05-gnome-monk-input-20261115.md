# E05-S12R05 — Gnome Monk unlocked and submitted; not saved

Guest session `E05-S12R05-20261115T030929437Z` ran November 14, 2026 (America/Chicago); reviewed/followed up November 15. Keep it separate from the earlier R05 service-only qualification.

**CONFIRMED — client/protocol**, scoped to this isolated client/profile: the live read-only report found the ten-race fingerprint at `0x004F3FE0` and the Gnome mask at `0x004F40CC` with value **`0x7E51`**. The second screenshot shows a Gnome preview labelled **Level 1 Monk** and a pending Creating Character entry. The capture contains a `0x002B` request with race/class IDs **3/4**, agreeing with that choice. This demonstrates the guarded Gnome Monk menu/selection path and client transmission; it does not establish domain acceptance, saving or world compatibility.

The first creation request is event 11, reliable sequence 3, with an eight-byte ASCII name. All **118 creation events** share one payload and reliable sequence: retransmissions of one submission, not 118 characters. The probe was explicitly capture-only and sent no creation receipt/application success or database write. Retransmissions exhausted its 128-datagram budget; receive 129 produced `Datagram budget exceeded`, followed by harness closure with `Shard probe exited while guest was running`. Preserve **INVALID_OR_BLOCKED** as the overall result while retaining the separately verified unlock/input milestone. Raising the budget alone is not the correction.

Read-only database comparison found the original two surviving characters unchanged, no row matching the submitted input, and the initial list equal to serialization of those rows. The first screenshot shows those two entries. No private submitted name or account/credential identifier is published here. The pending preview is not proof of saved-character rendering after reload.

All **400 inventory references** passed size/SHA-256 checks: eight input, 176 invalid-run and 216 session references, including overlaps. All recorded restoration flags passed; capture ownership cleared, owned host-egress guard removed, host uplink administrative state unchanged, source card preserved, and ISO/PNACH preservation passed. Raw artifacts stay restricted outside Git.

| Restricted artifact | SHA-256 |
| --- | --- |
| Mask readback | `8254ab1a6e691ba294f11973cde274c2c6db2a9c391e00c00d00e09a54125ecd` |
| Initial two-character screen | `65addb93c472749e354f26031c109e846a1f85dbe55cfba31a03d2cf2dc80d45` |
| Pending Gnome Monk screen | `5680d344d6973a58dc9d1061409e6a631dec553db9efaf4ead016b8527f8817b` |
| Shard result | `5f260f684caaf49535216196a5081cf8d6fc4f15c92b99bd1497421b78dd2bb2` |
| Session result | `c3fa995eb2eade282f4798570d78ea7d560d8e898f035381ded2e5591fa96a44` |

**NIGHTHAVEN DECISION — November 15 steering.** Next enable all 15 classes for Gnome only, update matching server validation, and test client-driven save, refreshed listing and fresh-login reload. Other races keep their standard restrictions. A global menu unlock is a later candidate including the distinct Eastern/Western Human checks. No fixed count of three races proves global support; test distinct code paths and retain explicit coverage/unknowns. Model animation, starting locations, trainers, abilities and world behavior remain downstream questions. No new experiment, commit or push was performed during this review.

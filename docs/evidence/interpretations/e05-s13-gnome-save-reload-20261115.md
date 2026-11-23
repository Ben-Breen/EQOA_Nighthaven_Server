# E05-S13 — Gnome Shadowknight save/reload and Gnome Druid save

Reviewed November 15, 2026 (America/Chicago). These are two separate completed guest starts, following the [earlier failed S13 run](e05-s13-short-master-header-20261115.md). Both actual session IDs are **S13**, not S13R02; do not attribute them to the separately prepared R02 bundle. Raw outcomes remain `COLLECTED_PENDING_REVIEW`; this review records scoped acceptance without rewriting them.

## Observed results

**CONFIRMED — client/protocol**, scoped to this patched Frontiers/PCSX2 lab environment:

| Session | Evidence | Accepted milestone |
| --- | --- | --- |
| `E05-S13-20261115T124516310Z` | Event 10 stages creation and records committed readback with no creation error; snapshots grow from two rows to three with both prior rows unchanged. Event 11 acknowledges the refreshed list. Screenshot `20261115064832` shows the new entry selected as Level 1 Shadowknight with a Gnome preview. | Gnome Shadowknight save and refreshed-list rendering |
| `E05-S13-20261115T125004268Z` | A separate guest start loads the three-entry list at event 7, acknowledged at event 8; screenshot `20261115065402` shows the prior Shadowknight selected. Event 10 then commits a Gnome Druid; snapshots grow from three rows to four with all prior rows unchanged. Event 11 acknowledges the refresh; screenshot `20261115065511` shows the Druid selected. | Prior nonstandard Gnome reload; second nonstandard Gnome save and refreshed-list rendering |

Both mask reports observe **`0x7FFF`** at the Gnome mask location, with no reader error. The operator reports all 15 Gnome classes available. Screenshot `20261115065529` corroborates all 15 class entries displayed without the earlier greyed-out restrictions. This establishes menu availability in this environment; it does not establish that every class has been submitted, saved or loaded into the world.

The saved rows carry race/class IDs **3/3** (Shadowknight) and **3/7** (Druid), with experimental persistence profile `frontiers-eeee1fcc-gnome-all15-s13-v1`. These labels are corroborated by the selected-character screenshots. The user identifies the characters as Gnomercy and Allbark; account identifiers, credential data and raw request bodies are omitted here. No new SQL query or database mutation was performed during this review; persistence findings use the saved committed-readback snapshots and protocol reports.

**NIGHTHAVEN DECISION.** The operator accepts Gnomercy's save and fresh-login reload as satisfying the scoped nonstandard save/list/reload milestone. Do not require another run solely to reload Allbark. Allbark's individual fresh-login reload remains **UNKNOWN / not separately tested**, without blocking the accepted milestone. Other races retain standard restrictions; global unlock and world compatibility remain separate future work. No naming-policy change or random-name-generation acceptance is implied.

## Integrity and cleanup

All **184** file references for the first run and **188** for the second passed recorded size/SHA-256 checks across their input, run and session inventories; counts include overlapping references. The four screenshots were visually reviewed in restricted storage. Each helper records **11 receives, eight replies, zero rejected events**, `STOPPED`, closed sockets and no error. Both runs ended by normal operator close without forced exit, and all six recorded restoration flags passed. The latest status additionally records owned egress-guard removal and unchanged host uplinks.

| Restricted artifact | First run SHA-256 | Second run SHA-256 |
| --- | --- | --- |
| Session result | `f1c360a06ba2864438593f068e869b5b976f748e6330b1c63175eacebfb045a6` | `f5b24f8c06e09f9e0aa84c35c4dcd05cb879f70909e601eb5899e55f7d15e52d` |
| Shard helper result | `fae18e38f9c0ed7262c2a257787a75fc6986995a7d77b0cd3e565ed964d4490d` | `f925c088ec515acf31ffbc4938d2a05ffb2d0c5ca9df27d6531949ff84fdd739` |
| Creation after-image | `68950f33e10dffa1c78ece0d9204bd9b2e0463117cbf72d12709561f0109789b` | `87c90cf280de3ddf348908822899f6ef6f6ec6d17159a4851480b31e9007a0b5` |

Raw bytes remain authoritative; decoded comparisons remain separate interpretations. Captures, cards, screenshots and account material remain protected outside Git. This review launched no experiment, changed no runtime code, and performed no commit or push. General reliability, original-hardware compatibility, world entry and universal race/class support remain unverified.

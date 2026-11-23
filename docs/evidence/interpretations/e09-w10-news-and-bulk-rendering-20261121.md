# W10 cleared the News tags and rendered five synthetic NPCs

November 21, 2026, America/Chicago. Session `E09-W10-20261121T234820491Z`.

## Confirmed results

- **CONFIRMED — client/protocol, scoped Frontiers/PCSX2.** The 5:50:36 p.m. **EQOA:Frontiers News** screenshot displays “Welcome to Nighthaven Laboratory.” with no visible tags. TAP contains the exact 118-byte HTTP response with the 35-byte plain-text body. The separate 5:50:02 p.m. Update Messages image shows the unchanged bootstrap message.
- **CONFIRMED — client/protocol, scoped Frontiers/PCSX2.** The client acknowledged all five sequence-one entity baselines on channels 1–5. The 5:51:44 p.m. world screenshot shows Ellessar and five other actors. This verifies concurrent rendering, with one visibly floating Merchant and the group incorrectly placed in the Quest Guide's room. Bulk placement across distinct locations remains unverified.
- **Operator report.** The client allowed movement and displayed a connection warning that cleared when the operator opened the Start menu. The TAP capture yielded 11 decoded position reports over 40.659 seconds, with the same coordinates in all 11 samples. The largest world-reply gap was 22.643 seconds, with one guest world datagram inside that gap. Sustained displacement, a bulk hide/return cycle and the exact cause of the warning remain **UNKNOWN**. The trace later records reliable `0x09B0` and another directory exchange.

The client closed normally. All six restoration checks passed, Technitium returned to Running, all 77 shard datagrams matched TAP and all 304 manifest references matched file sizes and hashes. A read-only query matched the seven character rows checked at entry.

## Placement correction

**NIGHTHAVEN DECISION — operator clarification.** Only the Quest Guide belongs in the current Tethelin entry room. Keep the banker, coachman, merchant and Spirit Master staged for appropriate locations outside that room. The private staging catalog keeps all five rows and selects only the W09-qualified Quest Guide for the entry room. Regression checks verify that records without placement evidence stay inactive and that a banker assigned to the entry room is rejected. The other sites still need individually recorded positions, ground heights and facing. W10 remains a completed rendering experiment; its temporary offsets are unsuitable for an area placement pack.

| Restricted artifact | SHA-256 |
| --- | --- |
| TAP capture | `017b141c57ce678705419e4821e43fc9c2ddbb25aa2edabc2b078f272dd2be53` |
| Session result | `ba041ba4610bd0fb27092feaefe95bd5de5095587527f76c25880430cf986fba` |
| World observation | `c3ab9d64512d2645e5ac9fc1d03a6b43aef073bd81de88f9a32fa40595b5f391` |
| Plain-text News screenshot | `f47d1e12622f4163177397c51ddce6391f80ed45be0cf702ab81a79714a92625` |
| Bulk world screenshot | `0bb6f53a105d4d19f55180876c709bdbd83ee14e50c5259802a67e8886d02a01` |

Raw capture and screenshots remain in restricted lab storage. [Test procedure](../experiments/E09-W10-bulk-npcs-movement-and-news.md)

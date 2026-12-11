# C08 — Coach ledger and adjusted Tethelin landing

December 7, 2026, America/Chicago. Session `C08-Coach-20261208T033338328Z` used the scratch Grease-Monkey build and two temporary coach placements.

**NIGHTHAVEN DECISION**, scoped to this lab trial. The route opens after the same character signs at both stops. The encrypted scratch ledger keys each registration by character ID and stable stop ID. Display names do not participate. Historical coach eligibility, faction rules, and production persistence remain outside this result.

**CONFIRMED — client/protocol**, scoped to Frontiers/PCSX2 and this run. Tethelin offered **Sign the ledger**, then only **Close** before the other stop was registered. Fayspires offered **Sign the ledger** and then **Tethelin** after signing. Two marker files verified that both signatures belonged to the same character.

The client acknowledged the ride to the adjusted Tethelin landing with `0x0049` and `0E`. The first accepted position was within 0.001 horizontal units of the marker. The server acknowledged 200 post-landing movement reports with a maximum horizontal displacement of 25.294 units. This closes the walking check left open in C07.

**Open.** After landing, the trace contains 11 matched Tethelin interaction requests and no Fayspires menu. The scratch implementation skipped all later coach requests after the first queued ride. The corrected scratch build keeps the checkpoint guard and continues handling coach requests. It compiled with zero warnings and errors. At the end of the original run, the correction and ledger survival across a fresh login still required a live check. Reuse the existing signatures, take one ride, then talk to the arrival Coachman to verify the return menu.

All 4,073 capture frames decoded with zero capture drops. The client, capture, and scratch host stopped. The temporary placement catalog was archived with the restricted evidence. Capture SHA-256 `9941b45c0bc549bb85242350c63d16a6dbe613e25c517402815b349d4d5b350d`.

## Corrected live retest

December 7, 2026, America/Chicago. The corrected scratch host started with the two existing signatures. The operator signed in as the same character, saw **Fayspires** at Tethelin without signing again, took the ride, and saw **Tethelin** at Fayspires in the same session. This confirms the two menus and the survival of the scratch registrations across a host restart and fresh login by direct client observation in this Frontiers/PCSX2 setup.

The server log confirms world entry. The retest capture has zero frames because its address filter matched `127.0.0.1` while the prior capture showed traffic on the same-host LAN address, also delivered through the Npcap loopback adapter. The retest therefore supplies no packet-level confirmation. For future checks, scope capture to world UDP on that adapter using the verified endpoint, or the world port when it suffices. Empty capture SHA-256 `2fa2ff810b448c9231800281750e83ec23f05f0176d28788fc2ace2227f3d8da`.

The scratch host and capture stopped, and the temporary placement catalog was archived. This qualifies the two-stop lab pilot. The scratch marker store and unrestricted lab eligibility still need implementation decisions before release.

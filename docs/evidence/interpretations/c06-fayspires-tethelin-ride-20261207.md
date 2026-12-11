# C06 — Fayspires to Tethelin coach ride

December 7, 2026, America/Chicago. Session `C06-Coach-20261208T031224396Z` used the Frontiers/PCSX2 profile, a temporary Fayspires Coachman and a scratch Grease-Monkey build. The Fayspires coach stood at the original C01 stop. The reverse trial landed at the original Tethelin stables marker with the Tethelin Coachman absent.

**CONFIRMED — client/protocol**, scoped to this trip. The Fayspires actor appeared on the wire and the menu offered Tethelin. Selecting it led to a 31-byte `0x00B2` relocation. Frontiers replied with `0x0049` carrying `0E` after about 3.104 seconds. The first acknowledged position was world `0`, X `18424.104`, Y `54.025`, Z `7494.806`, facing `-0.68722` radians. The same session acknowledged 81 post-relocation position reports with up to 10.850 horizontal units of movement from the first report.

The operator noted that the initial landing overlaps the intended Tethelin Coachman position. They marked a separate passenger landing about 7.5 horizontal units away at world `0`, X `18418.317`, Y `54.126`, Z `7499.656`, heading `2.50346` radians. C07 compiles with the adjusted values. A live arrival at the adjusted point and ledger registration remain open. The operator-marked position record SHA-256 is `2dcfa9120c429f66a110c3fc1a5f38fe45dc773f1e8b5f5d0d5c8ca36f91ac25`.

All 2,881 frames decoded with zero capture drops. The scratch server, capture and client stopped, and the temporary catalog was archived. Capture SHA-256 `f662101e7ab25f691159a2ab7b4524d580575637b62dfa269a84401253c8fdbd`.

# W07 rendered Ellessar, displayed HP and Power, and recorded movement

November 21, 2026, America/Chicago. Session `E09-W07-20261121T175827866Z`. The result applies to the isolated Frontiers/PCSX2 profile and the existing, client-created Elf Rogue.

## Client result

**CONFIRMED — client/protocol, scoped to this lab run.** The world screenshot shows Ellessar standing on the room's wooden floor, partially filled HP and Power bars, and no “Connection Problem Detected” banner at the time of capture. The menu screenshot shows Ellessar as a level-one Rogue with Hit Points **60/80**, Power **15/40**, and the location label **Fayspires, Tethelin (W)**. Both numeric displays match the independently generated test values. The location label and apparent floor placement leave the exact Rogue guild room and intended spawn facing open.

The operator reported moving before the world screenshot. There is no pre-movement screenshot. The packet trace supplies the idle reference. After reliable readiness `0x0014` at sequence 2, the client sent its first channel-`0x40` position report and acknowledged both sequence-one baselines, channel `0x00` for the self entity and `0x42` for the HUD stats. Of 52 position frames, two carried full state and 50 used an immediate-prior-state delta. At sequence 26 the reported horizontal position differed from the first sample by `(+309, −751)`, about 812 quantized counts, with zero vertical delta. The result establishes client-reported movement in the test session. Authoritative position validation, replication to a second client, and recovery of saved world or stat state remain untested.

## Capture and restoration

All 148 shard probe datagrams match TAP payloads by direction, port and SHA-256. The probe closed normally after 63 receives and 85 sends, including 51 position-state acknowledgment events. All 445 checked manifest references match their recorded sizes and hashes. All six session restoration flags passed. Host uplinks were unchanged, PCSX2 closed normally, and Technitium returned to Running. A post-run read-only query matched the entry-time inventory across all seven character rows and the queried columns.

| Restricted artifact | SHA-256 |
| --- | --- |
| TAP capture | `a55582865b17c096e6109f78cf7cc2e806a8dda11f1f36287ac24e3ca3e1e1ae` |
| World observation | `9fbfe1c5c90944a6208776976778f9bfb7b52484dc4bac710edf2ed5212a41c2` |
| Session result | `fe84507727c16e1b73651093d240662a477dcee3a1eeda602a183a8f9e35e5c7` |
| World screenshot after movement | `bf5a98954631c94f8fc1856fa3d7446a5bdaf4dc2550a88b8ee32ce1fc5f06b3` |
| Menu screenshot with numeric HP and Power | `29572ab7ef4d2ae6326f87b1d80aff647f02b25a64ffef3ac5b3d725020846a3` |

The [W07 test plan](../experiments/E09-W07-self-avatar-hud.md) records fixture provenance and offline checks. Captures, screenshots, input files and the disposable runtime remain in local lab storage.

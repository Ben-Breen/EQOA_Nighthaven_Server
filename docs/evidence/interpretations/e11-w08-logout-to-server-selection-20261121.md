# W08 logout returned to server selection

November 21, 2026, America/Chicago. Session `E09-W08-20261121T181241905Z`, isolated Frontiers/PCSX2 profile. The [W08 test plan](../experiments/E11-W08-logout-and-fresh-entry.md) used the verified W07 responses and the existing client-created Elf Rogue.

**CONFIRMED — client/protocol, scoped to this run.** Ellessar reached world readiness, the client acknowledged both avatar and HUD baselines, and its position reports changed. The in-game logout sent a two-byte reliable `0x09B0` at sequence 6 on the active world conversation. The lab's existing generic reliable receipt acknowledged through sequence 6. The client then started a new discovery conversation on UDP/10070 with a different instance ID and requested the server list. The screenshot shows **Server Selection** with **Nighthaven — Ready**. The capture shows no post-logout TCP/9735 exchange or further selected-world datagram before normal emulator closure.

This is evidence for exiting the world and returning to the directory within the same client invocation. Whether the client requires an application-level farewell response remains unknown. The operator deferred same-client world reselection. Fresh authentication on a new boot, unexpected-drop handling, reconnect and saved position/stat recovery remain open.

All 78 shard-helper datagrams matched TAP by direction, port and SHA-256. All 306 checked manifest references matched their byte lengths and hashes. The run closed normally, all six restoration flags passed and Technitium returned to Running. A read-only query verified that all seven character rows matched the entry-time inventory across the columns checked.

| Restricted artifact | SHA-256 |
| --- | --- |
| TAP capture | `0a0a31997748b043bc5c5b8eb8dad95a6e3c4a859b1ea4a2262af45a7060bbb7` |
| World observation | `df66cc4bf3cdee7947f9e919ce6fb37a4f2abbb6477d82db1ce5bd27ceefc4e0` |
| Session result | `f3e346c62d4b2b4d1ed9130959c308561fff6a358a42311b2ae6fcbecd060d4e` |
| Server Selection screenshot | `54b602a5c2dad141a649840059b47b5a0396e9ff403f9e4653b013337f09268a` |

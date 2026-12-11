# W13 Scarymoe entered Oggok and reproduced the connection warning

November 23, 2026, America/Chicago. Session `E09-W13-20261123T062021627Z`.

**CONFIRMED — client/protocol, scoped Frontiers/PCSX2.** Scarymoe entered world 1 from the Ogre Warrior reference candidate. The avatar and HUD baselines were acknowledged. The Start menu identifies Scarymoe as a level-one Bard at **Oggok (SE)** and displays the lab values of 60/80 HP and 15/40 Power. The capture contains 35 distinct position reports across 32.461 seconds, with changes between 22 consecutive sample pairs. Screenshots show the Ogre avatar standing and moving through the room. Starting faction, guild assignment and NPC access remain open.

## Connection warning

**CONFIRMED — reference.** The local client analysis draws the warning when the world is loaded, the connection has timed out and the relevant UI flags permit it. The timeout compares the client's clock to the last arrival on the world connection, using 8,000 ms. The lab sends world replies in response to incoming traffic and has no independent idle keepalive. [Warning render condition](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L3180) · [Arrival timeout](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viclient.cpp#L13457)

**CONFIRMED — capture and screenshots.** The warning appeared in the 12:23:40 a.m. screenshot during a roughly 13.1-second interval between server replies. Both sides of the world exchange were quiet during almost all of that interval. The 12:23:50 a.m. screenshot shows the warning gone after traffic resumed. The 12:24:06 a.m. screenshot shows no warning about 1.35 seconds after the last server reply. The warning returns in the 12:24:17 a.m. screenshot, about 12.35 seconds after that reply. No further guest world datagram appears in that final idle stretch.

**INFERRED.** Silence on the active world connection is the leading explanation for the warnings. TAP timestamps measure packets on the interface; they do not show exactly when the game processes one. The cause of the guest's idle transmission pattern is still unknown. Opening Start may change when the banner is drawn or coincide with new traffic. There is no evidence that opening it repairs the connection.

**Next diagnostic.** Compare two controlled idle intervals on the same world fixture, one with the existing behavior and one with bounded server-initiated liveness traffic after verifying the client accepts its exact shape on the active conversation. Capture the world replies, client processing timestamps if available, and screenshots with the game view and Start menu separate. A successful test keeps the banner absent during extended idle and preserves movement and logout.

**W14 candidate.** Use W13 as the baseline, keep its spawn and HP/Power values, and send an empty transport receipt after three seconds of outbound silence on the acknowledged world successor. Stop on logout, reset or the diagnostic send limit. Offline tests cover timing, packet fields and stop conditions. Client acceptance remains open until the run is reviewed. Regeneration is a separate gameplay question. Connection liveness must also work when stats do not change.

All 107 shard datagrams matched TAP, 368 manifest references passed, all seven queried character rows matched the entry-time inventory, and all six restoration flags passed. PCSX2 closed normally and Technitium returned to Running.

| Restricted artifact | SHA-256 |
| --- | --- |
| TAP capture | `6ce38a1cd74c2313594024f04b80ec887e9374b3cc33b9b68cc2c00d61147f63` |
| Location screenshot | `4dd00f621b07afb2adb8fad9621fabd927599f030957b2c984bbc25c4ed939d7` |
| Final warning screenshot | `eff62663713c605c159a74963bbea7df68c28e46491ced740fd571cafa3f1519` |

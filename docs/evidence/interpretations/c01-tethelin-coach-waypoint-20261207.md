# C01 — Tethelin coach waypoint survey

December 7, 2026, America/Chicago. Grease-Monkey, Frontiers US `EEEE1FCC` on PCSX2. Session `C01-Coach-20261207T161134810Z` used a same-host capture of established world UDP.

**CONFIRMED — reference.** The historical Frontiers guide documents Tethelin to Fayspires as a coach route. The town maps place Tethelin’s coach at the stables and show the Fayspires coach at point 10. [Coach routes](https://www.projectreturnhome.com/DownloadFiles/EverQuest-Online-Adventures-Frontiers-Prima.pdf#page=8) · [Tethelin map](https://www.projectreturnhome.com/DownloadFiles/EverQuest-Online-Adventures-Frontiers-Prima.pdf#page=130) · [Fayspires map](https://www.projectreturnhome.com/DownloadFiles/EverQuest-Online-Adventures-Frontiers-Prima.pdf#page=147)

The operator reported the Tethelin Coachman was absent and marked the stables on foot. The server acknowledged ten consecutive matching position reports at world `0`, X `18424.104`, Y `54.126`, Z `7494.808`, heading `-0.68722` radians. This is an operator-marked candidate for the coach's standing position. Actor placement, targeting, dialogue and passenger travel remain open. The private waypoint record `tethelin-stables.json` has SHA-256 `4ec90079f35160a0f90cf5deaa3955c8cae8a8e55b84ce631f2ce35336983ca3`.

The operator continued on foot and marked the Fayspires coach stop. The same world session acknowledged eleven consecutive matching reports at world `0`, X `19478.858`, Y `54.126`, Z `7046.817`, heading `-0.63814` radians. This is a candidate passenger arrival point. Arrival by coach and safe movement after the travel transition still require a separate run. The private record `fayspires-coach-stop.json` has SHA-256 `8341ef44b2bc69b0355f2f224e22099f91b2bd1c8f27ad777b08555de607a1c0`.

All 3,875 captured world frames decoded, and Npcap reported zero capture drops. The client logged out normally at the marked stop. The emulator, capture and test server then stopped. The protected `world.pcapng` SHA-256 is `a2ba4ffe8c727c7b81b0c202c1c2a504d08646f07016a728f077524a9b99d05c`.

**NIGHTHAVEN DECISION.** Qualify Tethelin → Fayspires first. For the separate Fayspires → Tethelin trial, survey the Fayspires Coachman’s standing position and a safe passenger landing spot at the Tethelin stables. The current Fayspires sample is the proposed forward-trip landing spot, and the current Tethelin sample is the proposed Coachman standing position. Qualify the reverse trip by selecting Tethelin, confirming arrival at the stables and walking after landing.

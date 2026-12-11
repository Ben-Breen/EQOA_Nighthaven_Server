# Unconventional starting locations and faction checks

November 22, 2026, America/Chicago. Follow-up after W11. Start with the existing Gnome Shadowknight, Gnomercy, then use the existing Ogre Bard to check a different racial starting area. The standard Elf Rogue remains the known world-entry control. If a candidate site fails, compare against a standard same-race character at that site before assigning the failure to the unconventional combination. [Gnome creation evidence](../interpretations/e05-s13-gnome-save-reload-20261115.md) · [Ogre Bard creation evidence](../interpretations/e05-s14-ogre-bard-save-20261115.md)

## Current evidence

- **CONFIRMED — reference.** Both local historical SQL dumps have 75 default-character rows and zero exact starting rows for Gnome Shadowknight, Gnome Druid or Ogre Bard with origin 0. Both include standard same-race starting transforms that can serve as research candidates. The lab independently supplied Ellessar's starting transform in `0x000D`; its current world-entry fixture is scoped to that specific Elf Rogue. The historical rows cannot establish how unconventional pairings should spawn. [Spawn evidence and table provenance](../interpretations/e09-elf-rogue-spawn-candidate-20261116.md)
- **UNKNOWN.** Which city and safe position Nighthaven should assign these combinations, and how guards, trainers or other services should react. The current synthetic NPCs demonstrate visibility only. They cannot establish hostility, faction eligibility or service access.

## Historical starting cities and coaches

November 30, 2026. **CONFIRMED — reference.** The Frontiers guide's racial starting tables identify 13 settlements across ten races, with separate Human East and West origins. Elf and Western Human starting settlements also depend on class. [Prima's official Frontiers guide, printed pp. 12–14](https://www.projectreturnhome.com/DownloadFiles/EverQuest-Online-Adventures-Frontiers-Prima.pdf)

| Race or origin | Historical starting settlement |
| --- | --- |
| Barbarian | Halas |
| Dark Elf | Neriak |
| Dwarf | Moradhim |
| Elf | Tethelin for Bard, Druid, Ranger and Rogue. Fayspires for Alchemist, Cleric, Enchanter, Magician, Paladin and Wizard. |
| Erudite | Highbourne |
| Gnome | Klick’Anon |
| Halfling | Rivervale |
| Human East | Freeport |
| Human West | Surefall Glade for Druid and Ranger. Qeynos for the other standard Western classes. |
| Ogre | Oggok |
| Troll | Grobb |

**CONFIRMED — reference.** The pinned client masks allow 75 of the 165 race/class/origin combinations when both Human origins and all 15 Frontiers classes are counted. The other 90 combinations yield 180 character variants across the two gender options. Group their spawn rules by race, origin and class where relevant. Check both models at a candidate point for footing and clearance. [Pinned race and origin masks](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/src/virace.cpp#L20-L73)

**Current C# behavior.** Grease-Monkey uses the Klick’Anon-area test point for Gnomes, the Oggok test point for Ogres, and the Tethelin-area Elf Rogue test point for every other race. It has no Human East/West or Elf class-specific spawn rule. The three private load tests qualify their individual candidate points. The other settlements still need grounded positions and a clear walking route. [WorldEntryProfile](../../../server/Nighthaven.World/Discovery/WorldEntryProfile.cs) · [Elf Rogue](../interpretations/e09-w07-avatar-hud-movement-20261121.md) · [Gnome Rogue](../interpretations/e09-w12-gizmo-rogue-guild-waypoint-20261123.md) · [Ogre Bard](../interpretations/e09-w13-scarymoe-oggok-and-idle-warning-20261123.md)

**CONFIRMED — reference.** The guide lists coach service in all 13 starting settlements and describes travel unlocked through the coach ledger. It groups routes into Good and Evil paths, with some towns in both. Qualify an original Nighthaven coach NPC at a fixed, walkable post in each starter settlement. Record the coach's standing position and the passenger arrival point independently. The W10 experiment covers rendering and leaves the Tethelin coach site open. [Frontiers coach guide, printed pp. 7–8](https://www.projectreturnhome.com/DownloadFiles/EverQuest-Online-Adventures-Frontiers-Prima.pdf) · [W10 placement correction](../interpretations/e09-w10-news-and-bulk-rendering-20261121.md#placement-correction)

**Proposed Grease-Monkey policy.** Give custom characters a safe start in their race or origin's home settlement. When a standard guild will not train the character, use a neutral starter inside the same city if the route and basic services are safe. Use a different starting locale only if testing establishes a faction, service-access or lore conflict. Test initial guard reaction, guild or starter access, binding, merchant access and coach ledger use with a standard same-race control. The saved Eastern Human Paladin and Western Human Shadowknight give two focused cases for checking Freeport and Qeynos. [Human-origin creation evidence](../interpretations/e05-s15-human-origins-save-20261115.md)

## Qualification

W12 compares **Gizmo (Gnome Rogue)** first and **Gnomercy (Gnome Shadowknight)** second, in separate boots. Both use the same world-0 candidate from historical default character row 62, with their own appearance and class. The lab checks the selected owned character before sending world data. Capture the Start menu location, visible ground placement and a short walk. The two fixtures passed offline decoding and avatar checks. Faction behavior remains outside W12's fixture.

The [Gizmo result](../interpretations/e09-w12-gizmo-rogue-guild-waypoint-20261123.md) confirms world entry and a walked route to the operator-identified Rogue Guild. The [Gnomercy result](../interpretations/e09-w12-gnomercy-necromancer-guild-waypoint-20261123.md) confirms Gnome Shadowknight world entry and a separate walked-to waypoint near the Necromancer guild. The operator selected that waypoint for the experimental combination's first-spawn candidate. Both direct spawns and faction compatibility remain open.

**Scarymoe (Ogre Bard)** follows. The standard Ogre Warrior reference row 70 uses world index 1, so verify the client resource and routing before trying that candidate. Test additional Human race/class combinations afterward, keeping Eastern and Western origins explicit.

W13 uses source mode `0` and world index `1`. The static client reader resolves this mode through its own world table. The Ogre Warrior reference transform is a lab candidate for Scarymoe; live loading, city label, footing and facing remain to be checked. The offline initializer and avatar checks passed, along with 113 Python checks, 119 harness checks and eight restoration checks. Record world entry, the location label in Start, and a short walk. Faction behavior remains outside this trial.

The [W13 result](../interpretations/e09-w13-scarymoe-oggok-and-idle-warning-20261123.md) confirms Scarymoe's world entry, displayed Oggok (SE) location and movement. It also records a recurring warning after idle traffic gaps.

On November 30, the operator selected Blitzkin for a direct-entry trial at the saved W12 Klick’Anon waypoint. The local C# server applied the character-specific YAML candidate at 6:26:10 p.m. America/Chicago. The client acknowledged the avatar and HUD at 6:26:22 p.m. The operator accepted the landing spot and asked for the character and camera to face the flag for the planned Gnome Shadowknight NPCs. The initial Gnome test heading faced the exit. At 6:28:58 p.m., a new entry applied a 180° turn to `-1.20621` radians. The PCSX2 view showed Blitzkin facing the flag between the torches, and the operator accepted the result. [Saved W12 waypoint](../interpretations/e09-w12-gnomercy-necromancer-guild-waypoint-20261123.md)

1. Confirm the exact owned character row and client model. Determine a candidate position from a standard same-race starting area, and record its source, world, coordinates, ground height and facing. Add one explicit lab entry profile for that character. Require exact ownership and input matching before world entry.
2. Load the candidate and capture the available location label, floor placement and exit route. Verify meaningful horizontal movement. The observed city is the result of the candidate sent by the lab. Keep a distinction between existing evidence and Nighthaven's proposed choice.
3. Observe any visible faction indicator, guard reaction and access to a relevant basic service using a lab that has the necessary faction and interaction behavior. Compare with a standard same-race control. If the lab lacks that behavior, record the faction result as unknown. Keep unverified behavior and test overrides scoped to Grease-Monkey.
4. If testing establishes an unsafe or inaccessible start, evaluate a validated YAML starting-location override keyed by race, class and origin. Prefer one configuration rule for everyone with that combination. Use character persistence when Nighthaven needs to preserve an already assigned starting location or a character-specific exception. Keep the first-start assignment, saved position and faction state distinct. New configuration must never move a returning character away from their saved position. Decide on a schema change only after the test identifies the required per-character data.

Historical city assignments give the intended settlement. The qualification runs establish the spawn point and any custom rule before runtime configuration or persistence changes.

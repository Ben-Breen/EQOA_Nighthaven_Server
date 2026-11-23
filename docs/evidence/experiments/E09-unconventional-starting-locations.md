# Unconventional starting locations and faction checks

November 22, 2026, America/Chicago. Follow-up after W11. Start with the existing Gnome Shadowknight, Gnomercy, then use the existing Ogre Bard to check a different racial starting area. The standard Elf Rogue remains the known world-entry control. If a candidate site fails, compare against a standard same-race character at that site before assigning the failure to the unconventional combination. [Gnome creation evidence](../interpretations/e05-s13-gnome-save-reload-20261115.md) · [Ogre Bard creation evidence](../interpretations/e05-s14-ogre-bard-save-20261115.md)

## Current evidence

- **CONFIRMED — reference.** Both local historical SQL dumps have 75 default-character rows and zero exact starting rows for Gnome Shadowknight, Gnome Druid or Ogre Bard with origin 0. Both include standard same-race starting transforms that can serve as research candidates. The lab independently supplied Ellessar's starting transform in `0x000D`; its current world-entry fixture is scoped to that specific Elf Rogue. The historical rows cannot establish how unconventional pairings should spawn. [Spawn evidence and table provenance](../interpretations/e09-elf-rogue-spawn-candidate-20261116.md)
- **UNKNOWN.** Which city and safe position Nighthaven should assign these combinations, and how guards, trainers or other services should react. The current synthetic NPCs demonstrate visibility only. They cannot establish hostility, faction eligibility or service access.

## Qualification

1. Confirm the exact owned character row and client model. Determine a candidate position from a standard same-race starting area, and record its source, world, coordinates, ground height and facing. Add one explicit lab entry profile for that character. Require exact ownership and input matching before world entry.
2. Load the candidate and capture the available location label, floor placement and exit route. Verify meaningful horizontal movement. The observed city is the result of the candidate sent by the lab. Keep a distinction between existing evidence and Nighthaven's proposed choice.
3. Observe any visible faction indicator, guard reaction and access to a relevant basic service using a lab that has the necessary faction and interaction behavior. Compare with a standard same-race control. If the lab lacks that behavior, record the faction result as unknown. Keep unverified behavior and test overrides scoped to Grease-Monkey.
4. If testing establishes an unsafe or inaccessible start, evaluate a validated YAML starting-location override keyed by race, class and origin. Prefer one configuration rule for everyone with that combination. Use character persistence when Nighthaven needs to preserve an already assigned starting location or a character-specific exception. Keep the first-start assignment, saved position and faction state distinct. New configuration must never move a returning character away from their saved position. Decide on a schema change only after the test identifies the required per-character data.

No starting city, faction rule, configuration key or database migration is selected by this plan.

# Elf Rogue starting-point candidate

November 16, 2026. **Static research only. No guest run, database execution or world-entry success.**

## Candidate and confidence

**CONFIRMED — reference:** the historical `defaultcharacter` row with ID 47 selects race `1` (Elf), class `6` (Rogue), human subtype `0` (Other). Both inspected SQL dumps contain the following technical transform:

| Field | Reference value |
| --- | --- |
| World | `0` (`Tunaria` in the reference enum) |
| X | `18216.6` |
| Y | `75.5557` |
| Z | `7294.82` |
| Facing float | `-2.91637` |

**INFERRED:** this is a useful candidate for Ellessar at Tethelin's Rogue guild. It is not yet **CONFIRMED — client/protocol**, an authenticated original-service spawn, or a verified safe point in the target client. Agreement between the two dumps is a consistency check, not independent corroboration: they belong to the same repository and may share their source.

**CONFIRMED — reference:** a narrowly inspected technical location record for Eterin Nitegazer (NPC row ID 4744) has world `0`, X `18216.3`, Y `75.5547`, Z `7292.77`. Its X/Z distance from the default spawn is approximately `2.071835` reference units and its Y differs by `-0.001`. Combined with the previously documented historical guide identifying Eterin as the starting contact, this supports the guild-area interpretation. An NPC location does not independently prove the player spawn or client collision safety. No NPC content, dialogue, model, inventory or table was imported.

## Source trace

Reference repository HEAD: `95d0f33795732bad94a553bdd058c9430d8ea2ef`. The reference working tree was clean at inspection.

Paths below are relative to that read-only repository, not Nighthaven:

| Source | Relevant evidence |
| --- | --- |
| `docker-sql/eqoabase_schema.sql:221` | `defaultcharacter` column order; row 47 is in the INSERT at line 254 |
| `EQOA_Master.sql:251` | Matching default-character INSERT |
| `docker-sql/eqoabase_schema.sql:472` | NPC technical column order; row 4744 is in the INSERT at line 527 |
| `docker-sql/eqoabase_schema.sql:1071` | `GetDefaultCharacters` selects race/class/subtype/sex, X/Y/Z/facing/speed/world/model and stats; joins models by race |
| `ReturnHome/EQOAProto-C-Sharp/Database/SQL/SQLOperations.cs:62` | Calls that procedure; maps the selected fields into the default-character constructor |
| `ReturnHome/EQOAProto-C-Sharp/Server/EntityObject/Race.cs` and `Class.cs` | Enum mapping for Elf, Other and Rogue |
| `ReturnHome/EQOAProto-C-Sharp/Server/EntityObject/World.cs` | World `0` is named Tunaria |
| `ReturnHome/EQOAProto-C-Sharp/Server/EntityObject/Character/Character.cs:60` | Constructor directly assigns X/Y/Z, facing float and world |
| `ReturnHome/EQOAProto-C-Sharp/Server/Opcodes/Messages/Client/ClientCreateCharacter.cs:54` | Selects and copies a default using race/class/subtype/sex |
| `ReturnHome/EQOAProto-C-Sharp/Server/EntityObject/Character/Character.cs:230` | Initialization writer emits world, X/Y/Z, facing float, then two zero floats |
| `ReturnHome/EQOAProto-C-Sharp/Server/EntityObject/Entity.KineticState.cs:143` | Uses X/Z as its two-dimensional spatial point |
| `ReturnHome/EQOAProto-C-Sharp/Utilities/CoordinateConversions.cs` | Separates X/Z and Y conversion ranges; byte-facing conversion multiplies a signed byte by approximately pi/128 |

SHA-256 of the inspected SQL files:

- `docker-sql/eqoabase_schema.sql`: `16f7abe38fd1453af30ca833069ca5846fb8308f5115b0f8ffc8a90084c2294b`
- `EQOA_Master.sql`: `375b46cec197c60f2a0180719c04f2d0040c936509eb7f21d9d28e894f91ef12`

## Axes, orientation and remaining validation

**INFERRED:** Y is height and X/Z form the horizontal plane, supported by the reference spatial indexing and conversion methods. The facing conversion is consistent with radians, but the default row's facing float is assigned directly, not passed through that byte conversion. Do not apply the byte conversion to `-2.91637`, copy the NPC's separate facing representation, infer a compass bearing, or treat all orientation fields as interchangeable.

**November 16 follow-up:** the [offline coordinate check](e09-coordinate-conventions-20261116.md) corroborates world `0` as Tunaria in the original CLIENT table and traces the public analysis's Y-up, X/Z-horizontal and heading/pitch/roll conventions. Those analyzed function bodies remain reference evidence; no live placement is claimed. Ground/collision height, geographic compass direction and exact original-service spawn fidelity remain **UNKNOWN**. The reference writer's two zero floats are historical behavior; the analyzed walking setup independently clears pitch/roll on placement.

Next validation is bounded: reconcile world/position/orientation consumption against the pinned client analysis used in [W02](../experiments/E09-W02-initialization-contract.md), then include the explicit candidate in a complete independently checked initialization fixture. During a subsequently authorized world-entry test, distinguish parse completion, resource loading, readiness and visible placement. Record whether the player is on solid ground at the intended guild location and facing sensibly. A successful local test can validate this lab spawn without claiming original-service fidelity.

Exact historical compass facing need not block the baseline if the orientation convention is established and a safe facing is explicitly selected as a **NIGHTHAVEN DECISION**. No such replacement is selected here. Do not silently replace a bad location with an arbitrary origin.

This document records only a narrow technical candidate and provenance. It imports no historical dataset or proprietary assets, adopts no historical stats/currency, and changes no runtime, memory card, ISO, database or network configuration. New-character Tunar policy remains zero carried and banked, followed by loading stored balances as specified in W02.

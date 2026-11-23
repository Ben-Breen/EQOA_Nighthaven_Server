# Database and persistence analysis

## Reference technology

**CONFIRMED — reference:** The reference uses `MySqlConnector` (0.69.4) and MariaDB/MySQL SQL. Compose specifies MariaDB 10.2; the schema dump header identifies MariaDB 10.3.37. SQL setup and game code use stored procedures. The checked-in schema uses InnoDB, with mixed `utf8mb4` and `latin1` tables. No ORM is used for ordinary persistence; references include `Z.EntityFramework.Extensions.EFCore`, but the inspected data access shown uses direct `MySqlCommand`/reader calls.

`docker-sql/eqoabase_schema.sql` defines `accountinfo`, `characters`, `charinventory`, `itempattern`, `npcs`, `npcitem`, `quests`, `playerquest`, `spells`, `spellpattern`, `defaultcharacter`, `defaultcharinventory`, `defaultspells`, `hotkeys`, and `weaponhotbar`. `EQOA_Master.sql` overlaps schema/bootstrap content. Stored procedures include account and character CRUD/list/load/save operations, inventory operations, and hotbar/spell/quest access.

## Observed data model

```mermaid
erDiagram
  accountinfo ||--o{ characters : owns
  characters ||--o{ charinventory : has
  itempattern ||--o{ charinventory : defines
  characters ||--o{ spells : learns
  spellpattern ||--o{ spells : defines
  characters ||--o{ hotkeys : configures
  characters ||--o{ weaponhotbar : configures
  characters ||--o{ playerquest : tracks
  quests ||--o{ playerquest : describes
  npcs ||--o{ npcitem : offers_or_drops
  itempattern ||--o{ npcitem : defines
  defaultcharacter ||--o{ defaultcharinventory : starts_with
  itempattern ||--o{ defaultcharinventory : defines
  spellpattern ||--o{ defaultspells : defaults
```

This reflects declared schema constraints where present; the account-to-character relation is a logical/schema column association and not every relationship is enforced with an FK. Inspect the schema before relying on referential guarantees.

| Area | Evidence-based shape | Runtime/persistence note |
|---|---|---|
| Accounts | `accountinfo` has account ID, unique username, password hash field, status, feature/subscription fields and profile fields | Auth server has defaults in client object; account database behavior must be distinguished from returned defaults |
| Characters | `characters` stores account association, name, race/class/model, level/XP, appearance, tunar, stats, world and coordinates, flags and quest JSON/text fields | Character entity is loaded into session; some changes save immediately, but source comments also flag unsaved character changes |
| Inventory | `charinventory` links character/server ID and item pattern, with item ID, quantity, location/slot and durability-like data | Game code has item ID allocation and inventory transaction logic; stacking/rearrangement TODOs exist |
| Item definitions | `itempattern` stores item definitions | Avoid copying copyrighted content; Nighthaven should use clean-room independently authored or technically necessary compatible identifiers/data only |
| NPC/world | `npcs` stores NPC templates/spawn-like data; `npcitem` links NPCs and item patterns | Runtime world managers, map/quad trees and scripts hold behavior/state; exact persistence of mutable NPC state is not established |
| Quests | `quests` plus `playerquest`; character rows also include active/completed quest text/JSON | Duplicated/overlapping representations possible; consistency rules are unknown |
| Abilities | `spellpattern` and per-character `spells`; default spell table | Combat spell execution completeness is partial/unclear |
| UI preferences | `hotkeys`, `weaponhotbar` | Character-owned configuration with FK cascade in schema |
| Combat state | Character HP/power and stats are persisted; no separate combat event/history model is evidenced | Combat persistence and transaction semantics unknown |
| Configuration | Endpoint/game config is in app.config, not shown as DB config | Treat operational config as externalized typed config in Nighthaven |

## Boundaries and concerns

The reference data-access layer exposes concrete MySQL connections and commands into server code. Nighthaven should use repository/transaction interfaces behind application/domain boundaries and database transactions for multi-record operations (character creation plus defaults, purchase/sale, loot claim, quest update). Define ownership, uniqueness, concurrency, and recovery semantics explicitly. Store stable IDs and normalized domain state; avoid serializing arbitrary flags/quest structures as opaque blobs without a migration strategy. Keep protocol byte layouts out of schema types.

## Nighthaven proposal

Nighthaven requires relational persistence. The November 16 operator direction selects **MySQL as the intended Alpha/Beta/Live deployment target**. The production bootstrap targets `nighthaven_prod`, with independent credentials and persistence from the existing `nighthaven_test` schema. Use Nighthaven-owned migrations, explicit ownership and uniqueness constraints, UTC timestamps, transactions for economy and inventory changes, optimistic concurrency where multiple handlers can update one character, and a tested backup and restore process. Static compatible data should have provenance and licensing review. [Production bootstrap](../deployment/mysql/README.md)

The initial production schema records world identity, schema version and the core character identity. The character table uses a world-local unique application name key and an opaque reference to the owning account, with no credential or account provisioning tables in this database. Character creation must establish authorization, normalize the name key and validate catalogue choices in the application. Character updates should advance the revision and write a UTC update timestamp in the same transaction. Full save and load behavior, authentication, and gameplay persistence depend on later protocol and domain decisions.


## Authorized disposable MySQL storage experiment

Grease Monkey uses the existing MySQL schema `nighthaven_test`. The lab scaffold serves the existing experiments. New database qualification uses disposable databases outside that schema. [MySQL lab scripts](../tools/DatabaseLab/mysql/README.md)

## Character currency initialization policy

**NIGHTHAVEN DECISION — operator requirement, November 15:** initialize a new character's carried Tunar and banked Tunar to zero, once. Later loads use the stored values for each balance; reconnect/world entry must preserve them. Creation retries must not overwrite balances on an existing character. Represent missing/uninitialized state explicitly rather than silently treating it as an established zero balance. Deposits and withdrawals must update both balances atomically and preserve the total, with duplicate-safe handling. This records domain requirements without selecting storage column types, currency limits, wire encodings or a production schema, and makes no database changes.

## Test-server and non-test database lifecycle

**NIGHTHAVEN DECISION — November 16:** Grease Monkey is the planned testing-server display name after a successful W02 review. Any reset of `nighthaven_test` for a testing launch requires preserved research evidence and a reviewed backup and reset scope. Alpha/Beta/Live use the dedicated `nighthaven_prod` schema and their own connection credentials. Apply the bootstrap separately on the selected production server. [Post-W02 plan](evidence/experiments/post-w02-test-service-plan.md) · [Production bootstrap](../deployment/mysql/README.md)

For Alpha, take independent logical snapshots of `nighthaven_prod` and `nighthaven_test` and rehearse restoration on a fresh MySQL instance before scheduling a test reset. The runbook covers encrypted off-machine storage, snapshot verification, and the data-only reset of the three current Grease Monkey tables. [Backup and recovery runbook](../deployment/mysql/README.md#alpha-backups)

# Multi-world server architecture

Phase 1 assessment, November 21, 2026. The target is one Nighthaven source repository and one compiled world-server executable. Nighthaven and Grease-Monkey run as independent instances of that executable. Each process owns one world's listeners, policy, sessions, data and lifecycle. The first deliverable after this assessment is the offline configuration layer. Protocol promotion remains subject to the existing evidence gate.

## Repository assessment

| Area | Current evidence | Gap |
| --- | --- | --- |
| Runtime | The tracked project has documentation, a PowerShell bootstrap responder under `tools/ProtocolEvidenceLab` and MySQL lab scripts under `tools/DatabaseLab/mysql`. The `server/`, `tests/` and `deployment/` directories have no tracked server project, executable entry point or production deployment. | A shared process host, configuration loader and production interfaces are new work. [Bootstrap scope](../tools/ProtocolEvidenceLab/README.md) |
| Login and directory | Private disposable lab tooling verifies the lab account flow and advertises one synthetic Nighthaven row. The client displayed that row and attempted the advertised UDP endpoint. In the lab, the game helper uses the saved proof of TCP login and the observed game username. | There is no production login service, registration mechanism, cross-process session binding or demonstrated two-row response. The lab's single-run proof does not supply a production trust model. [Single-entry result](evidence/interpretations/e05-s01-nighthaven-listed-20261114.md) · [Account result](evidence/interpretations/e04-c03-c04-persistence-login-20261110.md) |
| World entry | The private lab proved a successor protocol conversation within the selected world. W07 independently encoded one avatar/HUD update and observed client movement reports. | That successor transition supplies no evidence about routing to a second world or process. Stable world routing, reconnect and persistence remain separate. [W06 handoff evidence](evidence/interpretations/e09-w06-world-rendered-self-entity-missing-20261121.md) · [W07 result](evidence/interpretations/e09-w07-avatar-hud-movement-20261121.md) |
| Character creation | The standard and experimental lab paths distinguish wire catalog bounds, server policy, client menu masks and stored creation inputs. Human East and West have separate client mask paths. | Production policy and data access still need to be implemented behind application/domain contracts. Reuse evidence and independently derived test cases. The disposable all-combinations mode is unsuitable as a production default or an implicit test-world policy. [Standard creation](evidence/interpretations/e05-s06-character-save-20261114.md) · [Human origins](evidence/interpretations/e05-s15-human-origins-save-20261115.md) |
| Persistence | The lab scripts define accounts, credentials and owned characters in `nighthaven_test`. Private lab helpers invoke a fixed Windows MySQL CLI and check the local test identity. MySQL is the stated deployment target. | No production adapter, migration set, world-state schema, backup isolation or shared-account provisioning contract exists. Preserve the known-good lab and keep its rows and credentials outside deployment. [Database boundary](architecture.md#10-persistence-boundary-and-database-evaluation) · [Lab schema](../tools/DatabaseLab/mysql/README.md) |

## Process and identity boundaries

```text
EQOA client
    |
Login and World Directory
    |
    +-- Nighthaven     -> world executable, process A -> production MySQL database
    +-- Grease-Monkey  -> world executable, process B -> testing MySQL database
```

Use a modular monolith within each world process. Keep the existing Transport → Protocol/framing → Application → Domain → Persistence dependency direction and persistence ports. Use a shared login/directory role when the evidence supports it. Keep registration, health and administrative operations private. Processes may share a deployment host and MySQL service while using distinct databases and least-privilege credentials. Neither world process shares mutable game state with the other or relies on the other to start, stop or recover. A launcher or service manager may supervise the two independent process instances.

| Stable world ID | Advertised name | Profile | Creation policy |
| --- | --- | --- | --- |
| `nighthaven` | Nighthaven | `production` | Verified Frontiers restrictions |
| `grease_monkey` | Grease-Monkey preferred, Grease Monkey explicit fallback | `testing` | Verified Frontiers restrictions plus explicitly approved test tuples |

**NIGHTHAVEN DECISION.** Use stable internal IDs for routing, persistence selection, account authorization and observability. A display-name change leaves those bindings, gameplay rules and character ownership intact. Keep internal identity separate from any world-list protocol identifier or terrain world index. Reject duplicate IDs, duplicate active names and listener collisions for assigned endpoints. The directory advertises registered, ready worlds only. Registration associates an authorized world instance with its configured ID and current endpoint. Startup validates configuration before binding. Graceful shutdown first stops admission and withdraws readiness, then drains and persists through the world's own repository before releasing listeners.

**CONFIRMED — client/protocol, scoped Frontiers/PCSX2.** W15 verified both display names. W16 displayed Nighthaven and Grease-Monkey together and routed both selections to distinct TAP endpoints and character lists in one boot. The client displayed Grease-Monkey first despite Nighthaven appearing first in the packet. Nighthaven-first remains the display preference. The sort rule, duplicate-name behavior and production database isolation remain open. [W15 and W16 evidence](evidence/experiments/post-w02-test-service-plan.md)

**UNKNOWN.** A production account-to-world session binding is unresolved. Model the internal authorization handoff with an authenticated account identity, intended world ID, bounded lifetime and replay handling. Verify identity and ownership before any character access. Use interface tests for acceptance, wrong-world selection, expired or reused authorization and restarted world instances. Establish what the original client actually presents at world selection before mapping the interface to the wire. Legacy username, address, an observed port or the lab's proof file alone cannot authorize a world session. Decide account provisioning before reusing the lab's account-to-character foreign-key shape in a shared login topology.

## Configuration contract proposed for Phase 2

Load YAML in this order, from lowest to highest precedence.

1. Built-in defaults for non-sensitive settings.
2. Shared `config/defaults.yaml`.
3. The single named profile from `config/profiles/`.
4. The selected world document from `config/worlds/`.
5. Explicitly mapped environment overrides.
6. Explicitly approved command-line overrides.

World files select one of the reusable `production`, `testing` or `development` profiles. Profile files do not select or inherit other profiles. Merge known maps by key in precedence order and replace an entire list at its declaring layer. Reject duplicate YAML keys, unknown keys, unsupported tags, unrecognized schema versions, wrong types and incompatible values with file/key diagnostics. Require a complete valid configuration after resolution. An environment mapping may allow an operational knob such as log level. Identity, profile, database target and gameplay-policy overrides are outside that mapping and outside the public CLI overrides. Deny production experimental allowlists or unapproved feature flags even when supplied in a syntactically valid file.

| Key | Shape and validation |
| --- | --- |
| `schema_version` | Supported integer, initially `1`. |
| `world_id`, `profile`, `advertised_name` | Required world ID, single registered profile and nonempty display name. Require the protected Nighthaven identity to use production. Normalize comparisons for directory uniqueness independently of displayed text. Validate protocol bounds separately when an evidence-backed advertisement adapter exists. |
| `listener` | Explicit address and port. Validate the address and port range. Validate collisions both when reading a directory inventory and when acquiring exclusive runtime bindings. Advertisement address and any protocol IDs belong to the later evidence-backed directory layer. |
| `database` | MySQL host, port, database name, runtime user and an environment variable reference for the password. Preserve the configured database identity at connection time. Require distinct production and testing database targets and credentials. Run migrations with a separate owner identity. |
| `creation` | Original policy or original plus an explicit list of experimental race, class and origin tuples. Validate catalog bounds, origins, duplicates and expansion entitlements where applicable. Use an empty experimental list for production. |
| `features` | Registered feature keys with Boolean values and safe defaults. Unknown feature keys fail validation. Default staged features to disabled, with production activation controlled by a reviewed release. |
| `logging` | World-scoped destination and level. Include `world_id` in logs and segregate runtime artifacts. Redact secrets, connection data and sensitive player/account details. |

Illustrative mappings for the proposed contract follow. Listener addresses are loopback and the database names, ports and permission grants are examples. These mappings do not provision or start either world.

```yaml
# config/defaults.yaml
schema_version: 1
features: {}
logging:
  level: Information
```

```yaml
# config/profiles/production.yaml
creation:
  policy: original
  experimental_allowlist: []
```

```yaml
# config/profiles/testing.yaml and config/profiles/development.yaml
creation:
  policy: original_plus_allowlist
  experimental_allowlist: []
```

```yaml
# config/worlds/nighthaven.yaml
world_id: nighthaven
profile: production
advertised_name: Nighthaven
listener: { address: 127.0.0.1, port: 10071 }
database:
  host: 127.0.0.1
  port: 3306
  name: nighthaven_prod
  user: nighthaven_world
  password_env: NIGHTHAVEN_WORLD_DB_PASSWORD
logging:
  directory: logs/nighthaven
```

```yaml
# config/worlds/grease-monkey.yaml
world_id: grease_monkey
profile: testing
advertised_name: Grease-Monkey
listener: { address: 127.0.0.1, port: 10072 }
database:
  host: 127.0.0.1
  port: 3306
  name: nighthaven_test
  user: grease_monkey_world
  password_env: GREASE_MONKEY_WORLD_DB_PASSWORD
creation:
  experimental_allowlist:
    - { race: gnome, class: monk, origin: default }
logging:
  directory: logs/grease_monkey
```

Proposed startup commands use the same executable. Both inspection switches exit without binding listeners, resolving secret contents, opening a database connection or starting a guest. Print only redacted resolved values. Startup requires resolvable secrets and readiness checks; never fall back to another database, listener address or profile on error.

```text
nighthaven-world --config config/worlds/nighthaven.yaml
nighthaven-world --config config/worlds/grease-monkey.yaml
nighthaven-world --config config/worlds/grease-monkey.yaml --advertised-name "Grease Monkey"
nighthaven-world --config config/worlds/nighthaven.yaml --validate-config
nighthaven-world --config config/worlds/grease-monkey.yaml --print-effective-config
```

## Persistence, policy and promotion

Scope character identity, name uniqueness and access by the owning world. Confirm the connected MySQL database and runtime identity before readiness. Add transactional writes, independent migrations and a backup/restore test for each target. An accidental testing-to-production mapping or a testing credential with write access to production fails deployment qualification. A shared account ID can support world-local ownership without shared character state. Preserve saved characters across eligibility changes; apply restrictions during creation and preserve the information needed to read and manage previously created records under a deliberate policy. Keep the existing isolated lab intact. Any eventual `nighthaven_test` reset requires approved scope, a tested backup and explicit execution. [Existing reset plan](evidence/experiments/post-w02-test-service-plan.md#reset-before-grease-monkey-opens-for-testing)

Grant Grease-Monkey additional creation tuples only when explicitly configured. The original client can mask race/class choices locally, and expansion availability is a separate compatibility concern. Enable and qualify any client experiment separately for the test environment. Verify production's original matrix server-side regardless of the client's choices.

### NH-FEATURE-001 — Controlled Feature Promotion

Each world resolves its feature flags independently. A feature validated on Grease-Monkey may be promoted individually to Nighthaven. A future registered feature such as `town_notice_board` can use a reviewed definition under `config/features/` once its implementation exists.

Production activation requires all of the following.

1. An approved implementation in the shared repository, passing integration tests and client compatibility verification.
2. Satisfied runtime, configuration, schema and asset dependencies for that specific feature.
3. An approved production release and a separate, explicit, validated change to activate the feature in the production world.
4. A tested rollback or recovery procedure, including any schema or data change. A flag can disable behavior; persistent changes need their own recovery steps.

Promotion never imports testing data, experimental configuration or unrelated feature activations. The production review checks the effective configuration diff and verifies that only the approved feature and dependencies changed. Test independent flag resolution and rejection of an unauthorized production activation before qualifying the release process.

For a feature that affects world-session behavior, attach the [GUTS promotion review](../tools/Nighthaven.Guts/README.md#feature-promotion-review) to the approval record. It links the candidate Release world bundle to the RRTS assertions for NH-E11 and NH-E11-STABILITY and identifies their synthetic coverage. The owner reviews supported-client evidence and the release, configuration and rollback requirements before approving activation.

## Incremental qualification

1. **Architecture assessment.** Inventory current source and experimental dependencies, preserve the existing login and character milestones, and record unresolved protocol contracts.
2. **Configuration foundation.** Add the offline YAML/CLI foundation. Test precedence, malformed YAML, duplicate keys, type errors, redaction, invalid production settings, the fallback display name and world identity invariance. Keep dry runs side-effect free.
3. **Multi-instance execution.** Exercise simultaneous launches of the same binary, exclusive listener ownership, distinct logs, health/readiness, isolated database access, independent restart, graceful shutdown, and one-world failure while the other survives. Qualify failed registrations and failed/missing database or credentials. Start with isolated development targets.
4. **Login and world selection.** Qualify registration and routing through an internal test interface. In an isolated client run, prove two visible entries and independently select each, confirm the actual destination, and test selection with one world unavailable. Test account-to-world binding and replay/error handling before production use.
5. **Policy isolation.** Test all verified standard eligibility paths including the Human origins, reject unsupported production tuples, verify explicit test allowlists and feature flags, and verify saved data stays readable after policy changes. Qualify incompatible clients separately.
6. **Deployment and recovery.** Add development launcher and service-manager examples where useful, operators' migration/backup/recovery instructions, and independent health/readiness and restart checks. Keep automated unit/integration results separate from original-client results.

The development host can include MySQL in readiness and register with the loopback directory. The directory checks its configured world identity and endpoint, then lists the world while its registration lease is active. The testing world Grease Monkey uses the existing `nighthaven_test` MySQL schema. Nighthaven's production bootstrap targets `nighthaven_prod`. [Development quickstart](../README.md#qualify-mysql-readiness-and-world-registration) · [Production bootstrap](../deployment/mysql/README.md)

The Release `--run-world` mode starts one testing or production world per process. It requires MySQL identity and schema checks for readiness and binds on loopback. A Release directory handles lease registration for those profiles when explicitly selected. Managed startup can also gate readiness on the updater and Station service. Original-client world entry remains pending. [Release startup](../README.md#run-a-configured-world-from-the-release-build) · [Managed startup](development/managed-server-startup.md)

On November 22, the Release build passed 20 integration checks on a disposable MySQL 8.4.7 instance. Two worlds reached readiness over TLS with separate schemas and read-only accounts. Missing and rejected credentials, an incorrect schema version, an incorrect world ID, and an outage removed affected worlds from readiness or kept them out of it. The test verified directory withdrawal, lookup and re-registration after recovery. It also applied the `nighthaven_prod` bootstrap and verified that a rerun failed with the original version row intact. [Integration test](../tests/Test-MySqlReadiness.ps1)

### Original-client integration boundary

The opt-in development directory issues single-use grants from a trusted login caller to a selected ready world. Each grant binds the asserted account reference to the active registration lease generation. Lease renewal preserves that generation, while expiry or withdrawal ends it. Redemption and lease changes share the same state lock. The grant expires after ten seconds and the broker's in-memory state is scoped to the directory process. [Development handoff contract](../README.md#qualify-the-development-account-handoff)

The Frontiers PCSX2/TAP experiment verified one visible shard row and a selection attempt to its advertised UDP endpoint. The internal HTTP directory supplies configured endpoints for two worlds. The remaining client qualification needs evidence that both entries display correctly, each selection reaches the registered endpoint, and an unavailable world is handled correctly. The account-to-world session binding and first-flow reliability requirements are still open. Those gaps keep client-facing implementation under the existing protocol evidence gate. [Single-entry result](evidence/interpretations/e05-s01-nighthaven-listed-20261114.md) · [Minimum wire evidence](protocol-evidence-plan.md#minimum-evidence-gates-before-wire-facing-implementation)

Phase 1 records scope and risks. It provides no new live server capability and does not change the evidence or stable Protocol Implementation Gate. [Roadmap](roadmap.md) · [Evidence status](pass5-status.md)

# Nighthaven architecture and research roadmap

This roadmap is ordered to reduce uncertainty before committing to broad game implementation. Each milestone is independently reviewable; experiments should stay disposable until evidence promotes them into the stable core.

## Current checkpoint

[Pass #5 — Client/Protocol Evidence Acquisition](pass5-status.md) is active. W07 verified world entry, Ellessar's avatar and HP/Power display, and client-reported movement in the isolated Frontiers profile. W08 captured in-game logout and return to Server Selection. Same-client reselection is deferred. Fresh login and saved-state recovery remain open. Architecture Gate #2 remains PASS, Evidence Acquisition Gate OPEN, and Protocol Implementation Gate CLOSED.

## Testing-service preparation after world entry

Use the [multi-world assessment](multi-world-architecture.md) for the current naming policy. Test the preferred ASCII display name **Grease-Monkey** and retain **Grease Monkey** as an explicit configuration fallback. The earlier [post-W02 plan](evidence/experiments/post-w02-test-service-plan.md) records the separate plain-text news check. Preserve the working world-entry behavior while checking news and the selectable label independently of multi-entry routing.

Before opening the testing world, prepare and approve a backed-up, narrowly scoped reset of `nighthaven_test`. Preserve current lab state until then. Production uses a separate MySQL database, with the final schema name and deployment work deferred. The full client-driven account and character-creation baseline remains part of release qualification.

## 0. Evidence baseline

- Preserve the read-only reference boundary and this evidence-tagged survey.
- Inventory available public documents and lawfully collected captures; record client revision, emulator/console path, timestamp, and provenance for each capture.
- Create a protocol hypothesis ledger distinguishing CONFIRMED — reference from CONFIRMED — client/protocol, plus INFERRED and UNKNOWN entries with source/capture links.
- Do not import game art, audio, maps, dialogue, or other proprietary content.

## 1. Minimal protocol laboratory

- Build independent packet fixtures from verified observations; test framing, lengths, byte order per field, CRC, reliable/unreliable channels, sequence wrap, acknowledgements and malformed-input handling.
- Create capture replay/diff tooling and structured unknown-message logging with redaction.
- Validate original PS2 client connection, version/authentication path, session establishment, character list, character select and world entry.
- Keep emulator variants as test environments, not required dependencies.

## 2. Stable server skeleton

- The offline, typed YAML configuration and validation CLI is implemented. See the [CLI quickstart](../README.md#world-configuration) and [multi-world implementation phases](multi-world-architecture.md#incremental-qualification). Wire implementation remains subject to the protocol evidence gate.
- The development runner exercises independent host lifecycles with exclusive loopback UDP reservations, loopback HTTP probes and world-scoped logs. The opt-in MySQL probe and loopback directory exercise per-world readiness, failure recovery, and registered endpoint lookup on isolated development targets. [Development quickstart](../README.md#qualify-mysql-readiness-and-world-registration)
- Build one modern .NET world-server executable with explicit Transport, Protocol, Application, Domain, Persistence, Configuration, and Observability boundaries. Qualify one instance, then two independent instances with isolated data and validated world selection.
- Implement one MySQL adapter behind the persistence boundary, separate database credentials and migrations, and backup/restore smoke checks.
- Track **NH-FEATURE-001 — Controlled Feature Promotion** as a release requirement. Each production flag activation needs independent approval, verified dependencies, explicit validated configuration and a tested rollback.

## 3. Session reliability and operations

- Implement configurable global capacity, per-IP limits, one active client per account default, and metrics.
- FIFO admission queue with cancellation/timeouts and observable queue position/age.
- Separate session and connection IDs; implement 600-second configurable reconnect grace only after protocol research establishes rebind behavior; test expiry slot release and FIFO admission.
- Exercise packet loss, duplicate/reordered packets, disconnect/reconnect, process restart, DB outage, and graceful shutdown recovery.
- Block Playable Alpha and the Nighthaven production launch on any unexplained client disconnect. Qualify sustained active play, idle play followed by resumed input, and recovery in the same session after brief packet loss, duplication or reordering. Observe both client behavior and server transport logs. Verify that a real service or network interruption has a diagnosable cause and a tested recovery path.

## 4. First playable vertical slice

- Operator-prioritized first playable path (2026-10-25, reiterated 2026-10-31; experiment order updated 2026-11-14): account login, server selection where established by client evidence, client-driven standard character creation from an empty list, persistence and refreshed-list verification; then the separate race/class compatibility experiment below, before selecting a character for world loading. Capture and validate the exchanges and actual ordering for each transition before implementing that path. A pre-provisioned character does not satisfy the standard creation baseline. Continue with character selection, one test zone, entity visibility/movement, save/load and disconnect; client reconnect remains conditional on supporting evidence.
- Keep combat, items, NPC scripts and content out until each vertical behavior has capture-backed messages and explicit domain rules.

## Pre-world race/class compatibility research

**NIGHTHAVEN DECISION — operator priority, November 14.** Once standard client-driven creation, persistence and refreshed listing work, the separately scoped compatibility experiment investigates enabling all race/class combinations for the target client's playable race/class catalogs, before any first world-loading attempt. This changes research order, not the standard baseline's acceptance criteria or the supported gameplay rules.

The operator subsequently added a character-deletion test after successful creation: verify confirmation, owned-character removal, refreshed listing and persistence across fresh login before advancing to nonstandard combinations and world loading. Supporting all normal client-legal pairs in the creation lab is part of the standard baseline, not the nonstandard-unlock experiment.

Separate client choice restrictions, serialized creation input, server validation, persistence and refreshed-list rendering. Preserve the known-good standard configuration and use disposable candidates with rollback. Begin with a controlled unusual pairing such as Gnome Monk, Troll Bard or Ogre Bard; track the remaining pairings in a compatibility matrix. An unlocked menu or one accepted pairing does not establish that all combinations work. Record untested combinations as UNKNOWN. Before world entry, report what the bounded pass established and what remains unresolved; it need not become an exhaustive gameplay/balance project.

**NIGHTHAVEN DECISION — operator clarification, November 14.** First obtain one good Gnome Monk result: verified menu unlock, client-driven submission, durable save, refreshed display and fresh-login reload. Then prepare a separate global unlock candidate covering all combinations within the existing playable race/class ID catalogs. Include the distinct Human origin checks identified in the pinned reference, rather than assuming a race-table mask change covers them. Keep invalid-ID bounds and independently reviewed expansion handling explicit. Server validation must opt into the same experimental scope; the known-good standard profile remains intact. Global menu availability does not certify every combination's creation, model, starting location, abilities or world compatibility. This does not select Classic/Regular/Chaos rules.

A pre-provisioned character may diagnose loading/display/selection separately, but cannot establish that client-driven creation permits or transmits the combination. World model, animation, ability and gameplay compatibility remain unverified until later tests. Possible Classic, Regular and Chaos variants remain future research/planning tracks; this experiment neither assigns their rules nor adds ruleset architecture.

**Operator research lead, November 14:** unusual race/class pairings may later need independently authored special NPCs or changes to trainers, starting quests, faction access or class-service availability. Establish the actual incompatibility through world tests before deciding that a special NPC is required. No NPC/content implementation, historical dialogue import or new ruleset architecture is included in the current creation experiment.

**Operator priority, November 22.** After W11's walking test, check unconventional starting cities, safe ground placement and faction reactions on existing nonstandard characters. Use the results to decide whether a shared YAML starting-location rule or a character-specific persisted assignment is needed. [Experiment plan](evidence/experiments/E09-unconventional-starting-locations.md)

**NIGHTHAVEN DECISION — November 15 sequencing clarification:** after S12R05 demonstrated Gnome Monk selection/transmission without saving, the next step is Gnome/all 15 classes with matching write-enabled validation, save, refreshed-list and fresh-login checks. Other races retain their standard restrictions. A later global candidate must address the separate Human origin path. There is no arbitrary three-race gate: choose distinct code paths and report actual coverage, without equating a menu unlock or a few examples with universal save/world compatibility.

**NIGHTHAVEN DECISION — November 15 follow-up:** after the successful S14 Ogre Bard save/list and ten-mask readback, test the separate Human East/West restrictions next with [S15](evidence/experiments/E05-S15-human-east-west.md), then proceed to world entry and compatibility. This is the operator's research order; it does not require an exhaustive combination sweep or select gameplay rules.

## 5. Incremental gameplay domains

- **NIGHTHAVEN DECISION — operator requirement, November 14:** once world loading works, prioritize tracking character experience, character levels and class mastery points. Establish client-visible updates and durable save/reload behavior. Mastery-point semantics, experience units/thresholds, field formats and any relationship between these systems remain UNKNOWN pending evidence; do not add speculative schema or progression rules now.
- Also establish persistent carried Tunar and banked currency balances. **Operator clarification, November 15:** new characters start with both balances zero; subsequent loads use stored balances rather than resetting them. Determine remaining bank ownership/scope, units, limits and client update/transfer messages from evidence. Deposits and withdrawals must preserve the total through atomic updates and duplicate-safe retry handling, with client display and save/reload verification. This records currency requirements without implementing banking or choosing speculative fields now.
- **NIGHTHAVEN DECISION — NPC placement priority.** In starting settlements, prioritize quest NPCs, bankers, coachmen, merchants and Spirit Masters wherever those roles are present. Use Eterin Nitegazer as the proposed Tethelin placement pilot. Verify the model and placement before treating that entry as established.
- Add NPC placements in bulk and qualify them by area on Grease-Monkey. Validate stable IDs, model references, coordinates, facing and placement provenance before activation. Keep unresolved rows available for review. For each area, check expected NPCs in the client, ground placement and visibility after leaving and returning. Track placement and visibility separately from quests, banking, travel, merchant services and Spirit Master behavior.
- The current Tethelin entry room is scoped to the Quest Guide. Stage the banker, coachman, merchant and Spirit Master for appropriate locations outside that room, with placement evidence per row. [W10 placement correction](evidence/interpretations/e09-w10-news-and-bulk-rendering-20261121.md#placement-correction)
- Add NPC interactions and a deterministic script boundary after visibility. Track mob camps, movement and respawn separately from the settlement NPC placement work.
- **NIGHTHAVEN DECISION — first coach pilot.** After the live packet-loss trial, use the Tethelin Coachman to test one-way travel to Fayspires on Grease-Monkey. Verify the origin and passenger arrival points, client destination selection and movement after arrival. [Evidence order and acceptance checks](pass5-status.md#remaining-evidence-in-collection-order)
- **NIGHTHAVEN DECISION — coach registration and placement.** After the reverse trip, test the coach ledger with an unregistered character. Verify the initial destination state, registration at the stop, the re-opened menu and persistence across login. Then collect named coach sites in batches, recording each NPC standing point separately from its passenger landing point. A stable coach stop ID identifies each route endpoint and keys an account's ledger entry within that world. The NPC display name is presentation only and may change without affecting either. [Position and placement tools](development/operations-tools.md#grease-monkey-stationary-city-staff)
- **NIGHTHAVEN DECISION â€” next coach surveys.** Extend from the Tethelinâ€“Fayspires pilot by surveying Klick Anon, Neriak, Bobble By Water, and Freeport in that order. Collect both waypoints at all four sites before starting placement tests. Review each standing point, passenger landing, usable route, and eligibility before enabling it. Klick Anon now has a surveyed [coach stand and passenger landing](evidence/interpretations/c09-klick-anon-coach-waypoints-20261207.md). Neriak also has a surveyed [coach stand and passenger landing](evidence/interpretations/c10-neriak-coach-waypoints-20261207.md). Bobble By Water has a surveyed [coach stand and passenger landing](evidence/interpretations/c11-bobble-by-water-coach-waypoints-20261207.md). The surveyed [Freeport coach stand and passenger landing](evidence/interpretations/c12-freeport-coach-waypoints-20261207.md) complete the four-site survey. The surveyed stops are configured in one Grease-Monkey test network. The [operator reported working placements and landings](evidence/interpretations/c14-coach-network-placement-20261208.md) for the stops exercised. Intended routes and faction eligibility remain open. [Muriel's Tea Garden and both Hazinak stops](evidence/interpretations/c13-tea-garden-hazinak-coach-waypoints-20261208.md) also have surveyed waypoints. [Coach network operations](development/operations-tools.md#grease-monkey-coach-travel)
- **NIGHTHAVEN DECISION — Universal Return Home skill.** Make Return Home available to all characters. Send each character to their configured starting spawn until they have a valid saved Spirit Master bind point. Use that bind point once available. The logout checkpoint is used for ordinary re-entry. Verify the Frontiers client action and both destination cases before enabling the skill.
- **RESEARCH OPTION — hidden coach routes.** After testing ordinary coach eligibility and guard reactions for experimental race/class pairings, consider a separate Grease-Monkey travel network with selected out-of-town stops that have a reason to exist in the setting. Test whether alignment, local faction standing, race, or class affects ordinary coach access. Keep gender out of Nighthaven coach eligibility. Treat Human East/West as a travel factor only where evidence shows it matters. A dedicated travel coach could give unusual race/class combinations a route when ordinary stops refuse them. Qualify access and safe arrival for one route before expanding it. Ledger rules and eligibility remain open pending evidence.
- **Nighthaven travel preference.** Keep travel around Tunaria open where practical. Continue using Grease-Monkey's signed-stop network for testing. Add restrictions selectively where route behavior, faction access, or a safe arrival warrants them. The final rules remain open.
- **Spirit Masters follow coaches.** Build a complete settlement-by-settlement catalog and qualify placements in batches. Start with one Spirit Master pilot that verifies visibility, interaction, persistent binding, and respawn at the saved bind point. Then add the remaining sites in batches, recording the NPC stand and respawn point separately.
- Add inventory/equipment/merchant transactions; then loot and death/respawn.
- Add combat/abilities with server-authoritative domain tests; then chat, groups, quests and administrative tooling.
- **HP and Power regeneration** stays open for gameplay testing once the server and combat systems are running. Verify resource recovery and HUD updates there. The W14 idle-liveness test used fixed stats and did not exercise regeneration. [W14 evidence](evidence/interpretations/e09-w14-idle-heartbeat-20261123.md)
- Track [NH-GAME-MENTOR-001 — Mentorship, Mentee Progression, Cooperative Quests, and Fellowship Rewards](feature-requests/NH-GAME-MENTOR-001.md) as a planned gameplay subsystem. Start with registration and partnerships once the server, identity, configuration, and persistence foundations exist. The Fellowship Steward, cooperative quests, reward delivery, and equipment effects follow as their dependencies are verified.
- Track the [15 owner-approved gameplay features](feature-requests/NH-GAME-WORLD-EXPANSION-BACKLOG.md) as planned work. Track [NH-CM-001 — Class Mastery (CM)](feature-requests/NH-GAME-WORLD-EXPANSION-BACKLOG.md#core-frontiers-progression) as core Frontiers gameplay, independently of the level cap and Grand Master Class expansions. Existing priorities and Alpha gates remain unchanged.
- Maintain per-feature protocol coverage and migration/data provenance.

## Observability & Operations

### Verified Game Master authority and duty mode

[NH-SEC-GM-001 — Verified Game Master Authority, Duty Mode, and Secure Command Framework](feature-requests/NH-SEC-GM-001.md) is a foundational feature request for all configured worlds. Implement and verify account-level staff authorization, world-scoped capabilities, explicit duty mode, and auditable moderation before unrestricted public Alpha moderation. The first phase assesses the existing server architecture and documents open questions about command transport and staff presentation in the original EQOA client.

### GM conduct, off-duty mentorship, and reward integrity

[NH-COMMUNITY-001 — GM Conduct, Off-Duty Mentorship, and Reward Integrity](feature-requests/NH-COMMUNITY-001.md) tracks the conduct expected of verified GMs, equal mentorship eligibility and reward rules for off-duty staff, and safeguards that prevent privileged actions from satisfying personal mentorship objectives. Apply the relevant reward restrictions immediately when GM duty begins.

### Deferred: read-only server/service health dashboard

**Status: DEFERRED.** Implement the probes, public status API and dashboard only after the relevant auth/login, gateway, world-instance and selected database components exist and expose verifiable health/readiness telemetry. This requirement does not change the current evidence/protocol gates or the first-playable priority.

Following Axiom's operational philosophy, the system must expose enough state to distinguish healthy, degraded, unavailable and unknown without requiring an operator to guess.

**Acceptance criteria when implementation is activated:**

1. **Status semantics:** Show green **Operational**, yellow **Degraded**, red **Unavailable**, and gray **Unknown** or **Maintenance**, using text labels as well as dots/colors. Unknown and maintenance have distinct labels; unimplemented or unobserved components cannot appear operational. A planned maintenance designation is separate from measured health and retains any measured result alongside the notice.
2. **Independent probes:** Evaluate auth/login, gateway, each world instance, and database dependencies independently, using safe functional/readiness checks appropriate to each component. Process liveness, an open port, or a successful website request alone cannot establish service readiness.
3. **Availability scopes:** Show website/status-hosting health separately from game-backend health, and login availability separately from gateway and per-world availability. Partial outages remain visible; a working website or successful login cannot imply that world entry/play is available.
4. **Timestamps and freshness:** Include UTC observation/publication timestamps and the last successful check for each component. Document and configure freshness limits; missing, expired or unreachable telemetry becomes **Unknown** within the defined limit. Retained last-known results are timestamped and explicitly historical, never presented as current green status.
5. **Measured thresholds and hysteresis:** Derive and document operational/degraded/unavailable thresholds from measured readiness, latency and error-rate baselines. Specify probe cadence, timeouts, failure and recovery counts/windows, and bounded detection/recovery times. Test failure/recovery hysteresis so transient failures do not cause status flapping or indefinitely mask sustained outages.
6. **Sanitized public API:** Serve an allowlisted, read-only status contract containing public component/world identifiers, states, timestamps, notices and available aggregate population. Exclude credentials, private addresses/endpoints, account/session/player details, raw errors and internal diagnostics. Keep probe/management interfaces private and expose no control actions through the dashboard or public API.
7. **Per-world population:** Display aggregate population for each world where reliable telemetry exists, with its observation time and freshness handling. Missing, stale or unsupported counts are explicitly unknown/unavailable, distinguishable from a measured zero; counts do not establish world readiness.
8. **Dashboard resilience:** The dashboard remains loadable and useful during game-backend or telemetry outages, using bounded requests and explicit unavailable/unknown states. Clearly label retained historical data and status-fetch failures instead of failing the whole page or displaying stale green status.
9. **Incident and maintenance notices:** Display notices with affected services/worlds, incident or planned-maintenance labels, UTC start/end times where known, and last-update timestamps. Keep notices distinguishable from probe-derived states and visible during backend outages.
10. **Operational tests:** Demonstrate independent/partial service failures, database dependency loss, degraded latency/error rates, probe timeouts, missing/stale telemetry, failure/recovery hysteresis, and recovery. Verify all state labels/colors, API sanitization and absence of control actions, unknown versus zero population, incident/maintenance notices, and dashboard behavior during backend/status-API outages before acceptance.

## Acceptance gates

1. Every supported message has a field-level source/capture reference and parser/serializer coverage.
2. Unknown or malformed packets are bounded, observable and do not terminate the process.
3. Session state survives transient disconnect in the documented grace window where the verified protocol permits it; slots and queue recover predictably.
4. Persistence operations are transactional and backup/restore is demonstrated.
5. Clean-room content and code provenance review is complete before distribution.


## Deferred content research leads

The operator identified EQOAEmu and Hagley as possible future research assets. EQOAEmu's rumored open-source direction is unverified; available source/content, completeness, provenance and publication terms for both leads must be checked when their work becomes relevant. No research, import, copying or dependency selection is authorized by listing them here. Broader quests, tradeskills, guilds and content work remain downstream of the first playable login/create-character/world-entry path.

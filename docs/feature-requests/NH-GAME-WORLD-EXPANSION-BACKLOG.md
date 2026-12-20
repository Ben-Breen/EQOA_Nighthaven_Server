# Nighthaven gameplay expansion backlog

This register tracks 15 owner-approved features (14 expansions and one core system) for [incremental gameplay development](../roadmap.md#5-incremental-gameplay-domains). Approval covers planning. Grouping the features by purpose leaves implementation priorities, Alpha gates and release timing unchanged. Descriptions are preliminary. Existing specifications govern their respective domains.

## Shared requirements

- Use one shared server codebase with independent, validated YAML settings, persistence and recovery for each world. Reuse gameplay services across features. Dependencies below include planned capabilities and imply no readiness claim.
- Validate experiments independently in Grease-Monkey. Preserve original-client interoperability. Verify interactions, displays and transitions on the original client before relying on them. Keep unverified protocol details open.
- Have the server verify participation, eligibility and reward provenance. Commit each durable claim with its reward and prevent duplicate grants on retry, reconnect or restart. Keep world and character ownership checks in the persistence layer.
- Follow [NH-FEATURE-001](../multi-world-architecture.md#nh-feature-001--controlled-feature-promotion) for each Nighthaven promotion. Require verified dependencies, integration tests, client evidence, release approval, separate production activation and tested rollback. Never copy experimental data or settings into production.

## World events and commerce

### NH-GAME-INVASION-001 — Dynamic Settlement Invasions

- **Status** Owner-approved planned work.
- **Description** Host threats around settlements that players can help defend.
- **Purpose** Give players a reason to revisit towns and cooperate across levels.
- **Dependencies** Settlement placements, spawn and respawn controls, combat credit, event state and recovery of essential NPC services.
- **Open decisions** Which settlements qualify? How should threats scale, end and allow safe access to bankers, coaches and quest NPCs?

### NH-GAME-TRADER-001 — Wandering Merchants and Mysterious Traders

- **Status** Owner-approved planned work.
- **Description** Let traders visit different locations and offer changing selections of goods.
- **Purpose** Reward exploration and bring trade to less traveled regions.
- **Dependencies** NPC movement and visibility, merchant stock, inventory and [NH-E09-CURRENCY](../task-completion-checklist.md#experimental-milestones-and-scoped-acceptance).
- **Open decisions** How are visits discovered? Is stock shared or personal? What happens to an open transaction when a trader leaves?

### NH-GAME-CARAVAN-001 — Caravan Escort and Rescue Events

- **Status** Owner-approved planned work.
- **Description** Let adventurers protect travelers along a route or recover a stranded caravan.
- **Purpose** Turn travel into cooperative objectives with opportunities for players who arrive mid-event.
- **Dependencies** Route validation, NPC movement, encounter state, quests, group participation and durable completion credit. Coordinate with NH-GAME-TRADER-001 where routes overlap.
- **Open decisions** When can players join, what constitutes rescue and how should interruptions affect progress?

### NH-GAME-BOUNTY-001 — Regional Bounty Boards

- **Status** Owner-approved planned work.
- **Description** Publish local objectives through regional boards and verify completed work before payment.
- **Purpose** Help players find relevant activities near their current settlement.
- **Dependencies** Proposed [Town Notice Board](../development/engineering-standards.md#7-extensibility-and-feature-development), regional quest selection, objective evidence and reward claims.
- **Open decisions** Which objectives qualify, how do listings expire and how should groups share credit?

### NH-GAME-STORY-001 — GM-Directed World Storylines

- **Status** Owner-approved planned work.
- **Description** Allow authorized GMs to guide approved story events within a specific world.
- **Purpose** Let players influence an evolving narrative through participation.
- **Dependencies** Quest stages, event persistence, announcements, world-scoped duty checks and protected audit records under [NH-SEC-GM-001](NH-SEC-GM-001.md). Coordinate operator access with [NH-EFR-001](NH-EFR-001.md) and [NH-GM-WEB-001](NH-GM-WEB-001.md).
- **Open decisions** Which transitions require review? How can another GM resume or reverse a story while protecting earned rewards?

### NH-GAME-BOSS-001 — Roaming World Bosses

- **Status** Owner-approved planned work.
- **Description** Let major encounters move through selected regions.
- **Purpose** Encourage scouting and coordination among players who encounter the same threat.
- **Dependencies** Spawn ownership, navigation, combat and threat, group credit, loot distribution and recovery after interruption.
- **Open decisions** Which routes and encounter boundaries are safe? How should resets and competing groups affect eligibility?

### NH-GAME-ARTISAN-001 — Artisan Festivals and Crafting Contracts

- **Status** Owner-approved planned work.
- **Description** Offer regional celebrations where artisans can fulfill requested commissions.
- **Purpose** Give crafting and resource gathering a cooperative role in settlement life.
- **Dependencies** Recipes, item provenance, inventory transfers, contracts, festival scheduling and settlement services. Boards may reuse NH-GAME-BOUNTY-001.
- **Open decisions** Which items qualify? How should partial delivery, shared work and expired orders be handled?

## Characters and communities

### NH-GAME-LORE-001 — Unconventional Race/Class Lore Trials

- **Status** Owner-approved planned work.
- **Description** Explore narrative trials about training outside a character's cultural traditions.
- **Purpose** Give unusual character backgrounds a place in the setting.
- **Dependencies** [NH-E08-RACE-CLASS research](../roadmap.md#pre-world-raceclass-compatibility-research), quest eligibility, character identity, persistence and original-client creation and reload evidence.
- **Open decisions** Which stories fit each pairing? Could a trial ever affect eligibility? Preserve standard Frontiers eligibility in Nighthaven. Any exception requires a separate approved policy change and compatibility evidence.

### NH-GAME-MENTOR-001 — Adventurer Mentorship Rewards

- **Status** Owner-approved planned work under the existing identifier.
- **Description** Track the rewards component of the [authoritative mentorship specification](NH-GAME-MENTOR-001.md) here. That request retains its full title, scope and phased plan.
- **Purpose** Recognize experienced adventurers who help mentees progress through legitimate cooperative play.
- **Dependencies** Follow the specification's [implementation readiness assessment](NH-GAME-MENTOR-001.md#implementation-readiness), [NH-COMMUNITY-001](NH-COMMUNITY-001.md) and [NH-SEC-GM-001](NH-SEC-GM-001.md) for partnership evidence, claims and staff restrictions.
- **Open decisions** Which approved cooperative objectives should supply the first validation cases? Which original-client feedback can demonstrate successful or rejected claims?

### NH-GAME-EXPLORE-001 — Exploration Discoveries and Cartographer Quests

- **Status** Owner-approved planned work.
- **Description** Let players document landmarks and contribute discoveries to cartographer quests.
- **Purpose** Reward curiosity and familiarity with geography beyond combat destinations.
- **Dependencies** Validated positions and travel, stable landmark identities, discovery history, quests and verified NPC dialogue.
- **Open decisions** What proves a visit? Should records belong to characters or accounts? How should assisted travel affect credit?

### NH-GAME-ENV-001 — Regional Environmental Events

- **Status** Owner-approved planned work.
- **Description** Introduce temporary regional conditions that can influence local activities.
- **Purpose** Vary familiar journeys and encourage players to adapt to changing conditions.
- **Dependencies** Regional boundaries, scheduling, encounter rules, supported player notifications and restoration of prior state.
- **Open decisions** Which conditions are legible with existing client capabilities? How should overlapping events and safe routes work?

### NH-GAME-EXPEDITION-001 — Community Milestones and Guild Expeditions

- **Status** Owner-approved planned work.
- **Description** Track collective objectives for a world community or an organized guild expedition.
- **Purpose** Connect individual contributions to shared achievements.
- **Dependencies** Group and guild membership history, contribution records, objective tracking and auditable claims. Reuse [NH-COMMUNITY-001](NH-COMMUNITY-001.md) safeguards where mentorship overlaps.
- **Open decisions** What distinguishes world and guild credit? How do membership changes, late arrivals and repeated contributions affect recognition?

## Core Frontiers progression

### NH-CM-001 — Class Mastery (CM)

- **Status** Owner-approved planned work. This is the existing P1 core gameplay request. Ordinary stat training and GM level grants do not satisfy it.
- **Description** Support the original Class Mastery system on its own. Track earned, available and spent CM points, enforce prerequisites and purchase costs, and persist each character's unlocked mastery choices and effects.
- **Purpose** Let players specialize within their class under the original level cap, even when Level Cap Expansion and Grand Master Classes are both disabled.
- **Dependencies** [NH-E09-PROGRESSION](../task-completion-checklist.md#experimental-milestones-and-scoped-acceptance), [NH-IMPL-003](../task-completion-checklist.md#independent-implementation), authoritative reward accounting, character stats, abilities and [original-client progression evidence](../open-questions.md#post-world-progression-evidence).
- **Open decisions** What unlocks CM, how is XP allocated or converted, and what prerequisites, costs, ranks and effects can be verified for each class? Which choices can Path Rehabilitation change, and how should previously spent points be handled?
- **First acceptance check** Document one verified original-client unlock, prerequisite, award source and cost before designing the ledger. In Grease-Monkey with both expansions off, earn points, purchase an eligible mastery and confirm its effect and displayed balance. Verify a concurrent retry charges once, reject unearned or excessive spending, and confirm the balance and effect survive relog and restart without changing ordinary training points.

## Progression extensions

Both proposals build on **NH-E09-PROGRESSION** in the [development checklist](../task-completion-checklist.md#experimental-milestones-and-scoped-acceptance), the [progression evidence plan](../open-questions.md#post-world-progression-evidence) and **NH-IMPL-003** [character persistence](../task-completion-checklist.md#independent-implementation). Reconcile earned XP, level changes and Class Mastery (CM) earning and spending with the existing gameplay requirements for [core Class Mastery](#core-frontiers-progression), spells (NH-SPELL-001) and items (NH-ITEM-001). Keep ordinary training separate from CM. Path Rehabilitation rules remain open.

Give LCE and GMC separate per-world YAML controls. Validate both disabled, each alone and both together in Grease-Monkey. Test existing characters, concurrent updates, relog, restart and rollback in each applicable configuration. Disabling one feature must preserve earned state and avoid silently activating the other. Review each independently for promotion under NH-FEATURE-001.

### NH-GAME-LCE-001 — Level Cap Expansion (LCE)

- **Status** Owner-approved planned work.
- **Description** Plan progression beyond the original EQOA: Frontiers level cap with a configurable maximum character level and extensible XP curves.
- **Purpose** Support continued advancement alongside higher-level content, equipment, spells, abilities and expanded CM progression.
- **Dependencies** NH-E09-PROGRESSION, backward-compatible character saves, level and XP validation, CM progression, content eligibility and ability unlocks. Research original-client displays, protocol representation limits and save/readback at level boundaries. Verify progression without GMC and check GMC prerequisites when both are active.
- **Open decisions** Which maximum and curves can the original client support? How should a world handle a lowered maximum, existing over-cap saves and CM accrual? A new permanent cap requires owner approval and supporting technical evidence.

### NH-GAME-GMC-001 — Grand Master Class System (GMC)

- **Status** Owner-approved planned work.
- **Description** Propose a specialization tier beyond Master Class, acquired through the Class Mastery system with Master Class prerequisites and configurable CM purchase costs.
- **Purpose** Offer further specialization through expanded CM trees and GMC-specific abilities.
- **Dependencies** NH-E09-PROGRESSION, authoritative CM balances, prerequisite checks, ability grants and persistent GMC identity. Commit purchases and identity changes together. Research original-client selection, display, ability access and reload. Check Path Rehabilitation and class changes against retained identity, prerequisites and spent CM. Support the original cap independently of NH-GAME-LCE-001.
- **Open decisions** Which rehabilitation transitions retain, suspend or refund purchases? How should branches interact with expanded levels? Class names, minimum levels, CM prices, stat bonuses and ability specifications await owner approval.

## Documentation acceptance

Count 15 unique feature identifiers covering NH-CM-001 and all 14 original expansion titles, including one reference to the existing mentorship request. Verify each entry records planned status, purpose, preliminary scope, dependencies, related requests where applicable and open decisions. Check the roadmap and checklist links and preserve existing priorities. Implementation and promotion require separate evidence.

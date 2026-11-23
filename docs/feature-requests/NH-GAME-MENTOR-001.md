# NH-GAME-MENTOR-001 — Mentorship, Mentee Progression, Cooperative Quests, and Fellowship Rewards

- **Status** Proposed feature request
- **Repository** `Ben-Breen/EQOA_Nighthaven_Server`
- **Category** Gameplay / Community / NPCs / Quests / Rewards
- **Priority** Planned gameplay subsystem
- **Scope** Nighthaven, Grease-Monkey, and future configurable world instances

---

## 1. Primary Objective

Design and incrementally implement a modular Mentorship and Mentee system that encourages experienced players to help newcomers learn EverQuest Online Adventures, complete quests, develop their characters, and participate constructively in the game community.

The system SHALL support:

1. Voluntary Mentor and Mentee registration.
2. Mentor/Mentee partnerships.
3. Dedicated Mentorship NPC interactions.
4. Cooperative mentorship quests.
5. Configurable experience bonuses.
6. Quest rewards including tunar, materials, equipment, and special items.
7. Mentorship progression and achievements.
8. Unique equipment effects and defensive healing procs.
9. Server-side reward eligibility and anti-exploitation protections.
10. Structured audit logging and reward provenance.
11. Independent activation and configuration per world instance.
12. Participation by verified Game Masters while off duty.

The objective is to create a rewarding community-driven gameplay system that promotes cooperation, learning, patience, sportsmanship, and respectful communication.

**Mentorship SHALL NOT confer Game Master, moderator, or administrative authority.**

---

## 2. Existing Architecture and Prerequisite Assessment

Before implementing the feature, inspect the current Nighthaven repository.

Identify the existing state of:

- Account and character persistence.
- Character levels and experience calculations.
- Group and party management.
- NPC spawning and interaction.
- Quest definitions, tracking, and completion.
- Inventory and equipment management.
- Tunar and character currency transactions.
- Item attributes and combat effects.
- Damage and healing event processing.
- Game Master authorization and duty mode.
- YAML configuration and ruleset profiles.
- Audit logging and world-instance isolation.

Do not assume these systems already exist or are operational.

Preserve existing functionality and client interoperability evidence.

Where dependencies are incomplete, implement interfaces, domain models, tests, and configuration definitions first.

Do not fabricate EQOA protocol behavior, NPC interaction packets, or client functionality.

Follow `AGENTS.md` and `docs/development/engineering-standards.md` when available.

---

## 3. Mentorship Identity and Eligibility

Implement an independent Mentorship role.

Mentorship status SHALL be separate from:

- Player account identity.
- Game Master authorization.
- GM duty mode.
- Administrative capabilities.
- Earned rewards and inventory ownership.

Suggested states:

| State | Meaning |
|---|---|
| Not Registered | Ordinary player |
| Applicant | Requested Mentor registration |
| Approved Mentor | Eligible to establish mentorship partnerships |
| Active Mentee | Participating in an established mentorship |
| Inactive Mentor | Registration retained, no active mentoring |
| Suspended | Temporarily ineligible |
| Revoked | Mentorship authorization removed |

A character may transition between eligible states according to documented rules.

Mentorship participation must require voluntary acceptance from both parties.

Mentor qualifications should be configurable, potentially considering character level, account standing, prior mentorship activity, and completion of an introductory tutorial or qualifying quest.

Do not hardcode a permanent minimum Mentor level without making it configurable.

Prevent Mentors from obtaining administrative permissions through mentorship enrollment.

---

## 4. Dedicated Mentorship NPC

Implement a reusable NPC definition for a dedicated Mentorship administrator.

**Proposed title:** Fellowship Steward

The advertised NPC name should be configurable and may be changed later.

The NPC SHALL serve as the primary in-game interface for mentorship enrollment, cooperative quests, progress review, and rewards.

### NPC Responsibilities

The Fellowship Steward should support:

- Explaining the Mentorship system.
- Registering eligible Mentors.
- Registering interested Mentees.
- Establishing and terminating partnerships.
- Offering mentorship quests.
- Displaying active quest objectives.
- Checking quest completion.
- Distributing validated rewards.
- Reporting mentorship progress.
- Awarding recognized mentorship achievements.

The NPC should provide useful feedback when requirements are not satisfied.

Examples:

- Mentor level requirement not met.
- Mentee invitation not accepted.
- Quest already completed.
- Reward already claimed.
- Required objectives incomplete.
- Daily reward eligibility exhausted.

### NPC Implementation Requirements

NPC identity, interaction definitions, supported quests, and world placement SHALL be configurable wherever practical.

Use existing verified client interaction mechanisms.

Do not assume custom dialogue interfaces or menus are supported until client compatibility has been established.

Provide safe server-side fallback behavior where possible.

NPC actions must call authoritative application services rather than directly modifying database records.

NPC instances must not retain privileged authority beyond their defined service responsibilities.

---

## 5. Mentor/Mentee Partnership System

Implement persisted mentorship partnerships.

Each partnership should track:

- Unique partnership identifier.
- Mentor account and character identifiers.
- Mentee account and character identifiers.
- World identifier.
- Enrollment timestamp.
- Active/inactive status.
- Eligible quest progress.
- Completion history.
- Reward eligibility and claim history.

Initial implementation may support one active Mentor per Mentee and a configurable maximum number of active Mentees per Mentor.

Support voluntary termination and reassignment through documented rules.

Prevent a partnership from being used simultaneously across unrelated worlds without an explicitly designed cross-world feature.

Mentorship status must survive legitimate disconnections and server restarts.

Accounts must not be permitted to modify partnership ownership through manipulated client messages.

---

## 6. Cooperative Mentorship Quests

Implement mentorship quests as reusable quest definitions.

Initial quest types:

### Hunt

Mentor and Mentee defeat designated enemies while satisfying qualifying participation rules.

### Gather

Players collect designated materials from legitimate gameplay sources.

### Exploration

Players visit specified areas, landmarks, or progression locations.

### Survival and Cooperation

Players complete encounters requiring appropriate teamwork, defense, healing, or other supported class contributions.

### Fellowship Challenge

Players complete a sequence of cooperative objectives culminating in a substantial reward.

Quest definitions should support:

- Unique quest ID.
- Quest name and description.
- Required level range.
- Required partnership status.
- Objective types and quantities.
- Eligible locations or zones.
- Completion conditions.
- Repeatability limits.
- Rewards and reward conditions.
- Applicable ruleset and world restrictions.

Do not design quest completion around damage contribution alone.

Recognize legitimate contributions from support classes, healers, tanks, and other character roles.

Quest progress must be authoritative, persisted, and resilient to reconnects.

---

## 7. Mentorship Experience Bonuses

Implement configurable experience bonuses for eligible mentorship gameplay.

Support both:

- Percentage-based experience modifiers.
- Fixed experience rewards for verified objectives.

Suggested initial experimental cooperative bonus: **5%**.

This is a proposed starting value, not a permanent requirement.

Experience bonuses SHALL:

- Apply only to eligible activities.
- Respect applicable level and progression restrictions.
- Use server-authoritative experience calculations.
- Follow a documented bonus-stacking order.
- Respect configured maximum bonus limits.
- Avoid granting experience repeatedly for duplicate events.
- Remain independently configurable for each world.

A Mentor role alone must not automatically produce unlimited passive XP bonuses.

Support world-specific tuning through YAML.

---

## 8. Mentorship Rewards

The Fellowship Steward SHALL distribute rewards only after authoritative verification of quest completion and player eligibility.

Supported reward categories:

**Experience**
- Fixed quest XP.
- Configurable cooperative XP bonuses.

**Currency**
- Tunar rewards.
- Configurable payout amounts and claim restrictions.

**Materials**
- Crafting resources.
- Consumable supplies.
- Eligible equipment components.

**Equipment**
- Ordinary quest equipment.
- Mentorship-themed equipment.
- Unique items with configurable attributes or triggered effects.

**Recognition**
- Mentorship achievements.
- Reputation progression.
- Cosmetic titles or badges, if supported by the client.

Rewards must be earned through gameplay, not granted automatically because a character possesses Mentor status.

### Reward Integrity

Implement transactional and idempotent reward claims.

Each claim should contain a unique identifier and reference its qualifying quest completion.

Duplicate requests, reconnects, process crashes, and concurrent claims must not produce duplicate rewards.

Maintain enough provenance to determine why an item, XP award, or tunar payment was issued.

If inventory capacity is insufficient, follow a defined safe delivery policy that prevents item loss or duplication.

---

## 9. Specialized Equipment and Triggered Effects

The system SHALL accommodate equipment rewards with unusual, configurable attributes.

One proposed mechanic is inspired by defensive healing items such as the historical Breastplate of the Anointed.

Do not assume the original item's precise behavior or statistics without verifying the relevant source material.

Implement a generic equipment-effect interface capable of representing effects such as:

- Defensive healing procs.
- Damage-triggered effects.
- Conditional resistance bonuses.
- Temporary attribute enhancements.
- Other future server-supported equipment behaviors.

### Proposed New Item

**Breastplate of Fellowship**

A special mentorship reward providing a defensive healing proc.

Proposed experimental effect:

On qualifying incoming damage, calculate:

`healing = min(max_heal, base_heal + floor(damage_taken * healing_ratio))`

Illustrative parameters:

- Base healing: 8 HP.
- Healing ratio: 0.08.
- Maximum healing: 35 HP.
- Trigger chance: configurable.
- Internal cooldown: configurable.

These values are placeholders for balancing and testing.

Required protections:

- Trigger only on explicitly eligible damage events.
- Use actual validated damage after mitigation.
- Prevent recursive triggering.
- Define whether zero-damage hits qualify.
- Prevent effect stacking exploits.
- Validate equipment ownership and equip eligibility.
- Respect applicable world rulesets.
- Test interactions with other defensive effects.

Do not hardcode this one item into the combat engine.

The underlying objective is an extensible effect system capable of supporting additional equipment with distinctive mechanics.

---

## 10. Mentorship Progression and Reputation

Implement a configurable progression framework.

Possible recognition levels:

- Apprentice Mentor
- Recognized Mentor
- Veteran Mentor
- Master Mentor

These are proposed titles and may be changed.

Progression should reflect completed qualifying mentorship activities rather than a simple count of invitations.

The system may track:

- Unique eligible mentorship completions.
- Cooperative quest milestones.
- Mentees successfully assisted.
- Reputation points.
- Achievements and claimed rewards.

Avoid making mentorship recognition an unconditional source of powerful gameplay advantages.

Ensure advancement cannot be trivially farmed through repeated low-value activities.

Mentorship progression must not grant administrative or GM capabilities.

---

## 11. GM Participation and Separation of Duties

Verified Game Masters MAY participate in mentorship activities when off duty.

Requirements:

- GM staff authorization remains separate from mentorship eligibility.
- Off-duty GMs follow the same mentorship requirements as ordinary players.
- GM duty state must not automatically confer mentorship eligibility.
- Personal mentorship rewards cannot be claimed through privileged shortcuts.
- Administrative item creation must not satisfy ordinary quest requirements.
- Privileged teleportation or quest modification must not improperly qualify rewards.
- Relevant official administrative actions must remain auditable.
- Switching off duty must not erase the provenance of earlier GM actions.

Where possible, distinguish official staff characters from ordinary gameplay characters.

On-duty moderation activity should not improperly generate personal mentorship rewards.

---

## 12. Anti-Exploitation and Fairness

Implement protections appropriate to a multiplayer reward system.

Consider:

- Repeated reward claims.
- Duplicate quest completion events.
- Quest completion through administratively spawned items.
- Artificially generated quest targets.
- Account-based reward farming.
- Repeated Mentor/Mentee reassignment.
- Abuse of alternate accounts.
- Unqualified or inactive participation.
- Currency and experience duplication.
- Unauthorized database manipulation.

Use targeted, proportionate safeguards.

Do not require invasive personal identification or excessive surveillance merely to participate in mentorship.

Suspicious activity should be auditable and reviewable without automatically treating all unusual behavior as cheating.

Support configurable reward cooldowns, repeat limits, and eligibility policies.

Mentorship and moderation systems should work together without giving ordinary Mentors GM powers.

---

## 13. Structured Audit Logging

Record significant events including:

```text
mentor.registration.requested
mentor.registration.approved
mentor.registration.revoked
mentor.partnership.created
mentor.partnership.ended
mentor.quest.accepted
mentor.quest.objective.completed
mentor.quest.completed
mentor.reward.eligibility.checked
mentor.reward.claimed
mentor.reward.denied
mentor.reward.granted
mentor.reputation.changed
```

Audit records should include appropriate immutable identifiers, timestamps, world scope, quest references, reward details, outcomes, and correlation IDs.

Keep security-sensitive audit records protected.

Do not expose confidential account information to ordinary players or unauthorized Mentors.

Players should be able to inspect their own mentorship progress, reward eligibility, and relevant reward history.

---

## 14. YAML Configuration and World Isolation

The Mentorship subsystem SHALL be independently configurable per world through validated YAML profiles.

Example proposed configuration:

```yaml
mentorship:
  enabled: true

  registration:
    mentor_min_level: 30
    require_mutual_consent: true
    require_approval: true

  partnerships:
    max_active_mentees_per_mentor: 3

  experience:
    cooperative_bonus_percent: 5
    require_qualifying_activity: true

  quests:
    enabled: true
    allow_repeatable_quests: true

  rewards:
    tunar_enabled: true
    materials_enabled: true
    equipment_enabled: true
    enforce_unique_claims: true

  progression:
    reputation_enabled: true

  npc:
    id: fellowship_steward
    display_name: "Fellowship Steward"
```

Values and schema are illustrative.

Nighthaven may use verified production reward settings.

Grease-Monkey may enable experimental quests, equipment, and reward calculations.

Future Classic or alternative-ruleset worlds may disable or modify mentorship functionality.

Do not automatically transfer mentorship progress, currency, items, or character data between worlds.

Configuration changes must not bypass server-side reward validation.

---

## 15. Performance and Extensibility

Design mentorship logic as a modular gameplay subsystem.

Use appropriate boundaries between:

- NPC interaction.
- Partnership management.
- Quest tracking.
- XP calculation.
- Reward authorization.
- Inventory transactions.
- Equipment effects.
- Persistent storage.
- Audit logging.

Do not create an independent, incompatible quest or reward engine when an extensible existing system can be reused.

Avoid unnecessary polling and repeated database queries.

Prefer event-driven updates when supported by the current architecture.

Optimization should follow the repository's engineering standards.

Do not introduce complex abstractions or speculative optimization without justification.

Maintain predictable resource consumption under concurrent mentorship activity.

---

## 16. Testing and Acceptance Criteria

Implement automated tests covering:

- Eligible and ineligible Mentor registration.
- Mutual partnership consent.
- Duplicate and conflicting partnerships.
- Partnership persistence across restart.
- Valid and invalid NPC interaction requests.
- Hunt and Gather quest completion.
- Contribution from different character roles.
- Quest objective duplication attempts.
- Correct XP and tunar reward calculations.
- Inventory and reward delivery failures.
- Duplicate and concurrent reward claims.
- Distinct world reward policies.
- Special equipment proc calculations.
- Recursive effect prevention.
- Mentor reputation progression.
- GM off-duty participation.
- Improper administrative reward acquisition.
- Reward audit provenance.
- Unauthorized reward requests.

Where client functionality is required, distinguish automated server tests from actual EQOA client compatibility tests.

A successful build alone does not establish gameplay correctness.

---

## 17. Incremental Implementation Plan

### Phase 1 — Requirements and dependency assessment

Inspect the repository and document implementation prerequisites.

Identify any missing gameplay systems.

### Phase 2 — Core mentorship domain

Implement Mentor/Mentee registration, eligibility, partnership persistence, and applicable tests.

### Phase 3 — Fellowship Steward NPC

Create the NPC definition, server-side interaction contracts, and verified compatible interaction behavior.

### Phase 4 — Cooperative quests

Implement initial Hunt and Gather mentorship quests using reusable quest infrastructure.

### Phase 5 — Reward processing

Implement validated XP, tunar, materials, and ordinary equipment rewards with duplicate-claim protection.

### Phase 6 — Equipment effects

Implement a generic triggered-effect foundation and the proposed Breastplate of Fellowship.

### Phase 7 — Mentorship progression

Implement reputation, achievements, and optional recognition rewards.

### Phase 8 — Security and integration verification

Validate GM separation, world isolation, anti-exploitation measures, performance, and original-client compatibility.

Each phase should preserve a consistently buildable application.

Do not prematurely implement dependent gameplay features when required foundations are missing.

---

## 18. Deliverables

Provide:

1. Mentorship subsystem architecture.
2. Mentor/Mentee persistence model.
3. Partnership eligibility and lifecycle rules.
4. Fellowship Steward NPC definition.
5. Initial Hunt and Gather mentorship quests.
6. Reward calculation and delivery interfaces.
7. Specialized equipment effect framework.
8. YAML configuration examples.
9. Audit event definitions.
10. Automated tests and validation results.
11. Documentation of unresolved client limitations.
12. A summary of implemented versus planned functionality.

At task completion, report actual changed files, build results, test results, architectural decisions, limitations, and the next appropriate development milestone.

---

## 19. Non-Negotiable Design Principles

1. Mentorship is voluntary and community-oriented.
2. Mentorship status never grants GM authority.
3. Rewards must be earned and server-verified.
4. GM participation must remain fair and accountable.
5. Quest and equipment systems must be modular.
6. Reward duplication and unauthorized grants must be prevented.
7. World instances retain independent gameplay policies and persistence.
8. Client compatibility must be demonstrated, not assumed.
9. Existing stable functionality must be preserved.
10. Development must remain incremental, testable, and maintainable.

---

## Final Engineering Directive

**Build a modular Mentorship system that rewards genuine cooperation, supports configurable community-focused quests, and introduces extensible equipment and progression mechanics without compromising game balance, security, or server stability.**

The Fellowship Steward NPC should act as the in-game entry point for this system.

Mentorship must complement the Game Master system while remaining completely independent of administrative authority.

The ultimate goal is a community where experienced players are encouraged to help new adventurers develop into capable, respectful members of the world—and eventually become Mentors themselves.

---

## Implementation readiness

### Phase 1 prerequisite assessment

The Nighthaven checkout has no buildable world-server project or gameplay test project under `server/` or `tests/`. The MySQL lab scaffold covers account identity and owned character rows. Lab world-entry evidence covers avatar and HUD display and client-reported movement in one profile. Production account and session binding, character persistence, and validated per-world YAML are still foundational work. [MySQL lab scaffold](../../tools/DatabaseLab/mysql/README.md) · [Multi-world assessment](../multi-world-architecture.md#repository-assessment) · [Current roadmap checkpoint](../roadmap.md#current-checkpoint)

| Mentorship capability | Prerequisites for implementation |
| --- | --- |
| Registration and partnerships | Buildable server and test projects, authenticated account and character identity, stable world IDs, a transactional persistence interface, and configurable eligibility backed by authoritative progression and account standing. |
| Fellowship Steward and cooperative quests | Verified original-client NPC interaction and feedback, reusable quest tracking, and authoritative party, combat, and item-acquisition events for the initial Hunt and Gather quests. |
| XP, tunar, and equipment rewards | Authoritative progression and wallet updates, inventory delivery, and a durable claim record committed with its reward. The roadmap tracks progression, currency, and inventory as separate foundations. [Gameplay roadmap](../roadmap.md#5-incremental-gameplay-domains) |
| Defensive healing and recognition | Validated damage and healing events, an equipment-effects interface, and client evidence for any visible proc effects, titles, or badges. |
| Off-duty GM participation and audit | Session-scoped duty state, protected audit records, and reward provenance. Apply the relevant reward restrictions as soon as GM duty begins and retain the provenance of prior privileged actions after duty ends. [GM security](NH-SEC-GM-001.md#12-separation-of-staff-authority-mentorship-and-rewards) · [GM conduct and reward integrity](NH-COMMUNITY-001.md) |

Once the buildable server and test projects and the identity, configuration, and persistence interfaces exist, begin phase 2 with the server-side registration and partnership lifecycle. Verify mutual consent, ownership, world isolation, conflicts, and persistence across restart before wiring in the Fellowship Steward. Client interaction and reward delivery follow in their planned phases.

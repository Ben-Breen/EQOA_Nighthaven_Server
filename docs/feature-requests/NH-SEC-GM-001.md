# NH-SEC-GM-001 — Verified Game Master Authority, Duty Mode, and Secure Command Framework

- **Status** Proposed feature request
- **Project** Ben-Breen/EQOA_Nighthaven_Server
- **Category** Security Architecture / Server Administration / Community Moderation
- **Priority** Foundational — implement before unrestricted public Alpha moderation
- **Scope** All configured world-server instances

## 1. Primary Objective

Design and incrementally implement Game Master identity, duty mode, and command authorization as a first-class security subsystem within the Nighthaven server application.

Game Masters SHALL NOT be implemented merely as ordinary characters possessing hidden slash commands, special character names, or client-side administrative flags.

The server MUST distinguish between:

Verified staff account identity.

Assigned staff roles and capabilities.

Active GM duty state.

Server-controlled staff identification and presentation.

Authorized privileged command execution.

Protected audit records and administrative accountability.

A player's name, equipment, appearance, chat messages, or client-provided properties SHALL NEVER independently establish or grant GM authority.

This security architecture must apply consistently to Nighthaven, Grease-Monkey, and any future independently configured worlds.

## 2. Repository Inspection and Implementation Constraints

Before implementation:

Inspect existing authentication, account, session, character, chat, and command-handling code.

Identify existing privilege checks, administrative interfaces, and relevant database structures.

Review AGENTS.md, docs/architecture.md, and docs/development/engineering-standards.md when present.

Identify unresolved original EQOA client protocol limitations.

Preserve existing working features and verified protocol behavior.

Reuse established subsystem boundaries wherever practical.

If referenced engineering documents are missing, report that condition rather than assuming their contents.

Do not rewrite unrelated server functionality.

Implement in focused, independently buildable and testable increments.

Do not claim a security control or original-client interaction works unless it has been verified.

## 3. Architectural Requirements

The project SHALL preserve:

One shared, non-forked GitHub codebase.

One common world-server executable implementation.

Independently executing world-server processes.

Reusable YAML configuration profiles.

Stable world identifiers.

Independent character and world persistence.

Explicit world-scoped authorization.

GM security logic must be shared across world-server implementations rather than duplicated in individual world configurations.

A central, protected staff identity and authorization authority is preferred, with individual world processes enforcing authorization locally.

Staff account records must remain distinct from ordinary character records.

Character ownership, displayed names, and in-game presentation must not be trusted as evidence of staff authorization.

## 4. Verified Staff Accounts

Implement an authoritative server-side staff identity model.

Staff authorization SHALL originate from protected account-level records controlled by authorized administrators.

Required properties should include:

Immutable account identifier.

Staff authorization status.

Assigned role or roles.

Explicit capabilities.

Authorized world scope.

Authorization version or equivalent revocation mechanism.

Suspension or revocation state.

Relevant administrative audit references.

Do not use a character name or a simple client-controlled is_gm flag as the source of authority.

Normal player authentication must not automatically activate GM duty mode.

Staff provisioning, role changes, and revocation must occur through protected administrative operations.

A GM must not be able to grant themselves additional privileges or approve their own elevation.

Use strong authentication for privileged account management, including MFA for administrative interfaces where feasible.

## 5. Role-Based and Capability-Based Authorization

Implement role-based access control combined with explicit capabilities.

Suggested roles:

| Role | Intended responsibility |
| --- | --- |
| Player | Ordinary gameplay |
| Guide | Limited player assistance |
| Game Master | Authorized moderation and support |
| Senior GM | Escalation and GM oversight |
| Administrator | Protected role and security management |

Roles should map to capabilities such as:

- `gm.duty`

- `gm.display`

- `moderation.warn`

- `moderation.mute`

- `moderation.kick`

- `moderation.suspend`

- `moderation.ban`

- `moderation.reports.read`

- `player.teleport.self`

- `player.teleport.other`

- `staff.roles.manage`

These identifiers are proposed interfaces and may be refined during design.

A role name alone must not bypass capability checks.

Authorization decisions must consider:

Authenticated account identity.

Active authorization status.

Assigned capabilities.

World scope.

GM duty state.

Command-specific requirements.

Target permissions and restrictions.

Current privilege revocation status.

Apply least privilege and deny unauthorized actions by default.

## 6. World-Scoped Staff Authorization

Staff privileges SHALL be explicitly scoped to authorized world instances.

Examples:

A GM approved for Grease-Monkey does not automatically receive production GM permissions on Nighthaven.

A Senior GM may receive permissions for several designated worlds.

An Administrator may receive separately approved network-wide management capabilities.

World scope must be determined using immutable internal world identifiers.

Changing an advertised world name must not change authorization.

If the central authorization service becomes unavailable, expired, unverifiable, or revoked authorization must not continue granting privileged access.

Use short-lived, validated authorization state and prompt revocation propagation where necessary.

Ordinary gameplay should not be unnecessarily interrupted by temporary staff authorization service failures.

## 7. Explicit GM Duty Mode

Implement a session-scoped GM duty state.

Proposed commands:

```text
/gm duty on
/gm duty off
/gm status
```

Duty mode requirements:

Default to OFF when a staff account logs in.

Permit activation only for authenticated, currently authorized staff.

Enforce relevant capabilities on every privileged command.

Deactivate on logout, session expiration, or privilege revocation.

Record activation and deactivation events.

Make duty activation straightforward for legitimately verified staff.

Require stronger authentication for particularly sensitive operations where appropriate.

Off-duty staff must not retain active moderation capabilities merely because their account possesses a GM role.

Duty mode is an operational authorization condition, not the underlying source of staff privileges.

### Emergency and exceptional access

Support future emergency escalation through a separately authorized, auditable process.

Do not automatically bypass normal security checks because a command is described as an emergency.

## 8. Server-Controlled GM Identification

Implement a trusted staff presentation mechanism.

Proposed display commands:

```text
/gm display gold
/gm display blue
/gm display purple
/gm display off
```

Display colors SHALL NOT represent or confer actual authorization.

A verified GM may display an identifying nameplate such as:

`[GM]CodeMonkey`

The GM prefix and any protected presentation attributes must originate from authenticated server-side staff state.

The client must not be able to obtain verified staff presentation by submitting a modified character name or unauthorized display flag.

Display mode must be independent of the account's role and granted capabilities.

If the original EQOA client cannot support the proposed nameplate colors or prefixes, document the limitation and implement only verified compatible behavior.

Do not invent client packet functionality.

## 9. Player Impersonation Protection

Implement server-side character naming validation.

Reserve staff-associated patterns including:

- `[GM]`
- `{GM}`
- `(GM)`
- GM-prefixed names

Apply case-insensitive validation and bounded normalization.

Prevent ordinary player names from deceptively matching protected staff identities.

Do not rely solely on a restricted-name list: combine name validation with authenticated staff indicators and trusted server-origin messages.

Staff verification must never depend merely on a chat message asserting authority.

Where the client supports it, provide an authoritative way for players to confirm that an interacting character is a verified, on-duty staff member.

Avoid exposing confidential staff account identifiers or authorization records.

Protect ordinary players from confusingly similar staff names without over-restricting legitimate naming choices unnecessarily.

## 10. Secure GM Command Dispatcher

Implement a central command registry and dispatcher.

All GM commands SHALL use the same authorization framework.

The processing sequence should be:

Receive and parse command through a verified transport.

Resolve the authenticated server session.

Verify staff account authorization.

Validate world scope.

Validate command capability.

Check duty mode.

Validate arguments and target restrictions.

Enforce rate limits and required safeguards.

Record the authorized operation.

Execute the command.

Record outcome and return an appropriate response.

Invalid or unauthorized operations must fail closed.

Do not create command handlers that independently bypass the central authorization dispatcher.

### EQOA client compatibility

Investigate whether the original EQOA client forwards arbitrary slash commands to the server.

Do not assume /gm commands reach the server merely because they can be typed.

If necessary, implement a compatible verified command transport or a secure administrative interface that invokes the same command dispatcher.

Do not weaken authentication or authorization to accommodate client limitations.

## 11. Initial GM Command Set

Prioritize a minimal, secure initial implementation.

| Command | Intended functionality |
| --- | --- |
| GM duty | Activate/deactivate official duty state |
| GM status | Display current authorized duty state |
| GM display | Configure supported staff presentation |
| GM warn | Issue documented player warning |
| GM mute | Temporarily restrict chat |
| GM kick | Disconnect a player |
| GM reports | Review appropriately scoped player reports |

More sensitive commands, including suspension, banning, item creation, account modifications, and administrative teleportation, should be implemented only after their authorization and audit safeguards are established.

### Teleportation requirements

Distinguish:

GM self-teleportation.

GM teleportation of other players.

Optional Alpha/Beta player self-teleportation.

These require separate capabilities and configuration policies.

Ordinary player self-teleportation must not grant GM teleportation authority.

GM teleportation of other players should require destination validation, appropriate authorization, and consent or documented exceptional justification.

## 12. Separation of Staff Authority, Mentorship, and Rewards

Implement and preserve three logically independent systems:

Staff authorization: Granted administrative and moderation capabilities.

Mentorship eligibility: Qualification to guide other players and participate in mentorship activities.

Earned rewards: XP, tunar, materials, equipment, and achievements legitimately earned through gameplay.

No one system SHALL implicitly grant permissions or benefits in another.

A verified GM MAY participate in mentorship quests while off duty, subject to ordinary player eligibility and reward rules.

GM powers must not provide an unfair advantage in acquiring mentorship rewards.

Administrative item generation, quest completion, teleportation, or game-state manipulation must not improperly qualify personal mentorship rewards.

Official staff actions must not be treated as ordinary reward-eligible gameplay events without explicit, verified rules.

Maintain provenance for reward transactions so improper administrative interference can be detected.

See [NH-COMMUNITY-001 — GM Conduct, Off-Duty Mentorship, and Reward Integrity](NH-COMMUNITY-001.md) for conduct and mentorship reward requirements, including immediate enforcement of reward restrictions when GM duty begins.

## 13. Protected Audit and Accountability System

Implement structured auditing for security-relevant staff activity.

Suggested event categories:

- `staff.role.granted`
- `staff.role.revoked`
- `staff.duty.activated`
- `staff.duty.deactivated`
- `staff.command.requested`
- `staff.command.denied`
- `staff.command.executed`
- `staff.command.failed`

- `mentor.eligibility.approved`
- `mentor.partnership.created`
- `mentor.quest.completed`

- `reward.eligibility.verified`
- `reward.item.granted`
- `reward.claim.denied`

Audit records should include appropriate fields such as:

UTC timestamp.

Immutable account ID.

World ID.

Character ID, when relevant.

Action or command identifier.

Target identifier, when relevant.

Authorization decision.

Execution outcome.

Correlation or incident ID.

Reason or justification when required.

Protect audit records from ordinary player and GM modification.

Use restricted storage, access controls, defined retention policies, and integrity protections appropriate to administrative security events.

Do not record passwords, authentication tokens, unnecessary personal information, or confidential session secrets.

For high-impact privileged operations, establish an audit durability policy that prevents unaudited execution where the audit subsystem cannot meet the required guarantee.

## 14. Transparency and Review

Provide appropriately scoped access to relevant decisions.

Players should be able to review their own applicable moderation notices, mentorship progress, and earned reward history.

Mentors should be able to review their own mentorship activity.

GMs should see only cases and audit information required by their granted responsibilities.

Senior GMs and Administrators should have appropriately restricted oversight capabilities.

No GM should be able to erase or falsify the records of their own privileged actions.

Support future moderation appeals and independent review of staff decisions.

Do not expose confidential investigations through public dashboards.

## 15. Configuration Requirements

Support reusable YAML configuration profiles for world-specific GM behavior.

Configuration may control:

Enabled moderation commands.

Command-specific duration limits.

Duty-mode behavior.

Supported display modes.

World-level moderation policies.

Audit and monitoring settings.

Optional Alpha/Beta gameplay features.

YAML configuration SHALL NOT independently grant staff roles or capabilities to arbitrary player accounts.

Staff permissions must come from the protected authorization authority.

Validate configuration strictly and reject unsafe combinations.

Production policies must not be weakened simply by loading a testing profile.

## 16. Security Testing and Acceptance Criteria

Create automated tests covering both successful authorized operations and rejected unauthorized operations.

Required scenarios include:

Ordinary player attempts to invoke every GM command.

Player uses a GM-like character name.

Player attempts to spoof a GM badge or display state.

Player submits a forged or replayed command.

Verified GM activates duty mode.

Verified GM executes an authorized command.

Off-duty GM attempts a privileged action.

Staff account attempts commands outside its authorized world.

Staff capabilities are revoked during an active session.

Staff account attempts self-promotion.

GM attempts unauthorized actions against protected staff accounts.

Audit storage fails during a privileged operation.

Two worlds enforce different staff scopes.

Off-duty GM completes a legitimate mentorship quest.

GM uses administrative gameplay changes to attempt reward exploitation.

Privileged command arguments and targets are malformed.

Include authorization checks for concurrent requests, session expiration, stale privilege state, and relevant race conditions.

Document which tests are automated, which require a running server, and which require original-client interaction.

Security acceptance must not be based solely on successful compilation.

## 17. Incremental Implementation Plan

### Phase 1 — Assessment and security design

Inspect existing architecture, account handling, and command pathways.

Document the intended trust boundaries, authorization model, database requirements, and unresolved client compatibility issues.

### Phase 2 — Staff identity and authorization

Implement authoritative account-level roles, capabilities, world scopes, and revocation.

Add negative authorization tests.

### Phase 3 — Duty management

Implement duty-state transitions, lifecycle behavior, and audit events.

### Phase 4 — Command framework

Implement the protected dispatcher and a minimal command set through a verified transport.

### Phase 5 — Impersonation safeguards

Integrate protected naming, trusted staff presentation, and compatible identification behavior.

### Phase 6 — Audit and oversight

Add structured audit persistence, role-restricted review, and operational monitoring.

### Phase 7 — Integration and security verification

Run cross-world authorization tests, privilege-escalation tests, failure-injection tests, and regression tests.

At every stage, preserve the buildable state of the existing server.

Do not implement all phases in one large, unverified code generation operation.

## 18. Deliverables

Provide:

Security architecture documentation.

Staff role and capability definitions.

Account-level authorization interfaces.

GM duty-mode implementation.

Central privileged command dispatcher.

World-scoped authorization enforcement.

Server-controlled GM presentation interfaces.

Character-name impersonation safeguards.

Protected audit event contracts and persistence.

Relevant automated security tests.

Compatible YAML configuration examples.

Administrative provisioning and revocation documentation.

If prerequisites are incomplete, deliver the verified foundation first and document blocked components rather than inventing working functionality.

At completion, report:

Changed files.

Implemented features.

Build results.

Tests executed.

Security limitations.

Client compatibility findings.

Unimplemented requirements.

Recommended next milestone.

Never claim functionality is secure, implemented, or verified without supporting evidence.

## 19. Non-Negotiable Security Invariants

### Invariant 1 — Identity

Only authenticated, explicitly authorized staff accounts may possess GM capabilities.

### Invariant 2 — Presentation

A character's name, appearance, or displayed badge never grants administrative authority.

### Invariant 3 — Duty

Possessing a GM role does not automatically activate privileged gameplay commands.

### Invariant 4 — World Scope

GM authorization is enforced independently for each world instance.

### Invariant 5 — Authorization

Every privileged action must pass server-side capability and context checks.

### Invariant 6 — Accountability

Significant privileged actions and authorization decisions must produce protected, attributable audit records.

### Invariant 7 — Separation of Duties

Staff authority, mentorship eligibility, and earned rewards remain independently enforced.

### Invariant 8 — Production Protection

Experimental GM features or testing-world permissions must never silently become production privileges.

### Invariant 9 — Recoverability

Security failures, service interruptions, and revocation events must fail safely without unnecessary disruption to unrelated gameplay.

### Invariant 10 — Maintainability

The system must remain modular, extensible, consistently buildable, and compatible with the shared Nighthaven server codebase.

## Final Engineering Directive

Implement GM authority as a protected, account-based, capability-controlled security subsystem—not as a collection of hidden commands attached to player characters.

Verified Game Masters must be able to serve and protect the community while remaining accountable to the same documented standards of fairness, professionalism, and respectful conduct expected of all players.

Favor explicit authorization, independently verifiable identity, least privilege, clear duty boundaries, tamper-resistant accountability, and controlled extensibility.

The goal is a trustworthy GM system that can grow with Nighthaven, Grease-Monkey, and every future world without compromising the security or integrity of the server platform.

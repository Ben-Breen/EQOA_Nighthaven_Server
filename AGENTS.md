# AGENTS.md — EQOA Nighthaven Server

## Scope

These instructions apply to the entire `EQOA_Nighthaven_Server` repository unless a more specific `AGENTS.md` in a subdirectory provides additional applicable instructions.

Codex and other coding agents MUST follow these instructions when analyzing, implementing, testing, refactoring, or documenting the project.

## 1. Authoritative Engineering Standards

Read and follow:

**[Engineering Standards](docs/development/engineering-standards.md)**

This document defines the project's requirements for:

- Correctness, stability, and data integrity
- Modularity, extensibility, and maintainability
- Evidence-based performance optimization
- Direct optimization versus incremental implementation
- Reproducible builds and regression testing
- Operational safety and recoverability
- Engineering verification and reporting

Where instructions appear to conflict, identify the conflict and request clarification before making a materially disruptive change.

If the standards document is missing, report that condition. Do not silently ignore the reference.

## 2. Existing Architecture and Research

Before significant implementation work, consult the applicable documents:

- `docs/architecture.md`
- `docs/roadmap.md`
- `docs/protocol.md`
- `docs/protocol-unknowns.md`
- `docs/task-completion-checklist.md`
- `docs/known-limitations.md`

Treat existing architecture descriptions as documented decisions or proposals according to their stated status.

Do not claim unimplemented functionality is operational.

Maintain the repository's evidence classification and distinguish confirmed client behavior from reference implementation observations, inference, and unknowns.

Never invent EQOA protocol requirements to complete an implementation.

## 3. Server Architecture Direction

The approved long-term architectural target is:

- One shared, non-forked source repository.
- One shared world-server implementation.
- One compiled world-server executable capable of launching multiple independently configured instances.
- Initially, two world instances: Nighthaven and Grease-Monkey.
- Reusable YAML configuration profiles.
- Independent world identities, network listeners, persistent data, and operational lifecycles.
- Explicit, controlled promotion of tested features into production.

Nighthaven SHALL preserve standard EQOA: Frontiers race/class eligibility.

Grease-Monkey SHALL provide an isolated experimental testing environment.

The preferred advertised testing-world name is `Grease-Monkey`, with `Grease Monkey` as the compatibility fallback.

The stable internal identifier is `grease_monkey`.

These are architectural requirements, not assertions that the corresponding functionality is already implemented.

**Important:** Existing architecture documentation describes an earlier single-process deployment model. Reconcile that documentation with the approved multi-instance direction before changing process topology. Preserve existing verified behavior and protocol evidence requirements.

## 4. Engineering and Optimization

Prioritize:

1. Correctness and data integrity
2. Stability and reproducible operation
3. Modularity and extensibility
4. Measured performance and resource efficiency
5. Maintainability and operational simplicity

Codex MAY take the shortest verified path to a superior implementation without reproducing unnecessary intermediate optimization stages.

Do not optimize merely to increase benchmark scores or code complexity.

For significant optimizations:

- Identify the bottleneck.
- Establish a baseline where practical.
- Evaluate reasonable alternatives.
- Implement the best justified approach.
- Build and test the result.
- Compare performance under representative conditions.
- Retain, revise, or revert based on verified results.

Recognize diminishing returns.

Do not trade correctness, data integrity, or maintainability for negligible performance improvements.

## 5. Implementation Practices

- Prefer focused, reviewable changes.
- Preserve existing working functionality.
- Use explicit subsystem boundaries.
- Avoid unnecessary dependencies and abstractions.
- Keep gameplay rules separate from network protocol handling.
- Keep persistence behind appropriate interfaces.
- Use configuration for configurable behavior.
- Validate untrusted network inputs.
- Fail safely on invalid configuration.
- Keep secrets out of source control.
- Avoid unrelated refactoring.
- Do not introduce proprietary game assets or unsupported protocol assumptions.

Do not rewrite functioning subsystems merely to adopt a different programming style.

## 6. Build and Testing Requirements

Maintain a consistently buildable application once its build foundation exists.

After meaningful implementation changes:

- Run the applicable build.
- Execute relevant automated tests.
- Investigate new warnings and failures.
- Verify compatibility with established subsystem contracts.
- Document tests that cannot be executed.

Do not suppress compiler warnings or weaken tests merely to report success.

Successful compilation does not establish EQOA client interoperability.

Real-client compatibility claims require appropriate evidence.

## 7. Feature Development and Promotion

Implement new functionality through cohesive modules and appropriate interfaces.

Experimental features may be activated in Grease-Monkey without being enabled in Nighthaven.

Production promotion requires verified implementation, tests, compatibility assessment, deployment approval, and recovery planning.

Never automatically transfer testing databases, experimental configuration, or unapproved gameplay rules into production.

The proposed Town Notice Board is an example of a future independently promotable feature.

## 8. Operational Safety

Protect character and world persistence.

Require explicit authorization before:

- Destructive database changes
- Major implementation-language migrations
- Breaking protocol changes
- Changes to production gameplay semantics
- Replacement of foundational architecture
- Removal of working functionality

Use least-privilege credentials and minimal exposed network services.

Maintain independently recoverable world data wherever practical.

## 9. Task Completion Reporting

For each substantive development task, report:

- Files modified
- Functionality implemented
- Architectural decisions
- Build commands and actual results
- Tests executed and actual results
- Performance measurements, if applicable
- Remaining limitations and uncertainties
- Recommended next development step

Never report simulated results as actual execution.

Distinguish implemented, tested, verified, proposed, and blocked work.

## 10. Development Philosophy

**Build correctly. Keep it buildable. Design for expansion. Measure before significant optimization. Prefer the shortest verified path to a better implementation.**

Protect the stable core while allowing controlled experimentation.

The objective is a maintainable, progressively more capable EQOA server—not maximum code volume or unnecessary architectural complexity.

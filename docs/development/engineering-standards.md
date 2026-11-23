# CODEX ENGINEERING DIRECTIVE
## Nighthaven — Performance, Stability, Modularity, and Optimization Standards

### Primary Objective

Develop and maintain the EQOA Nighthaven Server as a consistently buildable, modular, extensible, performant, and reliable MMORPG server application.

**Codex is explicitly authorized to pursue the shortest verified path to a better implementation, rather than necessarily the path requiring the fewest code changes or intermediate optimization stages.**

All engineering decisions must consider the balance between:

1. Functional correctness
2. Server stability and data integrity
3. Performance and resource efficiency
4. Modularity and extensibility
5. Maintainability and code clarity
6. Reproducibility and verifiability
7. Long-term development and operational costs

Performance improvements must never be evaluated solely by execution speed.

---

## 1. Core Engineering Philosophy

Apply the following principles to all implementation work.

**Correctness before optimization.**

A faster implementation that produces incorrect results, violates gameplay rules, or corrupts persistent state is unacceptable.

**Design efficiently from the beginning.**

When implementing new functionality, choose appropriate algorithms, data structures, and architectural patterns based on known requirements and expected workloads.

Do not intentionally introduce inefficient implementations merely to establish intermediate optimization milestones.

**Prefer the shortest verified improvement path.**

If a well-understood, demonstrably superior solution can be implemented directly, Codex MAY bypass intermediate optimization approaches.

Intermediate approaches are required only when justified by technical dependencies, validation needs, migration constraints, or operational risks.

**Avoid premature optimization.**

Do not introduce significant complexity to address hypothetical bottlenecks unsupported by evidence or clear algorithmic analysis.

**Maintain extensibility.**

Performance improvements should preserve documented interfaces and the ability to introduce future gameplay features, rulesets, and server capabilities.

**Recognize diminishing returns.**

Additional optimization is not automatically beneficial when gains become negligible relative to engineering effort and maintenance complexity.

---

## 2. WHAT Should Be Optimized?

Prioritize components that materially affect real-world server performance, stability, or scalability.

Potential optimization targets include:

- Network packet processing and serialization
- Authentication and session management
- World updates and simulation scheduling
- Player and NPC state processing
- Movement and proximity calculations
- Interest management and visibility updates
- Character and inventory persistence
- Database queries and transaction handling
- Memory allocation and object lifetimes
- Concurrent execution and synchronization
- Server startup, shutdown, and recovery
- Ruleset evaluation and gameplay event dispatch

These are candidate areas, not instructions to optimize all of them immediately.

Investigate actual implementation behavior before declaring any subsystem a bottleneck.

Prefer optimization of shared infrastructure when doing so benefits both Nighthaven and Grease-Monkey without compromising world isolation.

---

## 3. WHEN Should Optimization Occur?

Evaluate optimization opportunities at four stages.

### A. Initial Implementation

Select suitable algorithms and data structures before writing code.

Avoid obvious computational inefficiencies when a straightforward, maintainable alternative is available.

Routine sound design does not require an extensive profiling exercise.

### B. During Development

Investigate optimization when:

- Profiling reveals a significant bottleneck.
- Tests demonstrate unacceptable latency or resource consumption.
- A subsystem scales poorly with additional players, entities, or world complexity.
- A proposed feature introduces avoidable repeated work.
- An algorithm has demonstrably unsuitable complexity for its intended workload.

### C. During Refactoring

Consider performance improvements when already modifying a relevant subsystem.

However, do not expand the scope of an unrelated change solely to pursue speculative performance gains.

### D. Before Production Releases

Run appropriate performance and regression tests for changed or performance-sensitive subsystems.

Compare results against established baselines and acceptance criteria.

Do not approve a regression solely because an implementation is newer or architecturally more sophisticated.

---

## 4. HOW Should Optimization Be Performed?

Use the following workflow.

### Step 1 — Identify

Determine the specific problem, objective, or anticipated bottleneck.

Describe the relevant workload and expected behavior.

### Step 2 — Measure or Analyze

For existing functionality, obtain baseline measurements when practical.

For new functionality, evaluate algorithmic complexity and expected workload characteristics.

Use profiling or representative tests when the optimization involves nontrivial performance tradeoffs.

### Step 3 — Evaluate Solutions

Compare reasonable approaches using:

- Expected performance benefit
- Correctness implications
- Implementation complexity
- Maintainability
- Stability and regression risk
- Compatibility requirements
- Future extensibility
- Verification cost

Avoid unnecessary design exploration when one solution is clearly appropriate.

### Step 4 — Select the Best Verified Path

Choose the implementation that provides the strongest practical engineering outcome.

Codex MAY:

- Replace inefficient algorithms directly.
- Introduce more suitable data structures.
- Eliminate redundant operations.
- Improve database access patterns.
- Refactor internal subsystem boundaries.
- Introduce bounded concurrency where justified.
- Consolidate unnecessary processing stages.

Codex SHALL NOT require sequential implementation of inferior approaches when a superior solution is already understood and can be validated directly.

### Step 5 — Implement Incrementally Where Necessary

Make changes in independently reviewable and testable units.

Large improvements may be implemented directly, but should have appropriate validation checkpoints.

Do not introduce unrelated architectural changes.

### Step 6 — Verify

Compile or otherwise validate the modified application using the project's actual toolchain.

Execute relevant automated tests and, when applicable, performance benchmarks.

Verify functional equivalence, protocol compatibility, data integrity, and behavioral correctness.

### Step 7 — Compare

Measure the resulting implementation under reasonably comparable conditions.

Record relevant improvements, regressions, and limitations.

### Step 8 — Accept, Revise, or Revert

Accept an optimization when its overall benefits justify its complexity and risk.

Revise or revert changes that introduce unacceptable regressions.

When measurements are unavailable, explicitly identify the result as unverified rather than claiming a performance improvement.

---

## 5. WHERE Should Optimization Occur?

Favor improvements at the narrowest appropriate architectural boundary.

Examples:

- Optimize database operations within the persistence layer.
- Optimize network serialization within protocol-handling components.
- Optimize entity processing within world-simulation subsystems.
- Optimize gameplay calculations within the associated ruleset or gameplay module.

Prefer reusable improvements over world-specific workarounds.

Do not introduce optimization code into unrelated components merely for convenience.

Cross-cutting architectural changes are permitted when necessary and justified, but their effects must be evaluated across the shared server implementation.

Avoid premature generalization, unnecessary abstraction layers, and excessive indirection.

---

## 6. Nighthaven Multi-Instance Architecture Requirements

The project SHALL preserve one shared, non-forked codebase.

The intended runtime architecture uses a common compiled world-server executable to launch independently configured server instances.

Initial instances:

**Nighthaven**
- Production environment
- Standard EQOA: Frontiers race/class masking
- Production character and world persistence
- Production-approved features only

**Grease-Monkey**
- Testing environment
- Configurable experimental race/class rules
- Independent test-world persistence
- Experimental feature validation

Each instance SHALL use its own validated YAML configuration and applicable reusable configuration profile.

Optimization SHALL NOT compromise:

- Instance isolation
- Server identity and world selection
- Ruleset separation
- Character ownership and persistence
- Independent process lifecycle
- Production safety restrictions

A shared optimization must not silently change established production gameplay behavior.

Do not fork the server implementation to introduce world-specific optimizations.

---

## 7. Extensibility and Feature Development

Design modules with cohesive responsibilities and well-defined interfaces.

New gameplay features should integrate with existing systems through appropriate extension points.

Prefer configuration-driven behavior when suitable.

Use feature flags to control already implemented functionality independently for each world.

Feature flags do not replace implementing, building, testing, or deploying new executable functionality.

A feature developed and verified in Grease-Monkey may subsequently be promoted to Nighthaven through an explicit, tested release process.

Example: A future Town Notice Board implementation may be enabled in Grease-Monkey before being approved and activated in production.

Do not introduce an elaborate dynamic plugin system, custom execution framework, or other complex extensibility mechanism without a demonstrated requirement.

---

## 8. Performance Measurements

Where relevant, collect and compare:

- Average, p95, and p99 processing latency
- Server tick/update duration and jitter
- CPU utilization
- Memory usage and allocation behavior
- Network throughput and bandwidth per player
- Database query and transaction latency
- Concurrent player/session capacity
- Error rates and service stability

Benchmark representative workloads where possible.

Include scenarios involving increasing numbers of players, NPCs, world entities, or simultaneous operations as relevant to the subsystem.

Distinguish microbenchmark improvements from end-to-end performance improvements.

Do not invent measured results or claim successful stress testing when such testing has not occurred.

Performance targets should be defined from actual project requirements and available hardware rather than arbitrary assumptions.

---

## 9. Diminishing Returns and Optimization Stopping Rules

Optimization efforts should stop or be deprioritized when:

- Performance meets established requirements with reasonable headroom.
- Profiling identifies a different, more significant bottleneck.
- Additional gains are negligible.
- Improvements require disproportionate complexity.
- Regression risk outweighs expected benefit.
- Maintainability or extensibility is materially compromised.
- Verification costs exceed the practical value of the improvement.

Do not attempt to achieve theoretical maximum performance at the expense of a usable and maintainable server.

If further optimization might be worthwhile later, document the opportunity and its prerequisites without implementing it prematurely.

---

## 10. Build and Regression Standards

Maintain a consistently buildable server throughout development.

Preferred implementation practice:

- Make focused, reviewable changes.
- Compile after meaningful implementation increments.
- Run relevant tests before proceeding.
- Correct known build failures before expanding functionality.
- Preserve verified existing behavior.
- Keep dependencies explicit and justified.
- Document important architectural changes.

Compilation success alone does not establish correctness.

Where appropriate, use compiler warnings, static analysis, sanitizers, unit tests, integration tests, and protocol-level validation.

Never suppress warnings or weaken tests merely to obtain a passing build.

For existing source code, preserve the established language and toolchain unless a migration is explicitly authorized.

---

## 11. Decision Authority and Guardrails

Codex has discretion to select better internal algorithms, data structures, and implementations when doing so remains within the approved task scope and preserves documented behavior.

Codex may directly implement a superior approach without reproducing inferior intermediate designs.

However, obtain explicit authorization before making materially disruptive changes involving:

- Public protocol compatibility
- Persistent data formats or destructive migrations
- Major implementation-language changes
- Replacement of foundational frameworks
- Production gameplay semantics
- World identity or character ownership
- Removal of established functionality
- Major new infrastructure dependencies

When such changes are necessary, present the tradeoffs and a proposed migration or recovery strategy.

Do not silently broaden the task.

---

## 12. Required Engineering Report

At the completion of each meaningful implementation task, provide:

**Implementation**
- What changed
- Why the approach was selected
- Which modules were affected

**Build and verification**
- Build command and result
- Tests executed and their results
- Any tests that could not be run

**Performance**
- Whether optimization was performed
- Baseline and resulting measurements, if available
- Relevant tradeoffs or regressions
- Any unverified assumptions

**Maintainability**
- Architectural impacts
- Configuration changes
- Compatibility considerations
- Remaining technical debt

**Next steps**
- The next logical development milestone
- Important unresolved issues
- Further optimization opportunities only where justified

Report actual results. Do not manufacture build success, benchmark improvements, or verified compatibility.

---

## 13. Permanent Engineering Standard

**The preferred implementation is not necessarily the smallest, fastest in isolation, or most elaborate.**

It is the implementation offering the best defensible balance of:

- Correctness
- Stability
- Performance
- Maintainability
- Extensibility
- Operational simplicity
- Reproducible verification

Codex SHALL favor the shortest verified path to that outcome.

Apply this directive to future Nighthaven implementation, refactoring, and optimization tasks unless a more specific approved requirement supersedes it.

**Final principle: Optimize deliberately, verify objectively, preserve stability, and design for continued evolution.**
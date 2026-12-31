# Unit testing guidance

Binding for every slice (owner, 24 October 2026). AGENTS.md links here. Implementers write tests to this guidance, and independent reviewers fail tests that break it.

<a id="test-quality-rules"></a>**Test-quality rules (owner decision 24ag, 11 December 2026).** One scenario per acceptance row (rules 5 and 8), [test-only interfaces](#test-only-interfaces) only where no Run can produce the condition, [failure notes](#failure-notes) that state the defect's predicted value, oracles free of production constants and formulas (rule 3), the refactor question of the [reviewer checklist](#reviewer-checklist) and [acceptance cases](#acceptance-cases) written observable-first apply to every new or changed test ([owner decision 24ag](planning/elements/readiness/owner-decisions-2026-11-22.md)); the slice `test-quality-cleanup` brings existing tests to them ([its scope](../_bmad-output/implementation-artifacts/deferred-work.md#test-quality-cleanup)).

## Required local verification

Use the [complete local verification contract](delivery-workflow.md#local-test-authority): provision the declared .NET SDK/WASM workload and exact Node 26.12.1, capture the five matching compiler logs, set `CSHARP_STATIC_GATE_BINLOGS` to their folder, then run the tests with [`tools/TestRound`](delivery-workflow.md#test-round), which leaves out only the listed browser methods. All required game/tool tests pass with zero failures and zero skipped game tests. Proportionate testing in [AGENTS.md](../AGENTS.md) says when a full local round is required. Normal hook checks are always required, and they do not replace a required full round. Reuse unchanged matching logs and test binaries; relevant source, generated-input, dependency or configuration changes invalidate affected evidence. Missing compiler logs are a failure, never an alternate test mode.

## What a unit test is for

A unit test proves one behaviour of the game through a **defined interface**, in terms a player, an author or a consuming component would recognise. It fails when that behaviour breaks, and only then. It must not fail when a correct refactor changes internals.

## The defined interfaces

Test through these seams. The rows marked *(test interface)* are [test-only interfaces](#test-only-interfaces), used only under that section's rules; the others are the contracts other code relies on.

| Area | Arrange through | Act through | Observe through |
| --- | --- | --- | --- |
| Simulation | `WorkshopConstruction` built from package declarations and generic instances (`WorkshopInput.Generic`), or authored content, compiled on main through `WorkshopSceneCompiler` and the runtime codec (normally via the shared native harness) | `WorkshopSimulation` commands over the compiled scene: `Construct`, `Run`, `Pause`, `Resume`, `Advance`/`Step`, `Reset`, `Save`, `ConfigureRunControl`, `CancelPending` | `WorkshopCommandResult`, committed reads (`WorkshopRead`), event ring records, typed `WorkshopRejection` |
| Saves and wire | Domain values (`WorkshopSavedConstruction`, `WorkshopCommand`) or a committed fixture file of legacy bytes | `WorkshopSaveCodec.Encode`/`Decode`, `WorkshopWireFlatBuffers.EncodeCommand`/`DecodeCommand` | The decoded domain value, field by field, or the typed refusal reason |
| Packages and bundle | Package declaration data | `BundleValidator.Validate`, `PartRegistry.Load` | The returned `BundleError` set, or the admitted catalogue entry |
| Authoring and UI logic | The Workshop scene or the generic editor, as a player would use them | Placement (`PlacementPose`), the editor's parameter operations, wiring, Undo and Cancel | The construction after the operation, the typed refusal and the status text |
| Presentation | Committed reads and ring records | The declared presentation evaluator `Advance` | The evaluated binding values over time |
| JS runtime (workers, client) | The module's exported API, such as `EventRingMemory` | Its public methods, through the node harnesses | Values returned or posted, and observable errors |
| Solver kernel (test interface) | An island's row view captured at a named substep and pass of a Run of a compiled scene, through the simulation's test interface, or built as that view type (for example a captured view with one input replaced); for a row source that stops emitting, which no delivered declaration does and so no Run reaches, built tables from the *row-source override*, a test builder in the test project: the test sets or withholds a named declaration's L2S `RowSources` record at named substeps in the records it hands to L4's intake, and S's passes warm-start the rows L4 assembles from them ([warm key case](../_bmad-output/planning-artifacts/epics.md#row-kernel-planning-inputs), input (9)) | `Solve(view, pass)` | The returned impulses, velocity change and `rowStatus` |
| Solver diagnostics read (test interface) | A compiled scene, as for Simulation | `Advance`/`Step` | The typed per-tick [solver diagnostics read](../_bmad-output/planning-artifacts/epics.md#row-kernel-diagnostics) |
| L8 charge (test interface) | A committed substep record of one or more rows on one payer, or on one grant and one store when a row's cap holds both terms: each row's kind (drive, holding or release, which selects the [drive ledger](design/multi-domain-simulation.md#drive-ledger)'s debit rule), λ, λ_cap, v_t and committed J·v_after (a release's [release work](design/multi-domain-simulation.md#release-work) in its place); the payer's store balance or grant remaining (both, for a row whose cap holds both terms); and the shares other rows reserved from each payer in the substep; built as that record type or captured from a Run | L8's charge of that record | Each row's charge, debit and shortfall |
| Contact-load sensor tracker (production seam) | A sensor declaration (`ContactLoadSensorDeclaration`), its frame body's pose and one substep's contact records (`ContactPointRecord`: frame and collider, the other body and its mass, point, normal and the contact's touching state and normal speed), built as those types; the simulation calls the same seam each substep (`CuriousContraptions.Simulation/WorkshopPhysicsEngine.ContactRows.cs:176`) | `ContactLoadSensorTracker.Measure` (`engine/gpu/ContactLoadSensorDeclaration.cs:29`) | The measured load, the summed mass of the bodies it counts as resting on the face, from which a contact's resting is observed |

The three test-interface rows (solver kernel, solver diagnostics read and L8 charge) are typed interfaces for tests only, not production APIs: none is part of the production read model, the wire or the presentation feed; ENGINE-ROW-KERNEL adds them. The contact-load sensor tracker is a production seam that tests call directly; ENGINE-ROW-KERNEL gives it its resting rule.

Use the existing test builders (`PlacedParts`, `LawScene`, `SwitchMachine` and similar) when they compose these interfaces. Builders must not reach past them.

<a id="test-only-interfaces"></a>
## Test-only interfaces

A test-only interface is not a defined interface in the sense of [what a unit test is for](#what-a-unit-test-is-for): a correct refactor may change it. These rules govern the rows marked *(test interface)* above and reconcile them with the ban on [internals](#not-allowed) (owner decision 24ag).

- **Only when no Run can produce the condition.** Use a test-only interface (a built or captured row view, a built L8 record, the diagnostics read) only when the test states which condition no compiled Run can produce, such as a non-finite input, a source that stops emitting, or a captured view with one input replaced by a value no Run reaches. Otherwise arrange through `LawScene`, a fixture runner such as ENGINE-ROW-KERNEL's `FixtureRun`, the [integration harness](#integration-tests-the-system-working-as-a-whole-without-a-browser) or a lesson, and observe committed reads.
- <a id="setup-preconditions"></a>**Setup preconditions on a Run (owner decision, 17 December 2026).** A Run may read an internal through a test-only hook (such as the engine's `RowAssembled` row-table hook or the diagnostics read) only as a stated setup precondition: that the scene staged the case it is about, such as a release row offered before the landing or several closing points in one substep. It is allowed only when no observable can show that the case happened, its message is labelled "precondition", and the outcome the test is about is asserted on observables (energy, speed, position, debit, events). A row count, family or pass read through such a hook is never the outcome: where an energy, speed or debit check already catches the fault, the row read is deleted.
- **Outcomes, not layout.** Through a test-only interface, assert only the outcome its row names. Never assert row counts, row families, indices, pass masks or internal output ordering, unless the spec names the check as an [architecture guard](#architecture-guards-a-separate-small-category) or it is a labelled [setup precondition](#setup-preconditions) on a Run.
- **One test per behaviour.** When a Run becomes able to produce the condition, for example at a cutover, the built-view test is rewritten to the Run, not joined by a second test. Built-view tests written before a cutover are scaffolding: the cutover rewrites each to its Run form or deletes it. A contract whose stage plan tests on built views first names that rewrite in its cutover stage.
- **No production pipeline in helpers.** A test helper must not reproduce production steps, such as row assembly or the Resolve → Pass → Charge order. A test that needs that sequence needs a Run.

## A useful, meaningful test

1. **Name the behaviour.** The test name is a sentence describing what happens, e.g. `AFieldAtExactlyTheFirstSlotBeyondTheTableIsRefusedAtBothBoundaries`.
2. **Run the real production code.** Use the real simulation, compiler, solver and codecs. The only test doubles allowed are for genuine external boundaries (clock, browser or worker transport, file system), using the existing harness doubles.
3. **Derive the expected value independently**, from the spec, the CAT documents, physics or the declared data. For example:
   - analytic inertia;
   - (2/3) g sin θ for a rolling solid cylinder;
   - e² for a bounce ratio;
   - a declared range limit written as a literal.

   Never copy the expectation from observed output, and never from production: no production constant (for example ENGINE-ROW-KERNEL's `DriveLedger.DriveResidual` or `ContactRowAssembly.SpeculativeSlop`) and no production formula restated in the test. Write the design value as a literal citing its source, for example `1e-4 m/s, Solver Annex`, or assert an invariant (conservation, order independence, a bound) instead of recomputing a split (owner decision 24ag).
4. **Choose fidelity from the gameplay requirement before observing outputs.** Name the consequence a defect would cause: missed clearance, wrong contact/load, visible instability, cumulative drift over a play window, incorrect routing or created energy. Use the game-grade envelope (`docs/design/physics-core-and-soa.md#game-grade-envelope`) where it covers that consequence. ULP counts, a fraction of contact slop, historical outputs or analytic digits alone do not justify a scene-level tolerance. The failure note states the defect's predicted value, and the tolerance sits inside the gap to the correct value, at no more than half of it, and no tighter than the named gameplay consequence needs ([failure notes](#failure-notes)). Tight numeric allowances remain appropriate only for pure functions with no simulated state, such as closed-form helpers and canonical codec fields, and for explicit admission boundaries, which are exact by contract; never for a value reached through a [test-only interface](#test-only-interfaces). Never fit a margin to a failing observation; if an old oracle protects no intended behavior, replace it with a direct behavioral assertion and document the coverage mapping.
5. **Cover positive, control and boundary cases in one scenario.** Each acceptance row maps to one test, or one theory row of an existing test. Its control, which differs in exactly one cause, and its literal boundary values (e.g. 0.25 and 8 kg admitted, values outside refused) are inline cases or extra assertions of that test, not new tests. Before adding a test, extend an existing scenario that already builds the needed scene. A control earns its place only if it catches a defect the positive case misses, and its note says which. Refusals assert the typed reason and that nothing changed: the construction, revision and Undo stack. `WindmillIntegrationTests.RotorTravelEventPaidMotionAndLifecycleUseCommittedPhysicalState` and `LaunchLessonSolveTests.AuthoredLessonSolvesAndOneMissingCausePreventsTheGoal` show the shape: one scenario, several observables, the control as a theory row.
6. **Make it able to fail.** A new test asserts the changed result directly, so that a plausible defect (a reverted fix, an off-by-one, a missing guard) would make an assertion fail. Reviewers check this by reading the assertions. Building and running mutants is deferred to the post-catalogue E2E phase (owner, 25 October 2026).
7. **Be deterministic.** Use fixed seeds and bounded simulation windows; assert exact tick counts only where timing defines the feature. No wall-clock sleeps, no ordering dependence and no shared mutable state between tests. The test engine draws every frame as a sixtieth of a second, whatever the load; a test that waits for motion counts frames or adds up the engine's frame times. Such a frame takes almost no real time, so a test that waits for real work (a worker, a file) awaits that work and never counts frames for it. Randomised sweeps use committed seeds, and a reviewer may add held-back seeds.
8. **Assert one behaviour per test.** A behaviour may need several observables (motion, events, energy, Reset). Prefer one scenario with several meaningful assertions over several single-assertion tests. A theory may enumerate cases of the same behaviour.

## Physical comparisons (owner, 26 October 2026)

The owner’s 28 October direction takes precedence: choose scene-level acceptance from functional clearance, intended contact/load and routing, visible resting stability, cumulative drift over a play window and independently justified energy limits. First identify the gameplay failure a bound would catch. A fraction of slop, a count of ULPs or proximity to archived output is not enough. A tight numerical allowance is appropriate only in the cases rule 4 names.

`PhysicalTolerance` currently uses a 1 µm bore-radius allowance and resting excursion `min(50 µm, max(5 µm, 1e-4 × s))`, with nominal horizontal size `s`. Existing tests use box `min(2hx, 2hz)` and lying-cylinder `min(2radius, 2halfWidth)`, near-origin observations and f32 spacing no larger than allowance/8. These are existing implementation/test values, not mandatory default gameplay acceptance or proof of player relevance. Existing microradian levelling bounds have the same limitation. When one blocks a slice, identify its functional consequence before more solver work. Replace an unjustified oracle with direct behavioral coverage and record the mapping; do not fit a margin to a failing result or apply a blanket multiplier. Assess cumulative motion throughout the relevant play window: a final endpoint alone misses an excursion that returns. Invalid scales and NaN/infinity still reject, and no rest tolerance may snap velocity or suppress intended slow motion.

Preserve exact identities, ordering, authored Reset, intentional zero semantics and hard admission/gameplay thresholds. Same-input replay compares meaningful decoded fields; never hashes or whole output byte arrays. Historical lesson tick/ordinal matching and migration-only endpoint proximity are not gameplay acceptance, including on primitive controls. Keep goals, typed event ownership/kinds/causal order and semantic replay. Lesson deadlines are finite stall guards chosen for intended progression; the current ten-second guard is a default, not a ceiling, and may be increased when intended progression needs more time. Timing is strict where elapsed time defines the feature: timers, delays, cadence and declared holds.

No repository-wide comparison-compliance claim is made. Remaining physical comparisons must be judged by quantity, units and the behavior they protect. Original nanometre and historical migration observations remain evidence of past implementations, not new task prerequisites.

## Float comparison and effort rules

Owner clarification, 29 October 2026; applies immediately to active work and older specifications.

- Choose the least strict assertion that reliably detects the named gameplay defect. Prefer goal completion, required events in causal order, supported contact, plausible movement and stable lifecycle over complete trajectories or event sequences.
- Reuse named tolerances for each physical quantity and scale. For approximate finite scalar equality, an absolute-plus-relative rule such as `abs(actual - expected) <= max(absoluteAllowance, relativeAllowance * max(abs(actual), abs(expected)))` is suitable when justified by that quantity. The absolute allowance has the quantity's units; the relative allowance is dimensionless. Select them from functional clearances and the relevant play duration before observing results. There is no single epsilon for positions, speeds, angles, energy and time. Do not substitute machine epsilon for gameplay accuracy or add a new tolerance framework merely to satisfy this guidance.
- <a id="failure-notes"></a>**Failure notes (owner decision 24ag).** A failure note gives the observable the plausible defect would produce, then the correct value: defect → its predicted value → correct value. For example, a ball dropped 1 m with restitution e = 0.5: a contact law that ignores e returns it to 1 m; correct: e² × 1 m = 0.25 m. The tolerance sits inside that gap, at no more than half of it, and is no tighter than the named gameplay consequence needs (rule 4): here ±0.1 m, which still catches e used in place of e² (0.5 m). "f32 rounding", "N orders of magnitude" and ULP counts are never the justification. Expected values are rounded to the significant figures that distinguish the defect. `RevoluteDriveTests.AStalledDriveDoesNoWorkWhileItsShaftIsBlocked` states its defect's predicted value: a ledger counting τ_d·ω_t would bill 12 J over the held second.
- <a id="stalled-work-tolerance"></a>**Stalled-work tolerance.** A test of a stalled drive's work declares a window that starts a stated settle time after a gameplay stall observable, for example 0.25 s after the first tick t₀ after which the coordinate stays within its held bound of its value at t₀, for the settle time and the whole window, and asserts the held bound on every tick of the window; the stall observable must occur within a stated finite guard, or the test fails. Over the window the drive's committed work grows by under max(1 % of τ_d·|ω_t|·t, τ_d·b), where b is the window's held travel, its held bound in the drive's coordinate or a held speed times t (the F_max·|v_t|·t and F_max·b forms for a linear drive). The bound comes from the declared held bound, not from output, so a correct engine creeping within its own held bound passes. The failure it excludes is a stalled drive draining its store as if it still moved. [`RevoluteDriveTests.AStalledDriveIsNotChargedAsIfItTurnedWhileItsShaftIsBlocked`](../CuriousContraptions.tests/RevoluteDriveTests.cs) (`:310`), as rewritten by ENGINE-ROW-KERNEL, is the pattern.
- Exact IDs, counts required by a feature, enum values, authored state, intentional zero and explicit admission thresholds stay exact. Approximate equality must not silently widen authoring limits or suppress slow intended movement. Reject non-finite values at their defined boundaries.
- Run until the observable condition with a generous finite stall guard expressed in game seconds and converted using the selected cadence. Increase that guard when justified by intended progression; neither twelve ticks nor ten seconds is a universal limit. Assert elapsed timing precisely only for a deliberate timer, delay, hold or clock contract. Deterministic execution does not require pinning its historical trajectory.
- Before a second numeric repair, explain the observable defect in one sentence. If no gameplay or interface defect is established, replace the over-specified assertion and retain its meaningful positive/control coverage. A short rationale in the test or slice record is sufficient; do not create a precision audit, certificate or new evidence platform.
- Reviewers must identify a concrete uncovered failure before requesting tighter bounds, more seeds or repeated runs. Reuse applicable passing evidence; repeat only after relevant changes, a failure or an unresolved concern. Correctness remains required, but harmless float churn is not a defect.

## Not allowed

- **Hashes as assertions.** No hashes, digests or byte-identity of simulation, trace, event, render or save output, including golden-hash pins (AGENTS.md hard rule).
- **Internals.** No assertions on private fields, internal table or row layouts, row counts or families, indices, pass masks, internal output ordering, compiled-row offsets, or reflection into non-public members, unless that layout *is* the defined interface (e.g. a published wire or ABI record, tested through its encoder and decoder) or the spec names the check as an [architecture guard](#architecture-guards-a-separate-small-category). A [test-only interface](#test-only-interfaces) is not such a layout: through it, assert only the outcome its row names.
- **Implementation-detail checks.** Method-call counts, call order or logging used as the behaviour, unless the spec names the check as an architecture guard.
- **Copied oracles.** Expectations taken from current output, re-pinned after a behaviour change without explaining the physical reason, or built from production constants or a production formula restated in the test (rule 3).
- **Skipped tests.** No `Skip`, `Explicit`, conditional or excluded tests outside the listed browser deferral (AGENTS.md hard rule). A [reused pass](delivery-workflow.md#reused-passes) is not a skipped test.
- **Duplicate test-data rows** that xUnit collapses.
- **Tests that cannot fail**, such as tautologies or assertions that a value equals itself.

## Integration tests: the system working as a whole, without a browser

Integration tests prove that the real subsystems work together as players experience them:
- content and packages;
- authoring;
- compilation;
- the worker device and solver;
- committed reads;
- the event ring;
- presentation;
- saves.

They never need Chrome, Playwright or a running browser. They run the core systems through one well-defined, deterministic mechanism.

**The mechanism.** All integration tests use the single shared native harness, the *Workshop integration harness* in `CuriousContraptions.tests`. It composes the production pieces:
- **Bundle:** the actual built `elements/elements.bundle.json`, read through `PartRegistry.Read`; actual scene startup exercises `PartRegistry.LoadFile`. Do not regenerate a separate integration bundle. Content comes from `content/` through its production reader.
- **Simulation:** the real Core-owned `WorkshopSimulation`, over the real `WorkshopGpuDevice` and `BrowserGpuTransport`. Main-owned `WorkshopSceneCompiler` compiles authored constructions into typed capability scenes; workers do not load packages or authored records. Commands pass through `WorkshopCommandRouter`, the shared production `WorkshopCommandExecutor` and the wire codec. Explicit native advancement uses the same response encoding; it does not add an Advance wire command or copy the worker command switch.
- **Clock:** an explicit integer physical-step clock and declared cadence settings (60, 120 or 240 Hz). Advance world and master time according to their production contracts; a manual Step does not invent elapsed master time. No wall-clock sleeps.
- **Authoring:** construction goes through the same operations the UI performs (placement through `PlacementPose`, generic-editor parameter operations, wiring, Undo and Cancel), or through authored lesson content. Hand-built internal tables are not allowed.
- **Observation:** committed reads, actual event memory through `EventRingConsumer` and `EventRingDelivery`, presentation samples from the retained/rebound declared evaluator, goal outcomes and typed refusals. Harness A establishes this mechanism and migrates duplicate orchestration; harness B supplies the complete current-catalogue matrix.

**A scenario** is a short, deterministic script:
1. **Build.** Place parts, set parameters and wire them through authoring operations.
2. **Run.** Run for N ticks, or until a named committed condition, with a bounded tick limit.
3. **Interact.** Pause, Step, Reset, Save, then Load into a fresh harness, where the behaviour applies.
4. **Assert.** Check observable outcomes: which bodies moved where, within envelope tolerances; which events fired, with what ownership and causal order (and feature-defined timing where applicable); which lamps or gates changed state; whether the goal was met; and what the player would see (presentation values) and read (status or refusal text).

**What integration tests must cover:**
- **Elements:** every catalogue and named element/variant in its source-required cross-element scenarios with the parts it is designed to interact with (e.g. switch → latch → supply → powered gate; ball → bumper → receiver).
- **Lessons:** every Playable lesson's authored solution solves at all three supported cadence profiles; all game values remain f32.
- **Reset:** exact after a run.
- **Save/Load:** reproduces the run.
- **Unsupported inputs:** refused atomically, end to end.

The JS runtime layer (simulation and animation workers, client, rings) is covered through the node harnesses. They drive the shipped modules under Node with SharedArrayBuffer and workers, deterministically, with no browser.

**Rules:**
- Integration tests follow every rule above: derived expectations, envelope tolerances, controls and boundaries, assertions that a plausible defect would fail, deterministic, no hashes, nothing skipped.
- Each test states the behaviour of the *system*, not of one unit. If a scenario fails, the assertion message names the observable that diverged.
- They run in the required local native suite; GitHub builds and deploys without repeating tests (owner, 26 October 2026). Keep them fast: bounded tick counts, the smallest construction that shows the interaction, and fixed seeds for sweeps.
- New elements add their integration scenarios in the same slice. A slice that adds or changes an interaction adds or updates the scenario that proves it.
- Browser proof has two layers, and neither replaces a native test. The [live playtest](delivery-workflow.md#playtest-lane) plays each published commit on GitHub Pages with only a human player's controls, and a slice is complete only when it passes. The exhaustive browser E2E suites follow after the catalogue.

## Stress and randomised tests (coordinator, 24 October 2026)

- **Concurrency correctness comes from design.** Shared memory is reached only through one encapsulated atomic API per side, and a named guard proves nothing bypasses it. A stress test cannot prove the absence of races.
- **One bounded concurrency stress run is allowed in the routine suite**, as a smoke test of a few seconds.
- **Repeat-N loops are not acceptance evidence.** "Run it 40 times" is not required in reviews or evidence. Use them only as a one-off diagnosis tool when a flaky test is being investigated.
- **Randomised physics gates stay as routine tests:** fixed committed seeds, a bounded case count (e.g. 200 per class), and bounds derived from the envelope. Reviewers may add held-back seeds. Larger sweeps are one-off acceptance evidence, not routine tests.

## Architecture guards: a separate, small category

A few tests protect structural invariants that behaviour tests cannot see:
- the build-time element isolation guard;
- the C# static gate;
- the solver-name scan;
- the rule that only the event-ring memory wrapper may view shared memory.

These tests may read source or metadata. They must:
- be named as guards;
- assert only the structural rule;
- assert the rule so that a violation would fail them (a positive control, not a mutation run).

A source scan does not replace behavioural proof. Prefer encapsulation that makes the violation impossible, with a small guard that the encapsulation is respected.

## Contract tests at boundaries

A codec, validator or worker transport is tested as a contract:
- a round trip of each domain value;
- typed refusal of malformed, legacy, unknown or out-of-range input at **every** decode boundary, with nothing changed afterwards.

Legacy inputs are committed fixture files. They are not pinned by hash.

<a id="acceptance-cases"></a>
## Acceptance cases

Specs, stories and contracts state each acceptance case observable-first (owner decision 24ag):
- **The case.** Its scene, the observable a player or consumer sees, the defect's predicted observable and the tolerance set from that gap ([failure notes](#failure-notes)). For example: a ball dropped 1 m with e = 0.5 rebounds 0.25 m ± 0.1 m; a contact law that ignored e would return it to 1 m.
- **One test.** Each case maps to one test, or one theory row of an existing test, with its control and boundary inline (rule 5).
- **Structure apart.** A structural invariant, such as call counts, row families or "no `double`", is listed separately as an [architecture guard](#architecture-guards-a-separate-small-category) with its own one-line rationale, and is not called a defined-interface invariant.

Existing epics acceptance cases are not rewritten by this convention; later planning brings them to it.

<a id="implementer-test-brief"></a>
## Implementer test brief

Coordinators paste this paragraph into implementer prompts (owner decision 24ag):

> **Tests.**
> - Write the fewest tests that catch the defects that matter. Each acceptance row maps to one test, or to one theory row of an existing scenario.
> - Control and boundary checks go in as inline cases or extra assertions, not as new tests. Before adding a test, extend an existing scenario that builds a similar scene.
> - Arrange through a compiled Run (`LawScene`, `FixtureRun`, the integration harness, or a lesson). Observe what a player or consumer sees: positions, speeds, events in causal order, goal outcome, typed refusal, store balance, Reset and Save/Load.
> - Use a test-only interface only for a condition no Run can produce, and say which in the test. Never reproduce production steps in a helper.
> - A Run may read an internal through a test-only hook only as a labelled "precondition" that the case was staged, when no observable shows it; assert the outcome on observables.
> - Write each failure note as: defect → its predicted value → correct value. Set the tolerance inside that gap, at no more than half of it, and no tighter than the gameplay consequence needs.
> - Write expected values as cited literals from physics or the design doc. Never use production constants or formulas. Prefer invariants such as conservation, order independence and bounds.
> - Do not assert row counts, families, indices, pass masks, internal output ordering or call counts unless the spec names them as an architecture guard.
> - Report which acceptance rows each test covers.

<a id="reviewer-checklist"></a>
## Reviewer checklist

For each new or changed unit or integration test, confirm ([owner decision 24ag](#test-quality-rules)):
1. The assertion observes the failure its note names, not a proxy, and would fail under that defect (judged by reading; no mutation runs).
2. The test is refactor-safe: a correct internal refactor, such as merging row families, renaming an internal class, reordering internal output arrays or changing iteration counts, would not break it. If it would, and no gameplay or interface behaviour changed, that is a test-design finding (patch). A test through a [test-only interface](#test-only-interfaces), used under that section's rules, is judged instead by its outcomes-not-layout rule when the interface itself changes.
3. It goes through a defined interface. Any [test-only interface](#test-only-interfaces) has a stated reason no Run can produce the condition, and no duplicate Run test exists.
4. No helper mirrors the production pipeline.
5. The oracle is independent: cited literals, no production constants or formulas.
6. The defect's predicted value is stated; the tolerance sits inside the gap, at no more than half of it, no tighter than its named gameplay consequence needs (rule 4) and without surplus significant figures; a scene tolerance has its units and observation window.
7. Each control catches a distinct defect and asserts the outcome; the row's boundary values are present.
8. Count: could this test be a theory row or an assertion in an existing scenario? Does the net count match the new behaviours?
9. Structural checks are named architecture guards.
10. The hard rules hold: no hashes, no skips, deterministic.
11. Any internal read through a test-only hook on a Run is a labelled [setup precondition](#setup-preconditions): its message says "precondition", no observable could show the staged case, and the outcome is asserted on observables, not on the read.

Any failure is a finding against the slice.

---
title: 'Table-driven committed presentation query (S6, first slice)'
type: 'refactor'
created: '2026-11-21'
status: 'done'
baseline_revision: '0f571f61566e9acac444cd53d9a14b447d009fcc'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
warnings: [oversized]
deferred: []
---

<intent-contract>

## Intent

**Problem:** `WorkshopDeclaredPresentation.Query` (`engine/gpu/WorkshopDeclaredPresentation.cs:373`) selects the committed quantity for a presentation binding with one `switch` case per `PresentationDriver`. It has cyclomatic complexity 22 against the gate's limit of 25, and every capability that adds a committed driver adds a case, so the fourth new driver fails the maintainability gate inside an unrelated slice. No test proves that every driver value has a route.

**Approach:** Replace the `switch` with one static table keyed by the closed `PresentationDriver` enum, one row per continuous committed driver. Each row is a static function of the track and the committed read: the existing query function, or for the gas radius the inline case moved unchanged into its own static function, or for the transmission closure a static lambda returning `QueryTransmission(track, read).Closure`. Behaviour is preserved exactly; the proof is the existing presentation tests, one per driver. Add one behavioural test that every continuous driver value has a route, so this chain meets the S6 story's closing condition (owner decision 24h, 23 November 2026).

## Boundaries & Constraints

**Always:**
- Every current continuous committed driver presents the same value, from the same committed read set, with the same refusal type and message as before.
- A driver with no row, including an undefined enum value, is refused with the existing `ArgumentException("Unsupported committed presentation driver.")`. A table lookup that surfaces any other exception type for a missing row is a defect.
- The table is built once at type initialisation from static functions. The per-read path allocates nothing new and uses no reflection or runtime enum enumeration (the Animation worker is trimmed and ahead-of-time compiled).
- The table is keyed by the generic capability enum only. No element identity, package name or part kind appears in engine code.
- The route test runs a real compiled scene of a delivered part that declares each driver and the real presentation through their public constructors, takes its cases from the enum and the public `PresentationDriverRules`, finds the declaring part from the registered part definitions' presentation bindings (`PartDefinition.Presentation.Bindings`), and asserts behaviour, not the table's layout.

**Never:**
- A change to a query function's body, to `MapDiscreteState`, `StageRead`, `CommitRead`, the `PresentationDriver` enum, `PresentationDriverRules`, the bundle validator, the compiled scene, the wire schema or any element package.
- A table row for the event driver or for a discrete-state driver; a retained copy of the old `switch`; a second dispatch path; a default or fallback row; a test-only accessor on the production type; a test that reads the table or reflects into non-public members.
- Another per-capability chain (S6b–S6g) or the member-count limit (`ENGINE-CAPABILITY-INSTANCES`, owner decision 24h).
- A suppression, exclusion or threshold change in the maintainability gate. Mutants, browser runs, output hashes.

## I/O & Edge-Case Matrix

| Row | Input / State | Expected Output / Behavior | Error Handling |
|-----|--------------|---------------------------|----------------|
| M1 | A binding of each of the 18 continuous committed drivers and a committed read carrying its source quantity | The presented value follows that quantity under the binding's declared mapping and curve | No error expected |
| M2 | A wheel-angle binding whose source row is absent (existing test) | Construction is refused | `ArgumentException` with the existing absent-query message |
| M3 | Each `PresentationDriver` value except `Event` that `PresentationDriverRules.SupportsMapping(value, PresentationValueMapping.Identity)` admits, taken from the enum; for each, a delivered part whose declared presentation binds that driver, compiled into a real scene and given its committed read | The presentation constructs and presents a sample for that part's binding of that driver | A value that no delivered part declares fails the case; a missing route surfaces "Unsupported committed presentation driver." and fails |

</intent-contract>

## Code Map

Published S5c-3 remains the original dispatch baseline and policy revision. The current integration parent and owned-diff comparison is `676e2d81e58fa803f8c484eda759f73f0fe9ba8e`. The physical checkout is `/Users/aidan/orca/workspaces/tim/slice-s6-query`, initially clean, with no carried candidate or policy delta. Compare the archived parked work to the frontmatter revision and the resumed candidate to the integration parent. **Shape:** single structural slice, the continuous `Query` chain. **Tier:** engine, because the owned shared C# source lies outside the data-only allow-list. Probe below. [Run log E1](run-logs/spec-s6-table-driven-capability-plumbing.md#e1-published-baseline-and-effective-auto)

**Status: implementation verified.** Both required prerequisites passed and are on main. The corrected verification plan received independent Planning Scoped Pass in [E11](run-logs/spec-s6-table-driven-capability-plumbing.md#e11-current-reference-baseline-and-planning-audit). [E10](run-logs/spec-s6-table-driven-capability-plumbing.md#e10-published-prerequisites-and-bounded-replan) [E9](run-logs/spec-s6-table-driven-capability-plumbing.md#e9-root-ruling-and-prerequisite-dispatches) Independent Planning Scoped Pass in [E3](run-logs/spec-s6-table-driven-capability-plumbing.md#e3-independent-planning-scoped-pass). The pre-dispatch audits identified stale anchors and an invalid retargeted-track fixture. The current admission probe and baseline supersede their draft conclusions. S6b–S6g follow before the engine programme, and S6g closes the overall story. Owner decision 24h transfers the member-count rule to `ENGINE-CAPABILITY-INSTANCES`.

Owned scope:

- `engine/gpu/WorkshopDeclaredPresentation.cs` — the current continuous `Query` switch becomes a frozen table lookup. Its gas-radius case moves to a static function, preserving its source and refusal. No other member changes.
- `CuriousContraptions.tests/ComposableAnimationMappingTests.cs` — one M3 theory beside the existing missing-source boundary.
- `CuriousContraptions.tests/HoldTimerTests.cs` — extend the existing presentation test to check a visible, physically positive and shorter width during the same real counting window.
- `docs/planning/invest/delivery-batches.md` (S6 only if needed), `_bmad-output/implementation-artifacts/deferred-work.md` (S6 item), `TODO.md`, the S6 row in `sprint-status.yaml`, this contract and its run log.

`StageRead` is the sole caller (`WorkshopDeclaredPresentation.cs:286-292`). Event skips and StateValues routing remain there. `CorePresentationServices.Create` constructs the same shared evaluator. Existing schema, packages, TypeScript, hooks, tools and shared fixtures need no change.

### Parked baseline measurement

On original S5c-3, scratch CA1502 at threshold 14 confirmed `Query` 22, `.ctor` 19 and `AcceptEvents` 19. The parked solution capture contained 118 production members at 20 or above and zero above 25. AC1 requires neither `Query` nor the added helper to report at that threshold. [Run log E2](run-logs/spec-s6-table-driven-capability-plumbing.md#e2-dispatch-capability-probe-and-baseline-measurement)

### Capability probe

The original scout verified the prior membership and registered owners. Replanning compares the 18 surviving switch labels against current package bindings and the published exact-node event cutover. The shared compilation, typed read and presentation capabilities exist. Code 4 remains canonically retired, with a gap before `CommittedTimerProgress = 5`. `PresentationDriverWireCodesKeepTheRetiredSlotUndefined` and the existing codec refusal cover the published boundary. The exact static-frame surface precondition is already published. Enum-wide typed sampling is present, untested and supplied by M3. Source-value proof follows, with current quantity-specific tolerances. [Run log E2](run-logs/spec-s6-table-driven-capability-plumbing.md#e2-dispatch-capability-probe-and-baseline-measurement)

- **Present:** `CommittedWheelAngle`, `CommittedSurfaceDeflection`, `CommittedOscillatorPhase` -- `ComposableAnimationMappingTests.WorkshopDeclaredPresentation_OneCurveWithDifferentSources_ExponentialFollow` (`:379`) plus existing moving-guide and loaded/unloaded-bed controls in `ComposedPhysicalObservationTests` and `TrampolineTests`.
- **Present:** `CommittedSupply`, `CommittedCharge` -- `DeclaredPresentationTests.BatterySupplyAndEachChargeBoundaryUseActualCommittedRead` (`:490`; terminal and charge-mark colours).
- **Present:** `CommittedCount` -- `DeclaredPresentationTests.ClockTicksDrivePendulumPulseAndCounterLamps` (`:237`; committed counter dot lamps, with separate exact-node clock ring occurrences as a control).
- **Present:** `CommittedActivation` -- `DeclaredPresentationTests.CommittedLatchAndLampPreserveBothDirectionsAndDelayPhases` (`:415`; rocker scalar and lamp colours).
- **Present:** `CommittedTimerProgress` -- `ComposableSignalNodesTests.OnlyTheSelectedTimerChangesItsEventAndVisual` (`:325`; the selected binding equals 3 ticks of its duration, the other stays 0).
- **Present:** `CommittedTimerRemaining`, `CommittedTimerActive` -- `HoldTimerPresentationTests.ActualCommittedWindowDrivesAnchoredBarAndIndependentLampAndHiddenCatchUp` (`HoldTimerTests.cs:470`).
- **Present:** `CommittedElectricalSocket` -- `ElectricalNandPresentationTests.PictogramTruthDotsAndThreeLampsFollowCommittedRowsThroughReset` (`ElectricalNandTests.cs:345`), `BothGatePresentationTests.ThreeNativeLampsFollowCommittedInputsAndSupplyThroughHideAndReset` (`BothGateTests.cs:259`).
- **Present:** `CommittedActuatorDrive` -- `ClutchTests.ChildSupportedDriveAcceptsOwnedTargetChangesAndRefusesForeignRows` (`ClutchGeneralityTests.cs:511`; both powered samples equal 1).
- **Present:** `CommittedStoredFraction` -- `OwnedFiniteWorkTransactionTests.StoredFractionAndAvailabilityUsePreloadAndSameTimeCommittedState` (`:400-460`).
- **Present:** `CommittedRevoluteAngle` -- `ClutchTests.DifferentHingeSupportsPreserveProvenanceAndReadTheSelectedChildCoordinate` (`ClutchGeneralityTests.cs:214-215`; the sample equals the selected child coordinate and differs from the first) and `FanIntegrationTests.MotorLinkUsesDeclaredInputSenseAndActualShaftTravel` (`:575-577`).
- **Present:** `CommittedFlowSpeed` -- `FanIntegrationTests.CommittedFlowPhaseHoldsOnPauseStepsOnceAndResetsWithoutUnexposedDebit` (`:619-638`, rate integration, Pause/Step/Reset).
- **Present:** `CommittedGasRadius` -- `BalloonTests.RupturePrecedesTimedPartialLossAndPauseStepResumeResetOwnTheOpenStore` (`:221-224`).
- **Present:** `CommittedTransmissionClosure` -- `ClutchArtTests.ClutchScene_AnimatesPlatesLampAndShaftSpokesAcrossLifecycleAndResetsCleanly` (`ClutchTests.cs:1450`; plate positions across the lifecycle).
- **Present:** `CommittedRetentionReleased` -- `WoundSpringLifecycleTests.LatchTracksEightRadiansPerSimulationSecondAcrossSkippedFramesAndReversal` (`:56-88`).
- **Present:** wheel-guide absence is refused before sampling with `ArgumentException("Rope guide population differs from its installation.")`; `ComposableAnimationMappingTests.WorkshopDeclaredPresentationRefusesMissingOwnedGuideBeforeSampling` tests the refusal and a genuine-read control. [E12](run-logs/spec-s6-table-driven-capability-plumbing.md#e12-resumed-implementation-and-current-measurements)
- **Present:** the six discrete drivers through `MapDiscreteState` (`engine/gpu/WorkshopDeclaredPresentation.cs:554`) -- `WorkshopDeclaredPresentation_Discrete3State_AllThreeStatesAndTransitions`, `WorkshopDeclaredPresentation_UnifiedStateValues_AcrossActuatorContactAndTimer`. Unchanged by this slice.
- **Present:** compiling a scene of delivered parts and constructing the presentation from its committed read -- `ComposableAnimationMappingTests.WorkshopDeclaredPresentation_OneCurveWithDifferentSources_ExponentialFollow` (`:379-404`). Re-targeting a compiled track's driver is not a capability: the compiled scene refuses a track whose driver-specific source fields do not match its driver (`engine/gpu/WorkshopCompiledScene.cs:223-307`).
- The unsupported-driver refusal in `Query` is unreachable through `WorkshopCompiledScene` for an undefined value (`InvalidTrackFields`) or a discrete driver with a non-`StateValues` mapping (`InvalidBindingEvaluation`), each as "Compiled presentation track is invalid."; that invariant is verified by AC3. M3 executes the other side: every admitted continuous value reaches a row.

### Decisions

- **One slice per chain (decided): this slice is the `Query` chain.** The other chains follow as S6b–S6g (owner decisions O1 and 24h).
- **Scope of the table (decided): the 18 continuous drivers only.** The event driver has no committed query and the discrete drivers are selected by `Mapping == StateValues` in `StageRead`, not by driver; a row for either would change which refusal an invalid combination produces.
- **Proof (decided): existing tests per driver, plus one behavioural route theory (M3).** A row wired to the wrong function fails that driver's cited test, because each asserts a value only its own source produces. The route theory compiles a delivered part that declares each driver; it neither reads the table (`docs/testing-guidance.md:69`) nor adds a test double (`:31`).
- **Table type (decided):** a frozen dictionary from `PresentationDriver` to `Func<Track, WorkshopRead, float>`, built from `static` lambdas or method groups, read with `TryGetValue`; the miss branch throws `ArgumentException("Unsupported committed presentation driver.")`. `Track` is a private sealed class, so static lambdas are cached and the read allocates nothing.

### Owner decisions

- **O1 (21 November 2026), the size of S6: all capability plumbing.** S6 is not narrowed; S6b (the wire response codec) is first of the follow-ons.
- **24h (23 November 2026).** S6b–S6g run with S6, before the engine programme. S6 closes when every per-capability enum chain is a table with a test that every enum value has a route; the member-count limit moves to `ENGINE-CAPABILITY-INSTANCES`.

### Concurrency

S5c-3 remains the original implementation baseline. This checkout fast-forwarded once to published oscillator `676e2d81e58fa803f8c484eda759f73f0fe9ba8e` after archiving the exact parked candidate. Surface exact-frame admission and oscillator exact-node ring ownership stay intact. S6b follows S6 publication, then S6c–S6g before engine programme order 2. Root owns publication. [E10](run-logs/spec-s6-table-driven-capability-plumbing.md#e10-published-prerequisites-and-bounded-replan)

## Tasks & Acceptance

**Execution:**
1. `.tools/s6-evidence/` -- retain the baseline measurement from E2. Capture current baseline native reference-scene cost before engine edits (AC5). If the measurement shows a per-capability enum chain that the S6 Inventory (S6b's Code Map) neither assigns nor excludes, record it in the run log for the coordinator; do not edit the inventory or the Slices table.
2. `engine/gpu/WorkshopDeclaredPresentation.cs` -- replace the `switch` in `Query` with the table of the decision above and its lookup; move the gas-radius case into its own static function; the transmission-closure row is a static lambda in the table initialiser -- the refactor.
3. `CuriousContraptions.tests/ComposableAnimationMappingTests.cs` -- reconcile the parked M3 theory, deriving 18 cases from the admitted enum and mapping rules.
   `CuriousContraptions.tests/HoldTimerTests.cs` — extend the existing M1 presentation test to observe the intermediate committed state while still counting.
4. `.tools/s6-evidence/` -- measure candidate complexity and reference-scene cost before normal compiler capture. Record the results in the run log.
5. `docs/planning/invest/delivery-batches.md` S6 -- the planning work restates Outcome and Acceptance per owner decision 24h (every per-capability enum chain becomes a table with a test that every enum value has a route; no "member above 15", no "same totals"); read them on the baseline and edit only if they are not so restated. Keep the existing Closure, Inventory and Slices table unchanged, unless task 1 recorded an unassigned chain; in that case the coordinator amends the S6b inventory before this slice's review. `deferred-work.md` -- under the "S6:" item, one line: the first slice's chain is delivered by this candidate; S6b–S6g remain, per the Slices table. `TODO.md` -- what was verified before the commit, the remaining follow-ons, and nothing about this commit's approval or publication -- current documents.

**Acceptance Criteria:**
- AC1: Given the candidate, when the measurement in Verification runs, then `Query` and every member this slice adds report no CA1502 warning at threshold 14.
- AC2: Given the candidate, when the maintainability gate runs, then both canaries pass and metric and coupling violations are 0.
- AC3: Given the candidate diff of `engine/gpu/WorkshopDeclaredPresentation.cs`, when it is read, then the only changed members are `Query`, the new table and the extracted gas-radius function (the transmission-closure row is a static lambda inside the table initialiser, not a new member), and each continuous driver appears in exactly one table row, and the lookup's miss branch throws `ArgumentException("Unsupported committed presentation driver.")`; no indexer or cast-indexed array is used, so no other exception type can escape for a missing or undefined driver.
- AC4: Given the full local round with only the generated browser deferral, when it completes, then 8098 pass with zero failed and zero skipped in every project. This is the published oscillator baseline of 8080 plus 18 new M3 cases (24 committed drivers less six discrete drivers), including 7246 game tests. The Hold Timer repair extends one existing case.
- AC5: Given the same native reference scene and warmed committed-read workload on the baseline and candidate, when measured, then the candidate median of five runs is at most the slowest baseline run median (coordinator decision 42).

## Spec Change Log

- 2026-11-29 — Owner-authorized bounded replan after published oscillator and surface repairs. KEEP the parked Query route design and exact refusal. Retire the old count and evidence premises from active acceptance. Update M1 countdown proof, M3 membership and AC4 expectation. [E10](run-logs/spec-s6-table-driven-capability-plumbing.md#e10-published-prerequisites-and-bounded-replan)

## Review Triage Log

### 2026-11-28 — Review pass 1

- Verdicts: 5 findings — high 2, medium 2, low 0, false 1, maybe-false 0. [Evidence and independent receipts E8](run-logs/spec-s6-table-driven-capability-plumbing.md#e8-independent-review-and-scope-conflict)
- Findings:
  - `[false]` `[reject]` Blind Hunter gas-radius value coverage — the executed Balloon partial-loss test requires a changing sample radius and excludes a constant dry radius.
  - `[medium]` `[patch]` Verification Gap countdown read — existing Hold Timer full/expired endpoints admit a boolean instead of a decreasing width. Add one intermediate committed-read assertion to the existing test after scope resolution.
  - `[high]` `[intent_gap]` EFE1 oscillator pulse timing — count-jump replay stamps distinct events with one read time instead of their independently published occurrence times. Repair conflicts with the immutable event-route and committed-read constraints.
  - `[high]` `[intent_gap]` EFE2 compliant-surface source admission — compiled admission accepts a shape-valid binding with no resolvable surface, then presentation construction throws. Repair conflicts with the immutable compilation/contract scope.
  - `[medium]` `[patch]` EFE3 countdown proof — same missing mid-window observation as Verification Gap. A single bounded repair covers both rows.

### 2026-11-29 — Review pass 2

- Verdicts: 3 findings — high 0, medium 2, low 0, false 1, maybe-false 0. [E16](run-logs/spec-s6-table-driven-capability-plumbing.md#e16-affected-review-and-hold-timer-proof-repair)
- Findings:
  - `[false]` `[reject]` Blind gas-radius gap — the executed Balloon test still asserts an independent partially deflated radius range that excludes constant dry radius, with matching source and read behavior.
  - `[medium]` `[patch]` Blind stuck intermediate width — a constant interior width could pass the broad band and both endpoints. Add a second separated Counting observation with a visible decrease.
  - `[medium]` `[patch]` Verification Gap authored linear width — the broad band admits a player-visible nonlinear width error. Prove the independently expected remaining width at an interior commit with a gameplay-scale tolerance.

### 2026-11-29 — Review pass 3

- Verdicts: 2 findings — high 0, medium 2, low 0, false 0, maybe-false 0. [E18](run-logs/spec-s6-table-driven-capability-plumbing.md#e18-review-pass-3-and-causal-width-proof)
- Findings:
  - `[medium]` `[patch]` Blind midpoint plateau — the visible bar can retain its early width past the midpoint despite elapsed time. Observe the actual midpoint with the existing width allowance.
  - `[medium]` `[patch]` Verification Gap nonlinear countdown — a read can render a fast middle and slow edges while leaving both current samples in the allowed width band. Compare losses over equal intervals with the same gameplay-scale allowance.

### 2026-11-29 — Review pass 4

- Verdicts: 3 findings — high 0, medium 0, low 1, false 2, maybe-false 0. [E20](run-logs/spec-s6-table-driven-capability-plumbing.md#e20-affected-review-pass-4)
- Findings:
  - `[false]` `[reject]` Blind late-counting plateau — the changed enum-to-function selection provides no width threshold or late timing path. The unchanged named timer formula and authored endpoints refute a currently reachable quarter-width floor.
  - `[low]` `[patch]` Engine audit’s stale brief — cite the passing E19 proof and the actual next checks. This record correction does not change any proof input.
  - `[false]` `[reject]` Verification Gap 0.20 floor — a new arbitrary Counting-only floor has no source path in the affected code. E19 executes the required linear width, equal-interval behavior and visibility through the committed interface.

- **Final diff scope Pass.** The eight owned paths over the exact integration parent contain one dispatch change, two native proof files and necessary slice records. No justified further simplification. [E21](run-logs/spec-s6-table-driven-capability-plumbing.md#e21-final-scope-authoritative-native-round-and-close)

## Design Notes

1. Behaviour and scope. Preserve native continuous binding values and typed refusals while replacing dispatch. REQ-06/07/08/12/14 and S6 apply.
2. Reusable primitive. Frozen enum to static `Func<Track, WorkshopRead, float>` lookup. Existing functions preserve the read quantity, units and valid domain.
3. Declared composition. Package bindings specify source, mapping, curve and target separately. Compiled handles and a generic driver select the read.
4. Execution. Admission resolves declared references into tracks. Animation stages a committed read and uses one table lookup per continuous track. Rendering samples the staged inputs at committed time.
5. Ownership. Animation remains the sole cosmetic writer. Simulation remains authoritative. Lifecycle, save/load, clock and atomic admission retain their contracts.
6. Generality. M3 discovers every continuous driver from the enum and checks the compiled binding's typed identity. M1 supplies independent quantity/variation controls and M2 the absent-source refusal.
7. Deletion. The continuous switch and its inline gas-radius case are removed. The extracted gas helper preserves the calculation and refusal; the closure lambda still reads the same field.
8. Prerequisites. S5c-3 is published and the scout found no missing capability. E1–E5, E7–E9 and D1–D5/D7 apply to the affected read/admission path. E6 and D6 require no new proof because assets and physics laws are unchanged.

## Implementation Notes

- Retained implementation owner: Orca task `task_0e1470441b87`, fresh dispatch `ctx_dd48ce6d4274`, baseline `0f571f61566e9acac444cd53d9a14b447d009fcc`. The pre-edit capability probe and candidate’s native measurements are in [E4](run-logs/spec-s6-table-driven-capability-plumbing.md#e4-implementation-and-native-measurements).

- Inspected the full seven-path owned diff from the published baseline before the full round. The runtime change is one lookup with no duplicate dispatch, the theory adds no product test hooks, and the other changes are native slice records. `git diff --check` passed with the new run log intent-added. [E5](run-logs/spec-s6-table-driven-capability-plumbing.md#e5-matching-captures-maintainability-and-affected-checks)

- The parked candidate handoff passed 7790 tests with zero failures and zero skips. [E6](run-logs/spec-s6-table-driven-capability-plumbing.md#e6-full-local-round-and-handoff)

- Resumed as the same retained owner in Orca dispatch `ctx_8cf66c8b4cc6`. Reconciled against the integration parent and preserved the parked history. [E12](run-logs/spec-s6-table-driven-capability-plumbing.md#e12-resumed-implementation-and-current-measurements)

- Inspected the eight-path owned diff from the integration parent, including the new run log and carried planning records. The Query slice replaces one dispatch, adds no per-read state or duplicate path, and keeps the published prerequisites intact. Whitespace checks passed for the integrated parent and the candidate. [E13](run-logs/spec-s6-table-driven-capability-plumbing.md#e13-matching-captures-maintainability-and-affected-tests)

- The resumed handoff round passed 8098 tests before the test-only repair. [E14](run-logs/spec-s6-table-driven-capability-plumbing.md#e14-authoritative-local-round-and-resumed-handoff)

- Retained owner dispatch `ctx_3a90be383fc4` repaired both E16 Hold Timer findings in its existing case. The repair diff and whitespace check passed owner inspection. [E17](run-logs/spec-s6-table-driven-capability-plumbing.md#e17-hold-timer-proof-repair-and-matching-checks)

- Retained owner dispatch `ctx_0d46353be7e7` added the E18 midpoint and equal-interval loss checks to the same Hold Timer case. [E19](run-logs/spec-s6-table-driven-capability-plumbing.md#e19-hold-timer-midpoint-and-equal-interval-proof)

## Verification

Executor and matching evidence. The retained owner runs current AC1 and AC5 first, then the five pinned Debug compiler captures, maintainability, affected checks and one full local round using those binlogs and the generated browser deferral. E4–E6 apply to the parked candidate. Current measurements and configuration are in [E12](run-logs/spec-s6-table-driven-capability-plumbing.md#e12-resumed-implementation-and-current-measurements). Matching compiler, maintainability and affected-test receipts and invalidating inputs are in [E13](run-logs/spec-s6-table-driven-capability-plumbing.md#e13-matching-captures-maintainability-and-affected-tests). For the current E18 repair, the retained owner recaptured the two test-containing Debug builds, retained the exact web and file-app captures, ran the maintainability gate and ran the repaired case. The coordinator owns re-review, final scope, the final full round and normal hooks. [E19](run-logs/spec-s6-table-driven-capability-plumbing.md#e19-hold-timer-midpoint-and-equal-interval-proof)

Environment: the pinned toolchain first on `PATH`: `PATH=$HOME/.local/share/tim-toolchain/dotnet-10.0.403:$HOME/.local/share/tim-toolchain/node-v26.12.1-darwin-arm64/bin:$PATH` and `DOTNET_ROOT=$HOME/.local/share/tim-toolchain/dotnet-10.0.403` (on this host the default `PATH` has Homebrew node v26.13.1 and a dotnet without `wasm-tools`, so the capture's node check and the web build fail otherwise); record the session environment check in the run log.

**Commands:**
- AC1. Use the existing Anvil-validated scratch `metrics.targets` and threshold 14 config to build `CuriousContraptions.slnx -noAutoResponse --artifacts-path <fresh scratch directory> -nologo -v q --no-incremental -p:CustomAfterMicrosoftCommonTargets=<physical root>/.tools/s6-evidence/metrics.targets`. Preserve its complete terminal log and exit separately from compiler captures. Handoff receipts are `resume-metrics-inline.{log,exit}`. No candidate `Query`, table or added helper CA1502 warning is expected. E2's original measurements stay historical.
- AC5. Measure the same 23-track Battery, System Clock, Pulley, Fan and Balloon scene and repeated admitted `Accept` inputs on both sides. Run `caffeinate -i dotnet test CuriousContraptions.tests/CuriousContraptions.tests.csproj -c Debug -f net10.0 --nologo -noAutoResponse -p:Optimize=true -p:CustomAfterMicrosoftCommonTargets=<physical root>/.tools/s6-evidence/measurement.targets --logger 'console;verbosity=detailed' --filter FullyQualifiedName~CommittedReadMeasurement.MeasureCommittedRead -- RunConfiguration.TreatNoTestsAsError=true`. Use normal Debug paths because the shared native harness loads the Animation worker from those paths. Run before fresh normal compiler captures, with no scratch test input in the captures. Use unchanged scratch source, and keep complete logs and terminal exits in `.tools/s6-evidence/resume-baseline.{log,exit}` and `resume-candidate-inline.{log,exit}`, with the first attempt in `resume-candidate.{log,exit}`. Baseline limit is 1975.78 ns/read. [E11](run-logs/spec-s6-table-driven-capability-plumbing.md#e11-current-reference-baseline-and-planning-audit)
- The five compiler-log capture commands from `docs/delivery-workflow.md` -- expected: every build succeeds.
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .` -- expected: both canary `PASS` lines, the `Coupling dependencies:` summary, `violations=0`.
- `dotnet test CuriousContraptions.tests/CuriousContraptions.tests.csproj -c Debug -f net10.0 --no-build --no-restore --nologo -noAutoResponse --filter "FullyQualifiedName~ComposableAnimationMappingTests|FullyQualifiedName~DeclaredPresentationTests|FullyQualifiedName~ComposableSignalNodesTests|FullyQualifiedName~HoldTimerPresentationTests|FullyQualifiedName~ElectricalNandPresentationTests|FullyQualifiedName~BothGatePresentationTests|FullyQualifiedName~OwnedFiniteWorkTransactionTests|FullyQualifiedName~BalloonTests|FullyQualifiedName~ClutchTests|FullyQualifiedName~ClutchArtTests|FullyQualifiedName~FanIntegrationTests|FullyQualifiedName~WoundSpringLifecycleTests|FullyQualifiedName~ComposedPhysicalObservationTests|FullyQualifiedName~TrampolineTests" -- RunConfiguration.TreatNoTestsAsError=true` -- expected: all selected cases pass, including 18 M3 rows, zero failed and zero skipped. `ClutchTests` is the partial class that `ClutchGeneralityTests.cs` extends.
- `git add -N _bmad-output/implementation-artifacts/spec-s6-table-driven-capability-plumbing.md _bmad-output/implementation-artifacts/run-logs/spec-s6-table-driven-capability-plumbing.md`, then `git diff --check <integration parent>` -- expected: clean. The registration check is not required: no package, port, parameter, wire field, test file or tool is added or renamed (the theory goes into an existing test file).
- One full local round under `caffeinate -i` using the generated browser-only filter and exact compiler log directory. Use the pinned toolchain in `docs/delivery-workflow.md#local-test-authority`; keep an intact log, elapsed wall time, deferral filter and terminal exit receipt under `$HOME/.local/share/tim-toolchain/logs/slice-s6-query/<round>/`. Emit the Orca handoff after the round exits. The expected result is AC4.

**Manual checks (if no CLI):**
- AC3: read the owned diff of the engine file against the baseline, including the lookup's miss branch.

### Acceptance-to-test table

M1 reuses its existing quantity-specific tolerances and controls. M2 asserts the published guide-population refusal and samples the equivalent scene with its genuine guide. M3 compares typed identities and needs no float tolerance.

| Rows | Named discriminating test | Control and boundary | Execution |
|---|---|---|---|
| M1 | Per driver, the test cited in the capability probe. Hold Timer uses `ActualCommittedWindowDrivesAnchoredBarAndIndependentLampAndHiddenCatchUp`. | Three actual Counting commits include the midpoint and show a visible positive bar that shrinks and tracks the independent CAT-033 width within 0.10 m. Loss over two equal elapsed intervals agrees within the same 0.10 m. Full, expired, lamp, hidden catch-up and stale-read controls remain. | [E19](run-logs/spec-s6-table-driven-capability-plumbing.md#e19-hold-timer-midpoint-and-equal-interval-proof), repaired Hold Timer case passed. [E13](run-logs/spec-s6-table-driven-capability-plumbing.md#e13-matching-captures-maintainability-and-affected-tests) covers the other M1 tests. |
| M2 | `ComposableAnimationMappingTests.WorkshopDeclaredPresentationRefusesMissingOwnedGuideBeforeSampling` (published, wheel angle) | The same one-Pulley scene with its genuine guide row constructs and samples. The existing wheel-angle mapping case also passes the guide-present path | [E13](run-logs/spec-s6-table-driven-capability-plumbing.md#e13-matching-captures-maintainability-and-affected-tests), both cases passed |
| M3 | `ComposableAnimationMappingTests.EveryContinuousCommittedDriverHasACommittedQueryRoute` (new theory). Enum values exclude `Event` and admit `Identity` under `PresentationDriverRules.SupportsMapping`. Select the first registered definition by ordinal `PartId` and its first declared binding of the driver. Place the part with `WorkshopInput.Generic` and use revision-2 `WorkshopIntegrationHarness.Building`. From the admitted scene find that owner's compiled driver and binding ordinal, then assert one production `Advance` sample matching typed `Target`, `Owner` and `Binding` at committed tick × physical steps per commit. | Missing declaration, route, compiled track or identified sample fails. Use fixed authored inputs, including Fan’s default selection. Event and six discrete cases stay with S6c. An admission discrepancy returns to planning with its driver, owner and refusal. | [E13](run-logs/spec-s6-table-driven-capability-plumbing.md#e13-matching-captures-maintainability-and-affected-tests), 18 passed |
| AC1 | Scratch threshold-14 CA1502 measurement | The changed or added members must pass the scratch threshold | [E12](run-logs/spec-s6-table-driven-capability-plumbing.md#e12-resumed-implementation-and-current-measurements), no threshold-14 warning in those members |
| AC2 | `VerifyPolicy --maintainability` | Both metric and coupling canaries | [E19](run-logs/spec-s6-table-driven-capability-plumbing.md#e19-hold-timer-midpoint-and-equal-interval-proof), both passed, zero metric and coupling violations |
| AC3 | Manual inspection of the engine diff | Compiled admission rejects an undefined driver. M3 covers the valid continuous side | [E13](run-logs/spec-s6-table-driven-capability-plumbing.md#e13-matching-captures-maintainability-and-affected-tests), 18 rows and the typed miss confirmed |
| AC4 | `dotnet test` full local round with generated browser deferral | Five projects, baseline plus 18, zero failed and zero skipped | [E21](run-logs/spec-s6-table-driven-capability-plumbing.md#e21-final-scope-authoritative-native-round-and-close), final native 8098 passed with zero failed or skipped |
| AC5 | Scratch `CommittedReadMeasurement.MeasureCommittedRead` on baseline and candidate | Same admitted scene and publication sequence, measured through actual `Accept` | [E12](run-logs/spec-s6-table-driven-capability-plumbing.md#e12-resumed-implementation-and-current-measurements), 1954.24 ns/read median against 1975.78 ns/read limit |

## Auto Run Result

- Bounded replan from published oscillator after both E9 prerequisite repairs. The original working diff, gate and review evidence remain as parked history. [E10](run-logs/spec-s6-table-driven-capability-plumbing.md#e10-published-prerequisites-and-bounded-replan)

- The continuous Query path uses one frozen table of 18 typed routes, retaining the current committed-source functions and typed missing-route refusal. The theory exercises the compiled typed samples, and the existing Hold Timer test proves the visible reading across its declared counting interval. The runtime and test paths are in the Code Map. Five slice records capture the verified integration and scope.
- Affected review and final scope passed. The final native round was **8098/0/0** in **732.72 s** with five matching compiler captures. Both E9 canaries passed with zero violations. Native reference median **1954.24 ns/read** met the **1975.78 ns/read** limit. [E21](run-logs/spec-s6-table-driven-capability-plumbing.md#e21-final-scope-authoritative-native-round-and-close)
- The triage repaired the Hold Timer proof and current brief, and reconciled both originally blocking engine findings with their published fixes. No in-scope repair is open. Browser, WASM AOT execution, remote build, Pages artifact, deployment, device performance and release qualification remain unverified.

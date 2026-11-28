---
title: 'System Clock indicator uses physical ring occurrences (S6 prerequisite)'
type: 'bugfix'
created: '2026-11-29'
status: 'done'
baseline_revision: '520956207966d865c22dec73c1952e80ceb40ced'
review_loop_iteration: 0
followup_review_recommended: false
context: [docs/planning/elements/CAT-017-clock.md, docs/testing-guidance.md, _bmad/custom/project-engineering-contract.md, _bmad/custom/element-free-engine-design.md, _bmad/custom/element-free-engine-review.md]
warnings: [oversized]
deferred:
  - summary: >-
      Correct the older CAT-017 prose about multiple signal-node admission.
    evidence: |-
      The shipped Clock uses one signal. The generic validator admits several typed nodes in one declaration, as shown by ComposableSignalNodesTests.Entry and SameKindEventCuesSelectTheirExactSiblingAndReset. The stale descriptive clause lies outside the pass-three repair closure.
    location: >-
      docs/planning/elements/CAT-017-clock.md:76
    severity: low
---

<intent-contract>

## Intent

**Problem.** The System Clock indicator derives flashes from committed oscillator count changes and timestamps every inferred occurrence at the same read instant. A read gap combines physically distinct pulses into one visual onset.

**Approach.** Route the three indicator colour bindings through the existing typed `TriggerActivated` event on the exact declared signal node, using each production ring record's sequence and time. Remove the former presentation driver and its exclusive state and cases.

## Boundaries & Constraints

**Always.** Preserve CAT-017's pulse train, committed oscillator count and Counter behavior, pendulum committed phase and authored reset values. Keep the current per-channel RGB endpoints, 0.25 s LinearDecay, Maximum overlap, peak zero, DeferUntilVisible and EventTimeRetainFirstFrame. Keep all supported serialized identities and refuse unsupported input with the current typed boundary. Use gameplay or defined-interface comparisons.

**Never.** Count-based occurrence reconstruction, support for the retired driver, new physical or animation laws, a Query dispatch refactor, or worktree-wide cleanup. Browser, release and P0 qualification remain with their assigned gates.

## I/O & Edge-Case Matrix

| Row | Input / state | Expected output / behavior | Error handling |
| --- | --- | --- | --- |
| M1 | Two real oscillator pulses separated in time, with the committed read delayed across both | Each exact-source record drives its own authored flash time; the effect decays from the applicable onset, overlapping envelopes combine by maximum, and the RGB channels return to idle | Idle before onset and after expiration |
| M2 | The real committed read advances across the same pulses with event delivery withheld; an event of the same kind from a different real signal is delivered separately | The count changes and no indicator flash occurs in either control; source-matched ring delivery starts the cue | Foreign in-world signal is ignored for this track |
| M3 | Hidden event, time advances past expiry, the indicator becomes visible; ordinary Pause, Step, Resume and Reset | Retain initial visible feedback, then sample elapsed event time. Only committed advancing simulation owns additional pulse occurrences; Reset restores idle presentation and a clean run | No invented count catch-up or pre-Reset replay |
| M4 | Compiled track carries the retired numeric driver; current driver values go through the same boundary | Existing supported driver identities remain canonical | Current validation refuses the retired value before installation |

</intent-contract>

## Code Map

**Baseline.** `520956207966d865c22dec73c1952e80ceb40ced`, parent `e4a198276a4e14633a9d841d720c05d2400ad9a9`, clean and exact published `origin/main`. Surface receipt and Auto preflight in [E1](run-logs/spec-s6-oscillator-occurrence.md#e1-entry-and-published-surface).

**Status.** Independent planning, affected review, final scope and matching local verification passed. See [E4](run-logs/spec-s6-oscillator-occurrence.md#e4-planning-scoped-pass). Engine prerequisite, engine tier; single behavior closure for the shipped CAT-017.

### Capability probe

- **Present.** `ActivationNetwork.QueueTimedOccurrences` and `EventRecordProducer.Stage` publish each oscillator pulse with exact source and physical time. `ASuppliedOscillatorPublishesOneTriggerPerPulseAtEveryCadence` and `AfterADiscardTheCommittedPulseIsSequenceOne` prove production occurrence and commit semantics.
- **Present.** `SignalObservationRules.Supports`, `SignalBundleValidation.ValidatePresentation`, `WorkshopSceneCompiler` and `WorkshopCompiledScene.InvalidSignalBinding` support exact typed signal event selection. `ComposableSignalNodesTests.SameKindEventCuesSelectTheirExactSiblingAndReset` exercises exact routing; the registered Clock RGB combination is present, untested.
- **Present.** `WorkshopDeclaredPresentation.AcceptEvents` reserves every match before enqueuing its own sequence and physical time. `EventRingConsumerTests` covers epoch/duplicate/refusal, fractional time, delayed sampling and lifecycle. The Clock read-gap and read-only controls are present, untested.
- **Present.** `PresentationDriverRules.Supports`, `AnimationImpulseDefinition` and `DeclaredPresentationTests.DeclaredImpulseChoicesSurviveBundleCompilerWireAndActualEvaluation` prove generic LinearDecay, Maximum, visibility and timed retention. Clock-specific Reset and a due paused Step are present, untested.
- **Direct closure and decisions.** Owned paths below and [E2](run-logs/spec-s6-oscillator-occurrence.md#e2-capability-probe-and-proof-design); no missing/narrower capability or open owner decision. Reuse the existing event delivery and canonical wire discriminants, with 4 undefined. Engine tier is required by the shared declaration, admission, runtime and test paths.

**Owned paths.** `elements/SystemClock/SystemClockElementDeclaration.cs`, `CuriousContraptions.Abstractions/ElementPresentation.cs`, `CuriousContraptions.Abstractions.Signal/SignalObservationRules.cs`, `CuriousContraptions.Bundle/BundleValidator.cs`, `engine/gpu/WorkshopDeclaredPresentation.cs`, `CuriousContraptions.tests/ClockGuardTests.cs`, `CuriousContraptions.tests/ClockTests.cs`, `CuriousContraptions.tests/ComposableAnimationMappingTests.cs`, `CuriousContraptions.tests/CompiledSceneBoundaryTests.cs`, `CuriousContraptions.tests/DeclaredPresentationTests.cs`, `CuriousContraptions.tests/EventRingConsumerTests.cs`, `docs/planning/elements/CAT-017-clock.md`, `docs/planning/elements/readiness/batch-b.md`, `TODO.md`, this contract and its run log. The pass-three documentation deferral adds only its required entry in `deferred-work.md`. The existing production integration harness and raw codec fixtures supply proof seams. `EventRingConsumerTests.TheBundleRefusesEveryMalformedEventBinding` owns the explicit list of cue-producing packages.

**Reuse.** `EventRecordProducerTests.ASuppliedOscillatorPublishesOneTriggerPerPulseAtEveryCadence` covers current source and authored cadence; `WorkshopDeclaredPresentation.Matches` and `AcceptEvents` match signal node and kind, validate sequence and enqueue at `EventTime`; `PresentationDriverRules.Supports` admits event impulse tracks.

## Tasks & Acceptance

- [x] `elements/SystemClock/SystemClockElementDeclaration.cs` declares the existing RGB recipe against the typed signal event.
- [x] The affected abstraction, bundle and presentation classes retire the superseded count-driven presentation cases and exact associated state. Retain legitimate committed reads and use the existing wire refusal.
- [x] Update the affected native test and CAT-017 live documentation closure including existing count-driven flash tests, the malformed compiled-track matrix and the shipped cue inventory. Reconcile CAT-017 and Batch B’s superseded historical capacity wording with shared demand-grown event/animation ownership and the same deferred saturation qualification.

- AC1. Given the registered Clock and Counter powered and linked, when two or more intended intervals elapse, the native signal count and Counter reflect the same intended pulses and the pendulum follows committed phase.
- AC2. Given normal supported declarations/compiled tracks, when the Clock is compiled and read through the current codec, its exact typed RGB event bindings and authored pendulum mapping survive using canonical supported identities.

## Spec Change Log

## Review Triage Log

### 2026-11-29 — Review pass 1

- Verdicts: 8 findings — high 0, medium 5, low 0, false 3, maybe-false 0. [E8](run-logs/spec-s6-oscillator-occurrence.md#e8-engine-review-pass-one)
- `[false] [reject]` Blind Hunter ring lapse is the documented out-of-retention skip and enters no new ordinary-use defect. [E8](run-logs/spec-s6-oscillator-occurrence.md#e8-engine-review-pass-one)
- `[medium] [patch]` Blind Hunter exact intermediate angles and Counter colour pin harmless arithmetic. Assert purposeful follow/tween progression with gameplay-scale tolerances.
- `[medium] [patch]` Blind Hunter save/load continuation observes only the Counter. Sample a fresh real Clock ring pulse from the loaded scene and its RGB response.
- `[false] [reject]` Verification Gap ring lapse duplicates the contractual out-of-retention skip. [E8](run-logs/spec-s6-oscillator-occurrence.md#e8-engine-review-pass-one)
- `[medium] [patch]` Verification Gap coincident power-loss control omits the new occurrence boundary. Prove suppressed event and idle indicator, then resumed cadence and feedback from native records.
- `[medium] [patch]` Verification Gap retired-driver wire test mutates an unrelated Counter binding. Isolate raw driver 4 against the real Clock compiled source or typed discriminant admission on both boundaries.
- `[medium] [patch]` Edge Case Hunter hidden assertions must preserve owner-wide suppression. Check all Clock tracks during hidden and retained rebind comparisons.
- `[false] [reject]` Forward-Only's proposed ratings change addresses the current electrical declaration role and a recorded separate design item, with no fallback or obsolete-input compatibility in this candidate. [E8](run-logs/spec-s6-oscillator-occurrence.md#e8-engine-review-pass-one)


### 2026-11-29 — Review pass 2

- Verdicts: 9 findings — high 0, medium 8, low 0, false 1, maybe-false 0. [E10](run-logs/spec-s6-oscillator-occurrence.md#e10-affected-review-pass-two)
- `[medium] [patch]` Blind Hunter compiled refusal asserts the private nested diagnostic instead of the typed boundary.
- `[false] [reject]` Blind Hunter's lost save-parameter case is already discriminated by the existing 0.1 s and 12 s production save/restore cases. The current replay observes a different boundary, the loaded scene's native ring cue and Counter. [E10](run-logs/spec-s6-oscillator-occurrence.md#e10-affected-review-pass-two)
- `[medium] [patch]` Edge Case Hunter's supply-loss window ends before another interval could be incorrectly emitted.
- `[medium] [patch]` Edge Case Hunter's reveal check leaves the green and blue tracks unobserved after hidden suppression.
- `[medium] [patch]` Edge Case Hunter confirms the private wire diagnostic pin.
- `[medium] [patch]` Verification Gap confirms all RGB channels must show the retained first visible effect and elapsed reset.
- `[medium] [patch]` Verification Gap confirms both codec boundaries can use only the typed reason and independent raw enum guard.
- `[medium] [patch]` Element-Free Engine confirms M3 needs all channels on reveal and subsequent expiry.
- `[medium] [patch]` Element-Free Engine confirms M4 has unjustified dependence on private exception text.


### 2026-11-29 — Review pass 3

- Verdicts: 2 findings — high 0, medium 1, low 1, false 0, maybe-false 0. [E12](run-logs/spec-s6-oscillator-occurrence.md#e12-affected-review-pass-three)
- `[medium] [patch]` Verification Gap shows an Event-defaulting decoder could still refuse raw 4 on the incompatible pendulum shape. Poison the forced-present driver of the actual Clock Event track, using the supported unmodified control and typed boundary.
- `[low] [defer]` Element-Free Engine found older CAT-017 prose says a second node capability is refused. The descriptive clause is outside the repair diff and its callers and breaks no gameplay, admission or required-now criterion. [Owned follow-up](deferred-work.md#clock-composed-signal-documentation)


### 2026-11-29 — Review pass 4

- Verdicts: 0 findings. The M4 fixture passes the affected Verification Gap, Forward-Only and Element-Free Engine lenses. The prior documentation deferral remains owned. [E14](run-logs/spec-s6-oscillator-occurrence.md#e14-affected-review-pass-four)

## Design Notes

1. **Behavior.** Deliver the CAT-017 indicator repair and preserve timed physical pulses and exact Reset under REQ-12 and REQ-14.
2. **Reusable primitive.** Existing typed signal event tracks and f32 impulse mappings consume exact physical event sequence and time.
3. **Declaration.** The three package tracks target their original distinct channels, select the exact signal with magnitude Any (production pulses have magnitude zero) and keep the authored recipe.
4. **Execution.** Bundle admission → compiled activation node → production events → monotonic ring delivery → shared generic impulse evaluator.
5. **Owners.** Physics owns observations and event occurrences; animation owns the material values. The existing install/Reset and wire validation boundaries govern rejection and replacement.
6. **Generality.** Use independently powered and timed native signals, a last-read-only evaluator, one first-only sample and a second sample where overlapping envelopes distinguish Maximum from additive policies.
7. **Deletion.** Drop `CommittedOscillatorPulse` and exclusive count tracking/cases. Preserve supported numeric identities and leave the retired raw number undefined.
8. **Uncertainty.** The probe found no missing capability or owner decision. The current CAT-017 row requires atomic saturation handling with shared demand-sized storage; P0-032 and P0-034 own stress qualification. See E3. Query and S6c driver membership will be rederived in their own slices. Browser, release and P0 evidence remains at its named gates.

## Implementation Notes

Fresh implementation owner `ctx_f06270094f2a` / `task_e78d0477dde5` is a checkout-local Orca Codex session without inherited conversation, retained for repairs.

Coordinator owns status, TODO, final evidence and the single candidate commit. The implementation owner edits the planned product, tests and affected CAT documentation and updates the contract’s acceptance-to-test run citations and run log handoff evidence. Root owns publication.

The implementation owner inspected the full product/test/doc diff from the baseline for duplicate rules, needless state and unrelated churn. The only occurrence path is the existing generic event path. Package data keeps the Clock-specific recipe and the compiled node selects the signal. The removed count state had no other owner or caller; the pendulum and Counter keep their committed reads.

## Verification

Use matching warning-free compiler captures, applicable scoped native and emitted checks, both E9 canaries at handoff and final verification, one full local solution round per required candidate with only the generated browser deferral, normal hooks, and independent committed SnapshotApproval. The implementer runs the first matching full handoff round. The coordinator executes final E9 and reuses the handoff full round if relevant inputs remain unchanged, otherwise executes the final full round with matching compiler evidence. Applicable emitted Node harnesses are part of the native solution round. Capture exact command lines, logs, times and numeric exits under `$HOME/.local/share/tim-toolchain/logs/slice-s6-oscillator-occurrence/<dispatch>/`, using checkout-local Orca terminal exit events. Use the pinned SDK and Node paths recorded in E1. No live output polling. No local Release worker build, web publish or CI work. Root owns publication. [Local authority](../../docs/delivery-workflow.md#local-test-authority)

The implementation owner executes the five matching Debug compiler captures (including the PLAYTEST variant, Debug web compile and both policy app compiles), E9 in its isolated build root, then scoped native checks and the Debug net10.0 handoff round without rebuilding. Reuse depends on unchanged product/test sources, project configuration, generated package/wire inputs, dependencies and pinned tooling. The coordinator owns the normal hooks and final candidate evidence. No registration or policy-tool harness trigger applies to the planned edits.

Compiler, maintainability and scoped native results are in [E5](run-logs/spec-s6-oscillator-occurrence.md#e5-matching-builds-e9-and-affected-native-checks). The full native handoff round passed 8,080/0/0 on the E5 captures. [E6](run-logs/spec-s6-oscillator-occurrence.md#e6-full-native-handoff-round)

Review repair recaptured both solution variants and passed all 14 affected named cases. The earlier full round describes the pre-repair inputs. [E9](run-logs/spec-s6-oscillator-occurrence.md#e9-test-only-review-repair)

The second test-only repair recaptured both solution variants and passed all 23 affected named cases. [E11](run-logs/spec-s6-oscillator-occurrence.md#e11-second-test-only-review-repair)

The M4 Event fixture repair recaptured both solution variants and passed all 10 affected named cases. [E13](run-logs/spec-s6-oscillator-occurrence.md#e13-retired-driver-event-fixture)

The authoritative final local round and compiler references are in [E15](run-logs/spec-s6-oscillator-occurrence.md#e15-final-scope-authoritative-native-round-and-close).

### Acceptance-to-test table

| Row | Planned test and meaningful control/boundary | Run |
| --- | --- | --- |
| M1 | `ClockGuardTests.ClockIndicatorUsesEachRingOccurrenceAcrossACommittedReadGap`: a real two-record delivery after one committed-read jump, with idle before onset, first-only decay, second onset and maximum overlap, then expiration on all RGB channels. | E5; E11 `scoped.log:31` |
| M2 | `ClockGuardTests.ClockIndicatorIgnoresCommittedCountsAndForeignSignalEvents`: install at nonzero count and accept a live read jump with delivery held, then deliver a genuine earlier same-kind foreign signal before the exact-source positive. | E5; E11 `scoped.log:22` |
| M3 | `DeclaredPresentationTests.CommittedClockRetainsHiddenAndSkippedFirstFrameAndResetCancelsIt` and `SameWorldPrepareCommitRetainsConsumedHiddenAndInProgressChannels` verify owner-wide suppression, authored gold RGB on reveal and idle RGB on the next sample. `ClockGuardTests.ClockEventPresentationFollowsPauseStepResumeAndReset` verifies frozen time, a due Step, old-epoch refusal and a fresh post-Reset pulse. | E5 lifecycle; E9 visibility and rebind; E11 `scoped.log:9–10,21` |
| M4 | `CompiledSceneBoundaryTests.MalformedPresentationRefusesAtCommandAndResponseBoundaries` decodes the real Clock `TriggerActivated` event track from both supported controls, then changes its explicitly encoded driver from 0 to 4. Both boundaries return typed `OutOfRange` and the installed world can still Run and Reset. `PresentationDriverWireCodesKeepTheRetiredSlotUndefined` pins current values and the missing slot. | E5 original; E9 and E11 prior repairs; E13 `scoped.log:10,19` |
| AC1 | `ClockGuardTests.AOneSecondClockPulsesFiveTimesInFiveSecondsAtEachWholeSecondAndTheCounterCountsEach` and `ThePendulumFollowsTheCommittedPhase`, with unpowered and Reset controls. `SupplyLostAtTheDeadlineSuppressesThePulseAndRestoreStartsAFreshInterval` checks the canceled deadline, a further unpowered period and restored cadence in records, Counter and RGB. `DeclaredPresentationTests.CommittedClockAndCounterUseExactDeclaredTimesAtNonzeroOrigin` covers follow and tween progression and a real post-load Clock pulse. | E5 cadence, phase and controls; E9 `scoped.log:11` save/load; E11 `scoped.log:23–32` phase, Reset and restoration |
| AC2 | `ClockTests.PartRegistry_DiscoversClockDefinitionAndConfiguresInstance` and `WireSerialization_BinaryAndFlatBuffersRoundtrip` check the exact signal, RGB recipe, material Reset and phase. `EventRingConsumerTests.TheBundleRefusesEveryMalformedEventBinding` checks the shipped cue inventory and descriptor admission. | E5 |

## Auto Run Result

CAT-017's three RGB tracks consume exact-node `TriggerActivated` occurrences with their own sequence and physical time. The retired read-count cue path and its driver are deleted. Committed oscillator phase and Counter counts continue through their typed read consumers. Canonical raw code 4 is undefined and refused by both compiled wire boundaries.

The Code Map owns the 17 changes. Independent plan, implementation and affected re-review passed. Review repaired native coverage for visibility, loss of supply, save/load and retired-code refusal. The older multi-node description is in the single named documentation deferral. [Review and closure](run-logs/spec-s6-oscillator-occurrence.md#e14-affected-review-pass-four)

**Final diff scope and engineering acceptance.** Scoped Pass on the 17 owned paths over published Surface, with independent scope/simplification and both final E9 canaries. The native final round passed 8,080/0/0. [E15](run-logs/spec-s6-oscillator-occurrence.md#e15-final-scope-authoritative-native-round-and-close)

The hooked commit records the reviewed snapshot for exact-SHA approval. Browser and P0 qualification retain their named gates. Remote production build, Pages artifact, deployment and release qualification remain unverified.

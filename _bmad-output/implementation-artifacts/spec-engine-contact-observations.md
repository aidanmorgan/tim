---
title: 'Contact rows on any body pair, found by index (ENGINE-CONTACT-OBSERVATIONS)'
type: 'feature'
created: '2026-12-20'
status: 'review'
baseline_revision: 'planning: 7501b7c3 (origin/main); implementation: published main once it contains ENGINE-SPATIAL-QUERIES, captured at dispatch'
review_loop_iteration: 2
followup_review_recommended: true
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/sensors-controllers-and-events.md'
  - '{project-root}/docs/design/multi-domain-simulation.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-engine-spatial-queries.md'
warnings: ['oversized']
deferred: []
---

<a id="contact-observations-planning-record"></a>
## Planning record

- **Planned 20 December 2026** by the planning agent launched by the coordinator in worktree `design-solver-docs`, branch `engine-contact-observations`, at origin/main `7501b7c3` (S6f published; S6g publishing from `lane-basketball-seam-flush`; ENGINE-SPATIAL-QUERIES implementing in `lane-tqc-b`). Source: [epics.md, Story ENGINE-CONTACT-OBSERVATIONS](../planning-artifacts/epics.md#story-engine-contact-observations-contact-rows-on-any-body-pair-found-by-index) (its *Contract*, *Acceptance*, *Performance* and *Deletes* are this contract's and are linked, not copied) and its [planning inputs](../planning-artifacts/epics.md#contact-observations-planning-inputs); [engine-stories-index](../../docs/planning/elements/readiness/engine-stories-index.md) row 3, the owned-rows line (`:94`) and C23 (`:116`); the six owned element rows (CAT-009:57, EL-084:89, EL-088:100, EL-101:82, EL-106:93, GAP-09:87) and the rows that rely on the story (run log E1); [Sensors §1 and §3](../../docs/design/sensors-controllers-and-events.md#arbitrary-pair-contact-observations-engine-contact-observations); [Multi-Domain §1, contact work](../../docs/design/multi-domain-simulation.md#single-latched-work-capability-contactwork); [Physics Core §4](../../docs/design/physics-core-and-soa.md#solver-model) step 8; requirements CAT-009, CAT-063, CAT-015, CAT-052 and the "Dynamic contact work sharing" row; [the ENGINE-SPATIAL-QUERIES contract](spec-engine-spatial-queries.md) (uncommitted in `lane-tqc-b`, read-only).
- **Planning Scoped Pass:** the coordinator's, 20 December 2026, under the owner's delegation of engine design (3 December 2026). Rulings are in the Spec Change Log, entry 2. Implementation owner: the planning agent, re-engaged by the coordinator.
- **Sequencing (coordinator, 20 December 2026; owner rule: one merge).**
  - G2 and G3 are implemented now, on base `7501b7c3`.
  - G1 waits for ENGINE-SPATIAL-QUERIES' publish token. At the token: one `git merge --no-commit origin/main`, a re-check of D1 and the file list against the published names, G1, then the single full round.
  - Where G2 or G3 meets the G1 index, a named seam is left for G1 to replace.
- **Run log:** [run-logs/spec-engine-contact-observations.md](run-logs/spec-engine-contact-observations.md). Review tier: **engine** (worker ABI, wire schema, declarations and solver-adjacent L4/L8 code change).
- **Planning self-check:** [run log E5](run-logs/spec-engine-contact-observations.md#e5-planning-self-check). Every symbol below was located on `7501b7c3`; line numbers are anchors on that revision only, so the Code Map is keyed by symbol.

<intent-contract>

## Intent

**Problem:** Contact triggers, `ContactWork` releases and contact-load rows act only when their owner or frame is a static body and the other body is dynamic; admission refuses a dynamic owner in four places. Every contact visits every trigger and work rule, and every load row and integrity observer visits every contact. An integrity observer names exactly one collider and must name a gas store. It publishes once per Run, takes literal values only and knows no stress concentration. A qualified hit that repeats exists only on contact work that pays energy, and no begin-touch or end-touch occurrence exists.

**Approach:** One compiled contact-row index maps each collider handle to the rows its contacts report to, so a contact visits only its two colliders' rows and every row kind takes either body as owner. Built on it:
- The integrity observer gets owner forms (body, collider or collider set), parameter-bound values, the other collider's stress concentration, an optional store, a declared repeat (`IntegrityRepeat`: `Once`, or `EveryStrike`, an occurrence on each separate strike) and a typed pulse output.
- A declared touch row publishes begin-touch and end-touch occurrences.
- A store-less `ContactWork` row is the repeating qualified hit.

All rows share one qualification predicate (owner side, target selector, approach read point, carried impulse) and one per-pair touch state. Each row kind keeps its comparator as today.

## Boundaries & Constraints

**Always:**
- Element-free: the index, predicate and touch state name collider handles, body slots, row kinds and declared values only. Every row is declared data; there is no handler per row kind or element (owner rule: one generic law, scenarios are tests).
- Closed sets are enums end to end (`ContactRowKind`, `ContactOwnerForm`, `IntegrityRepeat`, `SignalNodeKind.Integrity`, `ActivationSensor.Integrity`, the two touch `SimulationEventKind` members). Typed refusals at admission. Each new value takes one declaration: the C# enum, or the schema enum where it crosses the wire.
- Outcomes are independent of declaration order, row slots and tree shape: contacts in the canonical pair order and rows within a collider by (kind, slot). Discard, Reset and Load cannot change an answer.
- The optional integrity store follows the coordinator's PP3 and "Outlet input" rulings ([planning inputs](../planning-artifacts/epics.md#contact-observations-planning-inputs)): until ENGINE-SIGNAL-NODES lands, the hard-wired observer-to-outlet path is the outlet's one opening rule. An observer with a store opens it as today; an observer without one opens nothing. This is not a second opening rule and not a retained compatibility field.
- Tests follow [docs/testing-guidance.md](../../docs/testing-guidance.md): Runs through the production compile path, positive, control and boundary cases inline, independent oracles with no production constant or formula, each tolerance under half its defect gap with that defect named, forward and reverse declaration order where two or more rows are declared.

**Never:**
- A fallback, a retained scan beside the index, a flag selecting old or new, an alias, a test-only member on a production type, hashes, mutants, skips or browser runs.
- Performance gates. Counters and wall clock are recorded, not gated. C5 asserts that row reads stay invariant under unrelated rows; the no-scan property itself is AC5's guard.
- Scope owned elsewhere:
  - window-sum integrity measure and the per-pair split reading: ENGINE-FRACTURE (D9);
  - the outlet's typed signal input, the observer-to-outlet edge, and deletion of the hard-wired path and the store binding: ENGINE-SIGNAL-NODES (PP3);
  - managed per-pair cooldown and interaction maps moved to reusable tables: ENGINE-TICK-ALLOCATION ([batch A §4](../../docs/planning/elements/readiness/batch-a.md));
  - the Switch's once-per-Run latch (`ActivationLatch`, host side) and the two-state `SignalContactState`: ENGINE-SIGNAL-NODES;
  - acoustic emission from a qualified hit: Story 14.0;
  - thermal links: ENGINE-THERMAL;
  - dwell: ENGINE-SURFACE-STATE;
  - `CoordinateTravelReached`: delivered, untouched;
  - sensor volumes: ENGINE-SENSOR-VOLUMES;
  - spatial trees and the query service: ENGINE-SPATIAL-QUERIES.

## I/O & Edge-Case Matrix

Every row runs a Run through the production compile path and step, unless named. Derivations of every number are in [run log E3](run-logs/spec-engine-contact-observations.md#e3-oracles-and-tolerances).

| Row | Input / State | Expected Output / Behavior | Control / Boundary |
|-----|--------------|---------------------------|----------------|
| C1 | A contact trigger owned by a dynamic 1 kg box resting on the floor, struck from above by a 0.25 kg ball arriving at threshold + 0.1 m/s | One `TriggerActivated` occurrence naming the owner, the ball and the struck collider. The connected lamp latches. | Arrival at threshold − 0.1 m/s publishes nothing. The same declaration with the owner static gives one occurrence with the same owner, striker and collider, its event ordinal within one substep of the dynamic twin's (the resting box may sit up to δ_rest lower; arrival timing is incidental). Margin: 0.1 m/s > 2 × the per-substep gravity change, 0.0204 m/s. Failure: a static-side filter, or the absolute instead of the relative approach. |
| C2 | Two dynamic boxes, each owning a trigger whose target selector admits the other, slid into each other | Both triggers fire in the same substep (a contact reports to the rows of both sides) | A named target selecting a third body: neither fires. Forward and reverse declaration order give the same occurrences. |
| C3 | A store-paid `ContactWork` owned by a free 2 kg body on a frictionless floor, struck by a 0.5 kg ball | Release: the separating speed along the normal is TargetSpeed within 5 %. The pair's horizontal momentum is conserved within 2 %, so the owner recoils. Store charged by the ledger rule, one `Impact` (Paid). | Static owner: the existing Bumper cases unchanged. Failure: a kick on the target alone (momentum error m_ball·v_t, at least 20 %), or a world-speed target. |
| C4 | A contact-load row on a dynamic tray resting on the floor; a 2 kg box set inside its footprint | The row reads Loaded with mass 2 kg (exact sum of masses) | A box beside the footprint is not counted; the floor (static) is never counted. The existing static plate cases are unchanged. |
| C5 | R4's contact-row extension: a fixed contact scene plus 0 and then 64 unrelated rows of each kind (trigger, work, load, integrity, touch) on colliders that never touch | The same events, owners, causal order and positions (within 1 mm). Rows visited per contact and contacts visited per row are equal at 0 and 64. | Positive control: one more row on a contacting collider raises rows visited by exactly that collider's contacts. C5 proves only that the reads stay invariant; the no-scan property rests on AC5's guard. |
| C6 | An integrity observer with no store on a static block, threshold 0.4 J (J = m·v, restitution 0), struck by a 1 kg ball. Its `Integrity` signal node's output is bound to a port connected to a lamp's ActivationIn. | One `IntegrityBroken` occurrence, committed phase Broken. The lamp latches in the tick after the rupture's tick (Sensors §3 next-tick read). Bodies move as in the same scene without the observer (positions within 1 mm). | Unwired: the lamp stays off for 2 s. Threshold 1.1 J: no occurrence. An observer with a store still opens its outlet (one opening rule). |
| C7 | The same observer struck by two strikers, identical except stress concentration 1 and 3 on the striking collider; threshold 1.25 J and then 3.3 J | At 1.25 J only concentration 3 publishes; at 3.3 J neither publishes. The largest one-substep pair measure lies in [J/2, J] whatever the speculative split, so concentration 1 stays ≤ J and concentration 3 lies in [1.5 J, 3 J] (run log E3). | Failure: concentration ignored, or applied to the observer's own collider (at 1.25 J nothing publishes) |
| C7b | A striker body with two colliders, concentrations 1 and 3, landing flat so both touch the observer in one substep; threshold 1.25 J. Run in forward and in reverse collider declaration order. | Both orders publish the same occurrence, in the same substep. The measure is the body-pair total × 3 ≥ 1.5 J (D7). | Failure: a per-collider measure that follows the kernel's split, so publication depends on declaration order |
| C8 | Owner forms on one dynamic three-collider body: (a) set {0, 1}; (b) whole body; (c) two observers on the body with thresholds bound to a parameter set at two values | (a) A strike on collider 1 publishes and a strike on collider 2 does not. (b) Any collider publishes. (c) Each observer publishes on its own threshold. | Reverse declaration order: same occurrences |
| C9 | A 1 kg ball, restitution 0.5, arriving at 3 m/s on an observer declared `EveryStrike`, with minimum approach 1 m/s and threshold 0.2 J₁ (J₁ = m(1 + e)v). Arrivals are 3, 1.5 and 0.75 m/s; the airtime between the first two strikes is 0.31 s (> 0.1 s, so the touch ends and re-arms). | Occurrences 1 and 2, in order, and no third (0.75 m/s < 1 m/s). No further occurrence over 2 s at rest. Phase Broken from occurrence 1; the integrity goal reads occurrence 1. | Chatter: a body resting on the observer through solver hops (the Launch window, 0.1 s) publishes none. Once control: the same scene declared `Once` publishes occurrence 1 only. |
| C10 | Touch rows (tolerance 0) on a static plate and on a dynamic cart; a ball dropped on each, then rolled off | The touch begins at the first contact tick and ends at the first tick boundary at least 0.1 s after the last touching substep, each once | A resting ball: one begin and no end over 2 s. A target selector excluding the ball: no occurrence. |
| C11 | A `ContactWork` with no store and TargetSpeed 0 (the repeating qualified hit), cooldown 72 steps; a ball bouncing on its owner | One `Impact` (Passive, magnitude 0) per strike at or above threshold whose start is at least 72 steps after the pair's last occurrence | A strike inside the cooldown and a strike below threshold: none. The motion equals the same scene without the row (within 1 mm); no store exists to debit. |
| C12 | Admission (bundle and world reader) | Admitted: a dynamic owner for a contact node, a load frame and a work owner; an observer with no store; stress concentration 1; touch tolerance 0 and 1/256 m; both `IntegrityRepeat` values, carried unchanged from bundle through the wire to the ABI. | Refused with typed reasons: stress concentration < 1 or non-finite; a store-less work with TargetSpeed > 0; touch tolerance < 0 or > 1/256 m; an empty collider set; a collider outside the owner body; an undefined `IntegrityRepeat` (bundle `UndefinedEnum`, declaration `UndefinedIntegrityRepeat`, world reader); a work naming its own owner as target (world reader); a `Once` observer read with a second occurrence (world reader) |
| C13 | C9's and C10's scenes: advance; discard a candidate tick and advance again; Reset and replay | Discarded-then-advanced equals advanced-alone, and Reset equals a fresh Run: the same occurrences in order, phase Intact after Reset | Boundary: discard on the tick a touch ends |
| C14 | Balloon (R29 EC-16): the delivered envelope, declared `Once`, struck to rupture | Exactly one `IntegrityBroken`, at the rupture tick; the outlet opened once, the store emptied as today, phase Broken for the rest of the Run. A popped balloon never pops again. | The gas-store observer in `GasRuntimeTests` is declared `Once` and also publishes exactly one occurrence; the re-strike case is C9's `EveryStrike`. Two bodies over a `Once` observer's threshold in one substep: one occurrence, for the larger measure, the lower identity on a tie (N1); `EveryStrike` publishes both |
| C15 | Every lesson and law scene (full round) | Goals, event kinds, owners and causal order unchanged; positions within the envelope | Predicted first check: the Switch, Bumper, Pressure plate and Balloon lessons |

</intent-contract>

## Code Map

Review tier **engine** (above); one engine slice delivering its own capabilities, no element. Pre-authorised split, if review finds the slice too large: **G1 | G2 + G3**.

### Capability probe

Detail in [run log E2](run-logs/spec-engine-contact-observations.md#e2-capability-probe).

**Present and exercised:**
- trigger qualification: `EmitContactEvents`, `ContactActivationTests.ActualBaseBoxContactUsesInclusiveNonHalfThresholdAndExactReportedSpeed`;
- work release and cooldown: `ContactWorkReleases`, `WorkshopPhysicsLawSensorWorkTests.CooldownEligibilityIsPerBodyAndOpensAtTheExactSeventyTwoStepBoundary`;
- Passive occurrence: `ContactWorkEffect.Passive`, below-floor work;
- load measure: `ContactLoadSensorTracker.Measure`, `PressurePlateTests`;
- integrity measure: `ContactIntegrity.Measure`, `ContactIntegrityTests`, `BalloonTests`;
- `MechanicalValue` parameter binding: Bumper `strength`;
- latch: `ActivationLatch`, `ContactActivationTests.CommittedContactLatches…`.

**Narrower (delivered here):**
- the static owner or frame, refused at `SignalBundleValidation.ValidateContactNode`, `.ValidateLoad`, `PhysicsGpuAbi` trigger validation (`:501`), `PhysicsGpuAbi.ContactLoad` (`:65–68`) and `PhysicsGpuAbi.ContactWork` (`:68`), and assumed at `ContactWorkReleases.Owns`, `CommitContactObservations` and `MeasureContactLoads`;
- the integrity observer (one collider, a required store, literal values, publishes once);
- a repeating hit only with a store.

**Missing (delivered here):** the contact-row index, stress concentration, the touch row and occurrences, the integrity signal node, and the R4 contact-row extension.

**Direct consumers that change:** `ImpactSwitch`, `Bumper` and `Balloon` declarations (unchanged data except the Balloon observer's new form); `ActivationNetwork.QueueContacts` and the new integrity queue; `EventRecordProducer.AppendIntegrity`; `WorkshopGoalEvaluator` integrity selector; `WorkshopCompiledScene` integrity binding check; wire encoders `WorkshopWireFlatBuffers.Compiled` and `.GasRead`; generated C# and TS; the tests named in E2.

**Open owner decisions:** none. Every decision is defaultable from game intent and is decided below.

### Files (owned scope)

- `CuriousContraptions.Simulation/Rows/ContactRowIndex.cs` (new) -- D1: the collider → (kind, slot) CSR, built from the world's row tables and the spatial index's body → collider ranges; rebuilt only when a row table or collider participation changes. Also the per-substep visit counters.
- `CuriousContraptions.Simulation/Rows/ContactQualification.cs` (new) -- D2: the one predicate (owner side, target selector, approach ≥ threshold, carried impulse) and the per-pair touch state (D6).
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs`:
  - `EmitContactEvents` and `CommitContactObservations` dispatch through the index with the owner on either side.
  - `MeasureContactLoads` buckets contacts per row through the index; `_loadContacts` and the static filter are deleted.
  - The tick prologue reads the touch and integrity committed state.
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.RowCapture.cs` -- `LoadContactWorks`: rules only. The per-tick dynamic-body target list is deleted; the target selector is tested at the contact.
- `CuriousContraptions.Simulation/Rows/ContactWorkReleases.cs`:
  - `TryRelease` reads the point's colliders' work rows from the index.
  - `Owns` loses the static term.
  - `Commit` reads each pending release's pair points from the substep's pair ranges, not a scan of all points.
  - A store-less work adds no row and marks a Passive occurrence.
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.Gas.cs`:
  - `CommitIntegrity` moves to `WorkshopPhysicsEngine.ContactRows.cs` (new), beside the touch commit.
  - It measures through the index with stress concentration, the owner forms, the re-arm on end of touch and the occurrence count.
  - The hard-wired outlet write stays, only for an observer with a store.
- `engine/gpu/ContactLoadSensorDeclaration.cs` -- `ContactLoadSensorTracker.Measure` takes the row's own contact bucket; the frame-side normalisation keeps the frame's normal direction for either motion.
- `CuriousContraptions.Abstractions/ContactIntegrity.cs` -- the per-other-body sum, multiplied by the largest stress concentration among that body's touching colliders (D7); strict comparators kept.
- Abstractions declarations:
  - `GasCouplingValues.cs` (`ContactIntegrityDescriptor`, `ContactIntegrityDeclaration`, `IntegrityRead`) -- owner form, collider set, `MechanicalValue` threshold and speed, `LocalGasStoreId?`, occurrence count. Declared in `MechanicalPayload.IntegrityObservers` as today.
  - `ContactWorkDeclarationValues.cs` -- `EnergyStoreId?`; TargetSpeed must be 0 without a store.
  - `PhysicsDeclarationValues.cs` (collider) -- `StressConcentration`, finite and ≥ 1, default 1.
  - New `ContactTouchValues.cs` -- `ContactTouchDescriptor`/`Declaration` (id, owner form, target selector, tolerance).
  - `SignalContractValues.cs` -- `SignalIntegrityDescriptor(Id, LocalIntegrityObservationId)`, route Output Pulse, `ActivationSensor.Integrity`, Event None (the observer stays the one `IntegrityBroken` publisher).
  - `EventDescriptor.cs` -- `TouchBegan`, `TouchEnded`.
- Bundle admission:
  - `SignalBundleValidation` -- the `KinematicMode.Static` terms of `ValidateContactNode` and `ValidateLoad` are deleted; the integrity node is validated.
  - `GasCouplingDomain.Integrity` -- an optional store; outlet uniqueness only for present stores; collider set and owner checks.
  - Touch and collider validation.
- Compile and ABI:
  - `engine/gpu/WorkshopPhysicsCompiler*.cs` -- the observer, touch and stress-concentration rows.
  - `PhysicsGpuAbi.cs` (trigger), `.ContactLoad.cs`, `.ContactWork.cs`, `.Gas.cs` and `PhysicsWorldLayout.cs` -- static refusals deleted; the integrity row (owner form, collider-set span, optional store, count); new touch and collider-set tables; the collider stress column; validation that the occurrence count only rises.
- Activation and events:
  - `engine/gpu/ActivationNetwork.cs` -- the integrity sensor queue (one pulse per new occurrence).
  - `EventRecordProducer.cs` -- integrity occurrences by count, never by phase diffing; touch occurrences.
  - `WorkshopGoalEvaluator.cs` -- first occurrence.
  - `WorkshopCompiledScene.cs` -- the integrity binding check without a store.
  - `engine/gpu/PhysicsInteractionSnapshot.cs` -- `Touches`: sparse committed pair touch state, beside `Works`.
- Wire and generated: `schemas/workshop_wire.fbs` -- optional scalar stores, collider set, stress concentration, touch record, integrity read count. Generated C# and TS regenerated; TS callers in `tools/e2e/workshop-wire.ts` mocks.
- Packages: `elements/Balloon/BalloonElementDeclaration.cs` -- the observer in its collider-set form, with the same values and its store. `ImpactSwitch` and `Bumper` unchanged.
- Tests:
  - `CuriousContraptions.tests/ContactObservationTests.cs` (new; the table below).
  - `RowKernelPerformanceFixtures.cs` -- R4's `ContactRows(unrelatedRows)` method beside the spatial lane's `CapabilityVolumes`.
  - `BalloonTests.cs` (C14), `ContactActivationTests.cs` (the static-owner case becomes C12's admission), `GasRuntimeTests.cs` validation cases, `ContactIntegrityTests.cs`, `PressurePlateTests.cs` (bucket input), `WireConformanceTests.cs`.
- Docs and records:
  - [Sensors §3](../../docs/design/sensors-controllers-and-events.md#arbitrary-pair-contact-observations-engine-contact-observations): the "(static–static, …)" parenthetical becomes "owner static or dynamic" (D5); the touch predicate and the re-arm rule.
  - [Multi-Domain §1](../../docs/design/multi-domain-simulation.md#single-latched-work-capability-contactwork): a store-less work.
  - The isolation authority's Current status line for contact events.
  - `deferred-work.md`: the per-pair entry gets its owner (D9). Item 32 of the cross-batch list (`:824`: CAT-003:39, EL-101:70 and EL-090:128 wording) is applied and marked resolved.
  - `_bmad-output/planning-artifacts/epics.md`:
    - ENGINE-SIGNAL-NODES' R29 EF-1 entry records D4's answer (a pulse), so its planner reads it in place;
    - this story's planning inputs are marked resolved, with the decision each one took.
  - The six owned element rows (CAT-009:57, EL-084:89, EL-088:100, EL-101:82, EL-106:93, GAP-09:87):
    - each status cell moves to present for this story's clause, citing its test;
    - clauses owned by other stories (Story 14.0, ENGINE-FRACTURE, ENGINE-SIGNAL-NODES) keep their owners;
    - element acceptance stays in each element slice.
  - engine-stories-index row 3; this contract; its run log; the `sprint-status.yaml` key; the `TODO.md` lane line.

### Decisions

Decided 20 December 2026 by planner under owner delegation (bulk in [run log E4](run-logs/spec-engine-contact-observations.md#e4-decisions-working)):

- **D1 One index, keyed by collider.** A body-owned row (trigger, work, a whole-body observer or touch row) is entered under each participating collider of its body, through the spatial index's body → collider range. A load row is entered under its supporting colliders; a set-owned row under its set. A contact visits the rows of its two colliders, de-duplicated per pair per substep. Reason: one lookup for L4's releases and L8's observations. Source: story *Contract* bullet 1.
- **D2 One qualification predicate; each row kind keeps its comparator and output.** Every row shares the predicate, which fixes:
  - the owner on either side;
  - the target selector;
  - the approach read point: the normal row's approach at substep start;
  - "carried positive normal impulse".

  Comparators stay as today, so this is not a second rule:
  - triggers and works compare inclusively (approach ≥ threshold);
  - integrity compares strictly on approach and on impulse; its target comparator is [ENGINE-FRACTURE prototype question 8](../../docs/design/constraints-drives-and-transmissions.md#fracture-prototype-questions) (EL-106:93).

  The trigger's per-tick firing and its host-side latch also stay: the latch is signal semantics, which CAT-063 requires and ENGINE-SIGNAL-NODES owns.
- **D3 The repeating hit is a store-less `ContactWork`** (TargetSpeed 0, no L4 row, a Passive `Impact`, cooldown as today). Reason: the story says it is "the same row kind as contact work, without the energy payment", and the Passive path already exists. Source: C23; CAT-009:57.
- **D4 The integrity output is a Pulse.** One pulse per new occurrence, read by the tick stage at the next tick, through `SignalIntegrityDescriptor` referencing the observer by typed local id. ENGINE-SIGNAL-NODES inherits this answer to R29 EF-1 for its observer-to-input edge; a level, if needed, is the committed Broken phase. Source: PP3; Sensors §3.
- **D5 "Any pair" means the owner may be static or dynamic, and the target is dynamic.** A target selector admits dynamic bodies (Sensors §1), and the spatial lane's pair definition (its D3) makes no static–static candidate. Static–static thermal touch is ENGINE-THERMAL's Run-time query (`epics.md:5056`). The Sensors §3 parenthetical is corrected to match.
- **D6 Touch has one predicate.** A pair touches in a substep when it has a contact point whose end-of-substep gap (the gap plus the normal row's velocity at the velocities the substep integrated positions with, × dt) is ≤ the row's tolerance or that carried positive normal impulse. A touch ends at the first tick boundary after 0.1 s (48 substeps) without touching, the Launch window, so a solver hop never ends a touch. An integrity pair re-arms only on that end (tolerance 0), and only when the observer is declared `EveryStrike`. Integrity concentration reads the same predicate. State is sparse in `PhysicsInteractionSnapshot.Touches`. Source: [Physics Core §7](../../docs/design/physics-core-and-soa.md#game-grade-envelope) Launch row.
- **D7 Stress concentration is a collider declaration field** (finite, ≥ 1, default 1, no upper bound: D3 of the element-free guide allows only justified limits). The measure groups by the other **body**, as the fracture window does: the pair's normal impulse summed over every point between the owner's colliders and that body, times the largest concentration among that body's colliders that have a contact point on the owner in the substep. Reason: the total is determinate where the kernel's split between colliders follows declaration order (C7b), so the measure is order-invariant by construction. When several bodies exceed a `Once` observer's threshold in the same substep it publishes one occurrence: the body with the largest measure ruptures it, the lowest body identity on equal measures, so the winner is the striker that caused the rupture and is order-invariant (coordinator ruling N1, 20 December 2026).
- **D8 Integrity values bind through `MechanicalValue`** (Constant or Parameter), resolved at compile like Bumper's `strength`. No new literal-or-parameter type.
- **D9 The per-pair split reading is excluded to ENGINE-FRACTURE.**
  - Within one other body, D7's measure is order-invariant by construction: it uses the body-pair total, and the concentration choice is geometric.
  - The split between *several* other bodies on an indeterminate set is the deferred reading. Its first consumer is the fracture window, which ENGINE-FRACTURE owns along with the window sum.
  - Recorded in [deferred work](deferred-work.md#per-pair-split-reading).
- **D10 Before-values for R4 contact rows** come from the replaced scan's structure (rows × contacts per substep), confirmed by a counter in the throwaway harness's working copy (never committed), on main after ENGINE-SPATIAL-QUERIES. Recorded only.

### Concurrency and overlap with ENGINE-SPATIAL-QUERIES (lane `tqc-b`)

This story depends on that one; dispatch waits until origin/main contains it.

**Shared files:**
- `WorkshopPhysicsEngine.cs`: theirs is `PrepareBroadphase`, `ApplyGuides` and the compliant users; ours is `EmitContactEvents`, `CommitContactObservations` and `MeasureContactLoads`.
- `.RowCapture.cs`: their refresh-all fold; our `LoadContactWorks`.
- `.Gas.cs`: their `RefreshInventoryMasses`; our `CommitIntegrity` move.
- `Rows/SolverDiagnostics.cs`: both add counters.
- `RowKernelPerformanceFixtures.cs`: they commit R4; we add a method.
- `RuntimeSources.props`, `deferred-work.md`, engine-stories-index, `TODO.md`, `sprint-status.yaml`.

**Consumed, not changed:** their body → collider range and the canonical contact order. No `QueryUser` is added: the index is not a spatial query. A separate guard covers our files; their `SpatialCandidatesComeFromTheQueryInterface` is not extended.

**S6g overlap:** `WorkshopPhysicsEngine.cs` (disjoint hunks), `TODO.md`, `sprint-status.yaml`.

**Replan trigger:** if their published index surface differs from their contract (names, rebuild trigger, range form), re-check D1 and this Code Map before dispatch.

## Tasks & Acceptance

**Execution:**
1. Before-values on main after ENGINE-SPATIAL-QUERIES: R4's contact-row counters and wall clock (harness under `.tools/engine-contact-observations-evidence/`, 1 warm-up + 5 runs, Debug build).
2. **G1** (index and any pair): `ContactRowIndex`, `ContactQualification` (predicate), the four row paths through the index, deletion of the static refusals, `LoadContactWorks` targets by predicate, R4 extension. Rows C1, C2, C3, C4, C5, C12 (owner part).
3. **G2** (integrity and touch): owner forms, parameter binding, stress concentration, optional store, occurrence count, re-arm, the `Integrity` signal node, touch rows and occurrences, the touch state in the snapshot, wire, Balloon. Rows C6–C10, C12–C14.
4. **G3** (repeating hit): the store-less `ContactWork` through admission, ABI, wire and L4/L8. Row C11, plus C12's work case.
5. Docs and records; after-values; maintainability gate; full round; one candidate commit through the hook (the coordinator decides when).

**Acceptance Criteria:**
- AC1: Given each matrix row and each [story acceptance case](../planning-artifacts/epics.md#story-engine-contact-observations-contact-rows-on-any-body-pair-found-by-index) (mapped in the table below), when its test runs on the candidate, then it passes, and its failure note names the defect it excludes.
- AC2: Given the maintainability gate, then violations are 0.
- AC3: Given the full local round, then failed 0 and skipped 0 in every project. The total is the merged basis plus this table's case count.
- AC4:
  - Asserted: C5's invariant reads; the no-scan property is AC5's guard.
  - Recorded with the device, not gated: the R4 before and after counters and wall-clock medians (the coordinator's instruction; [playable-first](../../docs/delivery-workflow.md#playable-first)). Values: [AC4 evidence](#ac4-evidence).
- AC5: Given the Deletes list (run log E2, "Deletes"), when a reviewer searches the candidate, then none remains. The named guard `ContactRowsAreFoundByIndex` asserts that the row paths hold no `foreach` over `_contacts`, rules or rows per contact and no `RigidMotionKind.Static` owner test.

## Spec Change Log

1. 20 December 2026, first plan.
2. 20 December 2026: the coordinator's planning Scoped Pass and rulings. Status set to ready-for-dev, then in-progress.
   - D4 accepted. The EF-1 answer is recorded in `epics.md` as "decided by ENGINE-CONTACT-OBSERVATIONS, coordinator ruling 20 Dec 2026", so ENGINE-SIGNAL-NODES' planning treats it as settled.
   - D5 accepted. Sensors §3 is corrected in this slice, citing the ruling and stating that static–static thermal links resolve at Run through the query interface.
   - Contact spread risk (E3): if the soft solve spreads an impact over more than two substeps, the measured spread is reported before any C6–C9 threshold changes. Thresholds are never fitted to observations.
   - Split G1 | G2+G3 stays pre-authorised.
   - Sequencing as in the Planning record.
3. 20 December 2026: implementation decisions, taken before any G2 bytes were laid out.
   - **R1 Integrity occurrences are per pair.**
     - The observer row keeps its Phase and its first occurrence's ordinal and phase, which the goal and the level read, and gains an occurrence count that only rises.
     - Each (observer, other body) pair that has published and whose touch has not yet ended holds one entry in `PhysicsInteractionSnapshot.Integrity`: the observer's occurrence number for its latest occurrence, that occurrence's time, and the pair's last touching substep.
     - An absent entry is an armed pair. The entry is removed at the first tick boundary 48 substeps after its last touching substep (D6).
     - Each entry whose number changed gives one `IntegrityBroken` record, at its own time, with Count set to the occurrence number. Two strikers in one tick publish two records.
   - **R2 Owner forms resolve to one collider set at compile.** A body resolves to its colliders, a collider to itself, a set to its members, all sorted by collider slot. The ABI carries one form: a span over a new collider-list table that integrity and touch rows share. The runtime has no per-form branch.
   - **R3 Touch rows use the same entry shape** in `PhysicsInteractionSnapshot.Touches`, keyed (touch row, other body): the begin ordinal and the last touching substep, removed by the same end rule. One predicate (gap ≤ tolerance, or carried impulse) and one end rule serve both maps.
   - **R4 One seam for G1.** Every G2 read of "the contacts on this row's colliders in this substep" goes through one engine method, named in the run log. On this base it is backed by one grouping pass over the substep's contacts per substep, never one pass per row. G1 replaces its body with the index lookup.
   - **R5 C11's cooldown is 100 steps, not 72.** Pair restitution is the product of the two colliders' (Physics Core §5.6), so the scene pairs a ball of 0.5 with a block of 1. The strikes then come 147, 73 and 37 steps apart, and 72 would put the third strike one step from the edge.
     - The value was chosen from the kinematics before the test ran.
     - The test's oracle refuses any strike whose tick straddles the threshold or the cooldown edge.
   - **R6 Another static-owner site.** `PhysicsSceneDeclaration.ValidateContactPolicies` (`engine/gpu/PhysicsDeclarations.cs`, trigger and work owners) joins G1's Deletes. G3 changed only its store term.
   - **R7 The work read's store is optional.** `ContactWorkRead.Store` becomes `EnergyStoreId?`, and the wire's `ContactWorkStoreRecord` becomes a table with an optional `store`. The world ABI encodes "no store" as the `NoStore` slot, beside `NoBody`.
4. 20 December 2026: touch rows and the integrity signal node (G2-B). Decided 20 Dec 2026 by implementer under owner delegation; acceptance unchanged.
   - **R8 Touch table.** Header count at 216, padding at 220. The 48-byte row (id, owner, collider span into the shared collider list, target kind and named body, tolerance; then begin and end counts and padding) sits after the integrity observers, so no existing range comparison spans it. The candidate check keeps each row's declaration, never lets a count fall, and requires each row's open pairs to equal begin − end.
   - **R9 Touch occurrences.** `TouchPairState` carries the row's number for the touch. `TouchBegan` carries the begin's substep and the number; `TouchEnded` carries the tick boundary it ended on and the same number. The event producer diffs the committed and candidate snapshots and cross-checks the row counts, so `EventSourceRows` carries the snapshot and the touch reads. Presentation event bindings refuse both touch kinds; no `WorkshopRead` touch read is added (none is required).
   - **R10 Integrity pulses (D4).** The device passes the integrity occurrences tick N committed (pairs whose occurrence substep lies in tick N) to the tick N + 1 network read, in occurrence-number order. The node pulses once per occurrence at that tick's boundary (`AtBoundary`, cause time the occurrence's substep), so a lamp wired to it latches at tick N + 1.
   - **R11 Integrity node memory.** Like the passage source, the node keeps its pulse count and latest pulse in activation memory. An occurrence must carry the next number, so a gapped or repeated read is refused. The checkpoint proof admits the first pulse (the latch), the latest (the memory) and, from three pulses, any declared-origin pulse between them. The cause names the node's own observer, a body other than the observer's owner, that body's lowest-id collider (pairs group by body, and a physical cause must name a collider, so the body's first collider stands for it) and no approach speed.
   - **R12 Integrity pulses downstream.** Integrity provenance joins the routed provenance set, so a node downstream of the Integrity node (a Counter, a Timer) accepts its pulses as it accepts passage pulses. A Counter's input proof names a repeating boundary-timed source's pulse at the threshold's own boundary and cause when that source senses the cause; the source's evidence route then proves the pulse. The rule reads only route timing and repetition, never a node kind. Without it, a Counter wired to an Integrity node faulted the committed read.
   - **R13 The integrity read is required.** `ConsumeScheduled` takes the integrity reads as a required argument, like every other sensor read. A caller with none passes an empty span.
   - **R14 Event sources are complete.** Every `EventSourceRows` member is required, with no defaults; the device is the only constructor. Staging refuses sources without their interaction snapshot or touch rows, so touch and integrity records cannot be dropped silently.
5. 20 December 2026: G1, the index and any owner, after one merge of origin/main `312d9ad9` (ENGINE-SPATIAL-QUERIES) as `e4019123`. D1 was re-checked against the published names: the body → collider range is `Spatial.BodyColliders(bodySlot)`. Decided 20 Dec 2026 by implementer under owner delegation; acceptance unchanged.
   - **R15 The index is rebuilt every tick.** `ContactRowIndex` (one CSR table per row kind, keyed by collider slot) is rebuilt in `BeginRowTick` right after `DecodeSpatial`, because the spatial lane rebuilds `Spatial.BodyColliders` there each tick. Its arrays are reused, so the rebuild costs one pass over the rows and colliders and allocates nothing after warm-up. This replaces the planning reading "rebuilt only when tables change"; the spatial ranges are the one source of a body's colliders.
   - **R16 One dispatch pass per substep.** `DispatchContactRows` loops once over the substep's contacts. Each contact reads the index entries of its two colliders (triggers only when the point carried impulse, as before) and records a hit (kind, row, contact, which side owns the row); hits are sorted by kind, row and contact, and each row path reads its own range. A row entered under both colliders of a contact (a contact between two of its own colliders) gets no hit. The R4 seam (`CollectRowContacts`) and the all-trigger loop are deleted.
   - **R17 One membership rule.** `PhysicsGpuAbi.TargetAdmits` is the single selector membership rule, shared by the world reader's `ReadTargetMembership` and the engine's `ContactQualification.Admits` (target is not the owner, then `TargetAdmits`). The engine decodes each body's payload policy into `SimBody.Payload` every tick. `LoadContactWorks` keeps each work's selector, not a list of target bodies.
   - **R18 The release commit is one pass.** `ContactWorkReleases` qualifies each contact point once per substep (diagnostics recorded once), finds the point's works through the index (both colliders, merged in slot order), and commits pending releases in one pass over the points with a body-pair map, never one point scan per release.
   - **R19 The static-owner refusals are deleted at every boundary.** The world readers (trigger, work, load), `PhysicsSceneDeclaration.ValidateContactPolicies` (R6) and `ValidateObservations` (load frame), `SignalBundleValidation.ValidateContactNode` and `ValidateLoad`, and `BundleValidator`'s work owner check (now bounded by the element's bodies). The work reader gains the trigger reader's refusal of a named target equal to the owner. Non-contact static checks (passage, compliant surface, spans, guides and residence, body payload) are unchanged.
   - **R20 Converted tests.** `ContactWorkKickTests`' moving-owner case is now admitted and predicted like the below-admission case (the ball never touches the resting sphere); the theory is `AReleaseFiresOnlyOnItsOwnersContactWithATargetItAdmitsAtItsAdmissionSpeed`. `ContactActivationTests`' trigger test is `TriggerRequiresAnAdmittedOwnerADynamicTargetAndUniqueOwnership` (its refused cases stay refused: a static target, an owner naming itself). `WorkshopBumperTests`' work test is `WorkRequiresAnAdmittedOwnerADynamicTargetAndUniqueOwnership`: the dynamic ball as owner is admitted and the owner naming itself is refused. In `tools/BundleElements.Tests`, the dynamic-owner work case and the pressure plate given a dynamic mechanical now assert admission (run log E9). The old names stay in historical run logs as evidence.
   - **R21 Coverage substitution for a dynamic contact node's lamp** (withdrawn in entry 6: the device case now exists). No device test lights a Lamp from a contact node on a dynamic element. The activation network reads `ContactTriggerRead` with no motion term and is unchanged, C1 proves the dynamic owner's trigger read at world level, and C12 admits a Domino carrying the Impact switch's contact node at the bundle boundary. A device case belongs with the first element that ships a moving contact node.
   - **R22 Visit counters.** `SolverDiagnostics.RowEntries(kind)` (index entries read per contact) and `RowContacts(kind)` (hits delivered to rows) are cleared each tick; C5 asserts them and the run log records their values (D10).
6. 20 December 2026: the review-repair batch. Both independent reviews of `e9e14eb7` failed; the coordinator's 14 rulings (20 Dec 2026, under owner delegation) are repaired in candidate `942ae4f5` + `cb5d609d` ([run log E10](run-logs/spec-engine-contact-observations.md#e10-review-repair-batch-20-december-2026)). Decided 20 Dec 2026 by implementer under owner delegation unless named as a coordinator ruling.
   - **R23 One touch predicate at the end of the substep (item 1).** A point touches when its end-of-substep gap (`EndGap` = the solved gap + the normal row's committed approach × dt) is ≤ the tolerance, or when it carried positive normal impulse. A speculative point the solve stops short of its face does not touch, and one it closes does, whatever the solver order. Integrity concentration is taken only from touching points (`ContactImpulseSample.Touching`). D6 is reworded to match.
   - **R24 No row scan per ended pair (item 2).** `ExpireContactRowPairs` finds a touch row's slot through a row-id map built in `DecodeContactRows`, and the method joins the AC5 guard's `RowPathMethods`. The sweep of the other row-path methods: the contact-row methods hold no other per-pair or per-contact row scan; `DecodeContactRows`' loops are the once-per-tick decode; `ValidateTouchPairs` is map-based; `ReadContactWorks`' per-occurrence body scan became a body-slot map; the expiry loop over the integrity and touch states is bounded by live pairs.
   - **R25 One "other body" (item 3).** Integrity keys its pairs by the body taking the contact (`contact.A`/`contact.B`), like every other row kind, so the clipped-extrusion −Y remap names the same body for every row.
   - **R26 `IntegrityRepeat` (item 5, coordinator ruling by game intent).** The observer declares `IntegrityRepeat { Once, EveryStrike }`, carried as an enum through declaration, bundle, compiler, ABI (offset 32 of the 64-byte record) and wire (`repeat: uint`, decoded as the enum). `Once` publishes only the first occurrence per Run (the engine stops measuring a `Once` row once its count is non-zero, and the world reader refuses a `Once` row with a count above 1). `EveryStrike` keeps the re-arm rule (R1). Balloon and the gas-store observers declare `Once`; repeating-hit observers and C5's fixture declare `EveryStrike`. An undefined value is refused at the bundle (`UndefinedEnum`), the declaration (`AdmissionRefusal.UndefinedIntegrityRepeat`), the wire and the world reader.
   - **R27 Refusals (items 4, 7).** The integrity checkpoint proof refuses a pulse dated before the source's first. `TrySourceLatch` already requires `first.Time <= input.Time`, so this clause is defence in depth; the test pins the refusal. A world-byte work naming its own owner as target is refused, now pinned at byte level.
   - **R20 amended (item 6).** `ContactWorkKickTests`' `MovingOwner` row is no longer vacuous: the ball strikes a free 1000 kg owner below its admission speed (the normal row's approach is checked to lie in (3, 3.5) m/s against admission 3.5), and no release fires; the bounce is predicted from momentum and restitution.
   - **R21 withdrawn (item 8).** The device case now exists: a dynamic owning-domino tile carrying a contact node, struck by a ball, gives `TriggerActivated` and the wired lamp latches carrying the trigger's ordinal; without the ball the lamp never latches.
   - **AC4 values (item 9).** Recorded, not gated: [AC4 evidence](#ac4-evidence).
7. 20 December 2026: the recheck batch. Both rechecks confirmed entry 6's repairs and found N1–N3; coordinator rulings of 20 December 2026, repaired in `b0d3432d` and candidate `a5c583c2` (the mirrored tie case and N3's corrected note; [run log E11](run-logs/spec-engine-contact-observations.md#e11-recheck-batch-20-december-2026)).
   - **R28 One occurrence for a `Once` observer per Run (N1).** R26's `Once` rule held only across substeps: two bodies over the threshold in the substep the observer first ruptured both published, and the world reader faulted on count 2. Now a `Once` row publishes at most one occurrence: the body with the largest measure, the lowest body identity on equal measures (the measures already ascend by identity, so a strictly larger measure alone displaces the leader). Publication is one `PublishIntegrity` method shared by both repeats. Stated in D7 and Sensors §3.
   - **R29 The end gap is predicted from the velocities L7 integrated with (N2).** `EndGap` reads the normal row's velocity at the velocities L7 integrated positions with (`SimBody.MotionV`/`MotionW`: Push's, as clamped), captured right after integration, instead of the committed velocities the next substep starts from. `BudgetResolver.RowSpeed` takes the velocity and spin it reads; the row work still reads the committed ones. Amends R23 and D6's wording ("the velocities the substep integrated positions with"). Basis (coordinator ruling, 20 December 2026): the end gap is predicted to first order from the velocities L7 integrated with; exact for translation; the angular term uses the spin before the midpoint turn (`GyroscopicStep.Turn` applies ω+½hω̇), an O(h²) difference of the same order as the linear prediction's own error for a rotating point. No Run-level case is pinned; the engine wiring of integrated velocities into `CommitPoints` is held by reading (R30).
   - **R30 The end-gap unit test asserts relations (N3).** The formula-copy assertion is replaced by two cases: a body 0.1 mm in and moving clear at 0.5 m/s ends beyond the touch margin (end gap > 0), and a body kicked to 3 m/s ends below half the 6.2 mm its kick would open in the substep. The kicked case pins `CommitPoints`' interface (it reads the velocities it is handed, not the body table's committed ones); it cannot see the engine wiring (R29).

## Review Triage Log

Both reviews of `e9e14eb7` returned Fail. Every finding below was accepted and fixed under the coordinator's rulings of 20 December 2026; none was deferred. Grades are the coordinator's where it stated one.

| Finding | Review | Grade | Disposition |
|---------|--------|-------|-------------|
| F1 Concentration taken from speculative, untouched points | Blind | Medium | Fixed (R23); `ContactIntegrityTests.OnlyATouchingPointLendsItsConcentration`, `ASharpTipThatOnlyApproachesLendsNoConcentration` |
| F2 Integrity's other body differs from the other rows' (clipped extrusion −Y) | Blind | — | Fixed (R25); `ClippedExtrusionTests.AnIntegrityPairNamesTheBodyTakingAClippedExtrusionsContact` |
| F3 Checkpoint proof admits a pulse dated before the first | Blind | — | Fixed (R27); `APulseDatedBeforeTheSourcesFirstIsRefused` |
| F4 A burst Balloon publishes again on re-strike | Blind | — | Fixed (R26); Balloon and GasRuntime back to exactly one occurrence; C9 `Once` control; repeat boundary theory |
| F5 `MovingOwner` row vacuous | Blind | — | Fixed (R20 amended) |
| Informational item | Blind | — | Recorded; the coordinator's batch asked no change for it |
| F1 Row scan per ended pair in `ExpireContactRowPairs` | Informed | Medium | Fixed (R24); guard extended; sweep recorded |
| F2 Sensors §3 lacks the touch predicate, end rule, touch events, re-arm and D7 | Informed | — | Fixed in `sensors-controllers-and-events.md` §3; run log E9's claim corrected (E10) |
| F3 Stale static-owner wording and renamed test citations in current docs | Informed | — | Fixed in the named element rows; grep sweep recorded (E10); dated readiness batch records left as history |
| F4 AC4 counters and wall clock not produced | Informed | — | Produced for the Work kind before and after, and for all kinds after ([AC4 evidence](#ac4-evidence)). Trigger, load and integrity rows were not measured on main (it has them, but no `LawScene` helper for trigger or load, and its integrity observer needs a gas store); main has no touch rows |
| F5 No device case for a dynamic contact node's lamp (C1) | Informed | — | Fixed (R21 withdrawn) |
| F6 C5's failure note claims the no-scan property | Informed | — | Corrected: C5 proves invariant reads; AC5's guard holds the no-scan property |
| F7 No byte-level test of a work whose target is its owner | Informed | — | Fixed (R27); `ContactRowIndexTests.TheWorldReaderRefusesAWorkNamingItsOwnOwner` |
| F8 Cause of GasRuntime's second occurrence unrecorded | Informed | — | Recorded (E10): re-strikes of the same body after bounces ended the touch; moot under `Once` |
| F9 Process slips | Informed | — | Recorded, non-blocking (coordinator ruling). The implementer adds its own: during the item-1 repair some edits were written before their Anvil validation and were validated afterwards; during AC4 two throwaway-harness edits in the temporary worktrees were written without an Anvil call, and the candidate harness's creation was validated by preview, not full content |
| N1 A `Once` observer publishes twice when two bodies exceed it in one substep; the reader faults | Rechecks | High | Fixed (R28); `AOnceObserverStruckByTwoBodiesInOneSubstepPublishesOnceForTheStrongest` (3: unequal, tie, mirrored tie), control `AnEveryStrikeObserverStruckByTwoBodiesInOneSubstepPublishesBoth` |
| N2 `EndGap` predicted from the committed velocities, not the integrated ones | Rechecks | Low | Fixed (R29) |
| N3 Formula-copy `EndGap` assertion | Rechecks | Low | Fixed (R30); `ABodyMovingClearEndsTheSubstepBeyondTheTouchMargin`, `AKickedBodyEndsTheSubstepWhereItWasMovedNotWhereItsKickWouldTakeIt` |
| L1 Comments overclaim the end gap as the pose the substep ended in | Informed recheck of `a5c583c2` | Low | Reworded to the first-order basis in the code comments, Sensors §3 and R29 (run log E12) |
| L2 "No Run-level effect" claim false | Informed recheck of `a5c583c2` | Low | Replaced in R29, the test note and E11 by: no Run-level case is pinned; the wiring is held by reading (R30) |

## Design Notes

**Element-free answers.**
- Behaviour: contact rows on any body pair, found by index (CAT-009, CAT-015, CAT-052, CAT-063, EL-084, EL-088, EL-101, EL-106, GAP-09 rows).
- Reusable: one index, one predicate, one touch state, used by five row kinds.
- Declared: owner form, collider sets, target selectors, thresholds (literal or parameter), stress concentration, tolerance, optional store.
- Execution: declaration → bundle admission → compiled rows and the collider CSR → L4 releases and L8 observations at their existing slots (Physics Core §4 step 8; no new slot) → world rows and the committed snapshot → `EventRing`, `WorkshopRead` and activation pulses.
- Ownership: the engine owns the index and touch state; the rows own their thresholds; Reset clears the snapshot; save holds declarations only.
- Generality: unfamiliar compositions (dynamic owners, set-owned observers, two-dynamic triggers) and reversed order.
- Deleted: run log E2.
- Uncertain: none required now. D4 is restated in ENGINE-SIGNAL-NODES' planning; D9's reading belongs to ENGINE-FRACTURE.

**Deletes (forward-only).**
- The static-owner and static-frame terms (five sites above).
- `EmitContactEvents`' all-trigger loop, `TryRelease`'s all-rule loop, `Commit`'s all-point loop, `Measure`'s all-record loop per row, `CommitIntegrity`'s all-contact sample list per observer, and `LoadContactWorks`' works × dynamic-bodies target list.
- The integrity observer's required store (`ContactIntegrityDeclaration.Validate`'s `Store.Value == 0` term, the compile-time store lookup), its single-collider field, its once-per-Run skip, `AppendIntegrity`'s phase diffing, and the ABI check rejecting a changed Broken occurrence.
- `ContactWorkDeclaration.Validate`'s required store and `ContactWorkRead`'s.

## Verification

All dotnet commands export `DOTNET_ROOT=~/.local/share/tim-toolchain/dotnet-10.0.403` and the toolchain `PATH` in the same shell. Long commands run in the background with a completion notification or the Monitor tool; never poll.

- `dotnet build CuriousContraptions.tests` (incremental), then `dotnet test CuriousContraptions.tests --no-build --no-restore --filter FullyQualifiedName~ContactObservationTests` (scoped).
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .`
- The full local solution round per [local test authority](../../docs/delivery-workflow.md#local-test-authority), once, at the end.

### Acceptance-to-test table

All in `CuriousContraptions.tests/ContactObservationTests.cs` unless named. C1–C5, AC5 and C12's bundle owner cases are in `CuriousContraptions.tests/ContactRowIndexTests.cs` (G1; a new file, so the index's tests sit apart from G2's integrity and touch tests). Case counts are from the final list.

| Row | Test | Cases |
|-----|------|-------|
| C1; story case 1 | `ATriggerOwnedByADynamicBodyFiresAboveItsThresholdAsItsStaticTwinDoes` (3); the lamp on a dynamic element's contact node: `ADynamicTilesContactNodeFiresAndLatchesItsWiredLamp` (2, with the no-ball control) | 5 |
| C2 | `TwoDynamicTriggersStrikingEachOtherBothFire` | 3 |
| C3 | `AWorkOwnedByAFreeBodyKicksTheStrikerAndRecoils`; below-admission control on a free owner: `ContactWorkKickTests.AReleaseFiresOnlyOnItsOwnersContactWithATargetItAdmitsAtItsAdmissionSpeed` (`MovingOwner`) | 1 |
| C4 | `ALoadRowOnADynamicTrayWeighsWhatRestsOnIt` | 1 |
| C5; story case 2; *Performance* | `UnrelatedRowsChangeNoEventAndNoVisitCount` | 2 |
| C6; story case 4 | `AStorelessObserverPublishesAndSignalsAndChangesNothingElse`; controls `AnUnwiredIntegrityNodeLightsNoLamp`, `AStorelessObserverAboveTheWholeImpulsePublishesNothing`, `AnIntegrityNodeMustNameItsOwnObserver` (2) and, for the stored observer's outlet, `BalloonTests.AConnectedEnvelopeRupturesAndEmptiesWithoutMovingItsDeclaredTie` (substitution accepted by the coordinator, 20 Dec 2026); repeat pulses (D4, R12): `IntegrityPulsesCountEachOccurrenceAndRefuseStaleReads` (4), `EveryActivationInputAcceptsRepeatedIntegrityPulses` (8), `EveryActivationInputAcceptsTwoIntegrityPulsesInOneRead` (8), `ALampRacesAnIntegrityPulseAgainstCountsOfIt` (3), `APulseDatedBeforeTheSourcesFirstIsRefused` (2); complete event sources (R14): `ContactTouchTests.StagingFromIncompleteEventSourcesIsRefused` | 32 |
| C7; story case 3 | `StressConcentrationScalesOnlyTheOtherCollidersMeasure` (2); concentration only from touching points: `ContactIntegrityTests.OnlyATouchingPointLendsItsConcentration` (2), `ASharpTipThatOnlyApproachesLendsNoConcentration` (2) | 6 |
| C7b | `ATwoColliderStrikerPublishesTheSameInEitherDeclarationOrder`; the body taking the contact names the pair: `ClippedExtrusionTests.AnIntegrityPairNamesTheBodyTakingAClippedExtrusionsContact` (2) | 4 |
| C8 | `ObserverOwnerFormsSelectTheirStrikes` (with the reverse-declaration-order control); `BoundThresholdsSelectEachObserversStrikes` (4) | — |
| C9 | `ASeparateStrikePublishesAgainAndRestingContactNever` (`EveryStrike` twice, and the `Once` control) | 3 |
| C10 | `ContactTouchTests`: `TouchBeginsAndEndsOnceAcrossSolverHops` (2); controls `ARestingBallBeginsOnceAndNeverEnds` (2), `ARowPublishesNothingForABodyItsSelectorExcludes` | 5 |
| C11 | `AStorelessWorkIsARepeatingQualifiedHit` | 3 |
| C12 | `ContactRowAdmissionAcceptsAnyOwnerAndRefusesInvalidValues` (8: three dynamic-owner world cases, `IntegrityRepeatOnce` admitted, `IntegrityRepeatUndefined` refused); `ContactRowIndexTests.AContactRowOnADynamicBodyIsAdmittedAtTheBundle` (3), `TheWorldReaderRefusesAWorkNamingItsOwnOwner` (2); `WorkshopBumperTests.WorkRequiresAnAdmittedOwnerADynamicTargetAndUniqueOwnership`; `ObserverBundleAdmissionReturnsTypedErrors` (adds `UndefinedRepeat`); `ARepeatSurvivesEveryBoundaryAndTheReaderHoldsItsRule` (5); `ContactTouchTests`: `TouchToleranceIsAdmittedOnlyWithinItsRange` (5), `TouchColliderSetsShareTheContactRowRefusals` (3) | — |
| C13 | `ContactTouchTests.TouchOccurrencesPublishOnceThroughDiscardAndReset` (touch and integrity occurrences) | 1 |
| C14 | `BalloonTests`: exactly one occurrence and the Broken phase; `GasRuntimeTests`: exactly one occurrence; N1: `AOnceObserverStruckByTwoBodiesInOneSubstepPublishesOnceForTheStrongest` (3), `AnEveryStrikeObserverStruckByTwoBodiesInOneSubstepPublishesBoth` | 5 |
| C15 | full round (existing lesson and law tests) | — |
| AC5 | `ContactRowsAreFoundByIndex` (architecture guard) | 1 |

### AC4 evidence

Recorded, not gated (playable-first). Item 9 of the review-repair batch. Device: Apple M4 Max, 64 GB, macOS (Darwin 27.2.0), .NET SDK 10.0.403, Debug build, 600 ticks per run, one warm-up then five timed runs, back to back on an otherwise idle machine. Raw output: `.tools/engine-contact-observations-evidence/ac4-before-312d9ad9.txt` and `ac4-after-cb5d609d.txt`; harness texts `Ac4ContactRowsHarness.{main,candidate}.cs.txt` and main's counter diff `ac4-main-instrumentation.diff` beside them. Both harnesses ran in temporary detached worktrees, removed afterwards; nothing was committed.

Fixture, the one row kind both trees support on a static owner: a static floor and a static plate owning one paid `ContactWork` (1 m/s, 1000 J, admission 1 m/s), a 1 kg ball dropped 0.5 m onto the plate, a second ball resting on the floor, and N unrelated static boxes each owning a paid work and touching nothing. Main has no touch rows, its integrity observer needs a gas store, and its `LawScene` has no trigger or load helper, so the all-kinds fixture runs on the candidate only.

**Counters, per tick (mean over 600 ticks).** Main counts `ContactWorkReleases.TryRelease` calls (release points) and the rules each call visits; the candidate counts `RowEntries(Work)` (index entries read per contact) and `RowContacts(Work)` (hits delivered). The two trees count different things; the property compared is growth with N.

| N unrelated works | Main: rules visited | Main: release points | Candidate: index entries | Candidate: hits delivered |
|---|---|---|---|---|
| 0 | 7.598 | 7.598 | 3.597 | 0.002 |
| 64 | 493.785 | 7.598 | 3.597 | 0.002 |
| 256 | 1,952.345 | 7.598 | 3.597 | 0.002 |

Main visits about every rule per release point (≈ 7.6 × (N + 1)); the candidate's reads do not change with N.

**Wall clock, 600 ticks (ms).**

| Fixture | Main runs | Main median (slowest) | Candidate runs | Candidate median (slowest) |
|---|---|---|---|---|
| N = 0 | 37, 37, 37, 36, 35 | 37 (37) | 46, 39, 34, 34, 33 | 34 (46) |
| N = 256 | 130, 89, 77, 75, 68 | 77 (130) | 134, 97, 80, 78, 79 | 80 (134) |
| All kinds, 256 unrelated rows per kind (`RowKernelPerformanceFixtures.ContactRows(256, false)`) | absent on main | — | 489, 485, 508, 513, 497 | 497 (513) |

Each candidate median is at or below the slowest baseline run (34 ≤ 37, 80 ≤ 130), so nothing regressed by this non-gating measure. From N = 0 to 256 both medians grow by a similar amount (main +40 ms, candidate +46 ms), which points to the added static colliders common to both trees rather than to the row path (not profiled); the row-path difference shows in the counters, not at this wall-clock resolution.

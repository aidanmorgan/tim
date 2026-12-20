---
title: 'Shape-based, frame-relative sensors inside the tick (ENGINE-SENSOR-VOLUMES)'
type: 'feature'
created: '2026-12-20'
status: 'review'
baseline_revision: '26c98e5a (origin/main after ENGINE-ISLANDS-SLEEP, merged once at 9976e498; planned on d6e62bb5)'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/sensors-controllers-and-events.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-engine-spatial-queries.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-engine-contact-observations.md'
warnings: []
deferred: []
---

<a id="sensor-volumes-planning-record"></a>
## Planning record

- **Planned 20 December 2026** by the planning agent the coordinator launched in worktree `lane-basketball-seam-flush`, branch `engine-sensor-volumes`, at origin/main `694124ba` (S6g published). ENGINE-SPATIAL-QUERIES (order 2) is merging in `lane-tqc-b`; ENGINE-CONTACT-OBSERVATIONS (order 3) is implementing in `design-solver-docs`. Both contracts were read there, read-only; on dispatch they are on main and the `context:` paths resolve.
- **Sources.** [epics.md, Story ENGINE-SENSOR-VOLUMES](../planning-artifacts/epics.md#story-engine-sensor-volumes-shape-based-frame-relative-sensors-inside-the-tick): its *Contract*, *Acceptance*, *Performance* and *Deletes* belong to this contract and are linked here, not copied. [engine-stories-index](../../docs/planning/elements/readiness/engine-stories-index.md): row 4, the owned rows at `:91`, the absorbed ENGINE-PASSAGE-SPEED and "Frame-relative sensors" at `:143`, and the audit owners at `:126`. [Sensors §1, §3](../../docs/design/sensors-controllers-and-events.md#in-tick-shape-based-frame-relative-spatial-sensors-engine-sensor-volumes), including [capture admission](../../docs/design/sensors-controllers-and-events.md#capture-admission). [Physics Core §3.3, §4 step 8, §7](../../docs/design/physics-core-and-soa.md#solver-model). Requirements (CAT-004; sequence tasks 079–082, 111, 124) and element rows are inventoried in [run log E1](run-logs/spec-engine-sensor-volumes.md#e1-sources-and-element-rows).
- **Planning Scoped Pass:** the coordinator's, 20 December 2026, on this revision, with rulings R1–R4 ([run log E7](run-logs/spec-engine-sensor-volumes.md#e7-coordinator-rulings-and-revision)). Implementation owner: the agent dispatched 20 December 2026; review repair candidate `fe4a7e7a`, full round 9,637/0/0 ([run log E14](run-logs/spec-engine-sensor-volumes.md#e14-repair-rulings-and-the-b-f1-run)); the re-review passed the code, and its four documentation Lows are fixed in `e935a80e` ([run log E15](run-logs/spec-engine-sensor-volumes.md#e15-documentation-lows-and-the-island-sleep-sweep)). The coordinator launches a fresh one at dispatch, after ENGINE-CONTACT-OBSERVATIONS publishes.
- **Run log:** [run-logs/spec-engine-sensor-volumes.md](run-logs/spec-engine-sensor-volumes.md). Review tier: **engine**. The slice changes the world ABI, the wire schema, abstractions, the bundle validator, L8 and the device.
- **Planning self-check:** [run log E5](run-logs/spec-engine-sensor-volumes.md#e5-planning-self-check), revised in E7. Every symbol below was located on `694124ba`. Line numbers there are anchors only, so the Code Map is keyed by symbol.

<intent-contract>

## Intent

**Problem:**
- A residence sensor tests one body origin against a box once per committed tick, after the substeps.
- It and the planar guide judge speed in the world frame, so a sensor on a moving frame mis-measures.
- Every residence sensor visits every dynamic body.
- `Qualified` is sticky: a body that leaves stays Qualified, so no read shows a level that drops.
- Passage runs on the host after the tick (`PassageSensorTracker`), on positions rebuilt from cells by `RenderPosition`. It visits sensors × participants and has no minimum crossing speed.
- All three sensors refuse a dynamic frame, so nothing can sense relative to a moving body.

**Approach:** One sensor-volume stage in L8 (Physics Core §4 step 8) evaluates residence and passage at every substep endpoint, against the spatial query service's candidates, in the frame body's moving coordinates.
- Residence occupancy is a declared closed rule, `ShapeOverlap` or `CentreInVolume`.
- Residence phase is a level that follows occupancy, and the read carries its latest qualification.
- Passage keeps its crossing law, adds a parameter-bound minimum crossing speed, and moves into the tick.
- Guides judge descent by frame-relative velocity.
- The element's one residence sensor and one guide keep their slots and their instance-root frame, which may now be dynamic; the passage node keeps its declared frame body, which may now be dynamic.
- Each deleted path is named in the Code Map and in Design Notes, Deletes.

## Boundaries & Constraints

**Always:**
- Element-free: the stage names volumes, frame bodies, collider and body slots, target selectors and declared values only. There is one generic law per sensor kind and no handler per element or package (owner rule: one generic law, scenarios are tests).
- Closed sets are enums end to end: `ResidenceOccupancy`, `ResidencePhase`, `PassageSensorPhase` and the new `QueryUser` members. A closed set that crosses the wire is declared once, in the schema. Unknown values are refused with a typed reason at every boundary.
- Outcomes do not depend on declaration order, slot order or tree shape. Pairs are visited by (sensor id, body id), and the tick's crossings are ordered as today (`CompareWithinAperture`). Discard, Reset and Load cannot change an answer.
- Capture admission follows [Sensors §3](../../docs/design/sensors-controllers-and-events.md#capture-admission): margin ≥ 1/64 m and speed limit ≥ 1.125 m/s, one pair of floor constants, refused below with a typed reason at bundle, compile, world and assistance-knot admission (D10).
- Tests follow [docs/testing-guidance.md](../../docs/testing-guidance.md). They run through Runs on the production compile path and step, with positive, control and boundary cases inline. Oracles are independent, with no production constant or formula. Each tolerance sits under half its defect gap and names that defect.

**Never:**
- A fallback, a host-side sensor path beside the tick, a retained scan beside the query, a flag selecting old or new, an alias, a migration reader, a test-only member on a production type, hashes, mutants, skips or browser runs.
- Performance gates. Counters and wall clock are recorded; the one asserted counter is the no-scan property (V13).
- Scope owned elsewhere:
  - list-valued residence sensors and guides with local ids, a declared frame body per sensor, several per element, and deleting the singular slots: ENGINE-CAPABILITY-INSTANCES ([Sensors §3](../../docs/design/sensors-controllers-and-events.md#in-tick-shape-based-frame-relative-spatial-sensors-engine-sensor-volumes), [element packages §1 item 4](../../docs/design/element-packages-and-bundles.md); ruling R4);
  - the participation mask replacing `AllPayloads`, compliant-surface lists and engagement rows: ENGINE-CAPABILITY-INSTANCES;
  - contact-load regions and rows: ENGINE-CONTACT-OBSERVATIONS (its C4);
  - goal selection of a sensor by local id: `engine-goal-evaluation`;
  - managed pair maps moved to reusable flat tables: ENGINE-TICK-ALLOCATION;
  - waking sleepers on region entry: ENGINE-ISLANDS-SLEEP;
  - a `WakeRequest` from a residence or passage sensor: seam contract 2 lists no sensor cause, and a sensed occurrence has no mechanical effect (D19);
  - the orientation sensor, which already runs per substep (`WorkshopPhysicsEngine.cs:1123`), is untouched;
  - the first carried capture owner's package scenario (EL-062, EL-069 or EL-070): that element's slice.

## I/O & Edge-Case Matrix

Every row runs a Run through the production compile path and step. Derivations are in [run log E3](run-logs/spec-engine-sensor-volumes.md#e3-oracles-and-tolerances). "Fixture" means a test bundle entry with no element package; its residence sensor and guide sit on its root body. "Weightless" means a zero-gravity scene or a per-body gravity override; the implementer confirms which the harness supports before writing V1, V2 and V5–V9, and records it in the run log. Row V4 (two sensors on one element) is withdrawn to ENGINE-CAPABILITY-INSTANCES (ruling R4); the other numbers are kept.

| Row | Input / State | Expected Output / Behavior | Control / Boundary |
|-----|--------------|---------------------------|----------------|
| V1 | Fixture tray on a prismatic drive at 2 m/s; one `CentreInVolume` sensor (dwell 0.35 s, limit 1.5 m/s) whose volume, 0.8 m along the drive axis, covers the tray and a collider-free lane beside it. A rider is at rest in the tray. A weightless bystander is at rest in the world in the lane, swept in 0.4 s (≥ the dwell). Stall guard 15 s. | At 2 m/s the rider dwells and is Captured once, and the bystander never leaves Outside. | Drive target 0 (tray held): the resting rider is Captured and a ball beside the volume is not. Boundary: the rider is Captured at drive speeds 1.4 and 1.6 m/s alike; the bystander is Captured at 1.4 (relative speed under the limit, transit 0.57 s) and stays Outside at 1.6. Failure: a world-speed limit captures the bystander at 1.6 and 2 m/s (speed 0) and misses the rider there. EL-192 A7's numbers; its "same result" holds for the rider. |
| V2 | Fixture frame on a revolute drive about a vertical axis at 4 rad/s; the volume (dwell 0.1 s, limit 1.5 m/s) is centred 0.5 m from the axis (ωr = 2 m/s) and spans 0.3 m along the circle. A rider is held in a walled pocket; a weightless bystander is at rest on the swept circle in a collider-free lane of the volume (transit 0.15 s ≥ the dwell). | Rider Captured; bystander Outside. | Failure: dropping ω × r captures the bystander (relative speed 0) and never the rider (2 m/s). |
| V3 | Two static fixtures with coincident volumes, one declaring `ShapeOverlap` and one `CentreInVolume`. (a) A 0.1 m ball rests with its centre 0.05 m outside a face, so its shape overlaps. (b) A two-sphere dumbbell (spheres 0.05 m, centres 0.4 m apart) has its centre in the gap inside the volume and both spheres outside it. | (a) ShapeOverlap Qualified, CentreInVolume Outside. (b) CentreInVolume Qualified, ShapeOverlap Outside. | Failure: a single rule, or CentreInVolume candidates taken from `Region` (which misses (b)). |
| V5 | 60 Hz cadence. A weightless ball moves at a constant 1.4 m/s (limit 1.5, dwell 1/1024 s) through a volume 0.012 m long, placed so that no tick endpoint and at least two substep endpoints (four at this speed) fall inside. | Captured. Its event ordinal is the second inside substep endpoint, which is not a tick boundary. | Failure: evaluation once per tick never captures it. |
| V6 | A weightless ball at 1 m/s passes through a 0.4 m volume (dwell 0.11 s), rebounds from a wall (e = 0.5) and comes back through. | The phase runs Dwelling → Qualified, exactly 53 substeps after the first inside endpoint (a declared hold), → Outside on exit → Dwelling → Qualified, with a later latest-qualification time on the committed read. Exactly one `Captured` event, at the first qualification. | Failure: sticky Qualified stays Qualified while outside; a re-capture publishes a second `Captured`. |
| V7 | A fixture guide frame (maximum acceleration 0.8 m/s², saturated at the test offset; E3) on a vertical prismatic drive descending at 2 m/s. A weightless ball inside the guide region, 0.4 m from its axis, moves down at 1 m/s in the world (rising relative to the frame). | Not guided: lateral speed ≤ 0.02 m/s after 0.1 s (analytic 0). | Static frame, same fall: guided, lateral speed ≥ 0.05 m/s (analytic 0.08). Failure: a world-velocity descent test guides the first case. |
| V8 | Two passage fixtures: minimum crossing speed 1.0 m/s as a constant, and 2.5 m/s bound to a Real parameter. A weightless ball crosses each along the axis at 0.9× and 1.1× its minimum. | Only 1.1× publishes `Passage`, with speed within 5 % of the crossing speed. At 0.9× the phase stays Armed and the count stays 0. | Minimum 0 (BallDetector) counts every forward crossing. Failure: the field ignored or not bound to the parameter. |
| V9 | A fixture passage frame on a prismatic drive moving at 2 m/s along its axis toward a weightless body at rest in the world on the axis; minimum 1 m/s. A rider rests upstream on the frame. | One `Passage` naming the body, speed 2 m/s within 5 %. The rider never crosses. | Failure: a world-speed measure reads 0 and publishes nothing. |
| V10 | A body slides into a passage aperture laterally, inside the rearm band, then crosses; the same body also approaches axially from upstream of the band. | Lateral entry: none. Axial approach: one `Passage`. | Intended change (D13): on `694124ba` the lateral case publishes whenever the body was ever upstream anywhere. |
| V11 | V6's and V8's scenes: advance; discard a candidate tick and advance again; Reset and replay; Save, then Load into a fresh harness and replay. | Discard-then-advance equals advance-alone, and Reset and Load equal a fresh Run: the same phases, latest qualifications, `Captured` and `Passage` occurrences in order, and passage sequences restarting at 1 after Reset. | Boundary: discard on the tick that qualifies, and on the tick that crosses |
| V12 | Admission at bundle, compile, world, content, save and wire decode | Admitted: margin 1/64 m; speed limit 1.125 m/s; minimum crossing speed 0 and 64 m/s; a dynamic root frame for the residence sensor and the guide; a dynamic passage frame. | Refused with typed reasons where the value is read (bundle validation, scene admission, the candidate check, save decode, wire verification), so no Run starts and no save loads: margin 0.015 m; limit 1.12 m/s; minimum −0.1 or 64.1 (`PassageMinimumSpeedOutsideRange`) or NaN (`NonFinitePassageMinimumSpeed`); an undefined occupancy value; frame equal to target (`ResidenceFrameIsTarget`); an assistance knot whose capture margin or speed is below the floors (content and hand-made save); a wire record or save in the old passage shape (`cell`/`local`/`rotation`). A minimum bound to a parameter reaches construction only through the generic parameter editor, which refuses values outside the parameter's declared range atomically; bundle validation refuses a declared range that reaches a refused minimum, so no construction edit, revision or Undo can carry one (review repair I-6, change log 10). |
| V13 | R4 sensor extension: 1 and then 4 residence and passage sensors (one per fixture), with 8 and then 64 bodies beside every volume and outside every cull box | `Residence` and `Passage` query visits per tick are equal at 8 and 64. Events and phases are unchanged. | Positive control: one body inside a volume raises its sensor's visits by that body's colliders. |
| V14 | The converted `basket` and `ball_detector` packages | CAT-004 / EL-192 rows A1–A6 and A9, and the detector's passage tests, pass, with tests re-tuned to admitted values where the floors bind | Re-tuned without changing intent: `WorkshopPhysicsEngineTests` :100–102 limits, `IndependentResidenceGuideTests` :1710 limit, and any other below-floor value found by grep |
| V15 | Every lesson and law scene (full round) | Goals, event kinds, owners and causal order unchanged; positions within the envelope | Predicted first check: lessons with a Receiver, whose `Captured` time may move by up to one tick (substep evaluation) |
| V16 | Needs ENGINE-ISLANDS-SLEEP on the base (D19). A fixture tray on a prismatic drive (0.5 m/s) whose supply is off holds a rider inside its `CentreInVolume` sensor until tray and rider are asleep; at 5 s the supply opens. A prismatic drive has no run-time speed-target input (`DriveTarget` is revolute-only), so the supply is the drive command; it wakes the island through the row rule. | While asleep: the rider stays Qualified, with no exit, no second entry and one `Captured`. After the supply wakes the island, the rider stays Qualified while the tray carries it at 0.5 m/s (relative speed ≈ 0). | Control: a weightless ball resting 1.5 m beside the tray never leaves Outside. Failure: an awake-only sensor filter drops the sleeping rider to Outside; a world-speed rule is not involved (0.5 < 1.5). |
| V17 | Needs ENGINE-ISLANDS-SLEEP on the base (D20). A weightless 0.1 kg ball asleep 0.5 m above a separate carriage, on the axis of the carriage's guide (maximum acceleration 0.8 m/s²), with no contact; the carriage's drive (target 0.2 m, 0.5 m/s) is unsupplied until 1 s, then translates it 0.2 m sideways and stops. | The ball wakes within 0.1 s of the start (the load comparison's 2⁻¹³ · m · g threshold is passed after about 1.5 mm of carriage travel) and moves toward the new axis: lateral displacement ≥ 0.1 m 2 s after the supply opens (the new axis is 0.2 m from the old one and the ball ends near it, measured 0.203 m; the bound is half that offset, the gap to the 0 m defect). | Control: the carriage stays still, so a sleeping guide frame and a sleeping ball give a bit-stable delivered acceleration, and the ball stays asleep from its first asleep tick to 5 s. Failure: no guide wake, so L5 holds the ball still off-axis (0 m); a wake on an unchanged load keeps the control ball awake. |
| V18 | Needs ENGINE-ISLANDS-SLEEP on the base (D19). V9's scene with the drive's supply off for 1 s, so its body has been at rest 1 s (asleep) when the moving passage frame reaches it. | One `Passage` naming the body at 2 m/s within 5 %; the body is still asleep on the tick after the crossing (the sensor wakes nothing). | Failure: a sleep-gated passage stage publishes nothing; a sensor-issued wake wakes the body. |

</intent-contract>

## Code Map

Review tier **engine**. One slice in two task groups that each build and pass. Pre-authorised split if review finds it too large: **G1 | G2**.

### Capability probe

Detail in [run log E2](run-logs/spec-engine-sensor-volumes.md#e2-capability-probe).

**Present and exercised** (tests named in E2): the dwell and `Captured` latch, the parameter-bound upper margin, target selectors, the passage crossing law with bore and rearm, guides, the per-substep orientation sensor, and ENGINE-SPATIAL-QUERIES' box, region and origin-reach queries (once published).

**Narrower (delivered here):**
- residence: origin point only, once per tick, world speed, static frame, sticky Qualified, no level on the wire read;
- guide: world velocity, static frame;
- passage: host-side, static frame, world `Cell`/`Local` placement, no minimum speed.

**Missing (delivered here):** `ResidenceOccupancy`, the residence level on `WorkshopRead`, the passage minimum crossing speed, `QueryUser.Residence` and `QueryUser.Passage`, and the R4 sensor extension.

**Kept as is (R4):** one residence sensor and one guide per element (`IResidenceSensorElement.ResidenceSensor`, `IPlanarGuideElement.PlanarGuide`, `MechanicalPayload.Residence`/`.PlanarGuide`, `CompiledCaptureIdentities`), with the instance root as their frame; Captured goal resolution (`WorkshopGoalEvaluator.TryInstalledCapture`).

**Direct consumers that change:** the `basket` and `ball_detector` declarations; `BundleValidator`, `SignalBundleValidation`, `WorkshopPhysicsCompiler`, `WorkshopActivationCompiler`, `WorkshopCompiledScene`, `ActivationNetwork`, `EventRecordProducer`, `WorkshopGpuDevice`, `AssistanceProfile`; `PhysicsGpuAbi*`, `PhysicsWorldLayout`, `PhysicsInteractionSnapshot`; the wire encoders, the generated C# and TS, and the TS mocks; the tests named in E2.

**Open owner decisions:** none. Coordinator rulings R1–R4 are applied.

### Files (owned scope)

- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.Sensors.cs` (new): the L8 sensor-volume stage.
  - `CommitResidence` moves here and runs per substep endpoint, after `CommitContactObservations`, over candidates from the query service plus the committed pairs (D4, D6, D7).
  - `CommitPassages`: crossings on the frame-local swept segment (D12, D13).
  - The frame point velocity helper (D5).
  - At tick end, one write of the visited pairs into the snapshot builder.
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs`:
  - `AdvanceSubsteps` calls the stage;
  - the post-substep `CommitResidence` call is deleted;
  - `ApplyGuides` judges descent with v_rel (D5, D16) and keeps spatial's candidates; its load reaches the sleep rule's load comparison unchanged (D20).
- `CuriousContraptions.Simulation/SpatialIndex.cs` (spatial's): `QueryUser` gains `Residence` and `Passage`. `Rows/SolverDiagnostics.cs`: the per-tick visits of the two users (the spatial counter mechanism).
- `engine/gpu/PassageSensorDeclaration.cs`: deleted, with `PassageSensorTracker`, `RenderPosition`, `OwnedReach` and its `RuntimeSources.props` line. The participant reach moves to the compiled passage row as each body's reach, computed by the same geometry row (`ShapeGeometry.Row(...).PassageReach`).
- `CuriousContraptions.Simulation/WorkshopGpuDevice.cs`: the committed and candidate trackers are deleted (Admit, Advance, Commit, Discard, Reset). Passage reads come from the candidate snapshot (D14) into `ConsumeScheduled` and `EventSourceRows`.
- `engine/gpu/PhysicsInteractionSnapshot.cs`:
  - `Passages`: sparse pair phase and count, per-sensor `PassageSequence`, and the tick's ordered occurrences;
  - the capture validation follows D7 (Outside requires Latched, unchanged).
- `engine/gpu/PhysicsGpuAbi.Interactions.cs`:
  - `ValidateResidenceProgression`, `InvalidResidenceTransition`, `HasEarnedResidenceDwell` and `EarliestUnsettledOnset` follow D7;
  - `ReadStaticSpatialFrame`'s two callers (:212, :227) and the method are deleted;
  - passage candidate validation is added (sequence only rises; occurrences within the candidate's ordinals).
- `engine/gpu/PhysicsGpuAbi*.cs`, `PhysicsWorldLayout.cs`:
  - the sensor row gains `Occupancy`;
  - a new passage table holds frame slot, local pose, radius, rearm and minimum speed, sized from the scene;
  - the residence-level read is encoded.
- `engine/gpu/PhysicsDeclarations.cs`: `ValidateSpatialPolicies` loses the static-frame terms (`InvalidResidence`, `InvalidGuide` reworded to the remaining conditions) and validates passage rows.
- Abstractions:
  - `MechanicalContractValues.cs`: `ResidenceSensorDescriptor` gains `ResidenceOccupancy Occupancy`; one static `CaptureAdmission` holder declares `MarginFloor` (1/64 m) and `SpeedLimitFloor` (1.125 m/s), the single floor constants (D10).
  - `PhysicsDeclarationValues.cs`: `ResidenceSensorDeclaration` gains `Occupancy` and the floors (D10); both declarations lose "static" from their comments.
  - `ResidenceRead.cs`: the latest qualification time (D7). `CompiledRuntimeContracts.cs` and `WorkshopRead.cs`: the residence-level read.
  - `PassageSensorValues.cs`: `PassageSensorDeclaration` takes `RigidLocalPose` and `LinearSpeed MinimumCrossingSpeed` in place of `Cell`, `Local` and `Rotation`.
  - `SignalContractValues.cs`: `SignalPassageDescriptor` gains `MechanicalValue MinimumCrossingSpeed`, default `MechanicalValue.Fixed(0)`.
- Bundle:
  - `BundleSchema.cs` maps `Occupancy`;
  - `BundleValidator.MechanicalResidenceSensor` refuses an undefined occupancy and raises the `CaptureValue` floors to the `CaptureAdmission` constants;
  - `SignalBundleValidation.ValidatePassage` loses `KinematicMode.Static` and validates the minimum (range [0, 64] m/s).
- Compile: `WorkshopPhysicsCompiler.CompileResidenceSensor` carries the occupancy and admits a dynamic instance root; `WorkshopActivationCompiler.PassageSensorFor` compiles a frame-local pose and evaluates the minimum.
- Assistance: `engine/gpu/WorkshopPuzzle.cs` `AssistanceProfile.HasAuthoredShape` refuses capture lanes below the `CaptureAdmission` constants. It is the one knot rule for content (`AuthoredInstanceTemplate`), wire decode (`WorkshopAuthoringFlatBuffers`) and save prevalidation (`WorkshopSavePrevalidation`), whose refusal text names the floor (D10).
- Events: `EventRecordProducer.Compile`/`Stage` and `ActivationNetwork.ConsumeScheduled` read the snapshot's passage occurrences.
- Wire and generated code:
  - `schemas/workshop_wire.fbs`:
    - enum `ResidenceOccupancy`;
    - `occupancy` on `CapabilityResidenceSensorDeclarationRecord`;
    - `CapabilityPassageSensorDeclarationRecord` drops `cell`, `local` and `rotation` and gains `pose` and `minimum_crossing_speed`;
    - struct `ResidenceLevelRead` and `residences` on the read.
  - The encoders `WorkshopWireFlatBuffers.Compiled.cs` and the read encoder are updated, the C# and TS are regenerated, and the mocks in `tools/e2e/workshop-wire.ts` are updated.
- Packages:
  - `elements/Receiver/ReceiverElementDeclaration.cs`: `CentreInVolume` (today's rule) on its existing sensor; `capture_margin` and `capture_speed_limit` minimums from the `CaptureAdmission` constants.
  - `elements/BallDetector/BallDetectorElementDeclaration.cs`: minimum crossing speed `Fixed(0)`; its static frame is unchanged.
- Tests:
  - `CuriousContraptions.tests/SensorVolumeTests.cs` (new; the table below);
  - `RowKernelPerformanceFixtures.cs`: R4's `CapabilityVolumes` gains passage sensors and the outside-body count V13 sweeps;
  - the spatial guard `SpatialCandidatesComeFromTheQueryInterface` extended to the sensor file;
  - re-tuned and converted tests named in V14 and E2 (`IndependentResidenceGuideTests`, `DeclaredIndicatorPassageTests`, `F32LaneRoundTripTests`, `PackageRuntimeParityTests`, `WireConformanceTests`).
- Docs and records:
  - [Sensors §3](../../docs/design/sensors-controllers-and-events.md#in-tick-shape-based-frame-relative-spatial-sensors-engine-sensor-volumes): D7's level semantics and D13's approach volume, stated in its existing sentences; no change of intent;
  - the isolation authority has no Current status line for sensors to change: its §5 sends live status to `TODO.md`, whose lane line carries it (review repair I-1, 21 December 2026);
  - `deferred-work.md`: the `:451` substep sentence resolved;
  - the element rows of E1 (status cells to present for this story's clause, citing the test); EL-217:75 and EL-227 re-pointed to ENGINE-CONTACT-OBSERVATIONS;
  - engine-stories-index row 4; this contract, its run log, the `sprint-status.yaml` key and the `TODO.md` lane line;
  - already done in the planning commit (R2, R4): the story's *Outcome*, *Contract*, *Acceptance*, *Performance* and *Deletes* lines, ENGINE-CAPABILITY-INSTANCES' *Deletes* and *Depends on* lines, and EL-192:114.

### Decisions

Decided 20 Dec 2026 by planner under owner delegation (bulk in [run log E4](run-logs/spec-engine-sensor-volumes.md#e4-decisions-working)); coordinator rulings of the same day in [E7](run-logs/spec-engine-sensor-volumes.md#e7-coordinator-rulings-and-revision):

- **D1 Baseline is main after orders 2 and 3.** One merge: CONTACT-OBSERVATIONS edits `AdvanceSubsteps`, the snapshot, the schema, `EventRecordProducer`, `ActivationNetwork` and `PhysicsDeclarations` as this slice does. Accepted (R1).
- **D2 Single slots kept.** One residence sensor and one guide per element on the instance root; lists, local ids and declared frame bodies are ENGINE-CAPABILITY-INSTANCES' (R4). Passage nodes are already one signal node each with a declared frame body.
- **D3 Occupancy is a required closed rule.** `ResidenceOccupancy { ShapeOverlap, CentreInVolume }`, declared once in the schema. `basket` declares `CentreInVolume` (today's rule), so lessons keep their outcomes. Source: story *Contract* bullet 2.
- **D4 Candidates from the query service.**
  - CentreInVolume: `SpatialIndex.Overlapping` (the box query guides use) over the volume's world box grown by spatial's origin reach R (`SpatialIndex.OriginReach` plus `SpatialIndex.Slop`), then the centre test. `Region` would miss V3(b).
  - ShapeOverlap: `Region` on the oriented box; `Intersecting` or `Unresolved` counts as overlap (one rule; unresolved means within 0.2 mm).
  - Pairs in the committed snapshot are visited too, so exits are seen.
- **D5 Relative velocity at the centre of mass.** v_rel = v_b − (v_f + ω_f × (c_b − c_f)): v_b and v_f are centre-of-mass velocities, so the frame's velocity is taken at the body's centre of mass c_b, and a body moving rigidly with its frame reads 0 (ruling 7.3 as revised in change log 10). Passage speed is the frame-local normal displacement over the substep × 480, with the frame pose taken at each endpoint. Source: story *Contract* bullet 3; Sensors §3.
- **D6 Substep endpoints in L8.** Residence and passage run after contact observations at every substep (Physics Core §4 step 8); guides stay in L2S. Pair working state lives in per-tick scratch; the snapshot is written once per tick, only for visited pairs.
- **D7 Residence phase is a level.**
  - Dwell accrues while the body is occupied and v_rel ≤ limit; exceeding the limit resets it to Outside (today's rule).
  - Qualified holds while the body is occupied, whatever its speed; leaving returns it to Outside.
  - The read carries the dwell start and the latest qualification time.
  - `CaptureLatch` stays the one `Captured` source, once per pair per Run, so goals and events are unchanged.
  - Source: story *Contract* bullet 5; ENGINE-GOALS (`epics.md:5411`).
- **D8 The level is on the wire.** `WorkshopRead` reaches main through `captures: [CaptureLatchRead]` only, so `residences: [ResidenceLevelRead]` (sensor, target, phase, latest qualification ordinal and phase) is added in the schema.
- **D9 Withdrawn (R4).** Captured goals keep today's resolution: the owner's one installed capture sensor.
- **D10 One floor rule, bounded at every source.**
  - Every path that can carry a capture value was traced (run log E7): authored content knots, the parameter UI (bounded by the parameter's declared minimum), the precision control, the blend, saves and wire decode. The game has no assistance editor, and the authoring tools only read.
  - No player path can produce a below-floor value. A saved authored puzzle must equal its catalogue definition (`PuzzleCatalogue.Validate`); Free Workshop carries no assistance; precision is in [0, 1]; `Evaluate` blends linearly between catalogue knots of at least 0.02 m and 1.5 m/s.
  - So the bounds sit at the two sources, the Receiver parameter minimums and the content knot rule, through the shared `CaptureAdmission` constants. The same knot rule refuses a hand-made or foreign save with its typed `OutOfRange` reason. Bundle `CaptureValue` and `ResidenceSensorDeclaration.Validate` use the same constants. Accepted with R3's condition met.
- **D11 Dynamic frames.** Every static-frame refusal is deleted (Design Notes, Deletes): the residence sensor and the guide may sit on a dynamic instance root, and a passage node on a dynamic declared frame body. Frame equal to target stays refused. Confirmed by coordinator ruling R5 (20 December 2026): Sensors §3's "anchored to any static or dynamic frame body" attribution to ENGINE-CAPABILITY-INSTANCES means choosing a declared frame body by local id; this story absorbed "Frame-relative sensors" and ENGINE-PASSAGE-SPEED (engine-stories-index `:143`), so dynamic-root admission and frame-relative velocity stay here, with V1, V2, V7 and V9 in scope. The boundary is noted in the index's ENGINE-CAPABILITY-INSTANCES row.
- **D12 Passage law moved, not redesigned.**
  - The crossing rule is unchanged: the centre's segment crosses x = 0 within the bore, with rearm at reach + clearance.
  - New: it runs in the tick, on frame-local segments, and publishes when the crossing speed ≥ the minimum (inclusive, as triggers).
  - Below the minimum: the phase stays Armed, the count is unchanged and nothing is published (EL-109:122).
  - Satisfies sequence-task-081's hidden crossings through per-substep segments.
- **D13 The passage approach volume.** Candidates come from the index's box query over the aperture-coordinate box [−(rearm + R_max), 0] × [−r, r]² (R_max the largest passage reach over the tick's dynamic bodies), placed in the frame's current pose, bounded in world axes and grown by the origin reach, the slop and the substep sweep: linear travel at the speed ceiling for body and frame, and the frame's rotational travel, |ω_f| × (the box centre's distance from the frame's centre of mass + the box's half-diagonal) × h (change log 8.3). A pair arms when either endpoint of its substep segment lies upstream of rearm plus its reach, whether it is new or was forgotten with its passes kept (change log 10.1). A body entering laterally inside the band therefore no longer arms (V10, intended).
- **D14 Passage state is committed interaction state.** Pair phase and count, per-sensor sequence and the tick's ordered occurrences travel in `PhysicsInteractionSnapshot` beside captures. Admit and Reset start empty; the device reads them as it reads captures.
- **D15 The minimum is a bound value.** `MechanicalValue` (constant or parameter), resolved at compile like Bumper's `strength`. Range [0, 64] m/s; 0 counts every forward crossing.
- **D16 Guides stay field loads.** On a moving frame the centring acceleration acts on the target only (Physics Core §4 step 1); v_rel gates the descent and the support test is unchanged.
- **D17 Measurements recorded, not gated.**
  - Before and after R4 counters and wall-clock medians are recorded with the device.
  - The acceptance counter is **bodies tested per sensor evaluation, after ≤ before** (ruling R2, recorded on the story's *Performance* line). Evaluations per tick rise by the substep count by design.
  - The no-scan invariance (V13) is the one assertion, as in both prior lanes (playable-first).
- **D18 Exclusions keep their owners.** These are listed under Never. EL-217:75 and EL-227 attribute contact-load re-qualification to this story, and are re-pointed to ENGINE-CONTACT-OBSERVATIONS C4.
- **D21 Reuse of what ENGINE-CONTACT-OBSERVATIONS shipped (checked on `20a1f40f`).** Target admission uses the one selector rule, `PhysicsGpuAbi.TargetAdmits`, which `ContactQualification.Admits` also applies; the minimum crossing speed uses `ContactQualification.Reaches` (inclusive), the triggers' threshold rule. `ContactRowIndex` is not used: it maps contacts to contact rows, and sensors are regions found by spatial queries. No event kind is added (`Passage` and `Captured` exist; `TouchBegan` 12 and `TouchEnded` 13 are untouched). R4's `CapabilityVolumes` already declares residence sensors, so V13 extends it with passage sensors and the 8-to-64 outside sweep.
- **D19 Sensors under sleep (ENGINE-ISLANDS-SLEEP, read-only on `lane-tqc-b`: its lines 43–44, D4, D6, D11, S11, S14, seam contract 2).**
  - A sensor on a sleeping frame still evaluates every substep. Sleep removes only the mechanical solve and integration, and a sleeping body's pose is frozen with zero velocity (its D6), so v_f = ω_f = 0 and the result equals the static-frame case. The L8 stage and its candidate queries never filter by the awake list.
  - A sleeping occupant stays occupied. Its pose is unchanged and v_b = 0 ≤ the limit, so Dwelling continues to Qualified, and Qualified holds with no exit and no second entry. Islands-sleep's S14 covers a static sensor; V16 adds a dynamic frame that sleeps and is woken by its drive.
  - Sensors wake nothing. A residence phase change or a passage occurrence enqueues no `WakeRequest`; a passage frame sweeping a sleeping body publishes the crossing and leaves the body asleep (V18). Mechanical consequences wake through their own causes: wall contact through `RowJoin`, and a signal's downstream effect through `RunControl`, `Supply` or `DriveCommand`.
  - The spatial index keeps sleeping bodies' colliders (islands-sleep changes no broadphase input); confirmed on the merged base by V16 and V18 (run log E12).
  - V1's and V2's bystanders, V3's bodies and V9's body are asleep when evaluated, and each test asserts it as a precondition; V1's bystander captured at 1.4 m/s is still asleep on the tick after its `Captured`.
- **D20 Guides wake a sleeping target through the published load comparison (coordinator, G3 order, 21 December 2026; replaces the planned guide `WakeRequest`).** A guide's centring acceleration is an L2S load applied in the substep prologue after the start velocities are recorded, so it is part of the net L2S force the sleep rule compares with the body's record (Physics Core §5.3: a departure beyond 2⁻¹³ of the record plus m · g_ref wakes the body). A frame-relative guide that changes its load on a sleeping body (V17) therefore wakes it with no contact, command or guide-specific cause; no `WakeRequest` is issued and no engine change was needed. This drops the 20 December "no threshold" property: a guide load change below that threshold (about 1.5 mm of frame travel for V17's 0.1 kg ball) leaves the target asleep, while airflow keeps ENGINE-ISLANDS-SLEEP's own any-change wake (its entry 5). Guides are L2S accelerations, not rows, so frame and target never share an island. V17 is the first Run to reach D7's threshold, which ENGINE-ISLANDS-SLEEP's change-log entry 6 recorded as unreachable because every L2S load change had its own wake. A guide whose frame and target are both asleep delivers a bit-stable acceleration and wakes nothing (V17's control).
- **Sleep addendum sequencing (coordinator ruling, 20 December 2026: the alternative, for parallelism).** At the go, after ENGINE-CONTACT-OBSERVATIONS publishes, the three plan commits rebase onto that main and G1 and G2 are built there. At the publish token, after ENGINE-ISLANDS-SLEEP publishes, main is merged once; G3 is built on the merged base, then the full round runs and the merged candidate gets the normal full review. G1 and G2 keep their changes to the body record and the wire layout minimal (no body-record lane; schema additions limited to the occupancy enum, the residence-level read and the passage record) so the merge stays small.

### Concurrency and overlap

Detail in [run log E6](run-logs/spec-engine-sensor-volumes.md#e6-overlap).

**ENGINE-SPATIAL-QUERIES (`lane-tqc-b`):**
- `WorkshopPhysicsEngine.cs`: their `ApplyGuides` candidates; our velocity change in the same method.
- `SpatialIndex.cs` (`QueryUser`), `Rows/SolverDiagnostics.cs`, `RowKernelPerformanceFixtures.cs` (R4) and `SpatialQueryTests.cs` (the guard's file list).
- `RuntimeSources.props`, `deferred-work.md`, engine-stories-index, `TODO.md`, `sprint-status.yaml`.

**ENGINE-CONTACT-OBSERVATIONS (`design-solver-docs`):**
- `WorkshopPhysicsEngine.cs` (`AdvanceSubsteps`) and `PhysicsInteractionSnapshot.cs` (their `Touches` and `Integrity`, our `Passages`).
- `schemas/workshop_wire.fbs`, the generated C# and TS, `tools/e2e/workshop-wire.ts`, `WorkshopWireFlatBuffers.Compiled.cs`.
- `EventRecordProducer.cs`, `ActivationNetwork.cs`, `SignalContractValues.cs`, `SignalBundleValidation.cs`, `PhysicsDeclarations.cs`, `PhysicsGpuAbi*.cs`, `PhysicsWorldLayout.cs`, `WorkshopPhysicsCompiler*.cs`, `CompiledRuntimeContracts.cs`.
- Sensors §3 (adjacent paragraphs), `RowKernelPerformanceFixtures.cs`, `SolverDiagnostics.cs`, `WireConformanceTests.cs`, `epics.md`, `deferred-work.md`, engine-stories-index, `TODO.md`, `sprint-status.yaml`.

**ENGINE-ISLANDS-SLEEP (`lane-tqc-b`, publishes before this story):** `WorkshopPhysicsEngine.cs` (`AdvanceSubsteps`, `IntegrateBodies`, the body read and write-back), `PhysicsGpuAbi*.cs` (body stride 160 → 192), `schemas/workshop_wire.fbs` and the generated bindings, `RowKernelPerformanceFixtures.cs`, `deferred-work.md`, engine-stories-index, `TODO.md`, `sprint-status.yaml`. Consumed, not edited: its `WakeRequest` queue and `WakeCause.LoadChange`, `BodySleepPhase` and the awake list (D19, D20).

**Only ours:** `WorkshopGpuDevice.cs`, `PassageSensorDeclaration.cs`, `WorkshopPuzzle.cs` (`AssistanceProfile`), `BundleSchema.cs`, `BundleValidator.cs` (residence), both packages.

**Replan trigger:** checked on `20a1f40f` (run log E8): the box query is `SpatialIndex.Overlapping`, the region query `SpatialQueries.Region` over `HollowPartner` boxes, the origin reach `SpatialIndex.OriginReach`, the users `QueryUser` (no `Residence` or `Passage` yet), body colliders `SpatialIndex.BodyColliders`; `AdvanceSubsteps` now runs `DispatchContactRows`, `CommitIntegrity`, `CommitTouches` and `CommitContactObservations`, and the sensor stage follows `CommitContactObservations`.

## Tasks & Acceptance

**Execution:**
1. Before-values on the baseline: R4 sensor counters (the replaced paths' structure, confirmed by a throwaway counter that is never committed) and wall clock. The harness lives under `.tools/engine-sensor-volumes-evidence/`, with 1 warm-up and 5 runs in a Debug build.
2. **G1** (residence and guides): occupancy, the L8 stage for residence, relative velocity, the level and its wire read, the capture floors and assistance knot rule, dynamic root frames, `basket`, and the residence half of R4. Rows V1–V3, V5–V7, V11 (residence), V12 (residence, guide, assistance), V13 (residence) and V14 (`basket`).
3. **G2** (passage): the declaration and wire, the minimum, the in-tick stage, the approach volume, snapshot state, device and consumers rewired, the tracker deleted, and `ball_detector`. Rows V8–V10, V11 (passage), V12 (passage), V13 (passage) and V14 (detector).
4. **G3** (sleep addendum, built on the merged base after the one merge at the publish token, once ENGINE-ISLANDS-SLEEP has published): D19's no-filter and no-wake properties, D20's guide wake through the load comparison, sleep-phase preconditions in V1–V3 and V9, and rows V16–V18. Built on `9976e498`; no engine change was needed (run log E12).
5. Docs and records; after-values; the maintainability gate; the full round; one candidate commit through the hook (the coordinator decides when).

**Acceptance Criteria:**
- AC1: Given each matrix row and each [story acceptance case](../planning-artifacts/epics.md#story-engine-sensor-volumes-shape-based-frame-relative-sensors-inside-the-tick) (mapped in the table below), when its test runs on the candidate, then it passes and its failure note names the defect it excludes.
- AC2: Given the maintainability gate, then violations are 0.
- AC3: Given the full local round, then failed is 0 and skipped is 0 in every project. The total is the merged basis plus this table's case count.
- AC4: Given R4, then V13's invariance holds, and bodies tested per sensor evaluation after ≤ before (R2). The before and after counters and wall-clock medians are recorded with the device and not gated.
- AC5: Given the Deletes list, when a reviewer searches the candidate, then none of it remains. `SpatialCandidatesComeFromTheQueryInterface` covers the sensor file, and the guard `SensorsRunInsideTheTick` asserts that no `PassageSensorTracker`, `RenderPosition` or static-frame refusal for a sensor or guide remains.

## Spec Change Log

1. 20 December 2026, first plan (draft, for the coordinator's planning Scoped Pass).
2. 20 December 2026, coordinator rulings R1–R4 applied (run log E7): lists, V4 and the multi-sensor goal refusal withdrawn; D10 traced; D17's counter fixed; story and element lines re-pointed. Status ready-for-dev.
3. 20 December 2026, coordinator ruling R5 recorded in D11 (dynamic instance roots and frame-relative velocity stay here) and in the engine index's ENGINE-CAPABILITY-INSTANCES row. Planning Scoped Pass granted on the revised plan.
4. 20 December 2026, ENGINE-ISLANDS-SLEEP addendum: D19, D20, rows V16–V18 and task G3.
5. 20 December 2026, coordinator rulings on the addendum: all accepted and covered by the planning Scoped Pass; V17's control asserts a bit-stable guide load wakes nothing; sequencing as the "Sleep addendum sequencing" decision states.
6. 20 December 2026, dispatch: rebased onto `20a1f40f`; D4, D13 and the replan trigger name the published query surface; D21 records reuse of ENGINE-CONTACT-OBSERVATIONS' target and threshold rules. Status in-progress for G1 and G2; G3 waits for ENGINE-ISLANDS-SLEEP.
7. 20 December 2026, rulings after G1 (`f35fc2b3`), each decided 20 Dec 2026 by the coordinator under owner delegation (run log E10):
   1. A sensor's or guide's own frame body is never its target (`ContactQualification.Admits(target, frame, body)`); a tray-mounted sensor does not detect its tray. New row V1b: an `AllDynamic` sensor on a dynamic tray ignores the tray and detects a ball inside.
   2. D7's read as implemented: `EventOrdinal` is the tick's first qualification and `LatestOrdinal` the last; a pair may re-qualify within a tick; the dwell onset follows the current episode.
   3. D5: v_b is the centre-of-mass velocity, and the frame's velocity is evaluated at the body's centre of mass (revised 21 December 2026, change log 10).
   4. D8: `residences` is appended after `physical_commit`.
   5. V7 places the ball 1.2 m off the axis: the guide's centring saturates only beyond 1 m, so the matrix's 0.4 m was a fixture value, not an engine defect.
   6. The browser mock `tools/e2e/workshop-wire.ts` stays without `residences` until the post-catalogue E2E phase (triage line below); it must still compile under the normal build.
   7. V11 is a 4-case theory: the V6 fixture, the V8 fixture, Basket and BallDetector.
   8. `PassageSensorDeclaration` moves into `IPhysicsSceneDeclaration`/`PhysicsSceneDeclaration`: physics evaluates passage, so physics owns the declaration. The activation network keeps only the sensor ids it routes; `CreateActivation`/`ActivationNetwork` and their callers change with it, with no alias and no second copy.
8. 20 December 2026, rulings after G2 (`fa1e94ea`), each decided 20 Dec 2026 by the coordinator under owner delegation (run log E11):
   1. V11's three harness cases stand; V6's rebound fixture is the fourth, on the engine without Save/Load: discards at the first qualifying and the re-qualifying tick, and a fresh-engine replay, leave every residence read and latch unchanged.
   2. "No shift" applies to header fields: the header grows 224 → 240 bytes and table offsets derived from `HeaderBytes` move with it. The ENGINE-ISLANDS-SLEEP merge (208-byte body record) re-derives offsets, never hand-patches them.
   3. The approach box also grows by the frame's rotational sweep, |ω_f| × the box's farthest distance from the frame's centre of mass × h, so a detector on a spinning frame counts what it sweeps over.
   4. The owning-node check stays only in `WorkshopCompiledScene`; bodies with no enabled collider are not participants.
9. 21 December 2026, G3 on the merged base `9976e498` (coordinator's publish-token order; run log E12):
   1. Contract correction: D20 wakes through the published load comparison, as the order states, not a guide `WakeRequest`; the file list follows. This drops the 20 December ruling's "no threshold" (sub-threshold guide load changes do not wake). Accepted by the coordinator on 21 December 2026 (decided under owner delegation): one load rule, with game-grade lag below the threshold.
   2. V16 and V18 command their drives by opening the supply (a prismatic drive has no run-time speed target). V17's displacement is read 2 s after the supply opens, against a bound of 0.1 m, half the new axis's 0.2 m offset (the gap to the 0 m defect); the ball ends near the new axis (measured 0.203 m).
   3. The ShapeRoute allocation flake owned by this story did not reproduce; it is mitigated, cause unproven, in the allocation guards' one window (`ThreadAllocations`).
10. 21 December 2026, review repair after the blind and informed reviews of `eee0aec8` (run log E13). The coordinator's rulings, decided 21 Dec 2026 under owner delegation, as implemented:
   1. Passage re-arming: either endpoint upstream of the arming line arms a pair, so a forgotten pair re-infers its arming from its start exactly as a new pair does, keeping its passes (B-F1). An axial or rotational return is sighted a substep early with its end upstream, which arms it under either rule; the case B-F1 governs is a forgotten pair returning diagonally, first sighted in the grown lateral margin in the substep its centre crosses the arming line, which `AForgottenPairFirstSeenInItsCrossingSubstepArmsFromItsStart` reaches (10.6). `ASpinningDetectorCountsTheBallOnEveryTurn` stays as multi-turn behaviour coverage only.
   2. The candidate check also refuses a pair naming a body that is absent, not dynamic, or its aperture's frame (population and motion are fixed for a Run by the body check); passes that fall or rise other than by the pair's occurrences; and a dropped pair with passes (B-F2).
   3. The passage commit starts from the committed persistent maps, changes only changed entries, and keeps the committed state on a quiet tick; the occurrence check allocates nothing (B-F3). The candidate check admits that unchanged state with no occurrence without rebuilding its maps: it is the zero-change case of the same relations, sound because (a) the body check fixes body population and motion for the Run and (b) the device commits passage state only from a validated candidate, or Empty at admission and Reset.
   4. D5 evaluates the frame's velocity at the body's centre of mass (ruling 7.3 revised).
   5. V17 asserts that the ball wakes strictly after the carriage; V12's frame-equal-to-target and minimum-crossing-speed refusals carry typed reasons, and V12's "nothing changes" is stated where those values are read.
   6. Rulings on the repair's open items (run log E14): an Armed pair inside its band that is dropped is not refused. A pair the next tick forgets (it left the approach box), crosses outside the bore, or sees leave upstream is dropped lawfully, and telling those from a forged drop would re-run the crossing law in the check, a second rule; the check refuses a dropped pair with passes and an occurrence whose pair is dropped. B-F1 gets its discriminating Run (item 1). The temporary mutated builds are a process slip, with no more. The one-time 240 B on the first candidate check is accepted as paid once per process and deferred to ENGINE-TICK-ALLOCATION, cause not established.

## Review Triage Log

- Deferred to the post-catalogue E2E phase (ruling 6): `tools/e2e/workshop-wire.ts` builds `WorkshopResponse` without the `residences` field that D8 appends; the browser phase adds it when it re-enables the suites. Recorded in `deferred-work.md` (`sensor-volumes-e2e-residences`).
- Deferred to the post-catalogue E2E phase (E11 ruling 6): `tools/e2e/cat-002.test.ts` re-runs against G2's passage behaviour (frame-local aperture pose, arming only on an upstream approach, the minimum crossing speed, the rotational approach sweep). Recorded in `deferred-work.md` (`sensor-volumes-e2e-passage`).

## Design Notes

**Element-free answers.**
- Behaviour: residence, passage and guides inside the tick, against shapes, relative to the frame (CAT-004, EL-192, EL-109, EL-194; sequence tasks 079–082, 111, 124).
- Reusable: one L8 sensor stage over the query service, and one relative-velocity rule.
- Declared: volumes, occupancy, limits, dwell, margin, minimum crossing speed and target selectors, as bound values on the existing slots.
- Execution: declaration → bundle admission → compiled rows → L8 per substep (guides L2S) → snapshot and world rows → `WorkshopRead`, `EventRing` and activation.
- Ownership: the engine owns pair state, Reset clears it, and a save holds declarations only.
- Generality: fixtures with no package (moving, rotating and coincident-volume frames).
- Deleted: below.
- Uncertain: none; rulings R1–R4 applied.

**Deletes (forward-only).**
- The origin-only residence test, the per-tick `CommitResidence` call and its all-dynamic-bodies loop.
- The world-speed tests in residence (`targetBody.LinearVelocity.Length()`) and in `ApplyGuides` (`locV` from world velocity).
- `PassageSensorTracker`, `RenderPosition`, `OwnedReach`, the device's two trackers, and the passage `Cell`/`Local`/`Rotation` fields and their wire fields. Also any `IPhysicsMotionRead` member whose only consumer was the tracker (`TrySample` stays: `WorkshopPoseHistory` uses it).
- The static-frame refusals: `PhysicsDeclarations` `InvalidResidence` and `InvalidGuide` static terms; `PhysicsGpuAbi.Interactions.ReadStaticSpatialFrame` (:212, :227); `PassageSensorTracker.Create` (:42); `SignalBundleValidation.ValidatePassage` `KinematicMode.Static`.
- Sticky Qualified in `CommitResidence` and the validators that assume it.
- The old capture floors (margin 0, speed 1/1024) at every site, replaced by the one `CaptureAdmission` pair.

## Verification

All dotnet commands export `DOTNET_ROOT=~/.local/share/tim-toolchain/dotnet-10.0.403` and the toolchain `PATH` in the same shell. Long commands run in the background with a completion notification or the Monitor tool; never poll.

- `dotnet build CuriousContraptions.tests` (incremental), then `dotnet test CuriousContraptions.tests --no-build --no-restore --filter FullyQualifiedName~SensorVolumeTests` (scoped).
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .`
- The full local solution round per [local test authority](../../docs/delivery-workflow.md#local-test-authority), once, at the end.

### Acceptance-to-test table

All in `CuriousContraptions.tests/SensorVolumeTests.cs` unless named. Case counts are filled from the final list.

| Row | Test | Cases |
|-----|------|-------|
| V1; story case 1; EL-192 A7 | `APayloadRidingAMovingFrameIsResidentAfterItsDwellAndABystanderSweptByTheFrameIsNot` | 4 |
| V1b; ruling 1 (change log 7.1) | `ASensorOnADynamicTrayIgnoresItsTrayAndDetectsABallInside` | 1 |
| V2 | `ARiderOnARotatingFrameIsCapturedAndABystanderOnItsCircleIsNot` | 1 |
| V3; story case 2 | `ShapeOverlapAndCentreInVolumeAnswerDifferentlyOnTheSameScene` | 2 |
| V5 | `ACrossingBetweenTickEndpointsIsCapturedAtItsSubstep` | 1 |
| V6 | `ResidenceFallsWhenTheBodyLeavesAndRequalifiesWithoutASecondCapture` | 1 |
| V7 | `AGuideOnADescendingFrameIgnoresABodyRisingRelativeToIt` | 2 |
| V8; story case 3; EL-109 | `APassageBelowItsMinimumCrossingSpeedPublishesNothing` | 4 |
| V9 | `AMovingPassageFrameCountsTheCrossingAtItsRelativeSpeed` | 1 |
| V10 | `OnlyAnApproachThroughTheApertureArmsThePassage` | 2 |
| V11 | `DiscardResetAndLoadLeaveTheSameSensorOccurrences` (G2 theory: Basket, BallDetector and V8's passage fixture with discard of the occurrence tick, Reset and Save/Load; V6's rebound fixture on the engine with discards at the qualifying and re-qualifying ticks and a fresh-engine replay, no save, change log 8.1) | 4 |
| V14 rotation; change log 8.3 | `ADetectorOffsetOnASpinningFrameCountsTheBallItsRotationSweepsThrough` (a spinning frame sweeps the aperture over a resting ball; control at rest) | 2 |
| V12; story case 4 | `SensorAdmissionAcceptsItsFloorsAndAnyFrameAndRefusesTheRest` (residence, guide, assistance, G1); bundle floors and occupancy in `BundleValidatorTests.ResidenceCapabilityRejectsMalformedRegionsBindingsAndParticipationWithoutThrowing` | 1 theory, 9 cases (G1) |
| V12 (passage) | `PassageAdmissionAcceptsItsRangeAndAnyFrameAndRefusesTheRest` (minimum 0 and 64 admitted, −0.1, 64.1 with a forged world row, NaN refused, dynamic frame admitted, old wire shape refused by the verifier) | 7 |
| V13; *Performance* | `SensorWorkIgnoresBodiesOutsideItsVolume` (residence and passage: 1 and 4 instances in one fact) | 1 |
| V14 | existing CAT-004/EL-192 A1–A6, A9 and detector tests (re-tuned where named) | — |
| V15 | full round (existing lesson and law tests) | — |
| V16; D19 | `ARiderOnASleepingFrameStaysQualifiedAndIsCarriedAfterTheFrameWakes` | 1 |
| V17; D20 | `AGuideWhoseFrameMovesWakesASleepingBallAndCentresIt` | 2 |
| V18; D19 | `APassageFrameCountsASleepingBodyWithoutWakingIt` | 1 |
| AC5 | `SensorsRunInsideTheTick` (architecture guard, G1 part: static-frame refusals, static-frame reader, world-speed residence test); `SpatialCandidatesComeFromTheQueryInterface` (extended with the `Sensors` file) | 2 |
| D14 (G2) | `ABounceInsideTheRearmBandDoesNotCountAgain` (a rebound peaking inside the band recrosses uncounted; one beyond the arming line counts again) | 2 |
| Passage candidate check (G2; B-F2) | `AForgedPassageStateIsRefusedByTheCandidateCheck` (skipped sequence, occurrence without sequence, foreign aperture, ordinal before the tick; on the next tick a pair with passes dropped, its passes lowered, raised without an occurrence, the frame as participant, an absent body) | 9 |
| Multi-turn counting (behaviour coverage, change log 10.1) | `ASpinningDetectorCountsTheBallOnEveryTurn` (more than three turns, one pass per sweep) | 1 |
| B-F1 (change log 10.1, 10.6) | `AForgottenPairFirstSeenInItsCrossingSubstepArmsFromItsStart` (a sideways frame brings the aperture onto a ball first sighted in its crossing substep; a remembered pair with one pass counts its second, a new pair its first) | 2 |
| B-F3 | `AQuietApertureTickAddsNoAllocation` (a quiet tick keeps the committed passage state; the tick and its candidate check allocate what the same scene without the aperture allocates) | 1 |
| D5 (change log 10.4) | `ARiderCarriedRigidlyByASpinningFrameReadsNoRelativeSpeed` (centre of mass 0.25 m off the origin, 10 rad/s) | 1 |

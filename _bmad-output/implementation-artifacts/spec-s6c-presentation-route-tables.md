---
title: 'Table-driven presentation routes (S6c)'
type: 'refactor'
created: '2026-11-29'
status: 'done'
baseline_revision: '94587386e06d54ebdfc846ef5208c70fbb203fe0'
review_loop_iteration: 3
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/delivery-workflow.md'
  - '{project-root}/docs/planning/invest/delivery-batches.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
warnings: [oversized]
deferred: []
---

<intent-contract>

## Intent

**Problem.** Adding a presentation capability extends dispatch chains in the bundle, compiled scene, animation and native property application. Parallel classifications allow the two admission boundaries to drift.

**Approach.** Replace the assigned dispatches with typed immutable route data and the existing functions. Share one driver rule across admission, signal observation and presentation routing. Keep checks on the typed inputs at each boundary and preserve their observable results.

## Boundaries & Constraints

**Always**

- 25 active driver values: the published 18-entry continuous Query table, six discrete drivers with declared state value records, and one Event driver. Wire 4 stays undefined. Count, oscillator phase and timer stay committed reads. An oscillator cue uses the Event driver, with the exact compiled node, event time and source. Compiled surface deflection still requires a compliant surface on the exact track owner frame.
- Each row explicitly identifies the supported route or unsupported applicability. Both admission sites preserve presence and absence requirements, local or compiled ownership, the first compiled refusal, and the ordered complete bundle error list including repeated errors. The typed reference matrix and diagnostics in the Code Map are normative.
- Preserve public miss semantics. Undefined driver classifications and `Supports` are false, and Identity mapping alone is supported on an undefined driver. Undefined mapping is unsupported in `SupportsMapping`. Nonfinite scalar `Map` fails before mapping selection. Finite scalar `Map` throws `ArgumentOutOfRangeException` for StateValues or an undefined mapping. `Output` clamps only ClampToEndpoints and otherwise interpolates, including undefined. `AdmitsPropertyValue` accepts any finite scalar for undefined property; the bundle still reports its `UndefinedEnum` and continues without an added property-domain error. Impulse conversion and canonical peak keep their existing typed exceptions. Defined non-impulse curves and Replace have no impulse conversion.
- Direct compiled admission must refuse a same-owner transmission consumer as the source of CommittedActuatorDrive or CommittedActuatorState. This narrow correction makes the compiled boundary enforce the joint target already required by the bundle and wire. Preserve property ownership and f32 contracts, authored Reset values, domain and timing bounds, event magnitude and occurrence lifetime, cue interpolation direction and endpoints, hidden/retained behavior and advance validation before state change. Static rows and cached dispatch may add no recurring allocations to existing per-frame paths. Use no runtime reflection, enum enumeration or fallback route in production.
- Owner-approved placement correction. Balloon and Rope Anchor project their actual visible, part-owned authored render meshes. One native bounds view uses authored root meshes and the authored Visual subtree, excludes physics helpers and editor-created meshes, and retains existing world-transform AABB math. Absence hides dashed projection and keeps the existing gizmo minimum; it supplies no replacement geometry. Direct binding and tie paths remain.

**Never**

- Change wire or schema, compiled field layout, package declarations, Query table/functions, event source provenance selection, simulation, presentation algorithms or clock. Do not restore retired wire code 4. Keep the exact-surface frame predicate, and leave the four event source alternatives in `Matches` for S6d.
- Do not take S6d event emission or signal-terminal routes, S6e supply consumer/terminal/port or run-control chains, or S6g coordinate-kind chains. Keep the six per-state record maps and independent one-law phase/endpoint/playback/clock/impulse-retention rules. Keep single-kind argument guards where a public operation is defined for that one kind.
- No extra registry, alternative execution path, cast between unrelated enums, output hashes, mutation, browser execution or local Release worker/web publish.

## I/O & Edge-Case Matrix

| Row | Input / State | Expected Output / Behavior | Error Handling |
|---|---|---|---|
| P1 | Every active driver with its permitted and forbidden mapping, curve, duration, overlap and signal choices | Independent driver classes and flags resolve; genuine declarations and compiled tracks admit and use the correct route | Unsupported curve/mapping gives the current named bundle errors and compiled refusal |
| P2 | Toggle each payload record on one admitted driver and track | Exactly one correct state payload for a discrete driver; no state payload for continuous/Event | Presence, finiteness and endpoint-domain errors retain name and phase |
| P3 | Undefined enums including retired wire 4 and compound binding defects | Public rule results, bundle code/name/order/multiplicity and compiled fault remain stable | Ordered typed diagnostics, with no extra undefined-property domain error |
| P4 | Every property at the evaluator and separately at native node application | Match the typed sample and exact intended writer component, with unaffected sibling and components. Placement uses visible authored mesh bounds or explicit absence | Existing typed domain/target/channel errors |
| P5 | Each curve at admitted scalar or cue samples, independent elapsed clocks | Distinguish instant Linear, timed Linear, quintic, cubic, all three impulses, follow and integrated rate | Existing bounds, invalid kind and ownership refusals |
| P6 | Each mapping and animation scalar/velocity domain | Read independent scalar values, kind and domain boundaries | Explicit unsupported and invalid values retain their operation-specific exception |
| P7 | Committed discrete states and ordinary Event cue families | Present the independent named state values and only the correct owned event cue | Foreign/wrong node, wrong kind or magnitude, replay and Reset controls |
| P8 | Every driver/reference concept at both boundaries and conditional Event variants | Required, forbidden, invalid and wrong-owner references enforce the matrix below. Joint-only actuator drivers reject a same-owner transmission target | Exact bundle diagnostic(s), exact compiled refusal |
| P9 | Clip, follow, oscillation and impulse through portable batch; each repeat and overlap; every primitive curve | Same registration, validation, advance, Stop and aggregation behavior | Explicit cancel required for an impulse, typed invalid values and atomic validation |

</intent-contract>

## Code Map

**Status.** Final scope and all local native acceptance passed on 63 owned paths. The original planning baseline is `94587386e06d54ebdfc846ef5208c70fbb203fe0` and the published delivery parent is `2ffc0d89b3c7b143b2f7c8d3db3b7ee371164354`. **Shape:** one structural presentation-routing slice. **Tier:** engine, based on the capability probe and shared production C# changes. [E145](run-logs/spec-s6c-presentation-route-tables.md#e145-authoritative-local-round-and-close)

### Owned sites and row placement

E19 repair stays in the existing closure. `BundleValidator` applies the shared `PresentationSelection` rule in Abstractions to authored paths. `MachinePart` resolves the same writer inputs to actual `Node3D` identities before mounting owned material copies or applying visual values. `WorkshopVisualBinding` retains typed indexed writes and loses its unused progress entry point. `WorkshopDeclaredPresentation` stages the immediately sampled typed value along with the existing rate and cue stages. `PresentationRouteTests` exercises these paths through registry-created parts and compiled reads. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)

- `.tools/s6c-evidence/Ac4PresentationRoutes.cs` and `.tools/s6c-evidence/ac4.targets` — ignored matched benchmark and its conditional native test-host compile input. The fixture calls the existing bundle, compiled scene, presentation, portable batch and indexed native property APIs. No tracked consumer needs to change for the scratch fixture.

- `CuriousContraptions.Abstractions/ElementPresentation.cs` — driver rows supply classifications, mappings, curves, payload, signal, reference, actuator and source domain. Typed property, mapping, curve and overlap routes keep public facets and the six state projections. A5/A6 cover Reset data and strict new route access.
- `CuriousContraptions.Abstractions.Signal/SignalObservationRules.cs` — `Supports` reads the driver rule and calls unchanged `Emits` for event. Activation accepts even an undefined signal kind at this public predicate; compiled and bundle signal identity checks still reject malformed inputs.
- `CuriousContraptions.Bundle/PresentationSelection.cs` — removed. `PresentationSelection` in `CuriousContraptions.Abstractions/ElementPresentation.cs` owns the declared choice and effective property writer rules for both boundaries.
- `CuriousContraptions.Bundle/BundleValidator.cs` — `PresentationBindingIdentity` through `PresentationBindingEvents`; ordered bundle checks by typed reference concept and payload field. Keep event descriptor agreement and portable error phrases. The existing `CoordinateKind` switch remains S6g's; replace only its comparisons to presentation drivers with actuator flavor. `SupplyBundleValidation.ValidatePresentation` consumes the same driver rule at the graph boundary. `SignalBundleValidation.ValidatePresentation` remains a consumer of its existing helpers.
- `engine/gpu/WorkshopSceneCompiler.cs` — use the shared existing BuildOnly choice predicate for binding selection, retaining authored binding indices. [E14](run-logs/spec-s6c-presentation-route-tables.md#e14-native-choice-and-existing-follow-proof)
- `engine/gpu/WorkshopCompiledScene.cs` — `ValidatePresentation` and its `Invalid*Binding` stages use the same driver rule and a compiled reference reader by concept. Preserve field checks, frame matching, short-circuit order and refusal. Keep the `SupplyConsumerKind` and `SupplyTerminal` rules for S6e.
- `engine/gpu/WorkshopDeclaredPresentation.cs` — discrete evaluation table delegates by driver. Its six queries and six typed state projections keep their calculations. The per-sample `Property`/`Value` chain reads the typed PresentationProperty-to-channel row. Stage/Advance/Matches take the Event/continuous/discrete rule, and the existing curve registration reads curve routing. Only the driver test in `Matches` is owned. No change inside the published continuous Query table or its functions. BrowserWorkshopClient declared presentation and MachinePart callers of InitialValue keep their interfaces.
- `engine/gpu/WorkshopHint.cs` `WorkshopAnimationWire.Value`, `CuriousContraptions.Abstractions/AnimationValues.cs` `AnimationValue`/ `AnimationVelocity`, and `engine/presentation/AnimationBatch.RegisterOscillation` — typed AnimationProperty scalar/colour/signed-motion rules. Preserve distinct exception types, validation sequence and quantity constructors.
- `engine/MachinePart.cs` and `engine/WorkshopVisualBinding.cs` — resolve native pose and authored axes before mutation, use the typed writers for staged parameter transforms, and apply current stable BuildOnly writers. `WorkshopPhysicalPresentation` stages native parent-local poses and dependent spans from the whole committed set using reused buffers. Preserve material and body ownership through admission, preview, live frames and Reset.
- `engine/PartRegistry.cs` — directly affected Godot catalogue admission. Validate owned resolved presentation targets before native definition installation, with the same validation used by construction. The E35 ownership check follows native pose, span and declared application, using resolved target identity and spatial ancestry.
- `engine/PartDefinition.cs` — stores cold default slot poses assembled from the passed definition before ambient catalogue installation. Registry admission and ordinary Ready and preview share the same native pose and span stage.
- `engine/gpu/WorkshopPhysicsCompiler.cs` — share the existing typed initial body pose source with cold native admission. Preserve published physics order and operations.
- `CuriousContraptions.tests/CompoundMassAndRollingTests.cs`, `WoundSpringArtTests.cs`, `ClutchTests.cs`, `MotorTests.cs`, `PresentationRouteTests.cs`, `DirectionalCompositionTests.cs`, `LinearPusherArtTests.cs`, `ConveyorTests.cs` and `WorkshopSpringboardTests.cs` — current per-slot native callers use the complete pose stage. Retain exact identity/negative, multi-body and motion proof.
- `CuriousContraptions.tests/SliderInstanceTests.cs` — existing native Springboard consumer compares its art to the actual installed compiled body and independently checks the declared compression at its gameplay-visible alignment allowance.
- `engine/gpu/IWorkshopClient.cs`, `engine/gpu/BrowserWorkshopClient.cs`, `CuriousContraptions.tests/WorkshopIntegrationClient.cs` and the directly affected client fixtures in `BasketballResourceTests.cs`, `WorkshopHintTests.cs`, `PalettePlacementTests.cs` and the held schedule proof in `WorkshopIntegrationHarnessTests.cs` and `WorkshopIntegrationHarness.cs` — stage native pose on the actual compiled Construct before sending or mutating and prove the existing Reset presentation order.
- `engine/MachineWorld.Gpu.cs` — preadmits native presentation on the actual compiled Construct and retains the accepted scene and authored restoration plan. The current committed frame and applicable Reset receipt retain their existing order. Applicable local refusals and worker authority faults retain distinct typed recovery state.
- `CuriousContraptions.tests/CompiledSceneFixture.cs` — scripted native clients use the shared canonical initialized declaration for their configured empty authority. E57 Browser transport proof uses the existing `WorkshopIntegrationHarnessTests.cs` transport seam.
- `ui/WorkshopConfiguration.cs` and the existing Undo helper in `ui/Workshop.cs` — directly affected parameter editor caller records the previous construction only after a successful edit.
- `ui/WorkshopGpu.cs` — applicable live completions follow the committed native phase. The shared editable Construct entry settles active pointer preview before native staging. Selected pose edits append the prior construction through the existing capped helper after acceptance. E66 shares owned preview restoration across direct controls and pointer release. The two existing selected-edit exception selectors in `.editorconfig` and their exact `CuriousContraptions.tests/CSharpStaticGateTests.cs` pin follow the changed method signatures.
- `ui/Workshop.cs` and `ui/WorkshopGuidance.cs` — direct rotate, move, resize, slide, lift, layer and depth use the same selected pose completion. Native edit readiness and the visible status are observed through editor controls.
- `ui/WorkshopPuzzle.cs` — directly affected puzzle picker preserves the installed mode and typed Construct fault state.
- `ui/WorkshopBenchPlacement.cs`, `ui/WorkshopConnections.cs` and `ui/WorkshopAtmosphere.cs` — affected callers share successful-only native edit history. Existing WorkshopGuidance/RotationGizmo paths show only canonical preview and valid projection input.
- E128 keeps `WorkshopBenchPlacement.Propose` pure and handles typed refusal in `Workshop.PlaceAsync`. The existing `PalettePlacementTests.cs` checks the typed proposal refusal and live status/history. `PlacementPoseTests.cs` is the direct test caller of the simplified composed-refusal text projection. The guard sources stay intact. [E128](run-logs/spec-s6c-presentation-route-tables.md#e128-authoritative-round-guard-failure-triage)
- `elements/Balloon/balloon.tscn` and `elements/RopeAnchor/rope_anchor.tscn` — authored Visual roots keep the original direct artwork, binding and tie paths. Authored mesh projection follows E30–E32.
- `ui/PlacementShadows.cs` and `ui/RotationGizmo.cs` — one native authored bounds read and both absence-aware consumers. `CuriousContraptions.tests/WorkshopWallTests.cs` retains the existing independent Wall geometry oracle.
- `CuriousContraptions.Abstractions/AnimationDefinitions.cs` `SupportsPeak`/`CanonicalPeak`; `engine/presentation/AnimationEvaluation.cs` Evaluate/Envelope — animation curve and impulse curve selection, plus the AnimationRepeat fold before curve evaluation. Keep endpoint special values and the existing local formula bodies. `engine/presentation/AnimationImpulseDefinition.cs` overlap fold and finish, and `engine/presentation/AnimationValues.cs` `AnimationPhase.Capture` — overlap and repeat projections. `AnimationBatch` repeat selection in Position/endpoint policy, and AnimationKind selection in StopPlayback, ValidateAdvance and EvaluateSlot; the four existing typed registration methods assign the kind and keep their argument-specific guards. A single runtime kind row associates the three dispatched operations with the existing algorithms.
- `CuriousContraptions.tests/PresentationRouteTests.cs` — new native proof, including native scene fixtures. Extend the existing `DeclaredPresentationTests.DeclaredImpulseChoicesSurviveBundleCompilerWireAndActualEvaluation` cases with the discriminating interior sample in P5. Update `ComposableAnimationMappingTests.WorkshopDeclaredPresentation_OneCurveWithDifferentSources_ExponentialFollow` for A3 without changing discovery. Use existing production files for rows. A necessary new Core runtime file adds its `RuntimeSources.props` line. An animation file uses `CuriousContraptions.Animation.csproj`; a new engine file outside `engine/gpu` needs its .uid and existing `tools/E2eRunner/ImpactRules.cs` entry. Scope any such addition before writing and run registration.
- `TODO.md`, `docs/planning/invest/delivery-batches.md` S6 inventory, `_bmad-output/implementation-artifacts/sprint-status.yaml` S6c row, this contract and run log, and `deferred-work.md` only for a qualifying item. The dated S6b inventory remains historical. State maps remain single-payload lifecycle projections.

- `CuriousContraptions.tests/PalettePlacementTests.cs` — native parameter controls and full Undo history proof for the applicable pre-dispatch refusal.

### Driver route contract

| Class | Driver suffixes after Committed | Mapping and curve family |
|---|---|---|
| Physical, normalized | OscillatorPhase, TimerProgress, TimerRemaining, TransmissionClosure, StoredFraction | Identity, SineCyclesToUnit, ClampToEndpoints |
| Physical, other | GasRadius, FlowSpeed, WheelAngle, RevoluteAngle, SurfaceDeflection | Identity, ClampToEndpoints |
| Level | Activation, Count, ElectricalSocket, Supply, Charge, ActuatorDrive, TimerActive, RetentionReleased | Identity |
| Discrete | ActuatorState, ContactLoadPhase, TimerPhase (three); TransmissionPhase (four); PrismaticPhase (prismatic); FiniteWorkState (finite work) | StateValues only |
| Event | Event | Identity |

Physical admits Linear, ExponentialFollow and IntegratedRate at duration zero with Replace. Discrete admits Linear at zero with Replace. Level admits Linear at nonnegative duration and each step curve at positive duration, with Replace. Event admits the two step curves with Replace, or LinearDecay, SineSquaredPulse and SmoothRiseFall with one of the three impulse overlaps, all at positive duration. Boundary-specific finite values, response, impulse choices and the IntegratedRate LocalRotationZ/Identity condition still apply. Bundle duration upper bound is 30 seconds; compiled admission has no 30-second cap.

### Reference and refusal contract

When its existing admission phase runs, each carried field must be absent unless the driver requires it or the Event condition applies. Existence and absence checks read existing types and field presence on each side, preserving their phase and multiplicity. Detailed public boundary fixtures are named under Verification.

| Concept and selection | Bundle payload and diagnostic | Compiled track validation |
|---|---|---|
| Signal source — Activation, Count, OscillatorPhase, TimerProgress/Remaining/Active/Phase, ContactLoadPhase; Event if SimulationEvents.SignalSource | SignalNode exact local descriptor ID, `Presentation.SignalNode`; then `Signal.Presentation.Source` for unsupported or missing from the admitted signal map. Count/PulseCount and OscillatorPhase/Oscillator require the matching descriptor and retain `Presentation.PulseCount` / `Presentation.Oscillator`. Activation accepts any node operation; timer drivers accept Timer; ContactLoadPhase accepts ContactLoad; Event uses Emits including elapsed timer policy. | Activation exact compiled row and owner, supported operation and elapsed policy. Default when absent. |
| Electrical socket — ElectricalSocket | Socket electrical port and graph, `Presentation.Socket`. When SupplyGraph validation reaches presentation, exactly one port binding to a logic descriptor, `SupplyGraph.Presentation.Socket`. Local SupplyNode forbidden. | Same-owner LogicGate by SupplyNode and a defined declaration Socket from FirstIn/SecondIn/PowerIn/Output. Both absent for other drivers. |
| Supply source — Supply, Charge | SupplyNode resolves to a source descriptor, `SupplyGraph.Presentation.Source` after existing graph availability/structure diagnostics. A1 checks the source rule for every binding even when the graph is absent; graphless inputs that require no source remain admissible. | Physical Source slot, exact owner and exact declared capacity. Zero Source and SourceCapacity for other drivers. Finite nonnegative capacity guard remains. |
| Rope guide — WheelAngle | GuidePort exists with Rope domain and Guide attachment, `Presentation.GuidePort`. | Guide ID, guide Body owned through package membership. |
| Surface frame — SurfaceDeflection | Mechanical compliant surface descriptor, `Presentation.CompliantSurface`. | Surface Body equals track Owner exactly. A sibling frame in the same package fails. |
| Airflow — FlowSpeed | Airflow ID resolves in the package, `Presentation.Airflow`. | Exact Airflow ID and owner. |
| Gas shape — GasRadius | GasShape pair of package body and collider IDs resolves, `Presentation.GasShape`. | GasShape collider resolves to a store with an owned body. |
| Integrity — Event+IntegrityBroken | Exact local Integrity observer, `Presentation.Integrity`, and exact authored event descriptor. | Observer with an owned gas-store body. Event record must still name that observer. |
| Work — FiniteWorkState or Event+FiniteWorkReleased | Local FiniteWork actuator, `Presentation.FiniteWork`. Event also needs exact declared event. Store field forbidden unless StoredFraction. | Work row and a Store that is both owned and exactly the actuator's store. |
| Energy store — StoredFraction | Local Store ID resolves, `Presentation.Store`. | Store ID resolves via package body membership. |
| Retention — RetentionReleased | Nonzero local Retention ID resolves, `Presentation.Retention`. | A transmission owned by this instance carries the Retention ID. |
| Transmission — Closure and Phase | Nonzero local Transmission exists, `Presentation.Transmission`; presence and existence are separate diagnostics. | Transmission ID and exact owner. |
| Actuator — ActuatorDrive/State, RevoluteAngle, PrismaticPhase | `Presentation.Actuator` for presence and independent invalid coordinate. Index exists; generic/prismatic drive needs declared Drive; only RevoluteAngle accepts an undriven hinge; no slider angle or revolute PrismaticPhase. | Angle selects a revolute joint with owned BodyA. PrismaticPhase requires an exact PrismaticDrive consumer of an owner supply node. ActuatorDrive and ActuatorState require a nonzero prismatic or revolute joint identity and the existing exact owner supply-consumer membership. A same-owner transmission fails in this phase with the same typed track refusal. |
| Event agreement — Event | Event required iff Event driver. Kind defined and exact kind/signal/work/integrity descriptor match. A4 refuses CoordinateTravelReached presentation cues, whose required observer lacks a binding reference. Magnitude defined, Any for committed bindings. `Presentation.Event` can occur three times: undeclared presence, undefined kind, and no matching descriptor. The first and last are OutOfRange and the middle is UndefinedEnum. | Same presence and magnitude rules, without package-declared event list; A4 also refuses the unsupported travel cue. Existing Event matches keep exact node/source, generation and positive magnitude. |

Bundle order within each binding is identity (Node, Property, Driver, Mapping, SignalNode, Curve, Overlap), values (From, To, Duration, Threshold, Response; combined StateValues presence/finiteness/order; Timing, ImpulsePeak, ImpulseChoices; endpoint Value and per-payload domains), Socket then GuidePort, descriptor checks (Oscillator, PulseCount, CompliantSurface), Actuator, Retention, FiniteWork, Store, GasShape, Integrity, Airflow, IntegratedRate, Transmission (presence then invalid ID), and event checks (DriverCurve, event presence, magnitude definition/compatibility, kind definition/descriptor). Preserve subsequent Signal and SupplyGraph validation order and their early returns. The exact error codes are UndefinedEnum for Defined, NonFinite for finite fields and OutOfRange for the named domains/references. Preserve Text's existing error.

Compiled order: owner/unique target/binding, signal, supply, physical (airflow, gas/integrity, work/store, actuator, frame/guide/retention/transmission), defined fields and source capacity, evaluation, then payload/value. The existing constructor reports `ArgumentException("Compiled presentation track is invalid.")` for each. Compiled property domain/enum checks are distinct. The bundle appends and keeps checking; the compiled scene short-circuits. A wire verifier refusal remains at its published layer and schema.

### Capability probe

The independent scout verified the current bundle/compiler, committed Query, exact-node Event delivery, exact static-frame admission, native node application and portable batch capabilities, with no missing prerequisite or owner decision. Reference cross-products and native writer coverage are present, untested. The new cases vary admitted declaration data and typed inputs. Direct consumers and cited existing proof are listed in the owned sites and Verification. [E2](run-logs/spec-s6c-presentation-route-tables.md#e2-live-source-and-sixth-audit-reconciliation)

### Decisions and concurrency

One admission-to-writer closure. S6d owns event provenance and `Emits`; S6e owns supply kinds/ports/terminals and run-control; S6g owns CoordinateKind. S6c completes before these serial slices.

The coordinator authorized the planning auditor’s D4/D7 correction within the existing compiled actuator presentation check. Its joint identity lanes recognize an actual admitted joint and its existing graph ownership still applies. The accepted joint targets, other admissions, supply-kind route, wire and package data remain unchanged. No additional capability or serial prerequisite is required. [E4](run-logs/spec-s6c-presentation-route-tables.md#e4-independent-planning-findings-and-scope-decision)

### Authorized corrections to the preserved contract

The coordinator approved A1–A5 inside the assigned admission closure in [E13](run-logs/spec-s6c-presentation-route-tables.md#e13-authorized-bounded-repair-plan). They supersede earlier acceptance for the exact invalid cases below. All existing defined undefined-value facets, valid timing, outputs and diagnostic order remain protected.

| Row | Rule and affected entry point |
|---|---|
| A1 | `SupplyBundleValidation.Validate` uses one per-binding source predicate for present or absent graph, with no resolvable sources when absent. Keep `SupplyGraph.Missing` and `Collections` priority, append `SupplyGraph.Presentation.Source` at its existing phase and preserve source/socket order within each valid graph binding. The existing local socket checks still own the graphless socket error. |
| A2 | `PresentationPropertyRules` supplies typed scale footprint using existing PresentationAxes. UniformScale claims X/Y/Z; each Scale axis claims itself. Group declared bindings by Node and effective component in `PresentationSelection` and apply current exact-one-owner-per-option tests. Preserve disjoint axes, a uniform writer in one BuildOnly option and one writer for each axis in another, and same-property behavior. Alternatives on different independent choices can coexist and conflict when claiming the same axis. Existing parameter-vs-binding check uses the same footprint. Native defaults, chosen configuration, Reset and samples apply only the selected indices with one predicate shared with compile; indices remain stable. [E14](run-logs/spec-s6c-presentation-route-tables.md#e14-native-choice-and-existing-follow-proof) |
| A3 | `PresentationDriverRoute` identifies whether the genuine committed scalar is unit-bounded, using the producers in E13. Binary levels, committed timer progress/remaining, oscillator phase, transmission closure and stored fraction have unit-range producer contracts. Other physical queries offer no universal unit bound. SineCyclesToUnit maps to a unit interpolation fraction; ClampToEndpoints returns a scalar in the ordered endpoint interval. A declared bounded property domain (positive scale, unit material channels and visibility) or a Follow curve requires an output guaranteed within its valid declared interval. Identity on a committed physical scalar without that bound remains available to signed translation/rotation for Linear and the existing valid IntegratedRate, never to constrained properties or Follow. Discrete/Event inputs keep their own existing declared domains. Refuse incompatible valid enum tuples via one shared check in bundle property-value phase (`Presentation.Value`, once) and compiled value phase (existing `ArgumentException`). Preserve existing earlier diagnostics and undefined facets. |
| A4 | In the existing Event agreement phase, reject the defined CoordinateTravelReached kind as an unsupported cue with the existing typed `Presentation.Event` or compiled track refusal. Preserve the other signal, owner, integrity and finite-work sources, existing undefined event diagnostics and S6d's matcher. |
| A5 | `InitialValue` selects exactly one present state payload when mapping is StateValues; reject missing and contradictory payloads with a typed argument refusal. Each of the four valid payloads yields its original first state projection. Other direct mapping semantics remain. |
| A6 | Strict new Mapping lookup rejects undefined values. Existing public Output retains its specified numeric interpolation for undefined mapping, with no default typed route. Unknown payload selector fails even with absent fields. The shared driver row classifies whether a discrete evaluator delegate is required; a missing required delegate is explicit and never treated as a continuous route. |

## Tasks & Acceptance

1. Create the ignored AC1/AC4 harness in `.tools/s6c-evidence/` via Anvil and run the matched measurement and fixture checks on original production source before editing.
2. Replace driver/payload/reference and discrete switches in the owned Abstractions, Bundle, Signal, compiled-scene and presentation files. Use the single ordered diagnostic path per boundary and retain existing atomics.
3. Replace property/mapping/curve/kind/repeat/overlap dispatches in the named animation and native files. Keep typed registration and unchanged arithmetic; use static rows without recurrent allocation.
4. Add the named native proof in `CuriousContraptions.tests/PresentationRouteTests.cs`. Execute matched AC1/AC4, compiler captures, E9, registration, affected tests and native handoff round. Record run citations and review the coupled diff for needless dispatch and state.
5. Apply customized Auto independent review and affected repairs with the retained owner. Pass final scope, final E9 and the authoritative local round as required by relevance. Current records, normal hooks, then independent SnapshotApproval of the exact candidate SHA. Root fast-forwards; browser and remote qualification remain pending/unverified.

- **AC1.** Given the scratch CA1502 measurement from the live parent and candidate, when the owned dispatches are compared, then `Supports`, `PresentationBindingValues`, `PresentationBindingCapabilities`, `InvalidBindingValues` and each new route-dispatch helper produce no warning at threshold 14. For other changed dispatch members, require no new warning when the baseline was silent and no increase in the reported score when the baseline warned. Known live warnings among them are ApplyValue 19, EvaluateSlot 20 and portable impulse Advance 20. The scratch capture reports no warning for Supports. [E3](run-logs/spec-s6c-presentation-route-tables.md#e3-live-complexity-baseline) The ordinary E9 thresholds stay unchanged.
- **AC2.** Given the full E9 gate, when it runs on the matching candidate, then both canaries PASS, the coupling summary is present and complexity, maintainability and coupling violations are zero.
- **AC3.** Given the matching five compiler logs and only the generated browser deferral, when native verification runs, then every project has zero failures and skips. Published S6b has 8102. The named additions below total 322, yielding 8424 expected cases with the published cases intact.
- **AC4.** Given the same warmed, optimized Debug reference workload in both source revisions, when five runs per revision measure 10,000 frame groups each, then the median candidate run median is no greater than the slowest baseline run median. A group advances independent real presentation installations, one portable animation batch and native node writes. Use ten equal batches per run and ns/frame group as in S6b. Setup, admission, compilation and semantic sanity remain outside timing. Record exact inputs, warmup, per-run medians and receipts.

### Affected projection plan

- In `MachinePart.InstantiateArtwork`, capture one part-owned render-mesh view from the freshly instantiated packed artwork before `ReplaceBy` or any editor children. The scene asset boundary considers direct child meshes and meshes inside the authored Visual subtree. Prune physics-proxy and shape branches using the existing case-insensitive `col_` scene convention and native `CollisionShape3D` and `CollisionPolygon3D` types. Rope Anchor's `col_visual_eye` is a named example of an authored physics proxy that also has type MeshInstance3D. At read time include only still-owned valid render instances with a valid base resource and current in-tree visibility. Transform each contributed AABB as before and union in world space. No contributor means no bounds.
- `PlacementShadows.Follow` uses that result and displays no dashed mesh when bounds are absent, including when a previous projection becomes empty. `RotationGizmo.Follow` uses the same result, retaining the existing minimum world and screen-pixel sizing rules when bounds are absent. Leave drag, projection planes, outline rendering, geometry and state algorithms otherwise current.
- Replace both synthetic cube cases with source-art expectations under translated and rotated native poses and observe actual dashed output. Test a visible `col_visual_eye` plus a visible generated helper while eligible authored render meshes are hidden. Show that no AABB or dashed projection survives, both the 0.85 m and 65 screen-pixel minimums are applied as before, and revealing an eligible mesh restores projection. Exercise a hidden Visual parent where the source is a descendant. Keep the Wall canonical rotated min/default/max source-art oracle, with the generated torus visible during bounds reads. Root-level driver and tie paths are checked. Derive counts from the existing named cases and additions. [E31](run-logs/spec-s6c-presentation-route-tables.md#e31-collision-proxy-source-and-revised-projection-proof)

### Affected editor forward-only plan

- Use the existing authoring submission for all edits. At its Undo-owning call boundary, capture the current canonical construction, issue the existing SubmitConstruction and record through the single capped history helper only if the exact edit is accepted and the scene still owns it. Placement's proposal stays a typed pure proposal by deleting the eager Undo callback. Selected pose, parameters, place and delete, connection changes and atmosphere use the same accepted-only route. An Undo, save/load/puzzle replacement and precision retain their existing history policy and do not append a new snapshot. Preserve typed refused outcomes, placement identity, one valid Undo and current controller status. No wire, protocol or puzzle change.
- Editor proof uses the real native controls and scripted-authority response seam already used in PalettePlacementTests. Four accepted/refused edit cases for place, deletion, connection and atmosphere start at full Undo history. Observe the exact typed refusal and unchanged revision, native artwork, oldest/newest history and identities. A subsequent accepted edit appends one meaningful snapshot, and one native Undo restores the prior edit; the normal cap still applies. Reuse existing selected editor and placement-proposal cases with the new pure-proposal signature.
- Both preview and click know when authoring can commit. Hide pending preview and snap indication before sampling geometry when CanEdit is false, then use the same typed Compose for preview and click when ready. Prove under an actual held native Construct with an eligible occupied/rested or snap pose that differs from the grid-only ghost. No extra command while pending. Observe absence while held and canonical geometry on response and pointer retry with real native controls.
- Keep the existing world ring projection and its nondegenerate visible tangent. If neither actual path resolves the sample, record the pointer sample as needed without rotating or synthesizing a drag; resume normal rotation when a valid projection is available, without replay of the dropped sample. Test a real sited camera and known selected ring through the native gesture entry point with an observable horizontal drag, an unchanged unresolved sample, and later a valid world-axis rotation. Keep quantity-specific screen and angle assertions, and unchanged translation/resize projections.
- Independent Planning Scoped Pass in [E43](run-logs/spec-s6c-presentation-route-tables.md#e43-affected-editor-planning-scoped-pass). Use a held atmosphere Construct with the existing non-grid pipe snap and verify preview/snap state before drawing dashes. Observe full history before any accepted cap eviction. Discard unresolved drag displacement from the pointer anchor and verify signed world-axis resumption.
- Existing typed edit outcomes, capped history, live editor controls, Compose and camera projection supply these capabilities. No new shared solver, staging protocol, design representation, or separate prerequisite. Reuse affected native cases and count new discoveries once. [E42](run-logs/spec-s6c-presentation-route-tables.md#e42-owner-decision-and-affected-editor-plan)

### Affected initial-pose ownership plan

- Initial rigid pose is owned by the exact proposed `WorkshopCommand.Scene.Physics.Bodies`. For a native edit, bind a typed local pre-dispatch check to the existing `IWorkshopClient.Execute` Construct call. The production Browser client invokes it after PrepareCommand has compiled the actual command and before encoding, observation association, charge and transport. MachineWorld checks this authored construction and its exact compiled body identities and stages its native art without mutation. A typed local presentation refusal leaves transport and prior authority untouched and restores the native Build phase without manufacturing a worker response. Other transport-only callers without native art own no native check. The existing native harness invokes the same hook inside Command on its actual compiled scene before registering the authored candidate for Dispatch; scripted authorities used by native tests use the production scene compiler for that hook without changing their scripted outcome.
- Registry/Ready/preview defaults use one pure compiler-owned initial-pose assembly with passed definition descriptors, default accepted parameters and neutral canonical root. Registry load precedes static DeclaredPhysics installation. Extract from CompileSliders/CompileHinges and preserve existing body origin calculation, WorkshopInput.Position split, CanonicalRotation.Normalize, source joint frames, degree conversion, and evaluation through HingeSupportOrder and the already-normalized support pose. Retain exact body rows/constraint order, with stable slider-then-hinge slot identities independent of support evaluation. No mass/collision operation, input contract, wire DTO or hot compilation change.
- Native consumes the solved canonical origin/rotation of the exact owned slot. Project each into the native resolved parent frame using the existing world-to-local rule, with the actual root/ancestor pose for that plan. Distinguish the declared visual RestOffset from joint anchors: published native authored setup/Reset adds RestOffset in parent-local axes, while committed body samples supply their own canonical pose without that visual adjustment. Preserve that published distinction, validate both authored rest/preview with its one offset and the unoffset first committed pose before accepting native admission, and keep committed animation on its existing body reads. All current delivered child bindings use a zero RestOffset, so add independent nonzero proof.
- Use one complete staged native install for ordinary Ready and preview defaults, Construct preflight and installation, and Reset/restoration. Remove per-slot public-to-tests helpers and migrate all nine real direct test file callers. Under an accepted immutable construction revision, retain two native inputs from one source: the admitted unoffset compiled body pose and the offset authored reset/rest plan. The basis transformation / span staging is one shared native rule. Reset installs the exact existing construction and the schedule requires Browser Presented for the unoffset committed frame before ACK (ScheduleValues and WorkshopScheduleInstallation). Let the validated current unoffset frame apply and send its existing receipt; only the applicable Reset ACK publishes offset authored rest and cue resets. With both native plans admitted and owned by the same immutable construction and locked native targets, a malformed Reset plan cannot arise at the defined command boundary; prove valid Reset and no reset-side geometry error from an admitted view. Do not make up an invalid reset fixture.
- Verify all distinct parameter values, owned poses and dependent spans before visual publication. The staged parameter transform retains the actual Godot rotation order, Euler components and scale for later component edits and applicable Reset. One resolved prospective parent frame follows Godot's scale-disabled behavior and the same frame inverse serves compiled initial rows and live samples. A scale-disabled span input composes and inverts only the effective common-parent basis and retains its authored local origin. Physical pose conversion uses the full affine frame. A scale-disabled output refuses because it cannot retain the computed length. A later committed basis writer or span output on a contributing ancestor refuses. Static parameters stage before spans. All spans stage before any writes. Keep collapsed orientation, typed poses and reused frame buffers. The committed frame remains unoffset even in Building and through clean local refusal. Applicable Reset restores authored offsets after Presented. [E67](run-logs/spec-s6c-presentation-route-tables.md#e67-e66-matching-affected-verification)
- Planned discriminators: named stock slider/hinge; a signed displaced-pivot 90° hinge and a child whose support ID appears later by slot, with nonidentity support/parent; nonzero parent-local RestOffset checked at ordinary Ready/preview, owned unoffset committed frame and offset Reset; alternate Euler order with a noncanonical live cache through actual typed projection; invalid ordinary preview refusal and an exact pre-send authority rejection (no dispatch, previous world, rev, art, unrelated history), then an immediately representable retry in the same native harness, retaining incumbent authority/art/history between the two calls and ruling out a refused candidate taking sequence ownership. Test actual frame-before-ACK using existing held schedule receipt seam with real Presented, then accept and observe valid Reset restoration. Exercise compiler slot/source identities and signed geometry with independent expected coordinates and quantity-specific visible bounds, no hashes. Current typed editor repairs are independently affected.
- Missing capability result: existing typed compiled body fields, pose derivation, parent conversion and publication authority suffice. No new field, wire type, choice, physics law or prerequisite. If a concrete input disproves that, return the specific dependency before implementation. [E50](run-logs/spec-s6c-presentation-route-tables.md#e50-owner-decision-and-shared-initial-pose-plan)

## Spec Change Log

- The E49 reassessment and owner decision add the existing compiled initial-body pose boundary. Retain the baseline, same implementation owner and all unaffected approved behavior and evidence. [E50](run-logs/spec-s6c-presentation-route-tables.md#e50-owner-decision-and-shared-initial-pose-plan)

- The coordinator authorized the three bounded forward-only editor repairs after affected planning. Retain previous applicable evidence and restart only affected review lenses. [E42](run-logs/spec-s6c-presentation-route-tables.md#e42-owner-decision-and-affected-editor-plan)

- Re-derivation 2 applies the coordinator's explicitly authorized native placement correction. The remaining original intent, diagnostic contracts and accepted repair closure are preserved. [E30](run-logs/spec-s6c-presentation-route-tables.md#e30-owner-decision-and-affected-projection-plan)

- First-review re-derivation 1 applies the coordinator-authorized scope in [E13](run-logs/spec-s6c-presentation-route-tables.md#e13-authorized-bounded-repair-plan). KEEP the 25 driver routes, authored colors, typed admissions, exact node/frame ownership, current Query and formulas, all published undefined-value behavior and ordinary lifecycle. Preserve the existing candidate and matching original receipts for unaffected inputs.

- Dispatch replan replaces the stale draft before readiness; the compiled actuator joint guard is the deliberate correction authorized in [E4](run-logs/spec-s6c-presentation-route-tables.md#e4-independent-planning-findings-and-scope-decision). Sixth-audit B1–B8 and applicable observations are traced to the current source in [E2](run-logs/spec-s6c-presentation-route-tables.md#e2-live-source-and-sixth-audit-reconciliation).

## Review Triage Log

### 2026-11-29 — Review pass 1

- verdicts: 23 findings — high 15, medium 6, low 0, false 2, maybe-false 0. [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
- findings:
  - `[high]` `[bad_spec]` BH1 graphless bundle source: the test pins a downstream lookup fault (A1). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[false]` `[reject]` BH2 old undefined-value predicate responses are facet and diagnostic contracts; unknown inputs fail node/enum admission. New lookup default tracked separately (A6). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[medium]` `[patch]` BH3 compare native transform components under the existing quantity-specific decomposition tolerances. [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[medium]` `[patch]` BH4 observe the harness-owned evaluator after Reset and exercise stale occurrence refusal. [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[medium]` `[patch]` VG1 exercise a rejected read after an earlier track has staged and assert no sample or cue publication. [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[medium]` `[patch]` VG2 cover the return stroke with a noncentral authored recoil peak. [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[medium]` `[patch]` VG3 prove inclusive impulse peak limits and adjacent excluded representable values. [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[medium]` `[patch]` VG4 demonstrate a disabled authored emission material is enabled only in the owned copy. [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[bad_spec]` EC1 graphless bundle source bypass (A1). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[bad_spec]` EC2 coordinate travel event describes an observer and has no cue reference (A4). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[bad_spec]` EC3 valid wheel motion exceeds a Follow interval (A3). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[bad_spec]` EC4 admitted unbounded Identity can generate an invalid bounded property after Accept (A3). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[patch]` EC5 refuse unknown values in the new strict Mapping lookup (A6). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[patch]` EC6 new payload predicate must refuse undefined discriminator even with absent fields. [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[patch]` EC7 select discrete dispatch by the shared driver rule and make the required evaluator row explicit. [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[patch]` FO1 remove default MappingRoute on lookup failure while preserving direct Output semantics (A6). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[false]` `[reject]` FO2 unchanged public facets are explicit and do not admit invalid drivers, properties, curves or node kinds. Keep defined predicates and diagnostic order. [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[bad_spec]` FO3 contradictory Reset payloads have a precedence path instead of a typed refusal (A5). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[bad_spec]` FO4 missing graph skips required or forbidden source presence (A1). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[bad_spec]` EFE1 graphless source lookup fails after bundle admission (A1). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[bad_spec]` EFE2 uniform and axis scale bindings share a physical writer (A2). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[bad_spec]` EFE3 mapping output exceeds the admitted property domain with a genuine read (A3). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)
  - `[high]` `[bad_spec]` EFE4 travel cue accepts an event without its required exact observer (A4). [E12](run-logs/spec-s6c-presentation-route-tables.md#e12-first-review-and-admission-scope)

### 2026-11-29 — Review pass 1 after re-derivation

- verdicts: 18 findings — high 12, medium 3, low 0, false 3, maybe-false 0. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
- findings:
  - `[high]` `[patch]` BH1 preserve live samples when ordinary parameter application leaves the active selection unchanged. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[high]` `[patch]` BH2 reject an unrepresentable instantaneous projection before admitting its read. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[false]` `[reject]` BH3 explicit public undefined-value facets are the specified behavior. The typed bundle and compiled admission reject unknown discriminants. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[false]` `[reject]` BH4 the distinct authored duration cap and compiled finite-duration domain are specified and directly proved. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[medium]` `[patch]` BH5 tie native transform comparison to the declared component writes and use justified local conversion tolerances. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[high]` `[patch]` EC1 instantaneous typed projection is part of staged read admission (BH2). [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[high]` `[patch]` EC2 cover parameter-to-parameter conflicts with the existing effective property ownership law. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[high]` `[patch]` EC3 apply physical writer ownership when valid names resolve to the same native target. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[high]` `[patch]` EC4 parameter-only material writes need the same owner-local setup as committed colour tracks. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[medium]` `[patch]` VG1 prove resize preserves current non-sizing values through the native part. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[medium]` `[patch]` VG2 prove a rejected read cannot commit an earlier staged rate interval. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[high]` `[patch]` VG3 convert fractional graphical resize input to an admissible whole-number sizing value at the native edit boundary. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[high]` `[patch]` FO1 ordered parameter writes may compete for one component (EC2). [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[high]` `[patch]` FO2 remove the unused native progress writer and its private state, retaining needed typed endpoint validation. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[false]` `[reject]` FO3 undefined Output, SupportsMapping and AdmitsPropertyValue preserve explicit facet behavior. Strict installed route lookup and defined-field admission reject unknowns. [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[high]` `[patch]` IA1 ordinary parameter application must preserve unchanged active writer values (BH1). [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[high]` `[patch]` EFE-R1 typed effective ownership must refuse both parameter conflict orders and admit disjoint axes (EC2). [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)
  - `[high]` `[patch]` EFE-R2 prove parameter-only colour through sibling parts and owner-local emission enablement (EC4). [E19](run-logs/spec-s6c-presentation-route-tables.md#e19-repaired-candidate-review-and-affected-patches)

### 2026-11-29 — Review pass 2 after re-derivation

- verdicts: 13 findings — high 9, medium 4, low 0, false 0, maybe-false 0. [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
- findings:
  - `[high]` `[patch]` BH1 resolve scene-bound conflicts before a bundle is installed in the native registry or used to commit a Workshop construction. [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[high]` `[patch]` BH2 stage invalid parameter defaults before registering material overrides or changing the node. [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[high]` `[patch]` BH3 Boolean and Choice values supplied to graphical sizing can fault the edit. [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[medium]` `[patch]` BH4 an atomic read proof must distinguish a leaked immediate projection as well as queued effects. [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[high]` `[patch]` EC1 resolve the admitted discrete sizing mismatch at sizing admission (BH3). [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[high]` `[patch]` EC2 reject a single sizing key on multiple independent axes before an edit can discard one dimension. [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[high]` `[patch]` EC3 resolved presentation targets must belong to their own part. [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[medium]` `[patch]` VG1 assert an earlier immediate sample before and after a late rejected read (BH4). [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[medium]` `[patch]` VG2 exercise typed overflow and a valid control through the real ValidateRebind and Rebind entry points. [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[medium]` `[patch]` VG3 distinguish the defined whole-size midpoint behavior with 2.5 → 3. [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[high]` `[patch]` EFE1 check actual target ancestry before a foreign path can mutate artwork (EC3). [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[high]` `[patch]` EFE2 apply committed group errors before comparing parameter writer footprints, preserving the old first typed diagnostic. [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)
  - `[high]` `[patch]` EFE3 reject Boolean/Choice as physical dimension sources, keeping Real and WholeNumber controls (BH3/EC1). [E23](run-logs/spec-s6c-presentation-route-tables.md#e23-affected-review-and-second-patch)

### 2026-11-29 — Review pass 3 after re-derivation

- verdicts: 14 findings — high 12, medium 2, low 0, false 0, maybe-false 0. [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
- findings:
  - `[high]` `[patch]` BH1 check override radius before construction commit as well as catalogue defaults. [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[high]` `[patch]` BH2 reject two child-body slots resolving to one visual. [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[high]` `[patch]` BH3 refuse a span output that can overwrite its moving body's pose. [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[high]` `[patch]` EC1 pre-admit projected override values before native mutation or Workshop commit. [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[high]` `[patch]` EC2 resolved child-body targets must be unique (BH2). [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[high]` `[patch]` EC3 require the parent type already needed by the committed pose writer. [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[high]` `[patch]` EC4 refuse span input/output alias with same-parent control (BH3). [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[medium]` `[patch]` VG1 prove split-parent span refusal at native catalogue load. [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[medium]` `[patch]` VG2 distinguish declared colour on a non-mesh in native catalogue admission. [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[high]` `[patch]` VG3 prove physical slots cannot write the same resolved node (BH2). [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[high]` `[patch]` FO1 replace synthetic Visual creation with an authored artwork root while preserving both affected parts' existing direct child routes and projection behavior. [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[high]` `[patch]` FO2 preserve mixed-writer diagnostics ahead of new parameter-only overlap errors, after committed-only errors. [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[high]` `[patch]` EFE1 use actual two-wheel artwork to distinguish unique and aliased child-body slots (BH2). [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)
  - `[high]` `[patch]` EFE2 prove accepted current overrides and typed pre-commit refusal of bad projected overrides, retaining the prior revision and artwork (BH1/EC1). [E26](run-logs/spec-s6c-presentation-route-tables.md#e26-affected-review-of-native-admission)

### 2026-11-29 — Review pass 4 after re-derivation

- verdicts: 20 findings — high 16, medium 3, low 0, false 1, maybe-false 0. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
- findings:
  - `[high]` `[patch]` BH1 surface the live typed pre-dispatch rejection through Workshop status. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` BH2 reject duplicate resolved native span outputs. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` EC1 a live InvalidConstruction rejection must reach the existing applicable UI branch. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` EC2 reject top-level physical targets that bypass the required Node3D parent frame. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` EC3 refuse body array hierarchy where a later owned parent pose displaces a child already written. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` EC4 enforce a shared spatial parent and compatible frame for the span endpoints. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` EC5 claim each resolved span output once. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` EC6 reject a declared transform writer on a resolved span output. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` EC7 dispose private staged packed scenes if later catalogue admission fails. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` VG1 surface rejection in the native editor (BH1). [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` VG2 a refused edit cannot evict an existing Undo entry at capacity. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` VG3 close duplicate span outputs with a negative registry case (BH2). [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[medium]` `[patch]` VG4 exercise the actual native editor rejection and controlled retry. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[medium]` `[patch]` VG5 test missing authored Visual through packed-scene catalogue admission. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[medium]` `[patch]` VG6 exercise invalid later override after an earlier valid instance in one construction. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` FO1 authored empty Visual nodes still select synthetic placement bounds; owner decision on forward-only authored projection input is open. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` FO2 make the typed local refusal visible (BH1). [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[false]` `[reject]` FO3 the public undefined mapping projection is the published explicit facet from E13, with strict typed admitted route lookup. No invalid track installs. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` EFE1 unify native transform ownership across committed spans and competing writers. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)
  - `[high]` `[patch]` EFE2 exercise typed editor refusal, preserved installed revision, native art and Undo, then valid retry. [E29](run-logs/spec-s6c-presentation-route-tables.md#e29-affected-review-and-projection-decision)

### 2026-11-29 — Review pass 1 after projection re-derivation

- verdicts: 15 findings — high 11, medium 3, low 0, false 1, maybe-false 0. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
- findings:
  - `[high]` `[patch]` BH1 admit only writers that cannot overwrite the root's committed transform or hide the stream supplying their own visibility. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[high]` `[patch]` BH2 a time-varying declared transform on the span source is applied after span reads and can leave an old endpoint. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[false]` `[reject]` BH3 the published undefined Output facet is explicitly protected by owner decision and cannot install a route. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[high]` `[patch]` EC1 span sources cannot consume another span output, including two-order cycles. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[high]` `[patch]` EC2 span output transforms cannot move an already posed descendant body. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[high]` `[patch]` EC3 declared transforms cannot overwrite a pose-owned artwork target. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[high]` `[patch]` EC4 prune native CollisionPolygon3D branches from authored render geometry alongside the established collider guard. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[medium]` `[patch]` VG1 prove a declared local translation competes with the span output in addition to scale or rotation. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[medium]` `[patch]` VG2 prove the later-slot physical ancestor check through an intermediate spatial node. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[medium]` `[patch]` VG3 distinguish visible artwork driven gizmo size apart from both no-art minimums. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[high]` `[patch]` VG4 refuse span ancestors of committed pose targets, with independent native restore control. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[high]` `[patch]` FO1 remove overlap between pose ownership and declared transform writes using resolved native identity. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[high]` `[patch]` EFE1 prove exact and aliased pose/declared collision refusal with non-transform or separate-target controls. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[high]` `[patch]` EFE2 prove conflicting spans refuse in both declaration orders while current authored span operates. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)
  - `[high]` `[patch]` EFE3 return the label to BUILD MODE after a live refusal while preserving its visible reason. [E35](run-logs/spec-s6c-presentation-route-tables.md#e35-native-write-order-and-editor-completion-review)

### 2026-11-29 — Review pass 2 after projection re-derivation

- verdicts: 15 findings — high 10, medium 5, low 0, false 0, maybe-false 0. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
- findings:
  - `[high]` `[patch]` BH1 update dependent span geometry while a live sizing drag moves its authored input. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[medium]` `[patch]` BH2 assert visible completion status and edit availability instead of relying on the hidden state label. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[medium]` `[patch]` BH3 add a disjoint two-span positive case so rejection does not imply a one-span limit. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[medium]` `[patch]` BH4 tie the radius assertion to local screen-space interaction units. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[high]` `[patch]` EC1 reject a root parameter visibility writer when it conflicts with authoring visibility and picking. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[high]` `[patch]` EC2 refresh span output when the native resize projects its moving endpoint. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[high]` `[patch]` EC3 a coincident admitted endpoint must not leave the previous positive-length span drawn. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[medium]` `[patch]` VG1 prove no declared transform can write a top-level parent that contributes to a posed child. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[high]` `[patch]` VG2 observe parameter span projection during actual resize and cancellation. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[medium]` `[patch]` VG3 prove visible typed rejection and edit readiness and supplement internal label checks only where intended. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[high]` `[patch]` FO1 use one selected native span calculation through preview and restore. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[high]` `[patch]` FO2 preserve Undo at capacity on canceled or refused gizmo gestures. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[high]` `[patch]` EFE1 refuse a singular resolved ancestor frame before admitting a body whose parent frame must be inverted. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[high]` `[patch]` EFE2 exercise actual live resize, dependent span midpoint and restoration on cancellation. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)
  - `[high]` `[patch]` EFE3 an applicable Construct fault must remain stopped with truthful phase and status. [E38](run-logs/spec-s6c-presentation-route-tables.md#e38-preview-settlement-and-resolved-frame-review)

### 2026-11-29 — Review pass 3 after projection re-derivation

- verdicts: 20 findings — high 16, medium 4, low 0, false 0, maybe-false 0. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
- findings:
  - `[high]` `[patch]` BH1 preserve live typed Construct failure through puzzle selection. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` BH2 skip unchanged gestures before dispatch and history. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[medium]` `[patch]` BH3 prove the intended rotation axis as well as its magnitude. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[medium]` `[patch]` BH4 give span comparisons a quantity-specific functional rationale. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` EC1 restore the prior picker without resetting stopped state. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` EC2 keep the stopped reason on Escape. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` EC3 refresh and disable layer controls on fault. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` EC4 identify irrecoverable identity exhaustion without directing Reset. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` EC5 no-op gestures cannot consume a revision. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` EC6 refuse unrepresentable span midpoint or scale before writes. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[medium]` `[patch]` VG1 prove singular inherited pose-frame rejection. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` VG2 observe typed fault through real level selection. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` FO1 validate one representable native span projection before update. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` FO2 restore canonical art on slide and lift cancellation. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` FO3 fix eager capped Undo in placement, deletion, connection and atmosphere, pending scope decision. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` FO4 remove grid-only pending ghost pose, pending scope decision. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` FO5 remove invented horizontal source for unresolved ring samples, pending scope decision. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` EFE1 keep genuine stopped controls and fault status through Construct settlement. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[high]` `[patch]` EFE2 unrepresentable span output must leave live dimensions and endpoint intact. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)
  - `[medium]` `[patch]` EFE3 prove composed nonfinite parent frame refusal. [E41](run-logs/spec-s6c-presentation-route-tables.md#e41-affected-review-and-editor-scope-decision)

### 2026-11-29 — Review pass 4 after projection re-derivation

- verdicts: 19 findings — high 14, medium 4, low 0, false 1, maybe-false 0. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
- findings:
  - `[high]` `[patch]` BH1 preflight the installed slider/hinge pose before evaluating its span. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[false]` `[reject]` BH2 an orthographic tip without an observable signed rotation must hold until a real projection is available, as authorized in E42. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` BH3 Save and Load must preserve the visible exhausted-session recovery instruction. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` BH4 an exhausted Reset must mark the authority unrecoverable and update the controls. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` EC1 evaluate initial installed joint offset at native preflight. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` EC2 scratch endpoint uses the same authored Euler order as the actual native writer. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` EC3 clear invalidated previous selection before accepted puzzle refresh. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` EC4 Run cancels unfinished lift/slide preview rather than retaining or submitting it. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` EC5 preserve reload instructions across blocked actions. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[medium]` `[patch]` EC6 exercise actual authoritative exhaustion and visible controls in the fixture. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` FO1 project the installed native pose and exact Euler frame in admission and publication. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` FO2 stage the same initial joint law used by native restoration before Construct. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` FO3 deliver local revision exhaustion through the live typed refusal path. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[medium]` `[patch]` VG1 prove actual span override refusal before worker admission. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` VG2 disable level and layer controls while edit admission or Run is pending. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[medium]` `[patch]` VG3 assert the visible Reset control after exhausted authority. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[medium]` `[patch]` VG4 prove an unmoved tube lift release does not dock or dispatch. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` VG5 hide the snap marker when release would treat a returned drag as unchanged. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)
  - `[high]` `[patch]` EFE1 preflight and live installation share exact post-joint child pose and dependent span, retaining all installed state on refusal. [E46](run-logs/spec-s6c-presentation-route-tables.md#e46-exact-installed-span-and-editor-admission-review)

### 2026-11-29 — Review pass 5 after projection re-derivation

- verdicts: 22 findings — high 16, medium 6, low 0, false 0, maybe-false 0. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
- findings:
  - `[medium]` `[patch]` VG1 observe actual pending Reset editing controls. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[medium]` `[patch]` VG2 prove signed hinge geometry independently. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[medium]` `[patch]` VG3 show actual moved-lift snap feedback. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` VG4 consume canonical Rejected exhausted authority for Run/playback. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[medium]` `[patch]` VG5 replace the private-setter test seam with actual typed input or established boundary test. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` FO1 remove nominal no-joint Ready and per-slot installation duplicate laws. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` FO2 project and publish the identical local endpoint transform with authored Euler state. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` FO3 recognize all canonical terminal authority receipts through the existing transition rule. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` EFE1 stage the actual compiled hinge child frame including displaced pivots, not rotation in place. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` EFE2 preserve autonomous terminal typed identity exhaustion and disable unavailable Reset. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[medium]` `[patch]` EFE3 observe Run cancellation before request or under held completion. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` EC1 recognize rejected authority exhaustion. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` EC2 recognize autonomous authority exhaustion. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` EC3 playback must not erase reload recovery. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` EC4 refresh edit availability while Save and Load are pending. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` EC5 consume physical joint descriptor frames in native rest staging. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` BH1 handle Rejected exhaustion entering Faulted. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` BH2 block or leave status alone for playback in terminal exhausted state. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` BH3 use actual committed initial pose rather than the native packed-only offset estimate. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` BH4 ordinary native Ready uses the admitted default joint state. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[high]` `[patch]` BH5 return pointer to its origin without quantizing an untouched off-grid part and clear the marker. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)
  - `[medium]` `[patch]` BH6 test local maximum revision through a defined interface without reflection. [E49](run-logs/spec-s6c-presentation-route-tables.md#e49-reassessment-of-native-pose-and-authority-ownership)

### 2026-11-29 — Shared initial-pose review pass 1

- verdicts: 19 findings — high 12, medium 6, low 0, false 1, maybe-false 0. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
- findings:
  - `[medium]` `[patch]` VG1 exercise the local revision ceiling through actual edit admission or a defined typed caller. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[medium]` `[patch]` VG2 prove the production pre-send native refusal leaves command identity and transport reusable. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[medium]` `[patch]` VG3 observe atomic current-frame span and pose refusal on an invalid later span. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[medium]` `[patch]` VG4 exercise prospective nested physical parent motion. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[medium]` `[patch]` VG5 apply a second Euler endpoint edit through the same supported native writer. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` VG6 a late completion after scene free must release its detached candidates without inspecting freed incumbents. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` FO1 reuse the actual installed Initialize physics declaration without recompiling. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` FO2 remove the old test-only span refresh entry and exercise current production stage. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` FO3 share Construct-only native callback eligibility across browser and native harness. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` EC1 clean up only still-owned detached nodes after a late or retired Construct. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` EC2 preserve precise authored Euler state across staged publication. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` EC3 include native scale disabling in prospective local frame conversion. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` EC4 native harness must refuse callback on commands outside Construct. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[medium]` `[patch]` EC5 complete exercise of local revision ceiling and rollback. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` EFE1 do not discard the staged Euler component representation after publication. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` EFE2 typed canonical child-position refusal must occur before authority dispatch while retaining Build. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[false]` `[reject]` BH1 first actual unoffset committed frame is the published pose interface in E50 and E51, including Building; authored offsets are preview and applicable Reset state. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` BH2 preserve next typed parameter projection after an earlier Euler edit. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)
  - `[high]` `[patch]` BH3 free only detached candidates if their incumbent Workshop is already gone. [E57](run-logs/spec-s6c-presentation-route-tables.md#e57-canonical-pose-affected-triage)

### 2026-11-29 — Shared initial-pose review pass 2

- verdicts: 12 findings — high 5, medium 7, low 0, false 0, maybe-false 0. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
- findings:
  - `[medium]` `[patch]` VG1 prove Browser ConfigureCadence cannot invoke Construct staging. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
  - `[medium]` `[patch]` VG2 verify cleanup after a later native stage refusal. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
  - `[medium]` `[patch]` VG3 prove installed Euler coordinates and authored Reset stable across repeated edits. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
  - `[medium]` `[patch]` VG4 observe native detached lifetime without pinning the delegate target type. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
  - `[high]` `[patch]` EC1 use effective scale-disabled native frames for span endpoints. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
  - `[high]` `[patch]` EC2 transfer ownership only after AddChild successfully attaches. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
  - `[high]` `[patch]` EC3 apply the same typed missing-Construct-data refusal before Browser and native candidate registration. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
  - `[medium]` `[patch]` EC4 replace callback implementation type assertion with a native lifetime observation. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
  - `[high]` `[patch]` BH1 derive span geometry from the effective scale-disabled endpoint. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
  - `[medium]` `[patch]` BH2 use the justified local scale quantity tolerance rather than a tighter incidental delta. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
  - `[medium]` `[patch]` BH3 cover the inclusive exact 64 m compiled child boundary. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)
  - `[high]` `[patch]` EFE1 a typed pre-dispatch refusal preserves already displayed unoffset committed artwork as well as authority and history. [E60](run-logs/spec-s6c-presentation-route-tables.md#e60-committed-art-preservation-and-native-staging-review)

### 2026-11-29 — Shared initial-pose review pass 3

- verdicts: 14 findings — high 10, medium 4, low 0, false 0, maybe-false 0. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
- findings:
  - `[medium]` `[patch]` VG1 prove detached native installation with a genuinely scaled parent. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[medium]` `[patch]` VG2 exercise Escape during a motionless lift. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[medium]` `[patch]` VG3 observe existing committed art when submission throws. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[high]` `[patch]` VG4 a refused Delete must restore the active drag before deselection. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[high]` `[patch]` VG5 a later parent ScaleY writer can conflict with the effective span anchor. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[high]` `[patch]` EC1 Undo or Delete cannot strand dragged artwork after refusal. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[high]` `[patch]` EC2 gesture rollback must retain actual unoffset committed child art. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[high]` `[patch]` EC3 require exact span-ancestor staging when declared animation writes later. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[high]` `[patch]` EC4 refuse span output owning an effective frame read by another span. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[high]` `[patch]` EFE1 cancel the actual selected preview before a held Undo can discard its owner. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[high]` `[patch]` EFE2 protect the scale-disabled endpoint from late common parent writers. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[high]` `[patch]` BH1 Delete and Undo preserve the prior displayed pose after declining a concurrent edit. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[high]` `[patch]` BH2 effective span anchors cannot sample ancestors written later. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)
  - `[medium]` `[patch]` BH3 prove detached native root lifetime directly rather than tracking exact shared mesh reference deltas. [E63](run-logs/spec-s6c-presentation-route-tables.md#e63-gesture-ownership-and-effective-span-review)

### 2026-11-29 — Shared initial-pose review pass 4

- verdicts: 8 findings — high 3, medium 5, low 0, false 0, maybe-false 0. [E66](run-logs/spec-s6c-presentation-route-tables.md#e66-gesture-release-and-span-basis-triage)
- findings:
  - `[medium]` `[patch]` VG1 prove Escape with a displaced selected preview retaining already displayed child and span. [E66](run-logs/spec-s6c-presentation-route-tables.md#e66-gesture-release-and-span-basis-triage)
  - `[medium]` `[patch]` VG2 exercise Escape in gizmo move and rotation. [E66](run-logs/spec-s6c-presentation-route-tables.md#e66-gesture-release-and-span-basis-triage)
  - `[medium]` `[patch]` VG3 cover a rotating contributing span ancestor and a top-level contributing frame. [E66](run-logs/spec-s6c-presentation-route-tables.md#e66-gesture-release-and-span-basis-triage)
  - `[medium]` `[patch]` VG4 remove redundant exact midpoint comparison. [E66](run-logs/spec-s6c-presentation-route-tables.md#e66-gesture-release-and-span-basis-triage)
  - `[high]` `[patch]` FO1 ordinary dirty release and proposal failure must restore the same exact owned entry state as cancellation, without whole-world authored Reset. [E66](run-logs/spec-s6c-presentation-route-tables.md#e66-gesture-release-and-span-basis-triage)
  - `[high]` `[patch]` EC1 effective span basis projection must not invert an unused large common-frame origin. [E66](run-logs/spec-s6c-presentation-route-tables.md#e66-gesture-release-and-span-basis-triage)
  - `[high]` `[patch]` BH1 keyboard Undo or Delete must settle an active gizmo edit rather than silently let its release commit. [E66](run-logs/spec-s6c-presentation-route-tables.md#e66-gesture-release-and-span-basis-triage)
  - `[medium]` `[patch]` BH2 assert only meaningful quantity-specific retained span geometry. [E66](run-logs/spec-s6c-presentation-route-tables.md#e66-gesture-release-and-span-basis-triage)

### 2026-11-29 — Shared initial-pose review pass 5

- verdicts: 14 findings — high 8, medium 6, low 0, false 0, maybe-false 0. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
- findings:
  - `[medium]` `[patch]` VG1 observe snapped rotation after actual release and Undo. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[medium]` `[patch]` VG2 observe installed offset artwork throughout a held gizmo release. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[medium]` `[patch]` VG3 exercise native Meta+Z and Backspace interruptions. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[high]` `[patch]` VG4 settle active pointer gesture before Page Up or Page Down captures a separate edit. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[high]` `[patch]` EFE1 cancel the active owning gesture before testing empty Undo history. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[high]` `[patch]` EFE2 restore exact collapsed dependent span orientation after a resize preview ends. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[high]` `[patch]` FO1 Undo with empty history must use the same cancellation rule. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[high]` `[patch]` FO2 a standalone depth edit must start from the prior unpreviewed pose. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[high]` `[patch]` EC1 separate depth input cannot publish active slide or lift art. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[high]` `[patch]` EC2 a refused resize cannot retain preview-derived transverse axes at coincidence. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[medium]` `[patch]` EC3 prevent held fixture cleanup from masking a missing command assertion. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[high]` `[patch]` BH1 cancel the still-active gesture before depth change and later Escape. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[medium]` `[patch]` BH2 use a quantity-appropriate meaningful displacement comparison. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)
  - `[medium]` `[patch]` BH3 prove incumbent dimensions and art during held resize refusal. [E69](run-logs/spec-s6c-presentation-route-tables.md#e69-gesture-exclusivity-and-collapsed-span-triage)

### 2026-11-29 — Shared initial-pose review pass 6

- Forward-Only `ctx_69b4b56e1049/msg_fbeacde1dccf`. [E72](run-logs/spec-s6c-presentation-route-tables.md#e72-native-preview-restoration-triage)
  - `[high]` `[patch]` FO1 give depth keys the existing arbitration path during an active gizmo.
- Element-Free `ctx_069a8a9b5a36/msg_51bf9982c09c`. [E72](run-logs/spec-s6c-presentation-route-tables.md#e72-native-preview-restoration-triage)
  - `[high]` `[patch]` EFE1 a newer committed frame must own dependent native endpoints after resize exits.
  - `[medium]` `[patch]` EFE2 exercise exact collapsed transverse axes through Undo and relevant independent input.
- Edge Case `ctx_8a3487cb90c3/msg_29117f0081b8`. [E72](run-logs/spec-s6c-presentation-route-tables.md#e72-native-preview-restoration-triage)
  - `[high]` `[patch]` EC1 same interleaved frame defect as EFE1.
  - `[high]` `[patch]` EC2 stale resize capture must not overwrite admitted reused-node Load.
- Verification Gap `ctx_faf7ed75ca21/msg_399f6856da10`. [E72](run-logs/spec-s6c-presentation-route-tables.md#e72-native-preview-restoration-triage)
  - `[high]` `[patch]` VG1 fixed live geometry after interleaved terminal presentation, same EFE1.
  - `[medium]` `[patch]` VG2 exercise each applicable standalone button while another preview is active.
- Blind Hunter `ctx_559d49566548/msg_263e4370ad69`. [E72](run-logs/spec-s6c-presentation-route-tables.md#e72-native-preview-restoration-triage)
  - `[high]` `[patch]` BH1 same stale span overwrite after real committed Construct frame as EFE1.
  - `[medium]` `[patch]` BH2 same button proof gap as VG2.
  - `[medium]` `[patch]` BH3 prove Reset of a physically displaced span through its native ownership boundary.

### 2026-11-29 — Shared initial-pose review pass 7

- Element-Free `ctx_982629d85907/msg_7b77c8514456`. [E75](run-logs/spec-s6c-presentation-route-tables.md#e75-common-construct-preview-boundary-triage)
  - `[high]` `[patch]` EFE1 prevent a stale resize restoring parameters after an accepted Construct through the actual parameter control.
- Forward-Only `ctx_fad0406b6cf8/msg_1c88eaa2c0ef`. [E75](run-logs/spec-s6c-presentation-route-tables.md#e75-common-construct-preview-boundary-triage)
  - `[high]` `[patch]` FO1 same EFE1 at the existing common authority entry.
- Verification Gap `ctx_dd45ebc9efb2/msg_deec0ba382b5`. [E75](run-logs/spec-s6c-presentation-route-tables.md#e75-common-construct-preview-boundary-triage)
  - `[medium]` `[patch]` VG1 prove inactive preview and preserved incumbent state while storage holds or returns empty.
  - `[medium]` `[patch]` VG2 exercise the actual depth shortcut from active resize.
  - `[medium]` `[patch]` VG3 prove initially collapsed span reopens and keeps the current selected geometry through settlement.
  - `[medium]` `[patch]` VG4 use the quantity-appropriate axis direction tolerance.
- Edge Case `ctx_c6f51a638c9f/msg_490677961d0a`. [E75](run-logs/spec-s6c-presentation-route-tables.md#e75-common-construct-preview-boundary-triage)
  - `[medium]` `[patch]` EC1 await scene-level accepted edit and Undo settlement directly.
  - `[medium]` `[patch]` EC2 same quantity-appropriate tolerance as VG4.
- Blind Hunter `ctx_35654d3987c0/msg_7266a3d9754c`. [E75](run-logs/spec-s6c-presentation-route-tables.md#e75-common-construct-preview-boundary-triage)
  - `[medium]` `[patch]` BH1 verify accepted resize's native mesh and span in addition to dimensions.
  - `[medium]` `[patch]` BH2 prove reused Load with actual worker authority and selected terminal geometry.
  - `[medium]` `[patch]` BH3 same orientation tolerance as VG4.

### 2026-11-29 — Shared initial-pose review pass 8

- Element-Free `ctx_ea5e4cac9c53/msg_59bdd4c5b62c` Scoped Pass. [E78](run-logs/spec-s6c-presentation-route-tables.md#e78-construct-settlement-proof-triage)
- Forward-Only `ctx_462f347b5d3a/msg_fed793202508` Pass on the production path. [E78](run-logs/spec-s6c-presentation-route-tables.md#e78-construct-settlement-proof-triage)
  - `[medium]` `[patch]` FO1 establish actual worker installation of the accepted Wall collider.
- Verification Gap `ctx_9046d5fdd1f3/msg_009d4009b848`. [E78](run-logs/spec-s6c-presentation-route-tables.md#e78-construct-settlement-proof-triage)
  - `[medium]` `[patch]` VG1 exercise Apply and a collapsing physical span to independently pin pre-staging settlement.
- Edge Case `ctx_6e8cfc3525d2/msg_54a351ac6a11`. [E78](run-logs/spec-s6c-presentation-route-tables.md#e78-construct-settlement-proof-triage)
  - `[medium]` `[patch]` EC1 observe escaped asynchronous handler errors through the actual dispatch.
  - `[medium]` `[patch]` EC2 clean up an armed but undelivered test acknowledgement hold.
- Blind Hunter `ctx_699d8d4503f9/msg_eff978500c2e`. [E78](run-logs/spec-s6c-presentation-route-tables.md#e78-construct-settlement-proof-triage)
  - `[medium]` `[patch]` BH1 same actual worker collider proof as FO1.
  - `[medium]` `[patch]` BH2 same asynchronous observation as EC1.
  - `[medium]` `[patch]` BH3 demonstrate visible signed reopened span and use a functional tolerance for restored transverse orientation.

### 2026-11-29 — Shared initial-pose review pass 9

- Forward-Only `ctx_49d14c5b11a7/msg_a46e7d4560f3` Scoped Pass. [E81](run-logs/spec-s6c-presentation-route-tables.md#e81-proof-cleanup-and-art-oracle-triage)
- Element-Free `ctx_c201b6b0e5de/msg_588fe0777685`. [E81](run-logs/spec-s6c-presentation-route-tables.md#e81-proof-cleanup-and-art-oracle-triage)
  - `[high]` `[patch]` EFE1 bound stalled editor and cleanup to let native testing report the true failure.
- Edge Case `ctx_852e5d304668/msg_d318ab18ed43`. [E81](run-logs/spec-s6c-presentation-route-tables.md#e81-proof-cleanup-and-art-oracle-triage)
  - `[high]` `[patch]` EC1 same unbounded cleanup as EFE1.
  - `[medium]` `[patch]` EC2 ground rendered bounds in authored visible clearance.
- Verification Gap `ctx_b78063c94cec/msg_a52d39afee72`. [E81](run-logs/spec-s6c-presentation-route-tables.md#e81-proof-cleanup-and-art-oracle-triage)
  - `[high]` `[patch]` VG1 same unbounded cleanup as EFE1.
  - `[medium]` `[patch]` VG2 assert the first Undo through actual coil and marker projection.
  - `[medium]` `[patch]` VG3 same geometry tolerance as EC2.
- Blind Hunter `ctx_7ca7189b7068/msg_9bf672d46c61`. [E81](run-logs/spec-s6c-presentation-route-tables.md#e81-proof-cleanup-and-art-oracle-triage)
  - `[high]` `[patch]` BH1 same unbounded cleanup as EFE1.
  - `[medium]` `[patch]` BH2 use distinctive incumbent and assert accepted collapse and first Undo art.
  - `[medium]` `[patch]` BH3 same visible geometry tolerance as EC2.

### 2026-11-29 — Shared initial-pose review pass 10

- Forward-Only `ctx_b77d87a126b5/msg_c19a0bd4d736` Scoped Pass. [E84](run-logs/spec-s6c-presentation-route-tables.md#e84-test-settlement-and-coil-proof-triage)
- Element-Free `ctx_eadff14fdf59/msg_d92e20b7a3c5`. [E84](run-logs/spec-s6c-presentation-route-tables.md#e84-test-settlement-and-coil-proof-triage)
  - `[medium]` `[patch]` EFE1 remove incidental preview width while retaining the visible proof.
- Verification Gap `ctx_9c92945bee2c/msg_39bc9bc8360d`. [E84](run-logs/spec-s6c-presentation-route-tables.md#e84-test-settlement-and-coil-proof-triage)
  - `[medium]` `[patch]` VG1 prove both transverse axes after the second Undo.
- Edge Case `ctx_659032a8d695/msg_082917457978`. [E84](run-logs/spec-s6c-presentation-route-tables.md#e84-test-settlement-and-coil-proof-triage)
  - `[medium]` `[patch]` EC1 retain the settlement task after synchronous signal failure.
  - `[medium]` `[patch]` EC2 use bounded cleanup when test cancellation has already fired.
- Blind Hunter `ctx_d05bab6840a2/msg_a3d08d87bbd0`. [E84](run-logs/spec-s6c-presentation-route-tables.md#e84-test-settlement-and-coil-proof-triage)
  - `[medium]` `[patch]` BH1 verify independent reopened orientation before capturing axes for Undo.

### 2026-11-29 — Shared initial-pose review pass 11

- Element-Free `ctx_a09c338215c7/msg_81234e9f35a1` and Forward-Only `ctx_d40a4dac04de/msg_6fd6197d04fd` Scoped Pass. [E87](run-logs/spec-s6c-presentation-route-tables.md#e87-signed-resize-and-early-editor-fault-triage)
- Verification Gap `ctx_f41da30ebbe5/msg_5f403719cb3c`. [E87](run-logs/spec-s6c-presentation-route-tables.md#e87-signed-resize-and-early-editor-fault-triage)
  - `[medium]` `[patch]` VG1 cover an exception after starting the actual held handler and before cleanup settles it.
- Edge Case `ctx_af363eee45c5/msg_05bac29617de`. [E87](run-logs/spec-s6c-presentation-route-tables.md#e87-signed-resize-and-early-editor-fault-triage)
  - `[medium]` `[patch]` EC1 assert independently that inward drag reduces the preview stroke.
- Blind Hunter `ctx_204131b934c9/msg_551904732cc4`. [E87](run-logs/spec-s6c-presentation-route-tables.md#e87-signed-resize-and-early-editor-fault-triage)
  - `[medium]` `[patch]` BH1 signed resize, same EC1.
  - `[medium]` `[patch]` BH2 surface real handler failure or early settlement before terminal ingress.

### 2026-11-29 — Shared initial-pose review pass 12

- Element-Free `ctx_31534025c9b5/msg_abd2c3776e67` and Forward-Only `ctx_6f94ec75a2c1/msg_b9eda74705b5` Scoped Pass. [E90](run-logs/spec-s6c-presentation-route-tables.md#e90-held-editor-diagnostic-triage)
- Verification Gap `ctx_dc4916cd2c6b/msg_7b6678f62cbc`. [E90](run-logs/spec-s6c-presentation-route-tables.md#e90-held-editor-diagnostic-triage)
  - `[medium]` `[patch]` VG1 exercise deliberate no-op Apply and distinguish early normal return from timeout.
- Edge Case `ctx_12d2f5a77017/msg_84a58959f67e`. [E90](run-logs/spec-s6c-presentation-route-tables.md#e90-held-editor-diagnostic-triage)
  - `[medium]` `[patch]` EC1 prevent the controlled invocation error masking held-state verification failure.
  - `[medium]` `[patch]` EC2 distinguish already observed ingress when the handler unexpectedly completes.
- Blind Hunter `ctx_536725b3e779/msg_3d4e17bb9aa9`. [E90](run-logs/spec-s6c-presentation-route-tables.md#e90-held-editor-diagnostic-triage)
  - `[medium]` `[patch]` BH1 same held-state failure masking as EC1.

### 2026-11-29 — Shared initial-pose review pass 13

- Verification Gap `ctx_57cc58cd2027/msg_a14b6327cf0a`. [E93](run-logs/spec-s6c-presentation-route-tables.md#e93-combined-failure-proof-triage)
  - `[medium]` `[patch]` VG1 exercise simultaneous held-check and injected invocation failures.
- Edge Case `ctx_d80b90bd948b/msg_b8fb18220b43`. [E93](run-logs/spec-s6c-presentation-route-tables.md#e93-combined-failure-proof-triage)
  - `[medium]` `[patch]` EC1 exercise simultaneous missing ingress and injected invocation error.
- Blind Hunter `ctx_1ead4d3a3381/msg_8da4baaf3c84`. [E93](run-logs/spec-s6c-presentation-route-tables.md#e93-combined-failure-proof-triage)
  - `[medium]` `[patch]` BH1 distinguish an actual no-op preserving preview from rejection or cancellation.
  - `[medium]` `[patch]` BH2 same combined held check and injected invocation proof as VG1.

### 2026-11-29 — Shared initial-pose review pass 14

- Verification Gap `ctx_e0fee2dbced6/msg_48f3b21d9419`. [E96](run-logs/spec-s6c-presentation-route-tables.md#e96-no-op-release-and-settlement-triage)
  - `[medium]` `[patch]` VG1 release a real preview after no-op Apply and verify the worker and Undo.
- Blind Hunter `ctx_4f5d76160dbf/msg_c2bc500053ac`. [E96](run-logs/spec-s6c-presentation-route-tables.md#e96-no-op-release-and-settlement-triage)
  - `[medium]` `[patch]` BH1 independently prove valid no-op Apply returns the form to Configure.
  - `[medium]` `[patch]` BH2 discriminate native fixture settlement before primary exception exposure.
- Edge Case `ctx_15c272c50de2/msg_fa5dba0f5fe4`. [E96](run-logs/spec-s6c-presentation-route-tables.md#e96-no-op-release-and-settlement-triage)
  - `[medium]` `[patch]` EC1 observe real handler start in no-op with injected failure.
  - `[medium]` `[patch]` EC2 check drag is inactive immediately after Escape.

### 2026-11-29 — Shared initial-pose review pass 15

- Verification Gap `ctx_1303dc64ba72/msg_7f3bcf102dd6`. [E99](run-logs/spec-s6c-presentation-route-tables.md#e99-visible-wall-and-held-callback-triage)
  - `[medium]` `[patch]` VG1 prove Configure is enabled during the live resize.
  - `[medium]` `[patch]` VG2 compare observable art instead of exact child matrices.
- Blind Hunter `ctx_313090d9524b/msg_680da8958074`. [E99](run-logs/spec-s6c-presentation-route-tables.md#e99-visible-wall-and-held-callback-triage)
  - `[medium]` `[patch]` BH1 native world bounds expose changes hidden by the child matrix, same VG2.
  - `[medium]` `[patch]` BH2 same enabled Configure as VG1.
- Edge Case `ctx_eb19919bd54e/msg_fdc200c61c72`. [E99](run-logs/spec-s6c-presentation-route-tables.md#e99-visible-wall-and-held-callback-triage)
  - `[medium]` `[patch]` EC1 make the retirement ordering proof independent of incidental scheduler sampling.
  - `[medium]` `[patch]` EC2 close the actual native editor before test retirement.
  - `[medium]` `[patch]` EC3 same VG1 and VG2 visible editor requirements.

### 2026-11-29 — Shared initial-pose review pass 16

- Verification Gap `ctx_68062d8e5362/msg_596adf8bf110`. [E104](run-logs/spec-s6c-presentation-route-tables.md#e104-wall-facing-and-settlement-triage)
  - `[medium]` `[patch]` VG1 prove signed facing across the width-only edit.
- Edge Case `ctx_1331143190de/msg_3f7683e581de`. [E104](run-logs/spec-s6c-presentation-route-tables.md#e104-wall-facing-and-settlement-triage)
  - `[medium]` `[reject]` EC1 the bounded retirement result is captured before exception exposure; E97's removed extra gate measured scheduling.
  - `[medium]` `[patch]` EC2 prove signed axis as VG1.
- Blind Hunter `ctx_8781e47ff11e/msg_df573a70e499`. [E104](run-logs/spec-s6c-presentation-route-tables.md#e104-wall-facing-and-settlement-triage)
  - `[medium]` `[patch]` BH1 distinguish actual preview width from both candidates by visible clearance.
  - `[medium]` `[patch]` BH2 prove signed canonical orientation as VG1.

### 2026-11-29 — Shared initial-pose review pass 17

- Edge `ctx_f9c572e9cb1f/msg_42e5a4f06c6e` has no findings. [E107](run-logs/spec-s6c-presentation-route-tables.md#e107-rotated-wall-and-drawn-handle-triage)
- Verification Gap `ctx_114dbdb20fd2/msg_d65e33e32eda`. [E107](run-logs/spec-s6c-presentation-route-tables.md#e107-rotated-wall-and-drawn-handle-triage)
  - `[medium]` `[patch]` VG1 observe the actual visible resize square at its signed pickable location.
- Blind Hunter `ctx_ad84a9543adb/msg_afe4e90a23bd`. [E107](run-logs/spec-s6c-presentation-route-tables.md#e107-rotated-wall-and-drawn-handle-triage)
  - `[medium]` `[patch]` BH1 use a genuinely rotated canonical Wall.
  - `[medium]` `[patch]` BH2 remove the visually irrelevant signed axes of its symmetric child mesh.
  - `[medium]` `[patch]` BH3 same drawn handle proof as VG1.

### 2026-11-29 — Shared initial-pose review pass 18

- Verification Gap `ctx_173549571d61/msg_537c73196636`. [E110](run-logs/spec-s6c-presentation-route-tables.md#e110-rotated-wall-projection-triage)
  - `[medium]` `[patch]` VG1 independently expect the local-axis width change under the existing rendered face clearance.
- Blind Hunter `ctx_87accee7ccf3/msg_235ddb85c38a`. [E110](run-logs/spec-s6c-presentation-route-tables.md#e110-rotated-wall-projection-triage)
  - `[medium]` `[patch]` BH1 verify installed worker world box orientation and occupancy.
  - `[medium]` `[patch]` BH2 exercise the drawn square through native screen picking instead of three-dimensional child containment.

### 2026-11-29 — Shared initial-pose review pass 19

- Verification Gap `ctx_a79321eda137/msg_1d18cb86b55e`. [E113](run-logs/spec-s6c-presentation-route-tables.md#e113-wall-signed-face-and-native-frame-triage)
  - `[medium]` `[patch]` VG1 prove the drawn square is on the signed positive local width face.
- Blind Hunter `ctx_8f65b929add9/msg_568e66fc1448`. [E113](run-logs/spec-s6c-presentation-route-tables.md#e113-wall-signed-face-and-native-frame-triage)
  - `[medium]` `[reject]` BH1 the existing source is the actual native worker's installed scene.
  - `[medium]` `[patch]` BH2 execute native UI presentation before testing preserved visible mesh.
  - `[medium]` `[patch]` BH3 base handle alignment on native pickability, without exact silhouette containment.
  - `[medium]` `[patch]` BH4 use a quantity-specific functional width response margin.

### 2026-11-29 — Shared initial-pose review pass 20

- Verification Gap `ctx_1bd401a15d2a/msg_a0ebd87c8b5f`. [E116](run-logs/spec-s6c-presentation-route-tables.md#e116-resize-entry-and-drawn-axis-triage)
  - `[medium]` `[patch]` VG1 verify usable Resize mode before invoking its native action.
- Blind Hunter `ctx_845216049894/msg_8a6011778af0`. [E116](run-logs/spec-s6c-presentation-route-tables.md#e116-resize-entry-and-drawn-axis-triage)
  - `[medium]` `[patch]` BH1 distinguish a competing drawn square at the actual native click point.

### 2026-11-29 — Shared initial-pose review pass 21

- Verification Gap `ctx_33d4298c3026/msg_30ce7011dcfc` no findings. [E119](run-logs/spec-s6c-presentation-route-tables.md#e119-nearest-pick-and-live-apply-triage)
- Blind Hunter `ctx_0770b47b6713/msg_702c2909fdca`. [E119](run-logs/spec-s6c-presentation-route-tables.md#e119-nearest-pick-and-live-apply-triage)
  - `[medium]` `[patch]` BH1 preserve the actual nearest-handle rule while refusing an ambiguous drawn click point.
  - `[medium]` `[patch]` BH2 verify usable visible Apply during the active resize.

### 2026-11-29 — Shared initial-pose review pass 22

- Blind `ctx_a8da03e328c5/msg_9061db9a4611` six focused passes, zero fails or skips. [E122](run-logs/spec-s6c-presentation-route-tables.md#e122-fixture-review-closure-and-final-scope-input)
  - `[medium]` `[reject]` BH1 the test already dispatches the fractional drawn centre and immediately verifies the selected axis. Pixel rounding applies only to the separate rendered centre visibility check.

### 2026-11-29 — Final diff scope

- Informed scope `ctx_0aba66e849d7/msg_d61857848b1f` Fail. [E123](run-logs/spec-s6c-presentation-route-tables.md#e123-final-scope-native-key-simplification)
  - `[high]` `[patch]` FS1 remove native property identity routing while retaining typed sample and actual Godot writer semantics.

### 2026-11-29 — Native writer scope repair

- All five affected lenses passed without findings. [E126](run-logs/spec-s6c-presentation-route-tables.md#e126-native-writer-independent-pass)

### 2026-11-29 — Final diff scope repeated

- **Pass** on the final 62-path owned candidate, `ctx_a064a5a9b634/msg_34108dd66fde`. The duplicate identity table was removed, all accepted repairs stay necessary and actual integrated E9 is current. [E127](run-logs/spec-s6c-presentation-route-tables.md#e127-final-diff-scope-and-authoritative-round-handoff)

### 2026-11-29 — Authoritative round guard failures

- 8422/2/0 under the sole browser deferral. [E128](run-logs/spec-s6c-presentation-route-tables.md#e128-authoritative-round-guard-failure-triage)
  - `[high]` `[patch]` report the existing typed proposal refusal at the UI catch boundary and keep the proposal pure.
  - `[medium]` `[patch]` rephrase the three source comments flagged by the unchanged precision guard.

### 2026-11-29 — Placement refusal proof review

- Element-Free `ctx_5506fb6422ad/msg_e0279a60b0ca` and Forward-Only `ctx_85d84d80e961/msg_9d72cdad21a4` Scoped Pass. [E131](run-logs/spec-s6c-presentation-route-tables.md#e131-placement-refusal-proof-triage)
- Verification Gap `ctx_6e3cc5979a37/msg_68c5048fb6a4`. [E131](run-logs/spec-s6c-presentation-route-tables.md#e131-placement-refusal-proof-triage)
  - `[medium]` `[patch]` VG1 verify retained authored allocator through actual retry.
  - `[medium]` `[patch]` VG2 verify framework defect through the changed native placement boundary.
- Edge `ctx_97880b30bc90/msg_ab7c87a7962c` confirms VG1. Blind `ctx_ca7daaf8c8df/msg_a8689f51dbd6` confirms VG1 and VG2. [E131](run-logs/spec-s6c-presentation-route-tables.md#e131-placement-refusal-proof-triage)

### 2026-11-29 — Exact allocator evidence review

- Edge `ctx_5408aebd3b5a/msg_8eddefd6a870` no findings. [E134](run-logs/spec-s6c-presentation-route-tables.md#e134-exact-allocator-and-diagnostic-triage)
- Verification Gap `ctx_7f34f0aceaec/msg_71de7e0ff6e6`. [E134](run-logs/spec-s6c-presentation-route-tables.md#e134-exact-allocator-and-diagnostic-triage)
  - `[medium]` `[patch]` VG1 assert decoded NextBodyId so both decrement and increment fail.
- Blind `ctx_7ed56482fe49/msg_d9d37142a4f2`. [E134](run-logs/spec-s6c-presentation-route-tables.md#e134-exact-allocator-and-diagnostic-triage)
  - `[medium]` `[reject]` BH1 the actual modified PlaceAsync covers propagation; unchanged outer Click reporting retains prior proof.
  - `[medium]` `[patch]` BH2 assert allocator unchanged through the framework defect.
  - `[medium]` `[patch]` BH3 assert semantic diagnostic detail with exact typed metadata.

### 2026-11-29 — Existing Undo proof review

- Verification Gap `ctx_945b3741c53d/msg_118283d2eed3` no findings. [E137](run-logs/spec-s6c-presentation-route-tables.md#e137-existing-undo-proof-triage)
- Blind `ctx_c541d9268cfa/msg_9ebdc63d3fe9`. [E137](run-logs/spec-s6c-presentation-route-tables.md#e137-existing-undo-proof-triage)
  - `[medium]` `[patch]` BH1 verify a preexisting accepted Undo entry survives the changed refusal and fault tests.

### 2026-11-29 — Refusal artwork and usability proof

- Blind `ctx_7f3cc2765e56/msg_67c7385315d9`. [E140](run-logs/spec-s6c-presentation-route-tables.md#e140-refusal-artwork-and-usability-triage)
  - `[medium]` `[patch]` BH1 observe the actual visible installed child artwork.
  - `[medium]` `[patch]` BH2 observe usable picker before the Save refresh.

### 2026-11-29 — Guard proof closure

- Blind `ctx_f53fda396649/msg_406426f851ab`. [E143](run-logs/spec-s6c-presentation-route-tables.md#e143-guard-proof-closure-and-final-scope-input)
  - `[medium]` `[reject]` BH1 the local failure sends no authority change, the native cases prove actual incumbent child art, and separately current named native cases already prove the exact dynamic rocker and plate routes.

### 2026-11-29 — Final diff scope after guard repair

- **Pass**, `ctx_66b008433b9d/msg_f1f7a48b21e3` on exact 63-path scope and current E129/E141 evidence. [E144](run-logs/spec-s6c-presentation-route-tables.md#e144-revised-final-scope-and-native-round-handoff)

## Design Notes

1. **Behavior.** Typed route selection preserves published presentation and resolves the authorized A1–A6 cases.
2. **Primitive.** Driver, property, mapping and animation enum rows select existing laws.
3. **Declared inputs.** Packages specify typed references, source, values, curve and property independently.
4. **Execution.** Bundle validates and compile resolves exact handles. Animation reads committed observations and event deliveries, then produces typed samples.
5. **Ownership.** Simulation owns observations; Animation owns samples; a single native writer applies each property component. Atomic admission, Reset and Save/Load retain their production boundaries.
6. **Proof.** Independent expectations use composed declarations, real inputs, controls and refusals below.
7. **Deletion.** Replace the owned classifiers and ladders with one path per declared capability.
8. **Prerequisites.** ACK, Surface, Oscillator, Query and S6b published. A1–A6 use existing typed contracts.

**Engineering applicability.** E1/D1–D3 preserve package isolation and exact references (P1/P4/P8). E2–E3/D6–D7 preserve f32 and one-way clocks ([shared clock](../../docs/design/worker-transport-and-lifecycle.md#clocks-histories-and-performance), P5/P7/P9). E4/D4 preserve atomic admission, real Reset and Save/Load, using P2/P3/P7/P8 and existing `MalformedPresentationRefusesAtCommandAndResponseBoundaries` and `SameOwnerGoalsPauseStepResumeAndSaveLoadKeepExactNodeSelection`. E5/D5 retain one typed path and demand allocation. E6 keeps owned native material/geometry application (P4). E7–E9 apply AC1–AC4 and independent scoped approval, with browser and detailed release qualification deferred.

## Implementation Notes

Retained implementation owner `ctx_cca35828013c/task_abae8eb51f01`, fresh no-history Orca Codex launch with the resolved native handoff. [E6](run-logs/spec-s6c-presentation-route-tables.md#e6-implementation-dispatch)

The retained owner repaired A1–A6 across the existing typed routes, including graphless source admission, effective scale writers, shared BuildOnly activation, property and Follow output domains, Event agreement, Reset state projection and strict lookup. The repaired proof covers the existing native and compiled boundaries and adds 11 discovery cases. The self-check inspected the complete 25-path diff from the published baseline and the three replan additions. Build and restoration share one selector, frame samples retain authored indices, and no package, wire, query or new simulation capability changed.

E19's repair keeps the same authored choice and effective component law for route admission and resolved Godot targets. Native setup prepares owner-local materials before applying declared values. Ordinary edits retain live values for unchanged committed writers, initialize newly selected writers and keep authored Reset independent. Whole-number graphical sizes round half steps away from zero, then clamp to authored bounds. Immediate typed samples stage before read admission and are reused on Advance. The unused native progress writer is deleted. Inspection of the 25-path diff retained the same baseline and found the repairs in seven existing source/test paths, with no package, schema, Query, wire, clock or formula changes.

The E23 patch uses the same resolved-target, material prerequisite and projected default staging for registry admission and native construction. Resolved nodes must be the part root or a descendant. Catalogue preflight uses the actual packed scene and frees it without copying materials or writing visual state. Construction prepares all copies after staging succeeds. The shared effective component rule checks committed groups before parameter overlaps. Physical dimension sources use distinct declared Real or WholeNumber keys. Retained read admission is unchanged and now has direct immediate-sample and Rebind controls. The owner inspected the 26-path diff from the fixed baseline. `PartRegistry.cs` is the direct D4 admission caller in the Code Map. [E24](run-logs/spec-s6c-presentation-route-tables.md#e24-e23-repair-verification-and-handoff)

The E26 patch preadmits distinct resolved body targets with spatial parents, keeps span outputs separate from their moving input and committed targets, and checks declared artwork before visual application. Registry defaults and actual construction overrides share native numeric projection and radius validation. The host returns InvalidConstruction before dispatch for refused overrides. Balloon and Rope Anchor retain their direct child geometry under the same paths, with authored empty Visual nodes replacing runtime synthesis. The effective writer check preserves committed, mixed and parameter-only diagnostic priority. The owner inspected the 29-path diff from the fixed baseline and retained the existing pose, spans, read and sample formulas. [E27](run-logs/spec-s6c-presentation-route-tables.md#e27-e26-repair-verification-and-handoff)

The independent E29 repairs passed targeted native proof. The live editor shows the typed rejection and applies the captured Undo entry only after acceptance. Packed-scene and resolved frame checks reject invalid ownership before installation and release failed staged resources. The combined proof below refreshes the affected compiler, gate and test evidence. [Independent E29 proof](run-logs/spec-s6c-presentation-route-tables.md#independent-e29-repair-proof)

The approved E30–E32 projection repair captures each instance's authored render meshes before ReplaceBy and editor children. The native bounds query checks current liveness, part ancestry, in-tree visibility and native render base, then transforms and unions the eligible AABBs. Shapes, collider-prefixed branches and generated helpers supply no bounds. Missing contributors clear dashed geometry and keep both gizmo minimums. The rotated Balloon and Rope Anchor oracle uses source vertices from an explicit mesh list; the existing Wall oracle runs with its generated torus visible. The owner inspected the combined 35-path diff from the fixed published baseline. [E33](run-logs/spec-s6c-presentation-route-tables.md#e33-combined-repair-verification-and-handoff)

The E35 patch validates resolved native ownership in pose, span and declared write order before any artwork changes. Native pose frames include the root, slotted bodies and their spatial ancestors. Span inputs and outputs must be disjoint, and outputs cannot move posed descendants. The shared typed transform rule guards both committed and parameter writers. Committed transforms also cannot write an already sampled span input, and committed root visibility cannot gate its own stream. A completed live rejection restores both artwork and BUILD MODE while retaining its reason. The retained owner inspected the 36-path diff from the fixed published baseline. [E36](run-logs/spec-s6c-presentation-route-tables.md#e36-e35-repair-verification-and-handoff)

E38 completes native admission and the editor preview path. Packed-scene preflight composes the actual spatial frame to the contributing top-level break and checks the determinant and the existing affine inverse. Root visibility belongs to the editor and stream owner. Resizing and cancellation project their values through the existing span update. Finite coincident endpoints collapse to their midpoint and keep the last orientation. Typed Building refusal leaves the editor available, while a Construct fault reports the committed stopped phase and exact reason. Selected pose gestures record history only after acceptance. The retained owner inspected the 37-path diff from the fixed baseline. [E39](run-logs/spec-s6c-presentation-route-tables.md#e39-e38-repair-verification-and-handoff)

E41 stages all native span outputs before publishing dependent parameter dimensions or visuals. It reuses the typed Godot property writes to project each endpoint, then validates the finite midpoint, orientation and scale. Half sums and scaled directions keep large representable geometry valid. Applicable Construct faults preserve their typed recovery state across controls and picker cleanup. Preview cancellation restores canonical art and unchanged selected gestures consume no history. E42 shares the accepted-only capped Undo boundary across the authorized editor controls. Preview and click use the same available Compose, and an unresolved ring projection advances only the pointer anchor. The retained owner inspected all 41 paths against the fixed baseline. [E44](run-logs/spec-s6c-presentation-route-tables.md#e44-e41-and-e42-repair-verification-and-handoff)

The E50–E54 repair sources native Construct pose from the actual prepared command's compiled bodies, stages both the unoffset live and authored-offset plans before dispatch, and retains the accepted authored plan. Registry, Ready and preview use the same compiler-owned slot assembly with the passed definition's defaults. A shared native parent-frame projection and staged whole transforms serve admission and live rendering. The unoffset Reset frame sends Presented before applicable acknowledgement restores authored art. [E55](run-logs/spec-s6c-presentation-route-tables.md#e55-matching-installed-pose-and-editor-verification)

The E49 editor repair uses the canonical terminal receipt and physical publication rules. It distinguishes the local revision ceiling from stopped authority, preserves recoverable Reset and terminal reload guidance, and refreshes editability for startup and pending operations. Held Run restores unfinished previews, and a returned off-grid slide restores its exact starting position. [E53](run-logs/spec-s6c-presentation-route-tables.md#e53-e49-editor-and-authority-verification)

E57 carries the staged native Euler representation through publication and uses the installed Initialize physics declaration. E60 stages scale-disabled span endpoints through the prospective common parent frame and retains the installed Euler representation through Reset. A clean local InvalidConstruction keeps the displayed committed child and span. Dirty gestures continue to restore their preview before submission or cancellation. Construct transfers fresh node ownership after native attachment, and failure frees still-owned allocations. Browser and native harness use a shared pre-registration gate for missing Construct data and callbacks on other commands. [E61](run-logs/spec-s6c-presentation-route-tables.md#e61-e60-matching-affected-verification)

E63 restores the selected gesture's own captured position, rotation or dimensions before Undo or Delete clears selection. Clean refusal and transport exceptions keep the displayed child and span. Scale-disabled inputs reserve their contributing ancestor bases until the native span stage. Ordinary inherited-scale inputs stay parent-local. The lifetime fixture captures actual candidate roots after packing a private test probe. [E64](run-logs/spec-s6c-presentation-route-tables.md#e64-e63-matching-affected-verification)

E66 captures selected edit proposals, including the composed docking pose, before restoring only the preview values the edit owns. The same restore runs on proposal failure. Undo and Delete interrupt active gizmos through their ordinary keyboard handlers. Scale-disabled spans admit finite local geometry even if unused world translation or its affine inverse would overflow. [E67](run-logs/spec-s6c-presentation-route-tables.md#e67-e66-matching-affected-verification)

E69 settles an active selected pointer before Undo checks history and before a standalone pose edit reads its origin. Resize captures the entry parameters and the part's published span outputs. The existing parameter-and-span commit restores that snapshot, including the carried transverse axes of a collapsed span. [E70](run-logs/spec-s6c-presentation-route-tables.md#e70-e69-matching-affected-verification)

E72 restores resize parameters by staging current physical endpoints through the existing geometry projection. The resize entry snapshot supplies only the exact reference axes for outputs that still collapse. A valid Load closes the old preview before giving the installed declaration authority, and PageUp and PageDown use the same existing cancellation rule while a gizmo is active. [E73](run-logs/spec-s6c-presentation-route-tables.md#e73-e72-matching-affected-verification)

E75 settles any active pose preview at the shared editable `SubmitConstruction` entry before native staging. Selected pose edits still capture their proposals before their own rollback, Load still cancels before awaiting storage, and construction history records accepted edits only. [E76](run-logs/spec-s6c-presentation-route-tables.md#e76-e75-matching-affected-verification)

E78 strengthens the resulting native proof through the actual worker's installed collider and a parameter-driven Wound Spring collapse. The tests use the existing terminal ingress seam and await the editor operation and its forwarded callbacks before freeing the scene. [E79](run-logs/spec-s6c-presentation-route-tables.md#e79-e78-test-only-verification)

E81 uses the existing finite test deadline for editor settlement after releasing the held acknowledgement or storage read. The Wound Spring proof distinguishes its installed transverse axes from the default and the abandoned preview, then checks the marker and coil on first Undo. [E82](run-logs/spec-s6c-presentation-route-tables.md#e82-e81-test-only-verification)

E84 retains signal invocation failures alongside their live completion tasks. The common test settlement releases any hold and reserves a bounded cleanup wait independent of normal verification cancellation. The Wound Spring proof derives reopening's transverse axes and checks both restored axes after second Undo. [E85](run-logs/spec-s6c-presentation-route-tables.md#e85-e84-test-only-verification)

E87 requires inward shrink before the visible spring span observation. Held acknowledgement observation races the actual editor handler so early failures reach the test through their own task. The Wall control verifies the real handler settles before propagating a captured invocation error. [E88](run-logs/spec-s6c-presentation-route-tables.md#e88-e87-test-only-verification)

E90 keeps held-state checks and actual editor settlement ahead of a captured invocation error. The unchanged Wall Apply control completes through the real editor before any terminal ingress and verifies that the hold and history are untouched. [E91](run-logs/spec-s6c-presentation-route-tables.md#e91-e90-test-only-verification)

E93 combines the injected invocation error with an actual earlier held-check failure and with missing ingress on unchanged Apply. Each row observes the earlier error and verifies native settlement and art or the preserved preview. [E94](run-logs/spec-s6c-presentation-route-tables.md#e94-e93-test-only-verification)

E96 exercises normal mouse release after unchanged Apply and observes real handler start and Configure restoration on unchanged rows. The paired held-check control keeps the actual acknowledgement in transit until both the editor operation and the fixture are observed pending. [E97](run-logs/spec-s6c-presentation-route-tables.md#e97-e96-test-only-verification)

E99 verifies the enabled Configure control and the occupied world-space bounds of the Wall throughout the no-op, mouse release, Escape and Undo paths. The existing settlement owner records the bounded wait's outcome on the actual editor operation before exposing the earlier failure. [E100](run-logs/spec-s6c-presentation-route-tables.md#e100-e99-test-only-verification)

E104 distinguishes the outward Wall preview from both committed widths using the visible face clearance. Signed root, artwork and handle directions, plus the authored identity rotation, cover facing through width-only preview, release and Undo. [E105](run-logs/spec-s6c-presentation-route-tables.md#e105-e104-wall-facing-verification)

E107 gives the installed Wall a nonidentity turn, derives its occupied bounds independently and checks the exact authored orientation through width-only edits and Undo. The signed resize pick point still lies in the actual visible square after unchanged Apply. [E108](run-logs/spec-s6c-presentation-route-tables.md#e108-e107-rotated-wall-verification)

E110 drives the quarter-turned Wall resize from the actual square’s projected center. A quarter metre along world negative Z moves both faces to produce 3.5 m within the existing clearance. The installed worker box has the same independently expected world occupancy after composing its body and local collider frames. [E111](run-logs/spec-s6c-presentation-route-tables.md#e111-e110-rotated-wall-screen-and-worker-verification)

E113 observes the drawn width square on the independently defined positive local X side, starts real mouse input at its projected center and checks its pick target after the native Workshop frame following unchanged Apply. The 3.5 m preview uses half the thinnest stock Wall as a per-face travel allowance. Art and worker occupancy retain their separate 1 cm alignment check. [E114](run-logs/spec-s6c-presentation-route-tables.md#e114-e113-signed-wall-handle-verification)

E116 drives native Workshop presentation before invoking the visible enabled Resize control. A further native frame draws the handles. The width pick area contains exactly one visible square in this oblique fixture, and real mouse input still starts at its projected center. [E117](run-logs/spec-s6c-presentation-route-tables.md#e117-e116-resize-control-and-pick-verification)

E119 refreshes Workshop while the resize is active and verifies the actual Apply control is visible and enabled immediately before the press. The width proof uses the nearest visible square in the native pick area. Drawn centers at distinct pointer pixels can have overlapping pick areas. [E120](run-logs/spec-s6c-presentation-route-tables.md#e120-e119-live-apply-and-nearest-pick-verification)

E123 deletes the duplicate native property enum and MachinePart translation table. Both committed and parameter bindings resolve their native writer directly by authored `PresentationProperty`. Cold registration derives the cached `AnimationProperty` channel from the shared rule, and indexed writes use the same cached rule fields and actions. Native ordering, rejection and material ownership stay on their existing paths. [E124](run-logs/spec-s6c-presentation-route-tables.md#e124-e123-native-writer-key-verification)

E128 moves typed placement refusal reporting to `Workshop.PlaceAsync`. The pure proposal returns the validated construction or propagates its original typed exception. The existing handler still owns unexpected defects. Composed geometry refusal keeps its typed input and status text. The source guard identified three comments, which were rephrased. [E129](run-logs/spec-s6c-presentation-route-tables.md#e129-e128-placement-and-source-guard-verification)

E131 repeats the live last-identity placement to independently prove that refusal leaves the next authored ID available. A malformed composed pose through actual `PlaceAsync` exposes the same ordinary argument exception as the pure proposal and leaves diagnostics, construction and Undo untouched. [E132](run-logs/spec-s6c-presentation-route-tables.md#e132-e131-placement-refusal-proof-verification)

E134 uses the actual Save action to decode the canonical next body ID after each typed refusal and before and after the framework defect. Each Save contributes its own acknowledged Save command, and the placement attempts and empty Undo contribute none. The typed diagnostic keeps its semantic message check. [E135](run-logs/spec-s6c-presentation-route-tables.md#e135-e134-exact-allocator-proof-verification)

E137 seeds accepted Undo history through an actual Latch placement before the malformed pose and a visible Atmosphere edit before the loaded identity refusals. The installed construction, art and saved allocator survive each failure. The first Undo restores the prior edit and the next Undo sends no command. [E138](run-logs/spec-s6c-presentation-route-tables.md#e138-e137-retained-undo-proof-verification)

E140 observes the visible Latch rocker mesh and Springboard physical plate and mesh against their installed poses immediately after the placement failure. The visible Atmosphere picker still accepts input and shows Vacuum after each typed refusal, before Save. [E141](run-logs/spec-s6c-presentation-route-tables.md#e141-e140-refusal-artwork-and-picker-verification)

## Verification

The authoritative native solution passed 8424 cases with zero failures or skips in 743 wall seconds. E141 Debug captures match the executable inputs. E129 supplies threshold-14 AC1 and both final E9 canaries with zero violations. E144 confirms informed final scope and all affected reviews are settled. [E145](run-logs/spec-s6c-presentation-route-tables.md#e145-authoritative-local-round-and-close)

**AC4 workload.** E20 uses the same pinned host, optimized Debug fixture, warm-up and measured inputs. The timed evaluator Accept, Advance and event delivery, portable batch controls and Advance, and indexed ApplyDeclaredProperty and ApplyValue retain their code and values. Published integration changes cross-reference comments and checked documentation in affected source files. No timed code, measured values or compiler settings changed. [E102](run-logs/spec-s6c-presentation-route-tables.md#e102-integrated-verification-handoff) E123 changes only cold native rule registration. The fifteen cached channels, delegate behavior and material modes match in order. `Rule`, `ApplyDeclaredProperty`, `ApplyValue`, the transform/colour write bodies and all measured fixture inputs remain matched. [E124](run-logs/spec-s6c-presentation-route-tables.md#e124-e123-native-writer-key-verification)

### Acceptance-to-test table

Use typed samples selected by target/owner/binding. For input-only property/easing tests use admitted scalars and the pre-existing unit-envelope tolerance 1e-5; independent native writes use authored binary-exact positions and channels when representable. Use 0.001 rad and 0.0001 scale for Godot's local Euler/scale extraction from the transformed basis. Comparing all components distinguishes a missing write or spill of the test value onto another axis, which changes a component by at least 0.25. Retain existing quantity-specific tolerances for physics reads and broad stall guards for actual causal transitions. Sample curves at distinct quarters and endpoints, since symmetric midpoint alone cannot distinguish the two step functions. No incidental per-tick timing.

| Rows | Named test and added cases | Independent expectation, control and boundary | Executed proof |
|---|---|---|---|
| P1 | `DriverRuleMatrix` (25) | Test-owned cases for all drivers (independent of production classification), mapping matrix and eight curves with 0, positive and negative durations and all overlaps. Compare signal operation/timer policy for every node kind, including Event kinds; activation's public any-kind and mapping misses are explicit. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P1,P2 | `AdmissionAcceptsRoutesAndRefusesPayloadAndCurveChanges` (25) | Unmodified production bundle binding and compiled track from a registered declaration by ordinal PartId and actual binding ordinal. Verify positive/negative curve and mapping across drivers with valid state, response, property and impulse choices; independently toggle each payload with finite, admitted values. Reuse existing state-domain and impulse admission tests. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P3 | `InvalidPresentationEnumsKeepDiagnostics` (8), `OrderedDiagnosticsPreserveMultiplicity` (3) | Driver 4 and undefined driver, property, mapping, curve, overlap, Event kind and magnitude. Public direct misses and exact ordered typed errors. Three compound cases: identity/value/event order including OutOfRange, UndefinedEnum, OutOfRange for the three Event diagnostics on a committed binding naming an undefined event kind; wrong-and-unexpected actuator/transmission duplication; bundle 30 s cap versus compiled acceptance at 31 s and safe exact boundary at 30 s. A1 replaces the previous graphless success check with exact typed refusal after unchanged earlier diagnostics. Include clean graphless and required/unresolved control inputs. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4 | `EvaluatorIdentifiesAndMapsEachProperty` (15) | Real compiled Pulley track with admitted target declaration, changed owned guide input and correct sample enum and projection. Use ClampToEndpoints for bounded properties and distinguish the clamped interval, with positive scale endpoints and binary Visible endpoints. Separate native application cases. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4 | `NativeNodeWritesEachProperty` (15) | Apply the real typed sample to each property through PartRegistry/MachinePart, using the first appropriate exact declaration by ordinal PartId. LocalZ, ScaleY and ScaleZ use admitted test-local bindings on a real Pulley node through `PartRegistry.Load(string)`. ScaleY/ScaleZ parameter-only declarations supply no indexed writer. Observe axis/material/visibility via independent test expectations; matching control part untouched, visibility threshold around .5. | [E124](run-logs/spec-s6c-presentation-route-tables.md#e124-e123-native-writer-key-verification) [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P5 | `TimedAndFollowCurvesProduceCanonicalSamples` (4), `EventClipsUseOccurrenceTime` (2) | Real committed level change for timed Linear, quintic and cubic; separate zero-duration linear control. Inject owned wheel-angle step like the existing follow test, compare `1-exp(-1)` after one response interval. Receiver timed Event clips start at EventTime, sample quarter, retain end To; untriggered control stays From. Reuse and extend `DeclaredImpulseChoicesSurviveBundleCompilerWireAndActualEvaluation` for all three impulse curves/overlaps at event time and neutral after retirement. At phase 0.125 its LinearDecay is 0.875, SineSquaredPulse is sin²(π/8), and SmoothRiseFall with the midpoint peak is 0.103515625. The independent overlap expectation applies at this interior and the existing endpoints. Reuse Fan `CommittedFlowPhaseHoldsOnPauseStepsOnceAndResetsWithoutUnexposedDebit` for the admitted rate angle. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P6 | `MappingProjectionAndMisses` (4), `AnimationChannelPreservesItsQuantityAndGuards` (8) | Distinguish scalar Map/Output, StateValues and the four distinct valid Reset projections. A5 explicitly refuses contradictory or absent direct state data. Each wire channel including Opacity yields the expected typed value; RGB, signed motion and positive/unit checks admit and refuse their own edge values. Test both signed velocity kinds through `AnimationVelocity.FromScalar` and `RegisterOscillation`. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P7 | `AdditionalDiscreteRoutesUseTheirDeclaredState` (2), `IntegrityCueSelectsExactObserver` (1) | Native actuator-state flags and prismatic phases through installed compiled owner and committed rows, with independent selected values. Reuse `WorkshopDeclaredPresentation_Discrete3State_AllThreeStatesAndTransitions`, `FourPhasesAreIndependentlyMappedAndCosmeticsDoNotControlCoupling` and `StoredFractionAndAvailabilityUsePreloadAndSameTimeCommittedState` for contact/timer, transmission, finite work. Reuse `SameKindEventCuesSelectTheirExactSiblingAndReset`, `ClockIndicatorIgnoresCommittedCountsAndForeignSignalEvents` and declared impulse tests; extend independent event source proof with a test-local Balloon integrity cue using the existing observer descriptor and a valid foreign observer control. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P8 | `AdmissionPreservesReferences` (28) | 25 drivers (use Bumper Impact for ordinary Event), plus Clock TriggerActivated, Cannon FiniteWorkReleased and a Balloon test-local IntegrityBroken binding for the other reference families. Use unchanged admission as control. Verify all curve families in P1 across all four overlaps and zero/positive durations at both boundaries with valid curve-specific payloads. Required fields clear or name invalid/cross-owner sources. Forbidden fields take a valid local/owned reference where it can exist in a production declaration; ensure no unrelated defect masks an omitted presence check. Check both socket fields, supply source capacity/owner, store equality with a distinct same-owner store, descriptor mismatch, same-ID edited Activation declaration, accepted exact compatible alternative and exact event declaration. Reuse `SurfaceDeflectionBindingsRequireTheExactFrameAtCompiledAndWireBoundaries` and BundleValidatorTests' existing compliant surface/socket graph cases and SignalBundleValidatorTests' source cases. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P8 | `CompiledActuatorTrackRequiresAnOwnedJoint` (2) | Compile a test-local declaration based on the Clutch with its existing timed transmission and one configured driven hinge in the same owner’s supply graph. For each of ActuatorDrive and ActuatorState, pass the valid exact hinge and payload through `RuntimeTestServices.Core.CreateScene`; replace only the track’s Actuator with the actual same-owner transmission consumer and assert `ArgumentException` and the existing compiled track message. The accepted joint control still constructs the evaluator. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P9 | `ImpulsePeakContract` (4), `ImpulseStopRequiresExplicitCancel` (1) | Peak per curve with positive and boundary cases, including unsupported undefined and Replace. Reuse PortableAnimationTests `AllExistingPropertiesCurvesRepeatsAndClocksRetainMathematics`, `EveryImpulseModePreservesOccurrenceLifetimeAndCanonicalOutput`, `FollowUsesCanonicalControlAnchorsAndIndependentClock`, `OscillationGoldenSampleAndRoundedZeroCrossingDoNotRetireFutureMotion`, `ReversedWorldTimeCannotMutateEarlierSlotsClocksSamplesOrPendingOccurrences`, and `EndpointReversalRateHoldRestoreAndCycleLegRemainCanonical`. Check authorized Stop/Read/Advance and that impulse rejection preserves explicit cancellation. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| A1 | Extend `OrderedDiagnosticsPreserveMultiplicity` and `AdmissionPreservesReferences` (0 new) | Authentic graphless Pulley admits without Source and refuses a forbidden source. Graphless test-local source-read declaration refuses its required source, graph-bearing unresolved case retains phase and code. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| A2 | `EffectiveScaleWriterSelection` (8), `ResolvedNativeAliasesRespectEffectiveWriters` (4), `CommittedWriterFailuresPrecedeParameterOverlap` (2), `MixedOverlapPrecedesParameterOnlyDuplicate` (1) | Disjoint axes and complete exclusive BuildOnly alternatives admit. Live samples survive reapply and selected writers reset. Disjoint actual aliases admit. Conflicting pairs refuse at registry load with an inner reason and leave the previous definition, physics and ports available. Full BundleError proof preserves committed priority over mixed, and mixed over parameter-only duplicates. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4, P8 | `RegistryRequiresDistinctResolvedWheelTargets`, `PreparedBodyTargetRequiresNode3DParent`, `RegistryRefusesColourOnNativeNonMesh` (1 each), `RegistryRefusesInvalidSpanOutput` (3 carried cases) | Real Reverse Transmission wheels each map to their own slot with a disjoint alias control. An aliased slot collision refuses while the admitted catalogue remains usable. A packed wheel under a non-spatial parent refuses. Wound Spring's valid same-parent span is the control for split-parent and resolved self/body output refusals. An actual node without a mesh refuses its declared colour. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4 | `RootArtworkCastsItsAuthoredPlacementBounds` (2 replacement cases), `HiddenAuthoredArtworkClearsDashesAndPreservesBothGizmoMinimums` (1 new), `MissingAuthoredVisualRefusesBeforeApplyingArtwork`, `ActualResourceThreeAxesArtworkAndProjectionFollowCanonicalFullPose`, `BalloonArtTests` and Rope Anchor attachment (existing) | Compare rotated/translated Balloon and Rope Anchor instance bounds and actual dashed planes with explicit authored mesh geometry. A visible collision proxy and runtime helper contribute no bounds after the authored meshes are hidden. Absence clears dashes and preserves both native gizmo minima. Revealing an eligible mesh restores dashes. A one-pixel screen-space envelope verifies both separate gizmo floors. The visible generated Wall torus leaves the independent rotated min/default/max oracle intact. Hiding the authored Visual parent removes eligible bounds and revealing it restores them. Root meshes, bindings and ties keep their paths. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4 | `InvalidNativeOverridePreservesInstalledWorkshop` (2 existing), `NativeParameterRefusalAtUndoCapacityPreservesOldestAndNewestChanges` (1) | The real host refuses a later invalid radius or colour while retaining an earlier valid changed instance's installed art. At full Undo the visible status reports the typed Building refusal and the current palette stays enabled. A clean parameter refusal preserves the displayed artwork, revision, transport and both ends of the history. The accepted retry dispatches once, updates the art and creates one normal Undo entry. | [E61](run-logs/spec-s6c-presentation-route-tables.md#e61-e60-matching-affected-verification) |
| P4, P8 | `PreparedBodyHierarchyFollowsCompiledSlotOrder` (2), `PreparedArtworkRejectsIncompatiblePhysicalFrames` (4), `RegistryRefusesInvalidSpanOutput` (1 addition), `RegistryReservesResolvedSpanTransforms` (4), `LatePackedCatalogueRefusalPreservesInstalledArtwork` (1) | Actual nested wheels with an intermediate spatial frame distinguish harmful later-slot order from parent-first order. Real span endpoints refuse detached frames or a non-spatial common parent. Resolved duplicate output and committed or parameter ScaleY and LocalX competition refuse. Visibility on the span and a transform on a separate target admit. A later packed scene missing Visual refuses while the prior catalogue, live mesh and fresh instances remain usable. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4, P8 | `RegistryReservesPoseFramesAndRootVisibility` (7), `RegistryRejectsSpanOutputFeedingSpanInputInEitherOrder` (4), `PreparedSpanCannotMoveAnAlreadyPosedDescendant`, `RegistryAllowsStaticSpanInputButRefusesItsLateCommittedTransform` (1 each) | Real Wound Spring art distinguishes exact and aliased pose writes, a contributing ancestor and both declared writer kinds on root visibility. A child visibility sample and disjoint latch motion still apply. Native preflight rejects direct feed and aliased cycles in both orders and an output above a posed shaft. A projected static endpoint reaches the span during setup, and a committed transform of the same endpoint refuses. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4, P8 | `RegistryRequiresInvertibleAuthoredPoseFrame` (4), `PreparedPoseOwnsTopLevelContributingParentButNoFrameAboveIt` (1) | Actual packed reverse-transmission targets distinguish immediate and inherited singular frames, composed nonfinite frames with finite authored local factors, and a nonuniform invertible control. The prior installed scene remains usable after refusal. An aliased transform on the top-level parent refuses and a transform above the break admits. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4 | `UnrepresentableSpanResizeLeavesEveryNativeWriteUnchanged` (1) | Large same-sign endpoints keep a finite midpoint. A span across opposite large endpoints keeps its expected scaled length and axis. A later valid finite resize input whose ratio overflows leaves the old endpoint, dimensions and every span transform intact, including earlier staged outputs. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4 | `InstalledJointSpanRejectsUnrepresentableOverridesBeforeConstruct` (3), `InstalledDefaultSpanNeverPublishesItsUncompressedIntermediate` (1), `StagedEndpointRetainsAuthoredEulerOrderForTheTypedOverride` (1) | Actual compiled Springboard and Wound Spring bodies distinguish valid setup, scaled overflow, and a hinge whose authored span fits while its unoffset live span cannot fit. The registry retains its prior definition on refusal. Native harness refusal preserves revision, art, authority and Undo, and an immediate valid retry owns the exact next sequence. Ordinary preview uses the final compressed pose. The world installs the staged noncanonical Euler coordinates at Construct. Independent Godot controls distinguish authored and recomposed coordinates across two edits. An applicable Reset restores the installed Euler components, scale and dependent span. | [E61](run-logs/spec-s6c-presentation-route-tables.md#e61-e60-matching-affected-verification) |
| P4, P8 | `NestedLivePosesUseScaleDisabledFrameAndRefuseAnInvalidLaterSpanAtomically` (1), `ScaleDisabledSpanInputUsesItsEffectiveMovingParentFrame` (1), `ScaleDisabledSpanOwnsOnlyItsEffectiveAncestorBasis` (10), `ScaleDisabledSpanIgnoresUnrepresentableUnusedWorldTranslation` (2) | The packed moving frame retains its midpoint and long axis through scaled detached installation, committed frames and applicable Reset. Later scale and rotation writers on contributing bases refuse, including scale on the top-level frame itself. Inherited scale, ancestor translation, disjoint targets and a writer above the top-level cut admit. Matched zero and finite 2e38 m translations produce the same representable local geometry with a .5 X scale, even when full world composition and inverse translation would overflow. Physical frame admission still refuses unrepresentable affine poses. | [E67](run-logs/spec-s6c-presentation-route-tables.md#e67-e66-matching-affected-verification) |
| P4 | `BrowserNativeSpanRefusalLeavesPinnedCodecCommandAndSequenceAvailable`, `BrowserRefusesMisplacedConstructPreparationBeforeDispatchingCadence`, `CanonicalChildPositionRefusalKeepsBuildingAuthorityArtAndUndo` (1 each) | Repeated local Browser refusals leave the queue and next Construct sequence available. ConfigureCadence with a callback and Construct without data refuse locally. Valid cadence then sends the exact next command. The native harness shares the validation. A stock Wound Spring child outside the domain refuses while a Springboard incumbent displays its unoffset plate and span. Art, revision, authority and Undo survive and the next stock child at exactly 64 m admits. | [E61](run-logs/spec-s6c-presentation-route-tables.md#e61-e60-matching-affected-verification) |
| P4, P8 | `FreedWorkshopReleasesOnlyItsDetachedHeldConstructCandidates`, `LaterConstructStageRefusalReleasesFreshPackedNodes` (1 each) | A private native probe captures actual Ramp and Springboard roots. While a populated world is freed, its borrowed incumbent dies and the two detached roots remain valid until late settlement frees them. A later stage refusal frees both the earlier Ramp and refused Springboard while preserving the installed part and dispatching no command. | [E64](run-logs/spec-s6c-presentation-route-tables.md#e64-e63-matching-affected-verification) |
| P4 | `KeyboardUndoOrDeleteCancelsOwnedPointerPreviewBeforeHeldRefusal` (6), `ReleasedSlideRestoresCommittedArtOnProposalErrorAndHeldRefusal` (1), `UndoWithEmptyLoadedHistoryCancelsActiveSlide` (1), `DepthShortcutStartsFromUnpreviewedPose` (6), `SelectedPoseButtonStartsFromUnpreviewedPose` (3), `ReleasedSnappedRotationCommitsSignedAxisAfterHeldGesture` (1), `AnUndoTransportFaultIsCaughtLoggedOnceAndShown` (existing) | Native Ctrl+Z, Meta+Z, Delete and Backspace cancel selected previews before submission. A loaded part with empty history cancels without a request. PageUp and PageDown cancel slide, lift and active move, rotate or resize gizmos. Turn 90, Move selected here and lift step read the prior canonical pose during overlapping pointer motion. Held requests preserve current art, and Escape or release adds no stale request. Signed snapped rotation and the one accepted Undo remain observable. | [E76](run-logs/spec-s6c-presentation-route-tables.md#e76-e75-matching-affected-verification) |
| P4, P8 | `DisplacedDependentHingeKeepsSignedSlotPoseInReadyPreviewAndInstalledArt` (1), `PresentedResetFrameUsesCompiledPoseBeforeAcknowledgementRestoresAuthoredOffset` (1) | Signed displaced pivots and later-slot support produce independently derived positions and axes. A parent-local offset follows the rotated native parent through Ready, preview and restoration. Actual manual native presentation observes unoffset head and span before Presented and while Reset acknowledgement is held. Applicable acknowledgement reapplies the exact accepted authored plan. | [E55](run-logs/spec-s6c-presentation-route-tables.md#e55-matching-installed-pose-and-editor-verification) |
| P4 | `ThePlateVisualRestsAtTheDeclaredCompressionAndEqualsItsCompiledBody` (existing) | Four real preload edits match the declared joint displacement within the existing one-millimetre artwork allowance and match the exact installed compiler body in world space. The rest basis is the authored identity. | [E55](run-logs/spec-s6c-presentation-route-tables.md#e55-matching-installed-pose-and-editor-verification) |
| P4 | `IndependentNativeSpansKeepMidpointsThroughCoincidenceAndRecovery` (1), `NativeWoundSpringResizeMovesStaticSpanInputAndEscapeRestoresIt` (1), stock `CoilAndChargeIndexFollowActualHeadAndResetToAuthoredGeometry` (existing) | The second span moves independently, collapses to its fixed endpoint with zero length and retained orientation, then recovers along a distinct direction. A real native resize moves Mark0 and shifts the coil midpoint by half the endpoint motion. Escape restores both values and leaves canonical construction, stock head pose and transport intact. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4, P8 | `ReleasedResizeRestoresPublishedCollapsedSpanBeforeRefusalAndAcceptance` (1), `LatestBuildingFrameOwnsSpringboardSpanThroughResize` (3), `LoadDuringResizeRetainsNewParametersAndSpanOnReusedPart` (1), `SpringboardResetRestoresSpanAfterCommittedImpact` (1) | Returning to width and held outcomes restore captured collapsed axes while using current endpoints. A first Building terminal frame drops the plate 12.5 cm and its midpoint 6.25 cm during resize, including a case whose span opens from coincidence. Continued preview, Escape and held release retain the selected frame until the next accepted edit. Actual resize installs mesh width and authored span, and one Undo restores the construction. Reused Load observes a real worker install and the newly selected terminal frame. Computed Undo transverse axes preserve each direction to within half the authored coil tube radius at the visible turn. Committed impact moves the span before applicable Reset restores the authored view and the next present shows the unoffset frame. | [E76](run-logs/spec-s6c-presentation-route-tables.md#e76-e75-matching-affected-verification) [E79](run-logs/spec-s6c-presentation-route-tables.md#e79-e78-test-only-verification) |
| P4 | `ApplyParametersDuringResizeRetainsAcceptedWallGeometry` (6), `ApplyParametersDuringResizeCollapsesSpringOnCommittedAxes` (1), `HeldEmptyLoadCancelsResizeAndKeepsUndo` (1) | A native Workshop frame during the active resize confirms that parameter Apply is visible and enabled immediately before press. Changed Apply settles the resize before held Construct. The real worker installs a 4 m Wall collider while native dimensions and mesh remain 3 m until acknowledgement. The controlled signal row raises after actual launch and reports that same error after held-state validation and actual settlement. Combined rows preserve either the earlier held-check failure on changed Apply or the missing-ingress assertion on unchanged Apply, with the later invocation error captured in both. The held-check row observes actual editor retirement recorded by the same cleanup owner before primary failure unwinds. Unchanged Apply returns to visible enabled Configure, preserves live world-space mesh bounds, issues no command and adds no Undo. A native Workshop frame presents the visible enabled Resize control before press. The post-press frame draws the handles. Native mouse press starts at the nearest visible width square’s projected center on the positive local X side, within the native pick radius and unshared at whole-pixel resolution. A quarter metre along independently expected world negative Z yields a 3.5 m preview within half the thinnest stock Wall per face. After unchanged Apply and a native Workshop frame, the nearest square still meets the same signed pick requirements. Mouse release installs the exact captured width. The worker collider’s local width and its world occupancy composed from the installed body and local box poses match the expected rotated geometry. Signed root axes and the exact nonidentity authored rotation survive width-only preview, release and Undo. One Undo restores 3 m. Escape instead ends the drag and restores the occupied bounds before a later release. Inward drag reduces the Wound Spring preview before observing the dependent coil. Wound Spring Apply collapses with the distinct installed axes after settling a different preview. The reopened control follows its signed axis and independently derived transverse axes with positive handedness. First Undo restores the marker and coil to the coincident authored state and carries the reopened axes. Second Undo restores both original transverse axes. Marker and tube clearances set the rendered tolerances. Pending empty storage closes a Springboard resize, retains art and Undo and issues no Construct. The fixture releases held delivery and permits bounded retirement even when verification is canceled. | [E120](run-logs/spec-s6c-presentation-route-tables.md#e120-e119-live-apply-and-nearest-pick-verification) [E100](run-logs/spec-s6c-presentation-route-tables.md#e100-e99-test-only-verification) |
| P4 | `PuzzleSelectionRetainsActualConstructSettlement` (3), `CancelledAndRefusedResizeAtUndoCapacityPreserveOldestAndNewestEntries` (1), `SelectedPoseGestureCommitsOneUndo` (6) | The picker retains the installed puzzle and visible typed Building refusal or stopped authority reason. Escape and layer refresh preserve the stopped reason and control availability. InvalidRead still permits Reset, while identity exhaustion gives reload guidance and dispatches no Reset. Canceled and refused gizmo drags keep the art, revision and both ends of full history. Direct edits prove one Undo and the signed world rotation axis. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4 | `LocalRevisionLimitReturnsTypedApplicableRefusalForLiveAuthority`, `ExhaustedResetKeepsVisibleReloadGuidanceAcrossSaveAndLoad` (1 each), `CanonicalExhaustedAuthorityReceiptDisablesRecovery` (3), `AutonomousFaultReachesEditorThroughPhysicalPublication` (2); existing `ActualWorldStopsRunningOnApplicableRejectedPauseBeforeRendering` and `ActualWorldStaysRunningOnGenuinePauseOperationRefusalBeforeRendering` | The actual local typed guard distinguishes a live maximum revision from the available predecessor and retired refusal. Canonical Run, Pause and Resume receipts and a matching native physical publication retain the typed stopped reason. Visible Play, Reset and playback disable at terminal exhaustion. Save and Load preserve reload status and dispatch no command. A recoverable physical InvalidRead enables Reset and returns to Building. Held maximum-authority Pause stops before rendering, and real lower-revision operation exhaustion stays Running. | [E55](run-logs/spec-s6c-presentation-route-tables.md#e55-matching-installed-pose-and-editor-verification) |
| P4 | `PendingAuthorityDisablesVisibleLevelAndLayerControls` (6), `ClickingTheLevelPickerLeavesKeyboardFocusWithTheWorkshopShortcuts` (existing) | Held Construct, Run, Reset, Save and Load disable the visible level and layer controls while pending. Returning to Building restores editability. Refused puzzle replacement retains the previous choice and accepted replacement clears retired artwork selection. The real picker opens on click after startup and does not keep keyboard focus. | [E55](run-logs/spec-s6c-presentation-route-tables.md#e55-matching-installed-pose-and-editor-verification) |
| P4 | `RunCancelsNativeEditPreviewBeforeItsOnlyCommand` (3), `ReturnedOffGridSlideAndLiftClearSnapWithoutDocking` (1) | Actual slide, lift and resize previews revert to canonical art under a held Run request. Release sends no competing edit and Undo is intact. Returning a slide to its exact off-grid start or returning a moved lift hides an observed, eligible snap and sends no request. A genuine moved slide docks at the authored non-grid mouth and undoes once. | [E55](run-logs/spec-s6c-presentation-route-tables.md#e55-matching-installed-pose-and-editor-verification) |
| P4 | `UnchangedAndCancelledGesturesDoNotDispatchOrConsumeUndo` (5), `RefusedUndoableEditAtCapacityPreservesBothHistoryEnds` (4), `BenchPlacementOfAPalettePartOnlyProposesConstruction`, `ABenchPlacementDefectIsNotARejectionAndReachesTheHandlerBoundary`, `IdentityExhaustionRefusesTheProposalWithoutUndoAndWideIdentitySucceeds` and `EachPlacementRefusalHasItsOwnStatusText` (existing) | Native press-release, clamped resize, canceled slide and canceled lift preserve construction, artwork and history. Place, delete, connect and atmosphere retain their exact refused identity, revision and native art and both ends of preexisting full history before retry. The accepted retry restores through one Undo. The pure proposal propagates the typed identity refusal without side effects. The loaded Workshop reports it exactly once on each of two identical live attempts, preserving construction, command count and Undo. A real Save after each attempt decodes the exact loaded next body ID. The malformed pose exposes the original ordinary argument exception through the live method without a local status or diagnostic change, a command or Undo. The malformed-pose case also compares the exact decoded allocator from real saves before and after the defect. Save traffic is checked independently. The two native scenarios start with an accepted Latch placement or Atmosphere change. The failure preserves the visible Latch rocker mesh or the Springboard physical plate and mesh in their installed poses. Before Save the Atmosphere picker remains visible and enabled and shows Vacuum. Both failures preserve the accepted edit. One Undo restores the independent pre-edit construction and the next sends no command. Composed geometry refusal keeps its own status and no diagnostic. | [E141](run-logs/spec-s6c-presentation-route-tables.md#e141-e140-refusal-artwork-and-picker-verification) [E138](run-logs/spec-s6c-presentation-route-tables.md#e138-e137-retained-undo-proof-verification) [E135](run-logs/spec-s6c-presentation-route-tables.md#e135-e134-exact-allocator-proof-verification) [E132](run-logs/spec-s6c-presentation-route-tables.md#e132-e131-placement-refusal-proof-verification) [E129](run-logs/spec-s6c-presentation-route-tables.md#e129-e128-placement-and-source-guard-verification) [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4 | `PendingAtmosphereHidesNonGridTubePreviewUntilCanonicalClickIsAvailable`, `UnresolvedWorldYRingSampleDropsDisplacementBeforeResuming` (1 each) | A held atmosphere Construct hides the eligible non-grid pipe/detector ghost and snap marker before its dashes and sends no pending click. Once settled, preview and click share the authored snap. The actual edge-on world-Y ring discards unresolved displacement and resumes along the intended signed world axis with one Undo. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4 | `VisibleAuthoredArtworkSetsGizmoRadiusWithoutCollisionPolygonMeshes` (1) | The packed scene has a visible mesh beneath a CollisionPolygon3D whose transformed extent would expand the bounds. The ordinary authored mesh bounds drive the near-camera handle beyond either floor. The expected projected distance is checked to one whole pixel, alongside the two no-art floor observations. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| A3 | `PresentationOutputDomainsUseActualGuideRead` (1) | A loaded compiled Pulley guide has a structurally admitted outside-unit signed angle. Refuse unbounded Identity→bounded RGB/scale and unbounded Identity→signed Follow at bundle/compiled admission. Run that same real owned read through supported ClampToEndpoints (including Follow) and signed Linear Identity, asserting projected samples, and retain unit/sine supplied controls. Reuse actual loaded-guide motion with a generous game-time guard. Preserve the existing multi-source Follow case using admitted ClampToEndpoints for Pulley and Trampoline and its direct expected samples. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| A4 | `CoordinateTravelPresentationCueIsRefused` (1), `WindmillIntegrationTests.RotorTravelEventPaidMotionAndLifecycleUseCommittedPhysicalState` (2 existing) | Windmill has an admitted exact travel observer and refuses a test-local presentation cue at both admission surfaces. Powered and unpowered controls observe the actual emitted source and count, paid motion and lifecycle. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| A5–A6 | `DirectResetRequiresSingleStatePayload` (1), extend `MappingProjectionAndMisses` and `DriverRuleMatrix` (0 new) | Four uniquely set payloads with distinct projected first values pass, no/multiple payloads fail direct Reset, strict lookup and new undefined payload predicate refuse while public undefined Output/diagnostics stay. Existing six state selectors exercise the newly required delegates. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4 | `ParameterOnlyColourAndEmissionShareAnOwnedCopyPerMesh`, `AttachedPartCannotResolveSiblingAsOwnedArtwork`, `InvalidLaterParameterDefaultLeavesArtworkUntouched` (1 each) | Actual Pulley siblings retain distinct owned copies and untouched authored material. A real relative path resolves from an attached part to a foreign sibling mesh, then native admission refuses before changing its override or state. A late invalid parameter projection refuses catalogue load and preserves the earlier admitted definition. Direct native construction leaves the preceding transform and existing override untouched. | [E124](run-logs/spec-s6c-presentation-route-tables.md#e124-e123-native-writer-key-verification) [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4 | `NativeWholeNumberResizeRetainsCurrentParameters` (1), `SizingRequiresDistinctPhysicalParametersAndMatchingAxes` (6) | Native SetDimensions maps 2.5 to 3, clamps both ends and retains a live non-sizing value. Real and WholeNumber sources admit. Boolean and Choice, a key reused across axes and inconsistent flags receive the existing sizing diagnostics. Live Wall and Pipe definitions still resize their real axes. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P5 | `MissingSourceDoesNotPublishStagedRead`, `UnrepresentableGuideProjectionRefusesBeforePublication` (1 each) | A missing late Battery row preserves the early immediate, Fan rate, Pulley Follow and Battery endpoint samples past the refused interval and cues. Same-publication retry applies all four expected values. Finite signed guide overflow refuses Accept, ValidateRebind and Rebind with the same typed projection error. Valid preparation preserves the prior endpoint and sample. A valid commit publishes the newer projection, tick and finite sample. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| P4/P5/P7/P9 | `CannonCueUsesAuthoredReturnStroke`, `OwnedEmissionCopyEnablesDisabledAuthoredMaterial` (1 each); extend `NativeNodeWritesEachProperty`, `IntegrityCueSelectsExactObserver`, `ImpulsePeakContract` (0 new) | Sample Cannon's authored asymmetric return and neutral after duration. Restore through the harness-owned evaluator and reject stale-generation integrity delivery. All native transform components distinguish a missing write or axis spill under the quantity-local allowances above. An authored disabled material stays disabled while its owned copy gains emission. Exact inclusive peak endpoints and adjacent rejected f32 values test the local interface. | [E47](run-logs/spec-s6c-presentation-route-tables.md#e47-e46-repair-verification-and-handoff) |
| AC1 | Matched scratch CA1502 | Threshold 14 found no new or increased owned warned file/member pairs against the published baseline or the accepted candidate. | [E129](run-logs/spec-s6c-presentation-route-tables.md#e129-e128-placement-and-source-guard-verification) |
| AC2 | Combined E9 gate | Both canaries, coupling summary and zero violations on the E128 repaired candidate. | [E129](run-logs/spec-s6c-presentation-route-tables.md#e129-e128-placement-and-source-guard-verification) |
| AC3 | Authoritative local round | Five matching compiler logs and zero game/tool failures or skips under the generated browser deferral. | 8424 passed, 0 failed, 0 skipped across all five projects in 743 wall seconds. [E145](run-logs/spec-s6c-presentation-route-tables.md#e145-authoritative-local-round-and-close) |
| AC4 | Matched reference workload | Compare the candidate median against the slowest measured baseline median. | [E20](run-logs/spec-s6c-presentation-route-tables.md#e20-second-repair-complexity-and-benchmark) [E124](run-logs/spec-s6c-presentation-route-tables.md#e124-e123-native-writer-key-verification) [E129](run-logs/spec-s6c-presentation-route-tables.md#e129-e128-placement-and-source-guard-verification) |

Tests continue through the public bundle, compiled scene, workshop harness and native entry points. Reuse the existing published Query-value and wire-code proofs. The repaired cases and their controls ran in the affected Debug selection.

## Auto Run Result

S6c replaces the assigned presentation dispatch chains and passes the 63-path final scope and authoritative native solution. Both final E9 canaries, threshold-14 AC1 and the warmed AC4 comparison pass. The commit approver verifies the exact candidate and unmodified normal hook receipt. Browser qualification is deferred and remote production build, artifact and deployment qualification remain unverified. [E145](run-logs/spec-s6c-presentation-route-tables.md#e145-authoritative-local-round-and-close)

---
title: 'Shared contracts stop encoding one product''s shape (ENGINE-CAPABILITY-INSTANCES)'
type: 'refactor'
created: '2026-12-21'
status: 'draft'
baseline_revision: 'planning: 26c98e5a (origin/main); implementation: each sub-slice starts from the published main of its dispatch, the first once it contains ENGINE-SENSOR-VOLUMES, ENGINE-ONE-WAY-INSTALL and ENGINE-SUPPLY-DEMAND'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/element-packages-and-bundles.md'
  - '{project-root}/docs/design/animation-and-rendering.md'
  - '{project-root}/docs/design/sensors-controllers-and-events.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
warnings: []
deferred: []
---

<a id="capability-instances-planning-record"></a>
## Planning record

- **Planned 21 December 2026** by the planning agent the coordinator launched in worktree `lane-capability-instances`, branch `engine-capability-instances`, at origin/main `26c98e5a`. Planning only; no source edited.
- **Source.** [epics.md, Story ENGINE-CAPABILITY-INSTANCES](../planning-artifacts/epics.md#story-engine-capability-instances-shared-contracts-stop-encoding-one-products-shape): its *Contract*, *Acceptance* and *Deletes* belong to this contract and are linked, not copied; its [planning inputs](../planning-artifacts/epics.md#capability-instances-planning-inputs) OO12, PP8, NN4, R29 BH-8 and R29 EC-15 are resolved in Decisions. [Engine stories index](../../docs/planning/elements/readiness/engine-stories-index.md) row 8 (depends on order 4).
- **Dependency read on its branch.** ENGINE-SENSOR-VOLUMES (`engine-sensor-volumes` at `6480da25`, in review repair) keeps one residence sensor and one guide per element and hands this story, by its ruling R4, the list conversion with local ids, a declared frame body per sensor and guide, its withdrawn row V4 (two sensors on one element) and the Captured-goal refusal for an owner with several capture sensors. Its planning commit rewrites this story's *Deletes* and *Depends on* lines; they reach main with it.
- **Run log:** [run-logs/spec-engine-capability-instances.md](run-logs/spec-engine-capability-instances.md): probe detail E2, overlap inventory E3, decision working E4, self-check E5. Every symbol below was located on `26c98e5a`; the story's line citations predate it and several have drifted (E5), so the Code Map is keyed by symbol.
- **Review tier: engine** (abstractions, compiler, world ABI, wire schema, bundle tool, TypeScript build, packages).

<intent-contract>

## Intent

**Problem:** Shared contracts still carry one product's shape (audit E1–E9, E11–E14, L2; E10, the sphere-only gas store, is ENGINE-GAS-NETWORK's):
- Activation kinds are named after products (`Counter`, `StateLatch`, `LevelIndicator`).
- The boolean supply node has exactly two inputs (`SupplyTerminal.FirstIn`/`SecondIn`, `ElectricalInputState`, two-argument `LogicGateRoute`).
- Socket artwork is an engine enum and a UI switch (`SocketGlyph`, `WorkshopConnections.SocketButton`, `WorkshopIcons.Pictogram`).
- Tube snapping assumes two ends and one family's capture constants (`TubeEnd`, `TubeMouthEnd`, `TubeMouthSnap.CaptureDistance`, `.CaptureAngle`).
- An element holds one compliant surface, one residence sensor and one guide, with a fixed four-sample recipe (`MembraneSamples`, `MembraneSampleSpread`) and dense engagement rows (`PhysicsWorldLayout.CompliantEngagementOffset`, surfaces × dynamic).
- A chamber region is always a cylinder exiting along its local +Y (`ChamberShape`, `PayloadExitClearance`).
- Coordinate-driven cosmetics rotate about a node's local Z (`PresentationProperty.LocalRotationZ`). Only a revolute coordinate has a continuous driver (`CommittedRevoluteAngle`). The rope guide's driver is named after a wheel (`CommittedWheelAngle`).
- Puzzles carry one inventory entry (`WorkshopPuzzle.InventoryPart`/`InventoryCount`, `PuzzleCatalogue` `Inventory[0]`, wire `inventory_part`).
- The `RunControlLane` comment still says a run-controlled part declares exactly one driven hinge; the binder already admits several (E2).
- Participation is a product role (`PayloadPolicy.CaptureTarget`, `TargetSelectorKind.AllPayloads`, `BodyTargetKind.AllPayloads`).
- Rope ports carry three role names (`PortRole.Tie`/`TieA`/`TieB`), and the Run-time guidance checks `Tie` only.
- TypeScript enums are hand mirrors and have drifted. For example, `workshop-observation.ts` lacks `ActivationNodeKind.IntegritySource`, `ActivationOccurrenceKind.Integrity` and `WorkshopGoalKind.IntegrityBroken`.
- Two `ColliderShapeKind` enums disagree, one with unadmitted `Capsule` and `Mesh`. Visible art is accepted as a collider proxy (`SceneGeometryExtractor.BakeProxy`).
- The CPU engine is reached through GPU-named types.
- Player text and engine comments name parts ("A level output can only light a Signal lamp.").

**Approach:** Each contract names a capability and holds lists of instances with package-local ids, so a package declares two, three or four of something with no engine edit. Delivered in five ordered sub-slices (G1–G5), each from published main with its own candidate, full round, review and publication. Every behaviour delivered today keeps its outcome. Each old name, slot and enum member is deleted in the sub-slice that replaces it.

## Boundaries & Constraints

**Always:**
- Element-free (D1–D7): engine code names capabilities, local ids, frames, classes and declared values only. Package data supplies counts, glyphs, capture values, sample layouts, region shapes and target classes.
- Closed sets are enums end to end. A set that crosses the wire is declared once, in the schema (`schemas/workshop_wire.fbs`). Every other set is declared once in C#, and its TypeScript mirror comes only from the G1 generator. Unknown values are refused with a typed reason at bundle, compile, world and wire decode.
- Admission is atomic: a refused declaration, construction or save changes nothing (construction, revision, Undo).
- Outcomes do not depend on declaration order of list instances (Q5 and Q9 reorder).
- Tests follow [testing guidance](../../docs/testing-guidance.md): runs through the production compile path and step. Oracles are independent literals with no production constant. Each tolerance names its defect and sits under half the defect gap. No hashes, mutants, skips or browser runs.
- Every lesson keeps its goals and causal event order (full round per sub-slice).

**Never:**
- A fallback, alias, re-export, migration reader, compatibility helper, flag selecting old or new, or a second path for one behaviour.
- A per-element branch, table or callback; a hand-kept list replacing a discovered one (except the owner-kept solution line, D16).
- Scope owned elsewhere:
  - The signal-domain N-input boolean node: ENGINE-SIGNAL-NODES (`epics.md` "Boolean over levels"). Only the electrical supply node becomes N-input here.
  - Compliant sample `Declared` rows and friction: ENGINE-COMPLIANT-FRICTION. The explicit bed force stays; its per-sample divisor becomes the declared sample count.
  - Wire enums and their TypeScript mirrors (`ElectricalEnable`, `WorkshopCommandKind`, `WorkshopCommandOutcome`, `WorkshopSimulationPhase` in `workshop-observation.ts`) and the raw-integer kind fields (W4): ENGINE-WIRE-ABI.
  - Runtime joins of snap sockets, outlets and immersed ports: ENGINE-LIQUID and ENGINE-GAS-NETWORK. Here they get declaration, extraction and admission only; the observable is snapping.
  - Captured-goal selection of one sensor by local id: `engine-goal-evaluation`.
  - TypeScript-only enums with no C# owner (`BootstrapFailureReason`, `PosePublicationPreparation`, `EventPublicationPreparation`, `SessionFault`, `CloseFindingScenario`, `StressRole`, `StressMessage`) are not mirrors and stay.

## I/O & Edge-Case Matrix

Story acceptance clauses are numbered here A1–A6 in story order, plus A7 (sensor-volumes' withdrawn V4). "Fixture" means a test bundle entry with no element package. Oracle derivations: run log E4.

| Row | Group | Input / State | Expected Output / Behavior | Control / Boundary |
|-----|------|--------------|---------------------------|----------------|
| Q1 | G1 (A6) | Build; every C# enum marked `[MirroredToTypeScript]` | The shipped compiled module's enum object has exactly the C# member names and numeric values, read by a C# test that runs node on the compiled JS and compares with `Enum.GetNames`/`GetValues`; includes the three members missing today | Guard: no runtime TypeScript source declares an `enum` named like a marked C# enum; the four wire mirrors are the guard's named exceptions, owner ENGINE-WIRE-ABI. Failure: a hand mirror missing `IntegritySource` |
| Q2 | G1 (A5) | A package scene whose `col_` `MeshInstance3D` has no `visible = false` | Bundle refused with `BundleErrorCode.VisibleColliderProxy`, naming the node | The same mesh hidden is admitted. Checked fact: every delivered `col_` mesh already carries `visible = false`, so no package changes |
| Q3 | G1 | A fixture declaring Sphere, Box, Cylinder, Tube, Torus and Frustum colliders | One `ColliderShapeKind`; each compiles to its kind and the wire `shape` values are unchanged | An undefined numeric shape in a declaration is refused with its typed reason |
| Q4 | G2 | Lessons and tests using counters, latches and level indicators | Node kinds read `PulseCount`, `Memory`, `Level`; a committed memory record decodes kind `PulseCount` through the wire; behaviour unchanged | Guard: the three old members and `StateLatchRequest` have no hits |
| Q5 | G2 | Fixture supply node with three declared inputs, one per operation, `PowerIn` supplied; all 8 input combinations | And on only at 111; Or on unless 000; Nor on only at 000; Nand on unless 111; Xor on exactly when one input is powered (100, 010, 001), off at 110 and 111 | `PowerIn` unsupplied: off for every combination. The declared input list reversed gives the same outputs. Refused: fewer than two inputs, a duplicate input id, an input bound to no port. The five two-input gate packages keep their truth tables |
| Q6 | G2 | A package socket declaring glyph `res://elements/<Package>/<file>.svg` | Admitted, and the registry's socket presentation carries that path | A missing file is refused at bundle (typed); a socket with no glyph uses its label text |
| Q7 | G2 | Fixture with three rope ports of role `Tie` (distinct `PortId`s); ImpactLever converted | Three ropes, each attached to its own port, each tensions its own anchor; ImpactLever's two ports keep their ropes by `PortId` | Guard: `PortRole.TieA`/`TieB` deleted |
| Q8 | G2 | Fixture puzzle with two inventory rows (part X × 2, part Y × 1) | Two X and one Y placed; a third X refused `InventoryExceeded`; save then load keeps both rows | A save naming an undeclared part, or a row count above its catalogue's, is refused with its typed reason and changes nothing. Run control is present and reused, not re-proved (probe) |
| Q9 | G3 (A7) | One fixture element with residence sensors `a` and `b` on different frame bodies; a ball dwells in `a`, later in `b` | `a` Qualified and Captured while `b` stays Outside, then `b`; per-id results unchanged when the list is reversed | A Captured goal on this owner is refused `AmbiguousCaptureSensor`; on a one-sensor owner it is admitted. Two guides on one element each centre only bodies in their own region |
| Q10 | G3 | Fixture surfaces A (one-sample layout) and B (four samples), `Tension` 500 N/m each, stroke 0.05 m; a 0.5 kg box rests on each | Each box rests at the analytic m·g ÷ Tension = 9.8 mm within 1 mm, so stiffness is independent of layout (failure: an undivided per-sample stiffness gives 2.5 mm on B); a ball on A deflects A and leaves B at 0 | 64 dynamic bodies outside both footprints hold 0 engagement entries; one body on A holds exactly 1; Discard and Reset restore the count. Trampoline's declared four diagonals at spread 1/64 keep its existing tests |
| Q11 | G3 | Receiver sensor and guide selecting class `capture-payload`; ball, bowling ball, tennis ball and balloon declare it | Each is captured | A Weight (no class) is not captured. A selector over two classes admits both. A scene with more than 32 distinct classes is refused `TargetClassCapacity` |
| Q12 | G3 | Fixture chamber region declared `Box`, exit face `NegativeX` | A payload is seated by width on the box's transverse axes and clears along −X | Cannon (Cylinder, `PositiveY`) keeps its tests. Refused: region shape `Sphere`; an undefined face |
| Q13 | G3 | Fixture part with three snap sockets: two joinable, one outlet with capture 0.20 m and 20° (EL-168's numbers) | A pipe mouth at 0.19 m snaps to a joinable socket; at 0.21 m it does not; a mouth on the outlet's own axis at 0.01 m never snaps to it; immersed-port locators admitted with ids | A pair snaps within the smaller of the two sockets' captures, mover or target alike. Refused: 0 or 5 sockets, a declared socket with no locator, a locator with no declaration, duplicate ids. Pipe and bends (0.45 m, 20°) keep their tests |
| Q14 | G4 (A2, NN4) | Fixture slider driven at 0.5 m/s for 2 s; binding `CommittedCoordinate` → `Identity`, From 0, To 1 | The mapped value equals committed travel within 1 mm at every committed tick, so a 0.25 m bar never steps by more than one tick's travel | The same driver on a revolute coordinate follows angle (the renamed `CommittedRevoluteAngle`). NN4: `ClampToEndpoints` on the prismatic coordinate fills a bar between the stops, clamped |
| Q15 | G4 (A3) | Two fixtures, `Wrap` with pitches 0.25 m and 0.4 m, on that slider | At the committed ticks nearest travel k·pitch + 0.1·pitch, k = 0, 1, 2, each reads frac(travel ÷ pitch) of that tick's committed travel within 0.01 | Failure: no wrap reads 1.1 and 2.1; the other fixture's pitch reads 0.76 at k = 1 on the 0.4 m fixture |
| Q16 | G4 (OO12, PP8, BH-8) | `Normalize` with input range [0.1, 0.5] on the slider coordinate and on `CommittedFlowSpeed` | Inputs 0.3, 0.05, 0.6 read 0.5, 0, 1 within 0.01 | BH-8: `CommittedStoredFraction` with `Identity` and no range is unchanged |
| Q17 | G4 (EC-15) | Input range with low = high, and with low > high | Refused at bundle and at compiled admission with `PresentationInputRangeEmpty` | A range of width 1 mm is admitted |
| Q18 | G4 | Fixture hinge whose declared frame turns its axis 30° about X; a cosmetic node bound `JointMotion` to it | While the hinge swings under gravity, the node's world orientation matches the child body's committed rotation within 1° | A coordinate driver writing `LocalRotationZ` is refused; a prismatic `JointMotion` translates along the slider axis |
| Q19 | G4 | Pulley | `CommittedGuideAngle` drives the wheel as `CommittedWheelAngle` did | Guard: old name absent |
| Q20 | G4 (A1) | The qualification fixture: two compliant surfaces, a three-input boolean node, a three-socket snap part with one outlet, two residence sensors, three rope ports, a hinge on a rotated axis | Compiles; in one Run each capability behaves as Q5, Q7, Q9, Q10, Q13 and Q18 state | Reset and save/load restore every instance's state |
| Q21 | G5 | Whole tree | No type, namespace or directory carries GPU in its name for the CPU engine; `WorkshopRejection.GpuAdmission` renamed | `WorkerAotGuard` symbol pins and docs/design links updated; full round passes |
| Q22 | every (A4) | Full local round per sub-slice | Every lesson keeps its goals and causal order | Positions within the game-grade envelope |
| Q23 | G2, G5 | Level-rule refusal; shared engine sources | Text reads "A level output connects only to an input that admits a level."; `PressurePlateTests` pins it; `tools/e2e/cat-052-lamp.test.ts` constant edited, not run | Guard `SharedEngineSourcesNameNoPackage`: no package directory name or multi-word display name appears in shared engine source text |

</intent-contract>

## Code Map

Review tier **engine**. Five sub-slices, keys `engine-capability-instances-a` … `-e`, each published before the next starts (pre-authorised split, Tasks). The sprint key `engine-capability-instances` stays in-progress until `-e` publishes.

### Capability probe

Detail and exercising tests: [run log E2](run-logs/spec-engine-capability-instances.md#e2-capability-probe).

**Present and exercised:**
- Several driven hinges per owner with independent run controls (`ExactCapabilityControlsTests.MultipleDrivenHingesAndSliderCompileExactTargetLanesAndAdmitIndependentRunControls`); a RunControl parameter binding two lanes is already refused at bundle (`BundleValidatorTests.ADriveTargetRunControlBindsOneLaneOnAPartWithExactlyOneDrivenHinge`), so `DeclaredPhysics.RunControls` finds the one validated drive.
- Rotated hinge physics (`ClutchTests.RotatedMounts_PreserveDomainsAndSign_ClosedLoopStaysAtRest_AndDuplicateDriveInRejected`).
- Moving-body visuals from committed poses (`PresentationBodyBinding`).
- Rope admission by domain and attachment role (`PortRoles`, `RopeAttachmentRole`).
- Package icons as resources (`ElementMetadata.IconPath`).
- `ClampToEndpoints`; spatial region and box queries (`QueryUser.CompliantSurfaces`, `.Chambers`).
- Sparse committed interaction state in `PhysicsInteractionSnapshot` (sensor-volumes D14).

**Narrower (delivered here):**
- the supply logic node (two inputs);
- snap mouths (two ends, global capture);
- compliant surface, residence sensor and guide (single slots, fixed layout, dense rows);
- chamber region (cylinder, +Y);
- continuous coordinate driver (revolute only);
- inventory (one row);
- rope roles (three names);
- collider shape enum (duplicate).

**Missing (delivered here):** `[MirroredToTypeScript]` and the generator; `VisibleColliderProxy`; socket glyph paths; `TargetClassId`/`TargetMask`; `Wrap` and `Normalize` with `PresentationInputRange`; `JointMotion`; `AmbiguousCaptureSensor`.

**Direct consumers that change:**
- Packages: the five gates, Counter, StateLatch, SignalLamp, PressurePlate, ImpactLever, Pipe and its bends, Funnel, Receiver, Trampoline, Cannon, Pulley, Clutch, Conveyor, Windmill, Fan, Ball, BowlingBall, TennisBall, Balloon, Battery, Motor, and every package with a `SocketGlyph` (52 files).
- Validators, compilers, world ABI, wire schema and generated bindings, `RuntimeTypeScript.targets`, the UI connection and guidance files, and the tests named in E2.

**Open owner decisions:** none. D16 is settled by the owner's 21 November answer; the report is for awareness.

### Files (owned scope, by group)

- **G1:**
  - New: `tools/EnumMirror/` (generator console project, built and run from `tools/runtime/RuntimeTypeScript.targets` before `tsc`, output under the gitignored generated tree beside `tools/e2e/.wire/`).
  - `MirroredToTypeScriptAttribute` in Abstractions, applied to each mirrored C# enum.
  - `CuriousContraptions.web/wwwroot/workshop-observation.ts` and `clock-ring.ts`: their hand mirrors are deleted and imported from the generated module.
  - `tools/BundleElements/SceneGeometryExtractor.cs` (`BakeProxy`) and `BundleErrorCode`.
  - `ColliderDescriptor.cs` and `PhysicsDeclarationValues.cs`: one `ColliderShapeKind`.
  - Tests: Q1–Q3 in a new `EnumMirrorTests.cs`, `SceneGeometryExtractorTests`, `VisibleSolidColliderTests`.
- **G2:**
  - Activation: `ActivationValues.cs`, `ActivationNetwork.cs`, `WorkshopActivationCompiler.cs`, `ActivationMemory.cs`, `WorkshopCompiledScene.cs`, and the fbs comment on `ActivationMemoryRecord`.
  - Supply: `SupplyContractValues.cs` (`SupplyTerminal.Input` with `LocalSupplyInputId` on `SupplyEndpoint`; `SupplyLogicDescriptor.Inputs`), `SupplyRoutes.cs` (`LogicGateRoute` over an input span), `SupplyRoute.cs`, `PhysicsPresentationRead.cs` (`ElectricalLogicRead` holds per-input powered bits; `ElectricalInputState` deleted), `WorkshopMessages.cs`, and `PortDescriptor.cs`/`PortRoutes.cs` (`PortRole.FirstIn`/`SecondIn` become one `LogicIn`).
  - Glyphs: `SocketPresentation(string Label, string? GlyphPath)`, `BundleValidator` (resource check as for `IconPath`), `ui/WorkshopConnections.cs` (the switch deleted), `ui/WorkshopIcons.cs` (the socket pictograms deleted), and per-package SVGs with their import sidecars produced as each `icon.svg.import` is.
  - Ropes: `PortRole.TieA`/`TieB` deleted; `ui/WorkshopGuidance.cs` detects rope ports by domain (`SimulationDomains.CarriesRopeAttachment`).
  - Run control and inventory: `ParameterDescriptor.cs` (the stale `RunControlLane` comment), `WorkshopPuzzle.cs`, `PuzzleCatalogue.cs`, `WorkshopAuthoringFlatBuffers.cs`, `WorkshopSavePrevalidation.cs`, `WorkshopObservationProjection.cs`, and fbs `inventory_part`/`inventory_count`, which become `inventory: [InventoryRecord]`.
  - Text: `WorkshopConnections.cs` (`LevelDrivesLevelInputOnly` message), `SupplyRoute.cs` loop message, `WorkshopEditRejectedException.cs` comments.
- **G3:**
  - `MechanicalContracts.cs`: `ResidenceSensors`, `PlanarGuides` and `CompliantSurfaces` become lists.
  - `MechanicalContractValues.cs`: local ids, a `Frame` body on the residence and guide descriptors, `CompliantSampleLayout`.
  - `MechanicalPayload`, `CompiledCaptureIdentities`, `CompiledIdentityMap.TryCaptureIdentity`, `WorkshopGoalEvaluator.TryInstalledCapture`.
  - `WorkshopPhysicsCompiler*.cs`, `PhysicsGpuAbi*.cs`, `PhysicsWorldLayout.cs` (dense engagement region deleted).
  - `PhysicsInteractionSnapshot.cs`: sparse `CompliantEngagements` keyed (surface, body), one sample state and offset per declared sample.
  - `WorkshopPhysicsEngine.cs` (`MembraneSamples`, `MembraneSampleSpread` deleted; layout read per surface), `WorkshopPhysicsEngine.Spatial.cs`, `WorkshopPhysicsEngine.Chambers.cs` (`ChamberShape`, `PayloadExitClearance`, width axes), `ChamberRegionValues.cs` (`Shape`, `HalfExtents`, `Exit : BoxFace`).
  - Targets: `TargetSelector.cs`, `ContactWorkDeclarationValues.cs` (`BodyTargetKind`), `MassFrameValues.cs` (`PayloadPolicy` deleted), and `DeclaredPhysics.IsPayload` with its callers.
  - Snap sockets: `SceneGeometry.cs`, `engine/TubeMouthSnap.cs` (renamed `SnapSockets.cs`), `engine/PartDefinition.cs`, `engine/PlacementPose.cs`, `ui/WorkshopGuidance.cs`, `BundleGeometry.cs`, `BundleValidator`, `tools/BundleElements/SceneGeometryExtractor.cs` and `PackageValidator.cs` (locators `Loc_Socket_<Id>`, `Loc_Immersed_<Id>`).
  - The packages listed in the probe; tests Q9–Q13.
- **G4:**
  - `ElementPresentation.cs`: `CommittedCoordinate`, `CommittedGuideAngle`, `Wrap`, `Normalize`, `PresentationInputRange`, `PresentationProperty.JointMotion`; the mapping route table.
  - `WorkshopCompiledScene.cs` and `BundleValidator` (presentation admission), `WorkshopDeclaredPresentation.cs`, `engine/WorkshopVisualBinding.cs` (the joint-axis writer), the Animation evaluator's mapping, and the coordinate-driven bindings of Clutch, Conveyor, Windmill, Fan and Pulley.
  - Tests Q14–Q20, including `CapabilityInstanceQualificationTests.cs` (new).
- **G5:**
  - Types `PhysicsGpuAbi`, `GpuBodyId` and the other `Gpu*` ids, `WorkshopGpuDevice`, `IWorkshopGpuDevice`, `BrowserGpuTransport`, `WorkshopGpuProfile`, `WorkshopGpuOperation`, `WorkshopGpuCandidate`, `GpuDeviceOwnership`, `GpuAdmissionException`; namespace `CuriousContraptions.Gpu`; directory `engine/gpu/` with its `.uid` sidecars; `RuntimeSources.props`; `ui/WorkshopGpu.cs`.
  - `tools/WorkerAotGuard.Tests`, docs/design links, and the shared-engine part-name guard sweep.

### Decisions

All decisions: Decided 21 Dec 2026 by the coordinator under owner delegation. Working: [run log E4](run-logs/spec-engine-capability-instances.md#e4-decision-working).

- **D1 Five sub-slices, rename last.** G1 tooling first, so later renames reach TypeScript through the generator. G5 is the mechanical rename (about 650 files), published last because it collides with every lane.
- **D2 Generator input is an attribute at the owner.** `[MirroredToTypeScript]` on a C# enum is its one declaration of TypeScript use. The generator reflects the built Abstractions family and Core and emits names, values and `[Flags]`. Pinned in the normal build; no list.
- **D3 One collider-shape enum, compiled numbering.** It keeps `Sphere 0 … Frustum 6` (the world ABI and wire `shape` values), declared once in Abstractions. `Capsule` and `Mesh` are deleted. The package bundle is regenerated in the build, and no save or wire value changes.
- **D4 Visible proxy is a `col_` mesh without `visible = false`.** This is the existing hidden-proxy convention, made a typed refusal. `CollisionShape3D` proxies are never drawn.
- **D5 Activation names from the design.** Following [architecture §8](../../docs/design/architecture-and-isolation.md): `PulseCount`, `Memory`, `Level`, values kept; `StateLatchRequest` → `MemoryRequest`.
- **D6 N-input supply node; Xor is exactly one.** The node declares two or more inputs (`LocalSupplyInputId`), with no upper bound. Requirement [element-135](../../docs/planning/requirements.md#element-135) and the delivered package's text ("Exactly one gate") define Xor as exactly one input powered; for two inputs this equals today's A ≠ B. Doc note added to [Multi-Domain](../../docs/design/multi-domain-simulation.md).
- **D7 Glyphs are package SVG resources.** They are referenced by `res://elements/<Package>/…`, validated like `IconPath`, and each package ships its own copy (no sibling references).
- **D8 One rope role.** `Tie` plus `RopeAttachmentRole`; ports are distinguished by `PortId`.
- **D9 Drive identity is the declared coordinate.** `CoordinateReference(kind, index)` into the package's own list is its local id (D1 forbids body ordinals, not declared indices). Exactly-one-lane resolution is already delivered (engine-run-control-table); only the stale comment changes.
- **D10 Inventory is a list end to end.** It runs through the puzzle record, the save and wire `InventoryRecord`, and the observation projection.
- **D11 Lists with local ids and a declared frame body.** Residence sensors and guides name their frame `PackageBodyIndex` (sensor-volumes ruling R5). A Captured goal on an owner with more than one residence sensor is refused `AmbiguousCaptureSensor`; selection by id is `engine-goal-evaluation`'s.
- **D12 Compliant layout and sparse engagement.** `CompliantSampleLayout` lists in-plane spreads (u, v), |u|, |v| < 1; per-sample stiffness is Tension ÷ count ([Constraints §4](../../docs/design/constraints-drives-and-transmissions.md)). Engagement entries live in `PhysicsInteractionSnapshot` only for queried or engaged bodies (E6).
- **D13 Target classes, compiled to a mask.** Packages declare `TargetClassId`s (typed strings) on a part and in a selector (`TargetSelector.Classes`). The compiler interns them per scene into the design's `TargetMask` (u32 on the body record and target set). More than 32 distinct classes in one scene is refused `TargetClassCapacity`: a checked-representation bound, not a population ceiling (engineering rule E5).
- **D14 Region shape and exit.** `Shape` is `Cylinder` or `Box` from the one shape enum, and `Exit` is a `BoxFace` of the region frame. Width checks use the two axes transverse to the exit.
- **D15 Snap sockets.** 1–4 per part (element packages item 3), each with id, kind (`Joinable` or `Outlet`), capture distance and angle, and a `Loc_Socket_<Id>` locator. An outlet never snaps; a pair captures within the smaller capture. Immersed ports (`Loc_Immersed_<Id>`) are carried unread until ENGINE-LIQUID (E6).
- **D16 Solution file line stays explicit.** Audit E14 was closed by the owner's answer of 21 November 2026 (engine-design-gap E14; [registration check](../../docs/delivery-workflow.md#new-package-registration-check)): one guarded `CuriousContraptions.slnx` line per package, since `.slnx` has no wildcard (MSB4014). Every other package list is already derived; the story gets a cited note.
- **D17 Coordinate drivers whatever the kind.** `CommittedRevoluteAngle` becomes `CommittedCoordinate`, reading the named `CoordinateReference` of either kind (radians or metres) continuously. `CommittedPrismaticPhase` stays (a discrete phase).
- **D18 Wrap and Normalize share one declared range.** `PresentationInputRange(Low, High)`, Low < High (EC-15). `Wrap` takes frac((v − Low) ÷ (High − Low)), `Normalize` clamps it to [0, 1]; both interpolate From → To on any scalar physical driver (PP8). OO12 doc note: [Animation §2.2](../../docs/design/animation-and-rendering.md); NN4 and BH-8 in E6.
- **D19 Joint axis from the declared frame.** `JointMotion` rotates about (revolute) or translates along (prismatic) the bound coordinate's axis as the compiler derives it from the joint's base frame. It is admitted only with `CommittedCoordinate`, and a coordinate driver may not write `LocalRotationZ`. `LocalRotationZ` stays for drivers with no joint (pendulum, timers, latch, guide angle).
- **D20 GPU names.** `CuriousContraptions.Gpu` → `CuriousContraptions.Runtime`, `engine/gpu/` → `engine/runtime/` (as `RuntimeSources.props`), `PhysicsGpuAbi` → `PhysicsWorldAbi`, `Gpu<X>Id` → `<X>Id`, `WorkshopGpuDevice` → `WorkshopPhysicsDevice`, `BrowserGpuTransport` → `BrowserSimulationTransport`, `GpuAdmission` → `PhysicsAdmission`. Collisions and the full list: E6.
- **D21 Part names.** Player strings use capability wording or declared display names. Shared engine comments are reworded in each group's files, and G5 adds the guard (Q23) over package directory names and multi-word display names. The four sites the story names are re-keyed by symbol (E5; `ContactWorkImpulse.cs` no longer exists).

### Concurrency and overlap

Inventory: [run log E3](run-logs/spec-engine-capability-instances.md#e3-overlap).
- **ENGINE-SENSOR-VOLUMES:** residence/guide descriptors, `CompiledCaptureIdentities`, `PhysicsInteractionSnapshot`, `PhysicsGpuAbi.Interactions.cs`, `WorkshopPhysicsCompiler.cs`, `BundleValidator`, `Receiver`, the fbs, `DeclaredIndicatorPassageTests`, `LampDetectorGuardTests`, `PressurePlateTests`. G3 re-reads them on its base.
- **ENGINE-ONE-WAY-INSTALL:** `ElementPresentation.cs` (`HasCommittedSample`), `WorkshopDeclaredPresentation.cs`, `MachinePart.cs`, `RuntimeTypeScript.targets`, `tsconfig.runtime.json`, `workshop-observation.ts` tests. Affects G1 and G4.
- **ENGINE-SUPPLY-DEMAND:** `SupplyContractValues.cs` (new `Store` node), `SupplyRoutes.cs` (`CarriesStore`), `SupplyRoute.cs`, `WorkshopSupplyCompiler.cs`, `ElectricalContractValues.cs` (where `LogicGateOperation` stays), `RunControlBindings.cs`, `BundleValidator`, the gate packages, the fbs. G2 designs against its published form.
- **Replan trigger:** at each dispatch, re-key every symbol above on the base; a moved owner or deleted symbol goes back to the coordinator before code.

## Tasks & Acceptance

**Execution** (each group: matching build, maintainability gate, registration check, full round, one candidate commit, independent review, publication):
1. **G1 `-a` (tooling):** generator and attribute, the hand mirrors replaced, one shape enum, `VisibleColliderProxy`. Rows Q1–Q3, Q22.
2. **G2 `-b` (signal and supply):** activation names, the N-input node, glyph assets, the rope role, run-control resolution, inventory list, player text. Rows Q4–Q8, Q22, Q23 (text).
3. **G3 `-c` (mechanical lists):** sensors, guides, surfaces, layout, sparse engagement, target classes, region shape, snap sockets. Rows Q9–Q13, Q22.
4. **G4 `-d` (presentation):** coordinate driver, wrap, normalise, joint axis, guide angle, qualification fixture. Rows Q14–Q20, Q22.
5. **G5 `-e` (names):** the GPU rename and the part-name guard. Rows Q21, Q22, Q23 (guard).

**Pre-authorised split:** any group whose candidate review finds it too large splits once at its listed sub-areas (G2: supply node | the rest; G3: sensors and guides with targets | surfaces | regions and sockets), each part with its own record line here.

**Acceptance Criteria:**
- AC1: Given each matrix row and each story clause (table below), when its test runs on its group's candidate, then it passes and its failure note names the defect it excludes.
- AC2: Given the maintainability gate, then violations are 0 for each candidate.
- AC3: Given each full local round, then failed and skipped are 0 in every project.
- AC4: Given the story *Deletes* and the Deletes list below, when a reviewer searches the published group, then nothing it owns remains, except the solution file's package lines (D16); its guards pass.

## Spec Change Log

1. 21 December 2026: first plan (draft) for the coordinator's independent planning audit.
2. 21 December 2026, self-review (run log E6): E10 placed with ENGINE-GAS-NETWORK; run-control resolution found already delivered, so Q8 and D9 narrowed; D16 cites the owner's E14 closure; AC4 exempts D16; long decisions trimmed into E6; R4 settled, R7 added.

## Design Notes

**Element-free check (eight answers):**
- *Behaviour:* the A1–A7 and Q rows above; retained behaviour is A4 and Q22.
- *Reusable:* the existing laws, unchanged: supply reachability, residence, guide, bed force, chamber, snapping, presentation mappings. Only their cardinality, naming and declared parameters change.
- *Declared:* glyph paths, input lists, socket lists, sample layouts, target classes, region shapes and exits, input ranges, frame bodies, local ids.
- *Execution:* declaration → bundle admission → compiled rows and handles → the existing L2–L8 stages and presentation evaluators. State is in the world bytes or `PhysicsInteractionSnapshot`, so Reset, Discard and save/load follow the existing paths.
- *Owners:* unchanged writers. Engagement entries belong to L8 commit, one presentation writer per property.
- *Generality:* Q5, Q9, Q10, Q12, Q13, Q15 and Q20 use fixtures no package matches, with reorder, control and refusal cases.
- *Deleted:* the list below.
- *Uncertain:* none required now (D16 reported).

**Deletes** (each in its group): `ActivationNodeKind.Counter`/`StateLatch`/`LevelIndicator`, `StateLatchRequest`; `SupplyTerminal.FirstIn`/`SecondIn`, `ElectricalInputState`, `PortRole.FirstIn`/`SecondIn`/`TieA`/`TieB`; `SocketGlyph` and the glyph switch and pictograms; `TubeEnd`, `TubeMouthEnd`, `TubeMouthDescriptor`, `TubeMouthParameterBinding`, `TubeMouthSnap` constants; `IResidenceSensorElement.ResidenceSensor`, `IPlanarGuideElement.PlanarGuide`, `ICompliantSurfaceElement.CompliantSurface` singulars; `MembraneSamples`, `MembraneSampleSpread`, the dense engagement region; the fixed chamber cylinder and +Y exit; `CommittedWheelAngle`, `CommittedRevoluteAngle`; coordinate-driven `LocalRotationZ`; `PayloadPolicy`, both `AllPayloads`, `IsPayload`; the single inventory fields; the duplicate shape enum with `Capsule`, `Mesh`; the hand TypeScript mirrors of non-wire enums; the GPU names; part names in shared engine text. The `MachinePart` fixed hinge and slider axes the story names were deleted before `26c98e5a` (E5).

**Risks:**
- R1 G5's rename collides with every open lane; it is published last and alone, and lanes started after it re-key by symbol.
- R2 The Xor change is invisible for two inputs, but a closure review re-checks EL-135 against Q5.
- R3 Sparse engagement moved to the snapshot could alter Trampoline's first-contact substep; its tests are the check, and a changed outcome is a product defect, not a re-tune.
- R4 Glyph import sidecars: each package icon's `icon.svg.import` is a committed `importer="keep"` remap from Godot's import step, and Godot is installed locally; G2 produces glyph sidecars the same way.
- R7 The five coordinate-driven `LocalRotationZ` bindings (Clutch ×2, Conveyor, Windmill, Fan) move to `JointMotion`; where a node's local Z is not its joint axis the visible spin changes, which is the defect D19 fixes, and the G4 review checks each.
- R5 Generator and wire TypeScript share `RuntimeTypeScript.targets` with ENGINE-ONE-WAY-INSTALL's edits.
- R6 The 32-class bound (D13) is new; if a reviewer finds it an arbitrary ceiling, the alternative is a scene-sized bitset (E4).

## Verification

**Commands:** the [local verification commands](../../docs/delivery-workflow.md#local-test-authority), with the pinned toolchain; the maintainability gate; the registration filter (renamed classes listed per group).

### Acceptance-to-test table

| Clause | Test (planned) |
|---|---|
| A1 qualification fixture | Q20 `CapabilityInstanceQualificationTests.TheQualificationFixtureBehavesByItsDeclaration` |
| A2 prismatic coordinate binding | Q14 |
| A3 wrap at two pitches | Q15 |
| A4 lessons unchanged | Q22 full rounds |
| A5 visible proxy refused | Q2 |
| A6 generated enum matches owner | Q1 |
| A7 two sensors independent (V4) | Q9 |
| OO12, PP8, BH-8 | Q16 |
| NN4 | Q14 (clamped bar) |
| R29 EC-15 | Q17 |
| Contract: activation names / N-input / sockets and glyphs / lists and layout / presentation axes and drivers / coordinate drivers and wrap / region, controls, inventory, mask / rope roles / generator and package list / proxy and shape enum / player text / engine names | Q4 / Q5 / Q6, Q13 / Q9–Q11 / Q18, Q19 / Q14, Q15 / Q8, Q11, Q12 / Q7 / Q1, D16 / Q2, Q3 / Q23 / Q21 |
| Deletes | AC4 searches; guards in Q1, Q4, Q7, Q19, Q23 |

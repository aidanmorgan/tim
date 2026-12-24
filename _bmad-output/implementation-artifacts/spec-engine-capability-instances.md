---
title: 'Shared contracts stop encoding one product''s shape (ENGINE-CAPABILITY-INSTANCES)'
type: 'refactor'
created: '2026-12-21'
status: 'in-progress'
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
- **Run log:** [run-logs/spec-engine-capability-instances.md](run-logs/spec-engine-capability-instances.md): probe detail E2, overlap inventory E3, decision working E4, self-check E5, self-review E6, audit repair E7, re-audit repair and the enum classification E8, recheck repair E9. Every symbol below was located on `26c98e5a`; the story's line citations predate it and several have drifted (E5), so the Code Map is keyed by symbol.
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
- Closed sets are enums end to end, under one rule (D2): a set whose value crosses a worker or thread boundary in any encoded record (FlatBuffers, a shared-memory ring or a hand-laid worker record) is a schema enum in `schemas/workshop_wire.fbs` and reaches TypeScript only through `flatc`; every other mirrored set reaches TypeScript only through the G1 generator. Unknown values are refused with a typed reason at bundle, compile, world and wire decode. A hand-written by-name or order table that encodes a set into a record or decodes one out of it is a review-time D2 check, performed by each slice's informed review.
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
  - Typing the raw-integer wire fields as schema enum fields (W4), ring layouts joining the schema, and deleting C# owners that duplicate schema enums: ENGINE-WIRE-ABI (owner decision 24p). G1 declares the schema enums and moves TypeScript onto them; each C# owner stays, checked member for member against its schema enum by S14's `WireEnumMirrorTests` (seven pairs today).
  - Runtime joins of snap sockets, outlets and immersed ports: ENGINE-LIQUID and ENGINE-GAS-NETWORK. Here they get declaration, extraction and admission only; the observable is snapping.
  - Captured-goal selection of one sensor by local id: `engine-goal-evaluation`.
  - The eight TypeScript-only enums with no C# owner (E8, corrected in E24: `StatusMode`, `BootstrapFailureReason`, two local `Phase`s, `CloseFindingScenario`, `SessionFault`, `StressRole`, `StressMessage`) are not mirrors and stay. `ObservationRefusal`, `ObservationQuery` and `DiagnosticCategory` had C# owners (`WorkshopObservationRefusal`, `WorkshopObservationQuery`, `WorkshopDiagnosticCategory`); B2a moved them to Abstractions, marked them `[MirroredToTypeScript]` and deleted the hand copies (E24).

## I/O & Edge-Case Matrix

Story acceptance clauses are numbered here A1–A6 in story order, plus A7 (sensor-volumes' withdrawn V4). "Fixture" means a test bundle entry with no element package. Oracle derivations: run log E4.

| Row | Group | Input / State | Expected Output / Behavior | Control / Boundary |
|-----|------|--------------|---------------------------|----------------|
| Q1 | G1 (A6) | Build, with run log E8's classification of all 59 non-test TypeScript enums | Each generator enum has exactly its C# owner's member names and values, read by a C# test that runs node on the shipped compiled JS; each schema enum G1 adds (`ActivationNodeKind`, `ActivationOccurrenceKind` and the rest of E8) equals its C# owner member for member through the generated C# and TypeScript; the three members missing today are present | Guard: no runtime TypeScript source hand-declares an `enum` named like a C# enum (reflected from the built assemblies) or a schema enum (parsed from the fbs); neither set is listed by hand, and TypeScript-only enums stay legal. Failure: a hand mirror missing `IntegritySource` |
| Q2 | G1 (A5) | A package scene whose `col_` `MeshInstance3D` has no `visible = false` | Bundle refused with `BundleErrorCode.VisibleColliderProxy`, naming the node | The same mesh hidden is admitted. Checked fact: every delivered `col_` mesh already carries `visible = false`, so no package changes |
| Q3 | G1 | A fixture declaring Sphere, Box, Cylinder, Tube, Torus and Frustum colliders | One `ColliderShapeKind`; each compiles to its kind and the wire `shape` values are unchanged | An undefined numeric shape in a declaration is refused with its typed reason |
| Q4 | G2 | Lessons and tests using counters, latches and level indicators | Node kinds read `PulseCount`, `Memory`, `Level`; a committed memory record decodes kind `PulseCount` through the wire; behaviour unchanged | Guard: the three old members and `StateLatchRequest` have no hits |
| Q5 | G2 | Fixture supply node with three declared inputs, one per operation, `PowerIn` supplied; all 8 input combinations | And on only at 111; Or on unless 000; Nor on only at 000; Nand on unless 111; Xor on exactly when one input is powered (100, 010, 001), off at 110 and 111 | `PowerIn` unsupplied: off for every combination. The declared input list reversed gives the same outputs. Refused: fewer than two or more than 256 inputs, a duplicate input id, an input that neither a port nor an internal edge feeds, an input bound by two ports (reworded 21 December 2026 by the coordinator under owner delegation, B1 review informed F1 and blind F1). An input fed by an internal edge alone is admitted and evaluated. The five two-input gate packages keep their truth tables |
| Q6 | G2 | A package socket declaring glyph `res://elements/<Package>/<file>.svg` | Admitted, and the registry's socket presentation carries that path | A missing file is refused at bundle (typed); a socket with no glyph uses its label text |
| Q7 | G2 | Fixture with three rope ports of role `Tie` (distinct `PortId`s); ImpactLever converted | Three ropes, each attached to its own port, each tensions its own anchor; ImpactLever's two ports keep their ropes by `PortId` | Guard: `PortRole.TieA`/`TieB` deleted |
| Q8 | G2 | Fixture puzzle with two inventory rows (part X × 2, part Y × 1) | Two X and one Y placed; a third X refused `InventoryExceeded`; save then load keeps both rows | A save naming an undeclared part, or a row count above its catalogue's, is refused with its typed reason and changes nothing. Run control is present and reused, not re-proved (probe) |
| Q9 | G3 (A7) | One fixture element with residence sensors `a` and `b` on different frame bodies; a ball dwells in `a`, later in `b`. Two guides `g1`, `g2` on one weightless element; a ball 1.2 m off `g1`'s axis inside `g1`'s region | `a` Qualified and Captured while `b` stays Outside, then `b`; per-id results unchanged when the lists are reversed. The ball's lateral speed toward `g1`'s axis after 0.1 s is 0.08 m/s within 0.01 (saturated 0.8 m/s²; failure: a swapped guide pushes the other way, an overriding one gives 0) | A Captured goal on this owner is refused `AmbiguousCaptureSensor`; on a one-sensor owner it is admitted only when that sensor rides the goal's target body (the owner's root), and a sole sensor on another frame body is refused `CaptureFrameIsNotGoalTarget`. A ball in neither guide's region gains no lateral speed; a guide on a moved frame body follows that body's current pose |
| Q10 | G3 | Fixture surfaces A (one-sample layout) and B (four samples), `Tension` 500 N/m each, stroke 0.05 m; a 0.5 kg box rests on each | Each box rests at the analytic m·g ÷ Tension = 9.8 mm within 1 mm, so stiffness is independent of layout (failure: an undivided per-sample stiffness gives 2.5 mm on B); a ball on A deflects A and leaves B at 0 | 64 dynamic bodies outside both footprints hold 0 engagement entries; one body on A holds exactly 1; Discard and Reset restore the count. Trampoline's declared four diagonals at spread 1/64 keep its existing tests |
| Q11 | G3 | Receiver sensor and guide selecting class `capture-payload`; ball, bowling ball, tennis ball, baseball and balloon declare it | Each is captured; Baseball keeps its basket-capture test | A Weight (no class) is not captured. A selector over two classes admits both. A scene with 40 distinct classes compiles, and a body of class 37 is admitted only by a selector naming it (boundary past one 32-bit word) |
| Q12 | G3 | Fixture chamber region declared `Box`, exit face `NegativeX` | A payload is seated by width on the box's transverse axes and clears along −X | Cannon (Cylinder, `PositiveY`) keeps its tests. Refused: region shape `Sphere`; an undefined face |
| Q13 | G3 | Fixture part with three snap sockets: two joinable with capture 0.20 m and 20° (EL-168's numbers), one outlet. A Pipe with `length` set to 2 m | A mouth 0.19 m from a joinable socket snaps; at 0.21 m it does not; a mouth on the outlet's axis at 0.01 m never snaps to it; immersed-port locators admitted with ids. The resized Pipe snaps at its new mouth positions (`SocketParameterBinding`); the default length is the control | A pair snaps within the smaller capture, mover or target alike. Refused: an explicitly declared empty socket list, 5 sockets, a declared socket with no locator, a locator with no declaration, duplicate ids, a `SocketParameterBinding` on a `HalfExtent*` or `Radius` component (`SocketBindingComponentNotOffset`); a part with no socket capability is valid. Pipe, both bends, Funnel, BallDetector and PoweredGate, declared at today's 0.45 m and 20°, keep their snapping behaviour |
| Q14 | G4 (A2, NN4) | Fixture slider driven at 0.5 m/s for 2 s; binding `CommittedCoordinate` → `Identity`, From 0, To 1 | The mapped value equals committed travel within 1 mm at every committed tick, so a 0.25 m bar never steps by more than one tick's travel | The same driver on a revolute coordinate follows angle (the renamed `CommittedRevoluteAngle`). NN4: `ClampToEndpoints` on the prismatic coordinate fills a bar between the stops, clamped |
| Q15 | G4 (A3) | Two fixtures, `Wrap` with pitches 0.25 m and 0.4 m, on that slider | At the committed ticks nearest travel k·pitch + 0.1·pitch, k = 0, 1, 2, each reads frac(travel ÷ pitch) of that tick's committed travel within 0.01 | Failure: no wrap reads 1.1 and 2.1; the other fixture's pitch reads 0.76 at k = 1 on the 0.4 m fixture |
| Q16 | G4 (OO12, PP8, BH-8) | `Normalize` with input range [0.1, 0.5] on the slider coordinate and on `CommittedFlowSpeed`, through bundle admission, the wire codec and the evaluator | Inputs 0.3, 0.05, 0.6 read 0.5, 0, 1 within 0.01 | BH-8: `CommittedStoredFraction` with `Identity` and no range is unchanged |
| Q17 | G4 (EC-15) | Input range with low = high, and with low > high | Refused at bundle, at compiled admission and at wire decode with `PresentationInputRangeEmpty` | A range of width 1 mm is admitted |
| Q18 | G4 | Fixture hinge whose declared frame turns its axis 30° about X; a cosmetic node bound `JointMotion` to it | While the hinge swings under gravity, the node's world orientation matches the child body's committed rotation within 1° | A coordinate driver writing `LocalRotationZ` is refused. Two rotation writers on one node in one selection are refused; Fan's flow-mode `LocalRotationZ` and shaft-mode `JointMotion` on one node are admitted (exclusive selections). A prismatic `JointMotion` translates along the slider axis |
| Q19 | G4 | Pulley | `CommittedGuideAngle` drives the wheel as `CommittedWheelAngle` did | Guard: old name absent |
| Q20 | G4 (A1) | The qualification fixture: two compliant surfaces, a three-input boolean node, a three-socket snap part with one outlet, two residence sensors, three rope ports, a hinge on a rotated axis | Compiles; in one Run each capability behaves as Q5, Q7, Q9, Q10, Q13 and Q18 state | Reset and save/load restore every instance's state |
| Q21 | G5 | Whole tree | No type, namespace or directory carries GPU in its name for the CPU engine; `WorkshopRejection.GpuAdmission` renamed | `WorkerAotGuard` symbol pins and docs/design links updated; full round passes |
| Q22 | every (A4) | Full local round per sub-slice | Every lesson keeps its goals and causal order | Positions within the game-grade envelope |
| Q23 | G2, G5 | Player text; shared engine and UI sources | The level refusal reads "A level output connects only to an input that admits a level." (`PressurePlateTests` pins it; `tools/e2e/cat-052-lamp.test.ts` constant edited, not run); `ui/Workshop.cs`'s friction and fall-comparison hints use capability wording | Guard `SharedEngineSourcesNameNoPackage`: in string literals (not comments) of the Abstractions projects, Simulation, Bundle, Core, all of `engine/` (so G5's rename stays covered), `CuriousContraptions.Animation`, the worker projects and `ui/`, no whole-token, case-sensitive match of any package display or directory name, single words included ("Basketball"); tests, tools and `elements/` are out of scope; identifiers are Q21's; no exception list |
| Q24 | G2 | Fixture `And` node with 40 declared inputs, all powered, then input 33 off | Output on, then off; the decoded logic read reports 40 inputs and exactly the powered set (input 33 is bit 1 of word 1) | Control: a two-input node's read. A read whose powered words exceed its input count is refused at decode |
| Q25 | G3 | Fixture owner with surfaces `a` and `b`, each with a deflection binding naming its local id; a box rests on `a` only, later on `b` only | `a`'s node moves while `b`'s stays at its rest value, then the reverse | A binding naming an undeclared surface id is refused at bundle; the surface read decodes from the wire per (frame, local id) |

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

**Missing (delivered here):** `[MirroredToTypeScript]` and the generator; `VisibleColliderProxy`; socket glyph paths; `SocketParameterBinding`; `TargetClassId` and the scene class bitset; `Wrap` and `Normalize` with `PresentationInputRange`; `JointMotion`; surface bindings by local id; an unbounded logic-input read; `AmbiguousCaptureSensor`.

**Direct consumers that change:**
- Packages: the five gates, LinearPusher, Counter, StateLatch, SignalLamp, PressurePlate, ImpactLever, Pipe and its bends, Funnel, BallDetector, PoweredGate, Receiver, Trampoline, Cannon, Pulley, Clutch, Conveyor, Windmill, Fan, Ball, BowlingBall, TennisBall, Baseball, Balloon, Battery, Motor, every package with a `SocketGlyph` (52 files) and every one using a shared `PortId` static (177 uses in packages, 713 in tests).
- Validators, compilers, world ABI, wire schema and generated bindings, `RuntimeTypeScript.targets`, the UI connection and guidance files, and the tests named in E2.

**Open owner decisions:** none. D16 is settled by the owner's 21 November answer; the report is for awareness.

### Files (owned scope, by group)

- **G1:**
  - New: `tools/EnumMirror/` (generator console project, built and run from `tools/runtime/RuntimeTypeScript.targets` before `tsc`, output under the gitignored generated tree beside `tools/e2e/.wire/`).
  - `MirroredToTypeScriptAttribute` in Abstractions, applied to each mirrored C# enum.
  - `schemas/workshop_wire.fbs`: one schema enum per boundary-crossing set in E8, declarations only (fields stay raw until W4). `WireEnumMirrorTests` gains each new pair plus the three it lacks today (`BodySleepPhase`, `DriveArrival`, `PrismaticDrivePhase`).
  - `SimulationDomain` is a plain `uint` schema enum with explicit values (None 0, Mechanical 1, Electrical 2, Signal 4, Fluid 8, Audio 16, Rope 32), not `bit_flags`, whose values are bit positions.
  - `tools/runtime/worker-contracts.ts`, `tools/runtime/event-ring-fixture.ts`, `clock-ring.ts` and the deferred `tools/e2e/cat-062b.test.ts`, `cat-015b.test.ts` (`CapturePhase`) and `clock-master.test.ts` (`CommandRejection`): their copies of C# sets are deleted and import the schema enums (e2e edited, not run).
  - `CuriousContraptions.web/wwwroot/workshop-observation.ts` and `clock-ring.ts`: every hand enum is deleted and imported from the generator output or the `flatc` output (`tools/e2e/.wire/`).
  - `tools/BundleElements/SceneGeometryExtractor.cs` (`BakeProxy`) and `BundleErrorCode`.
  - `ColliderDescriptor.cs` and `PhysicsDeclarationValues.cs`: one `ColliderShapeKind`.
  - Tests: Q1–Q3 in a new `EnumMirrorTests.cs`, `SceneGeometryExtractorTests`, `VisibleSolidColliderTests`.
- **G2:**
  - Activation: `ActivationValues.cs`, `ActivationNetwork.cs`, `WorkshopActivationCompiler.cs`, `ActivationMemory.cs`, `WorkshopCompiledScene.cs`, and the fbs comment on `ActivationMemoryRecord`.
  - Supply: `SupplyContractValues.cs` (`SupplyTerminal.Input` with `LocalSupplyInputId` on `SupplyEndpoint`; `SupplyLogicDescriptor.Inputs`), `SupplyRoutes.cs` (`LogicGateRoute` over an input span), `SupplyRoute.cs`, `PhysicsPresentationRead.cs` (`ElectricalLogicRead` carries an input count and u32 powered words, input i at bit i % 32 of word i ÷ 32; `ElectricalInputState` deleted), `WorkshopMessages.cs`, the fbs struct `ElectricalLogicRecord` (`inputs: uint8`) replaced by table `ElectricalLogicReadRecord` (`input_count`, `powered: [uint]`) with its codec in `WorkshopWireFlatBuffers.cs` and the observed shape (`ObservedLogic` in `workshop-observation.ts`), and `PortDescriptor.cs`/`PortRoutes.cs` (`PortRole.FirstIn`/`SecondIn` and their rows deleted: every electrical input uses `PowerIn`, told apart by `PortId` and its `SupplyPortBinding`).
  - Port ids: the thirteen `PortId` statics in `PortId.cs` are deleted; each package and test declares its own ids.
  - D2 completeness (B2a): `schemas/workshop_wire.fbs` (49 schema enum declarations), `WireEnumMirrorTests` (pairs and the completeness guard), the two tests that import `CuriousContraptions.Wire` (`PayloadInstanceTests`, `WorkshopSaveRejectionTests`: owner aliases), `clock-ring.ts` and its typed callers (Simulation `worker.ts`, `tools/runtime/clock-master-thread.ts`), and the TypeScript harnesses that wrote enum numbers (`animation-worker-harness.ts`, `workshop-animation-output.test.ts`, `workshop-clock-ring.test.ts`).
  - Glyphs: `SocketPresentation(string Label, string? GlyphPath)`, `BundleValidator` (resource check as for `IconPath`), `ui/WorkshopConnections.cs` (the switch deleted), `ui/WorkshopIcons.cs` (the socket pictograms deleted), and per-package SVGs with their import sidecars produced as each `icon.svg.import` is.
  - Ropes: `PortRole.TieA`/`TieB` deleted; `ui/WorkshopGuidance.cs` detects rope ports by domain (`SimulationDomains.CarriesRopeAttachment`).
  - Run control and inventory: `ParameterDescriptor.cs` (the stale `RunControlLane` comment), `WorkshopPuzzle.cs`, `PuzzleCatalogue.cs`, `WorkshopAuthoringFlatBuffers.cs`, `WorkshopSavePrevalidation.cs`, `WorkshopObservationProjection.cs`, and fbs `inventory_part`/`inventory_count`, which become `inventory: [InventoryRecord]`.
  - Text: `WorkshopConnections.cs` (`LevelDrivesLevelInputOnly` message), `SupplyRoute.cs` loop message, `WorkshopEditRejectedException.cs` comments, `ui/Workshop.cs` lines 382 and 909 (the friction and Basketball hints), and the other literals the Q23 scan finds today: `AirflowValues.cs:174` ("Receiver sample weights…"), `ActivationNetwork.cs:228`, `:277` and `:1381` ("Counter…"), `ui/WorkshopPuzzle.cs:90` ("…the Receiver’s capture settings…") and `WorkshopConnections.cs:137` ("…a Signal lamp.").
  - Comments (Deletes; the same scan over comments): `ActivationMemory.cs:9`, `:11`, `:84`; `ActivationValues.cs:12`, `:175`; `ActivationNetwork.cs:243`, `:288`, `:455`, `:688`, `:2059`; `OrientationSensorDeclarationValues.cs:11` (Domino); `AirflowValues.cs:63` and `WorkshopPhysicsEngine.Airflow.cs:85`, `:86` (sample weight, receiver field); Simulation `worker.ts:274` ("Delay 0"). Each is reworded by role, generic words in lower case.
- **G3:**
  - `MechanicalContracts.cs`: `ResidenceSensors`, `PlanarGuides` and `CompliantSurfaces` become lists.
  - `MechanicalContractValues.cs`: local ids, a `Frame` body on the residence and guide descriptors, `CompliantSampleLayout`.
  - `MechanicalPayload`, `CompiledCaptureIdentities`, `CompiledIdentityMap.TryCaptureIdentity`, `WorkshopGoalEvaluator.TryInstalledCapture` (C1 deleted the last two with `TryCapture` and `ResidenceSensorCount`; content admission, scene installation, goal evaluation and wake share one rule, `WorkshopGoalEvaluator.Installation`).
  - `WorkshopPhysicsCompiler*.cs`, `PhysicsGpuAbi*.cs`, `PhysicsWorldLayout.cs` (dense engagement region deleted).
  - `PhysicsInteractionSnapshot.cs`: sparse `CompliantEngagements` keyed (surface, body), one sample state and offset per declared sample.
  - `WorkshopPhysicsEngine.cs` (`MembraneSamples`, `MembraneSampleSpread` deleted; layout read per surface), `WorkshopPhysicsEngine.Spatial.cs`, `WorkshopPhysicsEngine.Chambers.cs` (`ChamberShape`, `PayloadExitClearance`, width axes), `ChamberRegionValues.cs` (`Shape`, `HalfExtents`, `Exit : BoxFace`).
  - Targets: `TargetSelector.cs`, `ContactWorkDeclarationValues.cs` (`BodyTargetKind`), `MassFrameValues.cs` (`PayloadPolicy` deleted), `DeclaredPhysics.IsPayload` with its callers, `PhysicsGpuAbi.Interactions.cs` (`TryDecodePayload`, `TargetAdmits`), the fbs body declaration's `payload` (becomes the interned class mask `target_mask: [uint]`, with the scene's `target_class_count` on the scene record and each class set's mask beside its selector; the compiled scene already interns its classes, so the worker reads masks and never compares class names; decided by the coordinator, 24 December 2026, D4), and `PhysicsWorldLayout` (a scene-sized class region). A changed member of a schema-paired set (`BodyTargetKind`, `BoxFace`) changes its `schemas/workshop_wire.fbs` declaration too (B2a, run log E22).
  - Surface bindings: `PresentationBinding` gains the surface local id; `WorkshopDeclaredPresentation.QuerySurfaceDeflection` resolves (owner, local id); `CompliantSurfaceRead` and fbs `CompliantSurfaceReadRecord` key (frame, local id); `CompiledPresentationRecord` gains `surface`; codec in `WorkshopWireFlatBuffers.cs`.
  - Snap sockets: `SceneGeometry.cs`, `engine/TubeMouthSnap.cs` (renamed `SnapSockets.cs`), `engine/PartDefinition.cs`, `engine/PlacementPose.cs`, `ui/WorkshopGuidance.cs`, `BundleGeometry.cs`, `BundleValidator`, `tools/BundleElements/SceneGeometryExtractor.cs` and `PackageValidator.cs` (locators `Loc_Socket_<Id>`, `Loc_Immersed_<Id>`); `SocketParameterBinding` replaces `TubeMouthParameterBinding` in `IParameterizedGeometryElement`, `BundleSchema.cs` and `BundleGeometry.cs`; the scenes of Pipe, both bends, Funnel, BallDetector and PoweredGate rename `Loc_Port_mouth_*`.
  - The packages listed in the probe; tests Q9–Q13.
  - C1 consumers found at dispatch (run log E35): `CapabilityBodyTargetSetRecord` (fbs and codec), `RunControlBindings.IsBoundToMechanicalFeatures`, `BundleSchema` (`PayloadPolicy` converter, sensor and guide reads), `PhysicsDeclarations.SpatialPolicyRegistration`, `MachineWorld.Gpu.TelemetryBody`, `SimBody.Payload` and `ContactQualification`, the chamber, touch and contact-work target matches, `ChamberReadValidation`, `PhysicsContactWorkRead`, `ActivationNetwork` (contact target), `WorkshopGoalWake`, `PuzzleDefinitionReader.CheckCapture`, `AdmissionRefusal`, the `PhysicsGpuAbi.Header` counts and `WireEnumMirrorTests.Roles`/`.Semantic`.
- **G4:**
  - `ElementPresentation.cs`: `CommittedCoordinate`, `CommittedGuideAngle`, `Wrap`, `Normalize`, `PresentationInputRange`, `PresentationProperty.JointMotion`; the mapping route table.
  - `WorkshopCompiledScene.cs` and `BundleValidator` (presentation admission), `WorkshopDeclaredPresentation.cs`, `engine/WorkshopVisualBinding.cs` (the joint-axis writer), the Animation evaluator's mapping, and the coordinate-driven bindings of Clutch, Conveyor, Windmill, Fan and Pulley.
  - Wire: fbs `CapabilityPresentationBindingRecord` gains `input_low` and `input_high`, and `CompiledPresentationRecord` the compiled `joint_axis: Vec3f`, with their codec in `WorkshopWireFlatBuffers.Compiled.cs`; compiled admission checks a `CommittedCoordinate` binding's coordinate kind against its `actuator` record. The `PresentationDriver`, `PresentationProperty` and `PresentationValueMapping` renames and additions change their `schemas/workshop_wire.fbs` declarations too (B2a, run log E22).
  - `PresentationSelection.EffectiveProperties`: a revolute `JointMotion` maps to the rotation channel `LocalRotationZ` writes, a prismatic one to `LocalX`, `LocalY`, `LocalZ`.
  - Tests Q14–Q20, including `CapabilityInstanceQualificationTests.cs` (new).
- **G5:**
  - Types `PhysicsGpuAbi`, `GpuBodyId` and the other `Gpu*` ids, `WorkshopGpuDevice`, `IWorkshopGpuDevice`, `BrowserGpuTransport`, `WorkshopGpuProfile`, `WorkshopGpuOperation`, `WorkshopGpuCandidate`, `GpuDeviceOwnership`, `GpuAdmissionException`; namespace `CuriousContraptions.Gpu`; directory `engine/gpu/` with its `.uid` sidecars; `RuntimeSources.props`; `ui/WorkshopGpu.cs`.
  - `tools/WorkerAotGuard.Tests`, docs/design links, and the shared-engine part-name guard sweep.

### Decisions

All decisions: Decided 21 Dec 2026 by the coordinator under owner delegation. Working: [run log E4](run-logs/spec-engine-capability-instances.md#e4-decision-working).

- **D1 Five sub-slices, rename last.** G1 tooling first, so later renames reach TypeScript through the generator. G5 is the mechanical rename (about 650 files), published last because it collides with every lane.
- **D2 One rule for mirrored sets.** A set whose value crosses a worker or thread boundary in any encoded record (FlatBuffers, ring, hand-laid worker record) is a schema enum (TypeScript from `flatc`); any other mirrored set carries `[MirroredToTypeScript]` for the generator. E8 classifies all 59: 4 schema today, 39 added in G1, 3 copies replaced, 2 generated, 11 TypeScript-only.
- **D3 One collider-shape enum, compiled numbering.** It keeps `Sphere 0 … Frustum 6` (the world ABI and wire `shape` values), declared once in Abstractions. `Capsule` and `Mesh` are deleted. The package bundle is regenerated in the build, and no save or wire value changes.
- **D4 Visible proxy is a `col_` mesh without `visible = false`.** This is the existing hidden-proxy convention, made a typed refusal. `CollisionShape3D` proxies are never drawn.
- **D5 Activation names from the design.** Following [architecture §8](../../docs/design/architecture-and-isolation.md): `PulseCount`, `Memory`, `Level`, values kept; `StateLatchRequest` → `MemoryRequest`.
- **D6 N-input supply node; Xor is exactly one.** The node declares two or more inputs (`LocalSupplyInputId`), with no upper bound. Requirement [element-135](../../docs/planning/requirements.md#element-135) and the delivered package's text ("Exactly one gate") define Xor as exactly one input powered; for two inputs this equals today's A ≠ B ([Multi-Domain](../../docs/design/multi-domain-simulation.md) note). The read carries an input count and u32 powered words, so no input bound reaches the wire.
- **D7 Glyphs are package SVG resources.** They are referenced by `res://elements/<Package>/…`, validated like `IconPath`, and each package ships its own copy (no sibling references).
- **D8 Ports are package-local.** `PortRole.FirstIn`, `SecondIn`, `TieA`, `TieB` and their route rows are deleted; inputs use their domain's existing role (`PowerIn`, `Tie`) and are told apart by `PortId`. The thirteen shared `PortId` statics are deleted; packages declare their own ids (element packages item 3), and Abstractions keeps the type.
- **D9 Drive identity is the declared coordinate.** `CoordinateReference(kind, index)` into the package's own list is its local id (D1 forbids body ordinals, not declared indices). Exactly-one-lane resolution is already delivered (engine-run-control-table); only the stale comment changes.
- **D10 Inventory is a list end to end.** It runs through the puzzle record, the save and wire `InventoryRecord`, and the observation projection.
- **D11 Lists with local ids and a declared frame body.** Residence sensors and guides name their frame `PackageBodyIndex` (sensor-volumes ruling R5). A Captured goal on an owner with more than one residence sensor is refused `AmbiguousCaptureSensor`. A Captured goal names an owner and a body, never a sensor, and its target is the owner's root body, so an owner's sole sensor must ride that body: one on any other frame body could never satisfy the goal and is refused `CaptureFrameIsNotGoalTarget` (reason 65). Both refusals apply at content admission and at the scene install boundary, which refuses the goal as a puzzle-settings edit carrying the typed reason; at that boundary an owner with no sensor installs and its goal waits. Selection by id is `engine-goal-evaluation`'s.
- **D12 Compliant layout and sparse engagement.** `CompliantSampleLayout` lists in-plane spreads (u, v), |u|, |v| < 1; per-sample stiffness is Tension ÷ count ([Constraints §4](../../docs/design/constraints-drives-and-transmissions.md)). Engagement entries live in `PhysicsInteractionSnapshot` only for queried or engaged bodies (E6).
- **D13 Target classes, scene-sized.** Packages declare `TargetClassId`s (typed strings) on a part and in a selector (`TargetSelector.Classes`). The compiler interns a scene's classes into the design's `TargetMask` as ⌈classes ÷ 32⌉ u32 words per body and per target set, sized at compile; no class ceiling.
- **D14 Region shape and exit.** `Shape` is `Cylinder` or `Box` from the one shape enum, and `Exit` is a `BoxFace` of the region frame. Width checks use the two axes transverse to the exit.
- **D15 Snap sockets.** A declared list holds 1–4 (element packages item 3), each with id, kind (`Joinable` or `Outlet`), capture distance and angle, and a `Loc_Socket_<Id>` locator; its offset may follow a parameter by `SocketParameterBinding`, the `ColliderParameterBinding` rule restricted to `Offset*` components. An outlet never snaps; a pair captures within the smaller capture; immersed ports wait for ENGINE-LIQUID (E6).
- **D16 Solution file line stays explicit.** Audit E14 was closed by the owner's answer of 21 November 2026 (engine-design-gap E14; [registration check](../../docs/delivery-workflow.md#new-package-registration-check)): one guarded `CuriousContraptions.slnx` line per package, since `.slnx` has no wildcard (MSB4014). Every other package list is already derived; the story gets a cited note.
- **D17 Coordinate drivers whatever the kind.** `CommittedRevoluteAngle` becomes `CommittedCoordinate`, reading the named `CoordinateReference` of either kind (radians or metres) continuously. `CommittedPrismaticPhase` stays (a discrete phase).
- **D18 Wrap and Normalize share one declared range.** `PresentationInputRange(Low, High)`, Low < High (EC-15). `Wrap` takes frac((v − Low) ÷ (High − Low)), `Normalize` clamps it to [0, 1]; both interpolate From → To on any scalar physical driver (PP8). OO12 doc note: [Animation §2.2](../../docs/design/animation-and-rendering.md); NN4 and BH-8 in E6.
- **D19 Joint axis from the declared frame.** `JointMotion` rotates about or translates along the bound coordinate's compiled joint axis, only with `CommittedCoordinate`; `LocalRotationZ` stays for drivers with no joint. The one sole-writer rule keys (node, transform channel) per selection (`PresentationSelection`), so `JointMotion` and `LocalRotationZ` share the rotation channel and Fan's exclusive modes stay valid.
- **D20 GPU names.** `CuriousContraptions.Gpu` → `CuriousContraptions.Runtime`, `engine/gpu/` → `engine/runtime/` (as `RuntimeSources.props`), `PhysicsGpuAbi` → `PhysicsWorldAbi`, `Gpu<X>Id` → `<X>Id`, `WorkshopGpuDevice` → `WorkshopPhysicsDevice`, `BrowserGpuTransport` → `BrowserSimulationTransport`, `GpuAdmission` → `PhysicsAdmission`. Collisions and the full list: E6.
- **D21 Part names.** Player strings use capability wording or declared display names; G2 rewords today's seven literal hits and fifteen comment sites. G5's guard (Q23) scans string literals in the named shared projects for whole-token, case-sensitive package display and directory names; comments, identifiers (Q21), tests, tools and `elements/` are out of scope; no exception list.
- **D22 Surface bindings by local id.** A deflection binding names its surface's local id; the query, the committed read and its wire record key (frame, local id).

### Concurrency and overlap

Inventory: [run log E3](run-logs/spec-engine-capability-instances.md#e3-overlap).
- **ENGINE-SENSOR-VOLUMES:** residence/guide descriptors, `CompiledCaptureIdentities`, `PhysicsInteractionSnapshot`, `PhysicsGpuAbi.Interactions.cs`, `WorkshopPhysicsCompiler.cs`, `BundleValidator`, `Receiver`, the fbs, `DeclaredIndicatorPassageTests`, `LampDetectorGuardTests`, `PressurePlateTests`. G3 re-reads them on its base.
- **ENGINE-ONE-WAY-INSTALL:** `ElementPresentation.cs` (`HasCommittedSample`), `WorkshopDeclaredPresentation.cs`, `MachinePart.cs`, `RuntimeTypeScript.targets`, `tsconfig.runtime.json`, `workshop-observation.ts` tests. Affects G1 and G4.
- **ENGINE-SUPPLY-DEMAND:** `SupplyContractValues.cs` (new `Store` node), `SupplyRoutes.cs` (`CarriesStore`), `SupplyRoute.cs`, `WorkshopSupplyCompiler.cs`, `ElectricalContractValues.cs` (where `LogicGateOperation` stays), `RunControlBindings.cs`, `BundleValidator`, the gate packages, the fbs. G2 designs against its published form.
- **Replan trigger:** at each dispatch, re-key every symbol above on the base; a moved owner or deleted symbol goes back to the coordinator before code.

## Tasks & Acceptance

**Execution** (each group: matching build, maintainability gate, registration check, full round, one candidate commit, independent review, publication):
1. **G1 `-a` (tooling):** generator and attribute, the hand mirrors replaced, one shape enum, `VisibleColliderProxy`. Rows Q1–Q3, Q22. Status: done (published 6cf735b5 on 21 December 2026 after SnapshotApproval, code candidate 08dfc100, full round 9,723/0/0; receipt in run log E16; remote build, Pages and deployment unverified; browser qualification pending).
2. **G2 `-b` (signal and supply):** activation names, the N-input node, glyph assets, the rope role, run-control resolution, inventory list, player text. Rows Q4–Q8, Q22, Q23 (text), Q24. Carried from G1's review: `clock-ring.ts` types its role parameters (`requestReply`'s `role`, `slotBase`'s `role`, the `serveRequests` peer map) as `WorkshopRuntimeRole` (run log E16). Status: done (B1, B2a and B2b published; B2b's receipt in run log E34).
   - **B1 (supply node, pre-authorised split):** the N-input node, rows Q5, Q24 (and Q22 through its round). Split before review, decided 21 December 2026 by the coordinator under owner delegation, because G2 spans independent subsystems and the supply node alone is a complete reviewable outcome. Status: done (published 6cf7b411 on 21 December 2026 after SnapshotApproval, code candidate 49970501, full round 9,739/0/0, registration 1,066/0/0; receipt in run log E20; remote build, Pages and deployment unverified; browser qualification pending). Departures recorded in E17: the `Junction` supply node kind (LinearPusher's zero-input relay), the `SupplyTerminal` and `LogicGateOperation` schema enums, the compiled `InputCount`, `InputOrdinal` and socket input fields, and the UI socket meta as port id. Recorded in E18: the 256-input maximum, the port-or-internal-edge binding rule, LinearPusher's intended changes (a power loop admitted and never latched; no logic row), and stack scratch with cached words in place of one scratch sized at construction.
   - **B2 (the rest):** first, D2 completeness for the confirmed published-G1 gap: the 41 closed sets that cross FlatBuffers records as raw `uint` with no schema enum (listed in run log E18) become schema enums with `WireEnumMirrorTests` pairs, and the scan also covers direct casts and hand-laid ring and worker records. Then activation names, glyphs, the rope role, inventory list, player text and comments, the remaining `PortId` statics, the `RunControlLane` comment and the `clock-ring.ts` role types; rows Q4, Q6–Q8, Q23 (text). Split once, decided 21 Dec 2026 by the coordinator under owner delegation: split permitted where sub-areas are independent (run log E21).
     - **B2a (D2 completeness and the `clock-ring.ts` role types):** 49 schema enums with `WireEnumMirrorTests` pairs, and a closed wire-role classification of every production enum; `PayloadPolicy` left to G3. The review repair adds the finite-work result's presence field and `ClockSlotState`, and deletes every closed-set table handed to TypeScript by position. The third repair verifies every role with Roslyn's semantic model and makes the three observation sets generated mirrors. The fourth checks every enum-integer conversion in every production file against its set's role, with no codec scope. The fifth closes that rule's grammar: converting type parameters of methods and types, every construction with a production enum argument, floats, casts between sets, switch statements, the `IConvertible`, format and untyped `Convert` forms, enum pointers and arrays, and exact counts at listed members. The sixth fixes the grammar as representation conversions plus order conversions (value-list positions, relational comparisons, sets inside reinterpreted structs); a by-name table is a review-time D2 check. The seventh rules comparisons not conversions (a relational table is a review-time D2 check) and lets a set's value list only be enumerated by `foreach` or have its length read. dad1b400's reviews split: the informed review passed it and the blind review failed it only on latent forms with no live instance, which the owner deferred to ENGINE-WIRE-ABI on 22 December 2026 (W4's typed fields; `deferred-work.md`). The eighth drops an uncommitted allow-list attempt and replaces both hand-guarded `Enum.Parse` sites with one by-name lookup, `ClosedSet.TryParseName`. The informed review passed it; the ninth repair, for one blind Low, makes the lookup read strongly held names, so a collection cannot make it rebuild runtime caches. Status: done (published a4c727b8 on 22 December 2026 after SnapshotApproval, code candidate 3dcc80b8, full round 9,867/0/0, registration 1,066/0/0; latent guard forms deferred to ENGINE-WIRE-ABI; receipt in run log E31; remote build, Pages and deployment unverified; browser qualification pending; run logs E21–E31).
     - **B2b (the rest):** activation names, glyphs, the rope role, inventory list, player text and comments, the remaining `PortId` statics and the `RunControlLane` comment; rows Q4, Q6–Q8, Q23 (text). A fresh implementer built code candidate b7dcba42 from B2a's published main a4c727b8 (run log E32). Both reviewers failed it, and the same implementer repaired every finding in code candidate c22be2a3 (run log E33). Status: done (published 0e415e68 on 23 December 2026 after SnapshotApproval, the blind reviewer passing; code candidate c22be2a3, full round 9,885/0/0, registration 1,075/0/0; receipt in run log E34; remote build, Pages and deployment unverified; browser qualification pending; run logs E32–E34).
3. **G3 `-c` (mechanical lists):** sensors, guides, surfaces, layout, sparse engagement, target classes, surface bindings, region shape, snap sockets. Rows Q9–Q13, Q22, Q25. Split before review at its pre-authorised sub-areas, decided 23 December 2026 by the coordinator under owner delegation: G3 spans independent subsystems, each part is a complete reviewable outcome, and smaller candidates avoid B2a's review spirals (run log E35).
   - **C1 (sensors and guides with targets):** residence sensor and planar guide lists with local ids and frame bodies, `AmbiguousCaptureSensor`, scene-sized target classes replacing `PayloadPolicy`; rows Q9, Q11, Q22. A fresh implementer built code candidate 851438a3 from published main 882833cc (code 12afb28b, a test-site repair d673e26a and a positive control 851438a3; full round 9,899/0/0, registration 1,089/0/0). Both reviewers failed 851438a3; the coordinator's consolidated repair (24 December 2026) produced code candidate 985abb90: one capture installation rule (`WorkshopGoalEvaluator.Installation`) for content admission, scene installation, evaluation and wake, a typed install-boundary refusal (`AmbiguousCaptureSensor`, new `CaptureFrameIsNotGoalTarget`), one class region reader, telemetry by selector, and the element cards in the class form; full round 9,906/0/0, registration 1,096/0/0. Code candidate ddc2b3b1 gives content admission the same typed refusal as installation (`WorkshopGoalEvaluator.Refusal`); full round 9,906/0/0, registration 1,096/0/0. The wire's interned masks were accepted by the coordinator (D4, line 173). Status: done (published f8c3e975 on 24 December 2026 after SnapshotApproval by the informed reviewer, the blind reviewer passing; code candidate ddc2b3b1 with records f8c3e975, full round 9,906/0/0, registration 1,096/0/0; receipt in run log E41; remote build, Pages and deployment unverified; browser qualification pending; run logs E35–E41).
   - **C2 (surfaces):** compliant surface list, sample layout, sparse engagement and surface bindings; rows Q10, Q25, Q22. Status: next, not started; it starts from published main f8c3e975 with a fresh implementer.
   - **C3 (regions and sockets):** chamber region shape and exit, snap sockets; rows Q12, Q13, Q22. A fresh implementer in a parallel lane (worktree `lane-capability-c3`) builds it from published main 7a349f88. Consumers beyond the G3 list (C3 run log C3-E1): the containment query and `MaterialQueryWorkspace`, `WorkshopPhysicsEngine.FiniteWork.cs`, the chamber world row, wire record and compiler hunk, `ChamberActuatorValidation`, Cannon, `BundleEntry`/`IBundleServices`, `RunControlBindings`, the csproj compile line, `ImpactRules`, `WireEnumMirrorTests.Roles`, the five packages with empty mouth bindings, the mouth scene tests and two docs/design pages. Status: in progress.
4. **G4 `-d` (presentation):** coordinate driver, wrap, normalise, joint axis, guide angle, qualification fixture. Rows Q14–Q20, Q22.
5. **G5 `-e` (names):** the GPU rename and the part-name guard. Rows Q21, Q22, Q23 (guard).

**Pre-authorised split:** any group whose candidate review finds it too large splits once at its listed sub-areas (G2: supply node | the rest; G3: sensors and guides with targets | surfaces | regions and sockets), each part with its own record line here.

**Acceptance Criteria:**
- AC1: Given each matrix row and each story clause (table below), when its test runs on its group's candidate, then it passes and its failure note names the defect it excludes.
- AC2: Given the maintainability gate, then violations are 0 for each candidate.
- AC3: Given each full local round, then failed and skipped are 0 in every project.
- AC4: Given the story *Deletes* and the Deletes list below, when a reviewer searches the published group, then nothing it owns remains, except the solution file's package lines (D16); its guards pass.

## Spec Change Log

1. 21 December 2026: first plan.
2. 21 December 2026, self-review (run log E6): E10 placed with ENGINE-GAS-NETWORK; run-control resolution found already delivered, so Q8 and D9 narrowed; D16 cites the owner's E14 closure; AC4 exempts D16; long decisions trimmed into E6; R4 settled, R7 added.
3. 21 December 2026, planning audit F1–F12 repaired: D22, Q24, Q25 added; D2, D8, D13, D15, D19, D21, Q1, Q9, Q11, Q13, Q16, Q17, Q23 revised (run log E7).
4. 21 December 2026, re-audit N1–N5 repaired: D2's boundary rule, 59 enums classified, Q23 literal scope, S14 pairs, offset-only socket bindings (run log E8).
5. 21 December 2026, recheck M1, M2, L1, L2 repaired: comment sites as a G2 task, plain-`uint` `SimulationDomain`, e2e enum copies, Q23 over all of `engine/` (run log E9).

Each ruling in entries 3–5 was decided 21 Dec 2026 by the coordinator under owner delegation.

6. 21 December 2026: independent planning audit Pass on 7fd123b2 (run log E10); ready-for-dev.
7. 21 December 2026: B2 split into B2a (D2 completeness, `clock-ring.ts` role types) and B2b (the rest), decided by the coordinator under owner delegation (run log E21).

## Design Notes

**Element-free check (eight answers):**
- *Behaviour:* the A1–A7 and Q rows above; retained behaviour is A4 and Q22.
- *Reusable:* the existing laws, unchanged: supply reachability, residence, guide, bed force, chamber, snapping, presentation mappings. Only their cardinality, naming and declared parameters change.
- *Declared:* glyph paths, input lists, socket lists and their parameter bindings, sample layouts, target classes, region shapes and exits, input ranges, frame bodies, local ids (including a binding's surface id and package port ids).
- *Execution:* declaration → bundle admission → compiled rows and handles → the existing L2–L8 stages and presentation evaluators. State is in the world bytes or `PhysicsInteractionSnapshot`, so Reset, Discard and save/load follow the existing paths.
- *Owners:* unchanged writers. Engagement entries belong to L8 commit, one presentation writer per property.
- *Generality:* Q5, Q9, Q10, Q11's 40-class scene, Q12, Q13, Q15, Q20, Q24 and Q25 use fixtures no package matches, with reorder, control and refusal cases.
- *Deleted:* the list below.
- *Uncertain:* none required now (D16 reported).

**Deletes** (each in its group): `ActivationNodeKind.Counter`/`StateLatch`/`LevelIndicator`, `StateLatchRequest`; `SupplyTerminal.FirstIn`/`SecondIn`, `ElectricalInputState`, the fbs `ElectricalLogicRecord`, `PortRole.FirstIn`/`SecondIn`/`TieA`/`TieB` and their route rows, the thirteen `PortId` statics, the fbs body `payload` field; `SocketGlyph` and the glyph switch and pictograms; `TubeEnd`, `TubeMouthEnd`, `TubeMouthDescriptor`, `TubeMouthParameterBinding`, `TubeMouthSnap` constants; `IResidenceSensorElement.ResidenceSensor`, `IPlanarGuideElement.PlanarGuide`, `ICompliantSurfaceElement.CompliantSurface` singulars; `MembraneSamples`, `MembraneSampleSpread`, the dense engagement region; the fixed chamber cylinder and +Y exit; `CommittedWheelAngle`, `CommittedRevoluteAngle`; coordinate-driven `LocalRotationZ`; `PayloadPolicy`, both `AllPayloads`, `IsPayload`; the single inventory fields; the duplicate shape enum with `Capsule`, `Mesh`; every hand TypeScript enum mirror; the GPU names; part names in shared engine literals and comments (G2's text task lists every site). The `MachinePart` fixed hinge and slider axes the story names were deleted before `26c98e5a` (E5).

**Risks:**
- R1 G5's rename collides with every open lane; it is published last and alone, and lanes started after it re-key by symbol.
- R2 The Xor change is invisible for two inputs, but a closure review re-checks EL-135 against Q5.
- R3 Sparse engagement moved to the snapshot could alter Trampoline's first-contact substep; its tests are the check, and a changed outcome is a product defect, not a re-tune.
- R4 Glyph import sidecars: each package icon's `icon.svg.import` is a committed `importer="keep"` remap from Godot's import step, and Godot is installed locally; G2 produces glyph sidecars the same way.
- R7 The five coordinate-driven `LocalRotationZ` bindings (Clutch ×2, Conveyor, Windmill, Fan) move to `JointMotion`; where a node's local Z is not its joint axis the visible spin changes, which is the defect D19 fixes, and the G4 review checks each.
- R5 Generator and wire TypeScript share `RuntimeTypeScript.targets` with ENGINE-ONE-WAY-INSTALL's edits.
- R6 G1's 39 new schema enums keep their C# owners until ENGINE-WIRE-ABI deletes the duplicates (owner decision 24p), under S14's `WireEnumMirrorTests` interim; deleting them now would make Abstractions depend on the generated wire assembly. When ENGINE-WIRE-ABI types the raw fields, a schema enum with no 0 member needs an explicit field default (B2a review note, run log E23). The test-local `PortId` constants (713 test uses) make G2's diff wide but mechanical.

## Verification

**Commands:** the [local verification commands](../../docs/delivery-workflow.md#local-test-authority), with the pinned toolchain; the maintainability gate; the registration filter (renamed classes listed per group).

### Acceptance-to-test table

| Clause | Test (planned) |
|---|---|
| A1 qualification fixture | Q20 `CapabilityInstanceQualificationTests.TheQualificationFixtureBehavesByItsDeclaration` |
| A2 prismatic coordinate binding | Q14 |
| A3 wrap at two pitches | Q15 |
| A4 lessons unchanged | Q22 full rounds |
| A5 visible proxy refused | Q2 `SceneGeometryExtractorTests.AColliderProxyMeshThatWouldBeDrawnIsRefused` (run log E11) |
| A6 generated enum matches owner | Q1 `EnumMirrorTests` (generator and schema enums against shipped JS, hand-mirror guard, generator refusals) and `WireEnumMirrorTests` (42 new pairs) (run log E11) |
| A7 two sensors independent (V4) | Q9 `CapabilityInstanceSensorGuideTests.EachListedSensorQualifiesOnItsOwnFrameAndTheOrderOfTheListChangesNoResult`, `.ACapturedGoalIsAdmittedOnlyWhenItsOwnersOneSensorRidesTheGoalTarget` (3 rows), `.InstallingACapturedGoalRefusesAnOwnerWhoseSensorsCouldNeverSatisfyIt` (4 rows), `.EachListedGuideCentresTheBallInItsOwnRegionAndNoneReachesABallOutsideThem` (in order and reversed), `.AGuideOnTheRotorFollowsTheRotorsPose` (run log E35; capture rows and the rotor guide E36) |
| Q11 target classes | `CapabilityTargetClassTests.TheReceiverCapturesTheCapturePayloadClassAndNotAClasslessWeight` (6 rows), `.ASelectorOverTwoClassesAdmitsBothAndNoOther`, `.AFortyClassSceneAdmitsTheClassPastTheFirstWordOnlyThroughASelectorNamingIt`, `.AFortyClassCompiledSceneKeepsItsSecondWordAcrossTheWire`; `BaseballTests` basket capture (run log E35; the wire round trip E36) |
| Q12 region shape and exit | `ChamberRegionShapeTests.PayloadIsSeatedByItsWidthsAcrossTheExitFace` (2 rows), `.ReleaseClearsAndPushesAlongTheExitFace` (3 rows: clear, blocked past the exit face, an obstacle past another face), `.UnsupportedRegionShapesAndFacesAreRefused` (5 rows: sphere, undefined shape and face, a cylinder not round, a cylinder with a side exit); Cannon's chamber tests (C3 run log C3-E2) |
| Q13 snap sockets | `SnapSocketTests.AJoinableSocketCapturesWithinItsDeclaredDistance` (0.19 m and 0.21 m), `.AnOutletNeverSnaps` (4 rows, mover and target, with the joinable control), `.APairCapturesWithinTheSmallerCapture` (6 rows); `WorkshopPipeLengthTests.MouthsSitAtTheCollarFacesOfTheLength` (4 lengths, 2 m included); `SceneGeometryExtractorTests.SocketAndImmersedPortLocatorsAreBakedUnderTheirDeclaredIds`, `.AMisdeclaredSnapSocketIsRefusedNamingItsField` (14 rows), `.ASceneLocatorWithoutItsDeclarationIsRefused`, `.ASocketLocatorWithoutAPositiveBoreIsRefused`; `TubeMouthSnapTests` for the six tube parts (C3 run log C3-E2) |
| OO12, PP8, BH-8 | Q16 |
| NN4 | Q14 (clamped bar) |
| R29 EC-15 | Q17 |
| Audit F1 surface bindings / F3 unbounded logic read | Q25 / Q24 `SupplyLogicNodeTests.AFortyInputNodeReportsItsExactPoweredSetThroughTheCodec`, `WireConformanceTests.CSharpDecodesEveryPresentationFamilyTypeScriptReencoded` (run log E17) |
| Q5 N-input node (delivered, B1) | `SupplyLogicNodeTests.EveryOperationFollowsItsTableOverEveryThreeInputCombination`, `.ALogicNodeNeedsTwoOrMoreDistinctInputsEachFedByOneSocketOrAnInternalEdge`, `.AnInputEdgeNamesADeclaredPosition`, `.ALogicNodeDeclaresAtMostTwoHundredFiftySixInputs`, `.AnInputFedByAnInternalContactFollowsThatContact`, `.AJunctionLoopFollowsItsSourceAndNeverLatches`, `.ASteadySupplySolveAllocatesNothingPerLogicInput`, `.EverySupplyTopologyRefusalReachesTheEditorAsATypedRejection`; the five gate suites for the two-input tables (run logs E17, E18, E19) |
| Contract: activation names / N-input / sockets and glyphs / lists and layout / presentation axes and drivers / coordinate drivers and wrap / region, controls, inventory, mask / rope roles / generator and package list / proxy and shape enum / player text / engine names | Q4 / Q5 / Q6, Q13 / Q9–Q11 / Q18, Q19 / Q14, Q15 / Q8, Q11, Q12 / Q7 / Q1, D16 / Q2, Q3 / Q23 / Q21 |
| Deletes | AC4 searches; guards in Q1, Q4, Q7, Q19, Q23 |
| G1 proxy and shape enum (delivered) | Q2 as A5; Q3 `VisibleSolidColliderTests.EveryDeclaredColliderKindCompilesToItselfAndKeepsItsWireShapeValue` (run log E11) |
| D2 completeness (B2a) | `WireEnumMirrorTests.EachDomainMirrorOfAWireEnumMatchesItsGeneratedDeclaration` (49 new pairs), `.EveryProductionEnumHasExactlyOneWireRole` (guard; `PayloadPolicy` was still declared at B2a and is deleted in C1, run log E35), `.EveryEnumConversionIsOfASetWhoseRoleLetsItConvertThere`, `.EachWorldAbiInternalSetStaysInTheSimulationWorker`, `.TheCanonicalBodyCodecHasNoProductionCaller` (the last three by Roslyn's semantic model over the replayed production compiles), controls `.ClassificationReportsAnUnclassifiedEnumOneInTwoRolesAndOneDeclaredNowhere`, `.AnEnumConvertsOnlyWhereItsRoleLetsIt` (86 rows), `.ANoRecordCastInANonGenericHelperFailsAtTheHelperWhoeverCallsIt`, `.AGenericPassingItsTypeParameterToAConvertingGenericFails`, `.AWorldAbiInternalSetOrWorldReadOutsideTheSimulationWorkerIsALeak` (9 rows), `.ACallOfTheCanonicalBodyCodecOutsideItsOwnFilesIsAProductionCaller` (7 rows), `.DeclarationsNameEachEnumByNamespaceAndContainingTypeInEveryConditionalBranch` and `.EnumComparisonReportsWrongValuesNamesAndUnderlyingTypes`; `WorkshopWireTests.AFiniteWorkResultDecodesFromItsOwnWireValueAndPresence` (3 rows, decode and re-encode) and `.AFiniteWorkResultWithAnUndefinedValueOrAValueWithoutPresenceIsRefused`; `EnumMirrorTests` (shipped and table members of every schema enum, including `ClockSlotState`; seven marked sets); `clock-ring.ts` roles: harness `workshop-clock-ring.test.ts` (unexpected-peer rejection with its answered control); the one by-name lookup: `ClosedSetTests.TheByNameLookupAdmitsExactlyADeclaredName` (9 rows) and `.AFlagsSetIsLookedUpOnlyByADeclaredName` (4 rows), `PostCollectionAllocationTests.AByNameLookupAllocatesNothingRightAfterAFullCollection`; round on 3dcc80b8 (run log E30) |

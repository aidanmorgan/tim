# CAT-001 · ball (Basketball) — declaration readiness spec

**Status (22 November 2026, checkout `8d1d68aa`; seam row revised 19 December 2026 by `basketball-seam-flush`; airflow reception symbol and sleep gap revised 21 December 2026 by `engine-sensor-volumes`; target class rows updated 24 December 2026 for `ENGINE-CAPABILITY-INSTANCES` C1):** delivered as package `ball` (`elements/Ball/`). Section 2 is the delivered declaration and section 3 the capability probe of that date. Native proof is current; browser qualification is pending until every named element passes. Citations pinned `@a6c914e` in section 4 are source facts, not instructions. No visible-solid defect is open: the seam is a cosmetic marking printed flush on the sphere, with no collider (owner ruling, 16 December 2026). Every residual slice (the tests-only two-height control and EL-187's buoyancy row) is blocked on the engine programme (owner decision 3a, 22 November 2026). The part's former engine gap, the payload target filter (audit E12), is closed: `ENGINE-CAPABILITY-INSTANCES` sub-slice C1 replaced the product payload role with declared target classes, made sensor and guide lists carry their targets and sized class masks to the scene. A resting ball's sleep, formerly a gap, is delivered by `ENGINE-ISLANDS-SLEEP` (`f28772b1`).

## 1. Identity

| Field | Value |
| --- | --- |
| CAT ID / kind | CAT-001 · `ball` (display name Basketball) |
| Requirement | [CAT-001](../requirements.md#current-cat-001) |
| Mapped identities | EL-187 Basketball (refines this part; its residual is in §8). Separate identities with their own specs: EL-076 Programmable ball, EL-077 Soccer ball, EL-091 Cannonball, EL-098 Pool ball, and EL-239 Baseball, which is delivered on published main (`origin/main:elements/Baseball/`, id `baseball`, palette order 68; its values are the repair's, 0.15 kg and radius 0.26 m with one proud band, coordinator decision 36; published main declares 0.65 kg and 0.25 m until the repair publishes). |
| Disposition | **Delivered.** Package id `ball`, directory `elements/Ball/`. Slice records: [C-Balls](../../../_bmad-output/implementation-artifacts/spec-c-balls.md) ([review](../../../_bmad-output/implementation-artifacts/review-c-balls.md)) for the generic instance; [engine-multi-collider-dynamic](../../../_bmad-output/implementation-artifacts/spec-engine-multi-collider-dynamic.md) for the former seam collider, which [basketball-seam-flush](../../../_bmad-output/implementation-artifacts/spec-basketball-seam-flush.md) removed. |
| Roadmap | [CAT-001-I](../invest/vertical-delivery.md#ball-drop); Epics 1–2; Story 9A.30 |
| Levels | 14 of the 15 Playable lessons place it (all except `burst_of_motion`; counted from `content/puzzles.json`). See [CAT-001-I consumers](../invest/current-consumers.md#cat-001-i). |

## 2. Declaration

Delivered declaration: `elements/Ball/BallElementDeclaration.cs`; scene `elements/Ball/ball.tscn`. Interfaces (`BallElementDeclaration.cs:9`): `ITargetClassElement` (`CuriousContraptions.Abstractions.Mechanical/MechanicalContracts.cs:15`, extending `IMechanicalElement` at `:7`), `ISceneGeometryElement` (`CuriousContraptions.Abstractions/SceneGeometry.cs:10`), `IAmbientLoadElement` (`MechanicalContracts.cs:135`), `IAirflowReceiverElement` (`MechanicalContracts.cs:50`).

| Item | Value and source |
| --- | --- |
| Body | One dynamic body (`KinematicMode.Dynamic`, `:45`; footprint 1 body, 1 moving, no constraints, `:25`). A zero-parameter generic instance. |
| Colliders | Baked from the scene (the declaration states none). One collider: sphere, radius 0.34 m (`ball.tscn:24`–`25`, node `col_0_0`, `:38`), on body 0 with its material. The seam is printed art and has no collider (owner ruling, 16 December 2026). |
| Mass and moments | 1 kg; centre of mass at the origin; principal moments 0.04624 kg·m² on each axis (solid sphere, 0.4 × 1 × 0.34²); identity principal frame; gravity (0, −9.81, 0) m/s² (`:50`–`56`). The seam adds no mass or inertia. |
| Material (f32) | restitution 0.55, friction 0.3, rolling resistance 0.035, bounce threshold 0.1 m/s (`:37`; field order of `MaterialProperties`, `CuriousContraptions.Abstractions/ColliderDescriptor.cs:23`). Owner decision 9 October 2026. |
| Ambient load | Linear drag 0.04 1/s on body 0, zero world acceleration, no gas inventory (`:58`–`59`): not buoyant. The compiled drag follows the scene's atmosphere preset: 0.04 1/s in Standard, 0 in Vacuum (`BalloonTests.ExistingBallsHaveAmbientDragOnlyInStandardAndRestoreTheirEnvironment`, `CuriousContraptions.tests/BalloonTests.cs:216`). The mass frame's own `linearDrag` is 0 (`:55`), so drag is applied once. |
| Airflow receiver | One receiver on collider 0, `AirflowSampling.ColliderNormalized`, four samples at (0, ±0.5, 0) and (0, 0, ±0.5) of the collider, weight 0.25 each (`:30`–`33`). |
| Target class | Carries the `capture-payload` target class (`ITargetClassElement.TargetClasses`, `:48`). A selector naming that class admits the ball through its body's compiled class mask (`CompiledIdentityMap.BodyClasses`, `engine/gpu/CompiledIdentityMap.cs:99`). |
| Parameters | none (`Parameters: []`, `:23`). No editor panel; a record carrying any parameter or material is refused. |
| Ports, events, stores, signal/supply/electrical nodes, anchors | none (`Ports`, `:27`; `Events`, `:41`; `AnchorPoints`, `:61`; `SupportedDomains` is Mechanical only, `:43`). |
| Presentation | Pick radius 0.46 m, `PresentationAxes.None`, no bindings of any kind (`:11`–`12`). |
| Catalogue | id `ball`, title Basketball, category Motion, palette order 1, colour (0.96, 0.49, 0.22) = Ball `#f57d38` (`docs/design/visual-and-ux-design.md:91`), icon `res://elements/Ball/icon.svg`, scene `res://elements/Ball/ball.tscn` (`:14`–`23`). |

At a glance: the only ball with one dark tilted seam on orange, printed flush. It is the largest delivered ball (0.68 m across); the Bowling ball (0.56 m) is plain blue with no seam.

## 3. Engine capabilities

Probe of 22 November 2026. Each row cites the symbol and an existing test, or the one owning story.

| Capability | Status | Symbol | Test or owner |
| --- | --- | --- | --- |
| Dynamic sphere against plane, sphere and box, with restitution | present | `WorkshopCollisionKernels.CollideSpherePlane`, `CollideSphereSphere`, `CollideBoxSphere` (`CuriousContraptions.Simulation/WorkshopCollisionKernels.cs:293`, `:303`, `:319`) | `WorkshopPhysicsEngineTests.DroppedBasketballBouncesLowerEachTimeAndRestsOnTheBench`; `DroppedFromThreeMetresEachBallReboundsToESquaredHOfItsDeclaredBounce` |
| Speculative contact for a fast sphere | present | `AdvanceSpeculativeSphereContact` (`WorkshopCollisionKernels.cs:1900`) | `PayloadInstanceTests.APayloadDrivenIntoTheBenchAtFortyMetresPerSecondNeverTunnels` |
| Rolling resistance at each contact | present | `ContactRowAssembly.RollingBlock` (`CuriousContraptions.Simulation/Rows/ContactRowAssembly.cs:317`) | `WorkshopPhysicsLawTests.EachBallRollingAt0Point7DeceleratesAtTheRollingLawAndRestsWithoutBackwardTravel` |
| Declared linear drag as an ambient load | present | `WorkshopPhysicsEngine.ApplyAmbientLoads` (`CuriousContraptions.Simulation/WorkshopPhysicsEngine.Gas.cs:119`) | `WorkshopPhysicsEngineTests.FreeFlightDragChangesOneSecondSpeedWithoutDampingSpin` |
| Printed surface marking: art within 0.5 mm of the sphere, no collider | present | the scene extractor bakes only `col_` and `CollisionShape3D` nodes (`tools/BundleElements/SceneGeometryExtractor.cs`) | `BasketballResourceTests.TheSeamIsPrintedFlushOnTheSphereAndTheBallHasOnlyItsSphereCollider`; `CompoundPassageBoundaryTests.APayloadIsArmedOnlyWhenFirstSeenBeyondItsFarthestColliderReach` (in `CompoundMassAndRollingTests.cs`; the ball's reach is its sphere alone) |
| Target class read by other parts' sensors and guides | present | `CompiledIdentityMap.BodyClasses` (`engine/gpu/CompiledIdentityMap.cs:99`); `BodyTargetSet.Contains` (`CuriousContraptions.Abstractions/ContactWorkDeclarationValues.cs:55`) | `CapabilityTargetClassTests.TheReceiverCapturesTheCapturePayloadClassAndNotAClasslessWeight`; `PayloadInstanceTests.AReceiverCapturesEitherKindAndAShiftedMissNever` |
| Airflow reception at collider samples | present | `GatherReceiverSamples` (`CuriousContraptions.Simulation/WorkshopPhysicsEngine.Airflow.cs:179`, called from `CollectAirflowBranches` at `:144`) | `FanGuidanceTests.ExistingPayloadsReceivePaidLateralGuidanceOnlyWithEnabledFlow` |
| Material-free save record; forged material or parameter refused | present | `engine/gpu/WorkshopSavePrevalidation.cs` | `WorkshopBowlingTests.SaveRoundTripsBothKindsAsMaterialFreeRecordsAndRefusesAForgedMaterialOrParameter` |
| Ambient drag scaled by the scene's atmosphere preset; Reset and save restore the preset | present | `ApplyAmbientLoads`; `AtmospherePreset` (`CuriousContraptions.Abstractions/AtmosphereBoundary.cs:6`) | `BalloonTests.ExistingBallsHaveAmbientDragOnlyInStandardAndRestoreTheirEnvironment` (drag 0.04 in Standard, 0 in Vacuum; body drag stays 0) |
| Pressures between the two presets, or a pressure that varies in space | narrower | the atmosphere is one of two scene presets | `ENGINE-FIELD-FORCE` (scene atmosphere; [EL-125](EL-125-authored-atmosphere-preset.md) is the identity that needs it); this part's row does not require it |
| Buoyancy in a liquid | missing | the declared ambient acceleration is zero | [ENGINE-LIQUID](../../../_bmad-output/planning-artifacts/epics.md#story-engine-liquid-conserved-liquid-inventory-head-driven-flow-and-immersion); D2 sets 16 kg/m³ so this ball floats |

Counts: 9 present, 0 untested, 1 narrower, 1 missing.

### Engine conformance

The package is declaration data and art. It has no script, callback, update loop or state machine, and no engine code names it: the audit's search of `engine/`, the `CuriousContraptions.*` engine projects and `ui/` for the id, class name and lesson ids found no literal and no branch. The shared-contract refactor recorded here (audit E12) is done: the target filter no longer builds in a product payload role. `ENGINE-CAPABILITY-INSTANCES` sub-slice C1 replaced that role with declared target classes, and the package declares the `capture-payload` class (`:48`); the same sub-slice made sensor and guide lists carry their targets and sized class masks to the scene (`TargetClassTable`, `engine/gpu/TargetClassTable.cs:12`).

**Compiled counts.** Bodies 1 (dynamic). Colliders 1: 1 sphere. Joints 0. Drives 0. Sensors 0. Airflow receivers 1 (4 samples). Ambient loads 1. Domain nodes 0. Stores 0. Presentation bindings 0. Collider parameter bindings 0. All fixed at compile time.

**Layers.**

| Art node (`ball.tscn`) | Mesh | Classification | Collider | Moved by |
| --- | --- | --- | --- | --- |
| `Visual/Visual_Sphere` (`:31`) | sphere, radius 0.34 m | solid | `col_0_0`, sphere 0.34 m | body 0 pose |
| `Visual/Visual_Stripe` (`:34`) | uncapped cylinder band, radius 0.3402 m, width 0.024 m, 128 segments, darker orange (0.576, 0.294, 0.132), on the great circle turned about Z by quaternion (0, 0, −0.3007058, 0.95371695) | printed marking, within 0.5 mm of the sphere | none | body 0 pose |

No presentation binding exists, so nothing is animated; the art only follows the committed body pose. The hand table agrees (`CuriousContraptions.tests/VisibleSolidColliderTests.cs:140`).

**Generic laws.**

| Behaviour | Law | Declared values |
| --- | --- | --- |
| Falls | gravity on a dynamic body | 1 kg; (0, −9.81, 0) m/s² |
| Bounces lower each time, then rests | contact with restitution (pair value is the product) and a bounce threshold | 0.55; 0.1 m/s |
| Rolls, slows and stops | Coulomb friction and rolling resistance at each contact | 0.3; 0.035 |
| Slows in flight | ambient linear drag, scaled by the scene's atmosphere preset | 0.04 1/s in Standard; 0 in Vacuum |
| Passes momentum to what it strikes | contact impulse between bodies | mass 1 kg; moments 0.04624 kg·m² |
| Is captured, sensed or guided | other parts' declared sensors and guides admit bodies of the target classes they select; this part carries `capture-payload` | the class |
| Is pushed by a stream | airflow transfer at the receiver's samples | four samples of weight 0.25 |

**One collider.** The seam is cosmetic, not a physical property of the ball (owner ruling, 16 December 2026, replacing the proud seam accepted on 21 November 2026). It is printed flush with no collider, as owner decision 24i rules for the Tennis ball, so the ball rolls, bounces and is sensed as its 0.34 m sphere alone.

**Performance fitness.** One primitive on one body. Tunnelling is excluded by the engine's speculative sphere contact and the committed speed limit of 64 m/s ([Physics Core §7, Max Speeds](../../design/physics-core-and-soa.md#game-grade-envelope)), proven at 40 m/s; nothing in the package checks for it. The part has no sensor or region and asks for no per-tick work beyond its own body and contacts. A resting ball sleeps with its island under `ENGINE-ISLANDS-SLEEP`'s general rule (delivered, `f28772b1`; [Physics Core §5.3](../../design/physics-core-and-soa.md#sleep-rule)) and then costs no solver time; the package adds no sleep rule.

## 4. Legacy harvest

| # | Fact | Citation | Disposition |
| --- | --- | --- | --- |
| 1 | The legacy ball declared five authorable fields Radius, Mass, Bounce, Buoyancy, Drag; a ball with Buoyancy > 0 drew a short cream tether line below it. | `reference/cpu/BallPart.cs@a6c914e:L4-L28` | Radius, mass, bounce and drag are carried as fixed package values, not authorable fields (C-Balls). Buoyancy waits for ENGINE-LIQUID. The tether art is not carried: this ball is not buoyant. The string-keyed parameter dictionary and the CPU `BodyDynamics.SolidSphere` path are not carried. |
| 2 | An isolated drop from y = 6 at zero pressure reaches first impact at √(2h/g) ± 0.02 s and rebounds to a height ratio of bounce² ± 0.015; samples replay identically after Reset; the ball stays at x = z = 0. | `CuriousContraptions.tests/PhysicsCalibrationTests.cs@a6c914e:L24-L67` | carry forward as acceptance facts (game-grade tolerances); applies to ball, bowling and tennis. |
| 3 | A ball bounces on the visible bench, never penetrates the surface by more than 0.001 m, and settles with rest height within +0.002 m and speed ≤ 0.05 m/s. | `CuriousContraptions.tests/FloorTests.cs@a6c914e:L27-L48` | carry forward. |
| 4 | A 40 m/s downward ball is stopped by the bench and rebounds; Reset restores the start position and initial velocity; the bench is not a saved part. | `CuriousContraptions.tests/FloorTests.cs@a6c914e:L69-L85` | carry forward. |
| 5 | The legacy bench was finite: deck half extents 8.4 × 0.03 × 4.9 m at y −0.49 (surface −0.46), base 8.5 × 0.175 × 5 m at y −0.7. A ball placed at x = 10 or z = 6 falls past it, is hidden and records an Escaped event. | `reference/cpu/Workbench.cs@a6c914e:L6-L12`; `CuriousContraptions.tests/FloorTests.cs@a6c914e:L53-L67` | surface height and finite edges carried forward (`WorkbenchSolids`; the base touches the deck, underside −0.87 m). The Escaped event is not carried (§6). |
| 6 | Depth separates collisions: a ramp at z = −2 does not alter a ball falling at z = 2; positions and velocities match a ball-only run every tick. | `CuriousContraptions.tests/BasicTests.cs@a6c914e:L204-L234` | carry forward as "a depth miss does not deflect" (within a tolerance, not per-tick identity). |
| 7 | A decoy ball captured by the Receiver records a Captured event but does not satisfy a goal naming another ball. | `CuriousContraptions.tests/BasicTests.cs@a6c914e:L236-L258` | carry forward (shared with CAT-004). |
| 8 | Linear drag only removes kinetic energy and replays exactly; invalid drag rates reject. | `CuriousContraptions.tests/BodyDragTests.cs@a6c914e:L12-L48` | the behaviour is carried as the declared ambient load. This part has no drag parameter, so there is no rate to reject. The CPU `BodyDragLoad` midpoint integration is not carried. |
| 9 | The legacy ball accepted a per-instance `radius` property (0.34 and 0.8 used in pipe tests). | `CuriousContraptions.tests/PipeTests.cs@a6c914e:L56-L70` | not carried: this part has no parameter. An oversize payload is the Tennis ball with its `radius` parameter set (D12). |
| 10 | The CAT-001-I r1 candidate is preserved as failed on R-N3 with a later hint regression; its native checks did not exercise the hint semantics. | `reference/CAT-001-I-r1/README.md@a6c914e:L1-L17` | not carried: R-N3 is retired (owner decision 8, 22 November 2026); its definition no longer exists and no test derives from it (§6). |

Files harvested:
- `reference/cpu/BallPart.cs`
- `reference/cpu/Workbench.cs`
- `reference/CAT-001-I-r1/` (README.md; ui/*.cs, TODO.md, csproj and artifacts/*.dll hold no element knowledge)
- `CuriousContraptions.tests/PhysicsCalibrationTests.cs`
- `CuriousContraptions.tests/FloorTests.cs`
- `CuriousContraptions.tests/BasicTests.cs`
- `CuriousContraptions.tests/BodyDragTests.cs`
- `CuriousContraptions.tests/PipeTests.cs`

## 5. Acceptance outline

Acceptance: [CAT-001](../requirements.md#current-cat-001) and [simulation and element acceptance](../requirements.md#accept-simulation). Every row runs the production simulation; none depends on a ball-specific code path.

| Given / When / Then | Test (exists unless marked planned) | Control and boundary |
| --- | --- | --- |
| A Basketball dropped on the bench bounces lower each time and rests at its radius | `WorkshopPhysicsEngineTests.DroppedBasketballBouncesLowerEachTimeAndRestsOnTheBench`; `DroppedFromThreeMetresEachBallReboundsToESquaredHOfItsDeclaredBounce` | the Bowling ball in the same theory; `WorkshopPhysicsLawRestitutionTests.TheBounceThresholdIsStrict` |
| It rolls, slows by the rolling law and stops without reversing | `WorkshopPhysicsLawTests.EachBallRollingAt0Point7DeceleratesAtTheRollingLawAndRestsWithoutBackwardTravel`; `WorkshopPhysicsEngineTests.RollingBallComesToRestAtItsRadiusAndNeverReverses` | `WithZeroDeclaredDragAndCoefficientARollingBallKeepsItsSpeed` |
| Momentum transfers to a Domino or a second ball | `WorkshopPhysicsEngineTests.ABallThatRollsOffARampTopplesAStandingDomino`; `ABallThatRollsIntoADominoOrDropsOnItsEdgeTopplesIt`; `WorkshopPhysicsLawTests.ARollingBowlingBallPushingARestingBasketballBringsBothToRestTogether` | without a ball the Domino stands (owner decision 24bc) |
| Rest, and the highest and lowest legal placement | `PayloadInstanceTests.APayloadRestingOnTheBenchStaysWithoutDrift`; `PlacementBoundariesBuildAndCompileAndBeyondIsRefused` | beyond the boundary is refused |
| A 40 m/s impact does not tunnel | `PayloadInstanceTests.APayloadDrivenIntoTheBenchAtFortyMetresPerSecondNeverTunnels` | both ball kinds |
| Run/Reset and save/load restore kind and pose | `PayloadInstanceTests.BothKindsFallAgainAfterExactResetAndReload` | `PreConversionRecordsAreRefusedWithTheTypedSaveRefusal` |
| Parameter refusal | `PayloadInstanceTests.ABareGenericPayloadRecordLoadsAndAnyParameterIsRefused` | the bare record loads |
| Wrong-kind connection | the part has no port; a port-free part refusing a wire is shown by `WorkshopWallTests.WallPopulationPuzzleAndForeignPortsReject` | — |
| The seam is printed flush, follows the committed pose and has no collider | `BasketballResourceTests.TheSeamIsPrintedFlushOnTheSphereAndTheBallHasOnlyItsSphereCollider`; `VisibleSolidColliderTests.EverySolidArtPartHasItsColliderAndNoColliderReachesBeyondTheArt` | a band standing proud or a seam collider fails the first; a collider with no art fails the theory |
| Collaborators: Ramp, Receiver, pipe family, Fan | `WorkshopPhysicsEngineTests.DeclaredRampLengthChangesRealDownhillRunoutWhileSideAndDepthMissesDoNotDeflect`; `PayloadInstanceTests.AReceiverCapturesEitherKindAndAShiftedMissNever`; `LaunchLessonSolveTests.AuthoredLessonSolvesAndOneMissingCausePreventsTheGoal` (`clear_pipe`, `gentle_bend`, `quarter_bend`, `joined_pipe`); `FanGuidanceTests.ExistingPayloadsReceivePaidLateralGuidanceOnlyWithEnabledFlow` | one missing cause per lesson; flow disabled |

Residuals:

- **Two-height control** (requirement: "two-height controls"). Planned `PayloadInstanceTests.TwoDropHeightsGiveTheExpectedImpactOrderAndHigherFirstRebound`: two Basketballs released at rest in one Run, centres at (−1, 2, 0) and (1, 4, 0). Then the lower one touches the bench first, and the first apex of the higher one exceeds the other's by at least 0.3 m (about one ball radius, so a player sees it; e²h predicts 0.64 m and 1.25 m above rest). Control: both at y = 2 give apexes within 0.05 m of each other. Stall guard 10 s of game time. Both tolerances are chosen from part size, not from a run (audit L3), and are confirmed when the test is written. Tests-only; blocked on the engine programme (owner decision 3a).
- **Buoyancy** (the requirement lists the field). Waits for ENGINE-LIQUID; the row "a Basketball released under a 16 kg/m³ liquid surface rises and a Bowling ball sinks" is owned by EL-187's slice.
- Browser proof of every row is pending post-catalogue (`9r-11-cat-001-basketball-suite`, backlog).

Consistency with delivered parts: 0.68 m across fits the Cannon's 0.6–0.84 m window and the pipe bore, 1.3 m across, and fits the Receiver's 1.32 m sensed interior; 1 kg presses the default 0.5 kg Pressure plate. Four balls are delivered: Basketball, Bowling ball, Tennis ball and, on published main, the Baseball.

## 6. Open questions

Resolved:

- No material field is editable per instance; each kind's material is its package declaration (C-Balls, 22 October 2026).
- The workbench ends where it is drawn ([visual design, Workbench](../../design/visual-and-ux-design.md)), so a ball that passes its edge falls off, and the status line names it. No Escaped event is added: the page works the sentence out from the committed poses.
- Oversize payload: the Tennis ball's `radius` parameter (D12).

- **R-N3 retired (owner decision 8, 22 November 2026).** Its definition was deleted before `a6c914e` and no test can be derived from it. The clause "retain R-N3 Fail until independently resolved" is struck from the CAT-001 row (the `requirements.md` edit belongs to that file's owner); nothing in this spec or in EL-187 waits on it.

**Needs the owner:** nothing.

## 7. Integration

- **Collaborators, all delivered.** Receiver, Ramp, Wall, Domino, Bumper, Springboard, Impact switch, Pipe, both bends, Funnel, Ball detector, Pressure plate, Fan, Impact lever, Cannon, Trampoline, Conveyor.
- **Campaign.** 14 Playable lessons; first use 1–10 in the [element coverage ledger](../requirements.md#campaign-element-coverage) (physical presets row).
- **Coverage binding.** Catalogue key `ball` in `docs/coverage/catalogue-elements.json`. EL-187 is a refinement and gets no package.
- **Lesson fixture.** None needed (S8 not required).

## 8. Delivery

- **Disposition.** Delivered. No slice is owed for the part.
- **Residual work, in order.** Every residual slice is blocked on the engine programme (owner decision 3a, 22 November 2026), which precedes every further element; the part's own gap is owned by `ENGINE-CAPABILITY-INSTANCES` (`ENGINE-ISLANDS-SLEEP`, the resting ball, is delivered, `f28772b1`). Within it: (1) the two-height control: a tests-only patch, data-only review tier. (2) EL-187's buoyancy row, after ENGINE-LIQUID, inside EL-187's slice. (3) Browser suite 9R.11, post-catalogue.
- **EL-187 planning check** (delivery-batches 2c: buoyancy and pressure modes; its R-N3 item is retired by owner decision 8). Its contact outcome ("equal drop height produces reproducible material-dependent rebound") is proven by `DroppedFromThreeMetresEachBallReboundsToESquaredHOfItsDeclaredBounce`. Pressure modes are delivered as drag scaled by the Standard or Vacuum preset. EL-187 stays open for the two-height control and the buoyancy row; it is not closed as a duplicate before both are settled.
- **Disqualifiers.** A change to the declared material, radius or the seam's printed geometry (re-run §5); the Baseball repair or the ball-presets family changing a shared payload rule; ENGINE-LIQUID publishing with a density other than D2's.

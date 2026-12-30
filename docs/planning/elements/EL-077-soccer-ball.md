# EL-077 · Soccer ball — named-identity spec

**Current delivery (24 October 2026):** [EL-077 delivery slice](../invest/named-elements.md#element-077). Apply the [package/bundle architecture](../../design/architecture-and-isolation.md) and [native unit/integration acceptance](../../testing-guidance.md); browser qualification is deferred until every named element passes. Pinned legacy citations describe the harvest baseline, not current implementation instructions.

**Build-ready revision, 22 November 2026 (checkout `8d1d68aa`), repaired the same day against the independent audit and the owner decisions of 22 November 2026.** Written against current code, the drafted Family contract [spec-family-ball-presets](../../../_bmad-output/implementation-artifacts/spec-family-ball-presets.md) and the owner's engine-conformance addendum. A `path:line` citation without a commit is in this checkout; `path@a6c914e:L…` resolves in git history. Values marked **starting value** are adopted under decision D1 of [delivery batches](../invest/delivery-batches.md#3-family-level-decisions). Game values are canonical f32 ([numeric contract](../../design/physics-core-and-soa.md#precision-status)).

## 1. Identity

| Field | Value |
| --- | --- |
| ID / name / type | EL-077 · Soccer ball · Specialist |
| Anchors | [requirements.md#element-077](../requirements.md#element-077) (task `sequence-task-630`); [named entry](../invest/named-elements.md#element-077); scope index [todo-217](../requirements.md#todo-217) |
| Proof owner | S647 |
| Disposition | Single element of [element batch 1](../../../_bmad-output/implementation-artifacts/spec-element-batch-1.md) (24 December 2026). The Ball presets Family slice once planned with [EL-091 Cannonball](EL-091-cannonball.md) is split, because the two are first taught at levels 2b and 45. Not a duplicate of any delivered ball: mass, radius and bounce all differ. |
| Package | id `soccer`, directory `elements/SoccerBall/`, class `SoccerBallElementDeclaration` |
| Refines / extends | The ball shape of [CAT-001 Basketball](CAT-001-ball.md); the heavy control is [CAT-014 Bowling ball](CAT-014-bowling.md) |
| Status | implemented 24 December 2026 in element batch 1; not published, and complete only when its live playtest passes |

## 2. Declaration

Follow the Bowling ball (`elements/BowlingBall/BowlingBallElementDeclaration.cs:12`), the delivered zero-parameter ball. The package implements `ITargetClassElement` (`CuriousContraptions.Abstractions.Mechanical/MechanicalContracts.cs:15`, which extends `IMechanicalElement`), `ISceneGeometryElement` (`CuriousContraptions.Abstractions/SceneGeometry.cs:10`), `IAmbientLoadElement` (`MechanicalContracts.cs:135`) and `IAirflowReceiverElement` (`MechanicalContracts.cs:50`). `KinematicMode.Dynamic`, `SupportedDomains = Mechanical`, carries the `capture-payload` target class (as `BowlingBallElementDeclaration.cs:50`), footprint one body, one moving, no constraints. The declaration file holds only expression-bodied members returning constants.

### Body, colliders and material

| Field | Value | Reason |
| --- | --- | --- |
| Sphere collider `col_0_0` | radius 0.32 m | **starting value**: just under the Basketball's 0.34 m; 0.64 m across fits the Toy cannon |
| Pentagons | no collider | owner, 16 December 2026: ball markings are cosmetic, printed flush, with no collider; this replaces the proud band of 21 November 2026 |
| Mass | 0.45 kg | **starting value**: below the Pressure plate's default 0.5 kg (`elements/PressurePlate/PressurePlateElementDeclaration.cs:39`), so one ball does not press it |
| Principal moments | 0.018432 kg·m² on each axis | solid sphere, 0.4 × 0.45 × 0.32² |
| Restitution | 0.65 | **starting value**: livelier than the Basketball (0.55), far above the Bowling ball (0.14) |
| Friction, rolling resistance, bounce threshold | 0.3, 0.03, 0.1 m/s | the shared ball values; rolling a little freer than the Basketball |
| Gravity | (0, −9.81, 0) m/s² | world gravity |
| Ambient load | linear drag 0.04 1/s, no buoyancy | as `BowlingBallElementDeclaration.cs:61`–`:62` |
| Airflow receiver | four normalised samples of weight 0.25 | as `BowlingBallElementDeclaration.cs:32`–`:35` |

The collider is a hidden `col_` node, separate from the drawn meshes. No joints, drives, stores, sensors, ports, events or parameters. It is 0.64 m across.

### Metadata and bindings

Category `Motion`; display name "Soccer ball"; description "A light, lively ball. Bounces higher and presses less than heavy balls."; colour (255, 248, 233)/255; pick radius 0.44; palette order 102 (coordinator decision 36, [palette allocation](readiness/palette-allocation.md)): it lists after every delivered Motion part, the Baseball (68) among them, and after the Programmable ball (101). `Parameters: []`. No presentation bindings: the root visual follows the one body's pose.

### Art and solidity

| Node | Mesh | Class | Moved by |
| --- | --- | --- | --- |
| `Visual/Visual_Sphere` | `SphereMesh` radius 0.32, cream `#fff8e9`, satin | solid: `col_0_0` | body pose |
| `Visual/Patch_0` to `Visual/Patch_11` | `pentagon.obj`, twelve navy `#293954` pentagons at an icosahedron's vertices, standing 0.45 mm off the sphere | printed marking, no collider | body pose |

Nothing is drawn more than 0.5 mm beyond 0.32 m. Icon: a cream disc with one navy pentagon and five short seam strokes. At a glance it differs from the Baseball by its twelve navy pentagons, and from the Basketball by its pale body and marking.

### Behaviour and numbers

Laws: gravity, contact with restitution (the solver multiplies the two colliders' restitutions, `CuriousContraptions.Simulation/WorkshopConstraintSolver.cs:117`), Coulomb friction (geometric mean, `:119`), rolling resistance and ambient drag. Benches, Walls and Ramps declare restitution 1 (`elements/Wall/WallElementDeclaration.cs:51`), so the ball's own value sets its bounce.

- **Bounce.** Fall fraction f = (first rebound peak − rest height) ÷ (release height − rest height) = 0.65² = 0.42 before drag; drag at 0.04 1/s over a 0.7 s fall removes about 3 % of speed each way, giving about 0.39. Basketball 0.55² = 0.30; Bowling ball 0.14² = 0.02.
- **Load.** 0.45 kg is under the plate's 0.5 kg default; two balls are 0.9 kg.
- **Cannon.** 0.64 m lies inside the chamber's 0.6–0.84 m window. The default 114 J store reaches the actuator's 12 m/s target, so the target limits it: 11.9 m/s for ½ × 0.45 × 12² = 32 J.
- **Bumper.** The default Bumper pays toward 8 m/s from a 32 J preload; the ball reaches the target.
- **Pipe and feeders.** 0.64 m passes the 1.3 m bore and lies inside the 0.62–0.78 m range the Hopper and shuttle feed singly (owner decision, 22 November 2026).
- **Pentagons.** They are flush and have no collider, so the ball lands and rolls on its sphere in every pose.

## 3. Engine capabilities

Map row families: ContactImpulse, EnvironmentState, FiniteLedger, GeometryQuery, JointConstraint (unused), RigidBodyDynamics, SlidingFriction. The Family contract's probe lists seventeen rows; the ones this identity turns on are below. Tests marked † were opened for this revision; the others are named by the contract's probe and were not re-opened.

| Capability | Status | Evidence |
| --- | --- | --- |
| Dynamic sphere with declared mass, moments, material and gravity | present | `BowlingBallElementDeclaration.cs:40`–`:59`; `WorkshopBowlingTests.BothBallsCompileAsDynamicSpheresWithTheirDeclaredMaterialsAndSolidInertia` † (`CuriousContraptions.tests/WorkshopBowlingTests.cs:42`) |
| Bounce by declared restitution, settle on the bench | present | `WorkshopConstraintSolver.cs:117`; `TennisBallTests.TennisReboundsAboveMatchedHeavierBallsAndSettlesOnTheBench` † (`CuriousContraptions.tests/TennisBallTests.cs:84`) |
| Zero-parameter instance; a forged parameter refused in a save | present | `BowlingBallElementDeclaration.cs:26`; `PayloadInstanceTests.ABareGenericPayloadRecordLoadsAndAnyParameterIsRefused` † (`CuriousContraptions.tests/PayloadInstanceTests.cs:416`) |
| Capture by a Receiver, with a shifted miss | present | `elements/Receiver/ReceiverElementDeclaration.cs:12`; `PayloadInstanceTests.AReceiverCapturesEitherKindAndAShiftedMissNever` † (`PayloadInstanceTests.cs:259`) |
| Run, Reset, save and load of a payload | present | `PayloadInstanceTests.BothKindsFallAgainAfterExactResetAndReload` † (`PayloadInstanceTests.cs:276`) |
| Contact-load threshold | present | `PressurePlateElementDeclaration.cs:39`; `PressurePlateTests.TheInstanceMinimumMassDecidesItsOwnGate` † (`CuriousContraptions.tests/PressurePlateTests.cs:407`) |
| Flush marking on a dynamic ball | present | `elements/Ball/ball.tscn`; `BallRuns.AssertPrinted` (`CuriousContraptions.tests/PlayRun.cs`) |
| Airflow receiver, ambient drag | present | `MechanicalContracts.cs:50`, `:135`; drag asserted in the Bowling test above †; airflow by `FanGuidanceTests.ExistingPayloadsReceivePaidLateralGuidanceOnlyWithEnabledFlow` |
| Coverage admits a named-identity package | present | the reader binds a package through its own requirement anchor (`tools/Coverage/NamedPackageSources.cs`) |

Nothing this part declares is missing in the engine, and no element-specific engine code is needed. The collaborators' passes it meets are owned by the engine programme: the Cannon's chamber queries by `ENGINE-SPATIAL-QUERIES`, the plate's and Bumper's contact rows by `ENGINE-CONTACT-OBSERVATIONS`, the Receiver's residence by `ENGINE-SENSOR-VOLUMES`. This part designs around none of them.

## 4. Sources and legacy

- Requirement: "Distinct lightweight ball uses measured authored contact properties"; outcome "Its bounce and load differ reproducibly from a heavy ball" ([element-077](../requirements.md#element-077)).
- A search at `a6c914e` for "soccer" over every Epic 7 deletion path found nothing. The ball facts below apply.

| # | Fact | Citation | Disposition |
| --- | --- | --- | --- |
| L1 | Isolated drop: rebound ratio is bounce² | `CuriousContraptions.tests/PhysicsCalibrationTests.cs@a6c914e:L14-L67` | carry forward as row A2, with a game-grade band instead of ± 0.015 |
| L2 | A dropped ball settles on the bench without sinking | `CuriousContraptions.tests/FloorTests.cs@a6c914e:L26-L48` | carry forward |
| L3 | Plate minimum 0.5 kg: one 0.35 kg ball does not press, two do | `CuriousContraptions.tests/PressurePlateTests.cs@a6c914e:L38-L62` | carry forward as row A3 |
| L4 | Legacy ball material: restitution = bounce, threshold 0.1, friction 0.3 | `reference/cpu/MachinePart.cs@a6c914e:L236-L236` | carry forward the values; do not carry forward the CPU path |

**Files harvested:** `CuriousContraptions.tests/PhysicsCalibrationTests.cs`, `CuriousContraptions.tests/FloorTests.cs`, `CuriousContraptions.tests/PressurePlateTests.cs`, `parts/catalog/pressure_plate.tres`, `reference/cpu/MachinePart.cs`.

## 5. Acceptance outline

Requirement row: [element-077](../requirements.md#element-077). Tests are in `SoccerBallTests`, over the runs all fixed balls share (`BallRuns` in `CuriousContraptions.tests/PlayRun.cs`). Drop rows release every ball with its centre 3 m above the bench origin.

| # | Given / When / Then | Test | Control | Boundary and tolerance |
| --- | --- | --- | --- | --- |
| A1 | Given the palette entry, when compiled, then one dynamic body with the section 2 values and no parameters | `ItIsOneLightSphereWithPentagonsPrintedOnIt` | — | declared values are compared exactly: they are authored constants, not simulated floats |
| A2 | Given a Soccer ball, a Basketball and a Bowling ball released from one height, then the Soccer ball's f is 0.36–0.45 and exceeds the Basketball's by at least 0.06; all three rest | `ItReboundsHigherThanTheBasketballAndTheBowlingBallAndRests` | the Bowling ball (heavy) rebounds least | the 0.06 margin is a 16 cm peak difference on a 2.7 m fall, plainly visible; rest within 2400 ticks as a stall guard |
| A3 | Given one Soccer ball on a default plate, then the plate stays off; two balls, or one Bowling ball, switch it | `OneBallLeavesADefaultPlateOffAndTwoOrAHeavyBallSwitchIt` | the Bowling ball | plate minimum set to 0.45 kg: one ball switches it (inclusive) |
| A4 | Given a default-size Ramp at 10° and the ball 1.5 m up the slope, then it rolls off the lower end, travels at least 0.64 m beyond it, and 480 ticks later is slower than when it left | `ItRollsDownARampAndSlowsOnTheBench` | on the level bench it moves less than 1 cm in 600 ticks | distance, slowing and a straight path only |
| A5 | Given Run, Reset, save and load with a Receiver below, then pose and kind are restored, an aligned ball is captured and a shifted one is not | `AReceiverCatchesItOnlyWhenItFallsIn`, `ResetSaveAndLoadRestoreIt` | the shifted ball | a save naming `soccer` with any parameter is refused atomically (typed `OutOfRange`) |
| A6 | Given the package in the bundle, then registry, palette, save and worker admission accept `soccer`; every drawn solid has its collider and no collider reaches beyond the art | a row in `VisibleSolidColliderTests`; the tests that run over every package in the bundle (`PackageRuntimeParityTests`, `CatalogueIntegrationTests`) | — | a duplicate id fails the bundle build |
| A7 | Given A4's construction, and the same with a Basketball, then four seconds after leaving the Ramp the Soccer ball is at least 0.1 m further on and 0.1 m/s faster | `ItRollsFurtherThanABasketball` | the Basketball | measured 0.68 against 0.51 m/s |
| A8 | Given a Soccer ball in a charged default Toy cannon, then it seats, is fired once and leaves at the cannon's full 12 m/s, as a Basketball does, for under 0.6 of the Basketball's charge | `TheCannonFiresItAsFastAsABasketballForLessOfItsCharge` | the Basketball; the Pool ball is refused ([EL-098](EL-098-pool-ball.md) A10) | predicted 32 against 72 J |

No ports, so no connection refusal applies. Parameter refusal is the forged-parameter half of A5. Generic lifecycle: `CatalogueIntegrationTests.EveryAdmittedDeclarationRetainsAuthoredStateAcrossRunResetSaveLoad` (`CuriousContraptions.tests/CatalogueIntegrationTests.cs:273`). The retained CAT-001 acceptance (gravity, rolling, bounce, momentum transfer, rest) is covered by A2, A4 and the delivered `TennisBallTests.ConfiguredMassChangesMomentumTransferredToAnEqualRadiusPayload`.

### Integration

- Works with Receiver, Pressure plate, Ramp, Wall, Bumper, Toy cannon, Pipe, Fan (all delivered).
- Campaign: the coverage ledger row "Basketball, bowling, tennis, baseball, soccer and programmable physical presets" reserves first use in levels 1–10, reuse 21–30, 41–50, 91–100, 136–150 (`docs/planning/requirements.md:2396`); chapter 1 "On a Roll".
- A level that places a named-package part is refused by the Coverage fixture rule on main (`tools/Coverage/CurrentCatalogue.cs:116`–`:120`, as the Family contract records), so its first level needs the lesson-fixture story S8.
- Coverage binding: the last section.

### Delivery

- **Shape.** One element of element batch 1, with its own commit and tests.
- **Prerequisites.** None open. An element is built once its own engine features are delivered (owner, 24 December 2026).
- **Form.** Port roles, node arity, target masks and mouth identities are written in the form `ENGINE-CAPABILITY-INSTANCES` leaves; the names here are today's (this part declares only its target class, `capture-payload`, and an airflow receiver).
- **Files.** `elements/SoccerBall/` (project, declaration and `.uid`, `soccer.tscn`, `icon.svg` and its import file); `CuriousContraptions.tests/SoccerBallTests.cs` (the test project compiles every top-level `*.cs` by one rule); one `CuriousContraptions.slnx` line; the hand lists the Family contract names under "Direct consumers" that S3 has not yet removed; the ledger row; the binding section, which this slice adds after its admission.
- **Review tier.** Engine tier, with the rest of its batch.
- **Disqualifiers the probe re-checks.** A chamber window that no longer admits 0.64 m.

## 6. Open questions

All resolved.

1. **Values** (radius, mass, bounce, rolling resistance): the spec's proposals are the starting values (D1). "Measured" in the requirement row is met by fixed authored values proven by A2 and A3.
2. **Airflow:** it responds through the receiver every delivered ball declares (Family contract decision 3).
3. **Fixed preset, no parameters** (D13); configurable balls are the Tennis ball and EL-076.
4. **Art:** twelve flush navy pentagons with no collider (owner, 16 December 2026: ball markings are cosmetic).

Needs the owner: none.

## Engine conformance (22 November 2026)

1. **Declaration data only.** One body, one collider, a material, a mass frame, an ambient load and an airflow receiver. No solver branch, callback or engine test on this package.
2. **Generic laws.** Gravity, contact with restitution and friction, rolling resistance, ambient drag, the airflow receiver law, the contact-load and capture sensors of other parts. Each acceptance row is a consequence of those laws and the declared values.
3. **Three layers.** Colliders: one hidden sphere on the body. Visuals: one sphere mesh matching it and twelve printed pentagons. Animation: none; the art follows the body pose.
4. **Flow and typing.** No ports, parameters or events; values are f32 constants.
5. **Flat state.** Bodies 1 (dynamic); colliders 1 (sphere); joints 0; drives 0; sensors 0; domain nodes 0; stores 0; airflow receivers 1; ambient loads 1; presentation bindings 0.
6. **Performance.** One primitive. A ball at rest sleeps with its island under `ENGINE-ISLANDS-SLEEP`'s general rule (delivered, `f28772b1`; [Physics Core §5.3](../../design/physics-core-and-soa.md#sleep-rule)) and then costs no mechanical solver time; the part adds no sleep rule, and nothing here depends on it. It is 0.64 m across and bounded to cannon and bumper speeds; tunnelling is excluded by the engine's general means, exercised for balls by `PayloadInstanceTests.APayloadDrivenIntoTheBenchAtFortyMetresPerSecondNeverTunnels` (`PayloadInstanceTests.cs:232`).
7. **Tests are scenarios.** Every row runs the production simulation with delivered parts.

**Verdict: conforms** (the audit's fixes of 22 November 2026, the owner-decision 3a wording, are applied).

## Package source binding

**Package:** soccer.
**Named identity:** [EL-077](../invest/named-elements.md#element-077).
**Acceptance:** [element-077](../requirements.md#element-077), [sequence-task-630](../requirements.md#sequence-task-630).
**Decision:** [S647](../invest/scope-corrections.md#s647).
**Mode records:** Configuration=Fixed.

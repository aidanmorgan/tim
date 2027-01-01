---
title: 'Element batch 3: Powered, fixed and alternating ball diverters, Spiral tube, Wheel, Pool cue and Screw slide'
type: 'feature'
created: '2026-12-31'
status: 'done'
baseline_revision: '91c5f330'
review_loop_iteration: 0
followup_review_recommended: true
context:
  - '{project-root}/AGENTS.md'
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/planning/elements/EL-162-fixed-ball-diverter.md'
  - '{project-root}/docs/planning/elements/EL-163-powered-ball-diverter.md'
  - '{project-root}/docs/planning/elements/EL-164-alternating-ball-diverter.md'
  - '{project-root}/docs/planning/elements/EL-107-spiral-delay-tube.md'
  - '{project-root}/docs/planning/elements/EL-116-passive-wheel.md'
  - '{project-root}/docs/planning/elements/EL-097-pool-cue.md'
  - '{project-root}/docs/planning/elements/EL-053-rotary-to-linear-converter.md'
warnings: []
deferred: []
---

<intent-contract>

## Intent

**Problem:** Seven catalogue parts have every engine feature they need but no package.

**Approach:** Deliver each as declaration data, art and bindings on the unchanged engine, with its own spec, tests and commit. The batch shares one run of the tests Proportionate testing requires, one review and one publication.

## Boundaries & Constraints

**Always:** no engine change and no element branch; visible means solid; approved palette; tests on the real production Run; one current path.

**Never:** an engine patch to make a part fit (the part is dropped instead); a change to the ropes, the Pulley package or the contact solver, which other lanes own; hash assertions, skipped tests, mutation runs or browser tests.

**Acceptance:** section 5 of each element's spec. The rows are A1–A6 (fixed diverter), A1–A10 with A5b (powered diverter), A1–A9 (alternating diverter), A1–A8 with A4b (Spiral tube), W1–W7 (Wheel), A1–A12 (Pool cue) and A1–A12 with A6b (Screw slide). Each row names its test.

**Completion (owner, 24 December 2026):** a part is complete only when a player can play it on the live GitHub Pages site with ordinary controls. At publication its state is "published, live playtest pending".

</intent-contract>

## State

- All seven are built and reviewed. None was dropped. Published on main at `021f595e`; the live playtest passed on 1 January 2027 ([receipt](#terminal-receipt--1-january-2027)). Browser qualification is pending post-catalogue.
- The testing owed is the element-batch row of **Proportionate testing**. No shared engine code changed, so no full round is owed. Totals are in [run log E4](run-logs/spec-element-batch-3.md#e4-verification).

| Element | Package id | Tests |
| --- | --- | --- |
| [EL-163 Powered diverter](../../docs/planning/elements/EL-163-powered-ball-diverter.md) | `diverter_powered` | `DiverterPoweredTests` |
| [EL-164 Alternating diverter](../../docs/planning/elements/EL-164-alternating-ball-diverter.md) | `diverter_alternating` | `DiverterAlternatingTests` |
| [EL-162 Ball diverter](../../docs/planning/elements/EL-162-fixed-ball-diverter.md) | `ball_diverter` | `BallDiverterTests` |
| [EL-107 Spiral tube](../../docs/planning/elements/EL-107-spiral-delay-tube.md) | `spiral_pipe` | `SpiralPipeTests` |
| [EL-116 Wheel](../../docs/planning/elements/EL-116-passive-wheel.md) | `passive_wheel` | `WheelTests` |
| [EL-097 Pool cue](../../docs/planning/elements/EL-097-pool-cue.md) | `pool_cue` | `PoolCueTests` |
| [EL-053 Screw slide](../../docs/planning/elements/EL-053-rotary-to-linear-converter.md) | `screw_slide` | `ScrewSlideTests` |

Each part is one commit, in this order; the shared records follow in one more.

**Decision:** the planned ids `diverter_fixed`, `spiral_tube` and `rotary_to_linear_converter` became `ball_diverter`, `spiral_pipe` and `screw_slide`, because solver code already uses the words "fixed", "tube" and "rotary", which the package isolation guard refuses. `wheel` became `passive_wheel`, because the browser's own word for scrolling stands in the built page, which the same guard reads when a build is left in the tree. Its package is `PassiveWheel` for the same reason: the rope code has a method called `OnWheel`. The player sees "Ball diverter", "Spiral tube", "Screw slide" and "Wheel".

**Not taken.** These were set aside after reading their specs; none was tried on the engine, so whether they need engine work is unknown, not cleared: EL-055 Brake (two supplied drives against each other), EL-065, EL-069 and EL-070 (rope loads, in another lane's code), EL-102 Large pipe and the wall variants EL-073 and EL-074 (little that the Pipe and Wall do not do).

## The elements, and what a player should do and see

These steps are for the live playtest. A Run lasts 30 seconds. Every part's icon must show in the parts list. In each diverter a ball enters at the narrow end and rolls down to the two lanes.

### EL-163 Powered diverter

1. Place a Powered diverter, a Ball just above its narrow end, and two Batteries. With Power, connect the first to Power in and the second to Blue lane. Switch the second off and Run. The Ball leaves by the gold lane.
2. Reset, switch the second on and Run with the Ball a little higher up a Ramp. The blade swings over in about a second and a half with its lamp blue, and the Ball leaves by the blue lane.
3. Move the second Battery to Gold lane. The blade stays at gold.

**Limit:** a ball that arrives while the blade swings can be knocked back up the tray. It rolls down again if a Ramp stands behind it. Balls up to 0.80 m across fit, one behind another. The lamp stays blue while the motor pushes against a ball.

### EL-164 Alternating diverter

1. Place an Alternating diverter, a Battery on its Power in, and three Balls that reach it two seconds or more apart (a Ramp of them, or a Reload shuttle). Run. They take gold, blue, gold.
2. Remove the power and Run again. All three take the gold lane.

**Limit:** a ball that follows closely may share the lane or be knocked back. Size, order and lamp are as for the Powered diverter.

### EL-162 Ball diverter

1. Place a Ball diverter and a Ball just above its narrow end. Run. It leaves by the gold lane.
2. Set Wedge position to the other end and Run. It leaves by the blue lane.
3. Set it to 0. The Ball stops at the wedge, and a Pool ball goes by.

**Limit:** balls up to 0.85 m across fit, one behind another.

### EL-107 Spiral tube

1. Lift a Spiral tube clear of the bench. Set a Ramp in line with its upper mouth, the Ramp's end a little above the mouth's lower lip, and drop a Ball onto the Ramp. Run. The Ball goes round twice and comes out below about six seconds later.
2. Join a Pipe to each mouth. The Ball passes through all three.

**Limit:** balls up to 1.2 m across fit. A slow ball rests against the lip when the Ramp ends a few centimetres below it.

### EL-116 Wheel

1. Place a Wheel on the bench and Run. It stands still.
2. Place it on a Ramp. It rolls down, on along the bench, and stops standing up.
3. Let a Ball roll into it. It rolls away.

### EL-097 Pool cue

1. Place a Pool cue, a Pool ball just ahead of its blue tip, and two Batteries. With Power, connect one to Power in and the other to Strike. Run. The cue strikes the ball away and stays out.
2. Move the second Battery to Draw back during the Run's next try: the cue stays home, or returns if it stood out.
3. Place the ball a third of a metre to the side. The cue misses it.
4. Raise Strike speed. The ball leaves faster.

### EL-053 Screw slide

1. Place a Screw slide with a Ball in front of its block, a Battery and an Electric motor. Connect Battery to motor with Power, and the motor's turning socket to Turning in with Belt. Run. The wheel turns and the block pushes the Ball along.
2. Raise Slide rate. The block goes faster.
3. Put a Wall in its way. Block, wheel and motor stop.
4. Turn it on end. It lifts its block, and the block sinks when the power goes.

### One machine with all seven

See [run log E5](run-logs/spec-element-batch-3.md#e5-page-check) for the machine that was played, with its positions.

## Doubts settled

| Doubt | Result on the production engine |
| --- | --- |
| A hinge that a supply turns to a place and holds | Works as a supplied, self-locking slider with a gear to the hinge (both powered diverters) |
| Balls that take turns without a script | Works as a memory that two passages write (Alternating diverter) |
| A ball inside coils of torus walls | Works; no ball left the tube (Spiral tube) |
| A collider whose place follows a parameter | Works for real parameters only, so the lane is a distance (Ball diverter) |
| A drive that a load holds, at its highest speed, on one Battery | The push is capped at supplied energy over commanded speed. The diverters' drive takes 45 W and the cue's at most 120 W, so one Battery gives the whole push. The Screw slide has no supplied drive |

## Code Map

- `elements/DiverterPowered`, `DiverterAlternating`, `BallDiverter`, `SpiralPipe`, `PassiveWheel`, `PoolCue` and `ScrewSlide`: project, declaration, scene, icon and its import file.
- `CuriousContraptions.slnx`: seven project lines.
- `CuriousContraptions.tests`: one test class per element, and helpers in the shared `Machine`. `VisibleSolidColliderTests`, `PackageRuntimeParityTests`, `CompoundInertiaTests` and `TubeMouthSnapTests` gain rows.
- Each element's spec, ledger row, decision block and sprint-status line. The palette orders were allocated already; `palette-allocation.md` names the three new ids.
- `docs/planning/elements/EL-217-reload-shuttle.md`: the sentence on its force is corrected.

### Capability probe

Every capability is present. None is missing or narrower, and no consumer outside this list changes.

| Capability | Symbol | Exercised before this batch by |
| --- | --- | --- |
| Slider with a supplied drive to a chosen end | `SupplyDriveTarget` (`SupplyContractValues.cs`) | `DeclaredPrismaticDriveTests`, `ReloadShuttleTests` |
| Slider and hinge joined by a ratio | `MechanicalTransmissionDescriptor` (`MechanicalContractValues.cs`) | `MechanicalKindRouteTests`, `ReverseTransmissionTests` |
| Supply routed through logic and contacts inside a part | `SupplyLogicDescriptor`, `SupplyContactDescriptor` | `ComposableSupplyRoutingTests`, `SupplyLogicNodeTests` |
| A passage that writes a memory | `ISignalElement` nodes | `DeclaredIndicatorPassageTests`, `DeclaredMemoryTests` |
| Hollow part-torus walls and collars | `ColliderShapeKind.Torus` | `WorkshopPhysicsLawHollowTests`, `HollowBoundsTests` |
| A collider whose place follows a parameter | `IParameterizedGeometryElement` (`SceneGeometry.cs`) | the Pipe's `length` in `PackageRuntimeParityTests` |
| Joining by snapping | `ISnapSocketElement` | the Pipe and its bends |

**Shape and tier:** an Element batch. No engine, abstraction, wire or tool file changes, but the shared test helper `Machine` and the arc check in `VisibleSolidColliderTests` do, so it is engine tier and all six layers run on the first pass.

### Element-free record (the eight questions of `_bmad/custom/element-free-engine-design.md`)

| Question | Answer |
| --- | --- |
| What behaviour is delivered? | The seven parts above, each to section 5 of its spec. |
| What is reusable? | Existing primitives only: sliders with supplied drives, hinges, transmissions, supply contacts and logic, memories, passages, hollow colliders, snap sockets. No new primitive. |
| What is declared? | Each package's bodies, joints, masses, materials, ports, supply and signal graphs, and presentation bindings. |
| How does it execute? | Declaration, compile, wire, worker, device, commit, by the same path as every other part. |
| Who owns changes? | The engine's committed state alone. Run, Reset and save/load use the generic paths. |
| What proves generality? | No file of the engine, worker or wire changed. The isolation and solver-name guards pass. |
| What is deleted? | No legacy exists for these parts. |
| What remains uncertain? | Browser qualification, post-catalogue. |

## Verification

The implementer runs every command below on the final commit; results and log paths are in [run log E4](run-logs/spec-element-batch-3.md#e4-verification). Any change to a package, a test or merged engine code invalidates them.

- The gate builds with compiler logs, then the whole `CuriousContraptions.tests` project, which holds the parts' own classes and every guard and registration class; then `tools/Coverage.Tests`.
- The maintainability gate, `npm run lint:check` and the commit hook.
- The page check in Chrome ([run log E5](run-logs/spec-element-batch-3.md#e5-page-check)).

**Acceptance-to-test table.** Section 5 of each element's spec has one row for each acceptance case, with its control and the test that proves it: [EL-162](../../docs/planning/elements/EL-162-fixed-ball-diverter.md), [EL-163](../../docs/planning/elements/EL-163-powered-ball-diverter.md), [EL-164](../../docs/planning/elements/EL-164-alternating-ball-diverter.md), [EL-107](../../docs/planning/elements/EL-107-spiral-delay-tube.md), [EL-116](../../docs/planning/elements/EL-116-passive-wheel.md), [EL-097](../../docs/planning/elements/EL-097-pool-cue.md), [EL-053](../../docs/planning/elements/EL-053-rotary-to-linear-converter.md). The whole-project run executes them all.

## Terminal receipt — 1 January 2027

- **Published:** commit `021f595ed033aa0876cb5d8025cf85e28f61f32b`, Pages run 52971574000 success, build mark 639343212239943981 on the live page.
- **Live playtest: PASS**, 31 December 2026 and 1 January 2027, in Chrome through Playwright with a player's controls only, in the angled view. No crash and no page or console error in the scenes below. Every whole Run ended by itself at about 30 s, and Back to building restored the bench.
- **Pages played on:** this one and the five published after it, up to `ca531ecf`. The parts' packages are the same on all of them; the main scenes were played on `f60779cc`.

| Played | Result | Seen on the live page |
| --- | --- | --- |
| Powered diverter | PASS | The ball takes the gold lane, and the blue one when that is powered |
| Alternating diverter | PASS | Three balls well apart take gold, blue, gold; without power all take gold. Followers 0.7 m and 1.6 m behind were played with a ball and a Basketball |
| Ball diverter | PASS, with a finding | Gold at one end of Wedge position, blue at the other. A new one stands at −0.5 m |
| Spiral tube | PASS | The ball goes round and comes out below after about 6 s |
| Wheel | PASS | Stands still on the bench, rolls down a Ramp, and rolls away when a ball hits it |
| Pool cue | PASS | Strikes the ball away, and comes home when Draw back is powered (played once) |
| Screw slide | PASS | Pushes a Basketball at 0.05 and at 0.1, stops against a Wall, lifts on end and sinks without power. The thread travels the way the block does |
| Each part in the list | PASS | Placed, moved, turned, set, removed, and every step undone |
| All seven in one machine | PASS | Three whole Runs, and again after Save and Load |
| Older machine of 13 parts with every kind of connection | PASS | Runs, and again after Save, reload and Load, also from one published page to the next |
| The committed playtest tool with `--part`, once for each part | 4 of 7 pass; 3 fail one check | Four runs pass all 29 checks. The two powered diverters and the Spiral tube pass 28 and fail the check of the part itself, by a fault of the tool; see below |

**The tool's failed check.** "Cannot tell how high … stands; it is not where the player pointed." In the pictures each part stands on the bench where it was put, with its arrows drawn. The tool misreads the arrows of these three parts; the game is not at fault, and the same parts were placed, moved and run in the scenes above.

**Finding, for batch 5.** With Wedge position 0, a Pool ball exactly on the centre line stops against the wedge and stays there, although step 3 above says that it goes by. One 8 cm to the side goes by, in both Runs. A player who places parts on the grid hits the exact middle easily, so either the ball should go by or the words should say that it can stop. It does not fail the batch: nothing breaks, and every other setting works (coordinator, 1 January 2027).

**Not tested:** the listed size limits, two balls side by side, and the cue with its power cut in mid-stroke.

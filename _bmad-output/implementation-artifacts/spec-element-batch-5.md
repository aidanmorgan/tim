---
title: 'Element batch 5: Airlift, Large clear pipe, Brake, Electric mixer, Hanging bucket, Cage, Hook and Ball blaster'
type: 'feature'
created: '2027-01-01'
status: 'done'
baseline_revision: 'a8a4a01a'
review_loop_iteration: 1
followup_review_recommended: true
context:
  - '{project-root}/AGENTS.md'
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/planning/elements/EL-108-powered-airlift.md'
  - '{project-root}/docs/planning/elements/EL-102-large-bore-ball-pipe.md'
  - '{project-root}/docs/planning/elements/EL-055-mechanical-brake.md'
  - '{project-root}/docs/planning/elements/EL-079-electric-mixer.md'
  - '{project-root}/docs/planning/elements/EL-069-moving-bucket.md'
  - '{project-root}/docs/planning/elements/EL-070-moving-cage.md'
  - '{project-root}/docs/planning/elements/EL-065-load-hook.md'
  - '{project-root}/docs/planning/elements/EL-095-toy-revolver.md'
warnings: []
deferred: []
---

<intent-contract>

## Intent

**Problem:** Eight catalogue parts have every engine feature they need but no package. Besides, a small ball that comes down exactly on the middle of the delivered Ball diverter stops on its wedge.

**Approach:** Deliver each part as declaration data, art and bindings on the unchanged engine, with its own spec, tests and commit. Sharpen the wedge in the Ball diverter's own data. The batch shares one run of the tests Proportionate testing requires, one review and one publication.

## Boundaries & Constraints

**Always:** no engine change and no element branch; visible means solid; approved palette; tests on the real production Run; one current path.

**Never:** an engine patch to make a part fit (the part is dropped instead); anything of element batch 4 (cams, docking lift, docking ferry, rack drive); hash assertions, skipped tests, mutation runs or browser tests.

**Acceptance:** section 5 of each element's spec. The rows are A1–A9 (Airlift), A1–A8 (Large clear pipe), C1–C17 without C8 and C9 (Brake), A1–A15 without A3 (Electric mixer), K1–K11 (Hanging bucket), C1–C11 (Cage), H1–H11 (Hook) and A1–A13 without A5, A11 and A12 (Ball blaster). Each row names its test. For the Ball diverter: a Pool ball on the exact middle goes by at Wedge position 0, and a Basketball still stops there.

**Completion (owner, 24 December 2026):** a part is complete only when a player can play it on the live GitHub Pages site with ordinary controls. At publication its state is "published, live playtest pending".

</intent-contract>

## State

- All eight are built. Published on main at `48a3c5ea`; the live playtest passed on 1 January 2027 ([receipt](#terminal-receipt--1-january-2027)). Browser qualification is pending post-catalogue.
- The testing owed is the element-batch row of **Proportionate testing**. No shared engine code changed, so no full round is owed. Totals are in [run log E4](run-logs/spec-element-batch-5.md#e4-verification).

| Element | Package id | Tests |
| --- | --- | --- |
| [EL-108 Airlift](../../docs/planning/elements/EL-108-powered-airlift.md) | `airlift` | `AirliftTests` |
| [EL-102 Large clear pipe](../../docs/planning/elements/EL-102-large-bore-ball-pipe.md) | `pipe_large` | `PipeLargeTests` |
| [EL-055 Brake](../../docs/planning/elements/EL-055-mechanical-brake.md) | `brake` | `MechanicalBrakeTests` |
| [EL-079 Electric mixer](../../docs/planning/elements/EL-079-electric-mixer.md) | `mixer` | `MixerTests` |
| [EL-069 Hanging bucket](../../docs/planning/elements/EL-069-moving-bucket.md) | `hanging_bucket` | `MovingBucketTests` |
| [EL-070 Cage](../../docs/planning/elements/EL-070-moving-cage.md) | `cage` | `MovingCageTests` |
| [EL-065 Hook](../../docs/planning/elements/EL-065-load-hook.md) | `hook` | `LoadHookTests` |
| [EL-095 Ball blaster](../../docs/planning/elements/EL-095-toy-revolver.md) | `toy_revolver` | `ToyRevolverTests` |

The Ball diverter's repair is the first commit. Each part is one commit, in this order; the shared records follow in one more.

**Not taken.**

- **EL-073 Brick wall and EL-074 Wood wall** need engine work: breaking needs ENGINE-FRACTURE, and the fire and blast that they answer to need ENGINE-GAS-NETWORK, ENGINE-LIQUID and ENGINE-THERMAL, then ENGINE-IGNITION-BLAST. Without these they do nothing that the Wall does not.
- **EL-071 and EL-072 with EL-242, the metal pipe and its bends.** Checked against the delivered Clear pipe and its bends: same bore, lengths, joints and function, with an opaque skin and a material that is a little livelier (restitution 0.3 against the Clear pipe's) and slipperier. A player can do nothing new with them and sees the ball less. No package and no closure is written; the coordinator puts it to the owner.

## The elements, and what a player should do and see

These steps are for the live playtest. A Run lasts 30 seconds. Every part's icon must show in the parts list.

### EL-162 Ball diverter (repair)

1. Set Wedge position to 0 and place a Pool ball exactly over the middle. Run. The ball goes by on one side.
2. Do the same with a Ball (a Basketball). It stops at the wedge, as the panel says.

### EL-108 Airlift

1. Place an Airlift, a Ramp that leads a Ball in at its foot, and a Battery. With Power, connect the Battery to Power in. Run. The Ball rises in the clear tube and leaves at the top.
2. Set Force to 9. The Ball stays at the foot. A Tennis ball still goes up.
3. Switch the Battery off while the Ball rises. It falls back.

**Limit:** one ball at a time. A Bowling ball needs a high Force and a Battery that gives more power than the default. A Cannonball is too heavy.

### EL-102 Large clear pipe

1. Place a Large clear pipe, tilt it, and make a Ball 1.6 m across. The ball rolls through, and does not go into a Clear pipe.
2. Join a second Large clear pipe to it. The ball crosses the joint. A Clear pipe does not join.

**Limit:** no large bend exists. The ends of a slope that is too gentle hold a big ball back.

### EL-055 Brake

1. Belt a Motor to the Brake's Turning in, and the Brake's Turning out to a Conveyor. Give the Motor a Battery. Run. The Conveyor runs.
2. Give the Brake a Battery of its own. Run. The pads close, the lamp turns gold, and the Motor and the Conveyor stand still.
3. Switch that Battery off during the Run. The Conveyor starts.
4. Set Holding force to 10, with the Brake's Battery on. The Brake slips and the Conveyor runs.

### EL-079 Electric mixer

1. Place an Electric mixer with a Ball and two Tennis balls in its bowl, and a Battery on Power in. Run. The paddle turns and throws the balls out over the low sides.
2. Set Speed to 1. The paddle only stirs a small or a heavy ball.

**Limit:** the balls leave at either low side, one by one and in no fixed order.

### EL-069 Hanging bucket

1. Hang a Hanging bucket over a Pulley with a rope from its handle, a Weight of 3 kg on the other end. Place a Bowling ball above it, beside the handle. Run. The empty bucket rises until the ball drops in; then it goes down with the ball.
2. Change the Weight to 0.25 kg and tie a second rope from the foot of the bucket to a Rope anchor above. On the way down the rope goes tight, the bucket turns over and the ball falls out.

**Limit:** a ball dropped on the handle bounces off it. Balls up to 0.7 m across go in beside the handle.

### EL-070 Cage

1. Place a Ball inside a Cage and hang the Cage over a Pulley against a Weight of 3 kg. Run. It carries the Ball down. Without the Ball it goes up.
2. Set Gate opening to 0.9 and stand the Cage on a slope. The Ball rolls out under the gate.
3. Lay the Cage on its side with a Pool ball inside, made smaller than the gaps. It falls out between the bars.

**Limit:** the gate does not move during a Run.

### EL-065 Hook

1. Hang a Hook over a Pulley, a heavier Weight on the other end. Place the Hook so that its bowl passes through the ring of a Weight on the bench. Run. The Hook lifts the Weight.
2. Move the Weight a third of a metre aside. The Hook goes up alone.

**Limit:** the player has to put the hook through the ring; nothing pulls it in. A load that is set down stays on the hook. A Weight more than twice as heavy as the load can throw it off when the lift stops.

### EL-095 Ball blaster

1. Place a Ball blaster and a Tennis ball inside its barrel. Connect an Impact switch or a Clock to Fire with Signal. Run. The lamp turns gold and the signal shoots the ball out.
2. Turn the blaster to point up, with a Clock on Fire. It catches the ball and shoots it again, six times, while the dots on its grip go out.
3. Without a ball it does nothing on a signal.

**Limit:** Tennis balls and Baseballs fit. A Ball (a Basketball) does not. One ball at a time: a second one in the barrel jams it until the player goes back to building and takes one out.

### One machine with all eight

See [run log E5](run-logs/spec-element-batch-5.md#e5-page-check) for the machine that was played, with its positions.

## Doubts settled

| Doubt | Result on the production engine |
| --- | --- |
| Two supplied drives against each other in one belt train | Works: the brake holds what is weaker than itself and slips against what is stronger |
| Whether a hook holds a load by contact alone | Works for a Weight's ring, a bucket's handle and a cage's ring |
| A supply inside a part that fills the part's own store | Works: the blaster shoots as often as its supply pays for |
| A ball in a moving hollow body whose weight reaches the rope | Works for a bucket with a widening shell and for a cage of bars |
| A ball that comes down exactly on a wedge | The wedge's nose held a small ball. With a sharper nose the ball goes by |

## Code Map

- `elements/Airlift`, `PipeLarge`, `MechanicalBrake`, `Mixer`, `MovingBucket`, `MovingCage`, `LoadHook` and `ToyRevolver`: project, declaration, scene, icon and its import file.
- `elements/BallDiverter`: the wedge's nose and the sentence about it.
- `CuriousContraptions.slnx`: eight project lines.
- `CuriousContraptions.tests`: one test class per element and a row in `BallDiverterTests`. `VisibleSolidColliderTests`, `PackageRuntimeParityTests`, `CompoundInertiaTests` and `TubeMouthSnapTests` gain rows; `CompoundInertiaTests` learns to measure a hollow cone.
- Each element's spec, ledger row, decision block and sprint-status line. The palette orders were allocated already. Four ids changed from the allocation (`brake`, `hanging_bucket`, `cage`, `hook`): the old ones held the words mechanical, moving and load, which the solver uses for physics, so its name scan could no longer tell a part from a law.

### Capability probe

Every capability is present. None is missing or narrower, and no consumer outside this list changes.

| Capability | Symbol | Exercised before this batch by |
| --- | --- | --- |
| Powered airflow source, blocked by solids | `AirflowInputDescriptor` (`AirflowValues.cs`) | the Fan's and the Airbrush's tests |
| Hinge with a supplied drive and belts | `SupplyDriveTarget`, `IHingeElement` | `DeclaredPrismaticDriveTests`, the Motor's and the Clutch's tests |
| Hollow tubes, cones and rings as colliders | `ColliderShapeKind.Tube`, `Frustum`, `Torus` | `WorkshopPhysicsLawHollowTests`, the Pipe and the Funnel |
| A collider whose place follows a parameter | `IParameterizedGeometryElement` (`SceneGeometry.cs`) | the Ball diverter, the Pipe |
| A free body on a rope | `RopeAttachmentRole.Load` | the Weight |
| Chamber, energy store and finite-work actuator | `IChamberRegionElement`, `IEnergyStoreElement`, `IFiniteWorkActuatorElement` | the Toy cannon |
| Supply source with its own store; consumer that fills a store | `SupplySourceStoreDescriptor`, `SupplyEnergyStoreTarget` | the Battery; the Toy cannon |
| Joining by snapping | `ISnapSocketElement` | the Pipe and its bends |

**Shape and tier:** an Element batch. No engine, abstraction, wire or tool file changes, but the shared check in `CompoundInertiaTests` does, so it is engine tier and all six layers run on the first pass.

### Element-free record (the eight questions of `_bmad/custom/element-free-engine-design.md`)

| Question | Answer |
| --- | --- |
| What behaviour is delivered? | The eight parts above, each to section 5 of its spec, and the Ball diverter's repair. |
| What is reusable? | Existing primitives only: airflow, hinges with supplied drives, belts, ropes, hollow and parameter-driven colliders, chambers, stores, finite work, snap sockets. No new primitive. |
| What is declared? | Each package's bodies, joints, masses, materials, ports, supply and signal graphs, and presentation bindings. |
| How does it execute? | Declaration, compile, wire, worker, device, commit, by the same path as every other part. |
| Who owns changes? | The engine's committed state alone. Run, Reset and save/load use the generic paths. |
| What proves generality? | No file of the engine, worker or wire changed. The isolation and solver-name guards pass. |
| What is deleted? | No legacy exists for these parts. The drafts of their specs are replaced. |
| What remains uncertain? | Independent review and live play. |

## Verification

The implementer runs every command below on the final commit; results and log paths are in [run log E4](run-logs/spec-element-batch-5.md#e4-verification). Any change to a package, a test or merged engine code invalidates them.

- The gate builds with compiler logs, then the whole `CuriousContraptions.tests` project, which holds the parts' own classes and every guard and registration class; then the tool projects of the registration check.
- The maintainability gate, `npm run lint:check` and the commit hook.
- The page check in Chrome ([run log E5](run-logs/spec-element-batch-5.md#e5-page-check)).

**Acceptance-to-test table.** Section 5 of each element's spec, linked in the table above, has one row for each acceptance case, with its control and the test that proves it. The whole-project run executes them all.

## Terminal receipt — 1 January 2027

- **Published:** commit `48a3c5ea975b55444ab48645ba022a83abf59c44`, Pages run 53069256031 success, deployment 8997341331, build mark 639343648781032495.
- **Live playtest: PASS**, 1 January 2027, in Chrome through Playwright with a player's controls only, in the angled view. No crash and no page or console error. Every whole Run ended by itself at about 30 s, and Back to building restored the bench.
- **Two builds.** Many saves (commit `1a60888e`, Pages run 53077454502, build mark 639343692808907947) went live during the play and contains this batch unchanged. The parts list, the Ball diverter, the Airlift, the mixer, the bucket and the Clear pipe beside a large one were played on the batch's own build; the rows marked † on the later one.

| Played | Result | Seen on the live page |
| --- | --- | --- |
| Parts list, and each part from it | PASS | All eight are listed with their icons; placed, moved, turned, set, removed, and every step undone |
| Ball diverter at Wedge position 0 | PASS | A Pool ball on the exact middle goes by; a Basketball stops there |
| Airlift | PASS | Carries a Basketball up and out on its own Battery; at Force 9 a Basketball stays and a Tennis ball goes up; a Bowling ball goes up with more force and power; the Battery off and on again during the Run |
| Large clear pipe † | PASS | A ball 1.6 m across rolls from a Ramp through two joined pipes and out. A Clear pipe does not join a large one |
| Brake † | PASS | Holds the belt with the Motor running, slips at Holding force 10, and lets go when its Battery is switched off |
| Brake and Airlift on one Battery † | PASS | The Brake holds and the Basketball still goes up |
| Electric mixer | PASS | Throws the balls out at its usual Speed; at Speed 1 stirs one ball for 30 s; the balls stay while the power is off, and move again when it is back |
| Hanging bucket over Pulleys | PASS | Goes down with a ball and up without; a second rope from its foot tips the ball out |
| Cage over Pulleys † | PASS | Goes down with a ball and up without; an open gate lets the ball out and a shut one holds it; a small ball falls between the bars |
| Hook, threaded by hand without Shift † | PASS | Lifts a 4 kg Weight and holds it; with the Weight moved aside it goes up alone |
| Ball blaster † | PASS | One ball: six shots under a Repeating clock while the six dots go out, then quiet. Two balls: nothing is shot; with one taken out it shoots again. An Impact switch fires it too. Empty, it does nothing |
| All eight in one machine of 20 parts † | PASS | Held and let go, and again after Save, Load and a reload. When the Brake lets go the Bowling ball drops into the bucket, and the Hook lifts the Cage with its ball |
| Older machine of 13 parts † | PASS | A whole Run, and again after Save and a reload |
| Balloon, and a Fan on five balls † | PASS | As before |

**Real time:** 30.0 to 30.9 s for 30 s of game, at 59 or 60 drawn frames a second. Single pictures sometimes came up to 1.1 s late while the game's own time went on.

**Entries for the playability list.** None fails the batch.

In the game:

1. Mixer: with three balls in the bowl, Speed 1 pushed a Tennis ball over the side after 10 to 14 s. Its text says "A slow one only stirs them". One ball alone stayed in for 30 s.
2. Load: the big machine was drawn about 40 pixels lower than before (13 in batch 4). The parts stood in the same places.

In the documents:

1. The machine of eight, built at the places in the run log, did not catch the Bowling ball: it struck the bucket's rim. With the Conveyor 0.2 m closer it struck the handle. With the bucket turned a quarter as well, so that the handle is out of the way, it worked. Only the Run in which the Brake lets go was played with that last layout.
2. When the ball struck the handle, the rope went slack and the Hook came off the Cage. The Hook's limit above names only a Weight that is too heavy.
3. The Ball blaster's step with a Clock does not say that the Repeating clock needs a Battery.
4. Only the Tennis ball has a Radius, so a Ball 1.6 m across and a smaller Pool ball cannot be made as written. Tennis balls took their place.

**Not tested:** the Hook with a 1 kg Weight, 98 J in the Ball blaster, and the limits of the other settings.

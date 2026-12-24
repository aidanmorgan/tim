---
title: 'Element batch 2: Generator, Boxing glove, Flipper, Mouse motor, Trap door and Reload shuttle'
type: 'feature'
created: '2026-12-24'
status: 'in-review'
baseline_revision: 'ae0070e8'
review_loop_iteration: 0
followup_review_recommended: true
context:
  - '{project-root}/AGENTS.md'
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/planning/elements/EL-233-generator.md'
  - '{project-root}/docs/planning/elements/EL-237-boxing-glove.md'
  - '{project-root}/docs/planning/elements/EL-222-pinball-flipper.md'
  - '{project-root}/docs/planning/elements/EL-234-mouse-motor.md'
  - '{project-root}/docs/planning/elements/EL-238-selective-trap-door.md'
  - '{project-root}/docs/planning/elements/EL-217-reload-shuttle.md'
warnings: ['The full local round has not run on this candidate; the coordinator has held it for a live hotfix.']
deferred: []
---

<intent-contract>

## Intent

**Problem:** Six catalogue parts have every engine feature they need but no package.

**Approach:** Deliver each as declaration data, art and bindings on the unchanged engine, with its own spec, tests and commit. The batch shares one full round, one review and one publication (owner, 24 December 2026).

## Boundaries & Constraints

**Always:** no engine change and no element branch; visible means solid; approved palette; tests on the real production Run; one current path.

**Never:** an engine patch to make a part fit (the part is dropped instead); hash assertions, skipped tests, mutation runs or browser tests.

**Acceptance:** section 5 of each element's spec. The rows are Q1–Q9 (Generator), G1–G8 (Boxing glove), F1–F9 (Flipper), M1–M7 (Mouse motor), D1–D8 (Trap door) and A1–A9 (Reload shuttle).

**Completion (owner, 24 December 2026):** a part is complete only when a player can play it on the live GitHub Pages site with ordinary controls. At publication its state is "published, live playtest pending".

</intent-contract>

## State

- All six are built. None was dropped.
- Local proof on the last code commit, `dfb1ade0`: the affected and guard classes, 591 passed, 0 failed, 0 skipped. **The full local round is owed**, and publication waits for it.
- Independent review, publication and the live playtest are pending. Browser qualification is pending post-catalogue.

| Element | Package id | Commit | Tests |
| --- | --- | --- | --- |
| [EL-233 Generator](../../docs/planning/elements/EL-233-generator.md) | `dynamo` | `dc4d5b6d` | `GeneratorTests` |
| [EL-237 Boxing glove](../../docs/planning/elements/EL-237-boxing-glove.md) | `boxing_glove` | `162295b1` | `BoxingGloveTests` |
| [EL-222 Flipper](../../docs/planning/elements/EL-222-pinball-flipper.md) | `flipper` | `8b79d0ce` | `FlipperTests` |
| [EL-234 Mouse motor](../../docs/planning/elements/EL-234-mouse-motor.md) | `mouse_motor` | `4dcd6e76` | `MouseMotorTests` |
| [EL-238 Trap door](../../docs/planning/elements/EL-238-selective-trap-door.md) | `trap_door` | `cc355723` | `TrapDoorTests` |
| [EL-217 Reload shuttle](../../docs/planning/elements/EL-217-reload-shuttle.md) | `reload_shuttle` | `4defd983` | `ReloadShuttleTests` |

`dfb1ade0` then names the `Id` and `ScenePath` arguments in five declarations, because the coverage reader finds a package by those names. The five element commits before it fail `Coverage.Tests` on their own.

## The elements, and what a player should do and see

These steps are for the live playtest. They follow the machines in each element's native tests, whose files give exact positions; the tests do not cover every step in this order, and nobody has yet played one in a browser. A Run lasts 30 seconds. Every part's icon must show in the palette.

### EL-233 Generator

A turning shaft makes electricity. It stores none, and it returns less than it takes.

1. Place a Battery, an Electric motor, a Generator and a Powered gate in a row. Connect Battery to motor, motor shaft to Generator shaft, and Generator power out to the gate. Run.
2. See the Generator's rotor turn, its lamp light and the gate rise.
3. Switch the Battery off during the Run. The rotor runs down, the lamp goes out and the gate shuts.
4. Reset, remove the shaft connection and Run again. The gate stays shut.

**Decision:** the id is `dynamo` because solver code already uses the word `generator`, which the package isolation guard refuses. The player sees "Generator".

### EL-237 Boxing glove

One activation throws the glove out and holds it for the cooldown; a spring then brings it home. It ignores activations until then.

1. Place a Boxing glove, a Ball on the bench just in front of it, a Battery, and an Impact switch with a ball above it. Connect the Battery to the glove and the switch's signal to the glove's activation. Run.
2. See the ball hit the switch, the glove punch, the Ball roll away and the glove return. Its lamp and time bar show while the cooldown runs.
3. Raise Punch speed and Run again. The Ball leaves faster.
4. Remove the Battery connection and Run again. Nothing punches.

**Limits:** a glove pointed straight down hangs 0.16 m out, because its return spring also holds up the glove. Pointed up at the slowest punch and the longest reach, it stops at 0.59 m.

### EL-222 Flipper

A strike command with power throws the paddle up 50° and holds it. A spring returns it when either goes.

1. Place a Flipper, a Ball above the far end of its paddle, and two Batteries. Connect one to Power in and one to Strike. Switch the Strike Battery off and Run.
2. Let the Ball settle on the paddle, then switch the Strike Battery on. See the lamp light and the Ball thrown up.
3. Switch it off. The paddle falls back.
4. Reset, remove the Power in connection and strike again. The paddle does not move.

**Limit:** a 6 kg ball is too heavy for it on a default Battery.

### EL-234 Mouse motor

A knock on the red pad runs the wheel for a set time, from the mouse's own finite stamina. It has no electrical socket.

1. Place a Mouse motor, a Bowling ball above its red pad and a Conveyor belt with a Ball on it. Connect the mouse's shaft to the belt. Run.
2. See the wheel stand still until the ball lands, then turn for 3 seconds with its lamp gold while the belt carries the Ball. Then it runs down.
3. Raise the trigger threshold and Run again. The same drop does nothing.
4. Set stamina to 20 J with a heavy load on the belt. The mouse tires, its marks go dark and a second knock does nothing.

### EL-238 Trap door

Light balls roll across. A heavy ball tips the door and drops through, and two counterweights shut it again.

1. Place a Trap door, tilted about 3° down toward its exit, and a Ball on its entry sill. Run. The Ball rolls across.
2. Replace the Ball with a Bowling ball and Run. The door tips, the ball drops through and the door shuts.
3. Raise the Counterweight, and see the gold bar on the front weight grow. A ball that used to drop now crosses.

**Decision:** the weights hang on arms outside the rails. The drafted weight under the sill could turn only about 9°.
**Limit:** placed upside down, the door hangs open.

### EL-217 Reload shuttle

A sliding pocket takes one waiting ball at a time to an outlet. It waits while its launcher has not returned or a ball is still at the outlet.

1. Place a Reload shuttle, two Balls above its collar, and two Batteries. Connect the first to Power in and Launcher returned, and the second to Advance. Run.
2. See the pocket carry the first Ball to the hole while the shutter holds the second, return, and then carry the second.
3. Reset, put a Wall across the outlet and Run. The first Ball stays on the coral pad with its lamp lit, and the pocket waits at home with the second.
4. Remove the wall, switch the Advance Battery off and Run. No ball is fed.

**Decisions:** the walls and shutter stand 0.58 m high so that the pocket passes under the waiting ball; at 0.79 m a heavy second ball jammed it. The pad keeps its reading for 0.6 s after a ball leaves, which stops a rocking ball from restarting the stroke. "Not occupied" is an exclusive-or with the live supply, since a supply logic node needs two inputs.
**Limits:** it needs to stand upright, within about 10°. On the weakest force (10 N) a 6 kg ball stalls it; 20 N feeds it.

## Doubts the brief asked to settle

| Doubt | Result on the production engine |
| --- | --- |
| A timer driving a drive inside one package | Works (Boxing glove) |
| A driven, limited, sprung hinge | Works. The spring's rest is the lower stop, inside the travel, so ENGINE-JOINT-KINDS is not needed (Flipper) |
| Impact, timer and drive in a chain | Works. The knock is an `EveryStrike` integrity observer: a contact node fired once per Run (Mouse motor) |
| A load contact inverted | Works as an exclusive-or with the supply (Reload shuttle) |
| An offset centre of mass on a hinge | Honoured; it is what shuts the door (Trap door) |
| Coverage anchors for EL-233 | `todo-189` is followed by `sequence-task-366`; the own-anchor case is not needed |

## Code Map

- `elements/Dynamo`, `BoxingGlove`, `Flipper`, `MouseMotor`, `TrapDoor` and `ReloadShuttle`: project, declaration, scene, icon and its import file. Every `icon.svg.import` is identical to the Ball's (`importer="keep"`).
- `CuriousContraptions.slnx`: six project lines.
- `CuriousContraptions.tests`: one test class per element, and the shared `Machine` helper.
- `VisibleSolidColliderTests`: six package rows. `PackageRuntimeParityTests`: its compound-inertia branch is now a table of the compound bodies, with rows for the Trap door and Reload shuttle.
- Each element's spec, its ledger row, the palette allocation and sprint-status.

### Element-free record (the eight questions of `_bmad/custom/element-free-engine-design.md`)

| Question | Answer |
| --- | --- |
| What behaviour is delivered? | The six parts above, each to section 5 of its spec. |
| What is reusable? | Existing primitives only: limited, continuous and sliding joints with drives, springs and friction; supply sources, stores, contacts and logic; timers; integrity and load observers. No new primitive. |
| What is declared? | Each package's bodies, joints, masses, materials, ports, signal and supply graphs, and presentation bindings. |
| How does it execute? | Declaration, compile, wire, worker, device, commit, by the same path as every other part. |
| Who owns changes? | The engine's committed state alone. Run, Reset and save/load use the generic paths. |
| What proves generality? | No file of the engine, worker or wire changed. The isolation and solver-name guards pass. |
| What is deleted? | No legacy exists for these parts. |
| What remains uncertain? | The full round, independent review and live play. |

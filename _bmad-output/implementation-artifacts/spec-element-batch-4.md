---
title: 'Element batch 4: Single-lobe, Double-lobe and Rise-hold-fall cam, Docking lift and Rack drive'
type: 'feature'
created: '2026-12-31'
status: 'done'
baseline_revision: '1f0ca479'
review_loop_iteration: 0
followup_review_recommended: true
context:
  - '{project-root}/AGENTS.md'
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/planning/elements/EL-156-single-lobe-cam.md'
  - '{project-root}/docs/planning/elements/EL-157-double-lobe-cam.md'
  - '{project-root}/docs/planning/elements/EL-158-rise-hold-fall-cam.md'
  - '{project-root}/docs/planning/elements/EL-220-docking-lift.md'
  - '{project-root}/docs/planning/elements/EL-054-linear-to-rotary-converter.md'
warnings: []
deferred: []
---

<intent-contract>

## Intent

**Problem:** Five catalogue parts have every engine feature they need but no package.

**Approach:** Deliver each as declaration data, art and bindings on the unchanged engine, with its own spec, tests and commit. The batch shares one run of the tests Proportionate testing requires, one review and one publication.

## Boundaries & Constraints

**Always:** no engine change and no element branch; visible means solid; approved palette; tests on the real production Run; one current path; limits told in the part's own text.

**Never:** an engine patch to make a part fit (the part is dropped instead); hash assertions, skipped tests, mutation runs or browser tests.

**Acceptance:** section 5 of each element's spec. The rows are C1–C11 with C2h (the three cams, one shared test class), L1–L10 (Docking lift) and R1–R8 (Rack drive). Each row names its test.

**Completion (owner, 24 December 2026):** a part is complete only when a player can play it on the live GitHub Pages site with ordinary controls. At publication its state is "published, live playtest pending".

</intent-contract>

## State

- All five are built. Published on main at `8159c01b`; the live playtest passed on 1 January 2027 ([receipt](#terminal-receipt--1-january-2027)). Browser qualification is pending post-catalogue.
- The testing owed is the element-batch row of **Proportionate testing**. No shared engine code changed, so no full round is owed. The totals without the ferry are in [run log E6](run-logs/spec-element-batch-4.md#e6-the-ferry-leaves).

| Element | Package id | Tests |
| --- | --- | --- |
| [EL-156 Single-lobe cam](../../docs/planning/elements/EL-156-single-lobe-cam.md) | `eccentric_cam` | `CamTests` |
| [EL-157 Double-lobe cam](../../docs/planning/elements/EL-157-double-lobe-cam.md) | `twin_cam` | `CamTests` |
| [EL-158 Rise-hold-fall cam](../../docs/planning/elements/EL-158-rise-hold-fall-cam.md) | `pausing_cam` | `CamTests` |
| [EL-220 Docking lift](../../docs/planning/elements/EL-220-docking-lift.md) | `docking_lift` | `DockingLiftTests` |
| [EL-054 Rack drive](../../docs/planning/elements/EL-054-linear-to-rotary-converter.md) | `rack_pinion` | `RackPinionTests` |

Each part is one commit, in this order; the shared records follow in one more.

**Taken out:** the Docking ferry (EL-062) was built in this batch and removed before publication, because no power rating served both its gate and a Docking lift on the same Battery. Branch `ferry-later` keeps it; [its spec](../../docs/planning/elements/EL-062-docking-ferry.md) says what it waits for, and [run log E6](run-logs/spec-element-batch-4.md#e6-the-ferry-leaves) has the measurements.

**Decision:** the planned ids `cam_single`, `cam_double` and `cam_dwell` became `eccentric_cam`, `twin_cam` and `pausing_cam`, because solver code already uses the words "single", "double" and "dwell", which the package isolation guard refuses. `linear_to_rotary_converter` became `rack_pinion`, the mechanism's own name.

**Not taken.**

| Candidate | Reason |
| --- | --- |
| EL-062 Docking ferry | Built and taken out: see above |
| EL-238 Trap door, EL-222 Flipper | Delivered already (`trap_door`, `flipper`) |
| EL-111 Centrifugal governor | Missing in general: solids thinner than 6 cm across, and links between two moving bodies on a carrier that turns. From reading, not tried on the engine |
| EL-079 Electric mixer | Left for a later batch; not tried |
| EL-095 Toy revolver ("Ball blaster") | Left for a later batch; not tried. It is not a duplicate of the Toy cannon: see the comparison below |

**EL-095 against the Toy cannon.** From reading both declarations and section 5 of [EL-095's spec](../../docs/planning/elements/EL-095-toy-revolver.md); nothing was run.

| Row of EL-095 | Property of the Toy cannon | Covered? |
| --- | --- | --- |
| A1 one paid shot of a seated ball | One release action paid from its store, at most 12 m/s | The action yes; the ball no: its chamber takes 0.6 to 0.84 m, and a Tennis ball is 0.5 m |
| A2 empty chamber gives no ball | The same release action refuses an empty chamber | Yes |
| A3 no charge, no shot | The store starts empty and fills only from Power in | Yes |
| A4, A4b six shots from its own magazine, then no more | No magazine: it fires for as long as Power in is supplied | **No** |
| A5 a second ball fires second | The same chamber | Yes |
| A6 an early signal is not kept | The same release action; its text says so | Yes |
| A7 too large a ball does not go in | The same width check, at 0.84 m in place of 0.55 m | The rule yes, the size no |
| A8 a blocked mouth keeps the charge | The same release action | Yes |
| A9 to A11 settings, Reset and save, wrong cords | The general rules for every part | Yes |
| A12 a ball that is still moving fast is not taken | The chamber's limit of 1 m/s | Yes |

A player meets two differences: it needs no cord and gives a fixed number of shots, and it fires the small balls that the Toy cannon refuses. The earlier word "duplicate" was wrong. A Duplicate closure would have to drop rows A4 and A4b, which is the owner's choice.

## The elements, and what a player should do and see

These steps are for the live playtest. A Run lasts 30 seconds. Every part's icon must show in the parts list.

### The three cams

1. Place one, a Battery and an Electric motor. Connect Battery to motor with Power, and the motor's turning socket to the cam's Turning in with Belt. Run. The lobe turns and the table rises and falls: once a turn for the Single-lobe cam, twice for the Double-lobe cam. On the Rise-hold-fall cam it stays up for almost a third of each turn.
2. Look at lobe and table at one moment: the gold mark on the lobe's tip is uppermost when the table is highest.
3. Put a Tennis ball or a Bowling ball on the table. It rides up and down and stays aboard.
4. Set the motor to its fastest. The ball hops and the table jumps off the lobe but stays between its guides.
5. Place the three side by side and look from the front, from behind and from both sides. The lobe's outline, the gold on the base (one knob, two knobs or a bar at each end) and the table's colour tell them apart.

### Docking lift

1. Place it with a Ball on its tray and two Batteries. With Power, connect one to Power in and the other to Up. Run. The tray rises, its lamp cyan, and the Ball rolls out over the plate at the top.
2. Switch the second Battery off on the way. Tray and Ball stay where they are.
3. Move the second cord to Down. The tray goes down. A ball under it stops it there, lamp ochre.
4. Connect Power when up to a gate. It opens only when the tray is at the top.
5. Set the speed to its greatest, 1.2 m/s, and put a Cannonball or two Bowling balls on the tray. It lifts them.

**Limit:** one ball up to 70 cm across, or two small ones.

### Rack drive

1. Place it with a Bowling ball just above its pad, and a Conveyor. Connect Turning out to the Conveyor's Turning in with Belt. Run. The bar sinks 60 cm, the gear makes about half a turn and the Conveyor moves its load to the right.
2. Use a Tennis ball in place of the Bowling ball. Nothing moves.

## Doubts settled

| Doubt | Result on the production engine |
| --- | --- |
| A table that follows a turning lobe by contact alone, inside one part | Works up to about 15 rad/s for one lobe, 11 for two and 8 for the hold; a ball on the table hops from 12, 9.4 and 6.5 rad/s, which the parts' texts tell |
| A load let out at the end of a stroke without a release | Works by a sloping floor and a plate |
| A transmission from a sliding to a turning coordinate | Works in both directions, in series with a belt |

## Code Map

- `elements/EccentricCam`, `TwinCam`, `PausingCam`, `DockingLift` and `RackPinion`: project, declaration, scene, icon and its import file.
- `CuriousContraptions.slnx`: five project lines.
- `CuriousContraptions.tests`: `CamTests`, `DockingLiftTests` and `RackPinionTests`. `VisibleSolidColliderTests`, `PackageRuntimeParityTests` and `CompoundInertiaTests` gain rows; the last now checks every moving body of a part.
- Each element's spec, ledger row, decision block and sprint-status line. `palette-allocation.md` and the two readiness tables name the four new ids.

### Capability probe

Every capability is present. None is missing or narrower, and no consumer outside this list changes.

| Capability | Symbol | Exercised before this batch by |
| --- | --- | --- |
| Slider with a supplied drive to either end and a self-lock | `PrismaticDriveDescriptor` (`MechanicalContractValues.cs`) | `LinearPusherTests`, `DirectionalPrismaticTests` |
| Free hinge turned by a belt | `RevoluteHingeDescriptor` | `ConveyorTests` |
| Contact between two moving bodies of one part | the general contact rule | `CamTests` is the first with a turning lobe under a slider |
| Slider and hinge joined by a ratio | `MechanicalTransmissionDescriptor` | `WoundSpringContractTests`, `WoundSpringControlTests`, `MechanicalKindRouteTests` |
| Endpoint contacts that feed outputs | `SupplyContactDescriptor`, `SignalThresholdDescriptor` | `LinearPusherTests` |
| Colliders whose size and place follow a parameter | `IParameterizedGeometryElement` | the Pipe's `length` in `PackageRuntimeParityTests` |

**Shape and tier:** an Element batch. No engine, abstraction, wire or tool file changes, but shared test code does, so it is engine tier and all six layers run on the first pass.

### Element-free record (the eight questions of `_bmad/custom/element-free-engine-design.md`)

| Question | Answer |
| --- | --- |
| What behaviour is delivered? | The five parts above, each to section 5 of its spec. |
| What is reusable? | Existing primitives only: sliders with and without supplied drives, hinges, a transmission, supply contacts, thresholds, parameter-bound colliders. No new primitive. |
| What is declared? | Each package's bodies, joints, masses, materials, ports, supply and signal graphs, and presentation bindings. |
| How does it execute? | Declaration, compile, wire, worker, device, commit, by the same path as every other part. |
| Who owns changes? | The engine's committed state alone. Run, Reset and save/load use the generic paths. |
| What proves generality? | No file of the engine, worker or wire changed. The isolation and solver-name guards pass. |
| What is deleted? | No legacy exists for these parts. |
| What remains uncertain? | Independent review and live play. |

## Verification

The implementer runs the commands below; results, commits and log paths are in [run log E3](run-logs/spec-element-batch-4.md#e3-verification). A later change to a package, a test or merged engine code calls for the classes that it can affect, not for the whole project again.

- The gate builds with compiler logs, then `tools/TestRound` with the whole `CuriousContraptions.tests` project, which holds the parts' own classes and every guard and registration class, and with `tools/Coverage.Tests`.
- The maintainability gate, `npm run lint:check` and the commit hook.
- The page check in Chrome ([run log E4](run-logs/spec-element-batch-4.md#e4-page-check)).

## Terminal receipt — 1 January 2027

- **Published:** commit `8159c01bf90489beb17e160ef42c5a0f0baff3fc`, Pages run 53059256255 success, build mark 639343596893230289 on the live page in every scene.
- **Live playtest: PASS**, 1 January 2027, in Chrome through Playwright with a player's controls only, in the angled view. No crash and no page or console error. Every whole Run ended by itself at about 30 s, and Back to building restored the bench.

| Played | Result | Seen on the live page |
| --- | --- | --- |
| Parts list | PASS | All five are listed with their icons; no ferry |
| Each part from the list | PASS | Placed, moved, turned, removed, and every step undone; the lift's three settings changed and undone |
| Rack drive | PASS | A Bowling ball or a Basketball sinks the bar and it stays down until Reset. With the Bowling ball the belt turns a Conveyor. A Tennis ball moves nothing. A belt from a Motor, a rope and power are refused |
| Three cams by belt | PASS | At 1.8, 1.35 and 0.9 turns a second a Tennis ball rides up and down and stays aboard; at the named 1.5 and 1 a Bowling ball on the Double-lobe cam and a Basketball on the Hold cam do too. At the Motor's fastest, Tennis balls hop on the Double-lobe and Hold cams |
| Single-lobe cam against a Tipsy platform | PASS | Tips it; it stays tipped |
| Docking lift at 1.2 m/s | PASS | Lifts a Tennis ball and a Cannonball, and each rolls out over the plate. One Battery for Power in and Up is enough |
| Docking lift held and lowered | PASS | Stays where it is when Up is switched off, and comes down on Down |
| Docking lift and two Motors on one Battery | PASS | A Tennis ball is delivered; a Cannonball stays at the bottom, as the text warns |
| All five in one machine | PASS | Three Runs, and again after Save, Load and a reload |
| Older machine of 13 parts | PASS | A whole Run, and again after Save, reload and Load |
| Balloon, and a Fan on five balls | PASS | The Balloon rises; the Fan drives the balls together |

**Real time:** 30.0 to 30.3 s for 30 s of game, at 59 or 60 drawn frames a second. The Balloon and Fan, which are older parts, took 30.2 s.

**Findings, for the words.** None fails the batch.

- The cams' texts speak of turns a second, and the Motor's setting is "Speed (0 to 20 rad/s)". A player has to convert 2, 1.5 and 1 turns to about 12.6, 9.4 and 6.3.
- A belt from a Motor to a Rack drive, with nothing else on the bench that fits, gets "Nothing on the bench fits here yet." while the Rack drive stays brightly lit. With a Conveyor there the page gives the reason: "Both of these give, or both take. One has to do the other."
- A lift with only Power in or only Up joined stands still, and nothing says why during the Run.
- After Load the big machine was drawn about 13 pixels lower than before. The parts stood in the same places.

**Not tested:** the lift's Power when up and Power when down, a ball under the tray, two balls on the tray, the listed size limits, and a ball on the Single-lobe cam at exactly 2 turns a second or at the Motor's fastest.

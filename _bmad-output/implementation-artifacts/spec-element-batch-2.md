---
title: 'Element batch 2: Generator, Boxing glove, Flipper, Mouse motor, Trap door and Reload shuttle'
type: 'feature'
created: '2026-12-24'
status: 'done'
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
warnings: []
deferred: []
---

<intent-contract>

## Intent

**Problem:** Six catalogue parts have every engine feature they need but no package.

**Approach:** Deliver each as declaration data, art and bindings on the unchanged engine, with its own spec, tests and commit. The batch shares one run of the tests Proportionate testing requires, one review and one publication (owner, 24 December 2026).

## Boundaries & Constraints

**Always:** no engine change and no element branch; visible means solid; approved palette; tests on the real production Run; one current path.

**Never:** an engine patch to make a part fit (the part is dropped instead); hash assertions, skipped tests, mutation runs or browser tests.

**Acceptance:** section 5 of each element's spec. The rows are Q1–Q9 (Generator), G1–G10 (Boxing glove), F1–F11 (Flipper), M1–M8 (Mouse motor), D1–D9 (Trap door) and A1–A10 with A1b to A1e and A4b (Reload shuttle).

**Completion (owner, 24 December 2026):** a part is complete only when a player can play it on the live GitHub Pages site with ordinary controls. At publication its state is "published, live playtest pending".

</intent-contract>

## State

- All six are built. None was dropped.
- Merged with main at `634e90b7`. The last code commit is `db6c94a5`; its checks and their totals are in [run log E9](run-logs/spec-element-batch-2.md#e9-closing-repair-of-the-reload-shuttle).
- The testing owed is the element-batch row of **Proportionate testing**: the hook, the parts' own classes and the guard and registration classes. No shared engine code changed, so no full round is owed.
- Played on a local web build with the page's own tools: each part alone, and one machine that uses all six. That does not stand in for the live playtest.
- Published on main at `91c5f330`; the live playtest passed on 31 December 2026 (receipt below). Three catalogue-wide test classes failed there; their repair is in [run log E10](run-logs/spec-element-batch-2.md#e10-three-catalogue-wide-tests-after-publication), published as `b44e0774` and played live too (E11). Browser qualification is pending post-catalogue.

| Element | Package id | Commit | Shape, strength or sockets reworked | Review repair | Tests |
| --- | --- | --- | --- | --- | --- |
| [EL-233 Generator](../../docs/planning/elements/EL-233-generator.md) | `dynamo` | `dc4d5b6d` | | | `GeneratorTests` |
| [EL-237 Boxing glove](../../docs/planning/elements/EL-237-boxing-glove.md) | `boxing_glove` | `162295b1` | `205084d0` | `8a1a1cea` | `BoxingGloveTests` |
| [EL-222 Flipper](../../docs/planning/elements/EL-222-pinball-flipper.md) | `flipper` | `8b79d0ce` | `69a949d1` | `8508e43b` | `FlipperTests` |
| [EL-234 Mouse motor](../../docs/planning/elements/EL-234-mouse-motor.md) | `mouse_motor` | `4dcd6e76` | `182eb815` | `239b73ac` | `MouseMotorTests` |
| [EL-238 Trap door](../../docs/planning/elements/EL-238-selective-trap-door.md) | `trap_door` | `cc355723` | | `97dfebb9` | `TrapDoorTests` |
| [EL-217 Reload shuttle](../../docs/planning/elements/EL-217-reload-shuttle.md) | `reload_shuttle` | `4defd983` | `9f6a5263`, `cf3adaf2` | `66fca41d`, `cbf357c5`, `db6c94a5` | `ReloadShuttleTests` |

`dfb1ade0` names the `Id` and `ScenePath` arguments in five declarations, because the coverage reader finds a package by those names. The five element commits before it fail `Coverage.Tests` on their own.

## Terminal receipt — 31 December 2026

- **Published:** commit `91c5f33067260cb054fb7c1f5d4be3ad2c604c87`, Pages run 52862512077 success, build mark 639342716814340648 on the live page.
- **Live playtest: PASS**, 31 December 2026, in Chrome through Playwright with a player's controls only. No crash and no page or console error. Every whole Run ended by itself at about 30 s, and Back to building restored the bench.

| Played | Result | Seen on the live page |
| --- | --- | --- |
| Generator | PASS | Turned by a belt it opens a gate; without the belt the gate stays shut. Its Most power setting was not read back after Load |
| Boxing glove | PASS | Punches the ball, harder at 8 m/s; without power, no punch |
| Flipper | PASS | Throws the ball lying on it and returns; without power it stays still; after Load it throws again at 8 rad/s |
| Mouse motor | PASS | A knock wakes it and its belt carries a ball off; with a high trigger speed or no stamina it stays still |
| Trap door | PASS | A Basketball crosses and a Bowling ball drops through; with Counterweight 12 the Bowling ball crosses |
| Reload shuttle | PASS | Feeds three Cannonballs one at a time, falling in or settled, at the defaults and at 160 N with 2 m/s |
| All six in one machine; six with older parts | PASS | Both work as built and again after Save, reload and Load |
| One lesson; the machine of the last playtest | PASS | First principles is solved; the old machine loads and runs twice |

**Not tested:** the listed limits except the Flipper's sockets.

### For PLAY-NEXT

What hindered the player, worst first. The first two are old gaps of the page, not of this batch.

1. **No part's description is shown.** The list shows a name and an icon; a placed part's panel shows its name, settings and connections. Suggested: show the declared description when the pointer rests on a row and in the panel of a chosen part. The Flipper's, for example: "Power at both sockets throws the bat up and holds it there. When either loses its power, a spring brings the bat back. A faster strike needs a stronger Battery."
2. **A connection does not say which socket it took.** A click near a socket takes that socket without asking. Both wires of a Flipper went into one socket that way, and nothing said why it never struck.

   | Where | A player sees | Suggested |
   | --- | --- | --- |
   | Status line | "Connected: Battery to Flipper." | "Connected: Battery to Flipper, Strike." |
   | Status line, connection taken off | "Disconnected: Battery from Flipper." | "Disconnected: Battery from Flipper, Strike." |
   | The Flipper's panel | "Remove power from Battery", twice | "Remove power from Battery (Strike)" and "Remove power from Battery (Power in)" |

   By their declarations these parts can be mistaken in the same way, because they have several sockets of one kind:

   | Part | Sockets of one kind |
   | --- | --- |
   | Both gate, Not both gate, Neither gate, Either gate, Exactly one gate | Power taken: First, Second, Power in |
   | Linear pusher | Power taken: Power in, Push out, Pull back. Power given: Power when in, Power when out |
   | Reload shuttle | Power taken: Power in, Send, Launcher back. Power given: Pocket home, Pocket out |
   | Latch | Signal taken: Set, Reset |
   | Impact lever | Rope: First rope, Second rope |

3. **Labels cover each other on the Reload shuttle.** "Reload shuttle: Send" hides the lower half of "Reload shuttle: Power in" while the player chooses a socket. The words are right; the labels need places that do not overlap.
4. **An empty bench suggests odd pairs.** Each pair can be joined, but the power, signal and belt pairs do nothing useful alone. Suggested: name a source and something it visibly works.

   | Tool | A player sees | Suggested |
   | --- | --- | --- |
   | Power | "Nothing here can be joined by a power wire yet. Put down Pinball bumper and Reload shuttle first." | "… Put down Battery and Electric motor first." |
   | Signal | "Nothing here can be joined by a signal wire yet. Put down Domino and Wound spring first." | "… Put down Impact switch and Boxing glove first." |
   | Belt | "Nothing here can be joined by a belt yet. Put down Conveyor belt and Reverse gear first." | "… Put down Electric motor and Conveyor belt first." |

5. **White parts stand out poorly on the cream bench:** the rails of the Trap door and the Reload shuttle. No words are involved; they need a darker edge or shadow.
6. **A ball beside a Flipper takes the click meant for the Flipper.** A player sees "This part has nothing to connect." Suggested: name the part that was clicked, "Basketball has nothing to connect."

**From playing all 60 parts live**, 31 December 2026, on `41eac175` (build mark 639342903722811586), in the angled view with mouse and keyboard. No part is missing or dead. What hindered the player, worst first. Pictures are in the reserved lane's `.tools/play/out/`, which is not in git.

7. **The Toy cannon says nothing about a ball that does not fit.**
   - Steps: join a Battery to a Repeating clock (2 s) and a Toy cannon, and the clock to the cannon with Signal. Pull a ball into the barrel. Run.
   - A player sees the clock tick, the cannon charge and the ball lie in the barrel for the whole 30 s, without a word (`cannon-balls.png`).

   | Ball, as placed | Width | Result |
   | --- | --- | --- |
   | Basketball | 0.68 m | Fires |
   | Soccer ball, Cannonball | 0.64 m | Fire at the clock's first pulse |
   | Bowling ball | 0.56 m | Never fires |
   | Baseball | 0.52 m | Never fires |
   | Tennis ball | 0.50 m | Never fires |
   | Pool ball | 0.40 m | Never fires |

   Suggested: a sentence at the press on Run, or beside the cannon: "The Tennis ball is too small for the Toy cannon." The description does not give the widths either; add "It fires balls 0.60 to 0.84 m across: Basketball, Soccer ball and Cannonball."
8. **A click lands on another part than the one meant.** It is item 6 again on two more parts. A click on the barrel of a loaded Toy cannon meets the ball: "This part has nothing to connect." (`clicks.png`, left). A click on the middle of a Powered gate meets the pipe when one is lined up with its opening (`pipes-all1/join-refused.png`, after the refusal); a gate standing alone takes the click. Suggested: with a connection tool in hand, pass over parts that this tool cannot join.
9. **Faded buttons take the click.** Choose Power, click a Battery's button as the start, then the middle of a small Linear pusher: the click meets one of its faded buttons and the page says "Both of these give, or both take. One has to do the other." (`signals-all2/pusher-points.png`). Suggested: only buttons that can be chosen take clicks.
10. **The Ball scoop is very hard to make work,** and nothing says what it needs. It worked at the third try, with a ball 0.68 m across at about 5.5 m/s, on the scoop's middle line, over ramps without steps (`scoop-close6.png`). Ramps lined up with Shift stand on a 0.1 m grid; the steps of a few centimetres between them threw the ball over the cup (`scoop-close5.png`). Suggested: describe the ball, the speed and the straight run-up.
11. **Labels of one logic gate cover its neighbours.** Put two gates about 2.4 m apart, choose Power and click one. Its labels and buttons lie over the next gate and the row in front, so the wrong gate is easily joined (`logic-all7/points-neithergate-powerout.png`). It is item 3 again.
12. **A label runs off the right edge of the page.** Put an Exactly one gate near the right end (x 5.4, z −3.2), choose Power and click it: "Exactly one gate: Power o…" is cut off (`logic-all6/point-not-seen.png`). Suggested: turn the label to the other side of its button there.
13. **"Fine rotate" lies below the visible part of the menu.** Only the scroll bar hints at it (`menu3.png`).

**From playing the levels live**, same date, version and view. Start again gave back the opened bench in all 15 levels, and no level can be solved without building. Solving pictures: `won.png`, `won2.png`.

14. **Spring forward: its hint does not solve it.** "Stand the springboard under the ball and tilt it a little towards the basket."
    - Steps: put the Springboard on the bench under the ball, tilt it 5, 10, 15, 20 or 25 degrees towards the basket, Run.
    - A player sees the ball bounce too low and fall short of the basket every time (`s2-1.png`, `s2-3.png`).
    - It is solved with the board 1 m above the bench at 15 degrees, or on the bench at 10 degrees with Stiffness 1200 and Bounce lost 0. Suggested: name one of the two in the hint, or make the plain board strong enough.
15. **The domino effect: its hint does not solve it.** Four dominoes, one metre from middle to middle, counted back from the last.
    - A player sees the ball fall just beside the first domino and rest there (`s3.png`). It is solved with the first domino 0.2 m nearer the ball. Suggested: move the ball, or say that the first domino stands under it.
16. **Three bumper levels hang on the Kick, which their hints do not mention.** The Pinball bumper starts with Kick 8.

    | Level | With Kick 8 | Solved with |
    | --- | --- | --- |
    | A little sidekick | Fails with the bumper at x 5.0 (`s4.png`) | Kick 8 at x 4.9: 0.1 m decides |
    | Bounce into depth | Fails at z 2.7, 2.6 and 2.5 (`s5.png`) | Kick 12 at z 2.7; 10 fails |
    | Build the rebound | Fails at x 5.0, 4.9 and 4.8 | Kick 10 at x 5.0 |

    Build the rebound does not say either that the wall has to be turned a quarter. Suggested: name Kick in the hints, or start these levels with a stronger bumper.
17. **Resizing leaves long numbers.** In Meet in the middle, the red square shortens the pipe; the Length field then shows 2.304699. Suggested: two decimals.

**From the rope playtest**, 31 December 2026, on `09f38c81` (build mark 639343082524005033).

18. **Nothing says how to change a laid rope.**
    - Steps: join a Rope anchor and a Weight with Rope, keep the tool in hand, then click the rope or pull its middle.
    - A player sees "Every rope that fits here is laid." and nothing happens (`after3-edit.png`). The one way is "Remove rope to Rope anchor" in the Weight's panel, then a new rope.
    - Suggested: "To change a rope, choose a part it is tied to."
    - Missing behind it: editing on the rope itself, which the design describes ([How long a strand is](../../docs/design/player-experience.md#length)) and which is not built. The hint goes when that is delivered.

## The elements, and what a player should do and see

These steps are for the live playtest. They follow the machines in each element's native tests, whose files give exact positions; the tests do not cover every step in this order. On a local web build the first machine of each part has been built and run with the mouse; the variations after it have not. A Run lasts 30 seconds. Every part's icon must show in the palette.

### EL-233 Generator

A belt that turns its wheel makes power for other parts. It stores none, and it returns less than it takes.

1. Place a Battery, an Electric motor, a Generator and a Powered gate in a row. With Power, connect Battery to motor and the Generator's Power out to the gate. With Belt, connect the motor's turning socket to the Generator's Turning in. Run.
2. See the Generator's rotor turn, its lamp light and the gate rise.
3. Switch the Battery off during the Run. The rotor runs down, the lamp goes out and the gate shuts.
4. Reset, remove the belt and Run again. The gate stays shut.

**Decision:** the id is `dynamo` because solver code already uses the word `generator`, which the package isolation guard refuses. The player sees "Generator".

### EL-237 Boxing glove

A red padded fist with a thumb and a laced cuff, on a sliding arm from its housing. A signal throws it out and holds it there for the set time; a spring then brings it home. It ignores signals until that time is over.

1. Place a Boxing glove, a Ball on the bench just in front of it, a Battery, and an Impact switch with a ball above it. Connect the Battery to the glove's Power in with Power, and the switch to the glove's Punch with Signal. Run.
2. See the ball hit the switch, the glove punch, the Ball fly off and the glove return. Its lamp and time bar show while the set time runs.
3. Raise Punch speed and the Battery's Most power, and Run again. The Ball leaves faster. (On a default Battery a faster punch pushes less hard, as the description says.)
4. Remove the Battery connection and Run again. Nothing punches.

**Strike:** see [the strike figures](#strike-figures). **Return:** its spring holds it home in every direction, pointed down included (0.000 m out).

### EL-222 Flipper

A tapered bat, from a large round hub to a small round tip, with a band of rubber round its edge. Power at both sockets throws the bat up 50° and holds it. A spring returns it when either goes.

1. Place a Flipper, a Ball above the far end of its bat, and two Batteries. Connect one to Power in and one to Strike, both with Power. Switch the Strike Battery off and Run.
2. Let the Ball settle on the bat, then switch the Strike Battery on. See the lamp light and the Ball thrown up.
3. Switch it off. The bat falls back.
4. Reset, remove the Power in connection and strike again. The bat does not move.

**Limit:** upside down, the bat hangs 10° from its rest.

### Strike figures

Measured on the production Run, each ball at rest and hit once, with a default Battery and default Settings, then with a 480 W Battery at the highest speed.

| Part | Speed at contact | Tennis ball | Basketball | Bowling ball |
| --- | --- | --- | --- | --- |
| Boxing glove | face 4.00 m/s | 3.86 m/s, 5.7 m off after 2 s | 3.17 m/s, 4.28 m | 1.42 m/s, 2.29 m |
| Boxing glove, strongest | face 7.51 m/s | 7.32 m/s | 5.11 m/s | 3.05 m/s |
| Flipper, ball on the bat | tip 3.24 m/s | 3.00 m/s, thrown 0.84 m up | 2.99 m/s, 0.86 m up | 2.32 m/s, 0.41 m up |
| Flipper, bat lying flat on the bench | tip 3.24 m/s | 4.26 m off after 2 s | 3.73 m | 2.87 m |
| Flipper, strongest, ball on the bat | tip 8.64 m/s | 3.36 m up | 2.45 m up | 0.89 m up |

### EL-234 Mouse motor

An open running wheel with rungs on a stand, a mouse inside it and a belt wheel on its axle. A knock on the red roof runs the wheel for a set time, from the mouse's own finite stamina. It has no power socket.

1. Place a Mouse motor, a Bowling ball above its red roof and a Conveyor belt with a Ball on it. With Belt, connect the mouse's Turning out to the conveyor. Run.
2. See the wheel stand still until the ball lands, then turn for 3 seconds with its lamp gold while the belt carries the Ball. Then it runs down.
3. Raise Speed to trigger and Run again. The same drop does nothing.
4. Set Stamina to 20 J with a heavy load on the belt. The mouse tires, its marks go dark and a second knock does nothing.

### EL-238 Trap door

Light balls roll across. A heavy ball tips the door and drops through, and two counterweights shut it again. The entry is the end with the weights.

1. Place a Trap door, tilted about 3° down away from its weights, and a Ball on the sill at the weights' end. Run. The Ball rolls across.
2. Replace the Ball with a Bowling ball and Run. The door tips, the ball drops through and the door shuts.
3. Raise the Counterweight, and see the gold bar on the front weight grow. A ball that used to drop now crosses.

**Decision:** the weights hang on arms outside the rails. The drafted weight under the sill could turn only about 9°.
**Limit:** placed upside down, the door hangs open, as its description tells the player.

### EL-217 Reload shuttle

A sliding pocket takes one waiting ball at a time to an outlet. It waits while its launcher has not returned or a ball is still at the outlet.

1. Place a Reload shuttle, two Balls above its collar, and two Batteries. With Power, connect the first to Power in and Launcher back, and the second to Send. Run.
2. See the pocket carry the first Ball to the hole while the shutter holds the second, return, and then carry the second.
3. Reset, put a Wall across the outlet and Run. The first Ball stays on the coral pad with its lamp lit, and the pocket waits at home with the second.
4. Remove the wall, switch the Send Battery off and Run. No ball is fed.

**Decisions:** the walls and shutter stand 0.43 m high, and the collar comes down to them on three sides, so that the pocket passes under the waiting ball however the queue leans. The five sockets stand apart: Power in, Send and Launcher back along the front edge, Pocket home on the collar and Pocket out on the outlet's rail. The pad keeps its reading for 0.6 s after a ball leaves, which stops a rocking ball from restarting the stroke. A ball counts as aboard while it lies on the deck, so another that falls down the open hole changes nothing; a memory keeps one that a cut leaves tipped over the hole's edge. "Not occupied" is an exclusive-or with the live supply, since a supply logic node needs two inputs.
**Limits:** it needs to stand upright, within about 10°, as its description tells the player. It takes balls 0.62 to 0.78 m across, the owner's range: Basketball, Soccer ball and Cannonball, all of them fed at every setting. Force runs from 160 to 240 N, 180 N as placed, because a settled queue of three heavy balls held the pocket at less. For that it takes most of a Battery, and its description asks for one of its own. The collar holds two or three balls; a further one rolls off or stops on the rim. A Bowling ball (0.56 m) is too small: a leaning queue of them can wedge the pocket at any force, and the description says that it can.

### One machine with all six

Positions are the parts' middles in metres (x, y, z), with every other part standing on the bench.

1. Mouse motor (−6.5, −2.5) under a Bowling ball at height 1.6, and a Generator (−4.5, −2.5), joined with Belt.
2. Reload shuttle at (−1.5, 3, −2.5) with a Cannonball above its collar, at height 4.3. Connect the Generator's Power out to Power in, Send and Launcher back.
3. Trap door at (2.3, 1.6, −2.5), a Wall turned side-on at (3.05, 2.86, −2.5) to stop the ball on the door, and an Impact switch below at (2.5, −2.5).
4. Battery (−6, 3), connected to a Boxing glove (−3, 2.5), a Flipper (3, 2.5) and the switch. Connect the switch's Signal out to Punch and its Power out to Strike. A Ball stands at (−1, 2.5), and another above the bat at (3.8, 0.5, 2.5).
5. Run. The mouse turns the Generator, which powers the shuttle; the shuttle feeds its ball to the door; the door tips; the ball lands on the switch after 4 to 5 seconds; the glove punches one Ball away and the Flipper throws the other.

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
| What remains uncertain? | Independent review and live play. |

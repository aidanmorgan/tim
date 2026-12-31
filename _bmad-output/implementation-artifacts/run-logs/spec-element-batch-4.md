# Run log: element batch 4

Append-only. Contract: [spec-element-batch-4.md](../spec-element-batch-4.md). Entries are cited by anchor; nobody reads this file in full.

## E1 Measured behaviour

Native runs of the production engine, on main `e018a413` with this branch.

- **Cams, lift.** Single-lobe 0.150 m once a turn, Double-lobe 0.120 m twice, Rise-hold-fall 0.122 m once, in both directions of turning.
- **Cams, following.** At 1 rad/s the table is at most 0.7 mm off the drawn outline. At 12, 6 and 6 rad/s it is 0.000, 0.000 and 0.001 m off; at 20 rad/s 0.063, 0.131 and 0.130 m. A Motor's default is 6 rad/s, so a cam that is joined to it directly follows its lobe. The texts name the limits as turns a second.
- **Rise-hold-fall.** At the top for 0.31 of a turn, and the same at twice the speed; the Single-lobe cam for 0.11.
- **Cams, load.** A Tennis ball and a Bowling ball stay aboard for ten seconds on a Motor at its default.
- **Docking lift.** A Basketball rolls out at 0.500, 2.000 and 6.000 m after 2.2, 3.6 and 7.6 s. At 20 N a Bowling ball stays at 0.000 m and the empty tray reaches 2.000 m; at 100 N the Bowling ball reaches 2.000 m. A Wall across the way stops the tray at 0.737 m.
- **Docking ferry.** A Basketball leaves the deck at 1.500 m after 1.8 s at 2.5 m/s, and at 5.993 m after 2.3 s at 4 m/s. Two balls handed over by a lift in a row stay aboard, with a Tennis ball or a Pool ball behind a Tennis ball.
- **Rack drive.** A Bowling ball sinks the bar 0.600 m; gear and Conveyor roller turn 3.000 rad each. A Pool ball sinks it 0.017 m and a Tennis ball 0.011 m. A Basketball that also has to turn a cam with a Bowling ball on it sinks 0.032 m.
- **On end.** Cams follow their lobes upright and on every side, and do not upside down (now in their texts and in row C11). Lift and ferry run their whole stroke on three ends.
- **Too large a ball** (probes, not kept as tests). The lift let a ball of 0.8 m out at the top and kept one of 0.9 m. The ferry took 0.7 to 1.2 m across. The cams carried 0.7 to 1.2 m set down in the middle. The Rack drive took 1.0 m; at 1.2 m the ball would have started inside it.

## E2 Changes the tests forced

- **Names.** The ids `cam_single`, `cam_double` and `cam_dwell` broke the guard on element names in solver code, which uses those words. See the contract's decision.
- **Rise-hold-fall cam.** Its declared inertia left out a product term; `CompoundInertiaTests` found it.
- **Docking lift, base.** Two lifts in a row lost a Pool ball: the base reached 0.2 m past the tray on the open side, so a neighbour's tray could not come nearer than 0.26 m to the plate, and the ball fell between them. The base now ends with the tray.
- **Docking lift, drawing.** Plate and posts were drawn as tall as their height squared, because a bound scale multiplies the scale that the scene gives the node. The scene's scale is 1 now, in the ferry's rails too. The drawn-and-solid check found it.
- **Docking lift, sleeves.** They stood out past the plate and would have caught a neighbour; they are level with it now.
- **Docking ferry.** Two balls in a row and balls that start at the front were thrown over the lip or left behind. Slope 8 degrees, lip 0.30 m, near dock 0.42 m, push 25 N, distance 1.5 to 6 m and speed 2.5 to 4 m/s hold every start and size that was tried. A fast ball of 70 cm leaves up to 0.12 m before the deck stands, so that row allows 0.2 m, the radius of the smallest ball: no gap is left that a ball falls into.
- **Rack drive.** The teeth are 4 cm high in place of 3.5 cm, on the grid that `CompoundInertiaTests` samples. The gear's friction went from 1.4 to 1.8 N·m, because a Pool ball crept down 0.27 m.
- **First runs.** The Single-lobe cam's own tests were first run when its package was already there, so they were not seen to fail without it. The other parts' tests were.
- **Docking ferry, hand-over.** In the page a ball stayed on a lift's plate, because the ferry's dock had been set by eye a little above it. The ferry's text says to set the dock lower, and F9 runs with it 1 and 7 cm lower.
- **Texts.** The whole project found them too long for the page (`TheWordsLeaveTheControlsInSight`, `AGreyRowSaysWhyAndWhatItsPartDoes`, `EveryRowSaysWhatItsPartDoes`). All six were shortened. The ranges of the settings are no longer in them, nor that a tray at its least force lifts only itself, nor that both or neither signal leaves tray and deck where they are.

## E3 Verification

1 January 2027. Logs are in `.tools/eb4/`, which is not committed.

| Check | On | Result | Log |
| --- | --- | --- | --- |
| Whole `CuriousContraptions.tests` | `f2b45393` | 11,870 passed, 5 failed, 0 skipped of 11,875; the five are three tests of the texts' length (E2) | `whole.log` |
| Page and word classes with the new texts | the tree of `100aa41d` | 1,266 passed, 0 failed, 0 skipped | `g10.log` |
| The parts' classes, those of the capabilities they use, page, words, registration and static gates (18 classes) | `a5dbfd0d`, with main `ba91b74b` | 1,874 passed, 0 failed, 0 skipped | `merged.log` |
| `BundleElements.Tests`, `Coverage.Tests`, `E2eRunner.Tests`, `WorkerAotGuard.Tests`, whole | `a5dbfd0d` | 436, 140, 527 and 28 passed, 0 failed, 0 skipped | `reg-*.log` |
| Gate builds, maintainability, lint, whitespace | `a5dbfd0d` | clean | `gates.log` |
| Maintainability and lint | `abaf8907`, with main `40dc36df` | clean | `small.log` |

The whole project was not run again. After it this branch changed only the six texts, and the classes that read them passed. Main's solver for large contact groups has a full round of its own on main, and the 18 classes ran the two together. `40dc36df` holds only tools.

## E4 Page check

1 January 2027. A local web build in headless Chrome, with mouse and keyboard only, in the 3D view. No page fault and no console error in any recipe.

- **Each part**, on the build of `eea73234`: placed from the list, turned, run, reset, saved, loaded after a new start of the page, and run again to the end of its 30 s. Pictures from four sides, and beside Weight tray, Reload shuttle and Screw slide. A cam's lobe stands up when its table is highest, twice a turn for the Double-lobe cam. The Rack drive's bar does not move under a Tennis ball.
- **All six in one machine**, on the builds of `eea73234`, `f2b45393` and `a5dbfd0d`: a Docking lift hands a Tennis ball to a Docking ferry, which takes it across when a Battery is switched on at 8 s; two Motors turn a Single-lobe and a Double-lobe cam with balls aboard; a Bowling ball on the Rack drive turns a Hold cam through a belt. The same after Back to building and after Save, a new start of the page and Load.
- **The six texts in the panel**, on the build of `a5dbfd0d`: whole, with Move, Turn and Remove below them.
- **Slips of the page script, not of the game:** three input buttons that stand close together, a Battery in front of a lift's buttons, a click that hit the ball on the tray, and a second belt on one Motor, which the game refuses.

## E5 First reviews

1 January 2027. Both reviews read `7837b2a5`; the repair is `0fe73f3f`, merged with main `7230a43d` in `d84dc389`. E1 and E2 describe the parts as they were before it.

| Finding | Repair |
| --- | --- |
| R5: a bar without resistance, or one that never moves, passes | The bar must sink its stroke, and the ball may gain at most 34.7 J a metre: 30 J is right, 38 J is a bar without resistance |
| C6: a cam that never turned passes | A Motor of 0.45 N·m; the test reads angle and lift for each cam, and each rises with 1.8 N·m. The specs say that the Double-lobe cam does not start |
| Cam texts name too low a speed | A ball hops from 12, 9.5 and 6.5 to 7 rad/s (one lobe, two, hold); the table itself jumps from about 15.5, 11.5 and 8. The texts say 2, 1.5 and 1 turns a second |
| C7: not the heaviest ball | The Cannonball |
| Ferry stopped on the way loses its ball and jams | A gate hinged to the deck. The rails hold it up, it folds down where they end, and they lift it on the way back. The floor now slopes to the gate; 1.2 m/s² in place of 6; speed 0.5 to 3 m/s in place of 2.5 to 4. Twelve rows stop the deck by a power cut, by Forward taken away, by Return added and by turning back |
| Lift at 2 m/s cannot raise a Cannonball or two Bowling balls | The greatest speed is 1.2 m/s; a row for each load |
| Lamps named but not read | `Machine.Lamp` reads the drawn colour; blocked, moving and standing in both parts |
| Lift: ball pushed off, gates at the docks, ball under the tray | Three new tests with real balls |
| Page log with a 404 | Not the game: the lane's own Debug web build emptied the folder that the page was being served from. A copy is served since |

**Found by the repair.** A Wall that only the gate touched did not turn the ferry's lamp ochre, because a drive feels only what pushes on its own body; the gate now tips back by 5° onto the deck. `PackageRuntimeParityTests` took every hinge to stand on the base; it now reads the hinge's own support.

**Checks on `d84dc389`.** Gate builds, the one code check, maintainability and whitespace clean. The parts' classes with the whole registration check: 2,910 passed, 1 failed, 0 skipped (`repaired.log`; `CuriousContraptions.tests` 2,418 and 1, `BundleElements.Tests` 276, `Coverage.Tests` 92, `WorkerAotGuard.Tests` 28, `E2eRunner.Tests` 96). The one failure, `PalettePlacementTests.ALegThatHangsLooseStaysSoWhenItsRopeChanges`, is an error that Godot's C# bridge printed during the test ("Handle is not initialized", `SwapGCHandleForType`), and no check of the test itself. The same error is known since Story 11.4a and in deferred work, and that test holds none of these parts. The class then ran again, whole: 1,059 passed, 0 failed, 0 skipped (`palette.log`).

**Page**, on a build of the tree of `0fe73f3f` with the ferry's earlier icon, headless Chrome, no fault and no console error: the ferry out, home and saved; switched off on a way of 6 m, where it kept its Basketball for five seconds, then on again, and it delivered it; the lift up, held, down, and at 1.2 m/s after a load; all six in one machine, and again after Save, a new start of the page and Load; the six texts, whole. The new icon was not looked at in the page.

**Second repair, the ferry only (1 January 2027).** A ball that waited on the far dock held the lowered gate, and the deck stood 8 mm from it for ever. The rails pushed only 4 cm below the hinge, where a Cannonball on the gate's tip needs about 470 N, and the motor had 30 N. The rails now push 10 cm below it (200 N) and the motor has 400 N.

| Check | Result |
| --- | --- |
| `DockingFerryTests` with a Wall 1.2 to 2.1 m past the deck's middle in steps of 0.1 m, three large balls, three speeds, two balls (90 scenes), and one ball with the Wall 0.1 to 0.6 m behind the dock (18 scenes) | the deck came home with its gate up in every one; class 144 passed, 0 failed, 0 skipped (`ferry4.log`). The committed row F12 keeps 45 of them |
| Eleven classes that the ferry or the cams' comment can affect, before the merge of main `2808879a` | 755 passed, 0 failed, 0 skipped (`ferry5.log`) |
| Page, Release build of this tree, headless Chrome | the ferry out, home and saved; a Bowling ball kept on the gate by another one and a Wall: the deck came home from under it, its gate up. No fault, no console error (`play6.log`, `play7.log`) |

**Known and kept.** Where the ball is lifted off the dock it may roll back between the rails, and lies there until Reset. The part's text says to keep balls off the rails.

## E6 The ferry leaves

1 January 2027. The third review read `c6a796f7`. Finding B1: with 400 N × speed the ferry asked for so much power that a Docking lift on the same Battery no longer raised a Bowling ball (2 of 2 scenes failed, at 1.5 and 3 m/s). No fixed rating served both:

| Rating of the ferry | Lift with a heavy ball, shared Battery | Gate under a ball, ferry alone | Gate under a ball, lift on the same Battery |
| --- | --- | --- | --- |
| 50 W | Bowling ball raised | 1 of 45 stuck | 6 of 45 stuck |
| 70 W | all raised | 45 of 45 home | 1 of 45 stuck |
| 80 W | all raised | 90 of 90 home | 6 of 90 stuck, all Cannonball |
| 88 W | Cannonball not raised | 90 of 90 home | 5 of 90 stuck, all Cannonball |

So the ferry left the batch. Branch `ferry-later` (`17a58a95`) keeps it at 80 W with its tests (189 passed, 0 failed, 0 skipped); the cause is in deferred work, `held-drive-on-a-shared-battery`. `PackageRuntimeParityTests` again takes every hinge to stand on the base, because only the ferry had another one. E1 to E5 describe the batch with the ferry.

| Check without the ferry | Result |
| --- | --- |
| Gate builds with new compiler logs, the one code check with its unused-code part, maintainability, whitespace | clean |
| The parts' classes, the registration check and every other class that walks the catalogue | 3,510 passed, 4 failed, 0 skipped (`removed.log`): the lift's text with a new sentence of two parts was too long for the page |
| The sentence made shorter; `PalettePlacementTests` (all four of those cases), `PlayerWordsTests`, `DockingLiftTests`, `PackageRuntimeParityTests` and `CSharpStaticGateTests` | 1,439 passed, 0 failed, 0 skipped (`words.log`). The other classes read no part's text of this length and were not repeated |
| Page, Release build, headless Chrome | the parts list has the five parts and no ferry; the lift raised a Tennis ball and let it out over the plate while a Bowling ball on the Rack drive turned the Hold cam; the same after Save, a new start of the page and Load. No fault, no console error (`play8.log`) |

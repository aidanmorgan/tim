---
id: SPEC-play-connect-1a
title: 'A sound phone page with plain names (PLAY-CONNECT-1a)'
type: 'feature'
created: '2026-12-25'
status: 'draft'
baseline_revision: 'none yet: main after the placement lane is published, with phone-play merged'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/docs/design/visual-and-ux-design.md'
---

# A sound phone page with plain names

## Why

The owner plays on an Android phone. Phone-play makes the page fit a phone, but its two reviews left findings, and it contradicts the placement lane in ten places. The buttons that connect parts also show identifiers, such as "Connect ActivationOut". This slice merges phone-play, repairs it, and gives every socket a plain name. The player still connects with the present buttons; they now read "Connect Power in". [PLAY-CONNECT-1b](spec-play-connect-1b.md) replaces them on top of this page.

## Capabilities

- **CAP-1, a sound phone page.** *Success:* A20 to A30.
- **CAP-2, tools that a thumb reaches.** *Success:* A14.
- **CAP-3, plain names and words.** *Success:* A18, A19.

The row numbers are shared with 1b, so that each row has one number for both slices.

## Decisions

**Merge.** Phone-play is merged into this slice and is not published on its own. The ten contradictions below are settled in the merge commit.

**Tools.** Move, Turn, Settings, Remove, each with its picture and word. A part that can be resized has Resize as a fifth. The words are 12 units high. On a drawer page they are one row directly above Run; on a wide page they stand in the parts panel where they stand today.

**Rings stay.** A selected part shows its rings, as today, and Turn is the pressed tool. That changes in 1b, together with the points.

**The buttons that connect.** On a wide page they stay where they are. On a drawer page Settings opens the panel that holds them, with the part's settings, Disconnect and Cut rope. Selecting a part with sockets on a drawer page says "Settings: connect or adjust this part." on the status line, so that the way to them is not hidden.

**One open panel on a drawer page.** Parts, Settings, Goal and menu exclude each other. Choosing a part closes whichever is open; the bulb brings Goal back.

**A tap never drags.** One function decides what a press on the page takes, for mouse and finger, for press, drag and tap. It answers with one value of a closed enum, in the order panel, handle, part, bench. A tap may select or deselect; it never begins a drag (blind H1). 1b adds the point to it.

## Plain names

`PortId` values stay as they are: saves, lessons and tests use them. Only `SocketPresentation.Label` changes. All 32 delivered parts with sockets change.

| Parts (packages) | Declared id: new name |
| :--- | :--- |
| Battery | `Supply`: Power out |
| Electric motor | `PowerIn`: Power in; `Drive`: Turning out |
| Conveyor belt, Reverse gear | `DriveIn`: Turning in; `Drive`: Turning out |
| Clutch | `DriveIn`: Turning in; `Drive`: Turning out; `PowerIn`: Power in |
| Windmill | `Drive`: Turning out |
| Wound spring | `DriveIn`: Turning in; `ActivationIn`: Let go |
| Fan | `ActivationIn`: Start; `PowerIn`: Power in; `DriveIn`: Turning in |
| Toy cannon | `ActivationIn`: Fire; `PowerIn`: Power in |
| Pinball bumper, Powered gate | `PowerIn`: Power in |
| Signal lamp | `ActivationIn`: Signal in |
| Ball detector, Domino | `ActivationOut`: Signal out |
| Delay | `ActivationIn`: Start; `ActivationOut`: Signal out |
| Repeating clock | `PowerIn`: Power in; `ActivationOut`: Signal out |
| Impact switch, Pressure plate | `PowerIn`: Power in; `ActivationOut`: Signal out; `Supply`: Power out |
| Counter | `ActivationIn`: Count; `ActivationOut`: Signal out; `PowerIn`: Power in; `Supply`: Power out |
| Hold timer | `ActivationIn`: Start; `PowerIn`: Power in; `Supply`: Power out |
| Set/Reset latch | `SetIn`: Set; `ResetIn`: Reset; `PowerIn`: Power in; `ActivationOut`: Signal out; `Supply`: Power out |
| Both, Either, Exactly one, Neither, Not both gate (`BothGate`, `ElectricalOr`, `ElectricalXor`, `ElectricalNor`, `ElectricalNand`) | `FirstIn`: First; `SecondIn`: Second; `PowerIn`: Power in; `Supply`: Power out |
| Linear pusher | `PowerIn`: Power in; `ExtendIn`: Push out; `RetractIn`: Pull back; `ExtendedOut`: Power when out; `RetractedOut`: Power when in |
| Weight, Balloon, Rope anchor, Pulley | `Tie`: Rope |
| Impact lever | `TieA`: First rope; `TieB`: Second rope |

"Left" and "right" are not used: the view turns, and the part can be turned.

Not published yet; whichever lands second carries the names:

| Branch | Parts and names |
| :--- | :--- |
| `elements-batch-1` | Weight tray: Power in, Signal out, Power out |
| `elements-batch-2` | Boxing glove: Power in, `ActivationIn` Punch. Dynamo: Turning in, Power out. Flipper: Power in, "Strike" stays. Mouse motor: Turning out. Reload shuttle: Power in, "Advance" becomes Go, "Launcher returned" becomes Launcher is back, "Home" becomes Power when home, "Delivered" becomes Power when delivered |

## Words

| Where | Now | New |
| :--- | :--- | :--- |
| `WorkshopConnections.cs`, prompts for the four kinds | "Click a part with an ActivationIn socket.", "... a PowerIn socket.", "... a DriveIn socket.", "Click another Tie socket. Rope length is measured when connected." | "Choose a part that takes a signal.", "Choose a part that takes power.", "Choose a part that can be turned.", "Choose the part for the other end." |
| the same file | "Choose another part with a matching input socket."; "These parts have no matching sockets. Choose another part."; "Connect the selected sockets." | "Choose another part."; "These parts do not fit together. Choose another part."; "Choose what to connect." |
| `Workshop.cs` | "Choose a part, then click the workbench."; "Click to place." | "Choose a part, then a place on the bench."; "Choose a place on the bench." |
| `WorkshopGuidance.cs` | "Choose a part, or click a placed part to adjust it." | "Choose a part, or a placed part to adjust it." |
| `WorkshopPuzzle.cs`, the default task | "Place parts and connect activation sockets. ..." | "Place parts and connect them. ..." |
| Configuration | "Configure"; "Apply parameters"; "Enter valid parameter values."; "Parameters updated." | "Settings"; "Use these settings"; "This number is outside the range shown."; "Settings changed." |

The same words are used for mouse and finger. Phone-play adds "Escape cancels." only where a keyboard is in use; that stays.

**Lesson texts**, words only, no numbers:

| Lesson | Now | New |
| :--- | :--- | :--- |
| `power_trip` hint | "Select the switch, choose Connect, then click the lamp. The cable shows where the power will go." | "Select the switch, choose Connect Signal out, then choose the lamp. The wire shows where the signal will go." |
| `battery_motor` hint | "Place a battery, select it and choose Connect. Click the motor, then Run." | "Place a battery, select it and choose Connect Power out. Choose the motor, then Run." |
| `third_dimension` hint | "... Right-drag to inspect." | "... Turn the view to look from the side." |
| `bumper_depth` hint, task and status | "Orbit with Q/E ...", "Use Q/E to orbit." | "Turn the view ..." |
| `delayed_signal` status | "Place the Delay and connect its activation sockets." | "Place the Delay. Connect the switch to it, and it to the lamp." |

All other lesson texts are read once for "click", identifiers and names of keys. 1b replaces "choose Connect ..." in the first two.

## Placement and phone-play: where they contradict each other

Read at placement `872efd88` with its uncommitted changes and phone-play `957eee66`; a trial merge conflicts in `ui/Workshop.cs`, `ui/WorkshopGuidance.cs`, `ui/RotationGizmo.cs`, `WireEnumMirrorTests.Roles.cs` and the visual design. **Placement still changes. Before the merge this table is read again at placement's published SHA, and that SHA is written here.**

| # | Placement | Phone-play | Decision |
| :- | :--- | :--- | :--- |
| 1 | The opening camera looks at the bench's middle and moves it aside, clear of the parts panel | Keeps the older camera, without a shift | Placement's camera; the shift only where a panel stands. One rule for a narrow window, not both |
| 2 | A part stands on the first surface under the pointer | Its design text and the lift of a finger still use a plane 3 m up | Placement's rule everywhere, also where a finger lifts. The old text goes |
| 3 | The preview stays at the last place of the pointer; a dragged part moves after 0.3 m; a press reaches 65 units | The finger carries the preview; a movement counts after 10 units; the reach is 24 to 65 units | A press becomes a drag after 10 units (phone); from then on placement's 0.3 m rule decides whether the part leaves its surface. The reach is phone-play's. On a phone 10 units can be more than 0.3 m, so the scenario of the 0.3 m rule runs on the wide page |
| 4 | `RotationGizmo.Begin` takes the part's lowest height | It is split into `HandleAt` and `Covers` | Both: the finger rule asks `HandleAt`, `Begin` keeps the height |
| 5 | The canvas is scaled a second time, and the refusal text corrected for it | One layout rule | Phone-play's; both of placement's corrections go |
| 6 | A press during an unfinished edit answers "The last change is still being checked. Click again in a moment." | Presses take another path without this answer | The one press function has it, for every device, with "Choose again in a moment." |
| 7 | "SOLVED!" beside the level picker at every size | Above the Run row where the page is too narrow | Phone-play's |
| 8 | The depth is a spin box and goes back to 0 on every level | A row with − and + | The row, with the return to 0 |
| 9 | Everything opens angled (its commit B, still to come) | Says that a lesson opens in the front view | Angled. "Wait for it" is checked by name |
| 10 | Changes numbers and views in `content/puzzles.json` | Must change words there | This slice changes words only, after commit B |

Phone-play's help says that a selected part shows rings. That is still true in this slice; 1b changes it.

## What goes

- **From phone-play:** `_picker` as an `OptionButton` with its `ItemSelected` handler; the engine's popups for Atmosphere, the depth list and the parameter choices; the separate turning code of the right button, Q/E and the View buttons.
- **From placement:** its size correction for the refusal text, and `ResizeInterface` with the second scaling of the canvas.
- **Words:** every text in the "Now" columns above. No setting brings them back.

## Tests that change

| File | What changes |
| :--- | :--- |
| `PalettePlacementTests` | Finds the buttons by their words: `ImpactContactConnectionChoicesPreserveDomainCancelAndOneUndo` and the five gate choosers look for the new names. The behaviour asked for stays |
| `SupplyControlPortRouteTests.EveryConnectionDomainValidatesAndTalksAsToday`, `ReverseTransmissionArtTests.NativeSceneAppliesWheelPosesConveyorWitnessAndEvaluatedLinkArtwork` | the prompts |
| `WorkshopIntegrationStartupTests` (in `WorkshopIntegrationHarnessTests.cs`) | status texts and button words |
| Browser suites and `workshop-driver.ts` | They press fixed places in the parts panel; the driver finds the moved tools. Deferred until the browser phase: they must compile, they are not run |

The playtest lane's own scripts press the old buttons. That lane must hear of this slice before it is published.

## Acceptance

Native scenarios on the real page scene and the real engine unless a row says Chrome. Sizes are layout units.

**Tools and words**
- **A14** On a drawer page the tools are one row directly above Run, each at least 40 high, with words; on a wide page they stand in the panel. No tool covers another control. On a drawer page Settings opens the connecting buttons, and battery to motor is connected through them by touch.
- **A18** Every declared name has at most three words, equals no socket id or role name, and is unique in its part. A button reads "Connect" and the name.
- **A19 (first part)** No button, prompt, status line, help or lesson text on the page contains a declared id, "socket" or "click". Not covered here: the engine's texts for a refused connection, which 1b rewords.

**Phone-play's findings**
- **A20 (informed H1)** Tapping the lesson already shown only closes the list; the machine and Undo remain.
- **A21 (blind H1)** A tap that ends on a part, ring or handle, then a swipe over empty bench: the view turns and nothing moves.
- **A22 (informed H3, M1)** The level, Atmosphere, depth list and parameter choices are one kind of list, where a swipe scrolls and only a tap chooses. A swipe that starts on the Difficulty slider changes nothing.
- **A23 (informed M2)** The size of every visible control is measured in the scene, on a phone and on a tablet: at least 40 units.
- **A24 (blind M1 to M3)** A press on the bench closes the drawer for a mouse too. One panel is open at a time. A long hint scrolls and covers neither Run nor the tools, down to 740 × 360.
- **A25 (blind lows)** With every panel open in turn, nothing leaves the page or covers Run or "SOLVED!" at 320 × 568, 568 × 320, 360 × 740, 412 × 915 and 915 × 412. The drawer closes at Run. Turning the phone with a finger down does not turn the view.
- **A26 (layout rule)** The page's scale has no jump: between 600 and 900 px of height, two windows that differ by one pixel differ by at most 1 % in the size of a button. 1366 × 650 and 1536 × 700 keep the standing parts list.
- **A27 (informed L1, L2, L4)** One turning function; the narrow page's wider view is named in the design; headings are 12 units.
- **A28 (pictures)** The level picker is as high as the drawer button. The status line has a ground of the panel's colour and room for two lines.
- **A29 (placement)** The ten decisions in the table above, each with the scenario of the lane that had it; number 3's 0.3 m scenario on the wide page. The first lesson without a standing panel has the bench in the middle of the page.

**In Chrome, on the live site, with human controls only**
- **A30 (touch only, 412 × 915 and 915 × 412)** What phone-play could not prove: the ninth lesson is reached sideways; the phone is turned with the drawer open; a second finger lands while a part is carried; − and + after a touch; the centred play sign; a cancelled touch puts nothing down. One lesson that needs a connection is solved in each orientation, and one at 1440 × 900 with a mouse.

A browser with touch is not a phone, and the run log says so.

## Constraints

- **Generality (E1, E7):** no part is named in page code. A18 runs over every delivered part.
- **Execution:** the main thread only. No worker message, solver, save or bundle schema change. Package data changes in the names only.
- **Forward-only (E5):** one tool row, one layout rule, one press function, one kind of list.
- **Maintainability (E9):** the tool row and the press function each have their own file; the press function is pure. `Workshop.cs` and `WorkshopGuidance.cs` do not grow.
- **Prerequisite:** placement with its commit B is published. PLAY-CONNECT-0 is not needed: nothing here asks what fits.
- **Commits:** the merge with the decisions of the table (A29); the repairs (A20 to A28); tools, names and words (A14, A18, A19). One candidate for review.
- **Tests, in proportion:** the page classes, the bundle and package tests and the guards, chosen by class name and not by file name. One full round, because the merge joins two lanes that both changed shared page code. Then Chrome.
- **Not in this slice:** points, drawing, and hiding the rings (1b).
- **Planning gate:** not yet approved.

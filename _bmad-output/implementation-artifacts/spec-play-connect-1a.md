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

**Tools.** Move, Turn, Settings, Remove, each with its picture and word. A part that can be resized has Resize as a fifth. The words are 12 units high. On a drawer page they are one row directly above Run. On a page lower than 500 units they and Run form one row, because above Run they would hide parts of the lessons (measured for 1b). That row starts at least 8 units from the left edge, and its tools narrow from 60 to no less than 44 units, in which "Settings" fits at 12 units. Where five tools of 44 units and Run do not fit beside each other (a page narrower than 444 units), the tools stay above Run. Run always stands where five tools leave it, so that it does not move under a finger when a part is selected. An open panel ends 8 units above the tools and covers none of them. `ToolRow` holds these rules and is tested at every page of A25; on a wide page they stand in the parts panel where they stand today.

**Rings stay.** A selected part shows its rings, as today, and Turn is the pressed tool. That changes in 1b, together with the points.

**Which tools show when.**

| Tool | Selected part | Phase |
| :--- | :--- | :--- |
| Move, Turn, Resize, Remove | not locked | Build |
| Settings | locked or not. In Build: it has settings or sockets. In Run: it has a setting that can be changed while the machine runs, or a rope to cut | Build and Run |
| Cancel | any, in place of the row, while a connection is being made or a part is being placed | Build |

Today the whole row hides for a locked part (`WorkshopGuidance.cs:358`), and lessons such as "Wait for it", "The domino effect", "Wind, then release" and "Saved for later" connect locked parts. A locked part keeps its settings: the Settings button shows also when settings are all it has, and in Build the values can be read and not changed; its connecting buttons work.

**The buttons that connect, on a wide page,** stay where they are.

**On a drawer page:**
1. Settings opens the panel. It holds the part's settings, "Connect ...", Disconnect, and in Run the run controls and Cut rope. Selecting a part that shows Settings says "Settings: connect or adjust this part." on the status line (in Run "Settings: change this part while it runs."), so that the way there is not hidden.
2. Pressing a Connect button closes the panel, so that the bench can be seen, and shows Cancel in the tool row. The status line says what to choose.
3. A tap on a target, locked or not, opens the panel with that part's choices ("... to ..."), also when there is only one.
4. A choice connects and closes the panel. If nothing fits, the panel stays closed, the status line says so, and another part can be tapped.
5. Cancel, or a tap on empty bench, ends the connecting and changes nothing.

**A button says what it does.** `SocketButton` writes no text today when its socket has a picture, so a finger cannot learn the names on the five gates, the latch and the pusher. The button shows the picture and the words. The tooltip goes, because a finger never sees it.

**Names of settings.** `ParameterDescriptor` has only a `Key`, so the page shows "interval_seconds" and, in Run, "Set speed". The smallest typed field is one more: `string Label`, second in the record, required, without a default. It is the same kind of field that a socket has (`SocketPresentation.Label`). The package validator refuses a blank one, one with an underscore, one longer than three words, and two equal ones in one part. The bundle carries it; saves, the wire and lessons keep using the key. The unit comes from `ParameterUnit` as today; `InverseSecond` is written "per s", and `None` writes nothing. In Build a setting reads "Time between pulses (0.1 to 12 s)", in Run "Speed: 8 rad/s" with a button "Set".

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

### Settings

`Label` for each declared key. A key that means the same in several parts has the same name.

| Parts | Key: name |
| :--- | :--- |
| Balloon, Tennis ball | `mass`: Mass; `bounce`: Bounce; `radius`: Radius; `buoyancy`: Lift; `drag`: Air drag |
| Receiver | `capture_margin`: Catch margin; `capture_speed_limit`: Fastest catch; `capture_dwell`: Time to catch; `capture_participation`: Catching; `force_support_margin`: Pull margin; `force_maximum_acceleration`: Strongest pull |
| Battery | `capacity`: Capacity; `power_limit`: Most power; `initial_charge`: Charge at start; `enabled`: Supply |
| Pinball bumper | `strength`: Kick |
| Toy cannon | `capacity`: Shot energy; `charge_power`: Charging power |
| Repeating clock | `interval_seconds`: Time between pulses |
| Clutch | `close_seconds`: Time to close |
| Conveyor belt | `length`: Length; `width`: Width; `surface_per_radian`: Belt per turn |
| Counter | `target_count`: Count to |
| Delay | `delay_seconds`: Delay |
| Fan | `supply`: Runs on; `powered`: Switch; `force`: Force; `reach`: Reach; `width`: Width |
| Hold timer | `hold_seconds`: Hold time |
| Impact Lever | `beam_mass`: Beam mass; `initial_angle`: Angle at start |
| Linear pusher | `stroke`: Stroke; `speed`: Speed; `acceleration`: Acceleration; `force`: Force |
| Electric motor | `speed`: Speed; `torque`: Torque |
| Clear pipe, Ramp, Wall | `length`: Length; `width`: Width; `height`: Height; `thickness`: Thickness |
| Pressure plate | `minimum_mass`: Lightest load |
| Springboard | `stiffness`: Stiffness; `damping`: Damping; `initial_compression`: Pressed at start |
| Impact switch | `trigger_threshold`: Speed to trigger |
| Trampoline | `tension`: Tension; `damping_ratio`: Damping |
| Weight | `mass`: Mass |
| Windmill | `radians_per_force`: Speed per force |
| Wound spring | `stiffness`: Stiffness; `stroke`: Stroke; `winding_lead`: Winding per turn |

The option names of a choice are shown today and stay, except the Fan's "Self-contained", "Self-contained: Off" and "Self-contained: On", which become "Its own power", "Off" and "On". The element batches add settings of their own; whichever lands second writes their labels, and the validator refuses a package without them.

## Words

| Where | Now | New |
| :--- | :--- | :--- |
| `WorkshopConnections.cs`, prompts for the four kinds | "Click a part with an ActivationIn socket.", "... a PowerIn socket.", "... a DriveIn socket.", "Click another Tie socket. Rope length is measured when connected." | "Choose a part that takes a signal.", "Choose a part that takes power.", "Choose a part that can be turned.", "Choose the part for the other end." |
| the same file | "Choose another part with a matching input socket."; "These parts have no matching sockets. Choose another part."; "Connect the selected sockets." | "Choose another part."; "These parts do not fit together. Choose another part."; "Choose what to connect." |
| `Workshop.cs` | "Choose a part, then click the workbench."; "Click to place." | "Choose a part, then a place on the bench."; "Choose a place on the bench." |
| `WorkshopGuidance.cs` | "Choose a part, or click a placed part to adjust it." | "Choose a part, or a placed part to adjust it." |
| `WorkshopPuzzle.cs`, the default task | "Place parts and connect activation sockets. ..." | "Place parts and connect them. ..." |
| Configuration | "Configure"; "Apply parameters"; "Enter valid parameter values."; "Parameters updated." | "Settings"; "Use these settings"; "This number is outside the range shown."; "Settings changed." |

**An answer of the simulation.** "Placement rejected: ", "Run rejected: ", "Reset rejected: " and "Rope cut refused: " are followed by the name of an enum value today, and "Cancel outcome: " too. One function over `WorkshopRejection` gives the sentence instead, without a prefix; a test over every value fails when one has no sentence.

| `WorkshopRejection` | Words |
| :--- | :--- |
| `Busy` | "The last change is still being worked on. Choose again in a moment." |
| `WrongPhase` | "That is not possible at this moment. Start, pause or reset the machine first." |
| `WrongRevision`, `StaleGeneration`, `AlreadyCommitted` | "The machine changed in the meantime. Try again." |
| `Cancelled` | "Cancelled. Nothing changed." |
| `UnknownRopeSpan` | "That rope is no longer there." |
| `RopeAlreadyCut` | "This rope is already cut." |
| `RunControlOutOfRange` | "This number is outside the range shown." |
| `UnknownRunControl`, `ForeignRunControl`, `RunControlKindMismatch` | "This cannot be changed while the machine runs. Press Reset first." |
| `InvalidConstruction`, `GpuAdmission` | "This machine cannot be built like that, so nothing changed. Try another place or setting." The refused part is not on the bench, so there is nothing to remove |
| `Capacity` | "This machine is too large for this device. Take some parts away." A Reset can also be refused for this reason, and then no part can be taken away, so the second part of 1a gives a refused Reset words of its own. A run that a slow device stops has words of its own (below), until `play-faults-1` has removed that stop |
| `InvalidRead` | "Something went wrong, and it was logged. Try again, or press Reset." |
| `Transport` | "That did not get through, so nothing changed. Try again." The simulation records no cause when a newer installation took the place of this one, so the words claim none |
| `IdentityExhausted` | "Something went wrong, and it was logged. Reload the page." |
| `None` | for a request that a newer one took over (`Superseded`): "The machine changed in the meantime. Try again." Otherwise no words: asking for them is a defect |

**A simulation that stopped.** The status line then says "The GPU simulation stopped: InvalidRead. Reset to retry." (`MachineWorld.Gpu.cs:278`, with a second text of its own at `Workshop.cs:881`). Both texts go. A stopped machine can only be reset, so its words name Reset alone: "Something went wrong, and it was logged. Press Reset."; for `Capacity` "This device could not keep up with the machine. Press Reset."; for `IdentityExhausted`, which Reset cannot end, "Something went wrong, and it was logged. Reload the page." A stop without a reason (an exception in the page itself) says the first of these; its cause is in the log. A command that ends in `IdentityExhausted` is recorded in the diagnostics, because the words say so.

**A refusal is written last.** After a refused Run or Reset the page first shows the state it goes back to and then the words of the refusal, which stay until something else happens. Today the state is written over them. A slow machine does not write over an answer either: its waiting words are written once, and when it answers, the words that were written in the meantime stay. This holds for a refused edit, Run, Pause and Reset and for "Too late to cancel.".

**An exception.** The player never reads the text or the type of an exception. A defect says "Something went wrong, and it was logged. Try again, or press Reset.", and the whole exception goes to the diagnostics, or to the browser's log where it escaped a handler. A declared refusal keeps the sentence it carries. The screen for a start that failed still shows the exception's text (`Workshop.cs:97-155`); it belongs to the second part.

**A lost worker.** "OPERATION INDETERMINATE" and "RECOVERY BLOCKED" become "DISCONNECTED", with "The machine no longer answers. Reload the page. Changes since your last save are lost." "GPU PENDING" becomes "ONE MOMENT".

**A slow worker.** `Workshop.cs:911-924` still says that a timeout "does not imply rollback", that "the GPU candidate is still pending" and that the "simulation stops if unresolved for 500 ms": technical, and the last is not true once `play-faults-1` is in. That lane replaces the texts, and the merged version must have its plain ones: "STILL WAITING" with "The machine has not answered yet. It goes on when it does. Reset asks it to stop.", and "WAITING" with "Waiting for the machine to answer." No text of the present three may remain, and nothing is published before. A19 reads both states.

**A setting out of its range.** `WorkshopConfiguration.cs:333` still puts the text of an exception before the player. The placement lane changes that very line, so the second part writes "This number is outside the range shown." when placement is on main.

The four sentences for a refused place (`WorkshopBenchPlacement`) lose their "Placement rejected: ": "The part would reach outside the bench there.", and so on. "Placement rejected: " before the name of a reason (`WorkshopGpu.cs:98`) and before a reported exception (`Workshop.cs:677`) goes too, and `WorkshopRejectionWords.Of` gives the words, for `Cancelled` as well. The placement lane changes both lines, so this is done in the second part, when placement is on main.

"Cancel outcome: ..." becomes "Cancelled." or, when the request had already been answered or replaced, "Too late to cancel." It says no more, because the worker gives the same answer whether the request was carried out or refused. What became of the request is said by its own answer. When the session has no number left for the Cancel itself, the request goes on and nothing is logged, so the page says "This can no longer be cancelled. Wait for the answer, or reload the page."

The same words are used for mouse and finger. Phone-play adds "Escape cancels." only where a keyboard is in use; that stays.

**Lesson texts**, words only, no numbers:

| Lesson | Now | New |
| :--- | :--- | :--- |
| `power_trip` hint | "Select the switch, choose Connect, then click the lamp. The cable shows where the power will go." | "Select the switch, choose Connect Signal out, then choose the lamp. The wire shows where the signal will go." |
| `battery_motor` hint | "Place a battery, select it and choose Connect. Click the motor, then Run." | "Place a battery, select it and choose Connect Power out. Choose the motor, then Run." |
| `third_dimension` hint | "... Right-drag to inspect." | "... Turn the view to look from the side." |
| `bumper_depth` hint, task and status | "Orbit with Q/E ...", "Use Q/E to orbit." | "Turn the view ..." |
| `spring_forward` hint and status | "... or add initial compression near the ball for a finite launch."; "Initial compression is optional stored energy ..." | "... or place it near the ball and set Pressed at start."; "Pressed at start is optional stored energy ..." |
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

**The hotfix (branch `parts-swipe-hotfix`: lists that a finger scrolls) and phone-play.** The hotfix comes to main before phone-play. At the merge:
- Every list that scrolls is the hotfix's `SwipeList`, the lessons too. It holds the one rule of a finger on a list ([visual design](../../docs/design/visual-and-ux-design.md#dynamic-part-discovery-and-catalog-palette)): the press waits until the finger has strayed or lifted, and then scrolls, moves a slider or taps. Phone-play's `LetSwipesThrough` and the dead zone of its lists go: they change the controls one by one, and a swipe that begins on a choice opens it and stops the menu.
- `SwipeList.TapReach` is 24 units, which is 7 CSS pixels on the hotfix's page upright. On phone-play's page a unit is 1.2 CSS pixels, so there it would be 29. The merge sets it to phone-play's 10 units (12 CSS pixels) with its tests, so that a short swipe scrolls. `FingerTapReach` stays for the bench only.
- `SwipeList` makes the list; `WorkshopLayout.cs` places it. The menu's list keeps phone-play's field `_optionsScroll`.
- `SmallWindowTests.cs` is on both sides. Phone-play's helpers stay; the hotfix's tests of the menu, of a choice and of a finger that leaves the list are kept, and its swipe test over all parts replaces phone-play's shorter one.
- A tap on a list that still glides only stops it; the hotfix tests that.

<a id="play-numbers"></a>
## Next, before 1b: `PLAY-NUMBERS`, numbers by touch (proposal)

**Why.** On today's page the arrows of the depth field are about 4 CSS pixels wide on an upright phone (seen in the picture of the Chrome run of `58154830`). No finger can aim at that. The number cannot be typed either, because the page starts without the on-screen keyboard (`experimentalVK` is false in `workshop-bootstrap.ts` and `export_presets.cfg`). So a phone cannot set the depth in the menu at all. Phone-play's row with − and + (decision 8) gives buttons, but holding one does not repeat, and typing stays closed.

**The form.** One row for every number: the depth, a part's settings, and what can be set during Run. `NumberRow` stays the one place that builds it.
- − and + stand on both sides of the number. Each is at least 44 × 44 units on a page with a drawer, which is 53 CSS pixels, and the number between them at least 72 wide.
- A tap is one step. A finger or a mouse that rests on − or + for 0.4 s steps on, ten times a second, until it lifts. A swipe that begins there scrolls. A cancelled touch, a closed panel, a rebuilt list or a starting Run ends it. The depth runs from −4 to 4 in steps of 0.1, so a hold crosses all of it in 8 seconds.
- Each step of a hold shows at once. The machine is changed once, at the end of the hold, so that one Undo takes it back.
- − and + become a control of their own kind, which steps while it is held. `SwipeList` asks for that kind instead of the engine's number field, which is then used nowhere, and the timer code for it goes.
- A tap on the number opens the phone's own keyboard for numbers. The setting `experimentalVK` is switched on for this.

**To be tried first, in a small page and then on the owner's phone:** whether the keyboard has a minus and a point, whether the page keeps its size and the field stays in sight while the keyboard is open, and whether closing it takes the number. If one of these fails, the page gets a small panel of its own with the digits, minus, point, delete and OK, and `experimentalVK` stays off. One of the two is built, not both.

**Acceptance**
- By touch at 412 × 915 and 915 × 412: the depth goes from 0 to −4 by one hold and back to 0.5 by hold and taps, a part's setting is changed by hold, and one Undo takes each back.
- The size of every − and + is measured in the scene at the page sizes of A25.
- The five ends of a hold, and a swipe that begins on +, behave as above.
- In Chrome and on the owner's phone: −1.5 is typed and taken.

## What goes

- **From phone-play:** `_picker` as an `OptionButton` with its `ItemSelected` handler; the engine's popups for Atmosphere, the depth list and the parameter choices; the separate turning code of the right button, Q/E and the View buttons.
- **From placement:** its size correction for the refusal text, and `ResizeInterface` with the second scaling of the canvas.
- **Words:** every text in the "Now" columns above. No setting brings them back.

## Tests that change

| File | What changes |
| :--- | :--- |
| `PalettePlacementTests` | Finds the buttons by their words: `ImpactContactConnectionChoicesPreserveDomainCancelAndOneUndo` and the five gate choosers look for the new names. The behaviour asked for stays |
| `SupplyControlPortRouteTests.EveryConnectionDomainValidatesAndTalksAsToday`, `ReverseTransmissionArtTests.NativeSceneAppliesWheelPosesConveyorWitnessAndEvaluatedLinkArtwork` | the prompts |
| `PalettePlacementTests` (3229, 3230) and `PackageRuntimeParityTests` (670, 671) | the Fan's old option names |
| `PalettePlacementTests`, a stopped simulation (3455, 3456, 4777, 4794, 4829, 4836) and a refused machine (3454) | the sentences of the table |
| Tests that build a `ParameterDescriptor`. In `CuriousContraptions.tests`: `CapabilityInstanceSensorGuideTests`, `ClutchGeneralityTests`, `ComposableSignalNodesTests`, `ComposableSupplyRoutingTests`, `ComposedPhysicalSignalTests`, `ContactObservationTests`, `DrivenSurfaceBindingTests`, `EnergyStoreContractTests`, `ExactCapabilityControlsTests`, `MechanicalKindRouteTests`, `PalettePlacementTests`, `ParameterizedBodyIntegrationTests`, `PresentationRouteTests`, `SensorVolumeTests`, `ShaftSupplyTests`, `SignalNodeRowTests`, `SignalRouteTests`, `SupplyDemandTests`, `WeightTests`, `WoundSpringContractTests`, `WoundSpringControlTests`. In `tools/BundleElements.Tests`: `Fixtures`, `BundleValidatorTests`, `InventoryMassTests`, `MechanicalProductAdmissionTests`, `ParameterizedMassTests` | each gives a label; `BundleValidatorTests` gets the four refusals of a bad label |
| `BenchPointsTests` | `2a3cea76` deleted `TheWorkGrowsWithTheNumberOfSocketsAndNotFaster`, and nothing else covered it. `TheWorkStaysSmallWithManySocketsAndPoints` takes its place. It counts the places that are looked at, for the points and for the list |
| `WorkshopIntegrationStartupTests` (in `WorkshopIntegrationHarnessTests.cs`) | status texts and button words |
| Browser suites and `workshop-driver.ts` | They press fixed places in the parts panel; the driver finds the moved tools. Deferred until the browser phase: they must compile, they are not run |

The playtest lane's own scripts press the old buttons. That lane must hear of this slice before it is published.

## Acceptance

Native scenarios on the real page scene and the real engine unless a row says Chrome. Sizes are layout units.

**Tools and words**
- **A14** On a drawer page the tools are one row directly above Run, or beside it on a page lower than 500 units and at least 444 wide, each at least 40 high and 44 wide, with words; on a wide page they stand in the panel. Nothing leaves the page and no tool, panel or other control covers another, with an open panel too, at every page of A25 and at 740 × 360. Run stands still while the tools come and go. The table "Which tools show when" holds for an unlocked and a locked part with sockets, a locked part with settings and nothing to connect (Settings shows, each value can be read and none changed), a locked part with nothing to set or connect, in Build and in Run. On a drawer page, all by touch, following the five steps above with the panel's state checked at each one:
  - battery to motor; and from a **locked** Impact switch to a Delay and from the Delay to a **locked** lamp;
  - to a Set/Reset latch, where Set and Reset are both offered and Reset is chosen;
  - Cancel after step 2, and again after step 3: the machine is equal to itself, and the tool row is back;
  - a target where nothing fits, then one that fits;
  - in Run: a rope is cut, and a motor's speed is changed and read back from the running machine.
- **A18** Every declared name of a socket and of a setting has at most three words, is not its own id or key and is never written like one (`PowerIn`, `delay_seconds`), and is unique among the sockets or the settings of its part. The **visible text** of the buttons is read, not the declaration: for every delivered part with sockets, the five gates, the latch and the pusher included, "Connect" and the name; and with that part as the target "<name> to <name>". The picture is there too where the socket has one.
- **A19 (first part)** No button, prompt, setting, status line, help or lesson text on the page contains a declared id or key, the name of an enum value, "socket" or "click"; every setting of every delivered part is opened in Build, and every run control in Run. Each value of `WorkshopRejection` but `None` has its sentence. The faulted state is read too, for a stop that Reset ends and for `IdentityExhausted`: the status line holds the sentence, no name of an enum value and no "GPU". So are the two states of a slow worker, a refused Run, Pause and Reset, and a Run and a Reset that end in an exception. Not covered here: the engine's texts for a refused connection, which 1b rewords.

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
- **A30 (touch only, 412 × 915 and 915 × 412)** What phone-play could not prove: the ninth lesson is reached sideways; the phone is turned with the drawer open; a second finger lands while a part is carried; − and + after a touch; the centred play sign; a cancelled touch puts nothing down. "Wait for it", whose switch and lamp are locked, is solved by touch in each orientation, and one lesson with a connection at 1440 × 900 with a mouse.

A browser with touch is not a phone, and the run log says so.

## Constraints

- **Generality (E1, E7):** no part is named in page code. A18 runs over every delivered part.
- **Execution:** the main thread only. No worker message, solver or save change. The bundle gains one field, `Label` of a setting; package data changes in the names only.
- **Forward-only (E5):** one tool row, one layout rule, one press function, one kind of list.
- **Maintainability (E9):** the tool row and the press function each have their own file; the press function is pure. `Workshop.cs` and `WorkshopGuidance.cs` do not grow.
- **Prerequisite:** placement with its commit B is published. PLAY-CONNECT-0 is not needed: nothing here asks what fits.
- **Commits:** the merge with the decisions of the table (A29); the repairs (A20 to A28); tools, names and words (A14, A18, A19). One candidate for review. No commit is published without the others: "Pressed at start" and the other names are declared before the page reads `Label`, and until then it shows the keys.
- **Tests, in proportion:** the page classes, the bundle and package tests and the guards, chosen by class name and not by file name. One full round, because the merge joins two lanes that both changed shared page code and the bundle gains a field. Then Chrome.
- **Not in this slice:** points, drawing, and hiding the rings (1b); numbers that can be held and typed (`PLAY-NUMBERS`, below).
- **Planning gate:** approved on 25 December 2026 by the informed reviewer at `5ffbae89`.

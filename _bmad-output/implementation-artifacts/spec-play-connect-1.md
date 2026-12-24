---
id: SPEC-play-connect-1
title: 'Points and drawing: a player connects parts on the bench (PLAY-CONNECT-1)'
type: 'feature'
created: '2026-12-25'
status: 'draft'
baseline_revision: 'none yet: main after PLAY-CONNECT-0, element batch 1 and the placement lane are published, with phone-play merged'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/docs/design/visual-and-ux-design.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-play-connect-0.md'
---

# Points and drawing

## Why

The owner: "connecting ropes and power etc. is quite difficult and non obvious at all, the UX really needs some work." Today the player looks at the bench and connects in a panel, through buttons such as "Connect ActivationOut" and "Supply to PowerIn". The bench never shows what fits. This slice moves connecting onto the bench, on a phone as well as with a mouse, and deletes the panel steps.

The binding rules are [Player Experience](../../docs/design/player-experience.md) 1, 2, 5 and "Nothing names a part". They are not repeated here. This contract says how they are met, what goes, and how it is proven.

## Capabilities

- **CAP-1, points.** *Intent:* a selected part shows where it can be connected. *Success:* A1 to A5.
- **CAP-2, drawing.** *Intent:* two taps or one drag connect, from either end, with everything that fits lit. *Success:* A6 to A13.
- **CAP-3, tools that a thumb reaches.** *Intent:* Move, Turn, Settings and Remove have words and stand above Run on a small page; rings and arrows come only when asked for. *Success:* A14 to A17.
- **CAP-4, plain names.** *Intent:* no identifier is on the page. *Success:* A18, A19.
- **CAP-5, a sound phone page.** *Intent:* phone-play's open findings are repaired, because points stand on its layout and gestures. *Success:* A20 to A30.

## Decisions

**Where a point stands (H4).** Its distance from the part's middle on the screen, in the direction of its socket, is the larger of these two: the part's drawn outline plus 20 layout units, or 48 units. 48 is twice the 24 units within which a press takes a point, so 24 units around the middle always belong to the part, also for a ball-sized part at the default zoom of an upright phone. Points closer than 48 units to each other move apart along the outline. A point that would lie under a panel or off the page moves along the outline to the nearest free place. The thin line always leads to the true socket.

**One lit mark for points that overlap (M7).** It applies only while a strand is in hand, and only to lit points of one part whose middles would be closer than 48 units before they move apart. The mark has the kind's shape and stands where the nearest of them would. Letting go there is letting go on the part (rule 2.6): one that fits connects, more than one spread out with their names, and stay spread while this strand is in hand.

**One owner of a press.** One pure function answers "what lies under this press" with one value of a closed enum, in the order of rule 5: panel, point, handle, part, bench. Mouse and finger use it, for press, drag and tap. The values for strands come with PLAY-CONNECT-2. A tap may select, deselect, take or connect a point; it never begins a drag (phone-play blind H1).

**Fingers.** `BenchFingers` gets one more value for "a strand is in hand by a drag". While it holds, a second finger lands and no lift connects; the strand stays in hand and the two fingers move the view. After a point was tapped, one finger moves the view.

**What fits.** `ConnectionAdmission` is the only judge. When a strand is taken in hand the page prepares it once and takes `Offers` in portions: at most 8 ms in one frame, the rest in the next frames. A press on a part whose offers have not come yet asks `Drop`, so a slow page never gives a wrong answer and never has to wait. If the machine changes while a strand is in hand, the offers start again.

**Which end a refusal shows.** When both ends of a rope are taken, the engine names the end with the lower part identity, which need not be the one under the finger. The page therefore shows a refusal at the part under the finger, never at the end that the engine names. A taken end under the finger is the one spoken of; the sentences come with PLAY-CONNECT-3.

**The kinds' table.** One table over `WorkshopConnectionDomain` holds the word, the mark and the colour of each kind. It replaces `ConnectionViews`. Finished strands take their colour from it at once, so that power is not coral in the hand and navy on the bench. Their patterns, edges and selection stay in PLAY-CONNECT-2.

**Tools.** Move, Turn, Settings, Remove, each with its picture and word. A part that can be resized has Resize as a fifth. The words are 12 units high. On a drawer page they are one row directly above Run; on a wide page they stand in the parts panel where they stand today. Settings opens the part's settings; until PLAY-CONNECT-2 the "Disconnect" and "Cut rope" buttons stand there too.

**Rings and arrows.** A selected part shows points and no handles. Move shows arrows, Turn shows rings, and pressing the tool again, `Escape`, or selecting another part brings the points back.

**One open panel on a drawer page.** Parts, settings, Goal and menu exclude each other. Choosing a part or taking a point closes whichever is open; the bulb brings Goal back.

**Pictures of single sockets.** Seven packages carry 22 small pictures for the old buttons (`socket_*.svg`). A name now stands beside every point and the mark shows the kind, so nothing reads the pictures any more. `SocketPresentation.GlyphPath`, the pictures and their checks are deleted. The pictures printed on the parts themselves stay.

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

## What goes

- **Page code:** `ChooseConnectionTarget`, `SocketButton`, `_linkSource`, the `ConnectionViews` table with `ConnectionPrompt`, and the "Connect ..." and "... to ..." buttons of `ConnectionChoices`. `DisconnectLabel` moves to the kinds' table until PLAY-CONNECT-2 deletes it.
- **Prompts:** "Click a part with an ActivationIn socket.", "... a PowerIn socket.", "... a DriveIn socket.", "Click another Tie socket. Rope length is measured when connected.", each with "Escape cancels." and phone-play's "Choose ..." forms; "Choose another part with a matching input socket."; "These parts have no matching sockets. Choose another part."; "Connect the selected sockets."; "Activation connected.", "Supply connected.", "Shaft connected." and their opposites. The new words name parts and points: "Connected: Battery to Electric motor."
- **Handles on selection**, and the help "drag rings to rotate parts".
- **Lesson texts** (texts only, no numbers): "Select the switch, choose Connect, then click the lamp. The cable shows where the power will go." (it also calls a signal power); "Place a battery, select it and choose Connect. Click the motor, then Run."; "Right-drag to inspect."; "connect its activation sockets". Hints that only say what to connect stay. All other lesson texts are read once for "click", "Connect" as a button, and names of keys.
- **Socket pictures** as decided above.
- **From phone-play:** `_picker` as an `OptionButton` with its `ItemSelected` handler; the engine's popups for Atmosphere, the depth list and the parameter choices; the separate turning code of the right button, Q/E and the View buttons.
- **From placement:** its size correction for the refusal text, and `ResizeInterface` with the second scaling of the canvas.

## Tests that look for the old buttons

| File | What changes |
| :--- | :--- |
| `PalettePlacementTests`, by the button's text | `ImpactContactConnectionChoicesPreserveDomainCancelAndOneUndo`, and the five gate choosers: `BothGateChooserRequiresAnExplicitSocketAndCancelDoesNotEdit`, `EitherGateChooserAdmitsAnOrLoopAndRefusesAMixedOne`, `ExactlyOneGateChooserRefusesALoopThroughTheGateAndAdmitsAnOrLoopBeside`, `NeitherGateChooserRefusesALoopClosingWireOnTheStatusLine`, `NotBothGateChooserRefusesALoopClosingWireOnTheStatusLine`. The behaviour stays: explicit choice, cancel changes nothing, one Undo, a loop is refused. They press points on the bench |
| `PalettePlacementTests`, by the panel or the rings | the helper `Choices`, and every test that takes handles without choosing a tool first: the tests over `RotationGizmo`, `DragSelectedGizmo`, `ActiveSelectedPreview`, `RunPreviewGesture` and `IdlePointerGesture` |
| `SupplyControlPortRouteTests` | `EveryConnectionDomainValidatesAndTalksAsToday` (prompts, colours, widths), `UndefinedValuesAreRefusedAtEverySite` (`ConnectionViewOf`, `ConnectionPrompt`), `EveryClosedValueHasExactlyOneRoute` |
| `ReverseTransmissionArtTests` | `NativeSceneAppliesWheelPosesConveyorWitnessAndEvaluatedLinkArtwork` asserts one prompt and one "Disconnect" label |
| `WorkshopIntegrationHarnessTests.cs` | `RopePresenterUsesCommittedKnotsAndCutStateAndRetainsNodesUntilTeardown` finds "Cut rope": stays until PLAY-CONNECT-2, but the button now stands under Settings. The class `WorkshopIntegrationStartupTests` in the same file wires parts and reads the status line |
| `StateLatchTests`, `PartRegistryTests`, and in `tools/BundleElements.Tests` `BundleValidatorTests`, `ExportedCatalogueFileTests`, `MechanicalProductAdmissionTests` | the cases about a socket's picture go with `GlyphPath`; the cases about a blank name stay |
| Browser suites `cat-017`, `cat-020`, `cat-037`, `cat-051`, `cat-051-own-supply`, `cat-052`, `cat-052-lamp`, `cat-052-two-plates`, `pkg-3`, `capacity-9r5b`, `cat-014`, `cat-023a`, and `workshop-driver.ts` | they press fixed places of the old rows, or correct for the rows' height. The driver gets one `connect` step made of two taps, and the suites use it. These suites are deferred until the browser phase: they must compile, they are not run |

The playtest lane's own scripts press the old buttons too. That lane must hear of this slice before it is published.

## Placement and phone-play: where they contradict each other

Read at placement `872efd88` with its uncommitted changes and phone-play `957eee66`; a trial merge conflicts in `ui/Workshop.cs`, `ui/WorkshopGuidance.cs`, `ui/RotationGizmo.cs`, `WireEnumMirrorTests.Roles.cs` and the visual design.

| # | Placement | Phone-play | Decision |
| :- | :--- | :--- | :--- |
| 1 | The opening camera looks at the bench's middle and moves it aside, clear of the parts panel | Keeps the older camera, without a shift | Placement's camera; the shift only where a panel stands. One rule for a narrow window, not both |
| 2 | A part stands on the first surface under the pointer | Its design text and the lift of a finger still use a plane 3 m up | Placement's rule everywhere, also where a finger lifts. The old text goes |
| 3 | The preview stays at the last place of the pointer; a dragged part moves after 0.3 m; a press reaches 65 units | The finger carries the preview; a movement counts after 10 units; the reach is 24 to 65 units | A press becomes a drag after 10 units (phone); from then on placement's 0.3 m rule decides whether the part leaves its surface. The reach is phone-play's |
| 4 | `RotationGizmo.Begin` takes the part's lowest height | It is split into `HandleAt` and `Covers` | Both: the finger rule asks `HandleAt`, `Begin` keeps the height |
| 5 | The canvas is scaled a second time, and the refusal text corrected for it | One layout rule | Phone-play's; both of placement's corrections go |
| 6 | A press during an unfinished edit answers "The last change is still being checked. Click again in a moment." | Presses take another path without this answer | The one press owner has it, for every device, with "Choose again in a moment." |
| 7 | "SOLVED!" beside the level picker at every size | Above the Run row where the page is too narrow | Phone-play's |
| 8 | The depth is a spin box and goes back to 0 on every level | A row with − and + | The row, with the return to 0 |
| 9 | Everything opens angled (its commit B, still to come) | Says that a lesson opens in the front view | Angled. "Wait for it" is checked by name |
| 10 | Changes numbers and views in `content/puzzles.json` | Must change words there | This slice changes words only, after commit B |

**Phone-play against these rules:** its help says that a selected part shows rings, and `TakesHold` does not know points. Both are answered above.

## Acceptance

Native scenarios on the real page scene and the real engine unless a row says Chrome. Sizes are layout units.

**Points**
- **A1** Selecting any delivered part in Build shows one point for each available socket and no handles. Changing the setting that switches a socket off removes its point. A lesson without connections shows none.
- **A2** For every delivered part, at the opening view of 412 × 915, 915 × 412 and 1440 × 900: a press on the middle takes the part, a press on each point takes that point, no two points are closer than 48, and none is under a panel.
- **A3 (H4)** In a 412 × 915 page at its opening zoom a selected Weight of the smallest size and a selected Balloon are dragged by their middle; point and middle are pressed in the same scene. Control: without a selected part the same press selects it.
- **A4** Zooming in and out keeps the size of a point, and the line ends at the socket. After the part was turned, the point is on the socket's new side.
- **A5** During Run there are no points.

**Drawing**
- **A6** Battery to motor, motor to conveyor, switch to lamp, weight to anchor: each by tap, tap, tap, and each by one drag. Each also from the taking end; the stored connection is the same. Each is one Undo.
- **A7** With a strand in hand, the lit points are exactly the offers of `ConnectionAdmission`, in a machine with taken sockets; other parts are faded. The delay box's own input lights.
- **A8 (M7)** Set/Reset latch at a zoom where Set and Reset overlap: one lit mark; letting go there connects nothing and spreads the two with their names; the tap on Reset connects Reset. Control: near enough to stand apart, both are lit from the start.
- **A9** Between two parts whose lit points overlap, the nearer connects.
- **A10** Letting go on a part that does not fit keeps the strand and says the engine's cause. Letting go over empty bench keeps it. A tap on empty bench, `Escape`, Cancel and a cancelled touch put it away and leave the machine equal to itself.
- **A11** A second finger during a drag: no lift connects, the strand stays, the view moves. After a tapped point, one finger turns the view and the strand stays.
- **A12** Undo, Run, Remove and Settings with a strand in hand put it away and do their work.
- **A13** Every value of the press enum wins over the values after it, in a scene where both lie under the press.

**Tools**
- **A14** On a drawer page the tools are one row above Run, each at least 40 high, with words; on a wide page they stand in the panel. No tool covers another control.
- **A15** Move and Turn show their handles and hide the points; pressing again brings the points back. A finger takes a handle or ring within 20 units of it where they do not collide.
- **A16** Settings shows the settings and, until PLAY-CONNECT-2, Disconnect; in Run, Cut rope can be reached on a phone.
- **A17** Remove says what it took away, and Undo what it brought back.

**Names**
- **A18** Every declared name has at most three words, equals no socket id or role name, and is unique in its part.
- **A19** No text on the page, in any state of A1 to A17, contains a declared id or the words "socket", "ActivationIn" or "click".

**The phone page: phone-play's findings**
- **A20 (informed H1)** Tapping the lesson already shown only closes the list; the machine and Undo remain.
- **A21 (blind H1)** A tap that ends on a part, ring or handle, then a swipe over empty bench: the view turns and nothing moves.
- **A22 (informed H3, M1)** The level, Atmosphere, depth list and parameter choices are one kind of list, where a swipe scrolls and only a tap chooses. A swipe that starts on the Difficulty slider changes nothing.
- **A23 (informed M2)** The size of every visible control is measured in the scene, on a phone and on a tablet: at least 40 units.
- **A24 (blind M1 to M3)** A press on the bench closes the drawer for a mouse too. One panel is open at a time. A long hint scrolls and covers neither Run nor the tools, down to 740 × 360.
- **A25 (blind lows)** With every panel open in turn, nothing leaves the page or covers Run or "SOLVED!" at 320 × 568, 568 × 320, 360 × 740, 412 × 915 and 915 × 412. The drawer closes at Run. Turning the phone with a finger down does not turn the view.
- **A26 (layout rule)** The page's scale has no jump: between 600 and 900 px of height, two windows that differ by one pixel differ by at most 1 % in the size of a button. 1366 × 650 and 1536 × 700 keep the standing parts list.
- **A27 (informed L1, L2, L4)** One turning function; the narrow page's wider view is named in the design; headings are 12 units.
- **A28 (pictures)** The level picker is as high as the drawer button. The status line has a ground of the panel's colour and room for two lines.
- **A29 (placement)** The ten decisions in the table above, each with the scenario of the lane that had it. The first lesson without a standing panel has the bench in the middle of the page.
- **A30 (Chrome, touch only, both orientations)** What phone-play could not prove: the ninth lesson is reached sideways; the phone is turned with the drawer open; a second finger lands while a part is carried; − and + after a touch; the centred play sign; a cancelled touch puts nothing down.

**In Chrome, on the live site, with human controls only** (412 × 915 and 915 × 412 touch, 1440 × 900 mouse)
- **A31** The cases of A3, A6 and A8 are played. The number of taps is compared with the [baseline](../playtest-plan.md).
- **A32 Cost.** A machine of about 150 parts and 300 sockets, all four kinds, is opened from a saved file, on the release bundle. For a power, a signal, a rope and a turning point the trace of the browser gives: the time from the press to the first picture with the strand; to the last lit point; the longest task of the main thread; and the growth and the collections of memory while the points light. Measured as it is and with the processor slowed four times. **Aims:** the strand is seen within 100 ms, also slowed, and no task is longer than 50 ms, a collection of memory included. If one is missed, the portions or `Prepare` are changed before review.

One question alone allocates about 0.8 MiB in a machine of 156 parts (measured natively by the review of PLAY-CONNECT-0). For one press that is fine. The offers must therefore use one prepared machine for the strand's whole life and never one question for each point; the run log gives the allocation of one whole set of offers beside that number.

`Prepare` cannot be taken in portions. For a rope over 150 pulleys it takes 21 ms natively (review of PLAY-CONNECT-0). That machine is measured in Chrome too, as the worst case for taking a strand in hand.

No limit ends or refuses anything: on a slower device the points light later, and drawing goes on. Slowing a computer is not a phone, and the run log says so.

## Constraints

- **Generality (E1, E7):** no part is named in page code. A2, A7, A18 run over every delivered part, and one test part with sockets of all four kinds gets points without a change of code.
- **Execution:** the main thread only. No worker message, solver or save change. A strand in hand is page state; the machine changes only by the acknowledged edit.
- **Forward-only (E5):** the old buttons go in the commit that brings the points. No setting brings them back.
- **Maintainability (E9):** points (where they stand), the strand in hand, the press order, the kinds' table and the part tools each have their own file, and the first and third are pure functions. `Workshop.cs`, `WorkshopGuidance.cs` and `WorkshopConnections.cs` do not grow.
- **Not in this slice:** selecting or moving a finished strand, patterns (2); sentences for refusals (3): the engine's interim words show until then; ropes over pulleys as one gesture (5): two strands, as today; missing marks (4); keyboard and help (6). A keyboard alone could not connect before this slice either, because the target was chosen with the pointer.
- **Prerequisites, in order:** PLAY-CONNECT-0, element batch 1 and placement with its commit B are published. Then phone-play is merged into this branch; it is not published on its own.
- **Commits:** merge of phone-play with the decisions of the table (A29); its repairs (A20 to A28); names and pictures (A18); points, drawing and tools; lesson texts. One candidate for review.
- **Tests, in proportion:** the page classes, the bundle tests and the guards for each commit, chosen by class name and not by file name, because several files hold more than one class; one full round on the merged commit, because the bundle's schema loses a field. Then Chrome.
- **Risk:** points and names need room on small screens. A2 and A25 are written before the drawing is built; if the marks cannot keep their distances at 320 px of width, the names are shown only for the point nearest to the finger, and the design is changed to say so.
- **Planning gate:** not yet approved.

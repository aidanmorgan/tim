---
id: SPEC-play-connect-1b
title: 'Points and drawing: a player connects parts on the bench (PLAY-CONNECT-1b)'
type: 'feature'
created: '2026-12-25'
status: 'draft'
baseline_revision: 'none yet: main after PLAY-CONNECT-0, element batch 1 and PLAY-CONNECT-1a are published'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/docs/design/visual-and-ux-design.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-play-connect-0.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-play-connect-1a.md'
---

# Points and drawing

## Why

The owner: "connecting ropes and power etc. is quite difficult and non obvious at all, the UX really needs some work." Today the player looks at the bench and connects in a panel. The bench never shows what fits. This slice moves connecting onto the bench, on a phone as well as with a mouse, and deletes the panel steps.

The binding rules are [Player Experience](../../docs/design/player-experience.md) 1, 2, 5 and "Nothing names a part". They are not repeated here. This contract says how they are met, what goes, and how it is proven.

## Capabilities

- **CAP-1, points.** *Intent:* a selected part shows where it can be connected. *Success:* A1 to A5, A33.
- **CAP-2, drawing.** *Intent:* two taps or one drag connect, from either end, with everything that fits lit. *Success:* A6 to A13, A34 to A38.
- **CAP-3, handles only when asked for.** *Success:* A15 to A17.
- **CAP-4, plain words for a refused connection.** *Success:* A19.

The row numbers are shared with [1a](spec-play-connect-1a.md).

## Decisions

**Two layouts of points, because parts stand close.** All 15 of the lesson parts that the review measured have a neighbour nearer than 72 units, and the median distance is 34. That was measured on an upright phone, which is no longer a page of the game; the run log of A34 gives the distances on the pages of a computer. Points around every part would cover the neighbours. So:

| State | Selected part, or the part the strand started from | A part that fits | Any other part |
| :--- | :--- | :--- | :--- |
| Nothing in hand | its points stand around it, its middle is free | plain | plain |
| A strand in hand | the starting point; and its own points that fit (power and signals) | **one lit mark on the part itself**, at its middle | faded, once it is judged |
| A strand in hand and a part chosen that has several points that fit | as above | only the chosen part shows points: those that fit, spread around it, lit, with their names | no marks |

The mark has the kind's shape, and stands at the middle of what can be seen of the part: not under a panel and not off the page. Tapping the mark, or letting go there, is letting go on the part (rule 2.6): one point that fits connects at once, more than one spread. A tap on the middle of the spread part brings the marks of all parts back. A press on another part while one is spread, clear of the lit points, is letting go on that other part. This is one rule for phone and mouse.

**Which part a press means.** With a strand in hand a press goes, in this order, to:
1. the nearest **lit point** within 24 units: a point of the part that is spread, or a point of the starting part that fits;
2. the nearest **mark or middle of a part** within 24 units. While a part is spread the other parts show no marks, but their middles still count here;
3. the part under it, and else the bench.

Lit points come first because they stand 48 units from their part, farther than the median neighbour (34): a neighbour's middle would otherwise take presses that are meant for a point the player sees. So that they cover as little as they can, a lit point moves along the outline to a place more than 24 units from the middle of every other part, if there is one. Of two points or two middles at the same distance the front one is taken, as in the front view, where parts stand exactly behind each other. Where no part is spread, a press on the middle of a part means that part, however near its neighbour is, unless a lit point of the starting part had no such place; then the name shows it, and zooming in or turning the view separates them. While the finger or the button is down, the name of the part that would be taken stands clear of the finger. If it is the wrong one, a movement of more than 10 units connects nothing after a tap; during a drag it goes on to the next part. Two parts whose middles are nearer than 16 units are too close for a finger: the name shows which one is meant, and zooming in separates them. A wrong connection is one Undo.

**A selected part over its neighbour.** With nothing in hand a selected part's point may cover a neighbour, and the point wins. A tap on empty bench deselects; then the neighbour can be taken.

**Where a point stands (H4).** Its distance from the part's middle on the screen, in the direction of its socket, is the larger of these two: the part's drawn outline plus 20 layout units, or 48 units. 48 is twice the 24 units within which a press takes a point, so 24 units around the middle always belong to the part, also for a ball-sized part at the default zoom of a phone. Points closer than 48 units to each other move apart along the outline. A point that would lie under a panel, off the page or within 24 units of another part's middle moves along the outline to the nearest free place, and farther out where the outline has none. This holds with nothing in hand too, so that no point moves when a strand is taken in hand. The thin line always leads to the true socket.

The sockets choose one after the other, each the cheapest place that is left for its point and name together, and none chooses twice: the work grows with the number of sockets, and a good place is enough. A point keeps its direction until another is more than 15 degrees better.

**When points are placed.** When a part is selected, when the machine, its settings or the window change, and when a movement of the view ends. Only then does the page choose between points and list. While the view moves the shown form stays: a list stands still, points follow their part, and a point that finds no room is hidden until the movement ends. During the movement the other parts count by one projected middle each. The outlines of all parts are worked out only when another part is selected, when the machine, its settings or the window change, and when the camera has come to rest: they take up to 15 ms on a slowed computer, 33 the first time. The corners they are made from are gathered once for each placed part and not from its meshes. Nothing is placed in a frame in which nothing changed.

**The opening view of a phone.** Every part of every lesson can be seen and pressed at the opening view at 915 × 412. Two things follow, both measured with the lessons' parts. On a drawer page the picture stands 26 units lower than the middle of the page, half the height of the top row: without this the level picker hides the ball of "Joined pipe". On a page lower than 500 units and at least 444 wide the tools, or Cancel, form one row with Run ([1a](spec-play-connect-1a.md), "Tools"): above it, and with the lower picture, they hide the lowest parts of seven lessons.

On smaller pages the opening view may hide a part, if turning alone or zooming alone then shows it (accepted by the coordinator on 25 December 2026; the test of the smallest pages checks it for every part that is hidden). At 740 × 360 none is hidden; at 568 × 320 four are, although the tools stand beside Run: the lamp of "Wait for it", the lamp and one domino of "The domino effect", and the bumper of "Bounce into depth". Once such a part is selected, its list can be used.

**Names that can be read (M3).** A name stands beside its point, on the first side where it is whole: away from the part, then above, below, towards the part. Whole means: on the page, clear of every panel, point, mark and other name. If one point finds no place for itself and its name, the list alone stands for all points of the part, and none stands on the bench: one row for each socket, 40 units high, with its mark and its name. So the player sees either every point or the list, and a selected part with a free socket can always be connected, on every page and also when a panel covers it. A row does what its point does: a press takes it in hand, and with a strand in hand a tap or a lift on it connects.

The list is one box, at most 200 units wide and less than half the page, so that one side is always clear of the part's middle. It stands as low as it can above the tools or Run, where it covers no panel, neither the part's middle nor a point that stands on the page, and then on the side farther from the part. It can stand between the points: every place is tried where it touches a panel, a point or the edge of its room, and if any place is clear, one of these is. With the points of one part that is little work, and a test counts it. Where no place is clear of all three it is one row high and covers points that stand on the page, and where the panels leave none a panel, but never the middle. Where it is lower than its rows it scrolls; a name too long for its row takes two lines.

**Name at the finger (M4).** While a strand is near a lit point or mark, "<part>: <point>" stands above the finger, at least 28 units clear of it and of the lit mark. At the top edge it stands beside the finger, on the side with more room, and below it where neither side of a narrow page holds it; at the left and right edge it moves inwards. A mark that stands for several points says the part's name alone. A reason stands there in the same way. `BenchDrawing.NameBox` gives the box for a page's width, and what is drawn is set by the same function: words too long for the page take more lines, and a second line may follow under a reason.

**One owner of a press.** The press function of 1a gets the value "point" between panel and handle: panel, point, handle, part, bench (rule 5). The three steps above decide between points, marks and parts while a strand is in hand. The values for strands come with PLAY-CONNECT-2. A tap may select, deselect, take or connect a point; it never begins a drag.

**The beginning is not an end (M2).** Letting go on the starting point, or on the body of the starting part, keeps the strand in hand and connects nothing. A connection from a part to itself needs its lit point.

**Fingers.** `BenchFingers` gets one more value for "a strand is in hand by a drag". While it holds, a second finger lands and no lift connects; the strand stays in hand and the two fingers move the view. After a point was tapped, one finger moves the view. A cancelled touch puts the strand away and never connects, also over a lit point.

**What fits, in portions (M1).** `ConnectionAdmission` is the only judge. When a strand is taken in hand the page prepares it once and takes `Offers` in portions: at most 8 ms in one frame, the rest in the next frames. A portion may stop inside a part, but a part is shown only when all its sockets are judged. Until then it is neither lit nor faded, and a press on it asks `Drop`, so a slow page never gives a wrong answer. Until every part is judged, a tap on empty bench does not put the strand away: the player may be aiming at a mark that is still to come. `Escape` and Cancel do so at any time. If the machine changes while a strand is in hand, the offers start again.

**Which end a refusal shows.** When both ends of a rope are taken, the engine names the end with the lower part identity, which need not be the one under the finger. The page therefore shows a refusal at the part under the finger, never at the end that the engine names. The sentences come with PLAY-CONNECT-3.

**The kinds' table.** One table over `WorkshopConnectionDomain` holds the word, the mark and the colour of each kind. It replaces `ConnectionViews`. Finished strands take their colour from it at once, so that power is not coral in the hand and navy on the bench. Their patterns, edges and selection stay in PLAY-CONNECT-2. The table is `ConnectionKinds`. `BenchPicture` turns points, marks and names into plain fills, lines and words in a fixed order, and `HandPicture` does so for the strand in hand and the words at the finger. The control `BenchDrawing` draws them on three sheets, the strand under the marks and the words over them, so that a moving finger draws no mark again. It takes no press. A lit mark stands on a disc of the selection colour with a navy edge, because the pale ring alone is lost on the pale bench.

**Rings and arrows.** A selected part shows points and no handles. Move shows arrows, Turn shows rings, and pressing the tool again, `Escape`, or selecting another part brings the points back. A part without available points shows none; its tools say what can be done.

**Settings** holds the part's settings; until PLAY-CONNECT-2 the "Disconnect" and "Cut rope" buttons stand there too. Taking a point closes any open panel of a drawer page.

**Pictures of single sockets.** Seven packages carry 22 small pictures for the old buttons (`socket_*.svg`). A name now stands beside every point and the mark shows the kind, so nothing reads the pictures any more. `SocketPresentation.GlyphPath`, the pictures and their checks are deleted. The pictures printed on the parts themselves stay.

## Words for a refused connection, until PLAY-CONNECT-3

The engine's own texts can reach the player. They are reworded in `ConnectionCauses`, without part names, which come with PLAY-CONNECT-3.

| Cause | Now | New |
| :--- | :--- | :--- |
| `MalformedConnection` | "That is not a connection between two declared sockets." | "That cannot be connected." |
| `ConnectionsNotAllowed` | "This puzzle has no connections to make." | "This puzzle is solved without connections." |
| `PartHasNoSocket` | "That part has no socket." | "This part has nothing to connect." |
| `SocketKindDiffers` | "These sockets are of different kinds." | "This part takes something else." |
| `SocketDirectionSame` | "Both of these sockets give, or both take." | "Both of these give, or both take. One has to do the other." |
| `InactivePort` | "Connection names a port inactive in the selected configuration." | "This part is not set to use that. Look in its settings." |
| `SamePart` | "A rope or a belt joins two different parts." | stays |
| `LevelDrivesLevelInputOnly` | "A level output connects only to an input that admits a level." | "This needs a short signal. That one stays on." |
| `PulseIntoLevelInput` | "This input takes a level only." | "This needs a signal that stays on." |
| `AlreadyConnected` | "These sockets are connected already." | "These are already connected." |
| `PowerInputSupplied` | "Consumer already has a supplier." | "This part already gets power." |
| `DriveInputTaken` | "This turning input is driven already." | "Something already turns this part." |
| `DriveOutputTaken` | "This turning output already drives a part." | "This part already turns another." |
| `RopeEndTaken` | "This tie holds no further rope." | "A rope is already tied here." |
| `LevelInputFollowsOneLevel` | "A level input takes exactly one source." | "This already follows a signal that stays on." |
| `LevelIntoPulsedInput` | "This input already receives pulses, so it cannot follow a level." | "This already gets short signals. One that stays on needs it alone." |
| `RopeTooShort`, `RopeTooLong` | "Rope length must be between 0.05 and 200 metres." | "These are too close for a rope." and "These are too far apart for a rope." |
| `RopeClosesRing` | "A rope needs two ends." | stays |
| `RopeMeetsBodyTwice` | "A rope can meet a body only once." | "A rope can meet a part only once." |
| `NonmonotoneFeedback` | "A signal loop needs a delay in it." | "This would never settle." |
| `SecondPowerSource` | "A second power source would reach a part that one source pays." | "This would bring a second power source to a part that takes only one." |
| `StoreRouteTarget` | "An energy store cannot feed a part further down this wire." | "A part further along this wire cannot run on stored power." |

The tests that compare the old sentences change with them: `DeclaredIndicatorPassageTests`, `LampDetectorGuardTests`, `PressurePlateTests`, `SignalRouteTests`, `StateLatchTests`, `WorkshopIntegrationStartupTests`, and the deferred browser suite `cat-052-lamp`. Where the test already asserts the cause, the sentence is dropped from it.

## What goes

- **Page code:** `ChooseConnectionTarget`, `SocketButton` with the `socket` meta value that it sets, `_linkSource`, the `ConnectionViews` table with `ConnectionPrompt`, and the "Connect ..." and "... to ..." buttons of `ConnectionChoices`. `DisconnectLabel` moves to the kinds' table until PLAY-CONNECT-2 deletes it.
- **`WorkshopIcons.cs`:** the row "Connect", and the part of `Element` that serves socket pictures (its summary names them). The palette icons keep it.
- **Prompts:** the sentences that 1a gave the four kinds; "Choose another part."; "These parts do not fit together. ..."; "Choose what to connect."; "Activation connected.", "Supply connected.", "Shaft connected." and their opposites; "Settings: connect or adjust this part." The new words name parts and points: "Connected: Battery to Electric motor."
- **Handles on selection**, with their words: in `Workshop.cs` "Drag to slide. Choose arrows to move or rings to rotate." and "Choose a part. Arrows move; rings rotate."; the help "drag rings to rotate parts". New: "Drag the part, or choose a point to connect it." after a part is put down or selected (for a part without points "Drag the part to move it."), and "Choose a part." when nothing is selected.
- **Lesson texts:** "choose Connect Signal out" and "choose Connect Power out", as 1a left them. New: "Select the switch, choose its point, then the lamp. ..." and "Place a battery, choose its point, then the motor. Then Run." Hints that only say what to connect stay.
- **Socket pictures** as decided above: `SocketPresentation.GlyphPath` (`PortDescriptor.cs`) and all its readers: `BundleValidator`, `PackageValidator`, `ExportedPack`, `PartRegistry`, `ElementPortCatalogue`, `WorkshopConnections.cs`, `WorkshopIcons.cs`; the 22 files and their mention in EL-197's planning page.

## Tests that look for the old buttons

| File | What changes |
| :--- | :--- |
| `PalettePlacementTests`, by the button's text | `ImpactContactConnectionChoicesPreserveDomainCancelAndOneUndo`, and the five gate choosers: `BothGateChooserRequiresAnExplicitSocketAndCancelDoesNotEdit`, `EitherGateChooserAdmitsAnOrLoopAndRefusesAMixedOne`, `ExactlyOneGateChooserRefusesALoopThroughTheGateAndAdmitsAnOrLoopBeside`, `NeitherGateChooserRefusesALoopClosingWireOnTheStatusLine`, `NotBothGateChooserRefusesALoopClosingWireOnTheStatusLine`. The behaviour stays: explicit choice, cancel changes nothing, one Undo, a loop is refused. They press points on the bench |
| `PalettePlacementTests`, by the panel or the rings | the helper `Choices`, and every test that takes handles without choosing a tool first: the tests over `RotationGizmo`, `DragSelectedGizmo`, `ActiveSelectedPreview`, `RunPreviewGesture` and `IdlePointerGesture` |
| `SupplyControlPortRouteTests` | `EveryConnectionDomainValidatesAndTalksAsToday` (prompts, colours, widths), `UndefinedValuesAreRefusedAtEverySite` (`ConnectionViewOf`, `ConnectionPrompt`), `EveryClosedValueHasExactlyOneRoute` |
| `ReverseTransmissionArtTests` | `NativeSceneAppliesWheelPosesConveyorWitnessAndEvaluatedLinkArtwork` asserts one prompt and one "Disconnect" label |
| `WorkshopIntegrationHarnessTests.cs` | `RopePresenterUsesCommittedKnotsAndCutStateAndRetainsNodesUntilTeardown` finds "Cut rope": stays until PLAY-CONNECT-2. The class `WorkshopIntegrationStartupTests` in the same file wires parts and reads the status line |
| `PackageLocalPortsTests.MissingOrBlankSocketPresentationRefusesWithoutReplacingInstalledCatalogue` | its cases about a blank picture go; the cases about a missing or blank name stay |
| `StateLatchTests`, `PartRegistryTests`, and in `tools/BundleElements.Tests` `BundleValidatorTests`, `ExportedCatalogueFileTests`, `MechanicalProductAdmissionTests` | the same |
| Browser suites `cat-017`, `cat-020`, `cat-037`, `cat-051`, `cat-051-own-supply`, `cat-052`, `cat-052-lamp`, `cat-052-two-plates`, `pkg-3`, `capacity-9r5b`, `cat-014`, `cat-023a`, and `workshop-driver.ts` | The driver gets one `connect` step made of two taps, and the suites use it. These suites are deferred until the browser phase: they must compile, they are not run |

The playtest lane's own scripts press the old buttons too. That lane must hear of this slice before it is published.

## Acceptance

Native scenarios on the real page scene and the real engine unless a row says Chrome. Sizes are layout units.

**The phone is [out of scope for now](../../docs/design/player-experience.md#scope).** Where a row names the phone's size or 915 × 412, the page sizes of a computer take its place: 1280 × 720, 1366 × 650, 1440 × 900 and 1920 × 1080, with mouse and keyboard. Deferred with the phone, and not counted as proven: 740 × 360 and 568 × 320, A11, and in every other row what is done with a finger.

**Points**
- **A1** Selecting any delivered part in Build shows one point for each available socket and no handles. Changing the setting that switches a socket off removes its point. A lesson without connections shows none.
- **A2 (M3)** For every delivered part, selected at the opening view of the phone's size and of 1440 × 900: a press on the middle takes the part, a press on each point takes that point, no two points are closer than 48, and none is under a panel. Every name is on the page, at least 14 units high, and overlaps no panel, point or other name; or the list alone stands for all points, clear of the part's middle, with a row for each socket that does what the point does. One part is placed at each edge and corner of the page so that the list is needed. At 740 × 360 and 568 × 320 every part shows its points or its list too. While the view is turned and zoomed over a selected part, the form does not change and no point jumps from side to side.
- **A3 (H4)** In a 915 × 412 page at its opening zoom a selected Weight of the smallest size and a selected Balloon are dragged by their middle; point and middle are pressed in the same scene. Control: without a selected part the same press selects it.
- **A4** Zooming in and out keeps the size of a point, and the line ends at the socket. After the part was turned, the point is on the socket's new side.
- **A5** During Run there are no points.
- **A33 (H2)** In every lesson, at the phone's size, with any movable part selected: there is empty bench to tap; after that tap every neighbour that a point had covered can be selected by its middle.

**Drawing**
- **A6** Battery to motor, motor to conveyor, switch to lamp, weight to anchor: each by tap, tap, tap, and each by one drag. Each also from the taking end; the stored connection is the same. Each is one Undo.
- **A7** With a strand in hand, in a machine with taken sockets, every offer that fits is lit, alone or in its part's one mark, and nothing else is lit; the other judged parts are faded. The delay box's own input lights.
- **A8 (M7, H2)** Signal to a Set/Reset latch: one lit mark on the latch. A tap there connects nothing and spreads Set and Reset with their names, and no other part keeps a mark; the tap on Reset connects Reset. The same by a drag that is let go on the latch. A tap on the latch's middle brings the marks back. Control: a lamp, with one point that fits, connects at the first tap.
- **A9** Between two parts whose marks overlap, the nearer connects.
- **A34 (H2)** In every lesson that has connections, at the phone's size and the opening view, with a strand in hand from each point in turn: a tap on the middle of each part answers for that part and no other (it connects, spreads or gives that part's cause). No middle of a lesson is covered by a lit point. The run log lists each pair of middles nearer than 16 units. For each such pair the name shown at the press is the right one, and at the nearest zoom the two are at least 24 apart.- **A38 (spread points)** In every lesson with connections, at the phone's size and the opening view, for each part that spreads for some strand: a tap on the middle of each lit point takes that point, also where a neighbour's middle is nearer than 24 units; a tap on the spread part's own middle brings the marks back. The same for the lit points of a starting part that can be connected to itself. With the row that shows the difference: a neighbour placed exactly under a lit point. No lesson of today has a part that spreads, so every delivered part also stands beside every other one with neighbours at 34 units, at the phone's size.
- **A10** Letting go on a part that does not fit keeps the strand and says the engine's cause. Letting go over empty bench keeps it. A tap on empty bench, `Escape`, Cancel and a cancelled touch put it away and leave the machine equal to itself. A touch that is cancelled over a lit point does not connect (L3).
- **A35 (M1)** The offers are stopped between two portions, once between two parts and once inside one: the parts not finished are neither lit nor faded; a press on one that fits connects, on one that does not gives its cause; a tap on empty bench keeps the strand; `Escape` puts it away. When all offers are in, a tap on empty bench puts it away. An Undo from the keyboard between two portions leaves no mark behind.
- **A36 (M2)** Letting go on the starting point, and on the body of the starting part, keeps the strand and changes nothing, for a Weight (rope) and for a Delay (signal). The Delay's lit Start point connects the loop.
- **A37 (M4)** With the target at the left, right and top edge of the phone's size: "<part>: <point>" is whole on the page, at least 28 units clear of the finger, and clear of the lit mark. Each once by finger and once by mouse.
- **A11** A second finger during a drag: no lift connects, the strand stays, the view moves. After a tapped point, one finger turns the view and the strand stays.
- **A12** Undo, Run, Remove and Settings with a strand in hand put it away and do their work.
- **A13** Every value of the press enum wins over the values after it, in a scene where both lie under the press.

**Tools and words**
- **A15** Move and Turn show their handles and hide the points; pressing again brings the points back. A finger takes a handle or ring within 20 units of it where they do not collide.
- **A16** Settings shows the settings and, until PLAY-CONNECT-2, Disconnect; in Run, Cut rope can be reached on a phone.
- **A17** Remove says what it took away, and Undo what it brought back.
- **A19 (second part)** No text on the page, in any state of A1 to A17 and A33 to A38, contains a declared id or the words "socket" or "click". The texts about connections, and the sentence of every cause of a refused connection, also contain none of "port", "input", "output", "level" and "consumer". Elsewhere these are ordinary words, such as the level picker.

**In Chrome, on the live site, with human controls only** (with mouse and keyboard)
- **A31** The cases of A3, A6 and A8 are played, and A34 in the lesson with the closest parts. The number of taps is compared with the [baseline](../playtest-plan.md).
- **A32 Cost.** A machine of about 150 parts and 300 sockets, all four kinds, is opened from a saved file, on the release bundle. For a power, a signal, a rope and a turning point the trace of the browser gives: the time from the press to the first picture with the strand; to the last lit mark; the longest task of the main thread; and the growth and the collections of memory while the marks light. Measured as it is and with the processor slowed four times. **Aims:** the strand is seen within 100 ms, also slowed, and no task is longer than 50 ms, a collection of memory included. If one is missed, the portions or `Prepare` are changed before review.

One question alone allocates about 0.8 MiB in a machine of 156 parts (measured natively by the review of PLAY-CONNECT-0). For one press that is fine. The offers must therefore use one prepared machine for the strand's whole life and never one question for each point; the run log gives the allocation of one whole set of offers beside that number.

The placing alone was measured on 25 December 2026 in a small page that is compiled like the game's page, in Chrome 159 with 140 of the real parts, as it is and slowed four times. Placing the points of one part takes 0.9 and 3.5 ms (median), 1.6 and 5.7 ms at most, also with five sockets; the first call of all took 16 ms slowed. The outlines of all parts take up to 3.6 and 15 ms (33 ms the first time), so they are not worked out in every frame. The meshes of those parts have 842,000 corners, and bringing 10,000 corners to the page takes 0.9 and 6.4 ms: the corners that make an outline must be few and gathered once.

`Prepare` cannot be taken in portions. For a rope over 150 pulleys it takes 21 ms natively (review of PLAY-CONNECT-0). That machine is measured in Chrome too, as the worst case for taking a strand in hand.

No limit ends or refuses anything: on a slower device the marks light later, and drawing goes on. Slowing a computer is not a phone, and the run log says so.

## Constraints

- **Generality (E1, E7):** no part is named in page code. A2, A7 and A34 run over every delivered part or lesson, and one test part with sockets of all four kinds gets points without a change of code.
- **Execution:** the main thread only. No worker message, solver or save change. A strand in hand is page state; the machine changes only by the acknowledged edit.
- **Forward-only (E5):** the old buttons go in the commit that brings the points. No setting brings them back.
- **Maintainability (E9):** points and names (where they stand), the strand in hand and the kinds' table each have their own file, and the first is pure. `Workshop.cs`, `WorkshopGuidance.cs` and `WorkshopConnections.cs` do not grow.
- **Not in this slice:** selecting or moving a finished strand, patterns (2); sentences with part names (3); ropes over pulleys as one gesture (5): two strands, as today; missing marks (4); keyboard and help (6). A keyboard alone could not connect before this slice either, because the target was chosen with the pointer.
- **Prerequisites:** PLAY-CONNECT-0, element batch 1 and PLAY-CONNECT-1a are published.
- **Commits:** the words of the causes; points, drawing and handles with the deletion of the buttons; pictures of sockets; lesson texts. One candidate for review.
- **Tests, in proportion:** the page classes, the bundle tests and the guards for each commit, chosen by class name and not by file name; one full round on the merged commit, because the bundle's schema loses a field. Then Chrome.
- **Risk:** room on small screens. A2, A33, A34 and A38 are written before the drawing is built, as tests of the pure placing function with the middles and outlines of every lesson. If A33, A34 or A38 cannot hold at the opening view, the design is changed before anything is drawn.
- **Planning gate:** approved on 25 December 2026 by the informed reviewer at `53ceb9dc`; it follows 1a.

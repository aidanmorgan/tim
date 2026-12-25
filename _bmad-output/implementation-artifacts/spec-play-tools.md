---
id: SPEC-play-tools
title: 'The tool bar: a page that fills the window, and strands laid point by point (PLAY-TOOLS)'
type: 'feature'
created: '2026-12-25'
status: 'ready'
baseline_revision: 'main once it contains 26f65867'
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

# The tool bar

## Why

The owner, 25 December 2026: "For rope, chains, power etc, we should have separate buttons, at the top of the screen that enable creating or editing them". Today a player selects a part, finds a button in the parts panel, selects a second part and presses a second button. The bench never shows what fits. The page also uses only 1040 of the 1366 pixels of a common laptop, with names about 10 pixels high.

The binding rules are [Player Experience](../../docs/design/player-experience.md#points) 1, 2 and 5 and [Visual Design](../../docs/design/visual-and-ux-design.md#connection-kinds). They are not repeated here. Pictures: [today](../planning-artifacts/ux-designs/ux-tim-2026-12-24/mockups/tools-0-today.png), [at rest](../planning-artifacts/ux-designs/ux-tim-2026-12-24/mockups/tools-1-at-rest.png), [the rope tool](../planning-artifacts/ux-designs/ux-tim-2026-12-24/mockups/tools-2-rope-tool.png).

## What the player gets

- A page that fills the window, a larger parts list, words on Goal, Menu, Run and Undo.
- Four tools, and any two points connected with a key or button and two clicks.

Not in this slice: going on by itself over a pulley, knots, editing a strand ([PLAY-STRANDS](spec-play-strands.md)); lengths. Until PLAY-STRANDS each rope leg is laid by itself, as today, a strand takes no press, and "Disconnect" and "Cut rope" stay in the parts panel: put the tool away and choose the part.

## Engine work

None. `ConnectionAdmission` answers what fits: `Offers` for the points that light, `Drop` for a press, `Require` for the commit. The page has no second rule.

## Decisions

1. **The page.** Godot keeps its base size of 1440 × 900 and adds the black bars (`project.godot`, `[display]`; the default aspect keeps the shape). The window's own size takes its place. All sizes are CSS pixels: w and h are the window's size divided by `DisplayServer.ScreenGetScale()`. `ResizeInterface` draws one unit as `max(1, min(w/1440, h/900))` CSS pixels, so the canvas is scaled by that times the screen's scale. The camera keeps its height, so a wider window shows more to both sides. The opening view of every lesson must still show every part.

   The top row, in units from the left edge of a page W units wide, 48 high from y 10:

   | | x | Width | At 1280 | At 1440 |
   | :--- | :--- | :--- | :--- | :--- |
   | Title | 16 | 206 | 16 to 222 | the same |
   | Level picker | 236 | 240 | 236 to 476 | the same |
   | Four tools | 492 | at most 560 | 492 to 1052 | the same |
   | Goal | W − 204 | 88 | 1076 to 1164 | 1236 to 1324 |
   | Menu | W − 108 | 92 | 1172 to 1264 | 1332 to 1424 |

   The row needs 1,256 units. A page can be narrower: a laptop of 1366 pixels at 125 % has 1,093. Then first the title gives way and the picker and the tools move 220 units to the left, which is enough down to 1,036 units; below that the key numbers on the tool buttons go too. No button overlaps another or leaves the page at 1093 × 520.

   A level name too long for the closed picker ends in "…", and is whole in its list. "SOLVED!" stands under the top row, in the middle of the bench. The panels of Goal and Menu stand at y 74 against the right edge; each is at most h − 90 high and scrolls inside. Goal and Menu close each other. The wheel zooms wherever no panel lies under the pointer; today it does so only from x 260 to 1000.
2. **A tool is one value,** `WorkshopConnectionDomain?`, owned by one small class with the strand in hand. Not in `Workshop.cs`, `WorkshopGuidance.cs` or `WorkshopConnections.cs`, which must not grow. Buttons and marks both read `ConnectionKinds`; its words become Rope, Power, Signal and Belt, and its order the order of the keys.
3. **Which tools a lesson shows** is worked out from `connections_allowed` and the declared sockets of its parts, on the bench and in the list: two sockets of the kind that the first part of the one rule lets fit. A socket that some value of a setting switches on counts (the Fan with "Its own power"). Marks show only what is switched on now; a press on a part whose sockets of the kind are all off gives the reason of `InactivePort`. No new field.
4. **Marks stand on their sockets.** `BenchPoints` was written for points around one selected part, with a list for a full page. Marks closer than 48 units still move apart by its placing, at most 96 units from their socket: twice the least distance, so that four marks at one place still find room. Beyond that the part gets one mark with their number. Its list, and `Follow` if nothing uses it, go.
5. **A press** is decided by `BenchPoints.Press` alone, with and without a tool: the nearest mark within 24 units, else the nearest middle of a part within 24, else the part under the pointer, else the bench. `Pick` in `ui/Workshop.cs`, which takes the nearest part within 65 pixels, goes. With a tool taken, a press on a part does this:
   - Nothing in hand: its only point of the kind starts the strand; several show their names and nothing starts; none says why on the status line.
   - A strand in hand: `Drop` decides. On the part it started from, only a point takes it, never the body. The point is judged like any other.

   The strand is taken when the button goes down. Let go on a point or another part, it is a press there; let go within 10 units, on the empty bench or on the starting part, it stays in hand. Any press that connects goes through the waiting line of the number rows (`AskToBuild`), so it keeps its place among other presses.
6. **What fits is judged in portions** of at most 8 ms a frame when a strand is taken in hand; if the machine changes meanwhile, the offers start again. A point not judged yet is neither lit nor faded, and a press on it asks `Drop`.
7. **Keys** `1` to `4` are taken by their place on the keyboard, as the camera's keys are (`PhysicalKeycode`), so that a French keyboard needs no Shift. They do nothing while a number is typed, during Run, or for a tool that is not shown.
8. The status line says what the tool expects, then what was connected: "Connected: Battery to Electric motor." The words on the page say "choose", as everywhere; the pictures say "click" and are not the wording.
9. `BenchPointsTests` and `BenchDrawingTests` name rows of a contract that this one replaces. The rows that still hold are kept under T5 and T9, the others go with the code they test.
10. **Taking a tool lets go of the selected part** and closes its panel.
11. **Move, Turn and Resize** start unpressed and have their words. Pressing one shows its handles, pressing it again hides them. This slice does it and does not wait for the second part of [1a](spec-play-connect-1a.md).

## What goes

- `ui/WorkshopConnections.cs`: `ChooseConnectionTarget`, `SocketButton`, `_linkSource`, `ConnectionPrompt`, the connect rows of `ConnectionChoices`, and the prompts, statuses and colours of `ConnectionViews`. `DisconnectLabel` moves to the kinds' table until PLAY-STRANDS deletes it. The other readers of `_linkSource` are in `Workshop.cs` and `WorkshopGuidance.cs`.
- Rings on selection and the words that explain them.
- The 22 pictures `elements/*/socket_*.svg` and `SocketPresentation.GlyphPath` with all its readers: `PortDescriptor`, `BundleValidator`, `PackageValidator`, `ExportedPack`, `PartRegistry`, `ElementPortCatalogue`, `WorkshopConnections`, `WorkshopIcons`, and their tests.
- Lesson texts that name the old buttons ("choose Connect Signal out", "choose Connect Power out").
- The scaling to 1440 × 900 for smaller windows.

## Files that others change too

Start from a main that contains 26f65867. The rope lane (131afa6c) may be merged before or after; the coordinator says when. Read its version of these files first.

| File | Rope lane 131afa6c | Number rows, to 26f65867 |
| :--- | :--- | :--- |
| `ui/Workshop.cs`, `ui/WorkshopConfiguration.cs`, `ui/WorkshopConnections.cs`, `ui/WorkshopGpu.cs`, `ui/WorkshopGuidance.cs` | yes | yes |
| `ui/WorkshopIcons.cs`, `engine/gpu/ElementPortCatalogue.cs`, `engine/gpu/WorkshopConnections.cs`, `engine/MachineWorld.Gpu.cs` | yes | no |
| `ui/WorkshopPresses.cs`, `ui/WaitingLine.cs`, `ui/WorkshopSettings.cs`, `ui/WorkshopNumbers.cs`, `ui/SwipeList.cs`, `ui/WorkshopPuzzle.cs`, `ui/WorkshopAtmosphere.cs` | no | yes |
| `ui/RunWishes.cs`, `ui/WorkshopRunCommands.cs`, `RopeArtworkTests`, `RunCommandOrderTests` | new there | no |
| `PalettePlacementTests`, `CSharpStaticGateTests` | yes | yes |
| `WorkshopHintTests`, `WorkshopActivationAnimationTests`, `WorkshopIntegrationHarness.cs`, `WorkshopIntegrationClient.cs` | yes | no |
| `PressOrderTests`, `SmallWindowTests`, `SupplyControlPortRouteTests`, `ReverseTransmissionArtTests`, `StateLatchTests`, `WorkshopIntegrationHarnessTests` | no | yes |

Tests that press the old buttons by their text, chiefly in `PalettePlacementTests` (the five gate choosers and `ImpactContactConnectionChoicesPreserveDomainCancelAndOneUndo`), keep their behaviour and press tools and points instead. The browser suites wait for the browser phase; they must compile.

Four of the five gate choosers were deleted with the list. The [review record](#review-record) names the test that covers each of their 21 cases.

## Acceptance

Native, on the real page scene and the real engine, at 1280 × 720, 1366 × 650, 1440 × 900 and 1920 × 1080 where a size matters.

- **T1** At a pixel ratio of 1, 1.5 and 2 the page covers the whole window and has the same layout. Every part of every lesson is on the page at the opening view and under no panel. No name in the parts list is cut off, no text is smaller than 13 CSS pixels, and top row, list, Run and Undo do not overlap. With Goal open and with Menu open the panel is inside the page, covers neither the top row nor Run, and its last row can be reached. The wheel zooms at the left and right of the bench and over no panel. At 1093 × 520, with all four tools, the title is gone, and no button of the page overlaps another or leaves the page.
- **T2** Free workshop shows four tools. A lesson without connections shows none. A lesson whose parts can only connect a signal shows Signal alone. A lesson with a battery and a Fan set to its own power shows Power; the Fan has no mark then, and a press on it gives the reason.
- **T3** Taking a tool by button and by key shows every point of its kind on every part and none of another kind. The button, the key and `Escape` put it away. A digit typed into a number takes none.
- **T4** Battery to motor, motor to conveyor, switch to lamp, weight to anchor: each by two clicks and by one drag, and each from the taking end with the same stored connection. Each is one Undo. The tool is still taken after it.
- **T5** With nothing in hand a press on a motor's body starts at its only point, one on the latch shows its names and starts nothing, and one on a ramp says why. With a strand in hand every point that fits is lit and no other. A part with one fitting point takes a press on its body; the Set/Reset latch shows both and connects neither. A part with none says why and the strand stays.
- **T6** Empty bench puts away the strand and not the tool; the next press on empty bench changes nothing in the machine. `Escape` steps back once each time.
- **T7** With a tool a drag on a part moves nothing. Control: without it the same drag moves the part. The right mouse button turns the view in both.
- **T8** Undo, Run, Remove, Save, Load and another lesson with a strand in hand put it away and do their work; a connection asked for during a save is made after it.
- **T9** Two marks nearer than 48 units can each be pressed, for every delivered part beside every other at 34 units.
- **T10** A selected part shows no rings, arrows or points until a tool is chosen.
- **T11** The offers are stopped between two portions: a press on a point that is not judged connects if it fits and says why if not.
- **T12** A strand is dragged from a Delay box and let go on its own body, once 8 units from the start, and once 30 units from the start and more than 24 from every other mark: it stays in hand and nothing is connected; let go on its lit Start point it connects. A second click on the starting point changes nothing.
- **T13** Without a tool a press 40 units beside a part, on the empty bench, lets go of the selected part; one on the part's outline and one 20 units from the middle of a small ball select them.
- **T14** Once its second point is pressed, a connection behind a slow change is made whatever follows: Undo, Remove, another strand, another tool or the empty bench. Undo then takes it back. Two wires asked for one after the other are both made. `Escape` and "Back to building" give it up and say so. One that is refused comes back to a free hand, and what waited behind it is not done, with words.
- **T15** After Undo the status line names what was taken back, for every kind of change.
- **T16** In the front view a press takes a part of the chosen layer only. No mark stands under the status line, and a strand let go over a panel connects nothing.

In Chrome on the live site, with mouse and keyboard only: T1 by picture at each size, T4 in the Free workshop, and each lesson with connections solved to its goal. In a machine of about 150 parts the strand shows within 100 ms of the press and no task is longer than 50 ms.

Whole-page changes touch every screen, so one full local round runs at the end.

## Merge

Written on 26 December 2026, by reading `bfa85053` (placement with the bumper; its index then held an unfinished merge of the parts list) and `6f0252f5` (parts list) against `7074748c`. Both start from main `2715d877`. Read their final state again before the merge. The coordinator took the decisions below on the same day.

**When.** ONE-TICK goes out first, then placement with bumper and parts list in one update. This branch merges main once, after that update and on the coordinator's word.

**What the merge brings.** The base `d1d2c5d6` (playability-ux) is not in main, so the merge carries that work too: connection causes, points and marks, number rows and the waiting line. What its records say about reviews: the design of connecting was reviewed at `b770cc1f` and at `1480f891`, and approved at `e3eb4fef`; the plan of 1a was approved at `5ffbae89`; the code of the number rows was reviewed at `4067e710`, with repairs up to `26f65867`. The coordinator reports that both reviewers passed the content of `26f65867fb290c0a37dfe56e938fac68ba40f971`: Informed (`a1eb0e9caef775508`; 1,148 of 1,148 tests, builds clean) and Blind (`a3dadd00d5047be1d`; 804 of 804 tests, 168 of 168 probes). Informed repeated it when approving the design at `e3eb4fef`. Both reviewers of this slice are told. The merge points 11 to 13 of [the number rows](spec-play-numbers.md) come with this merge.

**Still open for that base:** its SnapshotApproval, which was to follow the merge with main. It had no full round and was not played in Chrome at that commit. It reaches main only through this merge, so the full round and the Chrome list of the merged commit cover it too.

**Decided rules**

1. **A press while a change is checked waits its turn**, as [the player experience](../../docs/design/player-experience.md) says; the player does not click again. Placement's `TakesEdit` and its refusal go. Its search after a click or a release (`_finishing`) takes its place in the same line. What placement proved stays true:
   - `Escape` and "Back to building" give up a part that still looks for its place at once, and empty the line behind it.
   - Turning the view gives nothing up.
   - An overdue change can be cancelled.
   - A waiting press whose part or port no longer exists is dropped, with words.
   - A waiting Run starts the machine that the player sees.
   - After some time without an answer the words "still being checked" appear by themselves. Nothing ends because of time.
2. **A refusal has one place:** at the pointer; for a keyboard action beside the selected part; otherwise in the hint line. Placement's notice panel for refusals goes, and one `Refuse` stays.
3. **One function works out how pale a part is,** from all reasons together: a new part in hand, a place not judged yet, another depth in the front view, and a tool that has no use for the part. `engine/PartOpacity.cs` shows it; `ui/Veil.cs` goes. Strands fade by their own alpha.
4. **Placement's input path is the base.** The tool press and the handles stand in front of it as one early decision and are not mixed into its branches. `RotationGizmo.Begin` keeps placement's lowest height.
5. **Camera and layout are those of this slice** (`PageLayout`, `OpeningView`, a parts panel of 250). Placement's fixed focus, zoom and aside go, with `ResizePartsToolbox`. Its click cases are played in Chrome.

**What follows from the other branch**

- **Parts list:** `ui/WorkshopPalette.cs` stays as it is there, with rows built once. The row sizes of this slice and the waiting press go into `CreateRow`. The long stall after Run is repaired there; no work is added to that path.
- **Frame:** `_PhysicsProcess` is gone and everything runs from the drawn frame. Strands are drawn after the observation is read, and that branch's rule for a committed phase replaces the one here. Native scenes run at a fixed frame of 1/60 s.
- **Old connection buttons:** `_linkSource`, `SocketButton` and `ChooseConnectionTarget` stay deleted, whatever placement changed in them.
- **Ropes:** main's `RopeOf` replaces the lookup by two bodies, in `CutAsync` and in the drawing.
- **Bench:** `engine/Workbench.cs` keeps both additions, `Over` and the corners.
- **Lessons:** `content/puzzles.json` keeps placement's lessons, the bumper's among them. The words of this slice are put in again: "Back to building" where a text says "Reset", also in texts that are new there.
- **"Running slowly"** (`_slowRun`) gets `HintGround()`.
- The coupling finding about `NewestRecords` is main's old one and must be gone after the merge: main's `1768a3a0`, which `01a86358` contains too, has moved the type from Core to `CuriousContraptions.Abstractions`, whose types count as a contract.
- **Already done here:** merge point 13 of [the number rows](spec-play-numbers.md), the one look for "switched off" (`ui/SwitchedOff.cs`). Rows and controls that the merge brings get it too.
- **One layer rule:** `InChosenLayer` in `ui/WorkshopBenchPress.cs` decides what the front view fades and what takes a press. Placement's own test of the depth in its `Pick` and in its fade goes.

**Files that both sides change**

- With placement: `ui/Workshop.cs`, `ui/WorkshopGuidance.cs`, `ui/WorkshopConnections.cs`, `ui/WorkshopPuzzle.cs`, `ui/RotationGizmo.cs`, `engine/Workbench.cs`, `content/puzzles.json`, `CuriousContraptions.csproj`, `tools/E2eRunner/ImpactRules.cs`, `deferred-work.md`, and the tests PalettePlacement, PresentationRoute, ReverseTransmissionArt, SmallWindow, WireEnumMirror.Roles, WorkshopHint and WorkshopIntegrationHarness.
- With the parts list: `ui/Workshop.cs`, `ui/WorkshopGuidance.cs`, `CuriousContraptions.csproj`, `ImpactRules.cs`, `NativeSceneFixture`, and the tests PalettePlacement, SmallWindow, WorkshopHint and WorkshopIntegrationHarness.
- Through the older base also: `.editorconfig`, `visual-and-ux-design.md`, the declaration of the bumper, `MachineWorld.Gpu.cs`, `engine/gpu/WorkshopConnections.cs`, `ui/WorkshopAtmosphere.cs`, `ui/WorkshopConfiguration.cs`, `ui/WorkshopGpu.cs`, and the tests CSharpStaticGate, EditBetweenFrames and GameFloatGuard.

**Proof after the merge**

- Native tests for each point of rule 1, for the three places of rule 2, and for a part that is pale for two reasons at once.
- In Chrome with mouse and keyboard: a click anywhere on the visible board places the part or says why; placement's click cases; every lesson with connections.
- In Chrome, with the tools and without leaving the angled view: "The domino effect" and "Wind, then release" are solved, from an empty list to SOLVED.
- Whole classes: `PalettePlacementTests` with all its files, `WaitingPressTests` among them.
- In Chrome, for the base `d1d2c5d6`, with mouse and keyboard:
  - The waiting line: turn, Save and Remove, each with Run at once after it, are done in that order. Run pressed twice during a slow change starts the machine once.
  - The number rows: P8, P8a and P8b of [their contract](spec-play-numbers.md).
  - Reasons at the pointer: a connection that does not fit says its whole reason there, inside the page, also near an edge.
  - A late answer after a Cancel: the words of the answer stay readable, and an old Cancel's answer does not replace those of a newer request. Where a real page cannot be made slow enough, the native test is the proof, and the record says so.
- In a machine of about 150 parts the strand shows within 100 ms of the press and no task is longer than 50 ms.
- The maintainability gate on the merged commit, and one full local round when the coordinator says so.

## Review record

Blind: `7074748c` and `85750438` failed; the repair `e442da1c` passed with no open finding. Informed: `7074748c` and `1eb4a4e2` failed; `e442da1c` passed on content with three Low findings, repaired in the commit after `f64eee33`:

- A switched-off button carries the cream of the panels with it, so Run can be read on the open page too (`ASwitchedOffRunCanBeReadOnTheOpenPage`; the check now measures each button against what really lies behind it).
- "Cancel" for an overdue change has a test (`AnOverdueChangeCanBeCancelledFromTheMenu`).
- When a press fails while others wait, the page shows the words of the failure and then that what waited is not done (`AFailureSaysAlsoWhatIsNotDone`).

**The deleted gate choosers.** Each case laid a wire that closes a loop of gates. The page asks `ConnectionAdmission`, and storing a machine asks the same rules, so the loop itself is tested natively. All 21 cases have a native test, each on the same `LoopCase`, and none had to come back.

| Deleted case | Covered by |
| :--- | :--- |
| Not both: `NandToNand`, `ThroughOr`, `ThroughOpenSwitch` | `ElectricalNandTests.ZeroDelayFeedbackThroughTheGateIsRefusedAtomicallyBeforeAnySolve`, the rows of the same names |
| Neither: `NorToNor`, `ThroughBothGate`, `ThroughOr`, `MixedWithNand`, `ThroughOpenSwitch`, `EnteringPowerIn` | `ElectricalNorTests.ZeroDelayFeedbackThroughTheGateIsRefusedAtomicallyBeforeAnySolve`, the rows of the same names |
| Either: `OrToOr` (allowed) | `ElectricalOrTests.PureOrLoopIsAdmittedBySaveAndConstruct` |
| Either: `WithNand`, `WithNor`, `WithXor`, `ThroughOpenSwitch`, `EnteringPowerIn` | `ElectricalOrTests.LoopsMixingANonmonotoneGateAreRefusedAtomicallyBeforeAnySolve`, the rows of the same names |
| Exactly one: `XorToXor`, `WithOr`, `WithNand`, `ThroughOpenSwitch`, `EnteringPowerIn` | `ElectricalXorTests.ZeroDelayFeedbackThroughTheGateIsRefusedAtomicallyBeforeAnySolve`, the rows of the same names |
| Exactly one: `OrLoopFeedingXor` (allowed) | `ElectricalXorTests.OrLoopFeedingTheGateIsAdmittedAndPowersIt` |

What the cases showed of the page, tested once and not for each loop:

| On the page | Covered by |
| :--- | :--- |
| Refused with the reason, no command, Undo unchanged; allowed as one step of Undo | `StrandTests.ALoopIsMadeOnlyIfItSettles` |
| No socket is chosen for the player, and each gets its own wire | `StrandTests.EachPointConnectsItsOwnSocket` |
| A button with a picture for each socket | gone with the list |

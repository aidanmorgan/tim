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

Tests that press the old buttons by their text, chiefly in `PalettePlacementTests`, keep their behaviour and press tools and points instead. The browser suites wait for the browser phase; they must compile.

Seven tests were about the list itself and were deleted with it: the five gate choosers, `DirectionalSocketChoicesDeclareDistinctArtworkAndConnectTheirExactPorts` and `ImpactContactConnectionChoicesPreserveDomainCancelAndOneUndo`. The [review record](#review-record) names what covers each.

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

Read on 26 December 2026 by a dry run of the merge of main `3fee2812` (placement, parts list, bumper, one tick clock) with `7a6f0e9f`; no tree was changed. 56 files are changed by both, 22 of them conflict: the same files as with `151949ec`. "Here" is this branch, "there" main. The merge commit holds the merge alone. One commit after it brings Undo, the end of "More surface friction", the Run button, Pause and Step in one go, and every lesson in the angled view. The page start and the memory settings come later with one more small merge.

What `3fee2812` adds to `151949ec`, and what stays true after the merge:

- A release counts where it happened.
- `FollowDepth`: the depth in use follows the one part that an accepted change touched, a new part or one whose depth changed; after Undo the part that was put back. A turn, a lift or a move aside leaves it. "Move selected here" says when the part is already at that depth.
- `KeepSpaceForRun`: Enter alone answers a row of the parts list, and Space is Run.
- `BuildStatus` says what can be done next, and a refusal goes once a change is accepted. It asks this branch's tools in place of `_linkSource`.
- No `_PhysicsProcess` (`PartsListTests` forbids it). `RefreshPlayback` runs from the drawn frame.
- The points of `spec-placement-cues.md` stay open, unless the merge replaces the very code.

| File, number of places | Decision |
| :--- | :--- |
| `ui/Workshop.cs`, 31 | The input path from there, with the tool press and the handles in front of it (rule 4). Camera, layout and panels from here (rule 5): `ViewAspect`, `_cameraAside`, `ResizeInterface`, `ResizePartsToolbox` and the panel of 220 go. The list rows that are built here go, `ui/WorkshopPalette.cs` stays. Every `TakesEdit()` goes: the action waits in the line (rule 1). `Refuse` stays and shows its words where rule 2 says. Undo puts the depth in use to the part that comes back (there) and says what it took back (here). |
| `ui/WorkshopGuidance.cs`, 14 | The search, the height above the standing place and the depth in use from there. `OpenView`, the number rows, `HandlesButton`, the tool bar and the strands from here. How pale a part is comes from the one function (rule 3); it takes `InChosenLayer`, the unjudged place and the tool as reasons. |
| `ui/WorkshopConfiguration.cs`, 11 | The settings panel and its number rows from here; the old "Configure" and "Apply parameters" stay deleted. The run controls take their value from `RunWishes.ValueOf` and send through its line ([number rows](spec-play-numbers.md#the-merge-with-the-rope-lane), points 4 to 6). |
| `ui/WorkshopConnections.cs`, 9 | The old connection buttons stay deleted. Cut goes through the run line, `RopeOf` and `SendCutAsync` from there. "Cut queued" and "Rope cut" stay text. The words with the names of both parts from here. The panel keeps its rows when it is refreshed (here), and is made anew when it changes between building and the machine (there). |
| `ui/WorkshopGpu.cs`, 5 | Playback through the run line. `ShowMachineControls` from there also calls `RefreshWayOut`. `RefreshPlayback` from here decides which of Pause, Resume and Step is on; there all three are on for the whole Run. It asks for the phase in which the run line will leave the machine, so that Pause and Step at once after it are both taken. The words of refusals from here (`WorkshopRejectionWords`), shown by `Refuse`. |
| `ui/WorkshopPuzzle.cs`, 3 | `TakesEdit` goes, the wait in the line stays. A lesson opens in the angled view, with the depth in use at 0. |
| `ui/WorkshopAtmosphere.cs`, 2 | From here. `InBuild` here and `Builds` there mean the same; one of them stays, `Builds`. |
| `ui/WorkshopPresses.cs`, `ui/RunWishes.cs`, `ui/WorkshopRunCommands.cs`: no conflict of text, but two lines | One line for building and one for a Run, as decided in the [number rows](spec-play-numbers.md#the-merge-with-the-rope-lane), points 1 to 7 and 9. `RunWishes` takes its order from `WaitingLine`. The building line is settled before the run line opens. The last refusal that is written back in each frame must not cover the words of building. |
| `engine/MachineWorld.Gpu.cs`, 1 | The sentences for a stopped machine go; the page makes them from the reason (`WorkshopRejectionWords.Stopped`). |
| `engine/Workbench.cs`, 1 | Both additions, `Corners` and `Over`. |
| `engine/gpu/WorkshopConnections.cs`, 1 | `Distance` from here, because the drawn strand uses it too. The checks of an absent rope end from there stand in front of it. |
| `elements/Bumper/BumperElementDeclaration.cs`, 1 | The place of the socket from there, because the bumper has another shape. The name "Power in" from here. |
| `content/puzzles.json`, 3 | The lessons and their words from there, with "Back to building" for "Reset". |
| `docs/design/visual-and-ux-design.md`, 2 | Layout, camera and connecting from here. Placement preview, putting a part down, the line "Running slowly" and presses during a Run from there. The sentence on the camera says the opening view of rule 5. |
| `.editorconfig` and `CSharpStaticGateTests`, 1 and 2 | Written anew from the merged code: a method that waits in a line is served by `ServeAsync` or by the run line and has no boundary of its own. The number of boundaries does not rise above what the code needs. |
| `GameFloatGuardTests`, `WireEnumMirrorTests.Roles`, 1 and 2 | The entries of both, without those of methods that go (`_PhysicsProcess`). |
| `EditBetweenFramesTests`, 2 | The reversed clock is checked by its place and phase from there; `WorkshopFault` is no text for the player any more. A turning shaft that is drawn again between two frames stays where it is (there), because the merged page draws from the clock of that side. |
| `SmallWindowTests`, 2 | The helper from here, which takes the part in hand. |
| `WorkshopHintTests`, 2 | Both tests from here; they include what the one from there excludes, SOLVED over the picker or the Goal button. |
| `PalettePlacementTests`, 9 | The words from here. The three rows that expect "still being checked" at once expect the wait, and those words after some time. |
| `deferred-work.md`, 1 | The entries of both. |

The other 34 files merge without a conflict of text. Read by eye all the same, because both sides changed their meaning: `ui/RotationGizmo.cs`, `NativeSceneFixture`, `WorkshopIntegrationHarnessTests` and the tests of the gates, whose helper moved here.

**What the merged code does differently from the plan**

- While building, no Reset follows a cancelled change, because the player builds already; "Too late to cancel." stays as it is. During a Run a Reset follows, the answer to the Cancel is not shown, and "Going back to building." stays (point 11 of the number rows).
- A Reset that has long had no answer says "Going back to building takes longer than usual."
- A second press on Run during a slow change leads back to building already in the merge commit, because both lines decide it together. The double-click and the held key follow in the next commit.
- Pause, Resume and Step follow the last answer, not the last picture. Between the answer to Run and the next picture Pause was off for a moment, and a press then was lost (`WaitingPressesEndAsTheSamePressesOneByOne`).
- Long names of settings take a second line, so that the parts panel keeps its 250 units.

**Tests that the merge deletes or narrows**

| Test | Why |
| :--- | :--- |
| `AfterAnAcceptedMoveAConnectionBegunIsStillToBeEnded` | A selected part and a strand in hand no longer exist together: a tool lets go of the part. |
| `AClickOnAPartDuringACheckSaysToWait` | The press waits its turn now. `ADragThatBeginsBeforeTheAnswerMovesNothingAndSaysWhy` covers a drag in that moment. |
| `ADoubleTapOnRunDuringASlowChangeStartsTheMachineOnce` | The rule has changed; `ASecondPressOnRunDuringASlowChangeLeadsBack` stands in its place. |
| `ATapOnAPlaybackButtonPressesItAndASwipeDoesNot`, the rows at 412 × 915 | The menu needs no scrolling there, and the upright phone is out of scope. The rows at 915 × 412 stay. |
| `AnOverdueResetOfAStoppedMachineCanBeAskedAgain` | The rule has changed: an overdue way back goes on by itself and needs no second press. `AnOverdueWayBackFromAStoppedMachineIsNamed` covers the words and the arrival, `ASecondPressOnAnOverdueWayBackDoesNotCancelIt` a second press. |
| `AMouseClickDuringAWaitIsAnswered`, the row Reset | While building there is no Reset to press. The rest is now `AMouseClickDuringAWaitIsDoneAfterIt`; "Back to building" during a wait is in `RunDoesWhatItsButtonSaysAtThePress` and the row `BackToBuilding` of the ends of waits (`EndsOfWaits`). |
| `AnActionDuringAWaitSaysThatTheLastChangeIsStillChecked`, the row Down | The action waits its turn now: `WhatIsAskedDuringAWaitIsDoneOnceTheBallHasItsPlace`. Its row Lift asks for a change of the height in place of Down, by which a ball that already stands would not move. |
| `SolvedStandsBetweenTheLevelPickerAndTheGoalButtonClearOfBoth` | `SolvedStandsInTheFreePlaceOfTheTopRow` finds SOLVED clear of the picker, of every button of the row and of the bench. |
| `PartLookTests`, the step "another click is told to wait" | The click is not refused any more; it waits its turn. `APressWaitsForTheAnswerAndIsThenDone` covers it (Place), and `APartLandsWhereTheWaitingClickWas` its place. |
| `PartsListTests`, the changed status line after an answer, now only where the machine runs | Back in building the line may say the same words as before the Run. The rows being usable again is still checked for each end. |

<a id="run-button"></a>
**The Run button** (decided by the coordinator on 26 December 2026; built in the commit after the merge). A button does what it says at the moment of the press.

- As soon as Run is asked for, the button says "Back to building", also while a slow change is still being checked. A press then leads back to building. Main does the same during a normal start.
- The second half of a double-click, as the system marks it (`DoubleClick` of the mouse event), belongs to the first press and does nothing on this button. This holds in both directions: a double-click on "Back to building" does not start the machine again. The page has no time limit of its own for this and no other special case.
- Each press of the key counts. The repeats of a key that is held down do not.
- Native tests, each during a slow check and during a normal start: one press, a double-click, and two separate presses; the double-click also on "Back to building"; the key pressed twice, and held down.
- In Chrome a real double-click is played in both directions, because there the browser decides what the engine marks.
- The rule stands in [player experience, rule 12](../../docs/design/player-experience.md#run-undo-and-the-view).

**Proof after the merge**

- Native tests for each point of rule 1, for the three places of rule 2, and for a part that is pale for two reasons at once.
- In Chrome with mouse and keyboard: a click anywhere on the visible board places the part or says why; placement's click cases; every lesson with connections.
- In Chrome, with the tools and without leaving the angled view: "The domino effect" and "Wind, then release" are solved, from an empty list to SOLVED.
- Whole classes: `PalettePlacementTests` with all its files, `WaitingPressTests` among them.
- In Chrome, for the base `d1d2c5d6`, with mouse and keyboard:
  - The waiting line: turn, Save and Remove, each with Run at once after it, are done in that order. During a slow change a double-click on Run starts the machine once, and two separate presses lead back to building ([the Run button](#run-button)).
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

Both passed `aa128021`. Repaired after it, from the coordinator's look at the pictures and one Low finding of Informed:

- A switched-off button has a box only where it has one when it can be used, so a row of the parts list during a Run has none; its words and picture are paler (`OnlyAButtonWithABoxKeepsOne`, `ASwitchedOffRowIsPalerAndHasNoBox`).
- Pause, Resume and Step are on only while the machine takes them (`PlaybackShowsWhatCanBeDoneNow`, `EachPressOnStepCounts`, `PlaybackIsOffOnTheWayBackToBuilding`).
- One edge for every usable list, seen on the open page too; `AUsableListDiffersFromASwitchedOffOne` covers the level picker.

Both passed `7a6f0e9f` with no finding. Decided by the coordinator for the commit after the merge:

- "More surface friction" in the Menu can never be used; it is gone.
- Undo is on while building when there is something to take back, or when a change is being checked or waits; during a Run and on the way back it is switched off. During a Run its key says "Press Back to building first."; on the way back "Going back to building." stays. Tests: during a Run, after coming back, with nothing to undo, during a check (the very first change too), and the key.

The merge `8bfca4e6` failed both reviews. Repaired in the commit after it:

- A click that waited its turn was read with the view and the depth of its turn, so the part landed elsewhere, or nothing was chosen. The press now keeps the ray, the depth and whether the page was free there (`BenchAim`), for every press on the bench. `APartLandsWhereTheWaitingClickWas` and `AWaitingClickChoosesThePartThatWasUnderIt` cover turning, moving, zooming, the front view, the depth and an opened menu.
- The reason of a refused waiting click stands at that click, also after a key (`ARefusedWaitingClickSaysWhyWhereItWas`).
- The table of deleted and narrowed tests above is complete, and two missing spaces are set.

With them came, from the live page: the name and purpose of every button in the status line, and no empty bar any more (`EveryIconIsNamedInTheHintLine`, `ASwitchedOffButtonSaysWhy`, `NothingFloatsBesideAButton`); every text whole on that line (`TheStatusLineShowsAllItsWords`, `EveryRefusalStandsWholeOnTheHintLine`); and what the machine does after a late answer to Pause (`ALateAnswerToPauseSaysWhatTheMachineDoes`).

Played in Chrome on 26 December 2026 with mouse and keyboard only, on a local Release build, in the angled view:

- Solved from the empty list: "Wait for it", "The domino effect", "Bounce into depth" (from the angle that it now opens with, turned to by hand), "Wind, then release" and "Saved for later".
- A real double-click on Run starts the machine once, and one on "Back to building" leads back once.
- The names of buttons were read on the status line at 1440 × 900 and 1366 × 650; no bar and no tooltip appeared.
- Not met at that commit: in a large machine, taking the strand in hand made one task of 95 to 131 ms. The next commit repairs it; its causes and measurements stand below. The count given then, about 140 parts, was too high: it was about 106.

`9941a1f9`: Informed passed it on content with one Low finding; Blind failed it with one Medium and one Low finding. Repaired in the commit after it:

- A click in the front view counts at the depth that was in use when it was made. An Undo or a `Page Up` that is still under way no longer moves it (`AFrontViewClickKeepsTheDepthInUseWhenItWasMade`; a step of height is the control). Before the repair, its cases for Undo and `Page Up` failed as both reviewers had said.
- Rule 12.2 of [player experience](../../docs/design/player-experience.md#run-undo-and-the-view) says what the Undo key answers on the way back.
- Found while playing P8a: after `Enter`, a number field kept its dark outline when the player clicked on the bench. A press anywhere else now takes the keyboard from the field (`AMouseTypesIntoTheNumber`).
- Found there too: the unit of "Air drag" showed a box, because the font has no raised minus. It reads "1/s" now. The font has every other character of the page's texts and of the units (`TheFontHasEveryCharacterOfThePage`).
- The slow press on a strand, below.

**The slow press on a strand** had three causes, each measured apart with 106 and 173 pale parts. The fading itself took 1 ms.

| Cause | Before | Remedy |
| :--- | :--- | :--- |
| The renderer made a shader at each press, because it had thrown it away with the last pale material. | 57 ms at each press | The bench draws one pale material of each kind from its first picture on, so the shaders exist and stay (`TheBenchAlreadyDrawsEveryKindOfPaleMaterial`). |
| Each part made its own copies of its materials. | 64 ms at the first press | Parts share one pale twin for each material (`PalePartsOfOneKindShareTheirMaterials`). Only a material whose colour is animated is the part's own, and is made pale itself. |
| Looking for places for the marks of crowded points. | 45 to 57 ms at each press | The same search with the same answers, but it ends at the first neighbour that is too near: 6 to 9 ms. |

Measured in Chrome at 1440 × 813 on 26 December 2026, at full speed, on fresh pages in the order before, after, after, before; five presses on each page. Both builds had the same measuring code, which is not in the commit.

| Page, 174 parts | Load | Longest task, first press | Longest task, later presses |
| :--- | :--- | :--- | :--- |
| Before | 12 | 235 ms | 124 to 158 ms |
| After | 13 to 14 | 53 ms | none over 50 ms |
| After | 12 to 13 | none over 50 ms | none over 50 ms |
| Before | 33 to 35 | 212 ms | 129 to 183 ms |

- With 134 parts, on three more fresh pages at load 17 to 29, no press made a task over 50 ms. The first pictures after the first presses began 36, 37 and 42 ms after them.
- So the condition for about 150 parts is met. With 174 parts one first press of three took 53 ms.
- In every run after the repair the second picture began within 73 ms of the press, so the strand is seen within 100 ms.
- `Escape`, which puts the strand away, took 67 to 77 ms before and makes no task over 50 ms now.

Played in Chrome on 26 December 2026 with mouse and keyboard, on these two builds:

- P8 at 1440 × 900: one hold on − takes the depth to −4, where it stops; −1.5 typed; a motor's torque changed and undone; its speed changed during a Run and back at its start value after "Back to building".
- P8a at both sizes: the caret and the dark outline are seen in the depth, in a setting and in a run control, after a digit and in the middle of the number. After a click elsewhere no field shows them; after `Enter` too, since the repair above.
- P8b at both sizes: a rope is cut during a Run. "Rope cut", the level's name, the layer and the atmosphere can be read.
- A reason near the right edge, at both sizes: "These are already connected." stands whole and inside the page.
- Not played, because the page answers too fast by hand: a late answer after a Cancel, and a press during a slow change with the view turned meanwhile. For both the native tests are the proof.

`39a2afb8`: Informed passed it on content with no open finding; Blind failed it with one Medium finding, a fault of the repair of the dark outline. Repaired in the commit after it:

- After a number that cannot be read, the click that ended it was carried out: "-" in the depth and then Run ran the machine, "-" in a battery's capacity and then "Disconnect power" removed the connection, and nothing said that the number was refused. A number that can be read went to the machine at the press and not after the lift. The field had given the keyboard back before the page knew of the press. The page knows of it first now, and takes the keyboard itself (`RunIsNotPressedAfterANumberThatCannotBeRead`, `AClickInThePanelWaitsForTheNumberThatItEnds`). The three faulty cases failed before the repair.

`f92bb528`: both reviewers passed it with no open finding. Merged after it with `40e3c7bc`, which draws a picture only when something in it has changed. The rule holds for this page too:

- The strand in hand and the words at the pointer, the box of the status line, and the strands on the bench are compared with what they were drawn from, and equal ones are not written again. A strand's look is its kind's colour, seen through while it is pale, and its thickness.
- With a still pointer nothing is drawn: with no tool taken, with a tool taken, with the pointer on a point, with a strand in hand, at a point and after a refusal (`ARestingPageIsNotDrawnAgain`). A rope and a belt are drawn again only when they go pale or solid (`RestingStrandsAreDrawnOnlyWhenTheyGoPaleOrSolid`).
- A part keeps a material whose colour is animated while it is pale, so nothing has to tell the writers of colours about another material any more.

`f8c62689`, the merge: Informed passed it on content. Blind found nothing in it, but failed it with one Medium finding in the merged code of the dashed outlines. Repaired in the commit after it:

- Godot's binding keeps no argument of a call alive. In `AddSurfaceFromArrays` it makes two more collections after it has read the first, so a garbage collection can start there and free the lines before the engine has read them. The outlines then disappeared, or the program crashed. `WorkshopArtwork.AddSurface` keeps all three collections until the call is over, for the page and for two helpers of the tests.
- The outlines are due until their mesh has taken them. A picture that fails between them no longer leaves an outline at its old place (`AnOutlineThatWasNotDrawnIsDrawnInTheNextPicture`, which failed before the repair).
- No test shows the collection itself. A second thread that collects all the time brings it about, and Blind also met it once in an ordinary run of a test on `f8c62689`, so a player could have met it too. A test of it would be a matter of chance. The proof is Blind's probe.
- No other call in `ui` and `engine` hands over a Godot collection. Style boxes, fonts, pictures, meshes, materials, names and stored values are handed over a few instructions after they are read, with nothing allocated between.
- `ARestingPageIsNotDrawnAgain` has twelve more moments: the menu, a lesson, the front view, a part with numbers, the words of a button, a number field, the names of points, an undone wire and a paused Run among them. It covers the whole resting page, not a tool alone.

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

The three other tests of the list:

| Deleted test | Covered by |
| :--- | :--- |
| `BothGateChooserRequiresAnExplicitSocketAndCancelDoesNotEdit` | Each of several sockets gets its own wire, only when it is chosen: `StrandTests.EachPointConnectsItsOwnSocket`. Giving up changes nothing: `StrandTests.TheEmptyBenchPutsTheStrandAway`. A wired Both gate survives saving: `BothGateTests`. Undo with nothing left sends nothing: `NumberRowTests` ("There is nothing to undo."). |
| `DirectionalSocketChoicesDeclareDistinctArtworkAndConnectTheirExactPorts` | `StrandTests.EachPointConnectsItsOwnSocket`, on the same part with its own and with unfamiliar socket names, for its three inputs and two outputs. The pictures are gone with the list. |
| `ImpactContactConnectionChoicesPreserveDomainCancelAndOneUndo` | A tool shows and connects only its own kind: `StrandTests.ATakenToolShowsThePointsOfItsKind`, `APressOnAPartTakesItsOnlyPoint`. One step of Undo for each kind, the switch's signal among them: `TwoPointsAreConnectedByPressesAndByADrag`. |

## Publication receipt, 30 December 2026

- **Published:** commit `c310faeb2e000c8ffaaf1c51ee55d9edf32e7abd`, Pages run 52682682981 success, build mark 639342046762310862. SnapshotApproval: not recorded.
- **Live playtest,** 30 December 2026, with a player's controls only: playable, except ropes over a Pulley. Two faults there, both older than this version: a Weight was drawn up by itself during a Run, and moving or turning the Pulley, or sliding the anchor, stopped the bench.
- **Closed by** `90c442eb`, which repaired both; the tool bar passed there ([receipt](spec-rope-creep.md#publication-receipt-30-december-2026)).

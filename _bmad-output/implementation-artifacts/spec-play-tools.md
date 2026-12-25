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

Not in this slice: going on by itself over a pulley, knots, editing a strand ([PLAY-STRANDS](spec-play-strands.md)); lengths. Until PLAY-STRANDS each rope leg is laid by itself, as today, and "Disconnect" and "Cut rope" stay in the parts panel.

## Engine work

None. `ConnectionAdmission` answers what fits: `Offers` for the points that light, `Drop` for a press, `Require` for the commit. The page has no second rule.

## Decisions

1. **The page.** Godot keeps its base size of 1440 × 900 and adds the black bars (`project.godot`, `[display]`; the default aspect keeps the shape). The window's own size takes its place. `ResizeInterface` scales by `max(1, min(w/1440, h/900))`. The camera keeps its height, so a wider window shows more to both sides. The opening view of every lesson must still show every part.
2. **A tool is one value,** `WorkshopConnectionDomain?`, owned by one small class with the strand in hand. Not in `Workshop.cs`, `WorkshopGuidance.cs` or `WorkshopConnections.cs`, which must not grow. Buttons and marks both read `ConnectionKinds`; its words become Rope, Power, Signal and Belt, and its order the order of the keys.
3. **Which tools a lesson shows** is worked out from `connections_allowed` and the declared sockets of its parts, on the bench and in the list: two sockets of the kind that the first part of the one rule lets fit. No new field.
4. **Marks stand on their sockets.** `BenchPoints` was written for points around one selected part, with a list for a full page. Marks closer than 48 units still move apart by its placing. Its list, and `Follow` if nothing uses it, go. Where a part's marks find no room, one mark with their number stands on the part and spreads them.
5. **A press** goes in the order of rule 5 through one function. Pressing a part with the tool taken asks `Drop`. Any press that connects goes through the waiting line of the number rows (`AskToBuild`), so it keeps its place among other presses.
6. **What fits is judged in portions** of at most 8 ms a frame when a strand is taken in hand; if the machine changes meanwhile, the offers start again. A point not judged yet is neither lit nor faded, and a press on it asks `Drop`.
7. **Keys** `1` to `4` do nothing while a number is typed, during Run, or for a tool that is not shown.
8. The status line says what the tool expects, then what was connected: "Connected: Battery to Electric motor." The words on the page say "choose", as everywhere; the pictures say "click" and are not the wording.
9. `BenchPointsTests` and `BenchDrawingTests` name rows of a contract that this one replaces. The rows that still hold are kept under T5 and T9, the others go with the code they test.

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

## Acceptance

Native, on the real page scene and the real engine, at 1280 × 720, 1366 × 650, 1440 × 900 and 1920 × 1080 where a size matters.

- **T1** The page covers the whole window. Every part of every lesson is on the page at the opening view and under no panel. No name in the parts list is cut off, no text is smaller than 13 CSS pixels, and top row, list, Run and Undo do not overlap.
- **T2** Free workshop shows four tools. A lesson without connections shows none. A lesson whose parts can only connect a signal shows Signal alone.
- **T3** Taking a tool by button and by key shows every point of its kind on every part and none of another kind. The button, the key and `Escape` put it away. A digit typed into a number takes none.
- **T4** Battery to motor, motor to conveyor, switch to lamp, weight to anchor: each by two clicks and by one drag, and each from the taking end with the same stored connection. Each is one Undo. The tool is still taken after it.
- **T5** With a strand in hand every point that fits is lit and no other. A part with one fitting point takes a press on its body; the Set/Reset latch shows both and connects neither. A part with none says why and the strand stays.
- **T6** Empty bench puts away the strand and not the tool; the next press on empty bench changes nothing in the machine. `Escape` steps back once each time.
- **T7** With a tool a drag on a part moves nothing. Control: without it the same drag moves the part. The right mouse button turns the view in both.
- **T8** Undo, Run, Remove, Load and another lesson with a strand in hand put it away and do their work; a connection asked for during a save is made after it.
- **T9** Two marks nearer than 48 units can each be pressed, for every delivered part beside every other at 34 units.
- **T10** A selected part shows no rings, arrows or points until a tool is chosen.
- **T11** The offers are stopped between two portions: a press on a point that is not judged connects if it fits and says why if not.

In Chrome on the live site, with mouse and keyboard only: T1 by picture at each size, T4 in the Free workshop, and each lesson with connections solved to its goal. In a machine of about 150 parts the strand shows within 100 ms of the press and no task is longer than 50 ms.

Whole-page changes touch every screen, so one full local round runs at the end.

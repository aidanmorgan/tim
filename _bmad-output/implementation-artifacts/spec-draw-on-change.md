---
title: 'The page draws a picture only when something in it has changed (DRAW-ON-CHANGE)'
type: 'performance'
created: '2026-12-26'
status: 'done'
baseline_revision: '3c6a35e3'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/animation-and-rendering.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
---

# The page draws a picture only when something in it has changed

**Aim.** While nothing on the screen changes, the page draws nothing, so building with many parts stays smooth on a slow computer. A picture never stays old.

**Cause.** The page draws the whole bench again for every frame of the screen. With 142 parts that is about 3,100 drawing calls a frame, also while the player only looks at the bench.

**Changes.**

1. *One place decides.* The project setting `application/run/low_processor_mode` lets Godot draw a frame only when something was written to its rendering server since the last picture. Input, camera, animation and labels go on in every frame, drawn or not. No code of the game asks for a picture, and there is no list of parts.
2. *`low_processor_mode_sleep_usec` is 1.* The browser paces the page. A longer pause would be spent waiting on the page's own thread.
3. *An equal value is not written.* Godot takes every write of a place, a size or a colour for a change. The page therefore compares before it writes, where it writes in every frame:
   - the pose of a body and of a strand's span (`WorkshopPhysicalPresentation.Move`);
   - animated place, size, turn, colour and visibility (`WorkshopVisualBinding`);
   - the arrows and rings of the chosen part (`RotationGizmo`);
   - the ghost of a new part and the marker where it would snap (`WorkshopGuidance`), which are placed in every frame while a part is in hand;
   - ropes, wires and their knots (`WorkshopConnections`);
   - the notice about a slow machine, which is placed only while it is shown.
4. *One mesh for all dashed outlines* (second commit). Each part had a mesh with three surfaces for its outlines on the bench and on the walls: a drawing call each, in two passes. `PlacementShadows` now keeps the dashes of each part as points and colours, and one mesh shows those of all resting parts. The chosen part and the ghost of a new one have a small mesh of their own, so a step of a drag sends only their dashes again. What is dashed is data, a list of lines with their colour, so more lines need no new mesh.
5. *A part counts the changes of its artwork* (`MachinePart.ArtworkChanges`): parameters, bodies, spans and animated properties. An outline is worked out again when the part's place, its visibility, its choice or that count differ. The part's declared size is not enough: a heavier Weight grows and declares no size.

**The danger, and what stands against it.** A picture stays old only where the page itself takes a changed value for an equal one, in the places of changes 3 and 5. Each comparison covers everything that its picture is made from. The table names everything that can change the picture without a new state of the simulation.

| What changes | How it reaches the picture | Proof |
| --- | --- | --- |
| Zoom, camera turn, Reset camera, front view | `UpdateCamera` writes the camera | `WhatThePlayerChangesIsDrawn` |
| Camera keys held | `PanCamera` writes in every frame while a key is held | `AHeldCameraKeyIsDrawnUntilItIsLetGo` |
| Pointer over a button or a row of the list | Godot's own controls | `WhatThePlayerChangesIsDrawn`: on a row and off it |
| A list that glides after a swipe | Godot's scroll container | `AGlidingListIsDrawnUntilItRests` |
| Choosing a part or another one | the ring around it and the handles | `WhatThePlayerChangesIsDrawn`; `TheHandlesAreDrawnWhereAClickTakesHoldOfThem` reads the drawn handles |
| Ghost of a new part | its place, turn and visibility | `WhatThePlayerChangesIsDrawn`: over the bench; `AGhostThatLeavesTheBenchIsNoLongerDrawn` |
| Snap marker | its place and size | `TheSnapMarkerIsDrawnAtTheMouthThatIsNearNow`: at one mouth, at the next, gone; `TheSnapMarkerRingsTheOpeningItMarks`: its size |
| A part in hand over a pointer that rests | nothing | `ARestingPartInHandIsNotDrawnAgain`; Chrome |
| Drag of a part, an arrow or a ring | the part and the handles | `WhatThePlayerChangesIsDrawn`; `TheHandlesAreDrawnWhereAClickTakesHoldOfThem` |
| A part let go whose place or change is still being checked | the part, its opacity | `APartLetGoIsDrawnWhenItsPlaceIsFound`, `APartLetGoIsDrawnWhereTheCheckPutsIt` |
| Arrows, rings or size handles chosen, another zoom or size | the handles | `TheHandlesAreDrawnWhereAClickTakesHoldOfThem` |
| Pale parts of the front view | `PartOpacity` writes their materials, and only when the opacity is another one | `WhatThePlayerChangesIsDrawn`: another depth; `TheFrontViewPalesThePartsAtOtherDepths` |
| Connecting two parts | strands and knots | `WiresAreDrawnWithTheirParts`, `AWireEndsAtThePartsThatAreThere` |
| A point that cannot begin turns faint | the marks are drawn again when a point has been judged | `APointThatCannotBeginIsDrawnWhenItTurnsFaint` |
| A row of the panel shows its strand | the strands' materials: the one that is meant is solid, the others pale | `AStrandIsDrawnWhenItsRowIsPointedAt` |
| Undo, Load, Reset | new or moved parts, strands | `WhatThePlayerChangesIsDrawn`; the two tests of the wires |
| Run and its end | parts, palette, clock | `WhatThePlayerChangesIsDrawn` |
| Animation of parts while building | animated values | `AnAnimatedValueIsDrawnWhenItChanges`: each property that a part declares, and not when the value is the same |
| Labels, warnings, hint, goal | Godot's own controls and their fade | `AHintKeepsFadingInWhileAnEditWaitsForItsAnswer`; the line about a slow machine: `TheSlowLineIsReadableCoversNothingAndGoesWithAPause` |
| Window size, pixel ratio | the engine's web loop forces a picture when the canvas has another size | Chrome |
| The tab is shown again | the browser keeps the last picture | Chrome |
| Lost graphics context | the engine asks the player to reload, as before; this slice changes nothing there | Chrome |
| Textures and materials | loaded in one go before the part is shown; there are no late ones | none of its own |

**Acceptance.**

| | A player sees | Proof |
| --- | --- | --- |
| D1 | While building with nothing moving, nothing is drawn: no picture in ten frames after the last one | native scene test through `RenderingServer.HasChanged`, with parts, ropes and a chosen part; Chrome with 133 and 142 parts |
| D2 | Every row of the table changes the next picture | the tests that each row names; Chrome for the last rows |
| D3 | After each step of a building session the page shows what the page without this slice shows | Chrome: 27 steps, each picture compared with the one before the slice |
| D4 | A machine that runs shows no fewer new pictures than before | Chrome, 133 and 142 parts, at full speed and slowed four times |
| D5 | The dashed outline on the bench fits its part after a drag, a turn, a change of a parameter and Reset | native scene test, one a change |
| D6 | While the player turns the view, every screen frame shows a new picture, for less page work than before. A drag costs no more page work than before | Chrome, 133 and 142 parts, at full speed and slowed four times |

**Measured.** Chrome on the development Mac while other work loaded it (19 to 39), each version twice in turns before, after, after, before. Outlines in one mesh; the second mesh for the part in hand came later and is not in these figures.

| | Before | After |
| --- | --- | --- |
| Turning, slowed four times, 133 parts | 46 to 60 pictures a second, 16 to 22 ms page work each | 60, 11 ms |
| Turning, slowed four times, 142 parts | 44 to 49, 20 to 23 ms | 60, 12 ms |
| Turning, full speed, both | 60, 5.2 to 7.1 ms | 60, 3.6 to 4.3 ms |
| Dragging, slowed four times, 133 parts | 33 to 44, 23 to 31 ms | 42, 23 to 24 ms |
| Dragging, slowed four times, 142 parts | 29 to 32, 32 to 34 ms | 33 to 37, 26 to 30 ms |
| Dragging, full speed, both | 60, 7.5 to 9.7 ms | 60, 6.3 to 8.1 ms |

Turning is clearly faster. For dragging the ranges of 133 parts touch, so no gain is claimed there: about half of its page work is not drawing.

**Older tests changed.**

| Test | What changed | What it still protects |
| --- | --- | --- |
| Snap test in `PalettePlacementTests` | counts the ends of the dashes and not meshes for each part | the outline of the ghost comes and goes |
| `RootArtworkCasts…`, `HiddenAuthoredArtwork…` in `PresentationRouteTests` | read the bounds of the dashes; artwork is moved through the part, as the game does it | the outline is the box around the visible artwork |
| `ScaleDisabledSpan…` in `PresentationRouteTests` | writes the node again after the flag is changed on a live node | a span without scale keeps its size; the game never changes that flag on a live node |
| `TheSlowLineIsReadable…` in `PalettePlacementTests` | also asks where the line stands in its first picture, and in a window of 1366 by 650. The cases with a wider parts list are gone: the panel has one width, which `ThePartsPanelKeepsOneWidthWhateverSettingsItShows` proves, and it had gone back to that width before the test looked | the line is readable, covers nothing and goes with a Pause |
| `AHintKeepsFadingIn…` in `EditBetweenFramesTests` | also asks that each step of the fade is drawn | a hint goes on fading in while an edit waits |

**Repaired after the reviews of `be0e854f`.** The line about a slow machine stood off the page in its first picture: its height was read before its text was broken for its new width. It is now placed in the same picture. The fault is older than this slice, but with fewer pictures the wrong place could have stayed.

**A test that failed once, 26 December 2026.** `AnAnimatedValueIsDrawnWhenItChanges` failed in one of five runs of its class, and the text of the failure was not kept. The test helpers use no real time: every engine frame of a test lasts a sixtieth of a second. What did depend on chance is the garbage collector. When Godot destroys a material it counts that as a change of the picture (`~BaseMaterial3D` calls `material_set_shader`), and the test makes and frees many parts with materials of their own. With a collection forced right before the check that an equal value is not drawn again, the test failed at that check; with the helper that now collects before the bench is drawn to rest, it passed with the same forced collection. This fits the one failure, but it cannot be shown any more that it was the same check. Afterwards the class it is in, 432 tests, ran 30 times one after another on `6f7d9c94` with the whole output kept, at a load of 10 to 43: 0 failed, 0 skipped. The helper collects before the bench is drawn to rest, not after the last of its pictures; if "drawn again" ever fails once more, that is the first thing to change. In the game it means at most one picture more after a collection, never one less.

**D3, 26 December 2026.** Chrome, this slice together with [look up once](spec-look-up-once.md), against the live page `c2dc6485`. All 27 steps show the same picture, 0.000 % of the pixels differ: hovering, a part in hand, removing, dragging, undoing, zooming, turning, the menu, scrolling the parts list, the window's size and pixel ratio, back from another tab, Run and Reset, the front view, Load, and the lost graphics context. In the second after a step this page draws nothing, or 2 pictures after hovering a row; the live page draws 60.

**Tried and dropped: a picture without its depth pass.** The renderer draws every solid mesh twice, first its depth alone and then its colour. The project setting `rendering/driver/depth_prepass/enable` switches the first pass off. In Chrome, while a machine runs, that removes a third of the calls and saves nothing that a player would notice:

| | With the depth pass | Without it |
| --- | --- | --- |
| Drawing calls a picture, 133 and 142 parts | 1,560 and 2,277 | 1,062 and 1,538 |
| All WebGL calls a picture | 16,560 and 22,012 | 12,432 and 16,325 |
| Page work a second, slowed four times, 133 parts | 943 to 968 ms | 990 ms |
| Page work a second, slowed four times, 142 parts | 921 to 969 ms | 926 ms |
| Page work a second, full speed, both | 273 to 317 ms | 250 to 272 ms |
| Graphics time a picture, both | 4.1 to 7.5 ms | 4.8 to 6.8 ms |
| New pictures a second, slowed four times, both | 56 to 60 | 58 to 60 |

The other work on the Mac was 13 to 19 in these runs. The setting stays as the engine has it.

**Required after the merge with honest-loading.** The reviews of that lane found what is left of the clocks that ENGINE-ONE-TICK removed. It is corrected here, because this slice has its own full round:

- [x] `docs/README.md`: the row of the transport document still lists a "clock master" among the workers.
- [x] `engine/gpu/WorkshopTickLoop.cs`: its comment explains the bound of a turn by the clock master's thread and "probe stamping". It keeps the reason that holds today: commands and their answers wait for one turn at most.
- [x] `loadFailed` in both `worker.ts` files: the default `cause = {}` had no caller any more and is removed.

A search of the current sources and documents found no other text about the removed clocks. Dated records stay as they are. The browser tests in `tools/e2e` still read the removed pose ring; they are switched off until the browser phase, which must bring them up to date.

**Not in this slice.** Fewer drawing calls for the parts themselves (instancing), the rest of the work in a drag, the clock's hundredths, which draw a new picture in nearly every frame of a Run, and the first second of a Run.

## Publication receipt, 26 December 2026

`89b3c0b7ff2d9631f0eeba068f0b06bdfc330f9f`, fast-forward from `a2398289`, together with [look up once](spec-look-up-once.md) and the [repair for tabs during an update](spec-honest-loading.md#tabs-during-an-update). Independent SnapshotApproval on that SHA. The full local round ran on `025045cb` and had 2 failures; both are repaired, and their two classes passed whole on `89b3c0b7`. No full round ran on `89b3c0b7` itself. Selected tests: 4,327, 24 and 147 of the game, 28, 382, 140 and 378 of the tools' projects, 280 and 12 Node, 0 failed, 0 skipped. The Pages deployment and the live playtest are pending.

*Known limit.* With several tabs open during an update, `godot.wasm` can be downloaded two or three times ([deferred work](deferred-work.md)).

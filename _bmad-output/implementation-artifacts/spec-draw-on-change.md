---
title: 'The page draws a picture only when something in it has changed (DRAW-ON-CHANGE)'
type: 'performance'
created: '2026-12-26'
status: 'draft'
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

| What changes | How it reaches the picture | Test |
| --- | --- | --- |
| Zoom, camera turn, Reset camera, front view | `UpdateCamera` writes the camera | next picture after each |
| Camera keys held | `PanCamera` writes in every frame while a key is held | next picture while held, none after release |
| Pointer over a button or a row of the list | Godot's own controls | next picture after entering and after leaving |
| A list that glides after a swipe | Godot's scroll container | next picture until it rests, then none |
| Choosing a part or another one | the ring around it and the handles | next picture; the handles stand at the newly chosen part |
| Ghost of a new part | its place, turn and visibility | next picture when the pointer moves, enters the bench and leaves it |
| Snap marker | its place and size | next picture when it appears, moves and goes |
| A part in hand over a pointer that rests | nothing | no picture in ten frames; Chrome |
| Drag of a part, an arrow or a ring | the part and the handles | next picture at each move of the pointer |
| Arrows, rings or size handles chosen | the handles | next picture after each button |
| Pale parts of the front view | `PartOpacity` writes their materials, and only when the opacity is another one | next picture when the depth changes; `TheFrontViewPalesThePartsAtOtherDepths` |
| Connecting two parts | strands and knots | next picture after connecting and after disconnecting |
| Undo, Load, Clear, Reset | new or moved parts, strands | next picture after each; strands and knots stand at the new places |
| Run and its end | parts, palette, clock | next picture after each |
| Animation of parts while building | animated values | next picture while it moves, none when it rests |
| Labels, warnings, hint, goal | Godot's own controls and their fade | next picture after each |
| Window size, pixel ratio | the engine's web loop forces a picture when the canvas has another size | Chrome |
| The tab is shown again | the browser keeps the last picture | Chrome |
| Lost graphics context | the engine asks the player to reload, as before; this slice changes nothing there | Chrome |
| Textures and materials | loaded in one go before the part is shown; there are no late ones | none of its own |

**Acceptance.**

| | A player sees | Proof |
| --- | --- | --- |
| D1 | While building with nothing moving, nothing is drawn: no picture in ten frames after the last one | native scene test through `RenderingServer.HasChanged`, with parts, ropes and a chosen part; Chrome with 133 and 142 parts |
| D2 | Every row of the table changes the next picture | native scene tests, one a row; Chrome for the last rows |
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

**Not in this slice.** Fewer drawing calls for the parts themselves (instancing), the rest of the work in a drag, the clock's hundredths, which draw a new picture in nearly every frame of a Run, and the first second of a Run.

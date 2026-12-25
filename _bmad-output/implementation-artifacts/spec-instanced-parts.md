---
title: 'All meshes that look alike are drawn with one call (ENGINE-INSTANCED-RENDERING, parts)'
type: 'performance'
created: '2026-12-26'
status: 'stopped after measurement'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/animation-and-rendering.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
---

# All meshes that look alike are drawn with one call

**Aim.** A running machine with 142 parts shows a new picture in every frame of a 60 Hz screen on a page slowed four times. That leaves about 12 ms of page work for a picture; it was about 20 ms.

**Cause.** Each mesh of each part is a drawing call of its own, in every pass of the picture: shadows, depth, colour.

| | Meshes of parts | All others | Calls for a picture in Run |
| --- | --- | --- | --- |
| Machine with 131 parts | 475 | 15 | about 1,555 |
| Machine with 142 parts | 722 | 6 | about 2,265 |

**The one rule.** A mesh belongs to a batch by its shape and its kind of material: roughness, visible sides, transparent or not, glowing or not, casting a shadow or not. Which part it belongs to does not matter, and there is no list of exceptions. Place, colour and glow are data of the instance.

All parts of the catalogue use Godot's standard material. Their materials differ in colour, three roughness values, visible sides, transparency, and glow in one part. A mesh whose material the rule cannot express is refused when its package is loaded, with the reason.

**Three decisions.**

1. *An instance leaves its batch without a rebuild.* A batch is a block of numbers whose first n entries are drawn. An instance that is hidden or removed changes places with the last drawn one, and n becomes smaller by one. An instance that appears is added at the end. A batch is made when a construction brings a new shape or kind of material, and grows by doubling. Nothing is built anew because something moves, hides or changes its colour.
2. *Poses are written once for a picture, in one block.* After the page has taken the place between two ticks for this frame, one step goes through the parts that have changed and writes the place of each of their instances. Then each changed batch goes to the engine in one call. A batch without a change is not sent, so a resting machine draws nothing (DRAW-ON-CHANGE). This step is the only writer of what is drawn. The part's own nodes stay what picking, outlines and handles are measured from; they are not drawn.
3. *A batch is drawn whole or not at all.* It has one bound, that of the bench with its surroundings, set once. Parts outside the picture are therefore also sent to the graphics card. The bench fits the picture in nearly every view, and one part more in a batch costs no call. A bound worked out from all instances would cost a pass over the block at each change and save nothing.

**Order of transparent instances.** Within a batch the engine draws in the order of the block. Instances of a transparent kind are therefore written from far to near, by their distance from the camera, when one of them or the camera has moved. Pale parts of the front view and the ghost of a new part take the transparent kind of their material for as long as they are pale.

**Shadows.** They are drawn from the same batches. There is no second path, and none for a batch with a single instance.

**What is deleted.** The per-mesh drawing of parts, and the copies of materials that each part makes for its animated colours.

**Acceptance.**

| | A player sees | Proof |
| --- | --- | --- |
| I1 | Every part looks as before, in Build and in Run, from all sides; clear pipes and pale parts overlap rightly | Chrome: pictures of both machines and of every catalogue part against the page before the slice, looked at |
| I2 | A part that is hidden, removed, brought back or replaced by Load is shown or gone at once, and no other part changes | native scene tests |
| I3 | Moving parts, animated colours, the glow of a lamp and a weight's size are shown at the same place and moment as before | native scene tests that compare the instances with the part's own nodes |
| I4 | Calls for a pass do not grow with the number of equal parts | native test: twice the parts, the same number of batches; Chrome count for 131 and 142 parts, 40 to 50 a pass |
| I5 | The running machine shows no fewer new pictures than before, for less page work | Chrome, both machines, at full speed and slowed four times |

**Measured with a trial, and stopped.** The trial drew all meshes of parts from batches. The mark for going on was a quarter less page work for a picture of a Run, on both machines, outside the spread of the runs without it. Chrome on the development Mac, game ticks 240 to 960, each version in two pages in turns before, after, after, before, two runs without a profiler in each page; the other work on the Mac was 8 to 14.

| Page work for a picture | Before | With batches | Less |
| --- | --- | --- | --- |
| Slowed four times, 133 parts | 14.8 to 16.3 ms | 12.8 to 15.3 ms | 11 %, the ranges overlap |
| Slowed four times, 142 parts | 15.1 to 17.6 ms | 11.0 to 13.0 ms | 25 % |
| Slowed six times, 133 parts | 22.2 to 27.1 ms | 21.1 to 23.0 ms | 10 %, the ranges overlap |
| Slowed six times, 142 parts | 23.4 to 24.8 ms | 17.9 to 19.7 ms | 22 % |

| New pictures a second, slowed six times | Before | With batches |
| --- | --- | --- |
| 133 parts | 37 to 45 | 44 to 47 |
| 142 parts | 40 to 43 | 51 to 55 |

Drawing calls fall from 1,560 to 263 (133 parts) and from 2,277 to 236 (142 parts). With 133 parts all drawing of the scene together is only about 4 of 16 ms for a picture; the game's own C# is more than 8 ms. That share comes first. Batches are worth taking up again when it is smaller, or for machines with many more parts, which were not measured. The colours of the trial were too dark and would have to be repaired.

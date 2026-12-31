---
id: SPEC-bench-edge
title: 'The bench ends where it is drawn: what leaves it tips over the edge and falls'
type: 'feature'
created: '2026-12-26'
status: 'ready for review'
baseline_revision: 'main once it contains ENGINE-RESTING-ISLANDS (a2398289)'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/visual-and-ux-design.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-engine-resting-islands.md'
---

# BENCH-EDGE

## Why

On `975ba16a` balls roll over the visible edge of the bench and roll on, or stand, in empty air. The owner's rule: what is visible is solid, and only that.

**Goal.** A part that leaves the visible board tips over the edge and falls. The board's edge and thickness are solid where they are drawn.

Everything below was read in the code of `a2398289`. Nothing was built or run for it, so times and costs are calculated or open, and are marked so.

## What is there today

| | Declared in | As |
| :--- | :--- | :--- |
| Solid | `engine/gpu/WorkshopPhysicsCompiler.cs`, `Build()` | One static body with a `Plane` at `Y = -0.46`: a half-space without an edge. The 100 m in `ShapeRoutes.PlaneHalfWidth` are only its box in the search tree |
| Picture | `engine/Workbench.cs` | Deck 16.8 x 0.06 x 9.8 m, top at `-0.46`; base 17 x 0.35 x 10 m, top at `-0.525`. Between them 5 mm of air. The base sticks out 0.1 m on every side |
| Picture | `ui/Workshop.cs` | Four studs, balls of radius 0.09 m at (±8, -0.43, ±4.5). They stand 0.12 m above the deck and nothing touches them |

Only the height `WorkshopConstruction.WorkbenchSurface` is shared. All else is written down twice or missing from the solid.

## Decisions

| Point | Decision | Reason |
| :--- | :--- | :--- |
| 1. One piece of data | One list, `WorkbenchSolids`, beside `WorkbenchSurface`: kind, place, size and colour role of deck, base and four studs. The compiler makes one static body with one collider per row; the page draws the same rows. `Workbench.Over`, the corners and the metre marks read the deck's row. The base's top moves up 5 mm to touch the deck | Picture and solid cannot part again |
| 2. Shape | Boxes of the visible size, and spheres for the studs. The plane leaves the compiler | All pairs with boxes and spheres exist; no new kernel. The largest half-width is 8.5 m, and `ColliderDeclaration` admits 16 m in each lane |
| 3. Fast throws | Nothing new | The engine promises that no body up to 64 m/s passes a solid of 1/256 m or more; the deck has 60 mm, the base 350 mm. From below and from the side a ball meets the base first. Today the half-space pushes anything below the bench up |
| 4. After the fall | It falls to the edge of the world, 64 m down, in about 3.6 s, and rests there. This needs [one new law](#the-edge-of-the-world-brakes) | Without it a ball that has rolled is never still |
| 5. What the player sees | It tips, falls and leaves the picture. The status line says once per part: "The Basketball fell off the bench." The Run goes on | Another part may still reach the goal. If it does not, the sentence says why |
| 6. Reset | Puts it back exactly, as every body | Exists |
| 7. Placement | Stays as it is: a part's whole width within ±7 m and ±4 m (`PlacementPose`). Nothing can be put beyond the board or on its rim | 1.4 m and 0.9 m of free rim are enough to see a ball roll towards the edge |
| 8. Old saves | Load as they are. A fixed part beyond the board stays in the air, as any fixed part put at a height does; a loose one falls | Such a save cannot be built with the controls of today. No conversion |
| 9. Camera | Unchanged; it does not follow | The bench is where the player builds. In the opening view a falling part is out of the picture after about 1.3 s (calculated) |
| 10. Goal | Unchanged. It reads captures, signals and breaks. One that was reached stays reached | A fallen ball cannot reach a Receiver |

The sentence is worked out on the page from the committed poses: a loose body wholly below the base's underside. The engine sends nothing new and no part is named in code; the name is the part's display name. Two of a kind: "Basketball 2 fell off the bench", by the rule the status line already has for naming parts, or without a number if it has none. If several fall in one second, the last one stands. The words of a refusal stay until the next press, and the fall is told after them. Once the goal is reached no fall is told.

## The edge of the world brakes

The engine holds a body at ±64 m and takes away the speed that points outwards. `a2398289` lets a body sleep there if it lies still. **A ball that rolled off does not lie still.** It keeps its sideways speed and its spin: in the air, drag acts on speed only, at 0.04 per second for the balls, and nothing acts on spin. So it slides and spins down there until the Run ends, stays awake, and moves the picture's data all the time. The tests of `a2398289` press a ball without spin against the edge and do not show this.

**Law.** In a substep in which the edge holds a body, what is left of its velocity and all of its spin are multiplied by `exp(-h / 0.5 s)`. It holds for each of the six sides and every body, and names no part. From 2 m/s and 10 rad/s a body is below the rest rule's limits after about 3 s and sleeps about two seconds later (calculated). A body drawn inwards is not held and not braked.

It stands in `PositionEdge`, and Physics Core §7, row Position, says it first. The value 0.5 s is a choice: short beside a Run of 30 s, long enough that nothing stops within one picture.

Rejected:

- **Taking the body out of the calculation.** Ropes, belts, sensors and Reset would all need an answer for a body that is gone.
- **An invisible floor below the picture.** It is solid and not visible, and a ball that spins on one point does not rest there either (`ENGINE-SPIN-REST`).

A part tied to the machine by a rope or belt hangs from it over the edge and never reaches the edge of the world. That is right.

## Cost

A box costs more than the plane: a box on a box is a search over 15 axes and a clipped face, against eight corners. On the other side the plane met the search box of every part, also of those far above it. Sleeping parts cost nothing in either case.

The limit: a moving machine gets no more than a tenth slower. The plane does not come back.

**Far edges.** The board alone made the machine of 142 parts 54 % slower. The cause was not the search over 15 axes but the fine search for the point of a box edge nearest a ring, tube, frustum or cylinder: every pair searched all twelve edges, also bench edges metres away. So this slice also changes the contact search, for every box and every such part: an edge farther away than any contact of the tick can be is left out. The bound stands in [Hollow SDF Geometry §3](../../docs/design/hollow-sdf-geometry.md#pair-rules), Far edges. It changes no contact: 60,000 random poses and three machines gave the same contacts and places in every digit with it and without.

**Measured** on 30 December 2026, `e186d760` against `40e3c7bc`: processor time per tick over the first two seconds and from 10 to 12 s, median and range of ten runs a side, taken in turns.

| Parts | Moving before | Moving now | At rest before | At rest now |
| :--- | :--- | :--- | :--- | :--- |
| 33 | 0.57 ms (0.44 to 0.77) | 0.59 ms (0.48 to 0.69) | 0.45 ms | 0.44 ms |
| 131 | 3.96 ms (3.73 to 4.10) | 3.09 ms (2.78 to 3.67) | 0.82 ms | 0.82 ms |
| 142 | 3.51 ms (3.08 to 3.79) | 3.59 ms (2.91 to 3.74) | 0.61 ms | 0.53 ms |

The machine of 133 parts could not be measured: its save has no Run length and is refused. The one of 33 parts takes its place.

**The end of a cylinder on a box.** The table above gives means over two seconds, and they hid a slow half second: in ticks 30 to 89 the machine of 142 parts took 128.1 ms against 91.4 ms, 40 % more, because a cylinder that leaned by a degree was held at four or more points of its rim, one of them sometimes twice, where the plane had held it at one to three. The end now asks the deepest point of its rim and those 90, 180 and 270 degrees from it, as the plane does, in place of nine samples. Corners of the box and crossings of its edges with the rim stay.

The limit is therefore read per window: no 30 ticks (0.25 s) in which the plane's side needs over 1 ms per tick may take more than a tenth more, in processor time or in instructions. Measured on 30 December 2026 against `90c442eb`, 600 ticks, four timed runs a side in turns, windows starting at every tick:

| Parts | Dearest window, time | Dearest window, instructions | Ticks 30 to 89, time | All 600 ticks, time |
| :--- | :--- | :--- | :--- | :--- |
| 131 | +3.6 % | +2.5 % | -1.6 % | -29.5 % |
| 142 | +3.9 % | +3.7 % | +2.0 % | -31.1 % |

Below 1 ms per tick the machine of 131 parts takes up to 24 % more, 0.06 ms per tick, from tick 480 on: there 10 to 12 bodies are still awake on the plane and 14 to 21 on the bench, and they touch more. A single pair of a cylinder and a box is still dearer than one of a cylinder and a plane.

## Who is affected

**Lessons.** All given and answer places in `content/puzzles.json` were checked: none lies beyond ±7 m or ±4 m, and none below the bench. Not one lesson has to be changed for its places. In Runs of 29 s with the stored answer, at each of the three precisions, no lesson drops a part off the bench and every one reaches its goal. `LaunchLessonSolveTests` replays the stored answers.

**Saves.** No committed save with a part beyond the board was found; the binary fixtures were not decoded. Players' own saves are in their browsers.

**Tests.** A pattern search found at least 127 places in 30 test files where a part is created beyond the board, and `NoFixedCapacityTests` calculates more. Most are fixed parts in the air, which stay where they are.

| Group | Where | What to do |
| :--- | :--- | :--- |
| Loose parts that start beyond the board: at least 37 | `SignalRouteTests` 23, `SignalNodeNetworkTests` 3, `InteractionTargetTests` 2, `MemoryGuardTests` 2; one each in `ElectricalNand`, `ElectricalNor`, `ElectricalOr`, `ElectricalXor`, `HoldTimer`, `ShownTicks` and `WorkshopPhysicsEngineTests` | Those that fall onto a switch or into a Receiver need no bench. Any that needs ground moves onto the board |
| Rows of parts past the edge | `NoFixedCapacityTests` | Unchanged. Its tests check numbers, Reset and saving, which need no ground under the parts |
| Tests that find the bench by its `Plane` | `CompoundMassAndRollingTests` 315, `WorkshopBumperTests` 192, `PackageRuntimeParityTests` 89 and 836, `ClutchGeneralityTests` 333, `WeightTests` 611 | Ask for the bench's body |
| Balls that roll far on the real bench | `PlayRun.RollsOffARamp` in the Soccer ball, Pool ball and Cannonball tests; rolling cases in `WeightTests`, `ConveyorTests`, `WorkshopPhysicsEngineTests` | The ramp's balls go at most 7.6 m in the four seconds measured (calculated without friction), and the edge is at 8.4 m. The others: see in the round |
| Law tests with a plane of their own | `WorkshopPhysicsLawTests` and others | Unchanged. `Plane` stays a shape of the engine, as Physics Core lists it |

No wide floor is kept for tests of the real bench.

## Acceptance

What a player sees, in the angled view, with human controls only:

1. A ball that rolls over any of the four edges tips over it, falls and leaves the picture. The status line names it. *Control:* a ball that stops 0.5 m before the edge lies there, and no sentence comes.
2. A Domino pushed over the edge stays while its middle is over the board and tips when it is past it.
3. A ball that meets a stud is turned aside.
4. After `Reset` the fallen part stands where it was built. The second Run goes like the first.
5. In the large machine of `close-edge.png` no ball stands or rolls in the air.
6. Each lesson's stored answer still solves it.

## Tests

| Test | Expected | Control, and the defect it catches |
| :--- | :--- | :--- |
| A ball rolls at 1.5 m/s over each edge | One second after its centre passes the base's edge it is below the base's underside | The same ball at 1.5 m/s along the middle is at deck height: a bench without solid, or without edge |
| A box at rest with its centre 0.05 m inside, and 0.05 m outside, the deck's edge | Stays; falls | Each is the other's control: a wrong size |
| A ball at 40 m/s at the side of the base, and from below at its middle | Never past it; turned back | The same throw 1 m below the base goes on freely: a half-space, or a tunnel |
| A ball that leaves the bench with 2 m/s and 10 rad/s | Asleep within 12 s; sleeping work as in the machine without it | A ball that spins in free air, not at the edge, keeps its spin: a brake that acts everywhere |
| The two edge tests of `a2398289` | A sleeper whose load turns wakes and moves off; one drawn inwards never sleeps | The slide of the first is worked out anew from the law |
| Solids and picture | For each row of `WorkbenchSolids` the compiled collider has its place and size | A second list |
| Fallen sentence | Once per part, by display name; gone after Reset; of two parts the later stands | A part on the bench, and one hanging over the edge by a rope, give none |
| Fallen sentence and other words | None after the goal is reached; after a refusal only with the next press | The same fall before the goal is told: news over the words the player needs |
| A ring and a cylinder at a box edge | A contact 1 mm inside the margin and none 1 mm outside; thrown at an edge, slow, fast and turning, they stop where they touch; over an edge they rest; a ring stays on a thin pole | The same throw beside the edge goes past: an edge left out that is within reach |
| A cylinder clear of a thin board, 3 mm in it, and standing through it (`CylinderDepthTests`) | No contact beyond the margin; the depth never contradicts the distance; the shorter way out, the same way all along it | Each is the others' control: a board that pushes a cylinder that is clear of it, one that loses it, or an edge that pushes it back in |
| A rod through the side and a flat end of a round board; a post between two samples of a rim | A contact whose depth and way free the two | The clear poses of the row above: no contact |
| A Weight's body and two thin discs cut by a board's edge at 105 leans and ways in | They come free without turning back, by no more than twice the shortest way; a Weight up to 50 mm deep, a disc up to three quarters of half its thickness | An edge that pushes the cylinder back in |
| A cylinder's end on a box (`CylinderEndOnBoxTests`): leaning by a degree, flat, over an edge or corner, rocking through upright | Held at each place once and only within reach; flat, at four places round the rim and at rest; tips where its middle passes the edge; no swing higher than the one before | Flat against leaning, and middle inside against outside: a place counted twice, a rim held on one side only, energy when the deepest point changes sides |
| 400 Weights that tip over the edge | Their speed changes by more than gravity gives only where a solid of theirs can have touched the bench | The touches on the bench: a jerk from nothing |

Because the shared scene changes, one full local round runs, once, at the end.

**The round, on `0954b0e6`:** 11,941 tests in 41 min, 0 skipped, 1 failed. `SelectionTests.AreaTableMatchesEngineUiAndScenes` found `ui/WorkshopFallenParts.cs` missing from `ImpactRules.AreaFiles`; the commit after it adds that entry. The round is not repeated: the table only chooses which browser tests a change affects, and only the test projects of the tools and the coverage tool refer to `tools/E2eRunner`; no project of the game, the page or the engine does. The whole `E2eRunner.Tests` project, which holds the one test class that reads the table, runs again on the entry.

## Order

After ENGINE-RESTING-ISLANDS. It needs no slice of the page. Three steps in one publication, each a commit, with the repairs of the review after them: the brake at the edge of the world, the far edges, the board. With the board first, every ball that falls would stay awake and every ring on the bench would be dear.

It touches the contact search (`HollowContactQuery`, `WorkshopCollisionKernels`), `WorkshopConstruction`, `WorkshopPhysicsCompiler`, `CompiledIdentityMap` (one identity per solid), `PositionEdge`, `Workbench`, the drawing of the bench and the status line. `Workshop.cs` gets shorter, since the studs leave it. The design changes first: Physics Core §7 Position, and Workbench in the visual design, which so far names neither base nor studs as solid.

**It deletes** the plane of the bench with its identities, the four studs in `Workshop.cs` and the two boxes in `Workbench`.

## Open

- For the owner: nothing.
- Rest on a box in place of the plane: as calm. In the machines of 33 and 142 parts as many bodies sleep after 12 s as on the plane, 14 and 60; in the one of 131 parts 68 in place of 69, with two parts off the bench. In the one of 142 parts the last bodies fall asleep after 1.85 s, against 1.8 s on the plane; before the repair of the cylinder's end it was 2.3 s.
- Not looked at in a browser: whether a body at the edge of the world, 64 m down, can be seen. Calculated, it is far outside the opening view, but inside the picture at the farthest zoom of an upright phone when the player looks down steeply.

## Publication receipt, 31 December 2026

- **Published:** commit `9fb885f3d3e31383985aa9f1305bfbb1ad822f34`, Pages run 52784743683 success, build mark 639342439158068954. SnapshotApproval: not recorded.
- **Live playtest: PASS**, 31 December 2026, with a player's controls only: a ball over each of the four edges, parts near and half over the edge, lying cylinders, Toy cannon and Pinball bumper, four lessons, the Balloon and two large saved machines. No page or console error.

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

The sentence is worked out on the page from the committed poses: a loose body wholly below the base's underside. The engine sends nothing new and no part is named in code; the name is the part's display name. Two of a kind: "Basketball 2 fell off the bench", by the rule the status line already has for naming parts, or without a number if it has none. If several fall in one second, the last one stands. The goal's sentence always wins over it.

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

Measure once, before and after, on the machines of 131, 133 and 142 parts that the playtest and speed lanes use: time per tick while it moves, and after it has come to rest. If the moving machine gets more than a tenth slower, report it to the coordinator before publication. Do not bring the plane back.

## Who is affected

**Lessons.** All given and answer places in `content/puzzles.json` were checked: none lies beyond ±7 m or ±4 m, and none below the bench. Not one lesson has to be changed for its places. Whether a ball rolls off during a lesson can only be seen in a Run. The likely ones are "Wait for it", "Wind, then release", "Saved for later", "The domino effect" and "Spring forward", each after its ball has done its work. `LaunchLessonSolveTests` replays the stored answers and decides.

**Saves.** No committed save with a part beyond the board was found; the binary fixtures were not decoded. Players' own saves are in their browsers.

**Tests.** A pattern search found at least 127 places in 30 test files where a part is created beyond the board, and `NoFixedCapacityTests` calculates more. Most are fixed parts in the air, which stay where they are.

| Group | Where | What to do |
| :--- | :--- | :--- |
| Loose parts that start beyond the board: at least 37 | `SignalRouteTests` 23, `SignalNodeNetworkTests` 3, `InteractionTargetTests` 2, `MemoryGuardTests` 2; one each in `ElectricalNand`, `ElectricalNor`, `ElectricalOr`, `ElectricalXor`, `HoldTimer`, `ShownTicks` and `WorkshopPhysicsEngineTests` | Those that fall onto a switch or into a Receiver need no bench. Any that needs ground moves onto the board |
| Rows of parts past the edge | `NoFixedCapacityTests` | Dominoes and gates that stand on the bench move onto the board or get closer rows; its subject is the number, not the place |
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
| Fallen sentence | Once per part, by display name; gone after Reset | A part on the bench, and one hanging over the edge by a rope, give none |

Because the shared scene changes, one full local round runs, once, at the end.

## Order

After ENGINE-RESTING-ISLANDS. It needs no slice of the page. Two commits in one publication: first the brake at the edge of the world, then the board. The other way round, every ball that falls would stay awake.

It touches `WorkshopConstruction`, `WorkshopPhysicsCompiler`, `CompiledIdentityMap` (one identity per solid), `PositionEdge`, `Workbench`, the drawing of the bench and the status line. `Workshop.cs` gets shorter, since the studs leave it. The design changes first: Physics Core §7 Position, and Workbench in the visual design, which so far names neither base nor studs as solid.

**It deletes** the plane of the bench with its identities, the four studs in `Workshop.cs` and the two boxes in `Workbench`.

## Open

- For the owner: nothing.
- Not known without a Run: the cost, which lessons drop a ball, how calmly parts rest on a box in place of the plane, and whether the farthest zoom shows a body at the edge of the world.

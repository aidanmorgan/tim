---
title: 'The page and the worker no longer repeat bookkeeping that never changes (ENGINE-SPEED-1)'
type: 'performance'
created: '2026-12-25'
status: 'in-review'
baseline_revision: '8c5b9f3a'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/docs/design/worker-transport-and-lifecycle.md'
---

# Engine speed 1

**Aim.** Complex machines run without slowdowns. A machine of 131 powered parts runs at about a quarter of real speed in Chrome: the worker takes 38 ms a tick, where 8.33 are allowed, and the page 31 ms a frame. Much of that is bookkeeping done again and again with the same answer. This slice removes it. What the simulation computes does not change.

**Causes and changes.**

1. *The page asks every animated value once for each part, twice a frame.* `DeclaredPresentationIndex` keeps the installed machine's animated values, with their samples that wait to be drawn, by part. It is built when a machine is installed and replaced with it. A frame reads each part's own values. It also knows whether any part's visibility is still to be told to the Animation worker, so a frame in which nothing was shown or hidden looks for nothing and sends nothing.
2. *Every read of a table's place in the world adds up all tables before it.* `PhysicsWorldLayout` computes its offsets once, in its constructor, and cannot be changed or copied with other counts. The counts are a record of their own, `PhysicsWorldCounts`. To get another shape, a caller changes the counts and builds a new layout from them. So offsets can never belong to another shape. A reader of one row is given the layout, so the readings of a tick do not build one for each part. Two shapes are compared by their counts. A shape that no array can hold is refused when its layout is built.
3. *The library's sort and search reach their comparer through Mono's interpreter in the compiled worker.* `Ordering` holds the tick path's own sort, generic over a struct comparer, and its search. Equal items keep their order. The candidate pairs are sorted by one packed key.
4. *Every contact point is measured against its own solid, also when no other solid could bury it.* The substep's manifolds are indexed by body. The distance is measured only when a neighbour of the same surface with a nearer contact exists.
5. *Each friction block walks all rows of its island behind its first one to find the one to three that are its own.* The island kernel links the rows of each block once before a sweep. The blocks find the same rows in the same order.

| Row | Acceptance | Proof |
| --- | --- | --- |
| R1 | A frame's visits of animated values grow with the values, not with parts times values, and a frame in which nothing changed sends nothing (architecture guard: the work itself has no other observable) | `DeclaredPresentationIndexTests.AFrameVisitsEachAnimatedValueOnceHoweverManyPartsThereAre` |
| R2 | A part that is hidden stops, and resumes when it is shown again; its neighbour goes on | `DeclaredPresentationIndexTests.AHiddenPartStopsAndResumesWhileItsNeighbourGoesOn` |
| R3 | Several parts hidden in one frame are each told to the worker, one after another | `DeclaredPresentationIndexTests.PartsHiddenTogetherAreEachToldToTheWorker` |
| R4 | After parts are added, removed and brought back, and after Run and Reset, each part draws its own value and a removed part none | `DeclaredPresentationIndexTests.EachInstalledMachineDrawsItsOwnPartsAndNoEarlierOnes` |
| R5 | Every table starts where the tables before it end, for varied counts and for counts changed by `with`; equal counts are equal shapes | `PhysicsWorldLayoutTests` |
| R6 | A shape that no array can hold is refused | `DemandSizingLifecycleTests.PhysicalBackingGrowthUsesCommonDefaultWatermarkAndSaturatesWithoutHugeAllocation` |
| R7 | The sort and the search answer as the library's do: empty, one item, ties, sorted, reversed and random input | `OrderingTests` |
| R8 | A contact inside a joint of two solids that lie flush is no edge; without the neighbour the same contact stays | `InternalFeatureTests` |
| R9 | A part hidden before Run, Pause or Reset moves again when it is shown after it, before or after the next frame, also when the change reaches the worker only after the command | `DeclaredPresentationIndexTests.APartHiddenBeforeACommandMovesAgainWhenItIsShownAfterIt`, `.AChangeThatReachesTheWorkerAfterACommandLeavesThePartRight` |
| R10 | A friction block brakes with its own rows only, wherever they stand and whichever the pass admits; the sweep's visits grow with the friction rows and it allocates nothing once warm | `CoulombBlockTests` |

The existing behaviour tests cover everything else that the simulation does.

**Out of scope.** The solver, the narrowphase, the rule for rest, drawing, and the clock and the moment that is drawn (`engine-one-tick`). Sorts of contact points in `ContactRowAssembly`: their order leaves ties, which another sort may answer differently, and they cost 0.9 % of the worker's busy time with 131 powered parts and 0.6 % with 142 standing parts. The layouts that readers of whole tables still build: 87 for each tick, the same for four machines (ENGINE-TICK-ALLOCATION). With 131 parts a tick allocates 1,320 KB; before this slice it allocated 1,398 KB, and 1,510 KB while each row's reader still built its own layout.

---
title: 'Faults that stop play: curved parts that cost a tick, and refusals that say nothing (PLAY-FAULTS-1)'
type: 'bugfix'
created: '2026-12-24'
status: 'in-progress'
baseline_revision: '92ccdcc6'
review_loop_iteration: 0
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/hollow-sdf-geometry.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/docs/design/worker-transport-and-lifecycle.md'
warnings: []
deferred: []
---

<intent-contract>

## Intent

**Problem:** Ordinary machines stop soon after Run with "The GPU simulation stopped: Capacity." Playtests saw it with a Weight near a pipe bend, a Weight over a Funnel, and a ball loaded into the Toy cannon. The worker stops a Run that falls more than 100 ms behind.

**Approach:** One commit per cause, in this order. No stall limit or capacity is raised, no part is special-cased and no collision shape is coarsened.

## Fault 1: hollow pairs

**Cause.**
- The world box of a torus segment covered its whole revolution. A quarter bend's box reached 2.2 m past its material on two sides, so a Weight in empty space beside or below it was a candidate pair.
- The hollow-hollow surface search measured all 33 × 33 points of every face and refined every minimum, however far apart the solids were: 65,340 points a tick for a Weight and a bend.

**Fix.**
- A torus's box is its extent along each world axis over the swept material.
- The search leaves out a patch only when its centre's distance, less the patch's half extents, exceeds the pair's margin. A distance changes by at most the length moved, so nothing left out can be within the margin. The margin already includes closing speed and rotation over the substep.
- The per-tick count of points measured and minima refined joins the solver diagnostics.

**Tests.** Each was seen failing without the fix, except the Wound spring case of the last row, added afterwards: its unfixed cost was measured (65,340 points and 1,416 refinements a tick, about ten times the test's limit) but the test itself was not run against the old code.

| Row | Proof |
| :-- | :-- |
| The box holds the material and nothing far beyond it, for six sweeps at four attitudes | `HollowBoundsTests.ArcBoundsHoldTheMaterialAndNothingBeyondIt` |
| The search finds the same contacts as one that leaves nothing out | `HollowSurfaceSearchTests.ASearchFindsEveryContactWithinItsMargin` |
| A Weight clear of a bend costs no surface search | `HollowSurfaceSearchTests.AWeightClearOfACurvedPipeCostsNoSurfaceSearch` |
| A Weight that meets a curved part is held by it, at a bounded cost | `HollowSurfaceSearchTests.AWeightThatMeetsACurvedPartIsHeldByIt` |

**What a player sees.** A Weight beside, below or above a curved part no longer stops the machine. Contacts are unchanged.

## Fault 1b: a ball resting in a chamber

**Cause.** The shared material sweep subdivides the first solid's whole surface before it looks at the second, so a ball resting a contact tolerance from the chamber's boundary costs milliseconds per question although the two plainly overlap.

**Fix.** Test one centre point of each patch on both solids before subdividing. A point inside the other solid already proves the overlap, so no answer changes. The tick's region query points join the solver diagnostics.

**Tests.** Both were seen failing without the fix (509,640 points in one tick for the loaded cannon).

| Row | Proof |
| :-- | :-- |
| A ball resting in a region is found after a few points; a ball outside is clear | `MaterialSweepTests.ABallRestingInARegionIsFoundAtOnce` |
| A Basketball at rest in an upright cannon costs little in every tick; one dropped beside it costs nothing. On its way in, one tick still takes 6,706 points, which the next commit covers | `CannonIntegrationTests.ALoadedBallCostsLittleToFind` |

**Not covered here.** A ball just clear of a region still divides the whole surface (0.25 mm from an end face: 28 million points). Its fix is the next commit.

**What a player sees.** Loading a ball into the Toy cannon no longer stops the machine.

## Fault 1c: one pause ends a Run

**Fix.** Designed separately with the coordinator before any code.

## Fault 2: a refused placement says nothing

**Cause.** A click where the part would reach outside the bench returns without a message.

**Fix.** Show the existing outside-the-bench refusal.

## Boundaries

- The engine names no part. Closed sets stay enums and values stay `f32`.
- One full solution round, on the final commit, after review.

</intent-contract>

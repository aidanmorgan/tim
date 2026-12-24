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
- The per-tick count of distances measured joins the solver diagnostics.

**Tests.** Each was seen failing without the fix, for these reasons:
- The three rows of `ASearchFindsEveryContactWithinItsMargin` failed only because nothing was left out (their precondition). They found the right contacts before and after, so they guard the fix and do not show the fault.
- The bend and Funnel rows of the last test first failed under an earlier limit. All three rows were later run with nothing left out: 79,350 distances in the worst tick for the bend, 94,810 for the Funnel and 290,973 for the Wound spring. Each row's limit is half its own figure.

| Row | Proof |
| :-- | :-- |
| The box holds the material and nothing far beyond it, for six sweeps at four attitudes | `HollowBoundsTests.ArcBoundsHoldTheMaterialAndNothingBeyondIt` |
| The search finds the same contacts as one that leaves nothing out | `HollowSurfaceSearchTests.ASearchFindsEveryContactWithinItsMargin` |
| A Weight clear of a bend costs almost no surface search | `HollowSurfaceSearchTests.AWeightClearOfACurvedPipeCostsNoSurfaceSearch` |
| A Weight that meets a curved part is held by it, at a bounded cost | `HollowSurfaceSearchTests.AWeightThatMeetsACurvedPartIsHeldByIt` |

**What a player sees.** A Weight beside, below or above a curved part no longer stops the machine. Contacts are unchanged.

**Accepted.** A Weight falling into a bend's mouth still takes 10.5 ms in its worst tick (native, loaded Mac). At a margin of exactly 0 rounding can drop a supporting pair (2 of 21,381 in review, older than this change). Only the check for overlapping starts and placements uses 0. It refuses a start when the deepest witness or any found pair lies deeper than its slop, so a dropped pair could matter only if it were deeper than every witness; in all 21,381 contacts of the review, the two dropped pairs included, the deepest gap was right, so the overlap answer does not change.

## Fault 1b: a ball resting in a chamber

**Cause.** The shared material sweep subdivides the first solid's whole surface before it looks at the second, so a ball resting a contact tolerance from the chamber's boundary costs milliseconds per question although the two plainly overlap.

**Fix.** Test one centre point of each patch on both solids before subdividing. A point inside the other solid already proves the overlap, so no answer changes. The tick's region query points join the solver diagnostics.

**Tests.** Both were seen failing without the fix: the loaded cannon with 509,640 points in one tick, and `ABallRestingInARegionIsFoundAtOnce` only with the region asked first (the ball first was already quick).

| Row | Proof |
| :-- | :-- |
| A ball resting in a region is found after a few points; a ball outside is clear | `MaterialSweepTests.ABallRestingInARegionIsFoundAtOnce` |
| A Basketball at rest in an upright cannon costs little in every tick. Replaced in fault 1c by a test of the whole drop for three balls at two angles | `CannonIntegrationTests.ALoadedBallCostsLittleToFind`, then `ABallLoadedIntoARaisedCannonIsFoundAtLittleCost` |

**What a player sees.** Loading a ball into the Toy cannon no longer stops the machine.

## Fault 1c: a near miss costs without limit

**Cause.** To prove two solids clear, the query divided both surfaces until every piece was farther away than its own size. The nearer they lay, the more pieces: a ball 0.25 mm above a chamber's end took 28 million points (0.8 s), and one 0.201 mm above it 11 billion (over 8 minutes). A Baseball on its way into a cannon at 60° took 84,536 points in one tick.

**Fix.** The rule is in Physics Core section 3.3 item 2.
- A sphere is decided by one distance from its centre, or by the least distance from its path when it moves.
- A pair with a direction along which the two stay apart is clear at once. This decides flat faces near each other.
- Otherwise only one surface, the smaller, is divided, widest piece first. Solids that meet, neither inside the other, each have surface within the margin of the other, so one surface decides; a solid wholly inside the other is found by the centre points asked first. The order of asking changes no answer reached within the limit; at the limit two surfaces of equal size may still be divided differently.
- A question measures at most 16,384 points. For "is this body in this region?" a stopped search has shown that no point of the divided surface lies 10 mm inside the other solid, and that graze is clear. A shot's exit sweep stays cautious: unresolved, and the shot is refused.
- An exit sweep of many pairs stops at its first pair that is not clear, and its points are counted (`ExitSweepPoints`).
- Found while testing fault 1: a fan did not push a curved part sampled exactly at its arc's centre, because a reach of 0 meant "no samples". No samples is now its own value.

**Measured** (points, one question): a 0.3 m box through a 0.48 m bore 73,896 before and 9,408 after; a 0.42 m cylinder through a 0.65 m pipe 21,792 and 2,756; over 1,500 random box, cylinder and hollow pairs near a region at most 5,621, none unresolved and none changed by the order of asking. A loaded Weight's worst tick is about 7 ms.

**Known limit.** A 0.42 m cylinder shot 4 m through a 0.48 m bore, 60 mm of clearance all round, still reached the limit, so that shot would be refused. Fault 1e removes this.

**Tests.** Seen failing against the committed search: the near-ball rows, the four boundary rows, the graze test and the cannon rows at 60° (10,691 to 84,536 points in one tick against 5,000). The fan row at the arc's centre failed before its repair. The upright cannon rows, the presence rows and the at-rest rows pass before and after: they guard the new limit's answer.

| Row | Proof |
| :-- | :-- |
| A ball 1, 0.25 and 0.201 mm from a region's end, side and edge is clear and one at 0.199 mm meets it, still or passing | `MaterialSweepTests.ABallNearARegionIsDecidedAtLittleCost` |
| A box or cylinder just outside a region is not in it and one 20 mm in is, whichever is asked first | `MaterialSweepTests.ABodyAtARegionsBoundaryIsDecidedWhicheverIsAskedFirst` |
| A question stopped at its limit leaves out only a graze, and a sweep stays unresolved | `MaterialSweepTests.AQuestionStoppedAtItsLimitLeavesOutOnlyAGraze` |
| A chamber and a sensor see a body that reaches inside and not one 1 mm short | `RegionPresenceTests.ABodyIsInARegionOnlyWhenItReachesInside` |
| A box and a cylinder at rest against a chamber's wall or under its exit read ready and fire | `RegionPresenceTests.ABodyAtRestInAChamberIsReadyAndFires` |
| A Basketball, Tennis ball and Baseball dropped into a cannon at 60° and 90° are reported, at little cost in every tick. A ball beside the cannon is not free either: the cannon's own colliders lie in its chamber's box and are asked about | `CannonIntegrationTests.ABallLoadedIntoARaisedCannonIsFoundAtLittleCost` |
| A fan pushes an arc sampled at and near its centre, metres from its material | `SpatialQueryTests.AFanPushesACurvedPartSampledAwayFromItsMaterial` |

**What a player sees.** Loading any ball into the Toy cannon, or stopping just short of a sensor, no longer stops the machine.

## Fault 1e: what the review of 1c found

**Causes and fixes.**
- **The seat test had no limit.** Whether a load lies inside a chamber was decided by dividing the load's surface, uncounted. The barrel's radius equals the chamber's, with 1 mm of allowance, so a load touching the wall was always near the boundary, and one that touched it exactly was "unresolved". Distance from an axis is convex, so a solid reaches farthest on a corner or a rim. The seat test now takes that farthest reach, in a fixed number of steps, for every shape and attitude. It always decides, so the third answer and its type are deleted.
- **A shot past a parallel post** was allowed or refused by the side on which the post stood. The way from one centre to the other, across each solid's axis, is now also tried as a direction that keeps the two apart.
- **A load near the wall of a hole it passes through** was refused: a Weight entering the Straight pipe 20 mm from its wall, and a 0.42 m cylinder through a 0.48 m bore. The same farthest reach decides these: a solid that stays inside the hole's radius is clear.
- **A sensor counted a body whose overlap was unresolved.** It now counts only a body found to overlap, as a chamber does.

**A region question at the limit.** When an undecided piece is wider than 10 mm, a real overlap that deep may have been missed, and a chamber reads `GeometryUnresolved` and refuses the shot. The limit as a size:
- A ball is always decided. So is any body when it or the region is at most a cube of 0.57 m a side, or another shape that takes as few points. An overlap missed there is less than 10 mm deep.
- When both are larger, a sensor could miss a body without a sign. Admission refuses that pair with `ResidenceRegionTooLarge`. The size is a worst case: most larger pairs would be decided too.
- No shipped part asks a sensor this question. The one shipped sensor, the Receiver's, checks whether a ball's centre is inside. In the probe, 2,000 random poses of every solid of every shipped dynamic part, at the ends of each setting's range, against the Toy cannon's chamber and against the Receiver's box, which is harder than its real rule, gave no unresolved answer.

**Shots.** Every shipped dynamic part, at the ends of each setting's range (a Weight at eight masses), was put into the Toy cannon at 0°, 60° and 90° before this change. No chamber and no shot read unresolved: every load, while seated, had a clear way out, and those still seated when the shot was asked for were fired. The others were the wrong size, jammed across the barrel, or balloons that floated out first.

**Measured** (native Debug, loaded Mac): a Weight of 2.9 to 5.2 kg dropped into a barrel takes a median of 1.1 to 1.8 ms a tick at 90°, and 1.5 to 6.3 ms at 60°, where it jams across the barrel. The medians before this change were the same within the spread between runs, so the review's estimate of up to 470,000 points a question was not reproduced in play. Single ticks of 30 to 240 ms occurred before and after. Two runs of the same work had them at different ticks, so they look like load on the Mac.

**Work of the slow ticks** (native, d10ab970, three runs of each machine): every tick did the same work in all three runs, in distances, region points, contacts, pairs, solver rows and solves. That holds for all 480 ticks of a Weight of 2.9, 4.5 and 5.2 kg at 60° and 90°, and for all 1,500 of a machine of 34 parts. A slow tick was fast in the other runs: 29.0, 0.9 and 0.9 ms for tick 43 of the 2.9 kg Weight at 60°. So the slow ticks measured here are the Mac's load. The 34 parts took a median of 1.0 to 2.1 ms a tick and at worst 47 ms, in the first tick of the first run. Why that machine stopped in the browser is not known from this: it was not timed there or on the build that was played.

**A cannon that leans out of the bench's plane.** On the live build this machine (a Battery, a Repeating clock, the cannon and a 0.34 m Tennis ball) stopped with "Capacity" in 6 of 6 browser runs, at 0.97 to 0.98 s, as the ball landed. Natively, without the clock's signals, the unrepaired simulation fell more than 100 ms behind at 0.98 to 1.04 s in 3 of 3 runs, and the repaired one never did in 3. Over 208 cases (five loads of balls and three of Weights, 13 attitudes, two starting places, 2 s each) 115 fell that far behind before and none after. One case after came close: a Weight of 2.9 kg upright in the barrel was 91 ms behind once, through one tick of 64 ms where its median is 0.8 ms. That is probably the Mac's load, because the slow ticks measured below did no more work than the fast ones, but this tick itself was not counted. Which of the repairs above cures this machine was not separated. The repaired browser build has not been tried yet.

**Tests.** Seen failing first: the exact touch, the posts at 0.4 and 0.8 rad, the four holes, and the sensor with a body too large for it, which was admitted. The farthest-reach and Weight rows were written with the fix and not run against the old code; they guard the new answer.

| Row | Proof |
| :-- | :-- |
| A cylinder across a region that touches its wall is inside | `MaterialSweepTests.ACylinderAcrossARegionThatTouchesItsWallIsInside` |
| A cylinder, tube, cone, ring and arc in any attitude is contained by its farthest material, within 1 mm | `MaterialSweepTests.ASolidIsContainedByItsFarthestMaterial` |
| A parallel post 2 and 10 mm off is cleared on whichever side it stands | `MaterialSweepTests.AParallelCylinderIsClearedOnWhicheverSideItStands` |
| A cylinder and a ring pass a tube's and a cone's hole 2 and 20 mm from its wall | `MaterialSweepTests.ABodyBesideTheWallOfAHoleItPassesThroughIsClear` |
| A 1 m sensor counts a 0.57 m cube, and is refused with a 0.58 m one | `RegionPresenceTests.ASensorIsAdmittedOnlyWithBodiesItCanAnswerFor` |
| A 0.58 m collider that takes no part in contacts does not get the sensor refused | `RegionPresenceTests.AColliderThatTakesNoPartDoesNotDecideTheSensorsLimit` |
| A Weight against the wall of a barrel at 60°, and standing in one at 90°, reads seated | `CannonIntegrationTests.AWeightAgainstTheBarrelsWallIsSeated` |
| A 0.34 m Tennis ball that lands in a barrel leaning 15° out of the bench's plane seats, is fired by the clock at 4 s, and the request at 8 s finds the barrel empty | `CannonIntegrationTests.ABallThatLandsInALeaningBarrelSeatsAndIsFired` |
| An unresolved occupancy reads Obstructed before Uncharged or Ambiguous, and after Busy. The staged body is now a sleeve, because the seat test leaves nothing unresolved | `FiniteWorkResponseTests`, `FiniteWorkActuatorRowTests` |

**What a player sees.** A shot into a pipe or past a post is no longer refused for passing close to it.

## Fault 1f: a ball in a level cannon ended the Run

**What a player saw.** One level Toy cannon with a Basketball in the middle of its barrel, nothing wired, stopped within half a second in every Run with "The GPU simulation stopped: Capacity".

**Cause.** That message is the stop for a Run more than 100 ms behind, not a storage limit. The question of 1b, what is in the chamber, was asked at every substep and divided the chamber's surface without a limit beside a ball at rest near it.

**Repair.** None beyond 1b and 1c. Measured on the live saves (native, optimised, loaded Mac; milliseconds per tick once the ball lies still):

| Save | Before (`727a140a`) | With 1a to 1e |
| :-- | :-- | :-- |
| Basketball in the middle | 2.5 to 2.8 | 0.05 to 0.07 |
| Cannonball in the middle | 1.5 to 1.6 | 0.05 to 0.08 |
| Two level cannons, a ball in each | 3.9 to 4.4 | 0.10 to 0.15 |

| Behaviour | Test |
| :-- | :-- |
| Finding what a chamber holds costs at most 5,000 surface points a tick, for a ball, loose to tight, lying in or dropped into the hole of any catalogue part with a chamber (today only the Toy cannon, which needs 80; one question that runs to its limit measures 16,384) | `BallInHollowPartTests.ABallInAChamberIsAskedAboutAtLittleCost` |
| A level cannon fires a ball that lies wholly in its chamber, and refuses one that sticks 10 mm out | `BallInHollowPartTests.ALevelCannonFiresOnlyABallWhollyInItsChamber` |

The points are counted by a counter that came with 1b, so the first test cannot run on the code before it; the table above is the proof that the fault was there.

**What is settled and what is not.** The saves and the table are native measurements of machines that stand still. The repaired browser build is played on the commit that is published.

**Open.** The stop itself remains until the slow-run change (1d) is published: a machine that is slow for another reason still ends its Run.

## Fault 1g: an almost square load was called clear of a wall

**What a player would see.** The Toy cannon fires a Weight into a pipe that stands in its way, or a pipe that stands almost upright is pushed as if it lay deep in the floor. Both were found by review and native tests, not in play.

**Cause.** The support point of a tube or cone, its farthest point in a direction, needs the part of that direction that lies across its axis. That part was what is left of the direction without its axial part. For a direction a few millionths of a radian off the axis, what is left is mostly rounding, much of it along the axis. The support point then lay up to 0.3 m from where it belongs. The review found 317 of 8,156 shots of a Weight wrongly called clear at 1e-6 rad, and none when exactly square.

**Repair.** The part across the axis is built from the solid's own X and Z (`HollowSolid.RadialUnit`), as it already was for a cylinder. Shots, containment, contacts and placement all take a hollow solid's support point from this one function. A contact with a cylinder's rim or face finds its direction across the axis by its own function, which was right. `HollowSolid.CurvedSupport`, which held the same mistake and had no caller, is deleted.

**Tests.** All eight tube and cone rows failed before the repair at 1e-6 rad: the support point was 269 mm short, a contact 2 mm above the floor read 85 mm deep, and a wall 5 mm in the way was called clear. The cylinder and ring rows are controls and passed.

| Behaviour | Test |
| :-- | :-- |
| From 0 to a milliradian off its axis, a solid's support point is its farthest material | `MaterialSweepTests.ASupportAlmostAlongTheAxisIsTheFarthestMaterial` |
| An almost upright tube, cone or ring 2 mm above a floor or a box has its nearest contact there | `MaterialSweepTests.AnAlmostUprightHollowSolidTouchesAFloorWhereItIs` |
| An almost square cylinder meets a tube's or cone's wall that stands in its way, and clears one 5 mm short of it | `MaterialSweepTests.AnAlmostSquareCylinderMeetsTheWallInItsWay` |

## Fault 1h: a body that hangs out of a cannon was dear to find

**What was wrong.** 1a to 1f made one pose dearer than it was: a Domino that hangs out of a raised barrel cost 1.1 to 1.2 ms a tick, where main cost 0.31 to 0.33. Asking what the chamber holds took 17,850 surface points a tick there, and 11,840 to 15,375 for a Weight that hangs out.

**Causes.** They differ. The Domino rests on the barrel's wall, which also bounds the chamber, so what the two share is about 0.4 mm thick, and dividing the widest piece of the surface first comes to it late. The Weight's main solid was found after 5 points; the rest proved that its thin trim ring lies about 1 mm clear of the chamber, which nobody needs to know once the Weight is found.

**Repair.** The division first spends 512 of its 16,384 points on the piece nearest the other solid, and then starts anew, widest first. A stopped question therefore still knows that it missed no overlap 10 mm deep. A region no longer asks about the other colliders of a body that it has found.

| Behaviour | Test |
| :-- | :-- |
| Finding a Domino or a Weight that lies hanging out of a raised barrel takes at most 5,000 points a tick (now 1,230 and 35). All three rows failed before | `BallInHollowPartTests.ABodyThatHangsOutOfAChamberIsFoundAtLittleCost` |
| A question stopped at its limit leaves out only a graze, and measures no more than its limit | `MaterialSweepTests.AQuestionStoppedAtItsLimitLeavesOutOnlyAGraze` |
| A region finds exactly the bodies that a question about every collider finds | `SpatialQueryTests.BoxRegionAndPointQueriesReturnExactlyTheirReference` |

**Open.** While a body slides in and is a fraction of a millimetre from the chamber, single ticks still take up to 38,000 points, as they did before: at most 6 of 480 ticks in 54 poses of a Domino and a Weight. The test does not cover those ticks.

**Open: a Weight put 0.16 m through the breech of a level cannon can still stop a Run.** The bench accepts the pose. In Chrome on the build of `1768a3a0`, one of 11 Runs that began in it stopped with "Capacity" at 0.31 s, on a loaded Mac; four of the 11 had a battery and a clock wired to the cannon, two of these also a pipe before it. It was the first Run of its page. The machine then stands still until Reset, while the page goes on drawing 60 frames a second. On the live page five of five stopped. Only the lateness stop ends the Run. Main is dearer in this pose (native Debug, the same Mac, two processes of each build with four rounds each; the first round of each process is shown apart, because everything is used there for the first time):

| Ticks | Main `727a140a` | With 1a to 1h |
| :-- | :-- | :-- |
| 1 to 40, mean, first round of a process | 23.0 and 24.4 ms | 14.1 and 24.6 ms |
| 1 to 40, mean, later rounds | 11.0 to 13.2 ms | 1.8 to 3.7 ms |
| 41 to 240, median, all rounds | 5.3 to 6.3 ms | 1.7 to 2.4 ms |
| from 241, median, all rounds | 5.2 to 6.1 ms | 1.7 to 2.3 ms |

Main falls 100 ms behind in all eight rounds, at tick 1 in the first ones and at tick 25 to 27 in the later ones. The new build falls that far behind in four of eight: in both first rounds, at ticks 1 and 6, and in two later ones, after single ticks of 163 and 202 ms. Its counted work is steady: 42,800 to 47,000 surface distances and 20 region points a tick. So the cause of the slow ticks is not shown. Two candidates: the load on the machine, and the cost of using something for the first time in a page's first Run. Owner: the next publication, which removes the lateness stop and finds out which of the two it is.

## Open: what a Weight in a cannon costs

A Weight that lies in a barrel is still dear. This change does not cure it. Medians in milliseconds a tick after the first two seconds (native Debug, the same Mac; two rounds of main and four of 1a to 1f, each after a first round that is not counted):

| Pose | Main `727a140a` | With 1a to 1f |
| :-- | :-- | :-- |
| Weight, level barrel, at the breech | 10.9 to 17.2 | 1.6 to 2.1 |
| Weight, 30 degrees, middle | 16.9 to 34.9 | 2.6 to 3.3 |
| Weight, 30 degrees, mouth | 10.3 to 13.0 | 2.9 to 3.2 |
| Weight, 60 degrees, mouth | 15.7 to 17.2 | 2.6 to 2.8 |
| Weight in a Wound spring | 4.7 to 5.6 | 1.0 to 1.1 |

With 1h the Domino costs 0.23 ms, and a Basketball in a level barrel 0.02 where it cost 0.04 to 0.05. The Weight poses keep their cost. The counts show it, not the times, which scatter with the load on the Mac (at 60 degrees 3.1 to 4.6 ms in the newest rounds): with 1h the chamber's question takes 30 to 35 surface points a tick in the four barrel poses above, and the contact query of the Weight's ring against the barrel takes 34,584 to 56,348 surface distances, exactly as many as before 1h. The change to that query (box and cylinder against hollow solids) comes directly after the slow-run change and takes these poses as its acceptance.

## Fault 1d: one pause ends a Run

**Fix.** Designed separately with the coordinator before any code.

## Deferred to the lesson lane: a refused placement says nothing

`ui/Workshop.cs:619` returns without a message for three cases: no parts of that kind left, no bench point under the pointer, and a part that would reach outside the bench. The first may stay silent. The other two should show `WorkshopBenchPlacement.RefusalMessage(PlacementRefusal.OutsideBench)`. `PalettePlacementTests` has what a test needs: `BenchScene`, `Choose`, `Click`, `VisibleStatus` and `client.Commands`.

## Boundaries

- The engine names no part. Closed sets stay enums and values stay `f32`.
- One full solution round, on the final commit, after review.

</intent-contract>

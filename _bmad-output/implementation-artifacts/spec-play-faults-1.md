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

**Settled by the slow-run change (1d).** It removes the stop itself: a machine that is slow for another reason no longer ends its Run.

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

**A Weight put 0.16 m through the breech of a level cannon stopped a Run until the lateness stop was removed (1d).** The bench accepts the pose. In Chrome on the build of `1768a3a0`, one of 11 Runs that began in it stopped with "Capacity" at 0.31 s, on a loaded Mac; four of the 11 had a battery and a clock wired to the cannon, two of these also a pipe before it. It was the first Run of its page. The machine then stands still until Reset, while the page goes on drawing 60 frames a second. On the live page five of five stopped. Only the lateness stop ends the Run. Main is dearer in this pose (native Debug, the same Mac, two processes of each build with four rounds each; the first round of each process is shown apart, because everything is used there for the first time):

| Ticks | Main `727a140a` | With 1a to 1h |
| :-- | :-- | :-- |
| 1 to 40, mean, first round of a process | 23.0 and 24.4 ms | 14.1 and 24.6 ms |
| 1 to 40, mean, later rounds | 11.0 to 13.2 ms | 1.8 to 3.7 ms |
| 41 to 240, median, all rounds | 5.3 to 6.3 ms | 1.7 to 2.4 ms |
| from 241, median, all rounds | 5.2 to 6.1 ms | 1.7 to 2.3 ms |

Main falls 100 ms behind in all eight rounds, at tick 1 in the first ones and at tick 25 to 27 in the later ones. The new build falls that far behind in four of eight: in both first rounds, at ticks 1 and 6, and in two later ones, after single ticks of 163 and 202 ms. Its counted work is steady: 42,800 to 47,000 surface distances and 20 region points a tick. So native timing does not show the cause of the slow ticks.

In Chrome it is not the cost of first use (release bundle of `eeb0a166`, 25 December 2026, a processor profile of every worker, three fresh pages with three Runs each, a Mac at a load of 20 to 27):

- In the first 300 ms of a page's first Run the Simulation worker spends 45 to 61 ms in functions that the later Runs of that page do not call. The second Run has 13 to 15 ms by the same count. So first use costs about 30 to 50 ms once, spread out. Nothing is moved before the first tick for that.
- The same functions lead in all nine Runs, at the start and three seconds later. Three seconds into the Run the worker is still 67 to 100 % busy.
- How the sustained cost of this pose and the load of the machine divide: not shown. No quiet machine was measured, the profiler has a cost of its own, and it gives no time per tick.

On the same bundle the pose was the first Run of eight fresh pages and ran five times on one page: no stop in 13 Runs. That shows that the Run goes on, not that it is smooth.

**Open: the standing cost of this pose.** The worker is nearly full for as long as the Weight lies there. It belongs to the cost of hollow pairs (`HOLLOW-PAIR-COST` in the deferred work of the lesson-goal change).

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

**Cause.** Two rules made a late simulation visible in the worst way.

- A run stopped with "Capacity" as soon as it was more than 100 ms late: after one long pause of the device, or on a device too slow for the machine.
- The page drew the bodies 16.7 ms behind the master clock and only once a later read existed. While the simulation was later than that, the bodies stood still, and the ropes, taken from the newest read, moved on without them. The bodies then jumped.

**Fix.** The rule is in the design, `worker-transport-and-lifecycle.md` section 5, "A slow run is never stopped for being slow".

- A run that is more than 100 ms late gives time up until 33 ms are left. The loop judges this before each tick. No tick is skipped.
- The total that a run has lost travels with every response, as the new field `lost_time` of the one schema file. It belongs to one installation and starts at zero there.
- One rule, `WorkshopProjection.ShownTime`, says which moment to show. The page's pose history and the Animation worker both use it. A late picture shows the newest tick there is, and never goes back.
- Ropes and the clock on screen come from the read that the bodies are drawn from.
- A quiet line tells the player that the run is slow (`WorkshopSpeedWatch`).

**Deleted.** The debt stop: `StopForDebt`, `ExceedsPhysicalDebt`, `CCGPU_DEBT_FAULT`, its diagnostic and its wire member; the browser tools' `DebtFault` signal and count; the pose history's wait for a later read. Design text: "`> 100 ms` simulation debt halts with `Capacity`" in section 5, "`100 ms` debt stop" in `performance-and-qualification.md`, the mention of `StopForDebt` in section 2, and in `requirements.md` "enter an explicit observable overload/pause state when the declared capacity is exceeded". "Capacity" is still reported for a refused allocation.

**Tests.** Seen failing first: the late simulation at 45 and 90 ms ("the picture stood at 0"). The others were written with the fix. `WorkshopSlowRunTests` runs the production loop, the page's client and the Animation worker's evaluation on one clock, with a Weight on a rope beside a Motor that turns a belt.

| Row | Proof |
| :-- | :-- |
| At a steady 80, 50 and 30 % of the speed the run goes on at that speed. In every frame the rope ends at its Weight, belt and declared parts are within one pulse of the bodies, nothing goes back or stands while ticks arrive, and no step is larger than the ticks that arrived | `ADeviceThatReachesPartOfTheSpeedRunsSteadilyAtThatSpeed` |
| The same with every tick 20, 45 and 90 ms late, and nothing is lost | `APictureOfALateSimulationMovesWithEveryNewTick` |
| 10 % of the speed for 30 s reaches the same positions as full speed (within 0.1 mm) and shows the line without a flicker | `AVerySlowDeviceReachesTheSameResultAndSaysThatItIsSlow` |
| One pause of 500 to 1,000 ms that ends anywhere between two frames, and two in close succession, are followed by a calm run at full speed. A new total comes with its read, so this covers frames before and after it | `ALongPauseIsFollowedByACalmRunAtFullSpeed` |
| Pauses of 20 to 90 ms again and again lose nothing | `ShortPausesAgainAndAgainStayCalmAndLoseNothing`, `WorkshopTickLoopTests` |
| A Pause on its way while time is lost is accepted and holds the picture; Resume starts from nothing lost | `PauseAndResumeAfterLostTimeKeepTheMoment` |
| Pause, Step, Reset and a minute without a frame neither show the line nor leave it standing, and a changing speed does not make it flicker | `TheSlowLineFollowsOnlyARunThatIsSeen`, `ASpeedThatChangesFromSecondToSecondDoesNotMakeTheSlowLineFlicker` |
| The line is inside a page of 412 × 915, with letters at their full size, and goes with a Pause | `PalettePlacementTests.TheSlowLineFitsAPhoneAndGoesWithAPause` |
| Lost time travels on the wire; a negative total, or one without a run, is refused | `WireConformanceTests.LostTimeTravelsOnlyWithTheRunItBelongsTo` |

**Open limit: belts and declared parts after a pause.** This is not a pass. They are evaluated in the Animation worker at its own pulse, so while a run makes good a pause they are further behind the bodies than one pulse. Measured natively over pauses of 50, 200 and 1,000 ms, ticks that cost 1, 4 and 7 ms, and frames 0, 1, 5, 10 and 16 ms after the pulse (`BeltsAndDeclaredPartsAreBackWithTheBodiesSoonAfterAPause` writes the numbers):

| Pause | Belt, worst | Declared part, worst | More than one pulse behind |
| :-- | :-- | :-- | :-- |
| 50 ms | 53 ms | 37 ms | at most 2 frames in a row |
| 200 ms | 36 ms | 19 ms | at most 2 frames in a row |
| 1,000 ms | 36 ms | 19 ms | at most 2 frames in a row |

Both are back within one pulse at most three pulses (50 ms) after the simulation has caught up, and neither goes back. A belt is never ahead of its wheels. A declared part can be up to one pulse ahead, because the page draws bodies one display delay late and declared parts without it; that was so before.

What a player could see of it: on parts that stand still, only the turning of the belt's marks or a lamp is late, for a frame or two. A belt whose ends move is the visible case: its end can stand off its wheel for that long. ENGINE-ONE-TICK removes the limit (see `deferred-work.md`).

**What a player sees.** A machine that is too much for the device runs slowly and smoothly to its end, with a quiet line that says so, where it used to freeze, jump and stop with "Capacity". After a pause of the device the run goes on. Not tried in a browser yet, and not on a phone.

## Fault 1f: a lamp, a hint or SOLVED! can stand still

**Cause.** The page kept only the newest sample of a declared part, of the hint and of the goal banner, and skipped it while its time lay ahead of the frame. When the frames come with the Animation worker's pulses, or the page's clock is a few milliseconds behind, every sample lies ahead when it is looked at, and the next one replaces it. The part then stands still for the whole run, and SOLVED! does not appear until the worker stops sending.

**Fix.** Each of these channels keeps its samples in order (`ChannelSamples`). The one that is due stays shown until the next one is due. Samples wait no longer than the poses' stale limit of 50 ms.

**Tests.** `AnimationChannelTests` draws one frame a pulse: 1 ms before the pulse, on it, 1 ms and 5 ms after it, each with the page's clock 8 ms behind, right and 8 ms ahead. Every frame must show a newer sample than the one before, at most one pulse old. Seen failing first for all three, with the frames on the pulse, and with the clock 8 ms behind after it.

**Bound of the queue.** A channel keeps one sample that is due and those of the 50 ms before its newest: at most 4 at the 60 Hz of the Animation worker, 7 at 120 Hz. This holds without any frame, as in a hidden tab.

| Row | Proof |
| :-- | :-- |
| A declared part, the hint and SOLVED! move in every frame | `ADeclaredPartMovesInEveryFrame`, `TheHintFadesInEveryFrame`, `SolvedAppearsInEveryFrame` |
| After two seconds without a frame the present state is shown | `AfterATimeWithoutFramesAPartShowsItsPresentState` |
| The lag after a pause holds with the frames on the pulse too | `WorkshopSlowRunTests.BeltsAndDeclaredPartsAreBackWithTheBodiesSoonAfterAPause` |

**What a player sees.** Lamps, turning wheels, the fading hint and SOLVED! move on every device. Before, whether they did depended on when the page's frames happened to fall.

## Fault 1g: a long step ends the session

The owner's rule: "We shouldn't stop the game due to slowness". It covers runs, sessions, the start, edits and saving. The time rules of the start are repaired on main and come in with the second merge.

**Cause.** The page ended the session when Simulation's event loop had not run for 1,000 ms (`SimulationUnresponsive`). A slow device reaches that with one long step, or with four ticks of 250 ms in one turn, and the machine was gone.

**Fix.** The rule is in the design, `worker-transport-and-lifecycle.md` section 5, "Time alone never ends a session".

- The loop gives a sign of work before every tick. After 10 s without one the page says so and offers to reload. It ends nothing. The words go with the next sign.
- A turn ends after four ticks, or after the tick with which it has taken 8 ms. Pause, Reset and an edit then wait for one tick at most.
- The line that says that a run is slow now also appears on a device that draws less than one frame a second. Only five seconds without a frame count as sleep.
- An edit or command that has to wait says "Waiting for the machine to answer.", and nothing below one second.

**Deleted.** The 1,000 ms rule, its fault, its signal and column in the browser-test runner, and the screenshot of the ended session.

**Tests.**

| Row | Proof |
| :-- | :-- |
| A silence of 1.5 s goes on; 10 s show the words and end nothing; a page that slept shows nothing; a dead worker ends at once | `workshop-client-lifecycle.test.ts` |
| Ticks of 5, 20 and 400 ms: a command waits for one of them at most, and the page hears of each | `WorkshopTickLoopTests.ACommandWaitsForOneSlowTickAtMostAndThePageHearsOfEach` |
| A run survives a step of 1.5 s with its machine and is calm afterwards | `WorkshopSlowRunTests.ALongPauseIsFollowedByACalmRunAtFullSpeed` |
| A Reset while the run is late puts bodies, rope, belt and blades back, and the next run is calm | `WorkshopSlowRunTests.AResetWhileTheRunIsLatePutsThePictureBackAndTheNextRunIsCalm` |
| A run that ends late shows its last moment, whole, and keeps it | `WorkshopSlowRunTests.ARunThatEndsLateShowsItsLastMoment` |
| 1.5 s between two frames: the slow line shows for a slow run and not for a run at full speed | `WorkshopSlowRunTests.TheSlowLineFollowsOnlyARunThatIsSeen` |
| A page that answers the clock too late, draws seldom, or gets only every sixth read shows where the ball is in every frame that it draws | `WorkshopSlowRunTests.ASlowPageShowsWhereTheMachineIsInEveryFrameItDraws` |
| Without the clock's answers, in the page, the Animation worker or both, and with a Commit 300 ms late, the hint fades in with every frame and SOLVED! appears; a clock set back 40 ms in a fade never takes it back | `AnimationWithoutAClockTests` |
| Clock answers that are 2 to 400 ms ahead and are then corrected, without the Animation worker hearing of it, end nothing: the picture and the belt never go back, and the belt stays with its wheels | `WorkshopSlowRunTests.ABeltGoesOnWhenTheClockIsCorrectedBackAndItsWorkerIsNotTold` |
| Clock answers that are 1, 40 or 400 ms behind, for the page, the Animation worker or both, and are then corrected, end nothing: Pause, Resume, Reset, an edit and a new run work meanwhile, nothing steps back, and belt and blades stay with the bodies | `WorkshopSlowRunTests.ARunGoesOnWhileTheClocksAnswersAreBehind` |
| A master clock that reads a time before the session began answers all the same, and the next answer counts | `WorkshopClockDerivationTests.AnAnswerFromBeforeTheSessionBeganIsPassedOverAndTheNextOneCounts`, `workshop-clock-ring.test.ts` |
| A start in which a clock was set asks again until the answers agree; every batch that does not agree leaves the event loop a turn, and a long start says once why it waits | `WorkshopClockDerivationTests.AStartWhoseExchangesDoNotAgreeAsksAgainUntilTheyDo`, `workshop-clock-ring.test.ts`, `workshop-observation.test.ts` |
| An answer from before the session in the journal does not make the worker's diagnostics unsendable | `WireConformanceTests.ARecalibrationKeepsAnAnswerFromBeforeTheSessionBegan` |
| While the Animation worker stays 40 or 400 ms ahead of the page, the hint fades in with every frame | `AnimationWithoutAClockTests.TheHintFadesInWhileTheWorkerIsAheadOfThePage` |
| The slow line has full, sharp letters on a phone and lies across neither the parts list, the main actions nor the status line | `PalettePlacementTests.TheSlowLineIsReadableCoversNothingAndGoesWithAPause` |
| What is received bounds the master time; a late word takes nothing back, an exchange that disproves the bound does | `WorkshopClockDerivationTests.WhatIsReceivedBoundsTheMasterTimeUntilAnExchangeDisprovesIt` |
| A new clock keeps the picture | `WorkshopObservationTests.RepeatedRunningEndpointCommitsItsNewClockEpochAndKeepsThePicture` |
| Four times as many standing parts take four times the work of a tick and no more | `StandingMachineWorkTests.TheWorkOfStandingPartsGrowsWithTheirNumber` |

**The slowed page.** On a page slowed 20 times the run timer and the belts moved, but the ball hung still for the whole run. There were two causes:

1. The page drew bodies only while its clock exchange with Simulation was qualified and the time at which each pose was made could be mapped to its own clock. A slow page answers too late for that. It now needs neither. A worker stamps what it sends before the page receives it, so each stamp is a time that the run has reached. The page paces itself by the later of that time and the clock.
2. Simulation sends a busy page only the newest read. The page drew a moment between two reads only when they were one tick apart, and otherwise nothing. It now shows the later of the two.

Four faults were found in review and are closed:

1. Only the page went on without the clock. The Animation worker still waited for it, so lamps, belts, the hint and SOLVED! stood still when its own exchanges came back too late. Both now take the time from one rule, `IClockMapping.Reached`: the later of the mapped time and the own clock plus the best offset that anything received has proved. A control no longer waits for the clock (`AnimationDeferralCause.Recalibrating` and `AnimationServiceTurn` are deleted).
2. Every installation replaced the best offset by its own, so a Commit that arrived late set the page back by that delay. The offset is now kept until an answered exchange disproves it. After such a correction neither the page nor the worker shows a moment again.
3. After a correction a worker that is not answered goes on by its own clock, ahead of the page. The page refused its next belt sample as one from the future and retired the worker, so belts, blades, the hint and SOLVED! were gone until a reload. The page now keeps the sample until the tick that it shows is drawn. Declared parts, the hint and SOLVED! had no such refusal, but with a worker more than 50 ms ahead each of their samples was dropped as stale before its time came, so they stood still. What has arrived is now due at once.
4. With clock answers 0.4 ms or more behind, every message of Simulation looked as if it came from the future. A check (`ValidateCaptureAtReceipt`) then ended the page's session, or the Animation worker. The check is deleted at all five places. It compared a stamp of Simulation with another worker's estimate of the same clock, and a wrong estimate says nothing about the message. Tick, revision, publication and the order of Simulation's own stamps are checked as before. A stamp that is ahead moves the reader's time up.

**Every comparison between one worker's stamp and another's clock.** The page, both workers, Core, the transport and the TypeScript were read for them. None ends, retires or drops anything for good. "Repaired" marks what this round changed.

| Comparison | Too early | Too late | Unknown |
| :-- | :-- | :-- | :-- |
| Capture stamp of a read, acknowledgement or Prepare against the receiver's clock (page, Animation worker) | nothing | no refusal any more (repaired); the receiver's time moves up | the pose is drawn, its wall time is not reported |
| Master's answer against the session's first moment (`encodeReply`, `masterNow`, `EncodeReply`, `DecodeReply`) | the answer goes out, and the asker passes it over as `Reversed` and asks again (repaired; it ended the session) | no such limit | the probe expires and the next one asks |
| Start: Simulation's bracket against the master's reading | the difference is what the start looks for | the same | too few that agree, or no answer: it asks again (repaired; it refused the start) |
| Running check of the master, every 100 ms | corrected slowly up to 0.1 ms, at once beyond it | the same | counted; the next check asks again |
| Answer to a probe (`WorkshopClockMapping.Receive`) | counted, the next probe asks; the reader goes on by `Reached` | the same | the same |
| Display frame and pose history | the first tick that is held is shown | the newest committed tick is shown | the best proven time is used |
| A frame or pulse after a correction backwards (`_lastPresentation`, `_lastOrdinal`, the floor of an installation) | the last one stays until time has passed it | shown | as above |
| Belts and other mechanical links (`ReceiveMechanicalGeometry`, `MechanicalSamples`) | wait for their tick; their bounds (`InstalledAt` among them) are compared with the sample's own schedule and time only, and the Animation worker sends no link sample before that moment (`WorkshopDeclaredPresentation`) | the newest due one is drawn | the last one stays |
| Declared parts, the hint, SOLVED! | due on arrival | the newest due one is drawn | the last one stays |
| Animation controls (`Controls.Apply`) | start from the later of the control's time and the last pulse | the same | the same |

Two groups stay strict, because each compares the stamps of one clock with each other: the run's tick deadline, `CaptureFollows` and `DueTick` compare Simulation with Simulation, and the refusals of a reversed answer, pulse number or derivation epoch compare one sender with itself. The page's notice after 10 s compares the heartbeat with the page's own clock, and it ends nothing.

Deleted with the check, because they asked for exactly that refusal: `DemonstrablyFuturePhysicalCaptureRefusesBeforeAuthorityOrPresentation` and `FutureAcknowledgementCannotWitnessProgressBeforeItsReceipt`, one entry in the list of changed Prepares in `WorkshopObservationTests`, and two refusals in `WorkerHostStartupTests`. `MoreOutliersThanTheAllowanceRefuseTheSessionAsNoStableOffset` asked for the refused start and is replaced by the test above. `MasterPeerAndProbeBindEveryRequesterAndAuthorityIdentity` used an answer from before the session as its bad reply; it now uses one that reverses its own time.

One existing test changed its setup, not its assertions: the bench `RunningWithHeldPoses` in `MechanicalLinkSchedulingTests` relied on a page that draws nothing without a clock. It now holds the poses itself.

The declared part in `WorkshopSlowRunTests` is now a Fan. The test reads the moment of a frame from the angle at which the worker's own sample turns the blades, instead of computing that moment again.

**In Chrome** (release bundle, loaded Mac, the page slowed after the start, the ball's height followed against the run clock):

| Case | Published build 85929552 | This build |
| :-- | :-- | :-- |
| Page slowed 20 times, 3 runs | not measured; this lane's build before the repair hung for the whole run in 3 of 3 | the ball falls and rests; 5 of 389 drawn frames repeat the one before, never two in a row; one gap of 0.9 to 1.4 s without a new picture just after the start |
| Page slowed 6 times, 3 runs | not measured; before the repair 90 of 511 frames repeated the one before | 13 of 1,420 repeat, at most two in a row; longest gap 0.3 to 0.4 s, at the start |
| The playtest lane's 31 parts, 6 runs | run 1 stopped with "Capacity" before a moving picture of it was drawn | no stop, 100 % of real time, 60 frames a second |
| 142 parts, 3 runs | stopped with "Capacity" in 3 of 3 | no stop, 55 % of real time, a frame each 22 ms, and the page says that it runs slowly |

So the stop of the 31 standing parts was lateness: the same saved machine stops with the rule that ended a late run, and runs without it. Both machines were put into the browser's saved construction and opened with the Load button, because these builds cannot place parts on the bench by pointing at it. An ordinary tick costs the same number of processor instructions in both builds, to within 1 %.

**What a player sees.** A machine that takes long for one step stands still for that time and goes on. It is not lost. On a slow page the parts move in every picture that the page manages to draw, and a large machine runs slower instead of stopping.

## Deferred to the lesson lane: a refused placement says nothing

`ui/Workshop.cs:619` returns without a message for three cases: no parts of that kind left, no bench point under the pointer, and a part that would reach outside the bench. The first may stay silent. The other two should show `WorkshopBenchPlacement.RefusalMessage(PlacementRefusal.OutsideBench)`. `PalettePlacementTests` has what a test needs: `BenchScene`, `Choose`, `Click`, `VisibleStatus` and `client.Commands`.

## Boundaries

- The engine names no part. Closed sets stay enums and values stay `f32`.
- One full solution round, on the final commit, after review.

</intent-contract>

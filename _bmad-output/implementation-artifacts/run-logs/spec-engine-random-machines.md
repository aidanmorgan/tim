# Run log: random machines (ENGINE-RANDOM-MACHINES)

Contract: [spec-engine-random-machines.md](../spec-engine-random-machines.md).

## R1 The machines (commit `8885b2cd`)

Main `ba91b74b`. `RandomMachine` draws a machine from a seed and a mix, `MachineWatch` plays it and notes the first breach of each rule, `RandomMachineTests` asks one rule per test. A hook refused the first commit, because one new test file was not staged.

## R2 The traces

- **Friction that pushes.** In seeds 177, 178, 191, 197, 199 and 217 the gain is there after the one sweep, before the exact re-solve. The stale impulse is the one kept from the substep before, after the sliding has turned round. The recorded guess, friction kept by the re-solve, is refuted.
- **Local cure first, by the coordinator's order.** 220 seeds of each of three mixes. Without a repair 28, 14 and 0 machines gain. With the cure for contacts that slide at their limit 24, 13 and 0, because most stale friction is inside the limit. With it for every contact 8, 0 and 0, but then a braked wheel slips by 0.41 rad in 8 s, plates on a slope creep 13 to 26 mm instead of 3 to 5, and no heap sleeps. Dropped.
- **Taking back only what adds energy.** One contact at a time leaves seed 197 with a gain. The set therefore grows until friction gives nothing.
- **A ball off its path** by 8 to 40 mm in the tick after a hard hit, seeds 73, 126, 132, 162, 178, 181, 206 and 217: friction kept by a contact that had parted, applied in Push. The same place in the code, so repaired here.
- **Kicks.** 11 of the 12 dead kicks of the old count had no ball pressing the kicker. The rest is in ENGINE-LOADED-KICK.
- **Joints open 5 to 8 mm while moving.** Physics Core §7 bounds a joint at rest only. The test asks for 0.5 mm at rest.
- **Machines that never sleep.** A running motor or belt keeps awake what it touches, by the rest rule. The test no longer asks sleep of them. A mix that only falls was added, so that enough machines rest.

## R3 The repair (commit `5420fb32`) and main (`b32696a2`)

The two friction rules, their text in Physics Core, and the deferred entries. Then main `7230a43d`, tools and rules only.

## R4 A bounce that cannot be met

The after-measurement still had one scene with a gain: seed 218 with kickers, ticks 588, 608 and 634, the last with 77.7 J from nothing. Traced to the rounding allowance of the restitution energy cap, which was measured by the energy of the unscaled pass, 20 MJ here. One ball in a gap shows it: 162.6 J out of 112.5 J in a tick. With the allowance measured by the two compared energies the same scan of 72 cases never exceeds 112.5 J.

## R5 Small tests, and the final measurements

The two friction faults got a small scene each, run on the engine of `8885b2cd` and on the repaired one: 48.0 J after 42.6 J, and 10.2 mm off the way, against none. Rest, bounce and cost were measured on both builds; the figures are in the contract. The affected round of commit `4495821c` had run no test: the command named one class twice and was refused. Then main `2808879a`, documents and tools only.

## R6 The loaded bridge

The cylinder repair `4e220e71` was merged in `7b4ca585`. The affected round of commit `0d366cc8` failed. `StoppedSolveTests.AStoppedSolveHoldsTheHingesOfALoadedBridge` had none of its 4 planks asleep, and 805 stopped solves for 162. It was the repair of fault 2:

- **Cause.** The bridge slept as before without that repair, and without the repair of fault 1 nothing changed. A contact that Push lifts out of a small overlap was taken for parted, and its kept friction was dropped for Relax too, where it still pressed. Relax's one sweep cannot build that grip up again, so the bridge went on rocking.
- **Repair.** The friction now leaves Push only. Relax starts with it as before and bounds it by its own load. All 4 planks sleep at tick 158, before the slice at 178.
- **Why the rest scenes missed it.** None of them had a part that is held more often than it needs, as a plank is that hangs on two hinges and lies on a block. The only hinge and slider were in the brake, one each. That such parts are what makes Push lift a loaded contact is inferred, the other scenes were not traced for it. The bridge is now one of the scenes, with ten starts: all ten sleep, the last at tick 856.
- **`TrampolineTests`, a Weight that slides in fast.** On the failed commit it rolled over the far rail (x 1.34 m), fell on the bench outside (x 2.29 m) and tumbled back under the bed. It never went through the bed. With the repair it tumbles outward to x 3.36 m, and the test passes unchanged.
- **`TheShippedSolverNamesNoElement`** refused the variable name `bend`, which is also a part. It is renamed.
- 11 static gates had failed for want of their compiler logs.

## R7 The struck stack (commit `b158cddc`)

The affected round of commit `c8f9c79e` passed 8,134 of 8,135 tests, none skipped. `IslandSleepTests.ARolledBallWakesASleepingStackAndTopplesIt` failed: the top box ended 0.131 m on the ball's side, and the test wanted the far side.

| Starts | | Engine before the slice | `c8f9c79e` |
| --- | --- | --- | --- |
| 61 neighbouring ones | Top box ends on the ball's side | 15 | 20 |
| | Struck bottom box ends at x | 0.494 to 0.976 m | 0.488 to 0.979 m |
| 400 random ones | Top box ends on the ball's side | 111 | 117 |
| | Not all asleep after 8 s, and the same after 16 s | 32 | 33 |

The scene does not settle the side. With the coordinator's consent the assertion on it was deleted, and the test now asks that the struck box goes more than 0.1 m away from the ball, which momentum does settle. No other bound changed, and the whole test passes. Sleep is no different from before. That about 8 % of the starts never sleep, with no speed left that shows at 0.01 mm/s, was so before and was not traced.

Main `8159c01b` (element batch 4) was merged in `e76c8f88`. The random machines are drawn from bodies and joints, not from catalogue parts, so its five parts are not among them.

## R8 The price of the second Push, and the closing measurements

`45f80d48`, which remembers friction as a direction in space, was merged in `83014abf`, and everything was measured again. The figures are in the contract.

- **The pyramid.** Its worst tick had gone from 891 to 1,752 million instructions, above the live engine's 1,521. Two thirds of that were the factorisations of the second Push solve. It began again from the contacts of the substep before, and not from those the first solve had just found.
- **Repair.** It now starts from the first solve's contacts. Worst tick 1,334; factorisations of the second solve in it 75 for 295.
- **The same answer.** Both starts were solved side by side on the same rows, 3,865 times in seven starts of the pyramid and 3,619 times in three of the ball heap. The bodies' speeds differ by at most 0.0035 mm/s and 0.00002 rad/s. No contact pulls, no free one closes faster than 0.003 mm/s, no pressed one misses its speed by more than 0.0006 mm/s, and no solve stopped early. Push holds no friction row, so there is no friction bound to check. The later paths of a tumbling pile differ, because such small differences grow.
- **Behaviour after it:** no gain in 400 and 1,320 scenes, no breach in 880 random machines, bounces the same. All loaded bridges sleep, one of ten later than before, at tick 356 for 223. Of 400 struck stacks 20 stay awake for 17, each with a ball that spins on its place.
- **Weights in a corner.** The traces and the comparison of the engines are in [deferred work](../deferred-work.md#cylinder-deep-in-a-solid).

## R9 The heap that stayed awake

The affected round of commit `39686788` passed 8,284 of 8,287 tests, failed 3 and skipped none.

- **`RestingIslandTests.AHeapOfBallsInATrayFallsAsleep`.** The repair of fault 2 caused it. It took a contact that carried nothing in Push for parted, without asking whether it was open. In a heap many pressed contacts carry nothing in Push, because Push only undoes overlap. They lost their kept friction and the heap went on creeping.
- **Repair.** A contact has let go only when it carries nothing in Push and is also open when the substep ends. The heap of the test sleeps at tick 239.
- **The warm second start is deleted.** With this criterion Push is solved again so rarely that starting from the first solve's contacts, the repair of R8, buys nothing. The pyramid's worst tick is 890 million instructions without it.
- **`WorkshopPhysicsLawTests.TheShippedSolverNamesNoElement`.** It refused the method name `Brake`, which is also a part. It is renamed.
- **`StoppedSolveTests.AStoppedSolveHoldsTheHingesOfALoadedBridge`.** Traced in R10.

## R10 The bridge whose solves end early: two attempts, both dropped

`AStoppedSolveHoldsTheHingesOfALoadedBridge` (seed 3) stays awake because its exact solves end as stalls. The coordinator allowed two attempts in the exact solver. Both failed, and the solver is unchanged.

Stalls in 1,000 solves, with the solves that leave a row missed by more than 1 mm/s in brackets:

| Scene | Solver as it is | Attempt 1 | Attempt 2 |
| --- | --- | --- | --- |
| 30 bridges, 8 s | 26.2 (1,497) | 3.4 (169) | 0 (0) |
| 12 heaps of 40 balls, 20 s | 0.105 (9) | 0.104 (41) | 0.104 (41) |
| Pyramid, 7 starts | 0 | 0 | 0 |
| Random machines | 0 | 0 | 0 |

The leaning stacks of `RedundantContactTests`:

| | Solver as it is | Attempts 1 and 2 |
| --- | --- | --- |
| Of 1,000 stacks, solves that end early | 178 | 3 |
| Of 4,000 stacks, solves that converge | 3,346 | 3,979 and 3,981 |
| Fastest approach left | 8.8 mm/s | 150 mm/s |
| Most energy a stack gains in the next second | 0.1 mJ | 43 mJ |
| Ends by the energy bound, whole class | 1,624 | 15 and 16 |

- **Which rows swap.** In the traced stall three contact rows of the boxes join and leave in turn. It is no tie and no inconsistent row. The rows are judged by quantities of different size.
- **Why.** The line of hinges is almost straight, so one hinge row is almost dependent. Eliminating by it raises the running magnitude of the contact rows behind it from 1.8 to about 7,000, and both the pivot choice and the rank decision measure by that. In the traced face a part of 4 % of a held row was thrown away. That face missed the row by 9 mm/s and its dual value was 0.00866 where the loads had already reached 0.01129, so the loads went downhill and an earlier face came back.
- **What is handed back.** The last loads with two sweeps over them, not the best state met on the way. The worst miss was 17.7 mm/s.
- **Attempt 1.** A front drops what a row has left on its body only when the whole row is dependent, or when that part is rounding or within 2⁻¹⁴ of the whole remainder. Seed 3 sleeps at tick 188.
- **Attempt 2.** Rank is measured by the row's own norm as well, as the design's text says it. All 30 bridges sleep.
- **Why both were dropped.** Solves end early far less often with either, but the few that still do end worse, and two tests of `RedundantContactTests` fail on them. Why those few end so badly was not traced. Both also change which solve the captured view of `AnExactSolveThatBreaksTheEnergyCertificate…` reaches. No bound was touched.

## R11 The third attempt, dropped, and friction memory taken back

**Trace first.** In the two leaning stacks that end badly under attempt 2, the face is right and its loads are inaccurate: bodies miss their momentum balance, and one load is off by 330. The same face solved in double precision is fine.

**Attempt 3** is attempt 2 with the loads refined up to six times on the same factor against the rows as given, and with the best state met on the way handed back on a stop.

Stalls in 1,000 solves, with the rows missed by more than 1 mm/s in brackets:

| Scene | Solver as it is | Refined, last state | Refined, best state |
| --- | --- | --- | --- |
| 15 bridges, 4 s | 32.9 (1,013) | 0.09 (3) | 0.09 (1) |
| `RedundantContactTests` | 7.4 (8), 4 of 4 pass | 1.6 (11), 4 of 4 pass | 1.6 (3), 4 of 4 pass |
| 12 heaps of 40 balls | 0.105 (9) | 0.002 (1) | 0.002 (1) |
| 48 heaps of 40 balls | 0.275 (93) | 0.233 (168) | 0.279 (104) |
| of these missed by 30 to 100 mm/s | 0 | 3 | 8 |
| heaps asleep, of 48 | 23 | 21 | 21 |
| Pyramid, worst tick, million instructions | 890 | not run | 1,134 |

Other rules for ending the refinement gave, in rows missed in the 48 heaps: up to 18 steps 204, and no step after a good first solve 262.

Cost of the best variant in instructions, order A B B A: drives6 +13.6 %, wheel +5.7 %, fan9 +5.3 %, lever +4.0 %, ropes10 +2.9 %, balloon6 +2.8 %, few5 +2.4 %, row20 +1.8 %, lift1 +1.6 %, heavy3 +1.2 %, cannon 0, heavy6 -1.0 %, stacked7 -7.1 %; lift3 +3.8 %, balls40 +6.7 %.

- **Why it was dropped.** On the 12 heaps of the bar it was better than today. Over 48 heaps that turned out to be chance: as many rows are missed as today, and 8 of them by more than today's worst. Ordinary machines would also get dearer, which the brief rules out.
- **Two tests of `StoppedSolveTests` would have to change with it.** The loaded bridge (seed 3) and the captured view of the energy certificate have no stopped solve any more.
- **Friction memory goes with it.** `45f80d48` is what brings seed 3 into the poses that stall, so it is reverted on this branch. Solver and friction memory become one later slice, [ENGINE-SOLVER-STALL](../deferred-work.md#engine-solver-stall), which also says where the patches are.

## R12 After the revert: the final code measured

`45f80d48` is taken back in `5b94e20c`. Main came in with `e83b7724`, `79bf418b`, `6342a2bb` and `d88a8ff7`, and the thinner Domino with `594d2c55`. The comparison below is this branch's C# against the live engine `79bf418b`. Both read this branch's part data, with the thin Domino, except where "thick" is written. None of the later merges changes the engine.

**Eight walls of thirty Dominoes, 30 s:**

| | Live game, thick Domino | Live engine, thin Domino | This branch, thin | This branch with `45f80d48`, thin |
| --- | --- | --- | --- | --- |
| Walls that stand | none, first Domino down at tick 316 to 388 | 8 | 8 | 8 |
| Most out of the plane | the wall falls | 2.42 mm | 2.30 mm | 0.63 mm |

**What one wall costs,** Debug, million instructions a tick. The first two rows are one wall from two starts. The others are averages over all eight walls, two starts each, the worst tick too:

| | Thick, live | Thin, live engine | Thin, this branch |
| --- | --- | --- | --- |
| The first 180 ticks, while both stand: mean of each start | 47 and 48 | 1,274 and 1,269 | 993 and 1,317 |
| The same: worst tick of both starts | 176 | 3,182 | 2,965 |
| 30 s: mean | 30 | 145 | 166 |
| 30 s: worst tick | 401 | 2,581 | 2,696 |
| 30 s: part of the ticks awake | 47 % | 12 % | 13 % |

The 30 s rows compare a standing wall with scattered bricks, so the first two rows are the fair ones: the thin wall costs 20 to 28 times as much while it is awake, which is 2 to 7 s of the 30. The cause is not traced. The engine before this slice costs the same with the thin Domino, so it is not the repairs.

**48 heaps of 40 balls in a tray, 20 s:** 15 sleep on the live engine, 15 here, 23 with `45f80d48`. From the 10th to the 20th second no ball moves more than 1.73 mm, except in start 17: 9.5 mm here, where one ball spins at 0.39 rad/s.

**An awake heap against a sleeping one,** 16 starts, 15th to 20th second: 12 are awake and cost 38 to 63 million instructions a tick, 4 sleep and cost 1.0.

**The test of that heap is changed.** It asked one start to sleep, and that start slept by chance. It now takes the first four starts of the series and asks that every ball stays in the tray and moves less than a pixel. Start 17 would break that limit.

**First wrong, then repeated:** in the first run of the wall columns all four builds read the part data of the last build. The tables above are the repeat.

## R13 The affected tests on the merged code

Main came in twice more. `eb5abbc0` merges `166a20c4`, the rope repair, which does change shared engine code. The costs in R12 were measured before it and are not repeated.

**The affected round ran on `eb5abbc0` and passed** in 25:17 (run `20270101T101237.3247600Z-9db96693`), with the rope classes in it:

| Test project | Passed | Failed | Skipped |
| --- | --- | --- | --- |
| CuriousContraptions.tests | 9,501 | 0 | 0 |
| E2eRunner.Tests | 399 | 0 | 0 |
| BundleElements.Tests | 292 | 0 | 0 |
| Coverage.Tests | 92 | 0 | 0 |
| WorkerAotGuard.Tests | 28 | 0 | 0 |
| Together | 10,312 | 0 | 0 |

The 15 deferred browser tests are left out. A first start, on `e2292c35`, ran no test: the command missed the name of a test project.

`69da238c` merges `a733a16c` on top. It changes an agent hook with its own tests in `E2eRunner.Tests` and some rule texts, and no game code. No run was made after it, so that new test class, `AgentHooksTests`, has not run in this lane.

The full round is still to come, on the final reviewed commit.

## R14 After the first review: names that last, and what Dominoes cost

Both reviewers failed `8a43ad68` for the cost of the thin Domino wall. The trace of that cost led to the names of box contacts.

**The fault.** The name of a contact point held which of the two boxes did the clipping. For two boxes that lie flat on each other that changes at the smallest rocking, so the point lost the mark that it carried load and the solver started without it. In the wall of thirty 188 points a tick were renamed on average, now 12. Two variants, a margin and a fixed direction, did not earn their place and were dropped.

**What it gives,** the wall of thirty thin Dominoes, three starts, Debug, million instructions a tick while awake:

| | Mean | Worst | Ticks until it sleeps |
| --- | --- | --- | --- |
| Old names | 950 to 1,369 | 2,383 to 2,968 | 173 to 232 |
| Lasting names | 712 to 791 | 1,902 to 2,322 | 172 to 173 |

**What Domino machines cost** with the lasting names, three starts each, in million instructions a tick. 160 was assumed to be what the browser manages in the 8.3 ms of a tick; Chrome showed later that this is too high (R16).

| Machine | Thin: ticks until rest | Thin: mean | Thin: worst | Thick: ticks until rest | Thick: mean | Thick: worst |
| --- | --- | --- | --- | --- | --- | --- |
| Chain of 20, knocked over by a ball | 752 to 777 | 15 to 16 | 97 | 3 of 21 parts move, the chain does not fall | 12 | 74 |
| Lying tower of 6, 10, 15 | 163 | 5 to 6, 10 to 11, 14 to 16 | 33, 43, 69 | | 4, 6, 8 | 35, 37, 42 |
| Lying wall of 6, 10, 15 | 163 to 168 | 12 to 13, 14, 24 | 32, 45, 75 | 476 to 960; 10 slides 0.1 to 0.2 m, 15 falls | 5, 10, 15 | 28, 42, 84 |
| Wall of 10, hit by a Bowling ball | never within 30 s | 42 to 106 | 279 | 430 | 11 | 42 |
| Wall of 30 | 172 to 173 | 712 to 791 | 2,322 | falls | 34 to 40 | 309 |

- **Wall of 30:** 132 to 133 ticks in one stretch are above 160, with the thick Domino 2 to 7 ticks.
- **The hit wall:** in 3,600 ticks 26, 32 and 340 are above 160, at most 7 in a stretch.

**Why the hit wall never sleeps.** The ball touches the wall and turns about the upright axis at 3 to 10 mrad/s. All 11 bodies stay awake with it, with the old names too. The Dominoes lie still. That is ENGINE-SPIN-REST, older than this slice.

**200 loaded bridges, 2 s:**

| | Bridges with a stopped solve | Stops | Hinge opens more than 0.2 mm in | Most | Awake at the end |
| --- | --- | --- | --- | --- | --- |
| Old names | 100 | 2,116 | 5 | 0.449 mm | 37 |
| Lasting names | 97 | 1,513 | 6 | 0.945 mm | 34 |

No bridge sags or falls. A hinge that is open by a millimetre for a tick does not show, so this is settled. The bridge test took one start, in which no solve stops any more. It now takes the six of the first twelve in which one does (0, 1, 2, 6, 9, 10) and reads the hinges after 2 s, against the 0.5 mm of a joint at rest. Start 2 is excepted by name from the sleep, because its planks stay awake on both engines.

**The lift and the heap once more,** million instructions a tick:

| | Live engine `79bf418b` | This branch before the names | With the names |
| --- | --- | --- | --- |
| Lift over three pulleys, ten starts | 2.68 | 2.67 | 2.22 |
| Heap of 40 balls, twelve starts | 31.3 | 34.8 | 34.8 to 34.9 |

- **The 9 % more that the lift cost is gone.** The build with the names also has main's rope repair (`166a20c4`), so the gain may come from there. All three builds read the present part data, in which the rope anchors differ from those of R12.
- **The heap still costs 11 % more** than on the live engine, −12 to +37 % from start to start. The names change nothing there.
- **The 13 ordinary machines,** two starts each, cost 0.3 to 2.0 % more than on the live engine, and the lift over one pulley 8 % more (2.04 for 1.89). Against this branch before the names they cost −0.1 to +1.2 %, and that lift 4 %.

**Other repairs from the review:**

- A contact that has opened lets go of its friction also when a release fires over its gap. The release's own row, which Push does not solve, counted as touching. On the code before, `SubstepPassesTests.AContactThatHasOpenedDoesNotRubAlsoWhenAReleaseFiresOverItsGap` fails.
- The machines now have cylinders that stand and lean, and every kicker scene runs over 200 seeds.
- The name test fails on the kernel with the old names, as it should.


## R15 Shared loads, and what a stopped solve leaves

**The fault.** With the lasting names one row of `DrivenSurfaceBindingTests` failed on the merged code: a box beside a running belt, its middle clearly over the still part, was dragged 0.28 to 0.92 m onto it. On main it stays. A box on two fixed parts can press on them in many ways that all carry it. Which one came out was chance, and friction reads how much presses on the belt.

**First attempt, dropped: all redundant contacts share their load evenly.** It cured the belt, but moved load also between contacts that all press one patch, where friction reads only the sum:

| Debug, million instructions a tick | Names alone | All shared |
| --- | --- | --- |
| Wall of 30, three starts, mean | 788, 709, 729 | 970, 834, 822 |
| The same, ticks until it sleeps | 172, 173, 173 | 233, 293, 232 |
| Pyramid of 30, three starts, mean | 316, 258, 267 | 431, 373, 346 |
| The same, ticks until it sleeps | 135, 75, 75 | 122, 75, 182 |
| 200 bridges, stopped solves | 1,513 | 2,023 |

**What stands: sharing only between contacts that press different patches.** Order A B B A, same parts:

| | Names alone | Shared between patches |
| --- | --- | --- |
| Wall of 30, mean | 787.1, 708.1, 725.4 | 788.6, 709.8, 727.4 |
| The same, ticks until it sleeps | 172, 173, 173 | 172, 173, 173 |
| Pyramid of 30, mean | 315.4, 257.8, 267.4 | 316.5, 258.3, 268.3 |
| The same, ticks until it sleeps | 135, 75, 75 | 135, 75, 75 |
| 200 bridges: with a stop, stops, awake | 97, 1,513, 34 | 97, 1,513, 34 |
| 48 heaps of balls that sleep | 15 | 15 |

- **Wall and pyramid hold no shared group at all.** The rest of the difference, 0.2 to 0.4 %, is the search for one.
- **Ordinary machines** cost up to 2.1 % more (five loose parts), the lift over three pulleys 0.7 %, the lever 0.4 %, the heap of 40 balls 1.5 %. Eight walls behave the same tick for tick.
- **Inside a group that presses several patches the split within a patch moves too,** because the moment has to balance.
- **Limits:** with its middle on the edge, to about 1 cm, a box may go either way. A box across two loose parts keeps the old split.
- **A surface without friction is left out of the sharing.** The belt test with a still side that has neither friction nor rolling resistance, one second, seven places of the middle from 13 cm beside the belt to 10 cm over it: the box travels 0.61 to 0.98 m onto the belt in every one, because the smooth side does not hold it. The two build orders differ by at most 2 cm. With a gripping still side they differ by up to 9 cm, and whether the box travels is the same in both. So the code stays, and the design names the limit.

**What a stopped solve leaves, read directly.** The bridge test now solves each substep a second time and reads how far contacts and hinges are from their targets. Against the solver from before the repair of stopped solves (`470fb4bc`), in m/s:

| Start | Stopped, any time: old, now | Stopped, from 0.25 s: old, now | Converged: old, now |
| --- | --- | --- | --- |
| 0 | 0.295, 0.018 | **0.021**, no stop | below 0.00001 |
| 1 | 0.199, 0.116 | no stop | 0.0003, 0.00001 |
| 2 | 0.025, 0.002 | no stop, 0.00004 | below 0.00001 |
| 6 | 0.306, 0.038 | **0.047**, no stop | 0.0033, below 0.00001 |
| 9 | 0.298, 0.543 | no stop | **0.059**, below 0.00001 |
| 10 | 0.048, 0.001 | **0.039**, no stop | 0.0024, below 0.00001 |

- **The bold ones are the two faults** that the test is there for, against the bounds 0.01 and 0.007. The bounds were set before and not changed.
- **The first bound is read from 0.25 s on.** While the boxes land, today's solver breaks it in starts 0, 1, 6 and 9 as well. It keeps the loads it has reached, but stalls before they are right, and two sweeps do not finish them. That is [ENGINE-SOLVER-STALL](../deferred-work.md#engine-solver-stall), with the loads of the worst substep. No hinge opens by a millimetre, and after 2 s all are shut.

**Before the hand-back.** The maintainability gate refused three methods of this slice. They are split into smaller ones with the same arithmetic, and `EmitBoxFaceContacts` left the list of exceptions. The Domino's film set-up (decision 24bf) is a Basketball that rolls down a Ramp into a row of four. In four native Runs, with the parts up to 5 cm and 1° off, all four fall within about 3 s.

**After the reviews of `393672df`.** No rule changed. Two cases are new: opposite faces of a box have different contact names, and the corners of a face that all press one patch keep the split of the solve. The design names the limit for surfaces without friction. ENGINE-SOLVER-STALL, ENGINE-LOADED-KICK and ENGINE-SPIN-REST go to the next solver slice together.

- **Finding classes that came back:** a limit measured by a quantity that it is meant to limit (the allowance), and state kept from the substep before without asking whether its reason still holds (both friction faults).
- **Defects left unresolved:** ENGINE-LOADED-KICK, with its seeds, in [deferred work](../deferred-work.md#engine-loaded-kick).
- **Capabilities found missing late:** none. ENGINE-SPIN-REST was already a story.

## R16 The merged build in Chrome (`dd26ff00`, 2 January 2027)

**Checks on `dd26ff00`,** the merge of the rope groove (`539f6b3a`):

- Coupling: 0 violations (contract 6881, model 9, intrusive 0), canary passed.
- Release build made. Pack check: the exported pack holds every file its catalogue names and nothing from outside the game's folders.
- `RopeLinedUpTests`, `RopeWheelRunTests`, `RopeWheelPlaneTests`, `RopeGuideTests`, `RopeTests` and `VisibleSolidColliderTests`, run because Weights at flanks and cheeks now share their loads: 387 passed, 0 failed, 0 skipped. No bound was changed.

**Seconds of the Run per second of real time.** Release build served locally, headless Chrome, load average of the Mac 23 to 55 on 16 cores, because other lanes were building. A quiet Mac was not measured.

| Machine | Runs | Speed |
| --- | --- | --- |
| Chain of 20 Dominoes that a Basketball knocks over (all fall) | 1 | 1.0 |
| Lying wall of 10, tower of 10 | 1 each | 1.0 |
| A Weight that swings on a rope over a Pulley; two Weights over a Pulley | 1 each | 1.0 |
| Wall of 10 hit by a Bowling ball | 4 | first second 1.0, then mostly 0.7 to 0.9, lowest 0.54; in three of them still about 0.75 after 25 s, in the one of 15 s back at 1.0 |
| Wall of 30 (`wall_live`) | 3 | 0.05 to 0.17 for most of the first 11 to 12 s, in which 1.4 s of the Run pass; then 1.0 |

- **The wall of 30 is slow for longer than was thought.** The page says "Running slowly" meanwhile. It is a known limit and the first acceptance figure of the next solver slice; the saves and the script are [kept](../evidence-random-machines/chrome.ts.txt), and [the entry](../deferred-work.md#thin-wall-cost) says how to repeat it.
- **The hit wall stays awake** because its ball turns on its place (ENGINE-SPIN-REST). The coordinator took its speed as about real time.

## R17 The typed lint merged (`0a523e17`, 2 January 2027)

**What the merge changes against `8341a526`:** `.oxlintrc.typed.json`, two records, 12 files of `tools/e2e` and `tools/workshop-close-findings.test.ts`. No C# file, project file, engine file or shipped script is among them (`git diff --name-only 8341a526`).

**Four conflicts,** three in `cat-014.test.ts` and one in `cat-023b.test.ts`. Each keeps what this slice expects of the thin Domino (both tiles fall, the tile starts 5° off upright) and reads the pose through the lint's `poseOf`.

**So both proofs on `8341a526` still hold:**

- **Full round:** 13,876 passed, 0 failed, 0 skipped, nothing reused (run 20270102T022831.3630460Z-4328832a). The game and every test project have the same source. Only tests that read the changed files as text, or run tools on them, can come out differently. Those classes run once more on the merge commit.
- **Coupling:** 0 violations (contract 6881, model 9, intrusive 0), canary passed. It reads the compiler logs of C# projects, and none of their sources changed.

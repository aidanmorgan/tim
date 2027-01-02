---
title: 'Random machines from fixed seeds, and no energy from nothing (ENGINE-RANDOM-MACHINES)'
type: 'repair'
created: '2027-01-01'
status: 'in-review'
baseline_revision: '7230a43d'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
---

# Engine: random machines

**Aim.** Players build machines nobody thought of. A test now builds 161 of them from fixed seeds, plays them through the real simulation and checks what always has to hold. The faults it was built to find are repaired in the general law: a light part pinched between heavier ones no longer shoots away, a part that has left a wall is no longer dragged along it, and a ball struck in a narrow gap no longer leaves with more energy than it had.

**Order.** The owner asked for these tests, starting from the seeds in which light parts are pinched ([deferred work](deferred-work.md)).

**Design authority.** Physics Core: [a contact that has let go does not rub](../../docs/design/physics-core-and-soa.md#let-go), [friction only brakes](../../docs/design/physics-core-and-soa.md#friction-only-brakes), the restitution energy cap in [§5.6](../../docs/design/physics-core-and-soa.md#restitution-pass), and the bounds of [§7](../../docs/design/physics-core-and-soa.md#game-grade-envelope). The text of the three rules is part of the diff.

## The faults and their repairs

| Fault | What a player sees | Cause | Repair |
| --- | --- | --- | --- |
| 1. Friction pushes | A ball of 0.03 kg between two heavy ones jumps from 1.9 to 22 m/s in a tick (seed 178) | A contact starts each substep with its friction of the substep before. When its sliding has turned round, that friction pushes along the motion. The one friction sweep steps by the mobility of the free light ball, which its neighbours really hold, and takes back a few percent only | After the exact solve in Relax, the energy that friction gives the island is worked out. If there is any, the contacts that give it are taken back to where friction gives least |
| 2. Friction of a contact that is gone | A ball that has bounced off a wall moves 8 to 40 mm aside in one tick (seeds 73, 126, 162, 181, 206) | Push, which moves the bodies, has no friction row, so nothing took back the friction kept from a contact that had just parted | Where the normal rows of a contact carry nothing in Push and the contact is open when the substep ends, its kept friction leaves Push, and Push is solved once more. Relax keeps it and bounds it by its own load |
| 3. A bounce that cannot be met | A ball struck down in a gap of its own size leaves with 163 J of 112.5 J | The floor asks the ball to bounce up, the ceiling holds it. The pass before its scaling then has 20 MJ, and the allowance for rounding in the energy cap was measured by that | The allowance is measured by the two energies that are compared |

- **The recorded guess was wrong.** Fault 1 does not come from the friction that the exact re-solve keeps.
- **Fault 3 was not in the plan.** The after-measurement of fault 1 found it, in seed 218 with kickers: 77.7 J from nothing in tick 634. It is older than this slice.
- **The repairs are one law for all contacts.** There is no threshold on mass, no named part, no second solver. Belts and motors keep what they pay: only the friction's energy against the contact's own target speed counts.
- **Tried and dropped:** starting from zero each friction whose sliding has turned round (the local cure). It left gains and took the grip from resting contacts. Taking back one contact at a time leaves a gain in seed 197, so the set grows until none is left.
- **Contacts of two boxes keep their names.** The name of a point held which of the two boxes did the clipping, and for boxes that lie flat on each other that changes at the smallest rocking. The point then lost the mark that it carried load, and the solver started without it; its friction goes by the pair and stayed. It is now named by the two faces that meet and the two sides that cross in it, whichever box clips. Where two edges lie exactly on each other the name can still change ([design](../../docs/design/physics-core-and-soa.md#box-contact-names)). Found while the cost of the thin Domino wall was traced.
- **Contacts share a load evenly.** A box on two fixed parts can press on them in many ways that all carry it, and which one came out was chance. With the lasting names the chance changed, and a box beside a running belt was dragged onto it; on main a box clearly over the belt did not move. After a solve the contacts of the same loose bodies now share their load as evenly as the balance allows, but only where they press different friction patches ([design](../../docs/design/physics-core-and-soa.md#shared-loads)). Contacts that all press one patch keep the split the solver gave them: friction reads their sum, which every split shares. So a wall or a pyramid whose bodies meet in one patch a pair is solved as before. Motion, waking and sleeping do not read the share; friction does. Three limits: a box whose middle is within about 1 cm of the edge may go either way; a box across two loose parts keeps the old split; and so does a box across a surface without friction and a gripping one.

**Deleted:** the old allowance of the energy cap, and the old numbering of box contacts.

## Before and after

The probe that recorded the fault ([`GainCompare`](evidence-strong-parts/GainCompare.cs.txt)), the same scenes on both builds, ticks without a kick:

| Scenes | Before | After |
| --- | --- | --- |
| 400 without kickers | 19 scenes gain, 624 J in all, 46.7 J at worst, up to 22.5 % in a tick | none |
| 1,320 with kickers | 29 scenes gain, 663 J in all, 85.6 J at worst | none |

In ticks with a kick, 3 of the 1,320 scenes gained more than the kickers paid, 63 J in all; after the slice none does.

220 seeds of each mix of the new machines, 5 s each: before the repair 28, 14, 0 and 24 of them gained energy; after it none.

"Before" in this table is the engine of `8885b2cd`.

**Which code the figures come from.** The branch held a third repair for a while, friction remembered as one direction in space (`45f80d48`). It is taken back, because it kept a loaded bridge awake (see [What stays open](#what-stays-open)). The 400 scenes without kickers, rest and grip, the walls, the heaps and the Cost section are measured after that, but before the lasting contact names, except where the names are mentioned. Measured with the names: the loaded bridges, the Domino machines, the lift and the heap of 40 balls ([R14](run-logs/spec-engine-random-machines.md)). Measured with `45f80d48` still in it, and not repeated: the 1,320 scenes with kickers, the 220 seeds of each mix, the 400 struck stacks, the bounces, and the 360 directions of a standing Weight. The fixed 161 machines of the test run on the final code.

**Rest and grip** before the names, ten neighbouring starts each, movement from 2 s to 10 s:

| Scene | Result |
| --- | --- |
| Belt | Load 0.02 mm behind |
| Slope, wall, pyramid, brake | No movement |
| Box on a rope | 0.7 to 4.6 mm |
| Light plates under a heavy one on a slope | At most 0.9 mm; all sleep |
| Loaded bridge of hinged planks | At most 0.03 mm; all sleep, as on the live engine, one of them at tick 202 for 145 |
| Heap of 18 | Up to 162 mm; 4 of 10 sleep |

**200 loaded bridges** of random planks and boxes, with the names, 2 s: none sags or falls, and a hinge opens by 0.95 mm at most, in one of them. 34 are still awake, 37 with the old names.

**Eight walls of thirty thin Dominoes** stand and sleep, as on the live engine with the same Domino. In the first second they leave their plane by up to 2.3 mm (live engine 2.4 mm). With the thick Domino of the live game all eight fall.

**A heap of 40 balls in a tray** comes to rest to the eye, but 33 of 48 starts are still awake after 20 s, on the live engine as here.

**The struck stack.** Of 400 random starts 20 do not sleep (without the slice 26). In each of the 20 the ball turns on its place about the upright axis and nothing else moves, which is ENGINE-SPIN-REST.

**The bounce itself.** Basketball, Tennis ball, Pool ball and Bowling ball, dropped from two heights: on the bench and on the Trampoline every height they return to is the same to 0.1 mm as before. On the Bumper, struck off its middle, the later heights differ by at most 5 mm in 4.6 m.

**Changed existing tests**, for the reviewers:

- `IslandSleepTests.ARolledBallWakesASleepingStackAndTopplesIt` no longer asks on which side the top box ends. Without this slice it ends on the ball's side in 10 to 15 of 61 neighbouring starts too, so the scene never settled it. It now asks that the struck box goes more than 0.1 m away from the ball, which held in all 61 starts on both engines.
- **`RestingIslandTests.AHeapOfBallsInATrayFallsAsleep` lost an assertion.** It asked that the heap sleeps, from one start that did so by chance: 33 of 48 starts do not, on the live engine as here. It is now `AHeapOfBallsStaysInItsTrayAndComesToRest`. It takes the first four starts of a series, whatever they do, and asks that every ball stays in the tray and moves less than a pixel of the nearest view, 8.9 mm, from the 10th to the 20th second. A heap that creeps as the faulty Weights did would go 20 to 60 mm. Start 17 of the series would break the limit, with 9.5 mm. No test asks a heap of balls to sleep any more; that fault is [recorded](deferred-work.md#heap-stays-awake).
- `StandingWallTests.AWallOfDominoesStandsInItsPlaneAndFallsAsleep` came with the merged Domino work. Its limit out of the plane goes from 2 to 5 mm, the Temporary Penetration of §7, as for the other walls of that class. Nothing was behind the 2 mm, and the wall reads 1.94 mm. A wall of thick Dominoes ends 1.4 m out of the plane.
- **`StoppedSolveTests.AStoppedSolveHoldsTheHingesOfALoadedBridge` has other starts, and reads the two faults it is there for directly.** With the lasting names no solve stops any more in its one start, 3, so it no longer tested the stop rule. It takes the six of the first twelve starts in which one does. Start 2 is excepted by name from the sleep, because its planks stay awake, with the old names too. Each substep is solved a second time through the kernel's test interface: from 0.25 s on, when the boxes have landed, a stopped solve may leave a contact or hinge moving less than 0.01 m/s past its target (the fault leaves 0.020), and a converged one at any time less than 0.007 (the fault 0.014). The solver from before the repair of stopped solves breaks the first in starts 0, 6 and 10, and the second in start 9. During the landing a stopped solve still leaves up to 0.54 m/s; that is [ENGINE-SOLVER-STALL](deferred-work.md#engine-solver-stall), and a player sees nothing of it. The hinges are read at every tick against 5 mm, a gap that shows, and after 2 s against 0.5 mm, Joint Rest Error, which is a bound for rest: in start 9 a hinge opens 0.95 mm in the sixth tick.
- **`DrivenSurfaceBindingTests.AdjacentOrdinaryFaceDoesNotAcquireItsNeighboursDrive`** has its middle row at 5 cm beside the driven face, in both orders of declaration, and no longer exactly on the edge. There both sides carry the same, so there is no answer a player could expect; its limit of 5 cm stays. `SharedLoadTests` asks the rest: beside the belt a box stays, over it a box travels, in both orders of building; and load that moves from point to point ends no touch and wakes nothing.
- Three tests and one row of a fourth came with `45f80d48` and left with it ([list](deferred-work.md#engine-solver-stall)). None of them was ever on main.

## Cost

Processor instructions in a Debug build, this branch against the live engine `79bf418b` with the same parts, order A B B A, starts varied.

- 13 ordinary machines, two starts each, with the names: twelve cost 0.3 to 2.0 % more. The lift over one pulley costs 8 % more, 2.04 for 1.89 million instructions a tick.
- **The lift over three pulleys costs 17 % less**, ten starts, −16 to −20 %: 2.22 for 2.68 million instructions a tick, and its worst tick is the same. Before the names and main's rope repair it cost 9 % more. Which of the two brought the gain was not separated.
- **A heap of 40 balls costs 11 % more**, twelve starts, −12 to +37 %: 34.8 for 31.3 million instructions a tick. The names change nothing there.
- 150 standing parts +1 %, 33 driven ones +0.7 %, and a heap of 120 balls −9 % and +7 % (two starts). These are older: both sides are code from before the repair of fault 3 and before the merges.
- The pile of 256 was not measured.
- **An awake heap of 40 balls in a tray** costs 38 to 63 million instructions a tick, a sleeping one 1.0.

**A pyramid of 30 Weights** set down and left for 30 s, seven starts, in million instructions, averaged over the starts:

| Engine | Worst tick | Mean of a tick | Ticks until it sleeps |
| --- | --- | --- | --- |
| `8159c01b`, live before the slice, the same engine as `79bf418b` | 1,521 | 385 | 3 of 7 within 30 s |
| Final | 861 | 10 | 92 |

The gain comes from the merged repair of the cylinder's reach (`4e220e71`), which alone gives the same figures.

**A wall of thirty thin Dominoes costs 20 to 28 times a wall of thick ones**, over the first 180 ticks, while both stand, two starts, in million instructions a tick:

| | Thick, live game | Thin, live engine | Thin, this branch |
| --- | --- | --- | --- |
| Mean of each start | 47 and 48 | 1,274 and 1,269 | 993 and 1,317 |
| Worst tick of both | 176 | 3,182 | 2,965 |

Over 30 s, averaged over eight walls with two starts each, the figures are 30, 145 and 166 in the mean and 401, 2,581 and 2,696 in the worst tick. That row compares a standing wall with scattered bricks, because the thick walls fall. Eight thin walls in one scene reach 18,000. The repairs are not the reason, as the middle column shows.

**With the lasting contact names** the wall of thirty costs 710 to 790 million a tick until it sleeps after 1.4 s, for 950 to 1,370 with the old names, three starts each. Most of the cost is left. It comes from the solver, which has far more contacts than it needs and changes the chosen ones again and again; why is not proven ([entry](deferred-work.md#thin-wall-cost)). It is a known limit, and an engine slice of its own follows.

**What a player usually builds of thin Dominoes stays cheap.** A chain of 20 that a ball knocks over, and lying towers and walls of 6, 10 and 15, have no tick above 97 million instructions. A wall of 10 that a ball hits lies still but never sleeps, because the ball turns on its place against it (ENGINE-SPIN-REST, as with the old names). It costs 42 to 106 million a tick for as long as the Run lasts. In Chrome, on a loaded Mac, the chain and the standing wall and tower of 10 keep real time, and the wall that is hit runs at mostly 0.7 to 0.9 of it. The coordinator accepts that as about real time ([R16](run-logs/spec-engine-random-machines.md)).

## What must hold

| Row | Scenario | Expected | Where |
| --- | --- | --- | --- |
| R1 | 161 machines of balls, boxes, cylinders (lying, standing, leaning), planks, hinges, sliders, ropes, motors and belts in a closed room, 5 or 8 s | No refused tick, no place or speed that is no number | `RandomMachineTests.EveryMachineRunsToItsEnd` |
| R2 | The same | No part leaves the room or enters a fixed part | `…NoPartLeavesTheClosedRoomOrEntersAFixedPart` |
| R3 | Those without a motor | No energy from nothing, by Island Energy of §7 | `…NoMachineWithoutAMotorGainsEnergy` |
| R4 | All | Joints hold: 0.5 mm at rest (§7), and less than half the part's thickness while it moves, where §7 sets no bound | `…HingesSlidersAndRopesHold` |
| R5 | All, at rest | No part deeper than 1/512 m | `…NothingSinksIntoAnotherAtRest` |
| R6 | All that a player sees standing still, without a motor | They sleep | `…AMachineThatStandsStillFallsAsleep` |
| R7 | The 30 that only fall | More than a third come to rest, so R5 and R6 say something | `…EnoughMachinesComeToRest` |
| R8 | A kicker under a ball, alone and pressed by one to three others, 200 seeds | Pressed it still kicks, and it spends at least half of what it spends alone, seed 35 excepted | `…AKickerPaysForAPressedBallInACrowdAsForTheBallAlone` |
| R9 | A ball driven at 15 m/s in a gap 5 mm wider than itself | No more energy after the hit than before | `RestitutionRunTests.ABallDrivenAgainstTheFloorOfANarrowGapGainsNoEnergy` |
| R10 | A ball of 0.3 kg pinched between two of 10 kg, no gravity | No tick ends with more than 1.02 times the energy of the one before | `WorkshopPhysicsLawFrictionTests.ALightBallPinchedBetweenTwoHeavyOnesGainsNoEnergyFromFriction` |
| R11 | A spinning ball that has struck a wall, from ten starts | Once it has left, it strays less than 1 mm a tick from its way | `…ABallThatHasLeftAWallIsNoLongerDraggedAlongIt` |
| R12 | A tall box that rocks on an equal one | Its four contacts keep their names | `BoxContactNameTests.ContactsOfTwoBoxesThatRockOnEachOtherKeepTheirNames` |
| R13 | A box that tips over its edge | It gets new contacts | `BoxContactNameTests.ABoxThatTipsOverItsEdgeGetsNewContacts` |
| R14 | A box across the edge of a moving and a still surface, its middle 5 and 10 cm to either side, either one built first | It follows the side under its middle | `SharedLoadTests.ABoxAcrossTheEdgeOfAMovingSurfaceFollowsTheSideUnderItsMiddle` |
| R15 | A box across two scales while a ball rolls over it | Each scale feels it all the time, no touch ends, and it sleeps | `SharedLoadTests.LoadThatMovesBetweenContactPointsEndsNoTouchAndWakesNothing` |
| R16 | A push on the four corners of a face, each on a tile of its own | They share it as evenly as the balance allows; velocity, push and moment are unchanged. Control: with all four on one patch they keep the split of the solve | `RedundantContactTests.TheFourCornersOfAFaceShareAPushTowardsAnyOfThem`, `TheCornersOfAFaceOnOnePatchKeepTheSplitOfTheSolve` |

- **A failure** names seed, tick and the smallest machine that still shows it.
- **Not checked, by design:** a machine with a running motor or belt need not sleep, because the rest rule keeps awake what they touch. A ball that spins on its place keeps a machine awake; that is the open story ENGINE-SPIN-REST.
- **Excepted by name from half the share, not from the test:** seed 35 of R8, the open entry [ENGINE-LOADED-KICK](deferred-work.md#engine-loaded-kick).
- **On the kernel with the old names** R12 fails. R13 passes on both: it guards against names that outlast the contact.
- **Without the repairs** R3 fails in 27 machines or more, R9 with 163 J, R10 with 48.0 J after 42.6 J and R11 with 10.2 mm. R10 and R11 were run on the engine of `8885b2cd`.
- **The growing set** of fault 1 is held by seed 197 in R3: taking back one contact at a time left its gain there.

## What stays open

- **Weak kicks under a load** ([ENGINE-LOADED-KICK](deferred-work.md#engine-loaded-kick)). In 11 of the 12 kicks that seemed dead the ball did not press the kicker, so nothing was due. Three scenes of the old probe and seed 35 pay a part only, because a group with a kick is solved at most twice.
- **Friction is still remembered along two directions that can change places**, and the exact solver stalls on an almost straight bridge. The cure of the first waits on the second, three attempts at which were dropped ([ENGINE-SOLVER-STALL](deferred-work.md#engine-solver-stall)).
- **Heaps of balls often stay awake** ([entry](deferred-work.md#heap-stays-awake)), and **a wall of thirty thin Dominoes runs slowly at first**: in Chrome on a loaded Mac its first 1.4 s take about 11 to 12 s, then it keeps real time ([entry](deferred-work.md#thin-wall-cost)).
- **A standing Weight in a corner can stay awake**, where the floor ends exactly at the walls: 23 of 360 directions (`83014abf`, with `45f80d48`), on the live engine 36. Nothing of it shows. The cause is the contact of a cylinder with a box's edge ([entry](deferred-work.md#cylinder-deep-in-a-solid)).
- **Recorded, not repaired:** [wheels go deep into a corner](deferred-work.md#wheel-depth-in-corner), [parts on their rim stay awake in a corner](deferred-work.md#rim-in-corner-awake), [second solves that change nothing](deferred-work.md#second-push-moves-nothing).
- **Not touched:** the burst of 120 balls, a cylinder against a box edge, the measuring of askew boxes.

[Run log](run-logs/spec-engine-random-machines.md)

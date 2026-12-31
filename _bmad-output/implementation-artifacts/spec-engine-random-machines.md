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
| 2. Friction of a contact that is gone | A ball that has bounced off a wall moves 8 to 40 mm aside in one tick (seeds 73, 126, 162, 181, 206) | Push, which moves the bodies, has no friction row, so nothing took back the friction kept from a contact that had just parted | Where the normal rows of a contact carry nothing in Push, its kept friction leaves Push, and Push is solved once more. Relax keeps it and bounds it by its own load |
| 3. A bounce that cannot be met | A ball struck down in a gap of its own size leaves with 163 J of 112.5 J | The floor asks the ball to bounce up, the ceiling holds it. The pass before its scaling then has 20 MJ, and the allowance for rounding in the energy cap was measured by that | The allowance is measured by the two energies that are compared |

- **The recorded guess was wrong.** Fault 1 does not come from the friction that the exact re-solve keeps.
- **Fault 3 was not in the plan.** The after-measurement of fault 1 found it, in seed 218 with kickers: 77.7 J from nothing in tick 634. It is older than this slice.
- **The repairs are one law for all contacts.** There is no threshold on mass, no named part, no second solver. Belts and motors keep what they pay: only the friction's energy against the contact's own target speed counts.
- **Tried and dropped:** starting from zero each friction whose sliding has turned round (the local cure). It left gains and took the grip from resting contacts. Taking back one contact at a time leaves a gain in seed 197, so the set grows until none is left.

**Deleted:** the old allowance of the energy cap. Nothing else is replaced.

## Before and after

The probe that recorded the fault ([`GainCompare`](evidence-strong-parts/GainCompare.cs.txt)), the same scenes on both builds, ticks without a kick:

| Scenes | Before | After |
| --- | --- | --- |
| 400 without kickers | 19 scenes gain, 624 J in all, 46.7 J at worst, up to 22.5 % in a tick | none |
| 1,320 with kickers | 29 scenes gain, 663 J in all, 85.6 J at worst | none |

In ticks with a kick, 3 of the 1,320 scenes gained more than the kickers paid, 63 J in all; after the slice none does.

220 seeds of each mix of the new machines, 5 s each: before the repair 28, 14, 0 and 24 of them gained energy; after it none.

**Rest and grip**, ten neighbouring starts each. A belt carries its load 0.02 mm behind; a brake holds without slipping; slope, wall and pyramid do not creep. Stacked plates creep 0 to 3 mm (before 3 to 14) and sleep in 10 of 10 (before 9). A heap creeps 0.001 to 171 mm (before 0.013 to 174) and sleeps in 3 of 10 (before 4). That is inside the spread of the starts. Measured again after the repair of fault 3, with the same result.

A loaded bridge of hinged planks sleeps in 10 of 10. The first form of repair 2 kept one awake, because it took the kept friction from Relax too ([run log](run-logs/spec-engine-random-machines.md), R6).

**The bounce itself.** Basketball, Tennis ball, Pool ball and Bowling ball, dropped from two heights: on the bench and on the Trampoline every height they return to is the same to 0.1 mm as before. On the Bumper, struck off its middle, the later heights differ by at most 5 mm in 4.6 m.

## Cost

Processor instructions, order A B B A, starts varied.

All on the final code, except where it says otherwise.

- 13 ordinary machines: within 1 %, one start of a light one +1.6 %.
- **The lift over three pulleys costs 4 % more**, ten starts, +0.6 to +7.8 %: 2.24 for 2.15 million instructions a tick. It is no spread: all but one of the ten now cost the same, where they used to differ.
- 150 standing parts +1 %, 33 driven ones +0.7 %, both measured before the repair of fault 3, which changes one sum.
- **A heap of 40 balls costs 4 to 9 % more**, three starts. Its worst tick goes from 122 to 129, 101 to 126 and 134 to 148 million instructions. Contacts part all the time there, so Push is solved a second time.
- A heap of 120 balls: −9 % and +7 %, two starts, so no trend.
- The pile of 256 was not measured.

## What must hold

| Row | Scenario | Expected | Where |
| --- | --- | --- | --- |
| R1 | 161 machines of balls, boxes, planks, hinges, sliders, ropes, motors and belts in a closed room, 5 or 8 s | No refused tick, no place or speed that is no number | `RandomMachineTests.EveryMachineRunsToItsEnd` |
| R2 | The same | No part leaves the room or enters a fixed part | `…NoPartLeavesTheClosedRoomOrEntersAFixedPart` |
| R3 | Those without a motor | No energy from nothing, by Island Energy of §7 | `…NoMachineWithoutAMotorGainsEnergy` |
| R4 | All | Joints hold: 0.5 mm at rest (§7), and less than half the part's thickness while it moves, where §7 sets no bound | `…HingesSlidersAndRopesHold` |
| R5 | All, at rest | No part deeper than 1/512 m | `…NothingSinksIntoAnotherAtRest` |
| R6 | All that a player sees standing still, without a motor | They sleep | `…AMachineThatStandsStillFallsAsleep` |
| R7 | The 30 that only fall | More than a third come to rest, so R5 and R6 say something | `…EnoughMachinesComeToRest` |
| R8 | A kicker under a ball, alone and pressed by one to three others, 199 seeds | Pressed it spends at least half of what it spends alone | `…AKickerPaysForAPressedBallInACrowdAsForTheBallAlone` |
| R9 | A ball driven at 15 m/s in a gap 5 mm wider than itself | No more energy after the hit than before | `RestitutionRunTests.ABallDrivenAgainstTheFloorOfANarrowGapGainsNoEnergy` |

| R10 | A ball of 0.3 kg pinched between two of 10 kg, no gravity | No tick ends with more than 1.02 times the energy of the one before | `WorkshopPhysicsLawFrictionTests.ALightBallPinchedBetweenTwoHeavyOnesGainsNoEnergyFromFriction` |
| R11 | A spinning ball that has struck a wall, from ten starts | Once it has left, it strays less than 1 mm a tick from its way | `…ABallThatHasLeftAWallIsNoLongerDraggedAlongIt` |

- **A failure** names seed, tick and the smallest machine that still shows it.
- **Not checked, by design:** a machine with a running motor or belt need not sleep, because the rest rule keeps awake what they touch. A ball that spins on its place keeps a machine awake; that is the open story ENGINE-SPIN-REST.
- **Left out by name:** seed 35 of R8, the open entry [ENGINE-LOADED-KICK](deferred-work.md#engine-loaded-kick).
- **Without the repairs** R3 fails in 27 machines or more, R9 with 163 J, R10 with 48.0 J after 42.6 J and R11 with 10.2 mm. R10 and R11 were run on the engine of `8885b2cd`.
- **The growing set** of fault 1 is held by seed 197 in R3: taking back one contact at a time left its gain there.

## What stays open

- **Weak kicks under a load** ([ENGINE-LOADED-KICK](deferred-work.md#engine-loaded-kick)). In 11 of the 12 kicks that seemed dead the ball did not press the kicker, so nothing was due. Three scenes of the old probe and seed 35 pay a part only, because a group with a kick is solved at most twice.
- **Not touched:** the burst of 120 balls, a cylinder against a box edge, the measuring of askew boxes.

[Run log](run-logs/spec-engine-random-machines.md)

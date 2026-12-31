---
title: 'Walls stand, and large piles cost less: one ascent for every island (ENGINE-LARGE-ISLAND, first slice)'
type: 'performance'
created: '2026-12-31'
status: 'in-progress'
baseline_revision: '9fb885f3'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
---

# Engine: large islands, first slice

**Aim.** Walls of equal bricks stand, and a pile of many loose parts costs much less. Main's solver chooses which contacts carry load in two phases. Where more contacts touch than are needed to hold the parts, it comes back to a choice it already had and gives up. A wall then sinks into the floor, and a pile costs seconds a tick. This slice replaces both phases by one rule, the [ascent](#the-rule), for every size of island.

**Story.** [ENGINE-LARGE-ISLAND](../planning-artifacts/epics.md) stays open. A pile of 256 parts is still too slow to play with; the [next slices](#what-comes-next) go on.

**Design authority.** [Physics Core §8, the ascent](../../docs/design/physics-core-and-soa.md#dual-ascent) and *Termination*. That text is part of the diff.

## What it brings

Native Debug build, `666cbde5` against main's solver, on the same machine. Instructions are the measure, because the machine is shared. "Stopped" counts the solves that end without an answer, by the [stop rule](#a-solve-that-stops).

### Walls and pyramids, 30 s, six starts each

| Scene | This slice | Main |
| --- | --- | --- |
| Wall in closed bond, 27 bricks | stands, 0.20 mm deep, asleep, 0 stopped | bricks 2 to 7 mm down by ticks 5 to 8 |
| Wall shifted by a quarter, 24 bricks | the same | the same |
| Pyramid of 28 cubes | the same | 83 to 135 stopped by ticks 16 to 20 |
| Pyramid of 15 cubes | the same | 513 to 629 stopped by ticks 53 to 62 |

The limit for sinking is 1.95 mm. Main's runs were cut off after 100,000 factorisations, which they used up in the ticks named. No start gains energy here. The whole 30 s take 3 to 337 G instructions.

### Piles and heaps

| Scene | Main, G instructions | This slice | Stopped, main | Here |
| --- | --- | --- | --- | --- |
| Pile of 256 mixed bodies, 3 s, even start | 77 | 46 | 0 | 0 |
| The same, set off by up to 1 mm | 1,753 | 321 | 54 | 1 |
| 120 balls, 30 s, start 1 | 2,712 | 1,736 | 64 | 28 |
| Start 2 | 2,212 | 1,485 | 47 | 0 |
| Start 3 | 2,753 | 1,547 | 106 | 295 |
| Start 4 | 1,762 | 1,268 | 35 | 32 |

- **The heaps lie quieter.** After 10 s the fastest ball moves at 0.5, 23, 1.6 and 3.7 mm/s in the four starts, against 29, 67, 30 and 8 on main. Neither tree puts the balls to sleep.
- **One ball goes on spinning.** At 30 s the fastest spin is 0.0004, 0.69, 0.03 and 0.34 rad/s, on main 0.002, 0.55, 0.23 and 0.05: higher in two starts, lower in two. It has [its own item](deferred-work.md#ball-keeps-spinning).

### The worst single tick

A tick of 8 G instructions is a halt that a player sees.

| Scene | Main, G instructions | This slice |
| --- | --- | --- |
| Pile, even start | 0.67 | 0.71 |
| Pile, set off by up to 1 mm | 18.8 | 2.1 |
| 120 balls, start 1; after its first 10 s | 103.5; 103.5 | 14.7; 0.9 |
| Start 2 | 18.5; 10.2 | 4.0; 1.2 |
| Start 3 | 45.2; 45.2 | 8.2; 8.2 |
| Start 4 | 12.4; 4.2 | 4.7; 4.7 |

- **So the halts are shorter, not gone.**
- **Worse than main in two places.** The even pile's worst tick is 6 % heavier; both trees have it at tick 34, and no solve stops there. In the last 20 s of start 4 the worst tick is 12 % heavier.
- **A burst in start 3, seconds 13 to 15.** About 250 of its 295 stopped solves come there, in one group of about 370 rows. These 2 s take 262 G instructions, about 12 s of computing by the counted cycles. Main takes 134 G there, about 6 s, and has no halt (0.9 G at worst against 8.2). Main's halt in this scene comes at second 22, with 45 G. No ball moves faster than 1.6 mm/s during the burst.
- **Start 1 is about twice as heavy as main in the same seconds 13 to 15,** 143 against 73 G instructions, without a halt.
- **A smaller limit on a solve's work was considered and not taken.** Every solve of the burst ended because a choice came back, none at the limit. Half of all stopped solves need at most 18 turns, the longest 327. A limit low enough to matter would also cut solves that finish today. Small stacks cut short on purpose are left approaching at 0.08 to 0.26 m/s in the middle case.

### Machines, 2.5 s each

Instructions against main: 8 stacked weights −31 %; a heavy weight on three light ones −20 %; a stack on six −19 %; 9 balls on a Fan −1.2 %; the other ten scenes −0.8 % to +1.3 %. These are rows of parts, driven belts, ropes, a wheel, lifts, Balloons, a lever, few parts and a cannon. In all 14 the parts end in the same motion, with as many solves and no stopped one.

## The rule

1. Every contact carries a load, always within its bounds, starting from none.
2. The loads move towards what the present choice of contacts asks for, until the first contact runs out of load. It lets go.
3. Where contacts depend on each other, load passes between them before the bodies move.
4. When all loads have arrived, the contacts that the parts press into join: the most violated first, at most one on each body.
5. If that leads back to the same choice, the remaining violated contacts are asked one at a time, each once.
6. When no contact is violated, that is the answer. It is accepted by the same energy check as on main.

Push and Relax each start from the contacts that the same pass chose in the previous substep.

One path for every size of island. No threshold on the number of bodies, no second solver, `f32` only. The rows, bounds and certificate are main's, and the exact row solver stays (owner decision 24af).

**Deleted:** both phases, the parametric release, and this branch's earlier exchange of redundant contacts.

## A solve that stops

In `f32` a choice can still come back, and there is a limit on the work. Such a solve ends by the stop rule: two projected sweeps, as on main, but from the loads that the ascent had reached. If the result breaks the energy check, the same two sweeps start from no load. It is the same rule with another start.

Before the repair the stop rule threw the ascent's loads away. 1,000 stacks of four boxes that lean at the edge of redundancy, middle and worst case of the stopped ones:

| After a stopped solve | Repaired | Before the repair | Main |
| --- | --- | --- | --- |
| Stopped solves | 61 | 61 | 623 |
| Two boxes approach at | 3.5e-7; 0.0088 m/s | 0.63; 0.81 | 0.60; 1.03 |
| Off the exact answer | 1.3e-4; 0.019 m/s | 0.67; 0.89 | 0.68; 0.95 |
| Work on contacts that part | 7.8e-7; 0.047 J | 0.061; 0.265 | 0.053; 0.61 |
| Deepest in the next second | 0; 0.018 mm | 1.31; 1.69 | 1.27; 2.38 |
| Energy gained in that second | 0; 0.11 mJ | 40; 62 | 38; 105 |

- **Four of the 61 are worse than before,** three by less than 3e-7 m/s. The fourth, stack 159, goes from 7.5e-5 to 8.8e-3 m/s. The test's bound is 0.01, so a change in the order of the rows, in rounding or in the sweeps can move that stack past it.
- **The start from no load** was used 5 times in the 355 stopped solves of the balls, never in the pile, the walls, the machines or these stacks. A captured solve reaches it in `StoppedSolveTests`.
- **The 355 stopped solves of the balls** leave bodies approaching at 0.0004 m/s in the middle case and 0.065 m/s in the worst, 0.14 mm in a substep. All pass the energy check.
- **200,000 small random stacks:** 4,069 stopped, 60,218 with this branch's earlier exchange.

## What must hold

| Row | Scenario | Expected | Where |
| --- | --- | --- | --- |
| A1 | A box on four corners, one more than it needs, is pushed down at four places | It stays, the corners carry the push and its moment within 1 %, and none pulls | `RedundantContactTests` |
| A2 | 1,000 stacks of four pushed boxes whose contacts lean at the edge of being redundant | No contact lets boxes approach, pulls, or adds energy, and the pushes account for the velocities, whether or not the solve stopped | `RedundantContactTests` |
| A3 | The stacks whose solve stopped, for one second more | No box sinks, no stack is lifted | `RedundantContactTests` |
| A4 | Walls in two bonds and a pyramid, each evenly built and set off a little, 30 s | They stand, sink less than 1.95 mm and sleep; stopped solves are the exception | `StandingWallTests` |
| A5 | A wall whose last bricks reach past their support by 0.5 mm | The top one tips | `StandingWallTests` |
| A6 | A light cube under a heavy one, over many ratios of mass | Neither sinks nor jumps. A cube that gives way falls 44 mm in 0.1 s | `StackMassRatioTests` |
| A7 | A coasting drum held by its hinge and by a block at its rim | The ball on its belt slows no more than the bearing asks | `TouchedDrumBeltTests` |
| A8 | A drive needs 54 W of a 60 W source, paid by a shaft of 10 to 1,000 kg·m² | It holds 6 rad/s within 2 % at every simulation rate, as on the mains | `ShaftSupplyTests.Energy` |

- **In A2 a stopped solve has its own bound for the work on contacts that part,** 0.13 J, half of the 0.265 J that the fault left at worst. Finished solves keep 0.006 J. A bound at half of the fault's middle case, 0.03 J, would fail at stack 159.
- **Left out of A7, openly:** a drum 50 or 100 µm off its axis. There the solve brakes the drum by itself, on main as here ([deferred work](deferred-work.md)).
- **`TheFairMovingSceneLaunchesAndSinksNoPart`** no longer asks that some solve stops, because none has to. A2 and A3 read the stopped solves.

## Checks at handoff

Every run: 0 failed, 0 skipped. The groups overlap, so their totals do not add up. The full round is still to come, once, on the final reviewed commit.

| Check | On | Result |
| --- | --- | --- |
| Physics laws, stacks, stopped solves, redundant rows | `666cbde5` | 980 passed |
| Drives, belts, ropes, hinges, shaft supply | `666cbde5` | 1,191 passed |
| Lessons; rest and carried state | `666cbde5` | 330 and 316 passed |
| Parts, static gates and guards | `666cbde5` | 1,895 passed |
| Rows A1 to A7 | `666cbde5` | 256 passed |
| Search effort in the pile (R2) | `666cbde5` | passed |
| Rows A1 to A3 with their final bounds | `48a4c81f` | 3 passed |
| Registration, source scans, static gates, rows A1 to A3, and the seven parts of element batch 3, which had never run with this solver | `f2b15c13` | 3,079 passed, and 480 in the tool projects |
| Maintainability gate, policy, `npm run lint:check` | `f2b15c13` | passed |

After `666cbde5` the branch changed one test class, the complexity list and documents. It then merged main `1f0ca479` and main `021f595e`. Neither merge changes a solver file, so the figures above were not measured again.

## Run log

- **The spring method, given up.** The slice first tried to solve all rows of an island at once, each as a stiff spring. Light bodies under heavy ones failed from a mass ratio of 4,096.
- **The exchange of redundant contacts, replaced.** The next version kept main's phases and let one contact take another's place by arithmetic. The pile became 1.8 to 3.4 times cheaper, but heaps of balls gained nothing, and walls still sank: the reviewer's wall showed it. A better exchange would not have helped, because the phases themselves go round.
- **Found on the way to the ascent, and repaired.** A final step that kicked the bodies when contacts joined without changing the motion. An equality row that depended on a contact was dropped, a hole that main has too; equality rows are now taken first. An exception for the friction of chains, no longer needed, is gone.
- **The stop rule threw the answer away.** See [above](#a-solve-that-stops).
- **One start misleads.** A single heap looked 28 % dearer, and one pile looked as if it settled sooner. Other starts showed the opposite. Every heap here is measured from several.

## What comes next

1. **A row joins or leaves on the kept factor,** without a new one. A first trial saves about 0.3 to 0.4 of the 0.8 factorisations of a solve. It is a slice of its own.
2. **Faster fronts:** a cheaper factorisation where one is needed. Together these shorten the halts above.
3. **Contacts, rows and collision of a pile:** about 86 M instructions a tick, measured on an older build of this lane.

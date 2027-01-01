---
title: 'Walls stand, and large piles cost less: one ascent for every island (ENGINE-LARGE-ISLAND, first slice)'
type: 'performance'
created: '2026-12-31'
status: 'done'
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

Native Debug build, this slice with the [last repair of the rule](#run-log) against main's solver, on the same machine. Instructions are the measure, because the machine is shared. "Stopped" counts the solves that end without an answer, by the [stop rule](#a-solve-that-stops).

### Walls and pyramids, 30 s, six starts each

| Scene | This slice | Main |
| --- | --- | --- |
| Wall in closed bond, 27 bricks | stands, 0.20 mm deep, asleep, 0 stopped | bricks 2 to 7 mm down by ticks 5 to 8 |
| Wall shifted by a quarter, 24 bricks | the same | the same |
| Pyramid of 28 cubes | the same | 83 to 135 stopped by ticks 16 to 20 |
| Pyramid of 15 cubes | the same | 513 to 629 stopped by ticks 53 to 62 |

The limit for sinking is 1.95 mm. Main's runs were cut off after 100,000 factorisations, which they used up in the ticks named. No start gains energy here. The whole 30 s take 3 to 336 G instructions.

### Piles and heaps

| Scene | Main, G instructions | This slice | Stopped, main | Here |
| --- | --- | --- | --- | --- |
| Pile of 256 mixed bodies, 3 s, even start | 77 | 46 | 0 | 0 |
| The same, set off by up to 1 mm | 1,752 | 316 | 54 | 1 |
| 120 balls, 30 s, start 1 | 2,712 | 1,467 | 64 | 34 |
| Start 2 | 2,212 | 1,487 | 47 | 0 |
| Start 3 | 2,753 | 2,046 | 107 | 393 |
| Start 4 | 1,762 | 1,361 | 35 | 27 |

- **The heaps lie quieter.** After 10 s the fastest ball moves at 0.2, 23, 2.4 and 0.2 mm/s in the four starts, against 29, 67, 30 and 8 on main. Neither tree puts the balls to sleep.
- **One ball goes on spinning.** At 30 s the fastest spin is 0.0002, 0.69, 0.07 and 0.34 rad/s, on main 0.002, 0.55, 0.23 and 0.05: higher in two starts, lower in two. It has [its own item](deferred-work.md#ball-keeps-spinning).

### The worst single tick

A tick of 8 G instructions is a halt that a player sees.

| Scene | Main, G instructions | This slice |
| --- | --- | --- |
| Pile, even start | 0.67 | 0.70 |
| Pile, set off by up to 1 mm | 18.8 | 2.1 |
| 120 balls, start 1; after its first 10 s | 103.5; 103.5 | 7.1; 0.8 |
| Start 2 | 18.5; 10.2 | 4.0; 1.2 |
| Start 3 | 45.2; 45.2 | 15.4; 15.4 |
| Start 4 | 12.4; 4.2 | 4.0; 0.6 |

- **So the halts are shorter, not gone.**
- **Worse than main in one place.** The even pile's worst tick is 5 % heavier; both trees have it at tick 34, and no solve stops there.
- **A burst in start 3, seconds 16 to 18.** About 300 of its 393 stopped solves come there. These 2.25 s take 606 G instructions, about four times main's 169 at that moment. That is less than main's own dearest stretch in the same scene: 1,121 G in 2.25 s, up to second 3, where this slice takes 214. Main's longest halt here comes at second 22, with 45 G in one tick. No ball moves faster than 2.4 mm/s during the burst.
- **Before the last repair of the rule** the same start had a smaller burst, 262 G in 2 s with 8.2 G at worst, and cost 1,547 G in all. The four starts together cost 6,036 G then and 6,361 G now, against 9,440 G on main.
- **A smaller limit on a solve's work was considered and not taken.** Every stopped solve of the heaps ended because a choice came back, none at the limit. Half of them need at most 11 turns, the longest 236. A limit low enough to matter would also cut solves that finish today. Small stacks cut short on purpose are left approaching at 0.08 to 0.26 m/s in the middle case.

### Machines, 2.5 s each

Instructions against main: 8 stacked weights −31 %; a heavy weight on three light ones −20 %; a stack on six −19 %; 9 balls on a Fan −1.2 %; the other ten scenes −0.8 % to +1.3 %. These are rows of parts, driven belts, ropes, a wheel, lifts, Balloons, a lever, few parts and a cannon. In all 14 the parts end in the same motion, with as many solves and no stopped one.

## The rule

1. Every contact carries a load, always within its bounds, starting from none.
2. The loads move towards what the present choice of contacts asks for, until the first contact runs out of load. It lets go.
3. Where contacts depend on each other, load passes between them before the bodies move.
4. When all loads have arrived, the contacts that the parts press into join: the most violated first, at most one on each body.
5. If that leads back to the same choice, the remaining violated contacts are asked one at a time, each once. A contact that moves load there and is still pressed in when the same choice comes back has lost its step to rounding. The solve then stops; it does not call itself finished.
6. When no contact is violated that a load could still meet, that is the answer. It is accepted by the same energy check as on main.

Push and Relax each start from the contacts that the same pass chose in the previous substep.

One path for every size of island. No threshold on the number of bodies, no second solver, `f32` only. The rows, bounds and certificate are main's, and the exact row solver stays (owner decision 24af).

**Deleted:** both phases, the parametric release, and this branch's earlier exchange of redundant contacts.

## A solve that stops

In `f32` a choice can still come back, and there is a limit on the work. Such a solve ends by the stop rule: two projected sweeps, as on main, but from the loads that the ascent had reached. If the result breaks the energy check, the same two sweeps start from no load. It is the same rule with another start.

Before the repair the stop rule threw the ascent's loads away. 1,000 stacks of four boxes that lean at the edge of redundancy, middle and worst case of the stopped ones:

| After a stopped solve | Repaired | Before the repair | Main |
| --- | --- | --- | --- |
| Stopped solves | 178 | 61 | 623 |
| Two boxes approach at | 2.8e-7; 0.0088 m/s | 0.63; 0.81 | 0.60; 1.03 |
| Work on contacts that part | 6.4e-7; 0.047 J | 0.061; 0.265 | 0.053; 0.61 |
| Deepest in the next second | 0; 0.018 mm | 1.31; 1.69 | 1.27; 2.38 |
| Energy gained in that second | 0; 0.11 mJ | 40; 62 | 38; 105 |

- **More solves stop than before the last repair,** 178 against 61. Those extra solves called themselves finished with a contact still pressed in. Most were off by rounding only; the worst found left 0.28 m/s.
- **Rare stopped solves are still wrong.** Of 20,000 such stacks 3,159 stop, and two of them leave boxes approaching at 0.42 and 0.85 m/s, which sinks a box by up to 1.8 mm in that substep. The rule before the last repair left the same two. The second is the only one whose loads break the energy check.
- **The two sweeps are not always a gain.** The loads alone leave half the 1,000 stacks' stopped solves within 6e-7 m/s, and 7.5e-5 at worst; the sweeps halve the middle case and raise the worst to 0.0088. They stay as they are here.
- **The start from no load** was used 3 times in the 454 stopped solves of the balls, never in the pile, the walls, the machines or the 1,000 stacks. A captured solve reaches it in `StoppedSolveTests`.
- **The 454 stopped solves of the balls** leave bodies approaching at 0.0002 m/s in the middle case and 0.11 m/s in the worst, 0.23 mm in a substep. All pass the energy check.
- **Planks hinged between posts, with boxes on top:** 162 solves stop in 2 s, no hinge opens by more than 0.05 mm, and the planks sleep. Before the last repair 364 stopped, and the planks did not sleep in that time.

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
| A9 | Planks hinged end to end between two posts, every second one on a block, boxes on top, 2 s; some solves stop | No hinge opens by 0.5 mm, and the planks sleep | `StoppedSolveTests` |
| A10 | 4,000 of the stacks of A2 | A solve that calls itself finished leaves no two boxes approaching | `RedundantContactTests` |

- **The bound on the approach in A2** is 0.1 m/s, two fifths of the 0.25 m/s that a lost contact leaves. It sinks a box by 0.2 mm in the substep of the solve, a tenth of the 1.95 mm allowed at rest. The faulty stop rule left 0.6 m/s.
- **The bound in A10** is 0.007 m/s, half of the smallest failure found in a Run, 0.014 m/s. The rule before the last repair fails it with 0.28 m/s in stack 3608.
- **A9 catches both faults by the sleep of the planks.** Neither opens a hinge by 0.5 mm: the faulty stop rule reaches 0.24 mm, the rule before the last repair 0.07 mm.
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
| With the last repair of the rule: laws, stacks, joints, drives, belts, ropes, lessons, rest, parts, guards and rows A1 to A10 | `3c6d6a87` | 5,243 passed; 4 source scans failed on old compiler logs, which named a file that main has deleted |
| Registration, source scans (those 4 among them) and static gates, with new compiler logs | `3c6d6a87` | 3,080 passed, and 480 in the tool projects |
| Maintainability gate, policy, `npm run lint:check` | `3c6d6a87` | passed |

After `666cbde5` the branch changed one test class, the complexity list and documents. It then merged main `1f0ca479` and main `021f595e`. Neither merge changes a solver file. The last repair of the rule does, so the walls, machines, piles and heaps were measured again with it, and the affected classes run again on the merge that follows it.

## Reviews

Two independent reviewers read each candidate, one informed and one blind.

| Pass | On | Informed | Blind |
| --- | --- | --- | --- |
| First | `af64e3f1`, the exchange of redundant contacts | no fault in behaviour, three small findings, repaired | the exchange passes; one serious fault that main has too: a plain wall sinks into the floor |
| Second | `e939eb1a`, the ascent | no fault in behaviour, four small findings | pass, two low findings on tests, and a note: some solves call themselves finished with a contact still pressed in |
| Third, on the repairs | `d976e7aa` | pass | pass: no gameplay fault, no crash, no missing proof; three notes below |

- **The wall** led to the ascent, which replaced the exchange.
- **The four small findings:** a count that nobody read, the 30 s and a missing even wall in A4, an old comment in A7, a missing space. Repaired in `d641c1c2`.
- **The two on tests** gave A9 and the derived bound of A2. **The note** was a fault of the rule, repaired with A10. All in `d528c1f0`.
- **The blind reviewer's check of the two new tests:** A9 and A10 fail on the rule before the repair and pass on the new one.
- **After the third pass** the slice changed only documents: the figures of the heaps in deferred work, the comparison of the burst, the step of length 0 in Physics Core, and this section. Main was merged twice; neither merge changes the game.

The blind reviewer's notes on the third pass, none of which asks for a repair here:

1. **Two of its bridges are a little worse than before the repair.** In one a hinge opens by 0.41 mm, with 136 stopped solves; main opens it by 0.87 mm. The other, its seed 2, takes 65,507 factorisations against 23,046 before the repair and 63,611 on main.
2. **The burst of the 120 balls is a halt that a player sees,** by the measure of [this contract](#the-worst-single-tick): 15.4 G instructions in its worst tick, where main's worst in that start is 45 G. It belongs to the [next slice](#what-comes-next). Heaps of 26 to 56 balls show no sign of it.
3. **About 2 % more cost** than before the repair, over 104 Runs.

## Run log

- **The spring method, given up.** The slice first tried to solve all rows of an island at once, each as a stiff spring. Light bodies under heavy ones failed from a mass ratio of 4,096.
- **The exchange of redundant contacts, replaced.** The next version kept main's phases and let one contact take another's place by arithmetic. The pile became 1.8 to 3.4 times cheaper, but heaps of balls gained nothing, and walls still sank: the reviewer's wall showed it. A better exchange would not have helped, because the phases themselves go round.
- **Found on the way to the ascent, and repaired.** A final step that kicked the bodies when contacts joined without changing the motion. An equality row that depended on a contact was dropped, a hole that main has too; equality rows are now taken first. An exception for the friction of chains, no longer needed, is gone.
- **The stop rule threw the answer away.** See [above](#a-solve-that-stops).
- **A solve called itself finished with a contact still pressed in** (the last repair of the rule). The reviewer found up to 0.063 m/s in the planks and 0.018 in piles. An answer exists each time: in exact arithmetic the pile's face meets every contact. The ascent found the step for the contact and took it, but `f32` lost it: the new factor took the contact for a redundant one, or read its load through a weak pivot with the wrong sign. The same choice came back, the contact counted as asked, and the solve ended as finished. Now it stops, and the stop rule uses the loads. In the planks and piles examined, no finished solve leaves more than 2.1e-5 m/s. Refining the solves further was tried and dropped: no fewer stops in most scenes, hinges up to 0.74 mm open, and more work.
- **One start misleads.** A single heap looked 28 % dearer, and one pile looked as if it settled sooner. Other starts showed the opposite. Every heap here is measured from several.

## What comes next

1. **A row joins or leaves on the kept factor,** without a new one. A first trial saves about 0.3 to 0.4 of the 0.8 factorisations of a solve. It is a slice of its own.
2. **Faster fronts:** a cheaper factorisation where one is needed. Together these shorten the halts above.
3. **Contacts, rows and collision of a pile:** about 86 M instructions a tick, measured on an older build of this lane.

## Terminal receipt — 1 January 2027

- **Published:** commit `ba91b74bb9b5fc122bb01846b95cb96885d988bd`, Pages run 53012921674 success, build mark 639343377227693321 on the live page.
- **Live playtest: PASS with one known limit** (the pyramid of 30 Weights, below), 1 January 2027, in Chrome through Playwright with a player's controls only, in the angled view. No page or console error.
- **Pages played on:** this build and later ones whose game is the same: 639343404283419979, 639343445493053829 and 639343491667790536.

Each scene ran its whole 30 s of game time; the real time is given for each Run. Back to building restored every bench.

| Played | Real time | Seen on the live page |
| --- | --- | --- |
| Brick wall of 30 lying Dominoes, 9, 8, 7 and 6 long, every brick on two others | 30.1, 30.1 s | Falls together from gaps of about 15 cm, then stands as built |
| Brick wall of 8, 7, 8 and 7 | 30.0, 30.3 s | Two end bricks of the third course lie past their support and tip; by 3 s the middle gives way to the front and rests. Alike in both Runs |
| The same wall, a Bowling ball falls on it | 30.2, 30.2 s | The ball rolls off; the wall ends much as without it |
| 30 upright Dominoes in columns, three high, alone and struck by a Bowling ball | 29.9 to 30.3 s | Stands; topples plausibly and rests |
| Pyramid of 30 lying Dominoes, 16, 9, 4 and 1 | 30.3, 30.0 s | Stands |
| Pyramid of 14 Weights, 9, 4 and 1 | 30.5, 30.3 s | Stands |
| **Pyramid of 30 Weights,** 16, 9, 4 and 1 | over 240, 230 s | Stands, in slow motion; the first Run was left at 28.6 s of game time. The page says that it runs slowly |
| The same, nudged by a Basketball | 180, 207 s | As above |
| Tray of 48 Basketballs | 30.1, 30.2 s | They settle and rest |
| Heap of 120 Basketballs, one Run | 79 s | Slow motion without a halt over 0.8 s. The engine before took 133 and 140 s and stood still for about 20 s |
| Loaded Tipsy platforms and Impact lever, a Bowling ball on a Trap door | 30.2, 30.1 s | Even loads stay level; the uneven one tips |
| Motor pressing a block against a Wall | 30.2, 30.2 s | The block stays pressed; the belt lets the Motor run on |
| Machine with all seven parts of element batch 3, also after Save and Load | 30.0 to 30.1 s | As before |
| Older machine of 13 kinds of parts with rope, belt, power and signal, also after Save and Load | 30.2, 30.0 s | As before |

**Known limit.** The pyramid of 30 Weights runs about eight times slower than its clock; 14 Weights and 30 square Dominoes do not. The builder's native comparison says that this slice did not make it worse: the engine before costs roughly 70 to 100 times more a tick there. He names an older fault as the cause: the collision of cylinders reads .12 to .17 mm of extent that is not there, and that keeps pushing the Weights apart. The cure is being built and goes out with the slice of random machines, whose live playtest plays this pyramid twice.

**The wall that gave way** is put down to its tipping ends: the wall without them stood from the same gaps. That is a comparison of two walls, not a trace of the fall.

**Not tested:** the exact size between 14 and 30 Weights at which it becomes slow, and piles of more than 120 parts. The Mac was under load from other work, so the long times may be somewhat high; the other scenes kept real time under the same load.

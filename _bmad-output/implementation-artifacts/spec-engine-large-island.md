---
title: 'A contact takes the place of another without a new factor (ENGINE-LARGE-ISLAND, first slice)'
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

**Aim.** Many loose parts in one pile nearly stop the game. The exact solve factorises the whole pile again each time a contact enters or leaves its working set. Where a contact is only one of several that hold the same bodies, another can take its place, and the factor stays valid. After this slice such an exchange is arithmetic. Bodies move as before.

**Story.** [ENGINE-LARGE-ISLAND](../planning-artifacts/epics.md) stays open. This slice does not meet its aim of a bounded cost; the [next slices](#what-comes-next) continue it.

**Design authority.** [Physics Core §8, swaps between redundant rows](../../docs/design/physics-core-and-soa.md#redundant-swaps) and *Termination*. That text is part of the diff.

## Which piles gain, and which do not

Native Debug build, both trees on the same machine. Instructions are the measure; the times are from a shared machine.

| Scene | Main `9fb885f3` | This slice | Gain |
| --- | --- | --- | --- |
| 256 mixed bodies, ticks 721 to 960 | 15,774 M instructions, 1,240 ms a tick | 4,588 M, 409 ms | 3.4 times |
| The same pile, ticks 426 to 720 | 9,995 M, 952 ms | 4,489 M, 364 ms | 2.2 times |
| The pile from a start set off by up to 5 mm, ticks 1 to 425 | 6,381 M, 520 ms | 2,963 M, 201 ms | 2.2 times |
| The same, ticks 426 to 720 | 9,569 M, 814 ms | 3,945 M, 290 ms | 2.4 times |
| The same, ticks 721 to 900 | 9,013 M, 778 ms | 4,992 M, 394 ms | 1.8 times |
| 120 balls falling into a heap, 2 s, where both fall alike | 11,014 to 20,828 M | 11,039 to 21,234 M | none (+0.2 to +2 %) |

- **The pile of 256 gains** because its boxes and weights rest on several contacts each. A released contact usually has another to hand its load to. Over both starts the gain is 1.8 to 3.4 times.
- **It still costs about 400 ms a tick.** A tick has 8.3 ms, so such a pile stays far too slow to play with.
- **120 balls do not gain.** Two balls touch at one point, so a released contact has no stand-in. Given the same starts as main's solver, this one needs 77 s where main's needs 89 s, but in a Run of its own nothing of that is left. Only 16 exchanges happened. About 89 % of the 50,094 factorisations come where the number of held directions really changes: 26,700 after a contact lets go, 16,900 when another begins to hold, 1,000 when a contact takes the place of another through a new factor. Each rebuilds about 27 of 120 fronts.
- **So the next slice** must make a factorisation cheaper when a contact really comes or goes.

- **The cost of one heap of balls says little.** The heap was dropped from seven starts, six of them set off by up to 20 µm. In four, the balls fall alike on both trees and cost the same over the 2 s; in one of these four a window of 0.25 s cost 7.3 % more, and the next ones 5 % less. In three they part, and this slice costs 28 % more, 28 % more and 37 % less. The starts differ among themselves by up to 12 times on main alone.

## Machines and small scenes

Each tree ran twice, in the order new, main, main, new. Instructions of each tree's better run, this slice against main:

| Scene | Length | Whole Run |
| --- | --- | --- |
| 33, 133 and 150 parts, the first two driven | 30 s | +0.6 %, −5.3 %, −0.3 % |
| 12 swinging ropes; 4 driven belts; a lever; 40 single balls | 8 s | +0.3 %, +0.2 %, +0.2 %, +0.1 % |
| 8 stacked weights; a cannon machine; 40 balls in a heap | 8 s | −7.2 %, −0.1 %, +0.2 % |
| A Fan blowing on 9 balls; 6 Balloons | 8 s | +0.5 %, +0.2 % |

- The parts end in the same motion on both trees.
- Single windows of 0.25 s cost up to 25 % more in a scene at rest. Each holds one garbage collection more than main's. Among windows with equally many collections, the largest extra is 3.4 %, in one window of the 33 parts while they settle.
- A scene with pipe bends was not measured: its saved file has no Run length, and both trees refuse it. The pipe tests ran.

## The rule

1. A contact row that the held rows already span is known to be redundant, with its dependency on them.
2. A released row hands its load to such a row when one opposes the release. The held directions, and so the factor, stay.
3. If no row can take over, the bodies move as before until a row blocks. A redundant blocker takes the released row's place by the same arithmetic; an independent one joins through a new factor.
4. If the new factor finds the blocker redundant after all, it takes the released row's place or is set aside for that release. So each step raises the number of held directions, ends the release or sets one row aside, and a release always ends.
5. Before an answer reached by exchanges is accepted, its residual is measured. If it is too large, the working set is factorised anew.
6. At the end, every other contact that touches joins the answer. If the held rows already span them all, the answer stands. Main always factorised and solved once more there.

One path for every size of island. No threshold on the number of bodies, no second solver, `f32` only. Tolerances, release rule and stop rule are main's. The final face is main's except for point 6.

**Deleted:** the new factorisation at each exchange between redundant rows, and the last one of a solve when no direction is added.

## What must hold

| Row | Scenario | Expected | Where |
| --- | --- | --- | --- |
| A1 | A box on four corners, one more than it needs, is pushed down at four places | It stays, the corners carry the push and its moment within 1 %, and none pulls. Architecture guard: one factorisation is enough, because no outcome shows whether an exchange kept the factor | `RedundantContactSwapTests` |
| A2 | 1,000 stacks of four pushed boxes whose contacts lean at the edge of being redundant | No solve runs into its work cap. Excludes a release that goes round for ever | `RedundantContactSwapTests` |
| A3 | A light cube under a heavy one, over many ratios of mass | Neither sinks nor jumps. A cube that gives way falls 44 mm in 0.1 s | `StackMassRatioTests` |
| A4 | A coasting drum held by its hinge and by a block at its rim | The ball on its belt slows no more than the bearing asks | `TouchedDrumBeltTests` |
| A5 | A drive needs 54 W of a 60 W source, paid by a shaft of 10 to 1,000 kg·m² | It holds 6 rad/s within 2 % at every simulation rate, as on the mains. On main it does so too | `ShaftSupplyTests.Energy` |

**Left out of A4, openly:** a drum 50 or 100 µm off its axis. There the solve brakes the drum by itself, on main as here. Both trees' figures are in the [deferred work](deferred-work.md).

## The same starts, given to both solvers

- **The pile, to tick 530:** about 201,000 solves converge on both. In 4 of them the velocities differ beyond ten times main's acceptance, by 1.5 to 9.3 mm/s. Both answers keep the contacts and lie equally far from the start velocity, to one part in 100,000.
- **Certificate stops:** this slice has 8 in ticks 517 to 526, main's own run none. From those same starts main stops in the same way with the same velocities. They come from the state of the pile, not from the exchange.
- **Stops only this slice has:** 4 solves in tick 338, one in each of four equal stacks of four bodies, while they settle. The bodies differ by 0.015 m/s there, once. It does not come back.
- **The pile from the start set off by up to 5 mm, to tick 780:** about 51,600 solves. 128 stop here and 145 on main; 117 of them are the same solves, 11 stop only here and 28 only on main. In ticks 721 to 780, at rest, 5 stop only here and 6 only on main. So neither solver stops more than the other at rest: the state of the pile decides it. Where both converge, no answer here keeps a push on a parting contact that main's does not; main's does so in some solves. The largest difference, 1.1 m/s in tick 754, is one of those.
- **200,000 small stacks:** 60,218 stopped solves against main's 63,572. In 2,801 both converge and differ. By the solver's own conditions:
  - no answer lets bodies approach beyond twice the tolerance, and none has more energy than its start;
  - a push remains on a contact that parts in 320 answers here only, in 203 on main only and in 436 on both. The fastest parts at 0.19 mm/s here and 0.02 mm/s on main, 0.4 µm in a substep. In 318 of the 320 no exchange took place;
  - the pushes do not account for the velocities in 37 answers here only, in 1,510 on main only and in 1,252 on both.
- **The cause of nearly all of these is point 6 of the rule.** The same stacks were run once more with main's last solve put back, for the comparison only:

| 200,000 small stacks | This slice | With main's last solve | Main |
| --- | --- | --- | --- |
| Factorisations | 1,006,664 | 1,047,397 | 1,221,644 |
| Stopped solves | 60,218 | 63,404 | 63,572 |
| Answers that differ from main's | 2,801 | 196 | |
| Push on a parting contact, here only / main only | 320 / 203 | 34 / 20 | |
| Pushes do not account for the velocities, here only / main only | 37 / 1,510 | 35 / 16 | |

- **The shortcut stays.** It saves 4 % of these stacks' factorisations, 5 % fewer solves stop, and the pushes fit the velocities more often. Its cost: a push on a parting contact appears in 320 answers and goes from 203 others, instead of 34 and 20. Half of the 320 part slower than 0.4 µm/s. The fastest one, 0.19 mm/s, stays with main's last solve too, so the shortcut does not cause it. Solving again on the kept rows would bring nothing: it is the solve that gave the answer.

## What a player sees at a stopped solve

120 balls, ticks 121 to 240: 97 of 2,066 solves stop, as many as on main. The stop rule leaves bodies approaching at 0.026 m/s in the middle case and 0.24 m/s in the worst, 0.05 to 0.5 mm in a substep. The heap is still settling then and its lowest ball stays level. By these figures the balls sink by less than a millimetre and do not jump. Nobody has looked at it in a picture.

The pile at rest, in each tree's own Run. Stopped solves come and go with the start, on both trees:

| Start | Ticks | Stopped, main | Stopped, this slice | Fastest body at the end, main | This slice |
| --- | --- | --- | --- | --- | --- |
| First | 721 to 960 | 47 | 16 | 0.062 m/s | 0.015 m/s |
| Set off by up to 5 mm | 721 to 900 | 10 | 87 | 0.0073 m/s | 0.0082 m/s |

From the second start no body passes 0.09 m/s in ticks 721 to 900 on either tree, and the lowest body stays level. The last tick with a body at 0.05 m/s or more is 835 here and 768 on main; from the first start it is 825 here and later than 960 on main. So this slice does not make a pile settle sooner or later.

## Checks at handoff

On `4a6d8bcf`, which holds main `91c5f330`; Debug build, compiler logs from the same sources. Every test run: 0 failed, 0 skipped. The groups overlap, so their totals do not add up. The full round is still to come, once, after the reviews.

| Check | Result |
| --- | --- |
| Maintainability gate, with both canaries and coupling | 0 violations |
| Physics laws, stacks, stopped solves, redundant rows | 980 passed |
| Drives, belts, ropes, hinges, shaft supply (row A5) | 1,109 passed |
| Lessons | 330 passed |
| Rest and carried state | 316 passed |
| Parts, static gates and guards | 1,892 passed |
| Registration check | 1,530 passed, and 466 in the tool projects |
| Rows A1 to A4, and the parts that main brought | 248 passed |
| `npm run lint:check` | passed |

The figures of the piles, scenes and stacks above are from the tree before the merge. Main's new commits change 11 files under `engine/gpu` (connections, content, saves), none of them solver arithmetic, and the later split of two methods changes no arithmetic, so they were not repeated in full.

## Run log

- **First review, informed part.** No wrong behaviour found. Repaired: the text on the final face, which had changed although it said otherwise; a counter that nothing read; the name of the guard in row A1; figures in the test of row A4 that were only printed. No arithmetic changed.
- **The release step, split by meaning.** `PhaseTwo` and `Release` now stay within a cognitive complexity of 25. Before, after, after, before: the pile's 480 ticks take 0.2 % more instructions and four driven belts 0.3 % more, and the motion is the same at every tick.
- **The spring method, given up.** The slice first tried to solve all rows of an island at once, each as a stiff spring. Light bodies under heavy ones failed from a mass ratio of 4,096. Its code, constants and tests are gone; the branch's early commits still hold them.
- **Two faults of the exchange, found and repaired.** A release could go round for ever when a blocker leaned at the edge of being redundant (row A2 holds that). A stack could give way where a row redundant only to the rank tolerance took another's place by arithmetic; it now does so through a new factor.
- **One start misleads.** A single heap of balls looked 28 % dearer. The six nudged starts above were run for that reason. The pile looked as if it stopped less and settled sooner here; its second start showed the opposite.

## What comes next

1. **Kept and faster fronts:** cheaper factorisations when a contact really comes or goes. That is where the balls spend their time.
2. **Contacts, rows and collision of a pile:** about 86 M instructions a tick, measured on an older build of this lane.

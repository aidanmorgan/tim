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

## Close note

- **Finding classes that came back:** a limit measured by a quantity that it is meant to limit (the allowance), and state kept from the substep before without asking whether its reason still holds (both friction faults).
- **Defects left unresolved:** ENGINE-LOADED-KICK, with its seeds, in [deferred work](../deferred-work.md#engine-loaded-kick).
- **Capabilities found missing late:** none. ENGINE-SPIN-REST was already a story.

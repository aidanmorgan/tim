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

## Close note

- **Finding classes that came back:** a limit measured by a quantity that it is meant to limit (the allowance), and state kept from the substep before without asking whether its reason still holds (both friction faults).
- **Defects left unresolved:** ENGINE-LOADED-KICK, with its seeds, in [deferred work](../deferred-work.md#engine-loaded-kick).
- **Capabilities found missing late:** none. ENGINE-SPIN-REST was already a story.

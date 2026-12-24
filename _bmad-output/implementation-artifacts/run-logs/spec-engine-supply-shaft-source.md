# Run log: ENGINE-SUPPLY-SHAFT-SOURCE

Append-only. Contract: [spec-engine-supply-shaft-source.md](../spec-engine-supply-shaft-source.md). Entries are cited by anchor; nobody reads this file in full.

## E1 Oracles

24 December 2026. Contract at `7a349f88`. The rows' expected values come from S2's law worked outside the engine: a lone flywheel (inertia I, speed ω), one consumer, substep h = 1/480 s, N substeps a tick. Each tick grants min(offer, request); each substep brakes with λ = min(τ_max·h, O/ω), ω' = ω − λ/I, absorbs λ·ω' and sets O = C + (grant ÷ N)/η. The defect columns change one term of that law.

| Row | Law: delivered / flywheel loss | Efficiency ignored in the brake | Efficiency applied twice | Other defect |
| --- | --- | --- | --- | --- |
| SS1 | 59.493 J / 74.228 J, ratio 0.8015, excess over 0.8 × loss 0.111 J | ratio 1.002, excess 11.99 J | ratio 0.641 | |
| SS2 | 29.75 J / 37.11 J | loss 29.69 J | loss 46.39 J | braked at the 60 W rating: loss 75 J |
| SS6 | 11.066 J / 13.871 J, excess −0.031 J | | | remainder dropped: excess +0.345 J |
| SS7 | 59.000, 59.500 and 59.750 J at 60, 120 and 240 Hz | | | offer reduced by the in-flight debit: it settles at P ÷ (1 + 1/N), 0.889, 0.800 and 0.667 of P |

SS1's excess bound is the last substep's delivery, 60 W ÷ 480 Hz = 0.125 J, not yet braked, plus 0.025 J of solver rounding. SS5: braking by the 60 W granted takes 60 ÷ 0.8 × 2 s = 150 J of the flywheel's 200 J, leaving 10 rad/s, half. SS8: the 2 rad/s drive against 1 N·m does 2 J in 1 s, so the flywheel owes 2.5 J.

## E2 Implementation

24 December 2026. The first implementer was stopped at about 10:19 with the engine, schema, ABI, wire and bundle changes in the tree, uncommitted, and no test of the behaviour. The replacement implementer read that work against the contract, kept it and added:
- `RunControlBindings.IsBoundToElectrical` counts a shaft source's torque, cut-in and efficiency as bound outside the run-control lanes. Before, a package could mark one of them as a run control bound to another lane and pass validation.
- Repairs to three failures of the inherited tree: a parameter named `supply` matched `BundlePortsTests`' port-table guard; six new ABI field names were not in the reviewed generic list of `TheShippedSolverNamesNoElement`; and `SupplyDemandTests` used the payment byte 2 and the word `Shaft` as its undefined kind, both now defined.
- `ShaftSupplyTests` and `BundleValidatorTests.AShaftSourceNamesFiveTypedParametersAndOneOfItsHinges`.

**Measured on the engine** (law rigs, first complete run): SS1 59.493 J / 74.228 J; SS2 29.750 J / 37.108 J; SS6 excess −0.0305 J; SS7 59.000, 59.500 and 59.750 J; SS8 2.0687 J debited, 2.5768 J lost (2.5859 J owed). They agree with E1's law.

**SS5's departure.** The holding case first failed at 0.67 mm against the story's 0.5 mm from the start. Cause: the first tick is unsupplied by S3 (free fall of 8.3 ms, then the drive's stop), and Constraints §2 leaves an arrived drive where it is until its error passes 1 mm. From 0.25 s the load stayed within 0.5 mm of the catch. The test now measures the hold from the catch; no engine change.

## E3 Full round on `95e8ada8`

24 December 2026, `.tools/ss/round.sh` into `.tools/ss/round/` (git-ignored), HEAD `95e8ada8` and a clean tree before and after; origin/main `7a349f88`.
- Five builds (playtest, solution, web, CheckStagedTests, VerifyPolicy): 0 warnings, 0 errors.
- Full round: 9,923 passed, 0 failed, 0 skipped (CuriousContraptions.tests 9,048; E2eRunner.Tests 375; BundleElements.Tests 348; Coverage.Tests 135; WorkerAotGuard.Tests 17).
- Registration filter with `ShaftSupplyTests` added: 1,113 passed, 0 failed, 0 skipped (692, 97, 220, 87, 17).
- Maintainability: 0 violations. `git diff --check origin/main`: exit 0. `tsc --noEmit -p tools/e2e/tsconfig.json` (5.9.3): exit 0.

The commit used the normal hook (154 passed, 0 skipped); its output is in `.tools/ss/hook-95e8ada8.log` with the temp directory names replaced. Independent review has not run. Browser qualification is pending until post-catalogue E2E.

## E4 Repair round 1: collect first, then deliver

24 December 2026. Both reviews of `f69f1cc3` failed: the source created energy (B1) and its supply switched tick by tick at cut-in (B2). One cause: it delivered before its shaft had paid, then dropped the debt whenever the braked shaft fell below cut-in. E1's rows were worked from that law, so they could not show it; SS6's row and SS1's 0.15 J allowance are superseded.

**Before and after**, η 0.8, 60 W, τ_max 10 N·m, cut-in 1 rad/s, 120 Hz unless stated. Paid is the motor's committed work; a switch is a change of the source's availability in 10 s.

| Case | Before | After |
| --- | --- | --- |
| Flywheel 0.01 kg·m² at 5 rad/s, store gain ÷ shaft loss | 2.67 (0.333 J from 0.125 J) | 0.533 |
| Flywheel 0.001 kg·m² at 5 rad/s | 26.7 | 0.267 |
| Flywheels 0.05 to 10 kg·m² at 5 and ±20 rad/s, 60, 120, 240 Hz | | 0.746 to 0.799, shaft left at ±1.000 rad/s or still above it |
| Motor 0.1 N·m, gain ÷ paid | 11.96 | 0.710 to 0.799 |
| Motor 1 N·m | 2.20, 342 switches; 4.40 at 60 Hz, 1.91 at 240 Hz | 0.756 to 0.799, one switch (on), steady 0.80 W, every rate |
| Motor 2 N·m | 3.77, 1,200 switches | 0.778 to 0.799, one switch, steady 1.60 W |
| Motor 5 N·m | 1.13, 935 switches | 0.790 to 0.799, one switch, steady 4.00 W |
| Motor 20 N·m | 0.80 | 0.775 to 0.800, one switch, 6.000 rad/s and 48 W |
| Geared 1:1 | 1.15 to 2.83, up to 992 switches | 0.749 to 0.799 over ratios 1, 5 and −1, one switch |
| A 5 J store feeding its own generator, motor 0.5, 1 and 2 N·m, 60 s | grows to 58.8, 100.2 and 142.7 J | 1 N·m: 2.6 J at 10 s, 0.2 J at 20 s, 0 at 30 s; all three empty by 40 s |

**What the ruling's five points alone did not cover**, each measured or shown by a failing test before its change (contract S2):
- *Room.* A drive needing 54 W of 60 W got 35.2, 22.1 and 11.9 W and ran at 4.05, 2.50 and 1.33 rad/s at 60, 120 and 240 Hz. Counting the lanes' last draw in the room: 54.1 W and 6.00 rad/s at every rate, as on a 60 W mains.
- *A stopped shaft.* With nothing connected E stays full, so a generator run into a stop read available for the rest of the Run (`AShaftStoppedByATravelStopStopsSupplying` failed both ways). E is now 0 at the end of a tick that leaves the shaft below cut-in. Cost: up to one tick's collected work is lost as a shaft runs down; a light shaft that starts 5 % above cut-in and is below it within its first tick never supplies.
- *Coasting.* Shafts of 0.001 to 5 kg·m² coasting at cut-ins of 1, 3 and 7 rad/s, plain and geared, 60, 120 and 240 Hz, 4 s, 20 W: up to 540 switches, on impulses of a few f32 steps (`ALoneFlywheelGivesNoMoreThanItLosesAndCoastsAtCutIn` with 10 kg·m² failed with 27 and 130). With the payable test on a holding row's work: exactly two switches in all 90 cases. With 0.001, 0.01 and 0.05 N·m of friction: two switches in 71 of 108 cases and none in the other 37 (the light shafts of the previous item).

**Jets do not share the defect.** A jet spends only what its row absorbed in the previous substep and nothing in a Run's first substep, so it never delivers first (SS19).

**SS5** is unchanged: the load is caught 0.6714 mm down, after the one unsupplied tick, and ends 0.6714 mm down.

## E5 Full round on `14ae8d13`

24 December 2026, `.tools/ss/round.sh` into `.tools/ss/round-r2/` (git-ignored), HEAD `14ae8d13` and a clean tree before and after; origin/main `7a349f88`.
- Five builds (playtest, solution, web, CheckStagedTests, VerifyPolicy): 0 warnings, 0 errors.
- Full round: 9,947 passed, 0 failed, 0 skipped (CuriousContraptions.tests 9,072; E2eRunner.Tests 375; BundleElements.Tests 348; Coverage.Tests 135; WorkerAotGuard.Tests 17).
- Registration filter: 1,137 passed, 0 failed, 0 skipped (716, 97, 220, 87, 17).
- Maintainability: 0 violations. `git diff --check origin/main`: exit 0. `tsc --noEmit -p tools/e2e/tsconfig.json` (5.9.3): exit 0.

The commit used the normal hook (154 passed, 0 skipped); its output is in `.tools/ss/hook-14ae8d13.log` with the temp directory names replaced. Re-review has not run. Browser qualification is pending until post-catalogue E2E.

## E6 Publication receipt (24 December 2026)

- **Approval.** SnapshotApproval on `deee7d6282b2fd4f5afe5365026f61537ea42d7e` from the informed re-review (Pass), on code `14ae8d130105dbfb3d866123da1add59718c3c20`; the blind re-review passed `f69f1cc3..14ae8d13`. The proof is E5's full round on `14ae8d13`: 9,947/0/0, registration 1,137/0/0.
- **Before.** `git ls-remote`: `7a349f880c47151e80a1722cb07dfa72a787d3fd`.
- **Ancestry.** Check passed.
- **Push.** The coordinator pushed by fast-forward between 2026-12-24T04:45:00Z and 04:45:06Z, exit 0.
- **After.** `git ls-remote`: `deee7d6282b2fd4f5afe5365026f61537ea42d7e`.
- Remote build, Pages artifact and deployment are unverified (owner, 29 October). Browser qualification is pending until post-catalogue E2E.
- **Refinements accepted.** E4's three (the last draw counted in the room, E to 0 below cut-in, rounding-sized work not collected at the floor) were accepted on 24 December 2026 by the coordinator under owner delegation.
- **Accepted behaviour.** The blind reviewer made two observations and rated neither a defect: (1) a very heavy shaft at cut-in with a very weak motor, for example 10 kg·m² at 10 rad/s with 0.1 N·m, supplies nothing; (2) supply toggled every tick wastes shaft work, 0.62 of the loss delivered at 240 Hz against 0.80 for steady demand. Coordinator ruling: both are accepted behaviour of the law, because they only lose energy and need setups far outside shipped parts.
- **SS22.** The blind reviewer found no test labelled SS22; the contract row now names it, `ShaftSupplyTests.ASavedMachineWithAShaftSourceLoadsAndSupplies`. Code labels are unchanged.
- Contract, sprint status, stories index, epics and TODO set to done. EL-233 Generator is unblocked.

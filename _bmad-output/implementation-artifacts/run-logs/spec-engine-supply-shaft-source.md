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
